// 다른 PC 목록과 지켜보기: 켜짐 · 꺼짐 · 다시 시작 · 절전 · 알 수 없음.
//  상대 RackUp 의 /api/watch 에 걸어 두고 기다린다 (중간 서버 없음). 꺼지기 전에 상대가 말해 주면 확실하고, 말없이 끊기면 핑 · ARP · 내 네트워크를 보고 아는 만큼만 말함.
//  인증서 지문이 등록할 때와 다르면 아무 말도 하지 않고 끊음.
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace RackUp;

public sealed class Peer
{
    public string Id, Name, Addr = "", Fp = "", Mac = "", Group = "", Code = "", Tok = "", Ses = "", CodeRaw, TokRaw; public bool MacSet, TellOff = true, TellOn = true, TellRestart = true;
    public string State = "new", Said, Note = ""; public bool Sure; public long Since, Boot, Seen; public List<Obj> Hist = new(); public string Pin; public CancellationTokenSource Cts; public readonly SemaphoreSlim Now = new(0, 1);
    public Obj ToObj(bool store, bool full)
    {
        var o = new Obj("id", Id, "name", Name, "group", Group, "state", State, "sure", Sure, "said", Said, "note", Note, "since", Since, "boot", Boot, "seen", Seen, "p2p", Code.Length > 0 && Addr.Length == 0, "canWake", Mac.Length > 0, "hist", Hist.TakeLast(store ? 100 : 30).Cast<object>().ToList());
        if (full || store) { o["addr"] = Addr; o["fp"] = Fp; o["mac"] = Mac; o["macSet"] = MacSet; o["tellOff"] = TellOff; o["tellOn"] = TellOn; o["tellRestart"] = TellRestart; o["hasCode"] = Code.Length > 0; } o["linked"] = Tok.Length > 0; if (store) { o["code"] = Code.Length > 0 ? Vault.Seal(Code) : CodeRaw ?? ""; o["tok"] = Tok.Length > 0 ? Vault.Seal(Tok) : TokRaw ?? ""; } return o;
    }
    /// <summary>지금 풀 수 없는 값은 지우지 않고 잠긴 채로 들고 있음</summary>
    static string Shut(string s) => s.Length > 0 && Vault.Open(s) == null ? s : null;
    public static Peer From(Obj o) => new() { Id = o.Str("id"), Name = o.Str("name", ""), Addr = o.Str("addr", ""), Fp = o.Str("fp", ""), Mac = o.Str("mac", ""), MacSet = o.Bool("macSet"), Group = o.Str("group", ""), Code = Vault.Open(o.Str("code", "")) ?? "", CodeRaw = Shut(o.Str("code", "")), Tok = Vault.Open(o.Str("tok", "")) ?? "", TokRaw = Shut(o.Str("tok", "")), TellOff = o.Bool("tellOff", true), TellOn = o.Bool("tellOn", true), TellRestart = o.Bool("tellRestart", true), State = o.Str("state", "new"), Said = o.Str("said"), Sure = o.Bool("sure"), Since = o.Long("since"), Boot = o.Long("boot"), Seen = o.Long("seen"), Hist = o.List("hist")?.OfType<Obj>().ToList() ?? new() };
}

public sealed class Peers(Host h)
{
    readonly List<Peer> _l = new(); string P => Path.Combine(App.DataDir, "peers.json"); volatile bool _stop;
    public void Start() { if (Demo.On) { lock (_l) _l.AddRange(DemoPeers()); return; } Store.Read(P, t => { var l = ((List<object>)Json.Parse(t)).OfType<Obj>().Select(Peer.From).ToList(); lock (_l) { _l.Clear(); _l.AddRange(l); } }); foreach (var p in _l) Go(p); }
    public void Stop() { _stop = true; lock (_l) foreach (var p in _l) p.Cts?.Cancel(); if (_l.Count > 0) Save(); }
    readonly object _sv = new();
    void Save() { if (Demo.On) return; try { lock (_sv) { string t; lock (_l) t = Json.Write(_l.Select(p => (object)p.ToObj(true, true)).ToList()); Store.Write(P, t); } } catch (Exception ex) { Log.Write("peers: " + ex.Message); } }
    Peer Get(string id) { lock (_l) return _l.FirstOrDefault(x => x.Id == id) ?? throw new Fail("gone", L.S("목록에 없는 PC 입니다.", "That PC is not in the list.")); }
    public List<Obj> List(bool full) { lock (_l) return _l.OrderBy(x => x.Group).ThenBy(x => x.Name).Select(x => x.ToObj(false, full)).ToList(); }

