// 알림: 규칙(디스크 · 서비스 · CPU · 메모리 · 온도 · 새 기기)과 보내는 길(앱 · 웹 · ClaNotiNow · 웹훅 · 메일). 같은 일은 6시간에 한 번만
using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;

namespace RackUp;

public sealed class Alerts
{
    readonly Host _h; readonly List<Obj> _log; readonly Dictionary<string, long> _sent = new(); readonly Dictionary<string, long> _since = new(); long _slowAt; DateTime _certDay; public event Action<Obj> Raised; string P => Path.Combine(App.DataDir, "alerts.json");
    /// <summary>시험용: 진짜로 보내는 대신</summary>
    public Action<string, Obj> FakeSend;
    public Alerts(Host h) { _h = h; _log = new(); Store.Read(P, t => { _log.Clear(); _log.AddRange(((List<object>)Json.Parse(t)).OfType<Obj>()); }); }
    static readonly Obj Def = new("disk", true, "diskPct", 90, "cpu", true, "cpuPct", 95, "cpuMin", 5, "mem", true, "memPct", 95, "temp", true, "tempC", 90, "health", true, "login", true, "pcOn", false, "pcOff", false, "pcLost", true, "services", new List<object>(), "clanoti", true, "webhook", "", "webhookKind", "json", "mail", false, "mailHost", "", "mailPort", 587, "mailUser", "", "mailTo", "", "quietFrom", -1, "quietTo", -1);
    object V(string k) => _h.Cfg.Alerts.Has(k) ? _h.Cfg.Alerts[k] : Def[k]; bool B(string k) => V(k) is true; double D(string k) => new Obj("v", V(k)).Num("v"); string S(string k) => V(k) as string ?? "";
    public Obj Settings() { var o = new Obj(); foreach (var k in Def.Keys) o[k] = V(k); o["mailHasPw"] = _h.Cfg.Alerts.Str("mailPw", "").Length > 0; o["clanotiHere"] = Clanoti() != null; o["pause"] = Paused ? PauseTo : 0L; return o; }
    // ── 잠시 멈춤: 그동안의 알림은 적어만 두고, 끝나면 몇 개였는지 한 번에 알림 ──
    public long PauseTo => _h.Cfg.Alerts.Long("pause"); bool Paused => PauseTo > U.Now;
    public object Pause(Ctx c, Obj a)
    {
        int mins = Math.Clamp(a.Int("mins"), 0, 7 * 1440); var o = new Obj(); foreach (var kv in _h.Cfg.Alerts) o[kv.Key] = kv.Value; long was = PauseTo; if (mins == 0) o.Remove("pause"); else { o["pause"] = U.Now + mins * 60L; if (was <= U.Now) o["pauseFrom"] = U.Now; } _h.Cfg.Alerts = o; _h.Cfg.Save(); if (mins == 0 && was > 0) Resume(); _h.Fire("alerts", new Obj("pause", PauseTo)); return new Obj("ok", true, "pause", PauseTo);
    }
    void Resume()
    {
        long from = _h.Cfg.Alerts.Long("pauseFrom"); var o = new Obj(); foreach (var kv in _h.Cfg.Alerts) if (kv.Key is not ("pause" or "pauseFrom")) o[kv.Key] = kv.Value; _h.Cfg.Alerts = o; _h.Cfg.Save(); _h.Fire("alerts", new Obj("pause", 0)); if (from <= 0) return; List<Obj> l; lock (_log) l = _log.Where(x => x.Long("t") >= from && x.Bool("quiet")).ToList(); if (l.Count == 0) return;
        Now("pause:" + U.Now, l.Any(x => x.Str("level") is "bad" or "warn") ? "warn" : "info", L.S($"멈춘 동안 알림이 {l.Count}개 있었습니다", $"{l.Count} alert{(l.Count == 1 ? "" : "s")} while paused"), string.Join(" · ", l.TakeLast(3).Reverse().Select(x => x.Str("title"))) + (l.Count > 3 ? " …" : ""), "alert");
    }
    public object Set(Obj a)
    {
        var o = new Obj(); foreach (var kv in _h.Cfg.Alerts) o[kv.Key] = kv.Value; foreach (var k in Def.Keys) if (a.Has(k) && (a[k]?.GetType() == Def[k].GetType() || a[k] is long or double or int && Def[k] is int)) o[k] = a[k] is string s ? U.Clean(s, 500) : a[k];
        if (o.Str("webhook", "") is { Length: > 0 } w && !(Uri.TryCreate(w, UriKind.Absolute, out var u) && u.Scheme is "https" or "http" && u.UserInfo.Length == 0)) throw new Fail("args", L.S("웹훅 주소가 맞지 않습니다.", "The webhook address is not valid.")); if (a.Has("mailPort") && a.Int("mailPort") is < 1 or > 65535) throw new Fail("args", L.S("메일 포트는 1 ~ 65535 사이의 번호여야 합니다.", "The mail port must be between 1 and 65535.")); if (a.Str("mailPw") is { } pw) o["mailPw"] = pw.Length > 0 ? Vault.Seal(pw) : ""; _h.Cfg.Alerts = o; _h.Cfg.Save(); return Settings();
    }
    public List<Obj> Recent(int n = 100) { lock (_log) return Enumerable.Reverse(_log).Take(n).ToList(); }

