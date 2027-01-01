// 웹 서버 (Kestrel · HTTPS 만). 문이 세 개:
//   보통 문 Port      : 이 PC · 같은 네트워크 · VPN. 인터넷에서 온 연결은 TLS 전에 끊음
//   인터넷 문 WanPort : UPnP · 포트 포워딩용. 여기로 온 것은 주소가 무엇이든 '인터넷'으로 다룸
//   P2P 문            : 이 PC 안에서만 열리는 임의 포트. 연결 코드 터널이 여기로 이어짐
using Microsoft.AspNetCore.Hosting;
using System.Net;
using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace RackUp;

public sealed class Web(Host h)
{
    WebApplication _app; public X509Certificate2 Certificate; public string Fingerprint = "", Error = ""; public int P2pPort; int _conns; readonly object _lk = new();
    const string CS = "__Host-mn_s", CD = "__Host-mn_d"; public bool Running => _app != null;

    // ── 켜기 · 끄기 ──
    /// <summary>지금 정말 열려 있는 포트. 정한 포트를 다른 프로그램이 쓰고 있으면 이 PC 안에서만 닿는 임의 포트 (앱에서 포트를 바꿀 수 있게)</summary>
    public int LivePort; Timer _again;
    /// <summary>쓸 수 없는 포트면 까닭, 괜찮으면 null. 다른 주소(127.0.0.1 하나 등)에서만 듣는 프로그램도 셈: 그러면 이 PC 의 앱이 그 프로그램에 말을 걸게 됨</summary>
    public static string Taken(int port)
    {
        try { if (System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x => x.Port == port)) return L.S($"{port} 포트를 다른 프로그램이 쓰고 있습니다.", $"Port {port} is used by another program."); } catch { }
        try { using var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp); s.Bind(new IPEndPoint(IPAddress.Loopback, port)); return null; } catch (System.Net.Sockets.SocketException ex) { return ex.SocketErrorCode == System.Net.Sockets.SocketError.AccessDenied ? L.S($"{port} 포트는 Windows 가 따로 잡아 둔 번호라 쓸 수 없습니다.", $"Port {port} is reserved by Windows.") : L.S($"{port} 포트를 쓸 수 없습니다: ", $"Port {port} cannot be used: ") + ex.Message; }
    }
    public void Start()
    {
        lock (_lk)
        {
            Stop(); Certificate ??= Cert.Load(h.Cfg); Fingerprint = Cert.Print(Certificate); var c = h.Cfg; string err = null; for (int i = 0; i < 12 && (err = Taken(c.Port)) != null; i++) Thread.Sleep(250);   // 업데이트나 다시 켜기로 앞의 RackUp 이 막 닫는 중일 수 있음
            bool wan = c.Remote && c.Wan;
            if (err == null) { string no = wan ? Taken(c.WanPort) : null; if (Open(c.Port, false, wan && no == null) is { } bad) err = bad; else { LivePort = c.Port; Error = no == null ? "" : L.S("인터넷용 문을 열지 못했습니다. ", "The internet door could not be opened. ") + no; } }
            if (err != null)
            {
                Log.Write("web: " + err); int p = FreePort(); if (Open(p, true, false) is { } bad) { LivePort = c.Port; Error = err + " " + bad; } else { LivePort = p; Error = err + L.S(" 다른 기기는 들어올 수 없습니다. 설정 › 연결에서 포트를 바꾸거나 그 프로그램을 끄세요.", " Other devices cannot connect. Change the port in Settings › Connection, or close that program."); }
            }
            // 자리가 나면 저절로 다시 엶
            _again?.Dispose(); _again = Error.Length == 0 ? null : new Timer(_ => { if (Error.Length > 0 && (LivePort != c.Port || !Running ? Taken(c.Port) : Taken(c.WanPort)) == null) { Log.Write("web: port is free again"); h.Rebind(); } }, null, 8000, 8000);
        }
    }
    string Open(int port, bool here, bool wan)
    {
            var c = h.Cfg;
            var b = WebApplication.CreateEmptyBuilder(new WebApplicationOptions()); b.WebHost.UseKestrelCore();
            b.WebHost.ConfigureKestrel(o =>
            {
                o.AddServerHeader = false; o.Limits.MaxRequestBodySize = 1 << 20; o.Limits.MaxConcurrentConnections = 300; o.Limits.MaxConcurrentUpgradedConnections = 100; o.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10); o.Limits.MaxRequestHeadersTotalSize = 16384; o.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(75);
                void Door(ListenOptions l, Net? force) { l.Protocols = HttpProtocols.Http1AndHttp2; l.Use(next => k => Gate(next, k, force)); l.UseHttps(x => { x.ServerCertificate = Certificate; x.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13; x.HandshakeTimeout = TimeSpan.FromSeconds(8); }); }
                bool any = !here && c.Remote && Environment.GetEnvironmentVariable("RACKUP_BIND") != "127.0.0.1";   // 시험: 이 PC 밖으로 열지 않음
                void Listen(int port, Net? f) { if (any) o.ListenAnyIP(port, l => Door(l, f)); else o.ListenLocalhost(port, l => Door(l, f)); }
                Listen(port, null); if (wan) Listen(c.WanPort, Net.Wan);
                if (c.P2p) { P2pPort = FreePort(); o.Listen(IPAddress.Loopback, P2pPort, l => Door(l, Net.P2p)); } else P2pPort = 0;
            });
            var a = b.Build(); a.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) }); a.Run(Handle);
            try { a.StartAsync().GetAwaiter().GetResult(); _app = a; Log.Write($"web on :{port}{(here ? " (stand-in, this PC only)" : c.Remote ? " (remote)" : " (this PC only)")}"); return null; }
            catch (Exception ex) { Log.Write("web: " + ex.GetBaseException().Message); try { a.DisposeAsync().AsTask().Wait(3000); } catch { } return ex.GetBaseException() is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.AddressAlreadyInUse } || ex is IOException ? L.S($"{port} 포트를 다른 프로그램이 쓰고 있습니다.", $"Port {port} is used by another program.") : ex.GetBaseException().Message; }
    }
    static int FreePort() { using var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp); s.Bind(new IPEndPoint(IPAddress.Loopback, 0)); return ((IPEndPoint)s.LocalEndPoint).Port; }
    public void Stop() { lock (_lk) { _again?.Dispose(); _again = null; var a = _app; _app = null; if (a == null) return; try { using var c = new CancellationTokenSource(1500); a.StopAsync(c.Token).Wait(3000); a.DisposeAsync().AsTask().Wait(3000); } catch { } } }
    /// <summary>파이프는 웹 서버보다 먼저 열리므로, 지문을 알려 주기 전에 문이 열리기를 기다림 (빈 지문을 받은 앱이 자기 PC 를 거절하던 까닭)</summary>
    public void WaitReady(int ms) { long end = Environment.TickCount64 + ms; while (_app == null && Error.Length == 0 && Environment.TickCount64 < end) Thread.Sleep(50); if (Fingerprint.Length == 0) throw new Fail("busy", L.S("아직 켜지는 중입니다.", "Still starting.")); }
    public void SetCertificate(X509Certificate2 c) { Certificate = c; Start(); }

    sealed class NetTag { public Net Net; public bool Gateway; }
    /// <summary>TLS 악수 전에: 어디서 왔는지 정하고, 열지 않은 곳이면 끊음. http:// 로 온 것은 https:// 로 안내</summary>
    async Task Gate(ConnectionDelegate next, ConnectionContext k, Net? force)
    {
        var r = (k.RemoteEndPoint as IPEndPoint)?.Address ?? IPAddress.None; var l = (k.LocalEndPoint as IPEndPoint)?.Address ?? IPAddress.None; var c = h.Cfg; var n = force ?? Addr.Classify(r, l, c.VpnRanges);
        bool ok = n switch { Net.Loop => true, Net.Lan => c.Remote && c.Lan, Net.Vpn => c.Remote && c.Vpn, Net.P2p => c.P2p && IPAddress.IsLoopback(Addr.Plain(r)), Net.Wan => force == Net.Wan && c.Remote && c.Wan, _ => false };
        if (!ok) { k.Abort(); return; } k.Items["mn"] = new NetTag { Net = n, Gateway = n != Net.Loop && Addr.IsGateway(r) };
        System.IO.Pipelines.ReadResult res; try { using var slow = new CancellationTokenSource(8000); res = await k.Transport.Input.ReadAsync(slow.Token); } catch (OperationCanceledException) { k.Abort(); return; }
        if (res.IsCompleted && res.Buffer.IsEmpty) return; byte first = res.Buffer.FirstSpan[0];
        if (first != 0x16)
        {
            // 요청이 두 조각으로 나뉘어 올 수 있음: 머리글이 끝날 때까지 읽음 (첫 조각만 보고 끊으면 주소만 친 사람은 빈 화면을 봄)
            string t = ""; using (var slow = new CancellationTokenSource(5000)) while (true) { t = Encoding.ASCII.GetString(res.Buffer.Slice(0, Math.Min(8192, res.Buffer.Length))); if (res.IsCompleted || t.Contains("\r\n\r\n") || res.Buffer.Length >= 8192) { k.Transport.Input.AdvanceTo(res.Buffer.End); break; } k.Transport.Input.AdvanceTo(res.Buffer.Start, res.Buffer.End); try { res = await k.Transport.Input.ReadAsync(slow.Token); } catch (OperationCanceledException) { k.Abort(); return; } }
            var m = System.Text.RegularExpressions.Regex.Match(t, @"^(GET|HEAD) (/[^\s]*) HTTP/1\.[01]\r\n(?:.*\r\n)*?Host: ([A-Za-z0-9.\-\[\]:]{1,260})\r\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var a = m.Success && HostOk(m.Groups[3].Value) ? $"HTTP/1.1 307 Temporary Redirect\r\nLocation: https://{m.Groups[3].Value}{(System.Text.RegularExpressions.Regex.IsMatch(m.Groups[2].Value, @"^/(?!/)[\w\-./?=&%~+]{0,1000}$") ? m.Groups[2].Value : "/")}\r\nCache-Control: no-store\r\nContent-Length: 0\r\nConnection: close\r\n\r\n" : Plain(m.Success ? 421 : 400, m.Success ? NoName : L.S("이 주소는 https:// 로 여세요.", "Open this address with https://.")); await k.Transport.Output.WriteAsync(Encoding.UTF8.GetBytes(a)); return;
        }
        k.Transport.Input.AdvanceTo(res.Buffer.Start, res.Buffer.Start);   // 읽지 않은 것으로 되돌림 → TLS 가 처음부터 읽음
        Interlocked.Increment(ref _conns); try { await next(k); } finally { Interlocked.Decrement(ref _conns); }
    }

    static string NoName => L.S("이 이름으로는 접속할 수 없습니다. 주소(IP)로 접속하거나, PC 의 설정 › 연결에서 이 이름을 허용하세요.", "This name is not allowed. Use the IP address, or allow the name in Settings › Connection on the PC.");
    /// <summary>제목이 있는 짧은 안내 쪽 (제목이 없으면 탭에 주소만 남아 멈춘 것처럼 보임)</summary>
    static string Html(string s) => "<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><meta name=\"color-scheme\" content=\"light dark\"><title>RackUp</title></head><body><h1>RackUp</h1><p>" + WebUtility.HtmlEncode(s) + "</p></body></html>";
    static string Plain(int code, string s) { var b = Html(s); return $"HTTP/1.1 {code} RackUp\r\nContent-Type: text/html; charset=utf-8\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'none'\r\nContent-Length: {Encoding.UTF8.GetByteCount(b)}\r\nConnection: close\r\n\r\n{b}"; }
    /// <summary>주소창에 친 이름이 이 PC 인지. IP 는 괜찮고(다른 이름을 이 PC 로 돌리는 공격은 이름을 쓴다), 이름은 아는 것만</summary>
    public bool HostOk(string host)
    {
        if (string.IsNullOrEmpty(host)) return false; if (!HostString.FromUriComponent(host).HasValue) return false; var n = new HostString(host).Host.Trim('[', ']').TrimEnd('.').ToLowerInvariant(); if (IPAddress.TryParse(n, out _)) return true;
        var me = Environment.MachineName.ToLowerInvariant(); return n == "localhost" || n == me || n == me + ".local" || n == me + ".lan" || n == me + ".home" || h.Cfg.ExtraHosts.Contains(n);
    }
    static bool OriginOk(HttpRequest q)
    {
        var o = q.Headers.Origin.ToString(); if (q.Headers.TryGetValue("Sec-Fetch-Site", out var s) && s.ToString() is not ("same-origin" or "none")) return false;
        return o.Length == 0 ? Bearer(q) || q.Headers.ContainsKey("X-MN-App") : o.Equals("https://" + q.Host.Value, StringComparison.OrdinalIgnoreCase);
    }

    // ── 요청 ──
    async Task Handle(HttpContext x)
    {
        var q = x.Request; var p = x.Response; var tag = x.Features.Get<Microsoft.AspNetCore.Connections.Features.IConnectionItemsFeature>()?.Items.TryGetValue("mn", out var tg) == true ? (NetTag)tg : null; if (tag == null) { x.Abort(); return; }
        var ip = Addr.Plain(x.Connection.RemoteIpAddress); var bucket = tag.Net == Net.P2p ? "p2p" : Addr.Bucket(ip); var path = q.Path.Value ?? "/"; L.Lang = q.Headers["X-Lang"].ToString() is { Length: > 0 } hl ? hl : q.Headers.AcceptLanguage.ToString().StartsWith("ko") ? "ko" : q.Headers.AcceptLanguage.Count > 0 ? "en" : null;
        Headers(p, path); bool api = path.StartsWith("/api/") || path.StartsWith("/ws/");
        try
        {
            if (!HostOk(q.Host.Value)) { p.StatusCode = 421; await Text(p, api ? NoName : Html(NoName), !api); return; }
            if (!api) { await Static(x, path); return; }
            if ((q.Method is not ("GET" or "HEAD") || path.StartsWith("/ws/")) && !OriginOk(q)) { h.Audit.Add("?", ip.ToString(), tag.Net.Key(), "blocked.origin", U.Clean(q.Headers.Origin, 100), false); await Err(p, 403, new Fail("origin", L.S("다른 사이트에서 보낸 요청이라 막았습니다.", "Blocked: the request came from another site."))); return; }
            var s = h.Auth.Find(Token(q), tag.Net); if (s != null) L.Lang = q.Headers["X-Lang"].ToString() is { Length: > 0 } sl ? sl : s.Lang ?? L.Lang;
            if (!(s != null ? h.Auth.Req.Take(bucket + s.Id) : h.Auth.Pre.Take(bucket))) { p.Headers.RetryAfter = "5"; await Err(p, 429, new Fail("busy", L.S("요청이 너무 많습니다. 잠시 뒤에 다시 하세요.", "Too many requests. Slow down."))); return; }
            if (path == "/api/watch") { await WatchApi(x, tag, bucket); return; }
            if (path == "/api/hello") { await Hello(x, s, tag, ip); return; }
            if (path.StartsWith("/api/auth/")) { await AuthApi(x, path[10..], s, tag, ip, bucket); return; }
            if (s == null) { await Err(p, 401, new Fail("login", L.S("먼저 연결하세요.", "Connect first."))); return; }
            // 쿠키로 온 바꾸는 요청은 CSRF 값도 맞아야 함. 웹소켓은 HTTP/2 에서 CONNECT 로 오고 머리글을 못 붙이므로 위의 출처 검사로 막음
            bool bearer = Bearer(q); if (!bearer && q.Method is not ("GET" or "HEAD") && !path.StartsWith("/ws/") && !U.Same(q.Headers["X-CSRF"], s.Csrf)) { await Err(p, 403, new Fail("csrf", L.S("페이지를 새로 고치세요.", "Reload the page."))); return; }
            var c = new Ctx { H = h, S = s, Ip = ip.ToString(), Via = Addr.Plain(x.Connection.LocalIpAddress ?? IPAddress.None).ToString(), Ct = x.RequestAborted };
            if (path.StartsWith("/api/op/") && q.Method == "POST") { var a = await Body(q); var r = await Task.Run(() => Ops.Invoke(c, path[8..], a)); await Send(p, 200, new Obj("ok", true, "data", r)); return; }
            switch (path)
            {
                case "/api/file/down": await Down(x, c); return;
                case "/api/file/up" when q.Method == "PUT": await Up(x, c); return;
                case "/api/speed/down": { p.ContentType = "application/octet-stream"; int mb = Math.Clamp(int.TryParse(q.Query["mb"], out var v) ? v : 8, 1, 64); p.ContentLength = mb * 1048576L; var b = U.Rand(1 << 16); for (int i = 0; i < mb * 16; i++) await p.Body.WriteAsync(b, x.RequestAborted); return; }
                case "/api/speed/up" when q.Method == "PUT": { Limit(x, 65L << 20); var b = new byte[1 << 16]; long n = 0; int r; while ((r = await q.Body.ReadAsync(b, x.RequestAborted)) > 0) n += r; await Send(p, 200, new Obj("bytes", n)); return; }
                case "/ws/live": await Live(x, c); return;
                case "/ws/term": await Term(x, c); return;
            }
            await Err(p, 404, new Fail("no_op", "404"));
        }
        catch (Fail f) { if (!p.HasStarted) await Err(p, f.Code switch { "locked" or "busy" => 429, "denied" or "login" => 401, "forbidden" or "local_only" or "need_proof" or "module_off" or "net" => 403, "gone" => 404, _ => 400 }, f); }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is Microsoft.AspNetCore.Http.BadHttpRequestException or JsonException2) { if (!p.HasStarted) await Err(p, 400, new Fail("args", L.S("요청이 잘못되었습니다.", "Bad request."))); }
        catch (Exception ex) { Log.Write("web " + path + ": " + ex); if (!p.HasStarted) await Err(p, 500, new Fail("error", L.S("처리하지 못했습니다: ", "Could not do that: ") + U.Clean(ex.GetBaseException().Message, 200))); }
    }
    static bool Bearer(HttpRequest q) => q.Headers.Authorization.ToString() is { Length: > 7 } a && a.StartsWith("Bearer ");
    static string Token(HttpRequest q) => q.Headers.Authorization.ToString() is { Length: > 7 } a && a.StartsWith("Bearer ") ? a[7..] : q.Cookies[CS];
    static void Headers(HttpResponse p, string path)
    {
        var hd = p.Headers; bool term = path is "/term.html"; hd["X-Content-Type-Options"] = "nosniff"; hd["Referrer-Policy"] = "no-referrer"; hd["Cross-Origin-Opener-Policy"] = "same-origin"; hd["Cross-Origin-Resource-Policy"] = "same-origin"; hd["X-Frame-Options"] = term ? "SAMEORIGIN" : "DENY"; hd["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), usb=(), payment=()"; hd.CacheControl = "no-store";
        hd.ContentSecurityPolicy = $"default-src 'none'; script-src 'self'; style-src 'self'{(term ? " 'unsafe-inline'" : "")}; img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; manifest-src 'self'; frame-src {(term ? "'none'" : "'self'")}; frame-ancestors {(term ? "'self'" : "'none'")}; base-uri 'none'; form-action 'none'";
    }
    static void Limit(HttpContext x, long n) { var f = x.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>(); if (f is { IsReadOnly: false }) f.MaxRequestBodySize = n; }
    static async Task<Obj> Body(HttpRequest q, int max = 4 << 20) { if (q.ContentLength is 0) return new(); if (q.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) != true) throw new Fail("args", "content-type"); if (q.ContentLength > max) throw new Fail("args", "size"); Limit(q.HttpContext, max); using var r = new StreamReader(q.Body, Encoding.UTF8); return Json.ParseObj(await r.ReadToEndAsync()); }
    static async Task Send(HttpResponse p, int code, Obj o) { p.StatusCode = code; p.ContentType = "application/json; charset=utf-8"; var b = Encoding.UTF8.GetBytes(Json.Write(o)); p.ContentLength = b.Length; await p.Body.WriteAsync(b); }
    static Task Err(HttpResponse p, int code, Fail f) => Send(p, code, new Obj("ok", false, "code", f.Code, "error", f.Message, "extra", f.Extra));
    static async Task Text(HttpResponse p, string s, bool html = false) { p.ContentType = html ? "text/html; charset=utf-8" : "text/plain; charset=utf-8"; var b = Encoding.UTF8.GetBytes(s); p.ContentLength = b.Length; if (p.HttpContext.Request.Method != "HEAD") await p.Body.WriteAsync(b); }

    // ── 정적 파일 (exe 안에 들어 있음) ──
    static readonly Dictionary<string, (byte[] b, string etag, string type)> Assets = Load();
    static Dictionary<string, (byte[], string, string)> Load()
    {
        var d = new Dictionary<string, (byte[], string, string)>(); var asm = typeof(Web).Assembly; foreach (var n in asm.GetManifestResourceNames().Where(x => x.StartsWith("web/"))) { using var s = asm.GetManifestResourceStream(n); var m = new MemoryStream(); s.CopyTo(m); var b = m.ToArray(); d["/" + n[4..]] = (b, "\"" + U.Hex(System.Security.Cryptography.SHA256.HashData(b))[..16] + "\"", Path.GetExtension(n) switch { ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8", ".css" => "text/css; charset=utf-8", ".svg" => "image/svg+xml", ".png" => "image/png", ".ico" => "image/x-icon", ".webmanifest" => "application/manifest+json", ".txt" => "text/plain; charset=utf-8", _ => "application/octet-stream" }); } return d;
    }
    static async Task Static(HttpContext x, string path)
    {
        var p = x.Response; if (x.Request.Method is not ("GET" or "HEAD")) { p.StatusCode = 405; return; } if (path == "/") path = "/index.html"; var dev = Environment.GetEnvironmentVariable("RACKUP_WEB"); (byte[] b, string etag, string type) a;
        if (!Assets.TryGetValue(path, out a)) { p.StatusCode = 404; await Text(p, Html(L.S("그런 쪽이 없습니다.", "No such page.")), true); return; } if (!string.IsNullOrEmpty(dev) && File.Exists(dev + path)) { a.b = File.ReadAllBytes(dev + path); a.etag = "\"" + U.Now + "\""; }
        p.Headers.CacheControl = "no-cache"; p.Headers.ETag = a.etag; if (x.Request.Headers.IfNoneMatch == a.etag) { p.StatusCode = 304; return; } p.ContentType = a.type; p.ContentLength = a.b.Length; if (x.Request.Method == "GET") await p.Body.WriteAsync(a.b);
    }

    // ── 켜짐 · 꺼짐 지켜보기 (다른 PC 의 RackUp 이 걸어 두고 기다림). 켜진 때와 꺼지는 중인지만 줌 ──
    readonly Dictionary<string, int> _w = new();
    async Task WatchApi(HttpContext x, NetTag tag, string bucket)
    {
        if (!h.Cfg.WatchOk || tag.Net == Net.Wan || x.Request.Method != "GET") throw new Fail("off", "watch"); lock (_w) { _w.TryGetValue(bucket, out var n); if (n >= 6 || _w.Values.Sum() >= 40) throw new Fail("busy", "watch"); _w[bucket] = n + 1; }
        try { int.TryParse(x.Request.Query["n"], out var seen); await h.PLog.Changed(seen, 25000, x.RequestAborted); await Send(x.Response, 200, new Obj("app", "RackUp", "boot", h.PLog.Boot, "going", h.PLog.Going, "n", h.PLog.Seq)); } finally { lock (_w) if (--_w[bucket] <= 0) _w.Remove(bucket); }
    }

    // ── 인증 API ──
    async Task Hello(HttpContext x, Session s, NetTag tag, IPAddress ip)
    {
        bool far = tag.Net == Net.Wan; var o = new Obj("app", "RackUp", "version", far && s == null ? "" : App.Version, "name", far && s == null ? "RackUp" : h.Cfg.ShownName, "net", tag.Net.Key(), "ask", h.Cfg.AskNew && !far, "password", h.Cfg.Accounts.Count > 0, "open", h.Auth.OpenRole(tag.Net, ip, tag.Gateway).Key(), "fp", Fingerprint, "demo", App.Demo, "win", App.Win || App.Demo); if (s != null) { o["me"] = Me(s); o["boot"] = h.PLog.Boot; } await Send(x.Response, 200, o);
    }
    Obj Me(Session s) => new("id", s.Id, "name", s.Name, "role", s.Role.Key(), "net", s.Net.Key(), "via", s.Via, "trust", s.Trust, "csrf", s.Csrf, "term", s.Term, "files", s.Files, "apps", s.Apps || s.Via == "ticket", "auto", s.Auto || s.Via == "ticket", "progs", s.Progs || s.Via == "ticket", "confirm", h.Auth.ConfirmMode(s), "proven", h.Auth.Proven(s), "accounts", h.Cfg.Accounts.Count > 0, "account", s.Account, "helper", h.Helper.Ready || Win.N.IsAdmin, "service", App.AsService, "labs", h.Cfg.Labs, "openNow", h.Cfg.OpenNets.Count > 0, "err", s.Role >= Role.Admin && Error.Length > 0 ? Error : null, "wan", h.Cfg.Remote && (h.Cfg.Wan || h.Cfg.Upnp),
        "modules", Modules.All.Where(m => Modules.Here(m.Id)).Select(m => new Obj("id", m.Id, "ko", m.Ko, "en", m.En, "on", h.Cfg.IsOn(m.Id))).ToList());
    static CookieOptions Ck(TimeSpan? age) => new() { Secure = true, HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = age };
    async Task In(HttpContext x, Session s, string dev)
    {
        bool app = x.Request.Headers.ContainsKey("X-MN-App"); s.Lang = x.Request.Headers["X-Lang"].ToString() is { Length: > 0 } l ? l : null; var o = new Obj("ok", true, "me", Me(s), "name", h.Cfg.ShownName, "boot", h.PLog.Boot); if (app) { o["session"] = s.Token; if (dev != null) o["device"] = dev; } else { x.Response.Cookies.Append(CS, s.Token, Ck(null)); if (dev != null) x.Response.Cookies.Append(CD, dev, Ck(TimeSpan.FromDays(400))); } await Send(x.Response, 200, o);
    }
    async Task AuthApi(HttpContext x, string act, Session s, NetTag tag, IPAddress ipa, string bucket)
    {
        if (x.Request.Method != "POST") { x.Response.StatusCode = 405; return; } var a = await Body(x.Request, 16 << 10); var ip = ipa.ToString(); var au = h.Auth; var kind = x.Request.Headers.ContainsKey("X-MN-App") ? "app" : "web"; var name = a.Str("name", "");
        switch (act)
        {
            case "ask": { var r = au.Ask(tag.Net, ip, bucket, name, kind); await Send(x.Response, 200, new Obj("ok", true, "id", r.Id, "secret", r.Secret, "match", r.Match)); return; }
            case "state": await Send(x.Response, 200, new Obj("ok", true, "state", au.PairState(a.Str("id"), a.Str("secret")))); return;
            case "pin": { var (n, d) = au.WithPin(tag.Net, ip, bucket, a.Str("pin"), a.Str("id"), a.Str("secret"), name, kind); await In(x, n, d); return; }
            case "password": await In(x, await au.WithPassword(tag.Net, ip, bucket, a.Str("account"), U.Cut(a.Str("password", ""), 300), a.Str("code"), name, kind), null); return;
            case "device": { var n = au.WithDevice(tag.Net, ip, bucket, kind == "app" ? a.Str("device") : x.Request.Cookies[CD]); if (n == null) { if (kind != "app") x.Response.Cookies.Delete(CD, Ck(null)); throw new Fail("login", L.S("기억된 기기가 아닙니다. 다시 연결하세요.", "This device is not remembered. Connect again.")); } await In(x, n, null); return; }
            case "open": { var n = au.WithOpen(tag.Net, ipa, tag.Gateway, name) ?? throw new Fail("denied", L.S("이 네트워크에서는 인증이 필요합니다.", "This network needs authentication.")); await In(x, n, null); return; }
            case "ticket": await In(x, au.WithTicket(tag.Net, ip, a.Str("ticket"), name, kind), null); return;
        }
        if (s == null) throw new Fail("login", L.S("먼저 연결하세요.", "Connect first.")); if (!Bearer(x.Request) && !U.Same(x.Request.Headers["X-CSRF"], s.Csrf)) throw new Fail("csrf", L.S("페이지를 새로 고치세요.", "Reload the page."));
        switch (act)
        {
            case "logout": if (a.Bool("forget") && s.DeviceId != null) au.RemoveDevice(s.DeviceId); au.Revoke(s.Id); x.Response.Cookies.Delete(CS, Ck(null)); if (a.Bool("forget")) x.Response.Cookies.Delete(CD, Ck(null)); await Send(x.Response, 200, new Obj("ok", true)); return;
            case "confirm": await au.Prove(s, bucket, a.Str("account"), U.Cut(a.Str("password", ""), 300), a.Str("code")); await Send(x.Response, 200, new Obj("ok", true)); return;
        }
        throw new Fail("no_op", act);
    }

    // ── 파일 ──
    static void FileRight(Ctx c, Role min) { if (!c.H.Cfg.IsOn("file")) throw new Fail("module_off", L.S("이 PC 에서 꺼 둔 기능입니다.", "This feature is turned off on the PC.")); if (!c.S.Files || c.S.Role < min) throw new Fail("forbidden", L.S("이 기기에는 파일 권한이 없습니다.", "This device has no file permission.")); }
    async Task Down(HttpContext x, Ctx c)
    {
        FileRight(c, Role.View); if (Demo.On) throw new Fail("demo", L.S("예시 화면입니다.", "This is a demo.")); var q = x.Request; var p = x.Response; long from = 0, to = -1; bool part = false; var m = System.Text.RegularExpressions.Regex.Match(q.Headers.Range.ToString(), @"^bytes=(\d{1,18})-(\d{0,18})$"); if (m.Success) { part = true; from = long.Parse(m.Groups[1].Value); if (m.Groups[2].Length > 0) to = long.Parse(m.Groups[2].Value); } var path = q.Query["path"].ToString();
        await Agent.Download(h, path, from, to, (name, n) =>
        {
            long end = to < 0 || to >= n ? n - 1 : to; if (from >= n && n > 0) { p.StatusCode = 416; p.Headers.ContentRange = "bytes */" + n; return Task.CompletedTask; } p.ContentType = "application/octet-stream"; p.Headers.ContentDisposition = "attachment; filename*=UTF-8''" + Uri.EscapeDataString(name); p.Headers.AcceptRanges = "bytes"; p.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox"; p.ContentLength = n == 0 ? 0 : end - from + 1; if (part) { p.StatusCode = 206; p.Headers.ContentRange = $"bytes {from}-{end}/{n}"; } return Task.CompletedTask;
        }, p.Body, x.RequestAborted); if (from == 0) c.H.Audit.Add(c.Who, c.Ip, c.NetKey, "file.down", path, true);
    }
    async Task Up(HttpContext x, Ctx c)
    {
        FileRight(c, Role.Operate); if (Demo.On) throw new Fail("demo", L.S("예시 화면입니다.", "This is a demo.")); Limit(x, 70L << 20); var q = x.Request.Query; if (!long.TryParse(q["off"], out var off) || off < 0) throw new Fail("args", "off"); bool end = q["end"] == "1"; string id = q["id"].ToString() is { Length: > 0 and < 60 } t ? t : null, tag = id ?? c.S.Id; if (q["stop"] == "1") { Agent.Drop(h, q["dir"], q["name"], tag); await Send(x.Response, 200, new Obj("ok", true)); return; } long size = long.TryParse(q["size"], out var sz) && sz >= 0 ? sz : -1; var r = await Agent.Upload(h, q["dir"], q["name"], off, end, x.Request.Body, x.RequestAborted, tag, size, id != null); if (end) c.H.Audit.Add(c.Who, c.Ip, c.NetKey, "file.up", q["dir"] + "/" + q["name"], true); await Send(x.Response, 200, new Obj("ok", true, "data", r));
    }

    // ── 실시간 (상태 · 프로세스 · 알림) ──
    async Task Live(HttpContext x, Ctx c)
    {
        if (!x.WebSockets.IsWebSocketRequest) { x.Response.StatusCode = 400; return; } using var ws = await x.WebSockets.AcceptWebSocketAsync(); using var ct = CancellationTokenSource.CreateLinkedTokenSource(x.RequestAborted, c.S.Gone.Token); var q = System.Threading.Channels.Channel.CreateBounded<Obj>(new System.Threading.Channels.BoundedChannelOptions(32) { FullMode = System.Threading.Channels.BoundedChannelFullMode.DropOldest });
        bool stats = false, procs = false; var known = new HashSet<(int, long)>(); Interlocked.Increment(ref c.S.Sockets);
        void OnStats(Obj o) { if (stats) q.Writer.TryWrite(new Obj("ev", "stats", "data", o)); }
        void OnProcs(List<Obj> l) { if (procs) q.Writer.TryWrite(new Obj("ev", "_procs", "l", l)); }
        void OnEv(string ev, Obj o) { if (ev is "pair" or "login" or "session" && c.S.Role < Role.Admin) return; q.Writer.TryWrite(new Obj("ev", ev, "data", o)); }
        h.Col.Stats += OnStats; h.Col.ProcsTick += OnProcs; h.Event += OnEv;
        var rd = Task.Run(async () =>
        {
            var b = new byte[4096];
            try
            {
                while (ws.State == WebSocketState.Open)
                {
                    var r = await ws.ReceiveAsync(b, ct.Token); if (r.MessageType == WebSocketMessageType.Close) break; if (!r.EndOfMessage) break; var o = Json.TryObj(Encoding.UTF8.GetString(b, 0, r.Count)); if (o == null) continue; var sub = o.Strs("sub");
                    bool s2 = sub.Contains("stats") && h.Cfg.IsOn("system"), p2 = sub.Contains("procs") && h.Cfg.IsOn("process"); if (s2 != stats) { stats = s2; Interlocked.Add(ref h.Col.Viewers, s2 ? 1 : -1); } if (p2 != procs) { procs = p2; known.Clear(); Interlocked.Add(ref h.Col.ProcViewers, p2 ? 1 : -1); } h.Col.Wake(); if (stats && h.Col.Last != null) OnStats(h.Col.Last); if (procs) OnProcs(h.Col.Procs());
                }
            }
            catch { } q.Writer.TryComplete();
        });
        try
        {
            await foreach (var o in q.Reader.ReadAllAsync(ct.Token))
            {
                var m = o; if (o.Str("ev") == "_procs") m = Delta((List<Obj>)o["l"], known, c.S.Role >= Role.Operate); await ws.SendAsync(Encoding.UTF8.GetBytes(Json.Write(m)), WebSocketMessageType.Text, true, ct.Token);
            }
            await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        }
        catch { try { if (c.S.Gone.IsCancellationRequested) await ws.CloseOutputAsync((WebSocketCloseStatus)4401, "bye", CancellationToken.None); } catch { } }
        finally { h.Col.Stats -= OnStats; h.Col.ProcsTick -= OnProcs; h.Event -= OnEv; if (stats) Interlocked.Decrement(ref h.Col.Viewers); if (procs) Interlocked.Decrement(ref h.Col.ProcViewers); Interlocked.Decrement(ref c.S.Sockets); }
    }
    /// <summary>처음 보는 프로세스는 통째로, 아는 것은 바뀌는 수만 → 보내는 양이 1/5</summary>
    static Obj Delta(List<Obj> l, HashSet<(int, long)> known, bool full)
    {
        var add = new List<object>(); var dyn = new List<object>(); var now = new HashSet<(int, long)>(); foreach (var p in l) { var k = (p.Int("pid"), p.Long("start")); now.Add(k); if (known.Add(k)) { if (full) add.Add(p); else { var c = new Obj(); foreach (var kv in p) if (kv.Key is not "path") c[kv.Key] = kv.Value; add.Add(c); } } else dyn.Add(new object[] { k.Item1, p["cpu"], p["mem"], p["io"], p["threads"], p["handles"], p["gpu"], p["vram"], p["time"], p["paused"] }); } var gone = known.Where(k => !now.Contains(k)).ToList(); foreach (var g in gone) known.Remove(g); return new Obj("ev", "procs", "add", add, "dyn", dyn, "gone", gone.Select(g => (object)g.Item1).ToList());
    }

    // ── 터미널 ──
    int _terms; public int Terms => _terms;
    async Task Term(HttpContext x, Ctx c)
    {
        if (!x.WebSockets.IsWebSocketRequest) { x.Response.StatusCode = 400; return; } if (!h.Cfg.IsOn("terminal")) throw new Fail("module_off", L.S("터미널이 꺼져 있습니다. PC 에서만 켤 수 있습니다.", "The terminal is off. It can only be turned on at the PC.")); if (c.S.Role < Role.Admin || !c.S.Term) throw new Fail("forbidden", L.S("이 기기에는 터미널 권한이 없습니다.", "This device has no terminal permission.")); if (!h.Auth.Proven(c.S)) throw new Fail("need_proof", L.S("암호를 한 번 더 확인합니다.", "Please confirm your password.")); if (Demo.On) throw new Fail("demo", L.S("예시 화면입니다.", "This is a demo.")); if (_terms >= 8) throw new Fail("busy", L.S("열린 터미널이 너무 많습니다.", "Too many terminals."));
        var q = x.Request.Query; int cols = int.TryParse(q["c"], out var v) ? v : 80, rows = int.TryParse(q["r"], out v) ? v : 24; using var t = Agent.Term(h, q["shell"], cols, rows); using var ws = await x.WebSockets.AcceptWebSocketAsync(); using var ct = CancellationTokenSource.CreateLinkedTokenSource(x.RequestAborted, c.S.Gone.Token); Interlocked.Increment(ref _terms); Interlocked.Increment(ref c.S.Sockets); h.Audit.Add(c.Who, c.Ip, c.NetKey, "term.open", q["shell"], true); long at = U.Now;
        var o = Task.Run(async () => { var b = new byte[32768]; try { int n; while ((n = await t.Read(b, ct.Token)) > 0) await ws.SendAsync(b.AsMemory(0, n), WebSocketMessageType.Binary, true, ct.Token); await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "end", CancellationToken.None); } catch { } ct.Cancel(); });
        try { var b = new byte[65536]; while (ws.State == WebSocketState.Open) { var r = await ws.ReceiveAsync(b, ct.Token); if (r.MessageType == WebSocketMessageType.Close) break; if (r.MessageType == WebSocketMessageType.Binary) t.Write(b.AsSpan(0, r.Count)); else if (Json.TryObj(Encoding.UTF8.GetString(b, 0, r.Count)) is { } m && m.Has("c")) t.Resize(m.Int("c", 80), m.Int("r", 24)); } } catch { }
        finally { ct.Cancel(); Interlocked.Decrement(ref _terms); Interlocked.Decrement(ref c.S.Sockets); h.Audit.Add(c.Who, c.Ip, c.NetKey, "term.close", U.Dur(U.Now - at), true); }
    }
    public Obj State() => new("on", Running && LivePort == h.Cfg.Port, "error", Error, "port", h.Cfg.Port, "live", LivePort, "fp", Fingerprint, "conns", _conns, "certFrom", Certificate?.NotBefore.ToString("yyyy-MM-dd"), "certTo", Certificate?.NotAfter.ToString("yyyy-MM-dd"), "certSelf", Certificate?.Subject == Certificate?.Issuer);
}