    // ── 등록 ──
    /// <summary>주소 · 연결 코드 · rackup://pair 링크를 살펴봄. 저장하지 않고 이름과 지문만 돌려줌</summary>
    public object Look(string text)
    {
        text = (text ?? "").Trim(); if (Demo.On) return new Obj("name", "NAMU-NAS", "addr", "192.168.0.30:47600", "fp", string.Join(":", Enumerable.Range(0, 32).Select(i => (i * 37 % 256).ToString("X2"))), "known", false);
        if (text.StartsWith("rackup://pair", StringComparison.OrdinalIgnoreCase))
        {
            var q = new Dictionary<string, string>(); foreach (var kv in text[(text.IndexOf('?') + 1)..].Split('&')) { int i = kv.IndexOf('='); if (i > 0) q[kv[..i]] = Uri.UnescapeDataString(kv[(i + 1)..]); } var fp = Norm(q.GetValueOrDefault("fp")); if (fp.Length != 64) throw new Fail("args", L.S("연결 링크가 맞지 않습니다.", "The link is not valid.")); var pin = new string((q.GetValueOrDefault("pin") ?? "").Where(char.IsAsciiDigit).Take(12).ToArray()); string code = P2p.Code.Normalize(q.GetValueOrDefault("c")) ?? ""; Exception last = null;
            foreach (var a in (q.GetValueOrDefault("h") ?? "").Split(',').Take(6)) if (a.Length > 0) try { var (host, port) = Split(a); var (o, got) = Hello(host, port); if (got != fp) { last = new Fail("cert", L.S("링크에 적힌 PC 와 인증서 지문이 다릅니다. 연결하지 마세요.", "The certificate does not match the link. Do not connect.")); continue; } return new Obj("name", U.Clean(o.Str("name"), 40), "addr", $"{Show(host)}:{port}", "fp", Pretty(got), "sure", true, "pin", pin, "code", code, "known", Known(got)); } catch (Exception ex) { last = ex; }
            if (code.Length > 0) return new Obj("name", U.Clean(q.GetValueOrDefault("n"), 40), "addr", "", "fp", Pretty(fp), "sure", true, "pin", pin, "code", code, "known", Known(fp)); throw last as Fail ?? NoAnswer();
        }
        if (P2p.Code.Normalize(text) is { } c)
        {
            var r = (Obj)P2p.Client.Open(c, false); var (host, port) = Split(r.Str("addr")); var (o, got) = Hello(host, port); return new Obj("name", U.Clean(o.Str("name"), 40) is { Length: > 0 } n ? n : r.Str("name"), "addr", "", "code", c, "fp", Pretty(got), "known", Known(got));
        }
        { var (host, port) = Split(text); var (o, got) = Hello(host, port); return new Obj("name", U.Clean(o.Str("name"), 40), "addr", $"{Show(host)}:{port}", "fp", Pretty(got), "known", Known(got)); }
    }
    static Fail NoAnswer() => new("net", L.S("그 주소에서 RackUp 이 답하지 않습니다. 그 PC 에서 원격 접속과 방화벽을 확인하세요.", "RackUp does not answer at that address. Check remote access and the firewall on that PC."));
    static string Show(string host) => host.Contains(':') ? "[" + host + "]" : host;
    bool Known(string fp) { lock (_l) return _l.Any(x => x.Fp == fp); }
    static string Norm(string f) => new string((f ?? "").Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant(); static string Pretty(string f) => string.Join(":", Enumerable.Range(0, f.Length / 2).Select(i => f.Substring(i * 2, 2)));
    public static (string host, int port) Split(string s)
    {
        s = (s ?? "").Trim(); if (s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) s = s[8..]; s = s.Split('/', '?', '#')[0]; if (s.Contains('@') || !Uri.TryCreate("https://" + s, UriKind.Absolute, out var u) || Uri.CheckHostName(u.IdnHost.Trim('[', ']')) == UriHostNameType.Unknown) throw new Fail("args", L.S("주소가 맞지 않습니다. 192.168.0.10:47600 처럼 넣으세요.", "That is not a valid address. Enter it like 192.168.0.10:47600.")); int port = System.Text.RegularExpressions.Regex.IsMatch(s, @":\d+$") && !(s.Count(c => c == ':') > 1 && !s.Contains(']')) ? u.Port : 47600; return (u.IdnHost.Trim('[', ']'), port);
    }
    public object Set(Obj a)
    {
        Peer p; bool nw = a.Str("id") == null; if (nw) { lock (_l) if (_l.Count >= 60) throw new Fail("args", "60"); p = new Peer { Id = U.B64(U.Rand(9)) }; } else p = Get(a.Str("id"));
        if (a.Has("addr") && a.Str("addr") != p.Addr || nw) { var ad = a.Str("addr", ""); if (ad.Length > 0) { var (host, port) = Split(ad); ad = $"{Show(host)}:{port}"; } var fp = nw || a.Has("fp") ? Norm(a.Str("fp")) : p.Fp; if (fp.Length != 64) throw new Fail("args", L.S("인증서 지문을 확인하지 않았습니다.", "The certificate fingerprint was not checked.")); if (p.Fp != fp) { p.Tok = p.Ses = ""; p.TokRaw = null; } p.Addr = ad; p.Fp = fp; }
        if (a.Has("code")) { p.Code = P2p.Code.Normalize(a.Str("code")) ?? ""; p.CodeRaw = null; } if (p.Addr.Length == 0 && p.Code.Length == 0) throw new Fail("args", "addr"); if (a.Str("name") is { } n || nw) p.Name = U.Clean(a.Str("name"), 40) is { Length: > 0 } x ? x : p.Addr; if (a.Has("group")) p.Group = U.Clean(a.Str("group"), 30); if (a.Has("mac")) { p.Mac = a.Str("mac", "").Trim().Length == 0 ? "" : string.Join(":", NetTools.ParseMac(a.Str("mac")).Select(b => b.ToString("X2"))); p.MacSet = p.Mac.Length > 0; }
        p.TellOff = a.Bool("tellOff", p.TellOff); p.TellOn = a.Bool("tellOn", p.TellOn); p.TellRestart = a.Bool("tellRestart", p.TellRestart); if (a.Str("pin") is { Length: > 3 and < 13 } pin && pin.All(char.IsAsciiDigit)) p.Pin = pin; if (nw) lock (_l) _l.Add(p); Save(); Go(p); Fire(p); return p.ToObj(false, true);
    }
    public object Del(string id) { var p = Get(id); if (p.Tok.Length > 0 && p.State == "on") Unlink(id); p.Cts?.Cancel(); lock (_l) _l.Remove(p); Save(); h.Fire("peer", new Obj("id", id, "gone", true)); return new Obj("ok", true); }
    public object Wake(string id) { var p = Get(id); if (p.Mac.Length == 0) throw new Fail("args", L.S("이 PC 의 MAC 주소를 아직 모릅니다. 켜져 있을 때 한 번 연결되면 저절로 알게 되고, 직접 넣을 수도 있습니다.", "The MAC address of this PC is not known yet. It is learned once the PC is on, or you can enter it.")); var r = Demo.On ? new Obj("sent", 1) : NetTools.Wake(p.Mac); Poke(p); return r; }
    public object Check(string id) { var p = Get(id); Poke(p); return p.ToObj(false, false); }
    static void Poke(Peer p) { try { p.Now.Release(); } catch (SemaphoreFullException) { } }
    /// <summary>앱이 창을 열 때: 주소와 지문. 연결 코드로 등록한 PC 는 이때 통로를 만듦</summary>
    public object Open(string id)
    {
        var p = Get(id); var pin = p.Pin; p.Pin = null; string hash = pin != null ? "#p=" + pin : ""; string origin = "https://" + p.Addr; if (p.Addr.Length == 0 || p.State is not "on" && p.Code.Length > 0) { if (p.Code.Length > 0) try { origin = "https://" + ((Obj)P2p.Client.Open(p.Code, false)).Str("addr"); } catch (Fail) when (p.Addr.Length > 0) { } }
        return new Obj("origin", origin, "fp", Pretty(p.Fp), "name", p.Name, "hash", hash);
    }

    // ── 앱 연결: 그 PC 에서 만든 PIN 으로 '기억한 기기'가 되어, 허락받은 만큼만 묻고 시킴 ──
    public List<(string id, string name, string state, bool linked)> Linked() { lock (_l) return _l.OrderBy(x => x.Group).ThenBy(x => x.Name).Select(x => (x.Id, x.Name, x.State, x.Tok.Length > 0)).ToList(); }
    public string NameOf(string id) => Get(id).Name;
    public object Link(string id, string pin)
    {
        var p = Get(id); if (p.Addr.Length == 0) throw new Fail("args", L.S("연결 코드로만 등록한 PC 는 앱을 이어 볼 수 없습니다. 주소를 넣어 주세요.", "A PC added only by connection code cannot be linked. Enter its address.")); pin = new string((pin ?? "").Where(char.IsAsciiDigit).Take(12).ToArray()); if (pin.Length < 4) throw new Fail("args", L.S("그 PC 에서 만든 PIN 을 넣으세요.", "Enter the PIN made on that PC."));
        var r = Post(p, "/api/auth/pin", new Obj("pin", pin, "name", "RackUp · " + h.Cfg.ShownName), null); if (r.Str("device") is not { Length: > 0 } t) { throw new Fail("once", L.S("한 번만 쓰는 PIN 입니다. 그 PC 에서 '이 기기는 계속 묻지 않음'으로 PIN 을 만드세요.", "That PIN is for one session. Make one with “Never ask this device again”.")); } p.Tok = t; p.Ses = r.Str("session"); Save(); Fire(p); var me = r.Sub("me"); return new Obj("ok", true, "role", me?.Str("role"), "apps", me?.Bool("apps") == true);
    }
    public object Unlink(string id) { var p = Get(id); if (p.Tok.Length > 0) try { if (p.Ses.Length == 0) Login(p); Post(p, "/api/auth/logout", new Obj("forget", true), p.Ses); } catch { } p.Tok = p.Ses = ""; p.TokRaw = null; Save(); Fire(p); return new Obj("ok", true); }
    void Login(Peer p) { try { p.Ses = Post(p, "/api/auth/device", new Obj("device", p.Tok), null).Str("session") ?? ""; } catch (Fail f) when (f.Code == "login") { throw new Fail("unlinked", L.S("그 PC 에서 이 PC 의 연결을 지웠습니다. 다시 이으세요.", "That PC forgot this one. Link it again.")); } }
    /// <summary>이어 둔 PC 에 일 하나를 물음. 세션이 끝났으면 한 번 다시 들어감</summary>
    public object Ask(string id, string op, Obj a)
    {
        var p = Get(id); if (p.Tok.Length == 0) throw new Fail("unlinked", L.S("아직 앱을 잇지 않은 PC 입니다.", "This PC is not linked yet.")); if (p.Ses.Length == 0) Login(p); try { return Post(p, "/api/op/" + op, a, p.Ses)["data"]; } catch (Fail f) when (f.Code == "login") { Login(p); return Post(p, "/api/op/" + op, a, p.Ses)["data"]; }
        catch (Fail f) when (f.Code == "need_proof") { throw new Fail("proof", L.S("그 PC 가 암호를 다시 묻게 되어 있습니다. 그 PC 를 직접 열어 하세요.", "That PC asks for the password again. Open that PC to do this.")); } catch (Fail f) when (f.Code == "no_op") { throw new Fail("old", L.S("그 PC 의 RackUp 이 오래된 버전입니다. 업데이트하세요.", "RackUp on that PC is older. Update it.")); }
    }
    static Obj Post(Peer p, string path, Obj body, string ses)
    {
        bool wrong = false; using var c = Http(p.Fp, g => wrong = g != p.Fp, 70, 8 << 20); try
        {
            using var q = new HttpRequestMessage(HttpMethod.Post, $"https://{p.Addr}{path}") { Content = new StringContent(Json.Write(body), System.Text.Encoding.UTF8, "application/json") }; q.Headers.Add("X-MN-App", "1"); q.Headers.Add("X-Lang", L.Lang); if (!string.IsNullOrEmpty(ses)) q.Headers.Authorization = new("Bearer", ses);
            using var r = c.Send(q); using var s = new StreamReader(r.Content.ReadAsStream()); var o = Json.TryObj(s.ReadToEnd()) ?? throw NoAnswer(); if (o.Bool("ok") != true) throw new Fail(o.Str("code", "error"), U.Clean(o.Str("error"), 300)); return o;
        }
        catch (Exception ex) when (ex is not Fail) { throw wrong ? new Fail("cert", L.S("인증서가 등록할 때와 달라 말을 걸지 않았습니다.", "The certificate differs from the saved one, so it was not contacted.")) : NoAnswer(); }
    }

    // ── 말 걸기 ──
    static HttpClient Http(string fp, Action<string> saw, int secs, int max = 65536) => new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(4), PooledConnectionLifetime = TimeSpan.FromMinutes(5), SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = (_, c, _, _) => { if (c == null) return false; var g = Convert.ToHexString(SHA256.HashData(c.GetRawCertData())); saw?.Invoke(g); return fp == null || g == fp; } } }) { Timeout = TimeSpan.FromSeconds(secs), MaxResponseContentBufferSize = max };
    static (Obj o, string fp) Hello(string host, int port)
    {
        string got = null; using var c = Http(null, g => got = g, 8); try { using var q = new HttpRequestMessage(HttpMethod.Get, $"https://{Show(host)}:{port}/api/hello"); using var r = c.Send(q); using var s = new StreamReader(r.Content.ReadAsStream()); var o = Json.TryObj(s.ReadToEnd()); if (o?.Str("app") != "RackUp" || got == null) throw new Fail("net", L.S("그 주소에 있는 것은 RackUp 이 아닙니다.", "That is not RackUp.")); return (o, got); } catch (Exception ex) when (ex is not Fail) { throw NoAnswer(); }
    }
    void Go(Peer p) { p.Cts?.Cancel(); if (_stop || p.Addr.Length == 0) return; var c = p.Cts = new(); _ = Task.Run(() => Loop(p, c.Token)); }
    async Task Loop(Peer p, CancellationToken ct)
    {
        bool wrong = false; using var http = Http(p.Fp, g => wrong = g != p.Fp, 45); int seq = -1, miss = 0, fast = 0; var addr = p.Addr;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                wrong = false; long asked = Environment.TickCount64; using var r = await http.GetAsync($"https://{addr}/api/watch?n={seq}", ct); var o = Json.TryObj(await r.Content.ReadAsStringAsync(ct)); if (r.StatusCode == HttpStatusCode.TooManyRequests) { await Wait(p, 10000, ct); continue; }
                if (o?.Has("boot") != true) { if (o?.Str("code") is "off" or "no_op" or "login") { Set(p, "on", true, "", 0, null); await Wait(p, 30000, ct); continue; } throw new IOException("watch"); }
                miss = 0; seq = o.Int("n"); var going = o.Str("going"); if (going != null) { p.Said = going; Set(p, going switch { "restart" => "restarting", "sleep" => "sleep", "app" => "app", _ => "stopping" }, true, "", o.Long("boot"), going); await Wait(p, 1500, ct); continue; }
                p.Seen = U.Now; Set(p, "on", true, "", o.Long("boot"), null); if (!p.MacSet) Learn(p);
                if (Environment.TickCount64 - asked > 1000) fast = 0; else if (++fast > 3) await Wait(p, 3000, ct);   // 기다리지 않고 곧바로 답하는 상대(고장 · 다른 프로그램)에게 쉼 없이 되묻지 않게
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                seq = -1; if (wrong) { Set(p, "cert", true, "", 0, null); await Wait(p, 60000, ct); continue; }
                miss++; if (miss < 3 && p.State == "on") { await Wait(p, Quick ? 300 : 3000, ct); continue; } Judge(p); if (miss == 3) Log.Write($"peer {p.Id}: {p.State} ({ex.GetBaseException().Message})"); await Wait(p, Quick ? 500 : miss < 60 ? 8000 : 20000, ct);
            }
        }
    }
    static async Task Wait(Peer p, int ms, CancellationToken ct) { try { await p.Now.WaitAsync(ms, ct); } catch (OperationCanceledException) { } }
    static readonly string Fake = Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" ? Environment.GetEnvironmentVariable("RACKUP_TEST_NET") : null; static bool Quick => Fake != null;

    /// <summary>대답이 없을 때: 상대가 남긴 말 → 내 네트워크 → 핑 · ARP 순서로 아는 만큼만</summary>
    void Judge(Peer p)
    {
        if (p.Said is "shutdown" or "off") { Set(p, "off", true, "", 0, null); return; } if (p.Said == "sleep") { Set(p, "sleep", true, "", 0, null); return; }
        if (p.Said == "restart") { Set(p, U.Now - p.Since > 900 ? "off" : "restarting", U.Now - p.Since <= 900, "", 0, null); return; }
        var s = Fake != null ? (File.Exists(Fake) ? File.ReadAllText(Fake).Trim() : "alive") : Reach(p.Addr); if (s == "self") { Set(p, "nonet", true, "", 0, null); return; } if (s == "alive") Set(p, "app", true, "", 0, null); else Set(p, "off", false, "", 0, null);
    }
    static string Reach(string addr)
    {
        var (host, _) = Split(addr); IPAddress ip = null; try { ip = IPAddress.TryParse(host, out var a) ? a : Dns.GetHostAddresses(host).FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork); } catch { }
        if (ip != null) { try { using var g = new Ping(); for (int i = 0; i < 2; i++) if (g.Send(ip, 1200).Status == IPStatus.Success) return "alive"; } catch { } if (Arp(ip) != null) return "alive"; }
        // 내 쪽이 끊긴 것인지: 연결된 어댑터가 없거나 공유기도 답하지 않음
        try { var gw = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(x => x.Address).Where(x => x.AddressFamily == AddressFamily.InterNetwork && !x.Equals(IPAddress.Any)).Distinct().ToList(); if (gw.Count == 0) return "self"; if (!gw.Any(x => Arp(x) != null || Pinged(x))) return "self"; } catch { } return "silent";
    }
    static bool Pinged(IPAddress a) { try { using var g = new Ping(); return g.Send(a, 1200).Status == IPStatus.Success; } catch { return false; } }
    [DllImport("iphlpapi.dll")] static extern int SendARP(uint dst, uint src, byte[] mac, ref int len);
    /// <summary>같은 네트워크의 기기에 직접 물어 MAC 을 받음 (방화벽이 핑을 막아도 답함). 다른 네트워크면 null</summary>
    static string Arp(IPAddress ip)
    {
        if (!App.Win || ip.AddressFamily != AddressFamily.InterNetwork || !SameNet(ip)) return null; try { var m = new byte[6]; int n = 6; return SendARP(BitConverter.ToUInt32(ip.GetAddressBytes()), 0, m, ref n) == 0 && n == 6 && m.Any(b => b != 0) ? string.Join(":", m.Select(b => b.ToString("X2"))) : null; } catch { return null; }
    }
    static bool SameNet(IPAddress ip) => NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).SelectMany(n => n.GetIPProperties().UnicastAddresses).Any(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.PrefixLength is > 0 and < 32 && !u.Address.Equals(ip) && Addr.InCidr(ip, new IPNetwork(new IPAddress(BitConverter.GetBytes(BitConverter.ToUInt32(u.Address.GetAddressBytes()) & BitConverter.ToUInt32(u.IPv4Mask.GetAddressBytes()))), u.PrefixLength).ToString()));
    void Learn(Peer p) { try { if (IPAddress.TryParse(Split(p.Addr).host, out var ip) && Arp(ip) is { } m && m != p.Mac) { p.Mac = m; Save(); } } catch { } }

    // ── 상태가 바뀔 때 ──
    void Set(Peer p, string st, bool sure, string note, long boot, string said)
    {
        if (!_known.Contains(st)) return; long now = U.Now; var was = p.State; long since = p.Since; bool rebooted = boot > 0 && p.Boot > 0 && Math.Abs(boot - p.Boot) > 60;
        if (st == "on" && boot == 0) { if (was == "on") return; } if (was == st && p.Sure == sure && !rebooted) { return; } var told = p.Said; if (st == "on") p.Said = null; if (boot > 0 && st == "on") p.Boot = boot; p.State = st; p.Sure = sure; p.Note = note; if (was != st || rebooted) p.Since = now;
        string kind = null; bool fresh = was is "new" or "cert" || since == 0;
        if (st == "on") { kind = rebooted ? told == "shutdown" || was == "off" && now - since > 900 ? "on" : "restart" : was is "off" or "app" ? "back" : was == "sleep" ? "wake" : null; if (kind == "back") sure = boot > 0; } else if (st == "off") kind = "off"; else if (st == "sleep") kind = "sleep"; else if (st == "app") kind = "app"; else if (st == "cert") kind = "cert";
        if (kind != null && !fresh) { p.Hist.Add(new Obj("t", now, "kind", kind, "sure", sure, "down", kind is "on" or "restart" or "back" or "wake" && since > 0 ? now - since : null, "boot", rebooted ? boot : null)); if (p.Hist.Count > 100) p.Hist.RemoveRange(0, 30); if (!(kind == "back" && was == "app")) Tell(p, kind, sure, now - since); }
        Save(); Fire(p);
    }
    static readonly HashSet<string> _known = new() { "new", "on", "off", "sleep", "restarting", "stopping", "app", "nonet", "cert" };
    void Fire(Peer p) => h.Fire("peer", new Obj("id", p.Id, "state", p.State));
    void Tell(Peer p, string kind, bool sure, long down)
    {
        h.Rules?.On("peer", new Obj("pc", p.Id, "state", kind is "wake" or "back" ? "on" : kind, "body", p.Name));
        var n = p.Name; var (on, lv, t, b) = kind switch
        {
            "off" => (p.TellOff, "warn", sure ? L.S($"{n}: 꺼졌습니다", $"{n} was turned off") : L.S($"{n}: 응답이 없습니다", $"{n} stopped answering"), sure ? L.S("끄기 전에 알려 왔습니다.", "It said so before going down.") : L.S("꺼졌거나 그 PC 의 네트워크가 끊겼습니다. 여기서는 둘을 구별할 수 없습니다.", "It is off or its network is down. The two cannot be told apart from here.")),
            "restart" => (p.TellRestart, "info", L.S($"{n}: 다시 시작됐습니다", $"{n} restarted"), L.S($"{U.Dur(down)} 만에 다시 연결됐습니다.", $"Back after {U.Dur(down)}.")), "on" => (p.TellOn, "info", L.S($"{n}: 켜졌습니다", $"{n} is on"), ""), "wake" => (p.TellOn, "info", L.S($"{n}: 절전에서 깨어났습니다", $"{n} woke up"), ""),
            "back" => (p.TellOn, "info", L.S($"{n}: 다시 연결됐습니다", $"{n} is reachable again"), sure ? L.S("PC 는 꺼지지 않았고 연결만 끊겼던 것입니다.", "The PC was on all along. Only the connection was lost.") : ""), "sleep" => (p.TellOff, "info", L.S($"{n}: 절전에 들어갔습니다", $"{n} went to sleep"), ""), "cert" => (true, "bad", L.S($"{n}: 인증서가 바뀌었습니다", $"{n}: the certificate changed"), L.S("다른 PC 이거나 누군가 끼어든 것일 수 있어 연결하지 않았습니다.", "It may be another PC or someone in between. Not connected.")), _ => (false, "", "", "")
        }; if (on) h.Alerts?.Now("peer:" + p.Id + ":" + kind + ":" + U.Now / 20, lv, t, b, "peers");
    }
    static List<Peer> DemoPeers()
    {
        long n = U.Now, D = 86400; string F = new('A', 64); List<Obj> H(params object[] a) { var l = new List<Obj>(); for (int i = 0; i + 1 < a.Length; i += 2) l.Add(new Obj("t", n - Convert.ToInt64(a[i]), "kind", a[i + 1], "sure", true)); return l; } return new()
        {
            new() { Id = "demo1", Name = "NAMU-NAS", Addr = "192.168.0.30:47600", Fp = F, Mac = "00:11:32:AA:10:01", Group = L.S("집", "Home"), State = "on", Sure = true, Since = n - 9 * D, Boot = n - 9 * D, Seen = n, Hist = H(9 * D, "restart") }, new() { Id = "demo2", Name = L.S("거실 PC", "Living room PC"), Addr = "192.168.0.41:47600", Fp = F, Mac = "00:11:32:AA:10:02", Group = L.S("집", "Home"), State = "off", Sure = true, Since = n - 4 * 3600, Boot = n - D, Seen = n - 4 * 3600, Hist = H(D, "on", 4 * 3600, "off") },
            new() { Id = "demo3", Name = L.S("작업실 서버", "Studio server"), Addr = "100.101.102.110:47600", Fp = F, Mac = "", Group = L.S("작업실", "Studio"), State = "off", Sure = false, Since = n - 700, Boot = n - 20 * D, Seen = n - 720, Hist = H(700, "off") }, new() { Id = "demo4", Name = "NAMU-LAPTOP", Addr = "192.168.0.52:47600", Fp = F, Mac = "00:11:32:AA:10:04", Group = L.S("집", "Home"), State = "sleep", Sure = true, Since = n - 5400, Boot = n - 3 * D, Seen = n - 5400, Hist = H(5400, "sleep") },
        };
    }
}