    /// <summary>수집기가 부름. 지금 상태에서 규칙 검사</summary>
    public void Tick(Obj s)
    {
        long now = U.Now; if (PauseTo is > 0 and var until && until <= now) Resume(); if (!_h.Cfg.IsOn("alert")) return;
        Hold("cpu", B("cpu") && s.Sub("cpu").Num("pct") >= D("cpuPct"), (long)D("cpuMin") * 60, () => (L.S("CPU 가 계속 바쁩니다", "The CPU stays busy"), L.S($"{D("cpuMin")}분 넘게 {D("cpuPct")}% 이상입니다. ", $"Above {D("cpuPct")}% for over {D("cpuMin")} minutes. ") + Top("cpu")));
        Hold("mem", B("mem") && s.Sub("mem").Num("pct") >= D("memPct"), 60, () => (L.S("메모리가 거의 찼습니다", "Memory is almost full"), $"{s.Sub("mem").Num("pct"):0}% · " + Top("mem")));
        double t = Math.Max(s.Sub("cpu").Num("temp"), (s["gpu"] as List<object>)?.OfType<Obj>().Select(x => x.Num("temp")).DefaultIfEmpty(0).Max() ?? 0); Hold("temp", B("temp") && t >= D("tempC"), 30, () => (L.S("PC 가 뜨겁습니다", "The PC is hot"), $"{t:0} °C"));
        if (now - _slowAt < 60) return; _slowAt = now;
        // 직접 넣은 인증서는 기한이 짧음: 지나면 등록한 이름으로 오는 브라우저가 모두 막히므로 2주 전부터 하루 한 번
        if (_h.Web?.Certificate is { } ct && ct.Subject != ct.Issuer && (ct.NotAfter - DateTime.Now).TotalDays is < 14 and var left && _certDay != DateTime.Today) { _certDay = DateTime.Today; Now("cert:" + _certDay.ToString("yyyyMMdd"), "warn", left < 0 ? L.S("인증서의 기한이 지났습니다", "The certificate has expired") : L.S($"인증서의 기한이 {Math.Max(0, (int)left)}일 남았습니다", $"The certificate expires in {Math.Max(0, (int)left)} days"), L.S("설정 › 인증서 · 백업에서 새 인증서로 바꾸세요.", "Replace it in Settings › Certificate & backup."), "settings/adv"); }
        if (B("disk")) foreach (var v in Demo.On ? Demo.Volumes() : App.Win ? Win.WDisks.Volumes() : Lin.LDisks.Volumes()) if (v.Str("kind") == "fixed" && v.Long("total") > 0) { double p = 100.0 * (v.Long("total") - v.Long("free")) / v.Long("total"); if (p >= D("diskPct")) Raise("disk:" + v.Str("id"), "warn", L.S($"{v.Str("id")} 드라이브가 {p:0}% 찼습니다", $"Drive {v.Str("id")} is {p:0}% full"), L.S($"{U.Size(v.Long("free"))} 남았습니다.", $"{U.Size(v.Long("free"))} left.")); else lock (_sent) _sent.Remove("disk:" + v.Str("id")); }
        var watch = (V("services") as List<object>)?.OfType<string>().ToList(); if (watch?.Count > 0) try { var l = Demo.On ? Demo.Services() : App.Win ? Win.WServices.List(false) : Lin.LServices.List(); foreach (var n in watch) { var sv = l.FirstOrDefault(x => x.Str("name").Equals(n, StringComparison.OrdinalIgnoreCase)); if (sv?.Str("state") == "stopped") Raise("svc:" + n, "bad", L.S($"서비스가 멈췄습니다: {sv.Str("title")}", $"Service stopped: {sv.Str("title")}"), n); else lock (_sent) _sent.Remove("svc:" + n); } } catch { }
        if (B("health") && now % 3600 < 60 && !Demo.On) try { foreach (var d in (List<object>)new List<object>((App.Win ? Win.WDisks.Physical() : Lin.LDisks.Physical()))) if (((Obj)d).Str("health") == "bad") Raise("health:" + ((Obj)d)["id"], "bad", L.S("디스크 상태가 나쁩니다", "A disk is failing"), ((Obj)d).Str("model") + L.S(" — 중요한 파일을 백업하세요.", " — back up your files.")); } catch { }
    }
    string Top(string k) { try { var p = _h.Col.Procs().OrderByDescending(x => x.Num(k)).FirstOrDefault(); return p == null ? "" : p.Str("name") + (k == "cpu" ? $" {p.Num("cpu"):0}%" : " " + U.Size(p.Num("mem"))); } catch { return ""; } }
    void Hold(string key, bool bad, long secs, Func<(string, string)> text) { long now = U.Now; if (!bad) { _since.Remove(key); return; } if (!_since.TryGetValue(key, out var s)) _since[key] = s = now; if (now - s >= secs) { var (t, b) = text(); Raise(key, "warn", t, b); } }
    public void NewDevice(Obj s) { if (B("login") && _h.Cfg.IsOn("alert")) Raise("login:" + s.Str("id"), "info", L.S("새 기기가 연결했습니다", "A new device connected"), $"{s.Str("name")} · {s.Str("ip")} · {Ops.RoleName(Roles.Parse(s.Str("role")))}"); }
    // ── 켜짐 · 꺼짐 (6시간 규칙을 쓰지 않음: 일어난 때마다 한 번) ──
    public Task Now(string key, string level, string title, string body, string page = null) { if (!_h.Cfg.IsOn("alert")) return Task.CompletedTask; return Put(key, level, title, body, page); }
    public Task PcOff(string act) => B("pcOff") ? Now("pc:off:" + U.Now / 60, "info", act == "restart" ? L.S("이 PC 를 다시 시작합니다", "This PC is restarting") : L.S("이 PC 를 끕니다", "This PC is shutting down"), "", "power/log") : null;
    public void PcOn(Obj on, Obj down) { if (down?.Str("kind") == "lost" && B("pcLost")) Now("pc:lost:" + on.Long("t"), "bad", L.S("지난번에 PC 가 갑자기 꺼졌습니다", "The PC went off unexpectedly last time"), PowerLog.Text(down) + (down.Bool("known") ? " · " + DateTimeOffset.FromUnixTimeSeconds(down.Long("t")).LocalDateTime.ToString(L.S("M월 d일 HH:mm 무렵", "MMM d HH:mm"), System.Globalization.CultureInfo.InvariantCulture) : ""), "power/log"); else if (B("pcOn")) Now("pc:on:" + on.Long("t"), "info", on.Str("after") == "restart" ? L.S("PC 가 다시 시작됐습니다", "The PC restarted") : L.S("PC 가 켜졌습니다", "The PC is on"), "", "power/log"); }
    public void Raise(string key, string level, string title, string body)
    {
        lock (_sent) { if (_sent.TryGetValue(key, out var at) && U.Now - at < 21600) return; _sent[key] = U.Now; } Put(key, level, title, body, null);
    }
    Task Put(string key, string level, string title, string body, string page)
    {
        bool quiet = Quiet() || Paused; var o = new Obj("t", U.Now, "key", key, "level", level, "title", title, "body", body); if (page != null) o["page"] = page; if (quiet) o["quiet"] = true; lock (_log) { _log.Add(o); if (_log.Count > 300) _log.RemoveRange(0, 100); try { Store.Write(P, Json.Write(_log)); } catch (Exception ex) { Log.Write("alerts: " + ex.Message); } }
        try { Raised?.Invoke(o); } catch { } return quiet ? Task.CompletedTask : Task.Run(() => SendAll(o));
    }
    bool Quiet() { int f = (int)D("quietFrom"), t = (int)D("quietTo"), h = DateTime.Now.Hour; return f >= 0 && t >= 0 && f != t && (f < t ? h >= f && h < t : h >= f || h < t); }
    public object Test() { var o = new Obj("t", U.Now, "key", "test", "level", "info", "title", L.S("RackUp 시험 알림", "RackUp test alert"), "body", L.S("이 알림이 보이면 잘 되는 것입니다.", "If you can see this, it works.")); var r = SendAll(o); Raised?.Invoke(o); return new Obj("results", r); }

