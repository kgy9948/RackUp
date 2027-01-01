// 지켜볼 곳: 주소 하나가 살아 있는지 정한 간격으로 두드려 봄 (포트 · 웹 · 핑). 응답 시간 · 지난 30일의 비율 · 끊긴 때 · 인증서 기한.
//  상대가 보낸 내용은 읽지도 보여 주지도 않음: 답이 있었는지와 몇 초 걸렸는지만. 더하기 · 바꾸기는 관리자만. 하나도 없으면 아무 일도 하지 않음.
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;

namespace RackUp;

public sealed class Spots(Host h) : IDisposable
{
    static readonly bool Quick = Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" && Environment.GetEnvironmentVariable("RACKUP_TEST_QUICK") == "1"; static long Tick => Environment.TickCount64;
    sealed class St { public string State = "new", Why = ""; public long Since, At, Cert; public double Ms = -1; public int Miss; public long Next, Lag; public bool Busy; public List<Obj> Days = new(), Hist = new(); }
    readonly Dictionary<string, St> _s = new(); readonly object _lk = new(); Thread _t; volatile bool _stop; readonly AutoResetEvent _wake = new(false); bool _dirty; long _saved; string P => Path.Combine(App.DataDir, "spots.json");
    List<Obj> Items => h.Cfg.Spots.List("items")?.OfType<Obj>().ToList() ?? new(); St Of(string id) { lock (_lk) { if (!_s.TryGetValue(id, out var s)) _s[id] = s = new(); return s; } }

    static Obj One(Obj o)
    {
        var id = U.Cut(o.Str("id", ""), 40); var k = o.Str("kind"); var host = (o.Str("host") ?? "").Trim(); int port = o.Int("port"); var url = (o.Str("url") ?? "").Trim(); if (k == "web") { if (url.Length > 500 || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.UserInfo.Length > 0) return null; host = u.IdnHost; port = u.Port; url = u.GetLeftPart(UriPartial.Query); } else if (k is not ("tcp" or "ping") || host.Length > 253 || Uri.CheckHostName(host.Trim('[', ']')) == UriHostNameType.Unknown || k == "tcp" && port is < 1 or > 65535) return null; else { host = host.Trim('[', ']'); url = ""; if (k == "ping") port = 0; }
        var n = U.Clean(o.Str("name"), 40); return new Obj("id", id, "name", n.Length > 0 ? n : k == "tcp" ? host + ":" + port : host, "kind", k, "host", host, "port", port, "url", url, "mins", Math.Clamp(o.Int("mins", 5), 1, 1440), "on", o.Bool("on", true), "tell", o.Bool("tell", true), "self", o.Bool("self"));
    }
    public static Obj Clean(Obj o) => new("items", (o.List("items") ?? new()).OfType<Obj>().Select(One).Where(x => x?.Str("id").Length > 0).DistinctBy(x => x.Str("id")).Take(40).Cast<object>().ToList());
    void Keep(List<Obj> l) { h.Cfg.Spots = Clean(new Obj("items", l.Cast<object>().ToList())); h.Cfg.Save(); Run(); _wake.Set(); h.Fire("spot", new Obj("changed", true)); }

