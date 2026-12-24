// 자체 VPN (P2P 터널) — 한 기기와의 연결 하나 (PC 쪽). 같은 만든이의 PlayNow (MIT) 에서 가져옴.
//  RackUp 은 TCP 하나(웹 문)만 쓴다. 안쪽은 다시 HTTPS 라 터널이 뚫려도 인증 · 지문 확인은 그대로.
//
//  UDP 소켓 하나로 NAT 를 뚫고 (STUN 으로 바깥 주소 · 같은 망 주소 · IPv6 를 후보로 주고받아 서로 동시에 보냄),
//  그 위에 암호화한 작은 틀(frame)을 주고받는다:
//    · 스트리밍 UDP (영상 · 소리 · 조작 = Host 기본 포트 +9 · +10 · +11): 다시 보내지 않고 그대로 (지연 최소)
//    · TCP (짝짓기 · 정보 HTTPS +(-5) · HTTP +0 · RTSP +21): 순서 번호 · 확인(ACK + SACK) · 다시 보내기로 믿을 수 있게
//  패킷: 'P' 1 | 카운터 8 | AES-256-GCM(틀) + tag 16.  nonce = 방향 4 + 카운터 8, AAD = 앞 10바이트. 오래된 · 되풀이 패킷은 버림.
//  틀: 1 PING [t8] · 2 PONG [t8] · 3 CLOSE · 0x10 UDP [port2][data] · 0x11 BURST [n4][size2][pps4]
//      0x20 SEG [sid2][seq4][flags1][data] (flags 1 SYN(data=port2) · 2 FIN) · 0x21 ACK [sid2][next4][sack4] · 0x22 RST [sid2]
//  포트 0 = 속도 측정용 (TCP: 요청한 바이트 수만큼 보내 줌 · UDP: 그대로 되돌려 줌 · BURST: 정한 속도로 보내 줌).
//  Android 쪽 com.namulabs.rackup.p2p.Tunnel 과 같은 규칙 — 바꾸면 양쪽을 함께.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

namespace RackUp.P2p
{
    public sealed class Tunnel : IDisposable
    {
        public const byte PING = 1, PONG = 2, CLOSE = 3, UDP = 0x10, BURST = 0x11, SEG = 0x20, ACK = 0x21, RST = 0x22;
        /// <summary>터널 안의 약속된 포트 하나: 상대의 웹 문</summary>
        public const int Web = 443;
        /// <summary>약속된 포트 → 이 PC 의 진짜 포트</summary>
        public static Func<int, int> MapPort = p => p;
        const int Mss = 1150, MaxWnd = 256, MaxRecvBuf = 1024;

        readonly Socket _sock;
        Gcm _enc, _dec;
        readonly byte[] _sendSalt, _recvSalt;
        long _sendCtr;
        readonly object _encLock = new object(), _decLock = new object();
        readonly Replay _replay = new Replay();
        volatile IPEndPoint _path;
        long _maxRecvCtr = -1;
        List<IPEndPoint> _remote = new List<IPEndPoint>();
        readonly Func<int, bool> _tcpAllowed, _udpAllowed;
        public readonly string Id;
        public readonly DateTime Since = DateTime.Now;
        public volatile bool Dead;
        public event Action<Tunnel> Closed;
        static readonly Stopwatch Clock = Stopwatch.StartNew();
        static long Now => Clock.ElapsedMilliseconds;
        long _lastRecv = Now, _lastSend, _probeUntil;
        public double Srtt = -1;
        public long BytesIn, BytesOut;
        public long FastResends, TimeoutResends;
        public string PeerName = "";

        // 접속하는 쪽 (PC → PC): 이 주소에 Host 와 같은 포트를 열어 두면 스트리밍 프로그램이 보통 PC 처럼 접속함
        readonly bool _client; IPAddress _loop; int _nextSid;
        readonly List<IDisposable> _listeners = new List<IDisposable>();
        long _appUse = Now;
        /// <summary>마지막으로 쓰인 뒤 지난 시간 (ms). 열린 TCP 가 있으면 0</summary>
        public long IdleMs => _streams.IsEmpty ? Now - Interlocked.Read(ref _appUse) : 0;

        public Tunnel(string id) : this(id, p => false, p => false)
        {
            _client = true;
            _sendSalt[3] = 1; _recvSalt[3] = 2;   // 접속하는 쪽 = 폰과 같은 방향
        }