    static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(8) }) { Timeout = TimeSpan.FromSeconds(15) };
    /// <summary>못 보낸 길은 30초 · 2분 · 10분 뒤에 다시: 켜진 직후에는 아직 네트워크가 없어 '갑자기 꺼졌다'는 알림이 늘 사라지던 것</summary>
    static readonly int[] Later = { 30, 120, 600 }; static readonly bool Quick = Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" && Environment.GetEnvironmentVariable("RACKUP_TEST_QUICK") == "1";
    List<object> SendAll(Obj o, string only = null, int turn = 0)
    {
        var r = new List<object>(); void Try(string name, Action f) { if (only != null && only != name) return; try { if (FakeSend != null) FakeSend(name, o); else f(); r.Add(new Obj("to", name, "ok", true)); } catch (Exception ex) { if (turn < Later.Length && o.Str("key") != "test" && !ex.Message.StartsWith("HTTP 4")) _ = Task.Run(async () => { await Task.Delay(Quick ? 300 : Later[turn] * 1000); SendAll(o, name, turn + 1); }); var m = U.Clean(ex.GetBaseException().Message, 200); Log.Write("alert " + name + ": " + m); r.Add(new Obj("to", name, "ok", false, "error", m)); } }
        if (Demo.On) return r; var text = o.Str("title") + "\n" + o.Str("body"); var host = _h.Cfg.ShownName;
        if (B("clanoti") && Clanoti() is { } exe) Try("ClaNotiNow", () => { var (c, t) = U.Run(exe, new[] { "send" }, 20000, new Obj("kind", "test", "title", o.Str("title"), "session", "RackUp", "body", o.Str("body")).ToString(), new UTF8Encoding(false)); if (c != 0) throw new Exception(U.Clean(t, 100) is { Length: > 0 } x ? x : "exit " + c); });
        if (S("webhook").Length > 0) Try(L.S("웹훅", "Webhook"), () =>
        {
            var kind = S("webhookKind"); HttpContent c = kind switch { "discord" => Body(new Obj("content", $"**[{host}] {o.Str("title")}**\n{o.Str("body")}", "allowed_mentions", new Obj("parse", new List<object>()))), "slack" => Body(new Obj("text", $"[{host}] {text}")), "ntfy" => new StringContent(o.Str("body"), Encoding.UTF8, "text/plain"), _ => Body(new Obj("app", "RackUp", "host", host, "level", o["level"], "title", o["title"], "body", o["body"], "time", o["t"])) };
            using var q = new HttpRequestMessage(HttpMethod.Post, S("webhook")) { Content = c }; if (kind == "ntfy") q.Headers.TryAddWithoutValidation("Title", "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes($"[{host}] {o.Str("title")}")) + "?="); using var a = Http.Send(q); if (!a.IsSuccessStatusCode) throw new Exception("HTTP " + (int)a.StatusCode);
        });
        if (B("mail") && S("mailHost").Length > 0 && S("mailTo").Length > 0) Try(L.S("메일", "E-mail"), () => { using var m = new SmtpClient(S("mailHost"), (int)D("mailPort")) { EnableSsl = true, Timeout = 20000 }; if (S("mailUser").Length > 0) m.Credentials = new NetworkCredential(S("mailUser"), Vault.Open(_h.Cfg.Alerts.Str("mailPw", "")) ?? ""); using var g = new MailMessage(S("mailUser").Contains('@') ? S("mailUser") : S("mailTo"), S("mailTo"), $"[{host}] {o.Str("title")}", o.Str("body")); m.Send(g); });
        return r;
    }
    static StringContent Body(Obj o) => new(o.ToString(), Encoding.UTF8, "application/json");
    static string Clanoti()
    {
        if (!App.Win || App.AsService) return null; foreach (var p in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\ClaNotiNow\ClaNotiNow.exe"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"ClaNotiNow\ClaNotiNow.exe") }) if (File.Exists(p)) return p;
        try { foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine }) { using var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\ClaNotiNow"); if (k?.GetValue("InstallLocation") is string d && File.Exists(Path.Combine(d, "ClaNotiNow.exe"))) return Path.Combine(d, "ClaNotiNow.exe"); } } catch { } return null;
    }
}