    public object Set(Obj a)
    {
        var it = One(a) ?? throw new Fail("args", a.Str("kind") == "web" ? L.S("http:// 나 https:// 로 시작하는 주소를 넣으세요.", "Enter an address that starts with http:// or https://.") : a.Str("kind") == "tcp" ? L.S("주소와 1 ~ 65535 사이의 포트를 넣으세요.", "Enter an address and a port between 1 and 65535.") : L.S("주소가 맞지 않습니다.", "That is not a valid address.")); var l = Items;
        if (it.Str("id").Length == 0) { if (l.Count >= 40) throw new Fail("args", L.S("40곳까지 지켜볼 수 있습니다.", "You can watch up to 40 places.")); it["id"] = U.B64(U.Rand(6)); l.Add(it); } else { int i = l.FindIndex(x => x.Str("id") == it.Str("id")); if (i < 0) throw new Fail("gone", L.S("이미 지운 것입니다.", "It was already deleted.")); bool same = l[i].Str("kind") == it.Str("kind") && l[i].Str("host") == it.Str("host") && l[i].Int("port") == it.Int("port") && l[i].Str("url") == it.Str("url"); l[i] = it; if (!same) lock (_lk) _s.Remove(it.Str("id")); }
        Of(it.Str("id")).Next = 0; Keep(l); return new Obj("ok", true, "id", it["id"]);
    }
    public object Del(string id) { var l = Items; if (l.RemoveAll(x => x.Str("id") == id) == 0) throw new Fail("gone", L.S("이미 지운 것입니다.", "It was already deleted.")); lock (_lk) { _s.Remove(id); _dirty = true; } Keep(l); Save(); return new Obj("ok", true); }
    /// <summary>지금 한 번 두드려 봄 (기다렸다가 결과를 줌)</summary>
    public object Check(string id) { var it = Items.FirstOrDefault(x => x.Str("id") == id) ?? throw new Fail("gone", L.S("목록에 없습니다.", "Not in the list.")); if (!Demo.On) { var s = Of(id); lock (s) { if (s.Busy) throw new Fail("busy", L.S("지금 두드려 보는 중입니다.", "It is being checked right now.")); s.Busy = true; } Do(it, s); } return Row(it); }

    Obj Row(Obj it)
    {
        var s = Of(it.Str("id")); var o = new Obj(); foreach (var kv in it) o[kv.Key] = kv.Value; lock (_lk)
        {
            o["state"] = it.Bool("on") ? s.State : "off"; o["since"] = s.Since; o["at"] = s.At; o["ms"] = s.Ms < 0 ? null : Math.Round(s.Ms); o["why"] = s.State is "down" or "nonet" ? s.Why : null; if (s.Cert > 0) o["cert"] = s.Cert; long n = s.Days.Sum(d => d.Long("n")), ok = s.Days.Sum(d => d.Long("ok")); o["up"] = n > 0 ? Math.Floor(10000.0 * ok / n) / 100 : null; o["checks"] = n;
            o["days"] = s.Days.Select(d => (object)new Obj("d", d["d"], "pct", d.Long("n") > 0 ? Math.Floor(1000.0 * d.Long("ok") / d.Long("n")) / 10 : null, "ms", d.Long("ok") > 0 ? Math.Round(d.Num("ms") / d.Long("ok")) : null)).ToList(); o["hist"] = s.Hist.TakeLast(20).Reverse().Cast<object>().ToList();
        } return o;
    }
    public object List() { var l = Items.Select(Row).ToList(); return new Obj("items", l, "down", l.Count(x => x.Str("state") == "down")); }
    public List<(string id, string name)> Names() => Items.Select(x => (x.Str("id"), x.Str("name"))).ToList();
    /// <summary>끊기고 이어진 때 (그때 보기에서)</summary>
    public List<Obj> Past(string only = "") { var r = new List<Obj>(); foreach (var it in Items.Where(x => only == "" || x.Str("id") == only)) { var s = Of(it.Str("id")); lock (_lk) foreach (var x in s.Hist) r.Add(new Obj("t", x["t"], "kind", x["kind"], "text", x.Str("kind") == "down" ? L.S($"{it.Str("name")}: 답이 없음", $"{it.Str("name")} stopped answering") : L.S($"{it.Str("name")}: 다시 답함", $"{it.Str("name")} answers again") + (x.Long("down") > 0 ? L.S($" ({U.Dur(x.Long("down"))} 만에)", $" (after {U.Dur(x.Long("down"))})") : ""), "why", x["why"])); } return r; }

