// 연결 코드 터널의 신호: 공개 MQTT 중계에 봉한 글(AES-GCM)만 올림. 중계는 주제 해시와 암호문만 봄.
using System.Net;
using System.Text.RegularExpressions;

namespace RackUp.P2p;

/// <summary>시험용: 공개 중계 · STUN 없이 이 PC 안에서만</summary>
public static class P2pEnv { public static readonly string Broker = Environment.GetEnvironmentVariable("RACKUP_BROKER"); public static readonly bool Loop = Environment.GetEnvironmentVariable("RACKUP_P2P_LOOPBACK") == "1"; }

/// <summary>받는 쪽: 코드의 방에서 기다리다 offer 가 오면 구멍을 뚫고 웹 문으로 이어 줌</summary>
public sealed class Listener(Func<string> name, Func<int> port)
{
    CancellationTokenSource _cts; readonly List<Tunnel> _t = new(); readonly Dictionary<string, DateTime> _seen = new(); readonly List<Mqtt> _mq = new(); public string Error = "";
    public int Brokers { get { lock (_mq) return _mq.Count; } } public int Active { get { lock (_t) return _t.Count(x => !x.Dead && x.Path != null); } }
    public void Start(string code) { Stop(); var secret = Code.Parse(code); if (secret == null) return; Tunnel.MapPort = p => p == Tunnel.Web ? port() : p; var c = _cts = new(); foreach (var b in Mqtt.Brokers) _ = Task.Run(() => Listen(b, secret, c.Token)); }
    public void Stop() { _cts?.Cancel(); _cts = null; lock (_t) { foreach (var x in _t.ToList()) x.Dispose(); _t.Clear(); } }
    async Task Listen(string broker, byte[] secret, CancellationToken ct)
    {
        var topic = Code.Topic(secret); var key = Code.SealKey(secret);
        while (!ct.IsCancellationRequested)
        {
            Mqtt mq = null;
            try
            {
                mq = await Mqtt.ConnectTo(broker, ct); mq.Message += (tp, m) => { if (tp == topic) _ = Task.Run(async () => { try { await Offer(mq, key, topic, m, ct); } catch (Exception ex) { Log.Write("p2p offer: " + ex); } }); }; await mq.Subscribe(topic, ct); lock (_mq) _mq.Add(mq); Error = "";
                while (!ct.IsCancellationRequested && !mq.Closed) await Task.Delay(1000, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { } catch (Exception ex) { Error = ex.GetBaseException().Message; Log.Write("p2p " + new Uri(broker).Host + ": " + Error); }
            finally { if (mq != null) { lock (_mq) _mq.Remove(mq); mq.Dispose(); } } try { await Task.Delay(8000, ct); } catch { break; }
        }
    }
    async Task Offer(Mqtt mq, byte[] key, string topic, string text, CancellationToken ct)
    {
        var o = Json.TryObj(Code.Open(key, text) ?? ""); if (o?.Str("t") != "offer") return; var id = o.Str("id"); if (id == null || !Regex.IsMatch(id, "^[A-Za-z0-9_-]{8,40}$") || Math.Abs(U.Now - o.Long("at")) > 120) return;
        lock (_seen) { foreach (var k in _seen.Where(x => (DateTime.UtcNow - x.Value).TotalMinutes > 5).Select(x => x.Key).ToList()) _seen.Remove(k); if (!_seen.TryAdd(id, DateTime.UtcNow)) return; }   // 되풀이한 요청 무시
        byte[] n1; try { n1 = Code.UnB64(o.Str("n", "")); } catch { return; } if (n1.Length != 16) return; var t = new Tunnel(id, p => p == Tunnel.Web, p => false) { PeerName = U.Clean(o.Str("name"), 40) };
        try
        {
            var mine = t.Gather(1200); var n2 = Code.Rand(16); lock (_t) { _t.RemoveAll(x => x.Dead); while (_t.Count >= 6) { var old = _t[0]; _t.RemoveAt(0); old.Dispose(); } _t.Add(t); }
            t.Start(Code.SessionKey(key, n1, n2), o.Strs("c")); var r = Code.Seal(key, new Obj("t", "answer", "n", Code.B64(n2), "c", mine, "name", name(), "nat", t.NatKind, "at", U.Now).ToString()); List<Mqtt> l; lock (_mq) l = _mq.ToList(); foreach (var m in l.Append(mq).Distinct()) try { await m.Publish(topic + "/" + id, r, ct); } catch { } Log.Write("p2p: request from " + t.PeerName);
        }
        catch (Exception ex) { Log.Write("p2p: " + ex.Message); t.Dispose(); }
    }
    public List<Obj> Tunnels() { lock (_t) return _t.Where(x => !x.Dead).Select(x => new Obj("name", x.PeerName, "path", x.Path == null ? "" : Addr.IsPrivate(x.Path.Address) || IPAddress.IsLoopback(x.Path.Address) ? "lan" : "wan", "ms", x.Srtt < 0 ? null : Math.Round(x.Srtt), "in", x.BytesIn, "out", x.BytesOut)).ToList(); }
}

/// <summary>거는 쪽: 코드 → 이 PC 의 127.80.2.x:47600 으로 이어지는 통로 (앱이 여기에 https 로 접속하고 지문을 확인)</summary>
public static class Client
{
    sealed class L { public Tunnel T; public string Addr, Name; } static readonly Dictionary<string, L> _l = new(); static readonly SemaphoreSlim _one = new(1); static int _slot;
    public static object Open(string code, bool close)
    {
        code = Code.Normalize(code) ?? throw new Fail("args", RackUp.L.S("연결 코드가 맞지 않습니다.", "The connection code is not valid.")); if (close) { lock (_l) if (_l.Remove(code, out var o)) o.T.Dispose(); return new Obj("ok", true); }
        return Go(code).GetAwaiter().GetResult();
    }
    static async Task<object> Go(string code)
    {
        await _one.WaitAsync();
        try
        {
            lock (_l) if (_l.TryGetValue(code, out var h)) { if (!h.T.Dead) return new Obj("addr", h.Addr, "name", h.Name); _l.Remove(code); }
            var secret = Code.Parse(code); var topic = Code.Topic(secret); var key = Code.SealKey(secret); var id = Code.B64(Code.Rand(9)); var n1 = Code.Rand(16); var t = new Tunnel(id);
            try
            {
                var mine = t.Gather(1200); var offer = Code.Seal(key, new Obj("t", "offer", "id", id, "at", U.Now, "n", Code.B64(n1), "c", mine, "name", App.Demo ? "NAMU-LAPTOP" : Environment.MachineName).ToString()); var got = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously); using var cts = new CancellationTokenSource(10000); int bad = 0;
                var jobs = Mqtt.Brokers.Select(b => Task.Run(async () => { try { using var mq = await Mqtt.ConnectTo(b, cts.Token); mq.Message += (tp, m) => { if (tp == topic + "/" + id && Code.Open(key, m) is { } x) got.TrySetResult(x); }; await mq.Subscribe(topic + "/" + id, cts.Token); await Task.Delay(150, cts.Token); while (!got.Task.IsCompleted) { await mq.Publish(topic, offer, cts.Token); await Task.WhenAny(got.Task, Task.Delay(2500, cts.Token)); }   /* 상대가 막 켜지는 중일 수 있어 되풀이 (같은 번호는 한 번만 받아들임) */ } catch (OperationCanceledException) { } catch { Interlocked.Increment(ref bad); } })).ToArray();
                await Task.WhenAny(got.Task, Task.WhenAll(jobs)); cts.Cancel(); if (!got.Task.IsCompleted) throw new Fail("p2p", bad == jobs.Length ? RackUp.L.S("연결을 도와주는 중계 서버에 닿지 못했습니다.", "Could not reach the relay that helps devices meet.") : RackUp.L.S("상대 PC 가 답하지 않습니다. 켜져 있고 '연결 코드로 접속'이 켜져 있는지 확인하세요.", "The PC does not answer. Check that it is on and connection codes are enabled."));
                var a = Json.TryObj(got.Task.Result); if (a?.Str("t") != "answer") throw new Fail("p2p", "answer"); t.Start(Code.SessionKey(key, n1, Code.UnB64(a.Str("n", ""))), a.Strs("c")); for (int i = 0; i < 600 && t.Path == null && !t.Dead; i++) await Task.Delay(20);
                if (t.Path == null) throw new Fail("p2p", RackUp.L.S("서로 이어지는 길을 찾지 못했습니다. 이 인터넷에서는 Tailscale 을 쓰세요.", "No path was found between the two networks. Use Tailscale here."));
                for (int tries = 0; ; tries++) { var ip = new IPAddress(new byte[] { 127, 80, 2, (byte)(Interlocked.Increment(ref _slot) % 250 + 1) }); try { t.OpenLocal(ip, 47600); var l = new L { T = t, Addr = ip + ":47600", Name = U.Clean(a.Str("name"), 40) }; lock (_l) _l[code] = l; return new Obj("addr", l.Addr, "name", l.Name); } catch (System.Net.Sockets.SocketException) when (tries < 3) { } }
            }
            catch { t.Dispose(); throw; }
        }
        finally { _one.Release(); }
    }
    public static void CloseAll() { lock (_l) { foreach (var x in _l.Values) x.T.Dispose(); _l.Clear(); } }
}
