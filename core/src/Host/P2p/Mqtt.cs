// 아주 작은 MQTT 3.1.1 클라이언트 (WebSocket 위, QoS 0): P2P 연결 신호 · '내 PC 찾기' 용.
// 공개 중계 broker.emqx.io · broker.hivemq.com. 주고받는 글은 모두 연결 코드의 키로 봉해(AES-GCM) 중계는 내용을 볼 수 없다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RackUp.P2p
{
    public sealed class Mqtt : IDisposable
    {
        public static readonly string[] Brokers = P2pEnv.Broker is { } tb ? new[] { tb } : new[] { "wss://broker.emqx.io:8084/mqtt", "wss://broker.hivemq.com:8884/mqtt" };
        readonly ClientWebSocket _ws = new ClientWebSocket();
        readonly SemaphoreSlim _send = new SemaphoreSlim(1, 1);
        public event Action<string, string> Message;   // topic, payload
        public string Broker;
        public bool Closed { get; private set; }

        public static async Task<Mqtt> Connect(CancellationToken ct)
        {
            Exception last = null;
            foreach (var b in Brokers)
            {
                var m = new Mqtt();
                try { await m.Open(b, ct); return m; }
                catch (Exception ex) { last = ex; m.Dispose(); }
            }
            throw last ?? new Exception("no broker");
        }

        public static async Task<Mqtt> ConnectTo(string broker, CancellationToken ct) { var m = new Mqtt(); await m.Open(broker, ct); return m; }

        async Task Open(string url, CancellationToken ct)
        {
            Broker = url;
            _ws.Options.AddSubProtocol("mqtt");
            _ws.Options.KeepAliveInterval = TimeSpan.Zero;
            using (var to = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                to.CancelAfter(8000);
                await _ws.ConnectAsync(new Uri(url), to.Token);
                var id = "mn-" + Guid.NewGuid().ToString("N").Substring(0, 16);
                var vh = new List<byte> { 0, 4, (byte)'M', (byte)'Q', (byte)'T', (byte)'T', 4, 0x02, 0, 60 };
                vh.AddRange(Str(id));
                await Packet(0x10, vh.ToArray(), to.Token);
                var p = await Read(to.Token);
                if (p.Item1 != 0x20 || p.Item2.Length < 2 || p.Item2[1] != 0) throw new Exception("CONNACK " + (p.Item2.Length > 1 ? p.Item2[1] : -1));
            }
            var _ = Task.Run(() => Loop(ct));
            var __ = Task.Run(async () => { while (!ct.IsCancellationRequested && _ws.State == WebSocketState.Open) { try { await Task.Delay(30000, ct); await Packet(0xC0, new byte[0], ct); } catch { break; } } });
        }

        static byte[] Str(string s) { var b = Encoding.UTF8.GetBytes(s); return new[] { (byte)(b.Length >> 8), (byte)b.Length }.Concat(b).ToArray(); }

        async Task Packet(byte head, byte[] body, CancellationToken ct)
        {
            var len = new List<byte>(); int n = body.Length;
            do { byte d = (byte)(n % 128); n /= 128; if (n > 0) d |= 128; len.Add(d); } while (n > 0);
            var all = new byte[1 + len.Count + body.Length]; all[0] = head; len.CopyTo(all, 1); body.CopyTo(all, 1 + len.Count);
            await _send.WaitAsync(ct);
            try { await _ws.SendAsync(new ArraySegment<byte>(all), WebSocketMessageType.Binary, true, ct); } finally { _send.Release(); }
        }

        const int MaxIn = 64 << 10; readonly MemoryStream _in = new MemoryStream();
        async Task<Tuple<int, byte[]>> Read(CancellationToken ct)
        {
            var buf = new byte[8192];
            while (true)
            {
                var a = _in.ToArray();
                if (a.Length >= 2)
                {
                    int mul = 1, len = 0, i = 1; byte d; bool ok = true;
                    do { if (i > 4) throw new InvalidDataException("mqtt length"); if (i >= a.Length) { ok = false; break; } d = a[i++]; len += (d & 127) * mul; mul *= 128; } while ((d & 128) != 0);
                    if (ok && len > MaxIn) throw new InvalidDataException("mqtt size");   // 주제 이름은 중계에서 보이므로 누구나 큰 글을 보낼 수 있음: 받아 모으지 않고 끊음
                    if (ok && a.Length >= i + len)
                    {
                        var body = new byte[len]; Buffer.BlockCopy(a, i, body, 0, len);
                        _in.SetLength(0); _in.Write(a, i + len, a.Length - i - len);
                        return Tuple.Create(a[0] & 0xF0, body);
                    }
                }
                var r = await _ws.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                if (r.MessageType == WebSocketMessageType.Close) throw new WebSocketException("closed");
                _in.Write(buf, 0, r.Count);
            }
        }

        async Task Loop(CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var p = await Read(ct);
                    if (p.Item1 != 0x30) continue;
                    var body = p.Item2;
                    int tl = (body[0] << 8) | body[1];
                    var topic = Encoding.UTF8.GetString(body, 2, tl);
                    var payload = Encoding.UTF8.GetString(body, 2 + tl, body.Length - 2 - tl);
                    try { Message?.Invoke(topic, payload); } catch { }
                }
            }
            catch { }
            Closed = true;
        }

        ushort _pid = 1;
        public Task Subscribe(string topic, CancellationToken ct)
        {
            var b = new List<byte> { (byte)(_pid >> 8), (byte)_pid++ }; b.AddRange(Str(topic)); b.Add(0);
            return Packet(0x82, b.ToArray(), ct);
        }
        /// <summary>QoS 0 발행. retain = 중계가 마지막 글을 기억 (빈 글 + retain = 지우기)</summary>
        public Task Publish(string topic, string payload, CancellationToken ct, bool retain = false)
        {
            var b = new List<byte>(Str(topic)); b.AddRange(Encoding.UTF8.GetBytes(payload));
            return Packet((byte)(retain ? 0x31 : 0x30), b.ToArray(), ct);
        }

        public void Dispose()
        {
            try
            {
                if (_ws.State == WebSocketState.Open)
                {
                    using (var cts = new CancellationTokenSource(1500))
                    {
                        Packet(0xE0, new byte[0], cts.Token).Wait(1500);
                        _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", cts.Token).Wait(1500);
                    }
                }
            }
            catch { }
            Closed = true;
            _ws.Dispose();
        }
    }
}