    // ── 돌기 ──
    public void Start()
    {
        if (Demo.On) { Seed(); return; } Store.Read(P, t => { var o = Json.ParseObj(t); lock (_lk) { _s.Clear(); foreach (var kv in o) if (kv.Value is Obj x) _s[kv.Key] = new() { State = x.Str("state") is "up" or "down" ? x.Str("state") : "new", Why = x.Str("why", ""), Since = x.Long("since"), At = x.Long("at"), Ms = x.Num("ms", -1), Cert = x.Long("cert"), Miss = x.Str("state") == "down" ? 2 : 0, Days = x.List("days")?.OfType<Obj>().ToList() ?? new(), Hist = x.List("hist")?.OfType<Obj>().ToList() ?? new() }; } }); Run();
    }
    void Run() { if (_t != null || Demo.On || _stop || !Items.Any(x => x.Bool("on"))) return; _t = new Thread(Loop) { IsBackground = true, Name = "spots", Priority = ThreadPriority.BelowNormal }; _t.Start(); }
    void Loop()
    {
        if (!Quick) _wake.WaitOne(5000); while (!_stop)
        {
            long next = Tick + 600000; try
            {
                bool may = h.Cfg.IsOn("network") && h.PLog?.Going is null; if (!may) next = Tick + 10000; else foreach (var it in Items.Where(x => x.Bool("on")))
                {
                    // 다음 때는 일을 시키기 전에 적음: 금방 끝난 일이 스스로 정한 때를 덮어쓰지 않게
                    var s = Of(it.Str("id")); if (s.Next <= Tick) { s.Next = Tick + 30000; bool go; lock (s) { go = !s.Busy; s.Busy = true; } if (go) _ = Task.Factory.StartNew(() => Do(it, s), TaskCreationOptions.LongRunning); } next = Math.Min(next, s.Next);
                }
                if (_dirty && Tick - _saved > 300000) Save();
            }
            catch (Exception ex) { Log.Write("spots: " + ex.Message); }
            _wake.WaitOne((int)Math.Clamp(next - Tick, Quick ? 50 : 500, 600000));
        }
    }
    public void Dispose() { _stop = true; _wake.Set(); _t?.Join(1500); if (_dirty) Save(); }
    void Save() { if (Demo.On) return; try { string t; lock (_lk) { _dirty = false; var ids = Items.Select(x => x.Str("id")).ToHashSet(); var o = new Obj(); foreach (var (k, s) in _s.Where(x => ids.Contains(x.Key))) o[k] = new Obj("state", s.State, "why", s.Why, "since", s.Since, "at", s.At, "ms", s.Ms, "cert", s.Cert, "days", s.Days, "hist", s.Hist); t = Json.Write(o); } Store.Write(P, t); _saved = Tick; } catch (Exception ex) { Log.Write("spots: " + ex.Message); } }