        public Tunnel(string id, Func<int, bool> tcpAllowed, Func<int, bool> udpAllowed)
        {
            Id = id; _tcpAllowed = tcpAllowed; _udpAllowed = udpAllowed;
            _sendSalt = new byte[] { 0, 0, 0, 2 }; _recvSalt = new byte[] { 0, 0, 0, 1 };   // PC → 폰 = 2, 폰 → PC = 1
            _sock = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp) { DualMode = true };
            if (OperatingSystem.IsWindows()) try { _sock.IOControl(-1744830452, new byte[4], null); } catch { }   // SIO_UDP_CONNRESET 끔: 닫힌 후보로 보낸 뒤 받기가 깨지지 않게
            _sock.ReceiveBufferSize = 4 << 20; _sock.SendBufferSize = 4 << 20;
            _sock.Bind(new IPEndPoint(IPAddress.IPv6Any, 0));
        }
        public int LocalPort => ((IPEndPoint)_sock.LocalEndPoint).Port;
        public IPEndPoint Path => _path;

        // ── 후보 (같은 망 · IPv6 · STUN 바깥 주소) ──
        static bool HasGateway(NetworkInterface ni) { try { return ni.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)); } catch { return false; } }
        public static List<IPAddress> LocalAddresses()
        {
            var list = new List<IPAddress>(); if (P2pEnv.Loop) { list.Add(IPAddress.Loopback); return list; }   // 시험
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().OrderByDescending(HasGateway))   // 공유기에 이어진 어댑터 먼저 (VPN · 가상 어댑터는 뒤)
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var u in ni.GetIPProperties().UnicastAddresses)
                    {
                        var a = u.Address;
                        if (a.AddressFamily == AddressFamily.InterNetwork) { var b = a.GetAddressBytes(); if (b[0] == 169 && b[1] == 254) continue; list.Add(a); }
                        else if (a.AddressFamily == AddressFamily.InterNetworkV6 && !a.IsIPv6LinkLocal && !a.IsIPv6SiteLocal && !a.IsIPv6Teredo && (a.GetAddressBytes()[0] & 0xE0) == 0x20) list.Add(a);
                    }
                }
            }
            catch { }
            return list.Distinct().Take(10).ToList();
        }

        /// <summary>STUN 결과 (서버별 바깥 주소). 받기 루프가 돌기 전에 부름</summary>
        public List<IPEndPoint> StunMapped = new List<IPEndPoint>();
        public List<string> Gather(int timeoutMs = 1200)
        {
            var c = LocalAddresses().Select(a => Fmt(new IPEndPoint(a, LocalPort))).ToList();
            var tx = new Dictionary<string, string>();
            foreach (var s in Stun.Servers)
            {
                var ep = Stun.Resolve(s); if (ep == null) continue;
                var req = Stun.Request(out var id); tx[Code.B64(id)] = s;
                try { _sock.SendTo(req, ep); _sock.SendTo(req, ep); } catch { }
            }
            var buf = new byte[2048]; long end = Now + timeoutMs;
            while (Now < end && StunMapped.Count < tx.Count)
            {
                if (!_sock.Poll(20000, SelectMode.SelectRead)) continue;
                EndPoint from = new IPEndPoint(IPAddress.IPv6Any, 0);
                int n; try { n = _sock.ReceiveFrom(buf, ref from); } catch { continue; }
                if (Stun.Parse(buf, n, out var tid, out var mapped) && tx.Remove(Code.B64(tid))) StunMapped.Add(mapped);
            }
            foreach (var m in StunMapped) { var f = Fmt(m); if (!c.Contains(f)) c.Add(f); }
            return c;
        }
        /// <summary>STUN 서버마다 바깥 포트가 다르면 대칭 NAT (구멍 뚫기가 잘 안 됨)</summary>
        public string NatKind => StunMapped.Count == 0 ? "unknown" : StunMapped.Select(m => m.Port).Distinct().Count() > 1 ? "symmetric" : LocalAddresses().Any(a => StunMapped.Any(m => m.Address.Equals(a))) ? "open" : "cone";

        public static string Fmt(IPEndPoint e) => e.AddressFamily == AddressFamily.InterNetworkV6 ? "[" + e.Address + "]:" + e.Port : e.Address + ":" + e.Port;
        public static IPEndPoint ParseEp(string s)
        {
            try
            {
                int c = s.LastIndexOf(':'); var h = s.Substring(0, c).Trim('[', ']');
                return new IPEndPoint(IPAddress.Parse(h), int.Parse(s.Substring(c + 1)));
            }
            catch { return null; }
        }

        /// <summary>키와 상대 후보를 정하고 시작 (받기 · 시계 스레드)</summary>
        public void Start(byte[] sessionKey, IEnumerable<string> remote)
        {
            _enc = new Gcm(sessionKey); _dec = new Gcm(sessionKey);
            _remote = remote.Select(ParseEp).Where(e => e != null).Take(16).ToList();
            _probeUntil = Now + 20000;
            new Thread(RecvLoop) { IsBackground = true, Name = "p2p-recv" }.Start();
            new Thread(Tick) { IsBackground = true, Name = "p2p-tick" }.Start();
        }

        // ── 보내기 ──
        public void Send(byte[] frame, int len)
        {
            var p = _path;
            if (p == null) return;
            SendTo(frame, len, p);
        }
        void SendTo(byte[] frame, int len, IPEndPoint to)
        {
            if (Dead) return;
            var pkt = new byte[10 + len + 16];
            pkt[0] = 0x50; pkt[1] = 1;
            lock (_encLock)
            {
                long c = ++_sendCtr;
                for (int i = 0; i < 8; i++) pkt[2 + i] = (byte)(c >> (56 - 8 * i));
                var nonce = new byte[12]; Buffer.BlockCopy(_sendSalt, 0, nonce, 0, 4); Buffer.BlockCopy(pkt, 2, nonce, 4, 8);
                _enc.Encrypt(nonce, frame, 0, len, pkt, 0, 10, pkt, 10);
            }
            try { _sock.SendTo(pkt, to); Interlocked.Add(ref BytesOut, pkt.Length); _lastSend = Now; } catch { }
        }

        void RecvLoop()
        {
            var buf = new byte[65536]; var plain = new byte[65536]; var nonce = new byte[12];
            Buffer.BlockCopy(_recvSalt, 0, nonce, 0, 4);
            while (!Dead)
            {
                EndPoint from = new IPEndPoint(IPAddress.IPv6Any, 0);
                int n;
                try { n = _sock.ReceiveFrom(buf, ref from); }
                catch (SocketException) { if (Dead) break; continue; }
                catch { break; }
                if (n < 26 || buf[0] != 0x50 || buf[1] != 1) continue;
                long ctr = 0; for (int i = 0; i < 8; i++) ctr = (ctr << 8) | buf[2 + i];
                Buffer.BlockCopy(buf, 2, nonce, 4, 8);
                int len = n - 26;
                bool ok;
                lock (_decLock) ok = _dec.Decrypt(nonce, buf, 10, n - 10, buf, 0, 10, plain, 0);
                if (!ok || !_replay.Check(ctr)) continue;
                var src = (IPEndPoint)from; if (src.Address.IsIPv4MappedToIPv6) src = new IPEndPoint(src.Address.MapToIPv4(), src.Port);
                _lastRecv = Now; Interlocked.Add(ref BytesIn, n);
                if (ctr > _maxRecvCtr) { _maxRecvCtr = ctr; if (_path == null || !_path.Equals(src)) { if (_path == null) Log.Write("P2P " + Id + ": 길 찾음 " + Fmt(src)); _path = src; } }
                try { Handle(plain, len); } catch (Exception ex) { Log.Write("P2P 틀 오류: " + ex.Message); }
            }
        }

        // ── 받은 틀 ──
        readonly ConcurrentDictionary<int, RStream> _streams = new ConcurrentDictionary<int, RStream>();
        readonly ConcurrentDictionary<int, UdpFwd> _udp = new ConcurrentDictionary<int, UdpFwd>();

        static int U16(byte[] b, int o) => (b[o] << 8) | b[o + 1];
        static uint U32(byte[] b, int o) => (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);
        static void P16(byte[] b, int o, int v) { b[o] = (byte)(v >> 8); b[o + 1] = (byte)v; }
        static void P32(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
        static void P64(byte[] b, int o, long v) { for (int i = 0; i < 8; i++) b[o + i] = (byte)(v >> (56 - 8 * i)); }
        static long G64(byte[] b, int o) { long v = 0; for (int i = 0; i < 8; i++) v = (v << 8) | b[o + i]; return v; }

        void Handle(byte[] f, int len)
        {
            if (len < 1) return;
            switch (f[0])
            {
                case PING:
                    if (len >= 9) { var r = new byte[9]; r[0] = PONG; Buffer.BlockCopy(f, 1, r, 1, 8); Send(r, 9); }
                    break;
                case PONG:
                    if (len >= 9) Rtt(Now - G64(f, 1));
                    break;
                case CLOSE:
                    Dispose(); break;
                case UDP:
                {
                    if (len < 3) return;
                    int port = U16(f, 1);
                    if (_client) { if (_udp.TryGetValue(port, out var lo)) lo.Send(f, 3, len - 3); return; }
                    if (!_udpAllowed(port)) return;
                    var fw = _udp.GetOrAdd(port, p => new UdpFwd(this, p));
                    fw.Send(f, 3, len - 3);
                    break;
                }
                case BURST:
                {
                    return;   // 속도 측정은 쓰지 않음
                    #pragma warning disable CS0162
                    if (len < 11 || _client) return;
                    int count = (int)Math.Min(U32(f, 1), 200000), size = Math.Max(16, Math.Min(U16(f, 5), 1400)); int pps = (int)Math.Max(1, Math.Min(U32(f, 7), 50000));
                    new Thread(() => Burst(count, size, pps)) { IsBackground = true, Name = "p2p-burst" }.Start();
                    break;
                }
                case SEG:
                {
                    if (len < 8) return;
                    int sid = U16(f, 1); uint seq = U32(f, 3); byte flags = f[7];
                    if (!_streams.TryGetValue(sid, out var st))
                    {
                        if (_client || (flags & 1) == 0 || seq != 0) { SendRst(sid); return; }
                        int port = len >= 10 ? U16(f, 8) : -1;
                        if (!_tcpAllowed(port)) { Log.Write("P2P: 막은 포트 " + port); SendRst(sid); return; }
                        if (_streams.Count >= 64) { SendRst(sid); return; }
                        st = _streams.GetOrAdd(sid, s => new RStream(this, s, port));
                    }
                    var data = new byte[len - 8]; Buffer.BlockCopy(f, 8, data, 0, data.Length);
                    st.OnSeg(seq, flags, data);
                    break;
                }
                case ACK:
                    if (len >= 11 && _streams.TryGetValue(U16(f, 1), out var a)) a.OnAck(U32(f, 3), U32(f, 7));
                    break;
                case RST:
                    if (len >= 3 && _streams.TryGetValue(U16(f, 1), out var x)) x.Abort(false);
                    break;
            }
        }

        void Rtt(long ms)
        {
            if (ms < 0 || ms > 10000) return;
            Srtt = Srtt < 0 ? ms : Srtt * 0.85 + ms * 0.15;
        }
        int Rto => (int)Math.Max(60, Math.Min(1500, (Srtt < 0 ? 300 : Srtt * 2 + 40)));

        void SendRst(int sid) { var r = new byte[3]; r[0] = RST; P16(r, 1, sid); Send(r, 3); }
        public void SendUdp(int port, byte[] data, int off, int len)
        {
            var b = new byte[3 + len]; b[0] = UDP; P16(b, 1, port); Buffer.BlockCopy(data, off, b, 3, len);
            Send(b, b.Length);
        }

        void Burst(int count, int size, int pps)
        {
            var b = new byte[3 + size]; b[0] = UDP; var sw = Stopwatch.StartNew();
            for (int i = 0; i < count && !Dead; i++)
            {
                P32(b, 3, (uint)i); P64(b, 7, Now);
                Send(b, b.Length);
                long due = (long)(i + 1) * 1000 / pps;
                while (sw.ElapsedMilliseconds < due && !Dead) { if (due - sw.ElapsedMilliseconds > 2) Thread.Sleep(1); else Thread.SpinWait(200); }
            }
        }

        // ── 시계: 구멍 뚫기 · 살아 있음 확인 · 다시 보내기 ──
        void Tick()
        {
            long lastPing = 0, lastProbe = 0;
            var ping = new byte[9]; ping[0] = PING;
            while (!Dead)
            {
                Thread.Sleep(10);
                long now = Now;
                if (_path == null && now < _probeUntil && now - lastProbe >= 100)
                {
                    lastProbe = now; P64(ping, 1, now);
                    foreach (var r in _remote) SendTo(ping, 9, r);
                }
                else if (_path != null && now - lastPing >= 2000) { lastPing = now; P64(ping, 1, now); Send(ping, 9); }
                if (_path == null && now >= _probeUntil) { Log.Write("P2P " + Id + ": 길을 찾지 못함 (양쪽 대칭 NAT · 방화벽?)"); Dispose(); break; }
                if (now - _lastRecv > 30000) { Log.Write("P2P " + Id + ": 30초 동안 응답 없음 → 닫음"); Dispose(); break; }
                foreach (var s in _streams.Values) s.Tick(now, Rto);
                if (!_client) foreach (var u in _udp.Values) if (now - u.LastUse > 120000) { if (_udp.TryRemove(u.Port, out var x)) x.Dispose(); }
            }
        }

        public int StreamCount => _streams.Count;

        /// <summary>접속하는 쪽: 길을 찾은 뒤 loop 주소에 Host 의 포트들을 엶</summary>
        public void OpenLocal(IPAddress loop, int basePort)
        {
            try { OpenPorts(loop, basePort); }
            catch
            {
                lock (_listeners) { foreach (var l in _listeners) try { l.Dispose(); } catch { } _listeners.Clear(); }
                foreach (var k in _udp.Keys.ToList()) if (_udp.TryRemove(k, out var u)) u.Dispose();
                throw;
            }
        }
        void OpenPorts(IPAddress loop, int basePort)
        {
            _loop = loop;
            foreach (var p in new[] { basePort })
            {
                int port = p;
                var l = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                l.Bind(new IPEndPoint(loop, port)); l.Listen(16);
                lock (_listeners) _listeners.Add(l);
                new Thread(() =>
                {
                    while (!Dead)
                    {
                        Socket s; try { s = l.Accept(); } catch (ObjectDisposedException) { return; } catch { if (Dead) return; Thread.Sleep(20); continue; }
                        s.NoDelay = true; Interlocked.Exchange(ref _appUse, Now);
                        int sid = Interlocked.Increment(ref _nextSid) & 0xFFFF;
                        _streams[sid] = new RStream(this, sid, Web, s);
                    }
                }) { IsBackground = true, Name = "p2p-accept-" + port }.Start();
            }
        }

        public void Dispose()
        {
            if (Dead) return;
            try { if (_path != null && _enc != null) { var c = new byte[] { CLOSE }; SendTo(c, 1, _path); } } catch { }
            Dead = true;
            try { _sock.Close(); } catch { }
            lock (_listeners) foreach (var l in _listeners) try { l.Dispose(); } catch { }
            foreach (var s in _streams.Values) s.Abort(false);
            foreach (var u in _udp.Values) u.Dispose();
            try { Closed?.Invoke(this); } catch { }
        }

        // ── UDP: Host 스트리밍 포트와 이어 주기 ──
        sealed class UdpFwd : IDisposable
        {
            readonly Tunnel _t; public readonly int Port; readonly Socket _s; public long LastUse = Now;
            EndPoint _app;   // 접속하는 쪽: 스트리밍 프로그램의 주소 (먼저 보내 온 곳)
            readonly bool _local;
            public UdpFwd(Tunnel t, int port, IPAddress loop)
            {
                _t = t; Port = port; _local = true;
                _s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                try { _s.IOControl(-1744830452, new byte[4], null); } catch { }
                _s.ReceiveBufferSize = 1 << 20; _s.SendBufferSize = 4 << 20;
                _s.Bind(new IPEndPoint(loop, port));
                new Thread(LocalLoop) { IsBackground = true, Name = "p2p-udp-" + port, Priority = ThreadPriority.AboveNormal }.Start();
            }
            void LocalLoop()
            {
                var buf = new byte[65536];
                while (!_t.Dead)
                {
                    EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    int n; try { n = _s.ReceiveFrom(buf, ref from); } catch (SocketException) { if (_t.Dead) break; Thread.Sleep(2); continue; } catch { break; }
                    _app = from; LastUse = Now; Interlocked.Exchange(ref _t._appUse, Now);
                    _t.SendUdp(Port, buf, 0, n);
                }
            }
            public UdpFwd(Tunnel t, int port)
            {
                _t = t; Port = port;
                _s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                try { _s.IOControl(-1744830452, new byte[4], null); } catch { }
                _s.ReceiveBufferSize = 4 << 20; _s.SendBufferSize = 1 << 20;
                _s.Connect(new IPEndPoint(IPAddress.Loopback, port));
                new Thread(Loop) { IsBackground = true, Name = "p2p-udp-" + port }.Start();
            }
            public void Send(byte[] b, int off, int len) { LastUse = Now; if (_local) { var a = _app; if (a != null) try { _s.SendTo(b, off, len, SocketFlags.None, a); } catch { } return; } try { _s.Send(b, off, len, SocketFlags.None); } catch { } }
            void Loop()
            {
                var buf = new byte[65536];
                while (!_t.Dead)
                {
                    int n; try { n = _s.Receive(buf); } catch (SocketException) { if (_t.Dead) break; Thread.Sleep(5); continue; } catch { break; }
                    LastUse = Now; _t.SendUdp(Port, buf, 0, n);
                }
            }
            public void Dispose() { try { _s.Close(); } catch { } }
        }

        // ── 믿을 수 있는 흐름 (TCP 하나) ──
        sealed class RStream
        {
            readonly Tunnel _t; readonly int _sid, _port;
            Socket _tcp; readonly ManualResetEventSlim _connected = new ManualResetEventSlim(false);
            volatile bool _dead;
            // 보내기
            readonly object _sl = new object();
            readonly SortedDictionary<uint, Seg> _unacked = new SortedDictionary<uint, Seg>();
            uint _nextSeq = 1;   // 0 = 상대의 SYN
            double _cwnd = 32; long _lastCut;
            /// <summary>혼잡: 창을 반으로 (왕복 시간에 한 번만)</summary>
            void Cut(long now, double min) { if (now - _lastCut > Math.Max(20, _t.Srtt)) { _cwnd = Math.Max(min, _cwnd / 2); _lastCut = now; } }
            bool _finSent, _finAcked; uint _finSeq;
            sealed class Seg { public byte[] F; public long At; public int Tries; }
            // 받기
            readonly object _rl = new object();
            uint _rcvNext;
            readonly Dictionary<uint, Tuple<byte, byte[]>> _ooo = new Dictionary<uint, Tuple<byte, byte[]>>();
            readonly BlockingCollection<byte[]> _out = new BlockingCollection<byte[]>();
            long _outBytes; bool _finRecv;

            /// <summary>접속하는 쪽: 받아 둔 TCP 를 Host 의 port 로 잇기 (SYN 을 보냄)</summary>
            public RStream(Tunnel t, int sid, int port, Socket accepted)
            {
                _t = t; _sid = sid; _port = port; _tcp = accepted; _nextSeq = 0; _rcvNext = 1;
                new Thread(() => { if (Push(1, new[] { (byte)(port >> 8), (byte)port })) Pump(); }) { IsBackground = true, Name = "p2p-tcp-" + port }.Start();
            }
            public RStream(Tunnel t, int sid, int port)
            {
                _t = t; _sid = sid; _port = port;
                new Thread(Open) { IsBackground = true, Name = "p2p-tcp-" + port }.Start();
            }

            void Open()
            {
                try
                {
                    var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    s.Connect(new IPEndPoint(IPAddress.Loopback, MapPort(_port)));
                    _tcp = s; _connected.Set();
                }
                catch (Exception ex) { Log.Write("P2P: Host 포트 " + _port + " 연결 실패: " + ex.Message); Abort(true); return; }
                Pump();
            }

            void Pump()
            {
                new Thread(Writer) { IsBackground = true, Name = "p2p-tcpw" }.Start();
                var buf = new byte[Mss];
                try
                {
                    while (!_dead)
                    {
                        int n = _tcp.Receive(buf);
                        if (n <= 0) break;
                        var d = new byte[n]; Buffer.BlockCopy(buf, 0, d, 0, n);
                        if (!Push(0, d)) return;
                    }
                    Push(2, new byte[0]);   // FIN
                }
                catch { if (!_dead) Abort(true); }
            }

            /// <summary>속도 측정: 처음 8바이트 = 보낼 바이트 수</summary>
            void Bench()
            {
                var head = new List<byte>();
                while (!_dead && head.Count < 8) { if (!_out.TryTake(out var d, 15000)) { Abort(true); return; } if (d == null) break; head.AddRange(d); }
                if (head.Count < 8) { Abort(true); return; }
                long want = Math.Min(G64(head.ToArray(), 0), 512L << 20);
                var chunk = new byte[Mss]; new Random().NextBytes(chunk);
                for (long sent = 0; sent < want && !_dead; sent += Mss)
                {
                    int n = (int)Math.Min(Mss, want - sent); var d = new byte[n]; Buffer.BlockCopy(chunk, 0, d, 0, n);
                    if (!Push(0, d)) return;
                }
                Push(2, new byte[0]);
            }

            /// <summary>순서 번호를 붙여 보냄. 창이 가득 차면 기다림</summary>
            bool Push(byte flags, byte[] data)
            {
                lock (_sl)
                {
                    while (!_dead && _unacked.Count >= (int)_cwnd) Monitor.Wait(_sl, 200);
                    if (_dead) return false;
                    uint seq = _nextSeq++;
                    var f = new byte[8 + data.Length]; f[0] = SEG; P16(f, 1, _sid); P32(f, 3, seq); f[7] = flags; Buffer.BlockCopy(data, 0, f, 8, data.Length);
                    _unacked[seq] = new Seg { F = f, At = Now, Tries = 1 };
                    if ((flags & 2) != 0) { _finSent = true; _finSeq = seq; }
                    _t.Send(f, f.Length);
                }
                return true;
            }

            public void OnAck(uint next, uint sack)
            {
                lock (_sl)
                {
                    long now = Now;
                    var done = _unacked.Keys.Where(k => k < next || (k > next && k - next - 1 < 32 && (sack & (1u << (int)(k - next - 1))) != 0)).ToList();
                    foreach (var k in done)
                    {
                        var s = _unacked[k]; if (s.Tries == 1) _t.Rtt(now - s.At);
                        _unacked.Remove(k);
                        if (_cwnd < MaxWnd) _cwnd += _cwnd < 64 ? 1 : 4.0 / _cwnd;   // 처음엔 빨리, 크면 천천히
                        if (_finSent && k == _finSeq) _finAcked = true;
                    }
                    // SACK 으로 빠진 것이 보이면 (뒤의 것은 왔는데 앞의 것이 안 옴) 왕복 시간이 지난 것부터 바로 다시 보냄
                    if (sack != 0)
                    {
                        int hi = 31; while (hi >= 0 && (sack & (1u << hi)) == 0) hi--;
                        uint top = next + 1 + (uint)hi;
                        long wait = (long)Math.Max(10, (_t.Srtt < 0 ? 50 : _t.Srtt) * 1.25);
                        bool any = false;
                        foreach (var kv in _unacked)
                        {
                            if (kv.Key >= top) break;
                            if (now - kv.Value.At < wait) continue;
                            kv.Value.At = now; kv.Value.Tries++; _t.Send(kv.Value.F, kv.Value.F.Length); any = true; Interlocked.Increment(ref _t.FastResends);
                        }
                        if (any) Cut(now, 8);
                    }
                    Monitor.PulseAll(_sl);
                }
                MaybeEnd();
            }

            int _recvSinceAck; volatile bool _ackPending;
            void SendAck()
            {
                lock (_rl)
                {
                    uint sack = 0;
                    for (int i = 0; i < 32; i++) if (_ooo.ContainsKey(_rcvNext + 1 + (uint)i)) sack |= 1u << i;
                    var a = new byte[11]; a[0] = ACK; P16(a, 1, _sid); P32(a, 3, _rcvNext); P32(a, 7, sack);
                    _recvSinceAck = 0; _ackPending = false;
                    _t.Send(a, 11);
                }
            }

            public void Tick(long now, int rto)
            {
                if (_ackPending) SendAck();
                if (_dead) return;
                lock (_sl)
                {
                    bool lost = false;
                    foreach (var s in _unacked.Values)
                    {
                        if (now - s.At < rto * Math.Min(8, 1 << Math.Min(3, s.Tries - 1))) continue;
                        if (s.Tries > 40) { lost = true; break; }
                        s.At = now; s.Tries++; _t.Send(s.F, s.F.Length); Cut(now, 4); Interlocked.Increment(ref _t.TimeoutResends);
                    }
                    if (lost) { Log.Write("P2P: 흐름 " + _sid + " 응답 없음"); }
                    if (lost) { Monitor.PulseAll(_sl); }
                    if (lost) { System.Threading.Tasks.Task.Run(() => Abort(true)); }
                }
            }

            public void OnSeg(uint seq, byte flags, byte[] data)
            {
                lock (_rl)
                {
                    if (seq >= _rcvNext && seq < _rcvNext + MaxRecvBuf)
                    {
                        if (seq == _rcvNext && Interlocked.Read(ref _outBytes) > (4 << 20)) { /* 받는 쪽이 밀림: 확인하지 않음 → 나중에 다시 옴 */ return; }
                        if (!_ooo.ContainsKey(seq)) _ooo[seq] = Tuple.Create(flags, data);
                        while (_ooo.TryGetValue(_rcvNext, out var x))
                        {
                            _ooo.Remove(_rcvNext); _rcvNext++;
                            if ((x.Item1 & 1) != 0) continue;   // SYN
                            if (x.Item2.Length > 0) { Interlocked.Add(ref _outBytes, x.Item2.Length); _out.Add(x.Item2); }
                            if ((x.Item1 & 2) != 0) { _finRecv = true; _out.Add(null); }
                        }
                    }
                    // 확인(ACK): 빈 곳 · FIN · 4개마다 바로, 아니면 시계가 10 ms 안에 (올라가는 패킷 수 줄이기)
                    if (_ooo.Count > 0 || (flags & 2) != 0 || ++_recvSinceAck >= 4 || seq + 1 < _rcvNext) SendAck(); else _ackPending = true;
                }
                MaybeEnd();
            }

            void Writer()
            {
                try
                {
                    foreach (var d in _out.GetConsumingEnumerable())
                    {
                        if (d == null) { try { _tcp.Shutdown(SocketShutdown.Send); } catch { } break; }
                        int off = 0; while (off < d.Length) off += _tcp.Send(d, off, d.Length - off, SocketFlags.None);
                        Interlocked.Add(ref _outBytes, -d.Length);
                    }
                }
                catch { if (!_dead) Abort(true); }
            }

            void MaybeEnd()
            {
                bool end; lock (_sl) end = _finSent && _finAcked && _finRecv;
                if (end) { Thread.Sleep(0); Close(); }
            }
            void Close()
            {
                if (_dead) return; _dead = true;
                _t._streams.TryRemove(_sid, out _);
                lock (_sl) Monitor.PulseAll(_sl);
                try { _out.CompleteAdding(); } catch { }
                var s = _tcp; if (s != null) { new Thread(() => { Thread.Sleep(500); try { s.Close(); } catch { } }) { IsBackground = true }.Start(); }
            }
            public void Abort(bool sendRst)
            {
                if (_dead) return;
                if (sendRst) _t.SendRst(_sid);
                _dead = true;
                _t._streams.TryRemove(_sid, out _);
                lock (_sl) Monitor.PulseAll(_sl);
                try { _out.CompleteAdding(); } catch { }
                try { _tcp?.Close(); } catch { }
            }
        }

        /// <summary>되풀이 · 아주 오래된 패킷 거르기 (2048개 창)</summary>
        sealed class Replay
        {
            long _max = -1; readonly ulong[] _bits = new ulong[32];
            public bool Check(long c)
            {
                lock (this)
                {
                    if (c <= 0) return false;
                    if (c > _max)
                    {
                        long shift = _max < 0 ? 2048 : c - _max;
                        if (shift >= 2048) Array.Clear(_bits, 0, 32);
                        else for (long i = _max + 1; i <= c; i++) _bits[(i % 2048) / 64] &= ~(1UL << (int)(i % 64));
                        _max = c;
                    }
                    else if (_max - c >= 2048) return false;
                    int w = (int)((c % 2048) / 64), b = (int)(c % 64);
                    if ((_bits[w] & (1UL << b)) != 0) return false;
                    _bits[w] |= 1UL << b;
                    return true;
                }
            }
        }
    }
}