    static bool Net() { try { return NetworkInterface.GetAllNetworkInterfaces().Any(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count > 0); } catch { return true; } }
    /// <summary>한 번 두드리고 적음. 한 번 안 된 것은 20초 뒤에 다시 보고, 두 번 이어 안 될 때만 끊긴 것으로 침</summary>
    void Do(Obj it, St s)
    {
        string why = null; double ms = -1; long cert = 0; try { (ms, cert) = Knock(it); } catch (Fail f) { why = f.Message; } catch (Exception ex) { why = Say(ex); }
        long now = U.Now; bool tell = false, back = false; long down = 0; lock (_lk)
        {
            s.At = now; bool ok = why == null; if (!ok && !Uri.CheckHostName(it.Str("host")).Equals(UriHostNameType.Unknown) && !IsHere(it.Str("host")) && !Net()) { if (s.State != "nonet") { s.State = "nonet"; s.Since = now; s.Why = L.S("이 PC 의 네트워크가 끊겨 확인할 수 없습니다.", "This PC is offline, so it cannot be checked."); } s.Next = Tick + 60000; }
            else
            {
                var d = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); var x = s.Days.LastOrDefault(); if (x?.Str("d") != d) { s.Days.Add(x = new Obj("d", d, "n", 0L, "ok", 0L, "ms", 0.0)); if (s.Days.Count > 30) s.Days.RemoveRange(0, s.Days.Count - 30); } x["n"] = x.Long("n") + 1;
                if (ok) { x["ok"] = x.Long("ok") + 1; x["ms"] = x.Num("ms") + ms; s.Ms = ms; if (cert > 0) s.Cert = cert; s.Miss = 0; if (s.State != "up") { if (s.State == "down") { back = true; down = Math.Max(1, now - s.Since); s.Hist.Add(new Obj("t", now, "kind", "up", "down", down)); } s.State = "up"; s.Since = now; s.Why = ""; } }
                else { s.Why = why; s.Miss++; if (s.State != "down" && s.Miss >= 2) { tell = true; s.State = "down"; s.Since = now; s.Hist.Add(new Obj("t", now, "kind", "down", "why", why)); } } if (s.Hist.Count > 100) s.Hist.RemoveRange(0, 30);
                s.Next = Tick + (!ok && s.State != "down" ? Quick ? 200 : 20000 : Quick ? 400 : it.Int("mins") * 60000L);
            }
            _dirty = true;
        }
        lock (s) s.Busy = false; _wake.Set(); var n = it.Str("name"); var id = it.Str("id"); if (tell || back) { Save(); h.Fire("spot", new Obj("id", id, "state", tell ? "down" : "up")); h.Rules?.On("spot", new Obj("spot", id, "state", tell ? "down" : "up", "body", n + (why == null ? "" : ": " + why))); }
        if (it.Bool("tell") && (tell || back)) h.Alerts?.Now("spot:" + id + ":" + now, tell ? "bad" : "info", tell ? L.S($"{n}: 답이 없습니다", $"{n} does not answer") : L.S($"{n}: 다시 답합니다", $"{n} answers again"), tell ? why : L.S($"{U.Dur(down)} 동안 끊겼습니다.", $"It was down for {U.Dur(down)}."), "network/spots");
        if (it.Bool("tell") && cert > 0 && cert - now < 14 * 86400) h.Alerts?.Raise("spot:cert:" + id + ":" + DateTime.Now.ToString("yyyyMMdd"), "warn", cert < now ? L.S($"{n}: 인증서의 기한이 지났습니다", $"{n}: the certificate has expired") : L.S($"{n}: 인증서의 기한이 {(cert - now) / 86400}일 남았습니다", $"{n}: the certificate expires in {(cert - now) / 86400} days"), L.S("기한이 지나면 브라우저가 그 주소를 열지 않습니다.", "Browsers will refuse the address after that."));
    }
    static bool IsHere(string host) => host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || IPAddress.TryParse(host, out var a) && IPAddress.IsLoopback(a);
    static string Say(Exception e)
    {
        e = e.GetBaseException(); return e switch { SocketException { SocketErrorCode: SocketError.ConnectionRefused } => L.S("그 포트에서 받는 것이 없습니다.", "Nothing is listening on that port."), SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain } => L.S("그 이름의 주소를 찾지 못했습니다.", "The name could not be found."), SocketException { SocketErrorCode: SocketError.HostUnreachable or SocketError.NetworkUnreachable } => L.S("그 주소까지 가는 길이 없습니다.", "There is no route to that address."), OperationCanceledException or TimeoutException or SocketException { SocketErrorCode: SocketError.TimedOut } => L.S("10초 안에 답이 없습니다.", "No answer within 10 seconds."), System.Security.Authentication.AuthenticationException => L.S("보안 연결을 맺지 못했습니다 (인증서를 믿을 수 없거나 방식이 다름).", "No secure connection (the certificate is not trusted, or the protocol differs)."), _ => U.Clean(e.Message, 160) };
    }
    /// <summary>되면 걸린 시간(ms)과 인증서 기한. 안 되면 예외</summary>
    static (double ms, long cert) Knock(Obj it)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew(); using var ct = new CancellationTokenSource(10000); var host = it.Str("host"); switch (it.Str("kind"))
        {
            case "ping": { using var p = new Ping(); PingReply r; try { r = p.Send(host, 4000); if (r.Status != IPStatus.Success) r = p.Send(host, 4000); } catch (PingException ex) { throw ex.InnerException ?? ex; } return r.Status == IPStatus.Success ? (r.RoundtripTime, 0) : throw new Fail("ping", L.S("핑에 답이 없습니다.", "No reply to ping.")); }
            case "tcp": { using var c = new TcpClient(); c.ConnectAsync(host, it.Int("port"), ct.Token).AsTask().GetAwaiter().GetResult(); return (sw.Elapsed.TotalMilliseconds, 0); }
            default:
            {
                long cert = 0; bool self = it.Bool("self"); using var hc = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = true, MaxAutomaticRedirections = 5, ConnectTimeout = TimeSpan.FromSeconds(8), SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = (_, c, _, e) => { if (c != null && cert == 0) cert = U.Unix(DateTime.Parse(c.GetExpirationDateString())); return e == SslPolicyErrors.None || self; } } }) { Timeout = TimeSpan.FromSeconds(10) };
                using var q = new HttpRequestMessage(HttpMethod.Get, it.Str("url")); q.Headers.TryAddWithoutValidation("User-Agent", "RackUp"); using var r = hc.Send(q, HttpCompletionOption.ResponseHeadersRead, ct.Token); int s = (int)r.StatusCode; return s < 400 || s is 401 or 403 ? (sw.Elapsed.TotalMilliseconds, self ? 0 : cert) : throw new Fail("http", L.S($"답은 했지만 오류입니다 (HTTP {s}).", $"It answered with an error (HTTP {s})."));
            }
        }
    }
    void Seed()
    {
        long n = U.Now; var r = new Random(3); void A(string id, string name, string kind, string host, int port, string url, string st, long since, double ms, string why, long cert, params (long ago, string k, long down, string why)[] hist)
        {
            var l = Items; if (!l.Any(x => x.Str("id") == id)) { l.Add(new Obj("id", id, "name", name, "kind", kind, "host", host, "port", port, "url", url, "mins", 5, "on", true, "tell", true)); h.Cfg.Spots = Clean(new Obj("items", l.Cast<object>().ToList())); } var s = Of(id); s.State = st; s.Since = n - since; s.At = n - 70; s.Ms = ms; s.Why = why ?? ""; s.Cert = cert; s.Miss = st == "down" ? 2 : 0;
            for (int i = 29; i >= 0; i--) { long ok = 288 - (hist.Any(x => x.ago / 86400 == i) ? 9 : 0); s.Days.Add(new Obj("d", DateTime.Today.AddDays(-i).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), "n", 288L, "ok", ok, "ms", ok * (Math.Max(2, ms) + r.Next(6)))); } foreach (var (ago, k, dn, w) in hist) { var e = new Obj("t", n - ago, "kind", k); if (dn > 0) e["down"] = dn; if (w != null) e["why"] = w; s.Hist.Add(e); }
        }
        var no = L.S("그 포트에서 받는 것이 없습니다.", "Nothing is listening on that port."); A("jelly", "Jellyfin", "web", "", 0, "http://127.0.0.1:8096/", "up", 9 * 86400, 12, null, 0, (9 * 86400 + 2600, "down", 0, no), (9 * 86400, "up", 2600, null)); A("blog", L.S("내 홈페이지", "My website"), "web", "", 0, "https://example.com/", "up", 21 * 86400, 84, null, n + 11 * 86400); A("nas", "NAS · SSH", "tcp", "192.168.0.30", 22, "", "up", 3 * 86400, 3, null, 0, (3 * 86400 + 900, "down", 0, L.S("10초 안에 답이 없습니다.", "No answer within 10 seconds.")), (3 * 86400, "up", 900, null)); A("game", L.S("게임 서버", "Game server"), "tcp", "192.168.0.41", 25565, "", "down", 2400, 5, no, 0, (2400, "down", 0, no));
    }
}
