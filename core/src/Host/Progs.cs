// 프로그램: 프로세스를 앱마다 묶어 보고 다루기 · 늘 지킬 것(켜질 때마다 적용) · 지켜볼 것 · 앱마다 쓴 양.
//  TaskNow(폰)가 하던 일의 PC 판. 실제 일은 이미 있는 좁은 op(proc.* · mem.one)로만 하고, 보호 규칙은 거기와 여기서 두 번 봄.
//  되돌릴 수 있는 일은 하기 전의 값을 프로세스마다 적어 두었다가 그대로 되돌림. 끝내기만 되돌릴 수 없음.
//  권한: 다루기 = 운영 + '프로그램' 권한, 늘 지킬 것 = 관리자 + '프로그램' + '자동화' 권한 (둘 다 PC 앞에서만 줌). 처음에는 아무것도 정해져 있지 않음.
using System.Globalization;
using RackUp.Win;

namespace RackUp;

public sealed class Progs(Host h) : IDisposable
{
    static long Tick => Environment.TickCount64; static long Now => U.Now; readonly bool _quick = WMem.Fake && !Demo.On; Obj S => h.Cfg.Prog; readonly object _lk = new();
    static bool Near(Ctx c) => c.Local || c.S?.Via == "ticket"; public static bool May(Ctx c) => Near(c) || c.S?.Role >= Role.Operate && c.S.Progs; public static bool Always(Ctx c) => Near(c) || c.S?.Role >= Role.Admin && c.S.Progs && c.S.Auto;
    static void Need(Ctx c) { if (!May(c)) throw new Fail("forbidden", L.S("이 접속에는 프로그램을 다루는 권한이 없습니다. 그 PC 앞에서 줄 수 있습니다.", "This connection may not manage programs. That permission is given at the PC.")); }
    static void NeedAlways(Ctx c) { if (!Always(c)) throw new Fail("forbidden", L.S("늘 지킬 것은 '프로그램'과 '자동화' 권한이 모두 있는 관리자 접속만 정할 수 있습니다.", "Only an admin connection with both the program and the automation permission can set this.")); }
    static void Here() { if (!App.Win && !Demo.On) throw new Fail("unsupported", L.S("Windows 에서만 쓸 수 있습니다.", "Windows only.")); }
    static bool Same(string a, string b) => WMem.Bare(a).Equals(WMem.Bare(b), StringComparison.OrdinalIgnoreCase);

    // ── 설정 ──
    static readonly string[] Level = { "idle", "below", "normal", "above", "high" };
    static Obj One(Obj x)
    {
        if (MemAuto.Exe(x.Str("exe", "")) is not { } exe) return null; var r = new Obj("exe", exe); if (Level.Contains(x.Str("priority"))) r["priority"] = x["priority"]; if (x.Bool("eco")) r["eco"] = true; if (ulong.TryParse(x.Str("cores", ""), NumberStyles.HexNumber, null, out var m) && m != 0) r["cores"] = m.ToString("X"); if (x.Int("cpu") is > 0 and < 100 and var p) r["cpu"] = p; if (x.Bool("block")) { r = new Obj("exe", exe, "block", true); } return r;
    }
    public static Obj Clean(Obj o) => new("apps", (o.List("apps") ?? new()).OfType<Obj>().Select(One).Where(x => x?.Count > 1).DistinctBy(x => x.Str("exe").ToLowerInvariant()).Take(100).Select(x => (object)x).ToList(),
        "watch", (o.List("watch") ?? new()).OfType<Obj>().Select(x => new Obj("exe", MemAuto.Exe(x.Str("exe", "")), "up", x.Bool("up"), "down", x.Bool("down", true), "cpu", Math.Clamp(x.Int("cpu"), 0, 100), "mem", Math.Clamp(x.Int("mem"), 0, 1 << 20), "mins", Math.Clamp(x.Int("mins", 5), 1, 240))).Where(x => x.Str("exe") != null).DistinctBy(x => x.Str("exe").ToLowerInvariant()).Take(50).Select(x => (object)x).ToList(), "usage", o.Bool("usage"));
    List<Obj> Of(string k) => S.List(k)?.OfType<Obj>().ToList() ?? new();
    void Save(string k, object v) { var o = Clean(S); o[k] = v; h.Cfg.Prog = Clean(o); h.Cfg.Save(); _wake.Set(); h.Fire("prog", new Obj("changed", true)); }

    // ── 보호 ──
    static readonly HashSet<string> Mine = new(StringComparer.OrdinalIgnoreCase) { "RackUp", "rackup-core", WMem.Bare(Path.GetFileName(Environment.ProcessPath ?? "")) }, Shell = new(StringComparer.OrdinalIgnoreCase) { "explorer", "ctfmon", "audiodg", "ShellHost", "StartMenuExperienceHost", "ShellExperienceHost" };
    /// <summary>이 프로그램에 이 일을 하면 안 되는 까닭. 괜찮으면 null. act 를 비우면 아예 손댈 수 없는 것만</summary>
    public static string Why(string exe, string act, List<string> protect = null)
    {
        var b = WMem.Bare(exe); if (Mine.Contains(b)) return L.S("RackUp 자신입니다.", "This is RackUp itself."); if (WProcs.Protected(exe, 99) || WProcs.Protected(b + ".exe", 99)) return L.S($"{exe} 은(는) Windows 핵심이라 손대지 않습니다.", $"{exe} is part of Windows and is left alone.");
        if (protect?.Any(x => Same(x, exe)) == true) return L.S($"{exe} 은(는) 보호 목록에 있습니다.", $"{exe} is on your protected list."); if (act is "suspend" or "block" or "cpu" or "hard" && Shell.Contains(b)) return L.S($"{exe} 은(는) 바탕 화면을 그리는 프로그램이라 멈추거나 묶지 않습니다.", $"{exe} draws the desktop, so it is not suspended or limited."); return null;
    }
    static void Refuse(string why) { if (why != null) throw new Fail("protected", why); }

    // ── 묶기 ──
    sealed class G { public string Id, Exe, Path; public List<Obj> Ps = new(); }
    List<G> Groups() { var d = new Dictionary<string, G>(StringComparer.OrdinalIgnoreCase); foreach (var p in h.Col.Procs()) { var path = p.Str("path", ""); var key = path.Length > 0 ? path : p.Str("name", "?"); if (!d.TryGetValue(key, out var g)) d[key] = g = new G { Exe = p.Str("name", "?"), Path = path, Id = IdOf(key) }; g.Ps.Add(p); } return d.Values.ToList(); }
    static readonly Dictionary<string, string> _ids = new(); static string IdOf(string key) { key = key.ToLowerInvariant(); lock (_ids) { if (_ids.TryGetValue(key, out var i)) return i; if (_ids.Count > 5000) _ids.Clear(); return _ids[key] = U.Sha(key)[..16]; } }
    G Find(string id) => Groups().FirstOrDefault(x => x.Id == id) ?? throw new Fail("gone", L.S("이미 끝난 프로그램입니다.", "That program has already ended."));
    static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\"; HashSet<int> Windows() { try { return (h.Mem.Look().List("win") ?? new()).Select(x => Convert.ToInt32(x)).ToHashSet(); } catch { return new(); } }
    /// <summary>app 창이 있는 것 · win Windows 가 돌리는 것 · bg 나머지</summary>
    string Kind(G g, HashSet<int> win) { var p = g.Ps[0]; if (p.Bool("sys")) return "win"; if (Demo.On) return p.Str("user") == "namu" && p.Str("name") is not ("SearchHost.exe" or "node.exe" or "jellyfin.exe" or "pwsh.exe" or "python.exe") ? "app" : "bg"; if (g.Ps.Any(x => win.Contains(x.Int("pid")))) return "app"; return g.Path.Length == 0 || g.Path.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase) ? "win" : "bg"; }
    Obj Row(G g, HashSet<int> win)
    {
        var p = g.Ps.FirstOrDefault(x => x.Str("desc", "").Length > 0) ?? g.Ps[0]; double Sum(string k) => g.Ps.Sum(x => x.Num(k)); var o = new Obj("id", g.Id, "exe", g.Exe, "name", p.Str("desc", "").Length > 0 ? p["desc"] : WMem.Bare(g.Exe), "company", p["company"], "kind", Kind(g, win), "n", g.Ps.Count, "cpu", Math.Round(Sum("cpu"), 1), "mem", (long)Sum("mem"), "io", Math.Round(Sum("io")), "conns", g.Ps.Sum(x => ConnsBy().GetValueOrDefault(x.Int("pid"))), "gpu", Math.Round(Sum("gpu"), 1), "since", g.Ps.Min(x => x.Long("start")));
        int z = g.Ps.Count(x => x.Bool("paused")); if (z > 0) o["paused"] = z; if (Why(g.Exe, null, h.Cfg.Protect) is { } w) o["why"] = w; if (Of("apps").FirstOrDefault(x => Same(x.Str("exe"), g.Exe)) is { } r) o["rule"] = r; if (Ram(g.Exe) is { } m) o["ram"] = m; int lim = g.Ps.Max(x => CpuOf(x)); if (lim > 0) o["limit"] = lim; return o;
    }
    Obj Ram(string exe) => h.Cfg.Mem.List("limits")?.OfType<Obj>().FirstOrDefault(x => Same(x.Str("exe"), exe));
    readonly Dictionary<(int, long), int> _cpu = new(), _mem = new(); static (int, long) K(Obj p) => (p.Int("pid"), p.Long("start")); int CpuOf(Obj p) { lock (_lk) return _cpu.GetValueOrDefault(K(p)); }

    public object List(Ctx c)
    {
        Here(); Seen(); var win = Windows(); var l = Groups().Select(g => (object)Row(g, win)).ToList(); List<object> un; lock (_lk) un = _undo.Select(x => (object)new Obj("id", x.Id, "t", x.T, "who", x.Who, "text", x.Text)).Reverse().ToList(); var o = new Obj("can", May(c), "always", Always(c), "apps", l, "undo", un, "rules", Rules_(), "watch", Watch_(), "usage", S.Bool("usage"), "helper", h.Helper?.Ready == true || N.IsAdmin || Demo.On, "cores", Environment.ProcessorCount);
        if (Reach(c) && h.Cfg.IsOn("peer")) o["pcs"] = (h.Peers?.Linked() ?? new()).Where(x => x.linked).Select(x => (object)new Obj("id", x.id, "name", x.name, "state", x.state)).ToList(); return o;
    }
    // 프로세스마다 주고받은 양은 Windows 가 관리자에게만 제대로 알려 주므로(권한 없이 읽히는 값은 실제의 1/4 도 안 됨: 재 봄) 양을 지어내지 않고, 정확한 '열린 연결 수'만 보여 줌
    Dictionary<int, int> _conn = new(); long _connAt = -1L << 40;
    Dictionary<int, int> ConnsBy()
    {
        if (Demo.On) return h.Col.Procs().Where(p => p.Str("name") is "chrome.exe" or "jellyfin.exe" or "tailscaled.exe" or "obs64.exe").ToDictionary(p => p.Int("pid"), p => 2 + p.Int("pid") % 5); if (Tick - Interlocked.Read(ref _connAt) < 1500) return _conn; Interlocked.Exchange(ref _connAt, Tick);
        try { _conn = WNet.Conns().Where(c => c.Str("state") == "established" && !c.Str("remote", "").StartsWith("127.") && c.Str("remote") != "::1").GroupBy(c => c.Int("pid")).ToDictionary(g => g.Key, g => g.Count()); } catch (Exception ex) { Log.Write("conns: " + ex.Message); } return _conn;
    }
    void Seen() { Interlocked.Exchange(ref _seen, Tick); }
    List<object> Rules_() => Of("apps").Select(r => { var o = Copy(r); lock (_lk) if (_state.TryGetValue(r.Str("exe"), out var s)) o["last"] = s; return (object)o; }).ToList(); static Obj Copy(Obj r) { var o = new Obj(); foreach (var kv in r) o[kv.Key] = kv.Value; return o; }
    List<object> Watch_() => Of("watch").Select(w => { var o = Copy(w); lock (_lk) if (_w.TryGetValue(w.Str("exe"), out var s)) { o["run"] = s.Run; o["since"] = s.At; o["nowCpu"] = Math.Round(s.Cpu, 1); o["nowMem"] = s.Mem; } return (object)o; }).ToList();
    public object Detail(Ctx c, string id)
    {
        Here(); Seen(); var g = Find(id); var o = Row(g, Windows()); if (c.Role >= Role.Operate) o["path"] = g.Path; if (!Demo.On) try { if (g.Path.Length > 0) o["version"] = System.Diagnostics.FileVersionInfo.GetVersionInfo(g.Path).FileVersion; } catch { }
        o["procs"] = g.Ps.OrderByDescending(x => x.Num("cpu")).ThenByDescending(x => x.Num("mem")).Take(100).Select(p => { var x = new Obj(); foreach (var k in new[] { "pid", "start", "cpu", "mem", "io", "threads", "user", "paused" }) if (p.Has(k)) x[k] = p[k]; if (WProg.Peek(p.Int("pid")) is { } q) { foreach (var kv in q) x[kv.Key] = kv.Value; } if (CpuOf(p) is > 0 and var l) x["limit"] = l; return (object)x; }).ToList();
        if (h.Cfg.IsOn("startup")) try { o["startup"] = ((IEnumerable<object>)Ops.Self(h, "startup.list", new())).OfType<Obj>().Where(x => Path.GetFileName(WStartup.ExePart(x.Str("cmd"))).Equals(g.Exe, StringComparison.OrdinalIgnoreCase) || x.Str("cmd", "").Contains("\\" + g.Exe, StringComparison.OrdinalIgnoreCase)).Select(x => (object)new Obj("id", x["id"], "name", x["name"], "where", x["where"], "on", x["on"], "admin", x["admin"])).ToList(); } catch (Fail) { } return o;
    }
    public object Icons(List<string> ids) { Here(); var o = new Obj(); if (Demo.On) return o; var g = Groups().ToDictionary(x => x.Id); foreach (var i in ids.Take(80)) if (g.TryGetValue(i, out var x)) o[i] = WProg.Icon(x.Path); return o; }

    // ── 다루기 ──
    sealed class U_ { public string Id, Who, Text; public long T; public List<(int pid, long start, string act, Obj val)> Back = new(); public string Exe; public Obj Rule; public bool Conf; } readonly List<U_> _undo = new();
    static readonly string[] Acts = { "end", "close", "suspend", "resume", "eco.on", "eco.off", "priority", "cores", "cpu", "mem" };
    static string Say(string act, Obj v) => act switch
    {
        "end" => L.S("끝내기", "End"), "close" => L.S("닫기", "Close"), "suspend" => L.S("잠시 멈춤", "Suspend"), "resume" => L.S("이어서 실행", "Resume"), "eco.on" => L.S("절전으로 돌리기 켬", "Efficiency mode on"), "eco.off" => L.S("절전으로 돌리기 끔", "Efficiency mode off"), "priority" => L.S("우선순위 ", "Priority: ") + LevelName(v.Str("level")), "cores" => L.S("쓸 코어 바꾸기", "Cores changed"),
        "cpu" => v.Int("pct") > 0 ? L.S($"CPU 상한 {v["pct"]}%", $"CPU limit {v["pct"]}%") : L.S("CPU 상한 풀기", "CPU limit removed"), "mem" => v.Int("mb") > 0 ? L.S($"메모리 상한 {v["mb"]} MB", $"Memory limit {v["mb"]} MB") : L.S("메모리 상한 풀기", "Memory limit removed"), _ => act
    };
    public static string LevelName(string l) => l switch { "idle" => L.S("낮음", "low"), "below" => L.S("조금 낮음", "below normal"), "above" => L.S("조금 높음", "above normal"), "high" => L.S("높음", "high"), _ => L.S("보통", "normal") };
    static Obj Val(string act, Obj a) { switch (act) { case "priority": if (!Level.Contains(a.Str("level"))) throw new Fail("args", "level"); return new Obj("level", a["level"]); case "cores": if (!ulong.TryParse(a.Str("mask", ""), NumberStyles.HexNumber, null, out var m) || m == 0) throw new Fail("args", L.S("코어를 하나 이상 고르세요.", "Pick at least one core.")); return new Obj("mask", m.ToString("X")); case "cpu": if (a.Int("pct", -1) is < 0 or > 99) throw new Fail("args", L.S("1 ~ 99% 로 정하세요. 0 은 풀기입니다.", "Use 1 to 99%, or 0 to remove it.")); return new Obj("pct", a.Int("pct")); case "mem": if (a.Int("mb", -1) < 0 || a.Int("mb") is > 0 and < 50) throw new Fail("args", L.S("50 MB 이상으로 정하세요. 0 은 풀기입니다.", "Use 50 MB or more, or 0 to remove it.")); return new Obj("mb", Math.Min(a.Int("mb"), 1 << 20)); case "eco.off": return Level.Contains(a.Str("level")) ? new Obj("level", a["level"]) : new Obj(); default: return new Obj(); } }

    /// <summary>프로세스 하나에. 되돌릴 일을 돌려줌 (이미 그 상태면 already)</summary>
    (bool already, string act, Obj val) Apply(Obj p, string act, Obj v)
    {
        int pid = p.Int("pid"); long st = p.Long("start"); var id = new Obj("pid", pid, "start", st); if (WMem.Fake && !Demo.On && !WMem.Mine(pid)) throw new Fail("test", "out of reach in tests"); if (App.Win && !Demo.On && act != "resume") Refuse(WProcs.WhyNot(pid, h.Cfg.Protect)); object Go(string op, params object[] x) { var a = Copy(id); for (int i = 0; i < x.Length; i += 2) a[(string)x[i]] = x[i + 1]; return Ops.Self(h, op, a); }
        switch (act)
        {
            case "end": Go("proc.kill"); return (false, null, null);
            case "suspend": if (p.Bool("paused")) return (true, null, null); Go("proc.suspend", "on", true); return (false, "resume", new Obj()); case "resume": if (!p.Bool("paused")) return (true, null, null); Go("proc.suspend", "on", false); return (false, "suspend", new Obj());
            case "cpu": { int was = CpuOf(p), pct = v.Int("pct"); if (was == pct) return (true, null, null); Go("proc.cpu", "pct", pct, "key", p.Str("path", "").Length > 0 ? p["path"] : p["name"]); lock (_lk) if (pct > 0) _cpu[K(p)] = pct; else _cpu.Remove(K(p)); return (false, "cpu", new Obj("pct", was)); }
            case "mem": { int was, mb = v.Int("mb"); lock (_lk) was = _mem.GetValueOrDefault(K(p)); if (was == mb) return (true, null, null); if (!((Obj)Go("mem.one", "act", "soft", "mb", mb)).Bool("ok")) throw new Fail("win", L.S("Windows 가 받아들이지 않았습니다.", "Windows refused it.")); lock (_lk) if (mb > 0) _mem[K(p)] = mb; else _mem.Remove(K(p)); return (false, "mem", new Obj("mb", was)); }
        }
        var q = WProg.Peek(pid); if (q == null) { if (WProcs_Gone(pid)) throw new Fail("gone", L.S("이미 끝난 프로세스입니다.", "The process has already ended.")); throw new NeedAdmin(); }   // 전 값을 모르면 바꾸지 않음
        switch (act)
        {
            case "eco.on": case "eco.off": { bool on = act == "eco.on"; if (q.Bool("eco") == on) return (true, null, null); Go("proc.eco", "on", on); if (!on && v.Str("level") is { Length: > 0 } back) Go("proc.priority", "level", back); return (false, "restore", q); }
            case "priority": if (q.Str("priority") == v.Str("level")) return (true, null, null); Go("proc.priority", "level", v["level"]); return (false, "restore", q);
            case "cores": if (q.Str("cores") == v.Str("mask")) return (true, null, null); Go("proc.affinity", "mask", v["mask"]); return (false, "restore", q);
            case "restore": if (q.Bool("eco") != v.Bool("eco")) Go("proc.eco", "on", v.Bool("eco")); if (v.Str("priority") is { Length: > 0 } pr && Level.Contains(pr)) Go("proc.priority", "level", pr); if (v.Str("cores") is { Length: > 0 } co && co != q.Str("cores")) Go("proc.affinity", "mask", co); return (false, "restore", q);
        }
        throw new Fail("args", "act");
    }
    static bool WProcs_Gone(int pid) { try { using var p = System.Diagnostics.Process.GetProcessById(pid); return false; } catch { return true; } }
    /// <summary>여러 프로세스에 같은 일. 하나라도 되면 성공, 모두 안 되면 까닭을 던짐</summary>
    (int ok, int same, int bad, string why, U_ undo) Many(List<Obj> ps, string act, Obj v)
    {
        int ok = 0, same = 0, bad = 0; Exception last = null; var u = new U_(); foreach (var p in ps) try { var (al, b, bv) = Apply(p, act, v); if (al) same++; else { ok++; if (b != null) u.Back.Add((p.Int("pid"), p.Long("start"), b, bv)); } } catch (Fail f) when (f.Code == "gone") { } catch (Exception ex) when (ex is Fail) { bad++; last = ex; }
        h.Col.Stale(); if (ok == 0 && same == 0 && last != null) throw last; return (ok, same, bad, last is NeedAdmin ? L.S("관리 권한이 있어야 하는 것이 있습니다.", "Some need admin rights.") : last?.Message, u);
    }
    string Keep(U_ u, string who, string text) { if (u.Back.Count == 0 && !u.Conf) return null; u.Id = U.B64(U.Rand(6)); u.T = Now; u.Who = who; u.Text = text; lock (_lk) { _undo.Add(u); if (_undo.Count > 30) _undo.RemoveAt(0); } return u.Id; }
    public object Act(Ctx c, Obj a)
    {
        Here(); Need(c); var act = a.Str("act", ""); if (!Acts.Contains(act)) throw new Fail("args", "act"); var v = Val(act, a); h.Col.Stale(); var g = Find(a.Str("id", "")); a["name"] = g.Exe; Refuse(Why(g.Exe, act, h.Cfg.Protect)); if (act is "end" or "close") Ops.Sure(c, a); var ps = g.Ps; if (a.Int("pid") > 0) { ps = ps.Where(x => x.Int("pid") == a.Int("pid") && (a.Long("start") == 0 || a.Long("start") == x.Long("start"))).ToList(); if (ps.Count == 0) throw new Fail("gone", L.S("이미 끝난 프로세스입니다.", "The process has already ended.")); }
        if (act == "close") return Close(g, ps); var (ok, same, bad, why, u) = Many(ps, act, v); if (act == "end") for (int i = 0; i < 10 && !Demo.On && ps.Any(p => !WProcs_Gone(p.Int("pid"))); i++) Thread.Sleep(50);
        var id = Keep(u, c.Who, $"{g.Exe}: {Say(act, v)}"); h.Fire("prog", new Obj("act", act, "exe", g.Exe)); return new Obj("done", ok, "same", same, "failed", bad, "why", why, "undo", id);
    }
    object Close(G g, List<Obj> ps)
    {
        var pids = ps.Select(p => p.Int("pid")).ToList(); if (WMem.Fake && !Demo.On && pids.Any(p => !WMem.Mine(p))) throw new Fail("test", "out of reach in tests"); if (Demo.On) { foreach (var p in ps) Ops.Self(h, "proc.kill", new Obj("pid", p["pid"])); return new Obj("done", 1, "left", 0); }
        int n = App.Split ? ((Obj)Agent.Need(h).Call("close", new Obj("pids", pids.Select(x => (object)x).ToList()), 5000)).Int("n") : WProg.Close(pids.ToHashSet()); if (n == 0) throw new Fail("no_window", L.S("닫을 창이 없거나, 관리자 권한으로 도는 창이라 전할 수 없습니다. ‘끝내기’를 쓰세요.", "It has no window to close, or it runs as admin and cannot be asked. Use End instead."));
        int left = pids.Count; for (int i = 0; i < 40 && left > 0; i++) { Thread.Sleep(100); left = pids.Count(p => !WProcs_Gone(p)); } h.Col.Stale(); h.Fire("prog", new Obj("act", "close", "exe", g.Exe)); return new Obj("done", n, "left", left);
    }
    public object Undo(Ctx c, string id)
    {
        Need(c); U_ u; lock (_lk) u = _undo.FirstOrDefault(x => x.Id == id); if (u == null) throw new Fail("gone", L.S("이미 되돌렸거나 오래된 일입니다.", "That was already undone or is too old.")); if (u.Conf) NeedAlways(c); int ok = 0, gone = 0; Exception last = null; h.Col.Stale(); var now = h.Col.Procs().ToDictionary(x => x.Int("pid"));
        if (u.Conf) { var l = Of("apps").Where(x => !Same(x.Str("exe"), u.Exe)).ToList(); if (u.Rule != null) l.Add(u.Rule); Put(l, u.Exe); ok++; }
        foreach (var (pid, start, act, v) in Enumerable.Reverse(u.Back)) { if (!now.TryGetValue(pid, out var p) || p.Long("start") != start) { gone++; continue; } try { Apply(p, act, v); ok++; } catch (Fail f) when (f.Code == "gone") { gone++; } catch (Exception ex) when (ex is Fail) { last = ex; } }
        h.Col.Stale(); if (ok == 0 && last != null) throw last; lock (_lk) _undo.Remove(u); h.Fire("prog", new Obj("undo", id)); return new Obj("done", ok, "gone", gone, "text", u.Text, "why", last?.Message);
    }
    /// <summary>규칙 · 장면에서: 그 이름의 모든 프로세스에. 되돌릴 일을 '할 일' 모양으로 돌려줌</summary>
    public (string note, bool already, Obj undo) Auto(Obj s)
    {
        Here(); string exe = s.Str("name"), act = s.Str("act"); Refuse(Why(exe, act, h.Cfg.Protect)); h.Col.Stale(); var ps = h.Col.Procs().Where(p => Same(p.Str("name"), exe)).ToList(); if (ps.Count == 0) return (L.S("켜져 있지 않음", "not running"), true, null); var v = Val(act, s); var (ok, _, bad, why, u) = Many(ps, act, v); if (ok == 0) return (null, true, null); Obj B(string x, params object[] kv) { var o = new Obj("do", "prog", "name", exe, "act", x); for (int i = 0; i < kv.Length; i += 2) o[(string)kv[i]] = kv[i + 1]; return o; } var b = u.Back.FirstOrDefault();
        return (L.S($"프로세스 {ok}개", $"{ok} processes") + (bad > 0 ? L.S($" · {bad}개는 못 함: {why}", $" · {bad} failed: {why}") : ""), false, act switch { "suspend" => B("resume"), "resume" => B("suspend"), "eco.on" => Level.Contains(b.val.Str("priority")) ? B("eco.off", "level", b.val.Str("priority")) : B("eco.off"), "eco.off" => B("eco.on"), "cpu" => B("cpu", "pct", b.val.Int("pct")), "priority" when Level.Contains(b.val.Str("priority")) => B("priority", "level", b.val.Str("priority")), _ => null });
    }
    /// <summary>할 일 · 까닭의 모양 검사 (Rules 가 부름)</summary>
    public static Obj Step(Obj s) { if (MemAuto.Exe(s.Str("name", "")) is not { } n || s.Str("act") is not ("end" or "suspend" or "resume" or "eco.on" or "eco.off" or "priority" or "cpu") || Why(n, s.Str("act")) != null) return null; try { var o = new Obj("do", "prog", "name", n, "act", s["act"]); foreach (var kv in Val(s.Str("act"), s)) o[kv.Key] = kv.Value; return o; } catch (Fail) { return null; } }
    public static string StepText(Obj s) => s.Str("name") + ": " + Say(s.Str("act"), s);

    // ── 늘 지킬 것 ──
    readonly Dictionary<(int, long), Obj> _orig = new(); readonly HashSet<(int, long, string)> _done = new(); readonly Dictionary<string, Obj> _state = new(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string, (List<long> at, long rest)> _blk = new(StringComparer.OrdinalIgnoreCase);
    public object Set(Ctx c, Obj a)
    {
        Here(); NeedAlways(c); var exe = MemAuto.Exe(a.Str("exe", "")) ?? throw new Fail("args", L.S("프로그램 파일 이름을 넣으세요.", "Enter the program's file name.")); a["name"] = exe; Refuse(Why(exe, a.Bool("block") ? "block" : a.Int("cpu") > 0 ? "cpu" : null, h.Cfg.Protect)); var was = Of("apps").FirstOrDefault(x => Same(x.Str("exe"), exe)); var m = was == null ? new Obj("exe", exe) : Copy(was); foreach (var k in new[] { "priority", "eco", "cores", "cpu", "block" }) if (a.Has(k)) m[k] = a[k]; if (a.Bool("clear")) m = new Obj("exe", exe);
        var r = One(m); if (r?.Bool("block") == true && was?.Bool("block") != true) Ops.Sure(c, a); if (r?.Count > 1 && was == null && Of("apps").Count >= 100) throw new Fail("args", "100"); if (Json.Write(r) == Json.Write(was ?? new Obj("exe", exe))) return new Obj("ok", true); var l = Of("apps").Where(x => !Same(x.Str("exe"), exe)).ToList(); if (r?.Count > 1) l.Add(r); Put(l, exe);
        var id = Keep(new U_ { Conf = true, Exe = exe, Rule = was }, c.Who, L.S($"{exe}: 늘 지킬 것 바꾸기", $"{exe}: standing settings changed")); return new Obj("ok", true, "undo", id);
    }
    void Put(List<Obj> l, string exe) { lock (_run) { Restore(exe); lock (_lk) { _state.Remove(exe); _blk.Remove(exe); } Save("apps", l.Select(x => (object)x).ToList()); } if (Demo.On) foreach (var r in l) lock (_lk) _state[r.Str("exe")] = new Obj("t", Now, "ok", true, "n", 1); }
    /// <summary>우리가 바꾼 것을 바꾸기 전으로 (지금 켜져 있는 것)</summary>
    void Restore(string exe) { foreach (var p in h.Col.Procs().Where(p => Same(p.Str("name"), exe)).ToList()) { var k = K(p); lock (_lk) { _done.RemoveWhere(x => x.Item1 == k.Item1 && x.Item2 == k.Item2); } if (!_orig.Remove(k, out var v)) continue; try { if (v.Has("cpu")) Apply(p, "cpu", new Obj("pct", v.Int("cpu"))); if (v.Has("priority")) Apply(p, "restore", v); } catch (Exception ex) when (ex is Fail) { Log.Write($"prog restore {exe}: {ex.Message}"); } } }
    void Standing(List<Obj> ps, List<Obj> rs)
    {
        foreach (var p in ps)
        {
            if (p.Bool("sys")) continue; var r = rs.FirstOrDefault(x => Same(x.Str("exe"), p.Str("name"))); if (r == null) continue; var k = K(p); var key = (k.Item1, k.Item2, Json.Write(r)); lock (_lk) if (!_done.Add(key)) continue; var exe = r.Str("exe"); if (WMem.Fake && !WMem.Mine(k.Item1) || Why(p.Str("name"), r.Bool("block") ? "block" : null, h.Cfg.Protect) != null) continue; string why = null; try
            {
                if (r.Bool("block")) { if (!Allowed(exe)) { lock (_lk) _done.Remove(key); continue; } Apply(p, "end", new()); Event(exe, "blocked"); }
                else
                {
                    var o = WProg.Peek(k.Item1) ?? throw new NeedAdmin(); if (_orig.TryGetValue(k, out var old)) o = old; if (r.Bool("eco")) Apply(p, "eco.on", new()); if (r.Str("priority") is { } pr) Apply(p, "priority", new Obj("level", pr)); if (r.Str("cores") is { } co) Apply(p, "cores", new Obj("mask", co)); _orig[k] = o; if (r.Int("cpu") > 0) { int was = CpuOf(p); Apply(p, "cpu", new Obj("pct", r["cpu"])); if (!o.Has("cpu")) o["cpu"] = was; }
                }
            }
            catch (Fail f) when (f.Code == "gone") { continue; } catch (NeedAdmin) { why = L.S("관리자 권한으로 도는 프로그램입니다. 관리 권한을 켜면 겁니다.", "It runs as admin. Turn on admin rights to apply this."); } catch (Fail f) { why = f.Message; }
            lock (_lk) _state[exe] = new Obj("t", Now, "ok", why == null, "why", why, "pid", k.Item1); if (why != null) Log.Write($"prog {exe} ({k.Item1}): {why}");
        }
    }
    /// <summary>막아 둔 프로그램이 자꾸 다시 켜지면(1분에 10번) 10분 쉬고 알림</summary>
    bool Allowed(string exe) { lock (_lk) { var (at, rest) = _blk.TryGetValue(exe, out var b) ? b : (new List<long>(), 0); if (rest > Now) return false; at.RemoveAll(x => Now - x >= 60); if (at.Count >= 10) { _blk[exe] = (new(), Now + 600); h.Alerts?.Now("prog:blk:" + exe + Now, "warn", L.S($"막아 둔 프로그램이 자꾸 켜집니다: {exe}", $"A blocked program keeps starting: {exe}"), L.S("다른 것이 계속 다시 켜고 있어 10분 동안 그대로 둡니다.", "Something keeps starting it again, so it is left alone for 10 minutes."), "process/always"); return false; } at.Add(Now); _blk[exe] = (at, 0); return true; } }

    // ── 지켜볼 것 ──
    sealed class W_ { public bool? Run; public long At, CpuAt; public bool CpuTold, MemTold; public double Cpu; public long Mem; } readonly Dictionary<string, W_> _w = new(StringComparer.OrdinalIgnoreCase); readonly List<Obj> _log = new();
    public object Watch(Ctx c, Obj a)
    {
        Here(); NeedAlways(c); var exe = MemAuto.Exe(a.Str("exe", "")) ?? throw new Fail("args", L.S("프로그램 파일 이름을 넣으세요.", "Enter the program's file name.")); a["name"] = exe; var l = Of("watch").Where(x => !Same(x.Str("exe"), exe)).ToList(); if (!a.Bool("off")) { if (l.Count >= 50) throw new Fail("args", "50"); l.Add(new Obj("exe", exe, "up", a["up"], "down", a.Bool("down", true), "cpu", a["cpu"], "mem", a["mem"], "mins", a.Int("mins", 5))); } else lock (_lk) _w.Remove(exe); Save("watch", l.Select(x => (object)x).ToList()); return new Obj("ok", true);
    }
    void Event(string exe, string kind) { lock (_lk) { _log.Add(new Obj("t", Now, "exe", exe, "kind", kind)); if (_log.Count > 600) _log.RemoveRange(0, 100); _dirty = true; } h.Fire("prog", new Obj("log", true)); }
    public object Logs(int max) { lock (_lk) return Enumerable.Reverse(_log).Take(max).ToList(); }
    void Watching(List<Obj> ps, List<Obj> ws)
    {
        foreach (var w in ws)
        {
            var exe = w.Str("exe"); var l = ps.Where(p => Same(p.Str("name"), exe)).ToList(); W_ s; lock (_lk) if (!_w.TryGetValue(exe, out s)) _w[exe] = s = new(); bool run = l.Count > 0; s.Cpu = l.Sum(p => p.Num("cpu")); s.Mem = l.Sum(p => p.Long("mem")); void Tell(string k, string lv, string t, string b) => h.Alerts?.Now($"prog:{k}:{exe}:{Now}", lv, t, b, "process/watch");
            if (s.Run != run) { bool first = s.Run == null; s.Run = run; s.At = run ? l.Min(p => p.Long("start")) : Now; if (!first) { Event(exe, run ? "up" : "down"); if (run && w.Bool("up")) Tell("up", "info", L.S($"켜졌습니다: {exe}", $"Started: {exe}"), ""); if (!run && w.Bool("down")) Tell("down", "warn", L.S($"꺼졌습니다: {exe}", $"No longer running: {exe}"), ""); } }
            if (w.Int("cpu") > 0) { if (s.Cpu >= w.Int("cpu")) { if (s.CpuAt == 0) s.CpuAt = Tick; if (!s.CpuTold && Tick - s.CpuAt >= w.Int("mins") * (_quick ? 1000L : 60000L)) { s.CpuTold = true; Event(exe, "cpu"); Tell("cpu", "warn", L.S($"CPU 를 오래 많이 씁니다: {exe}", $"Busy for a long time: {exe}"), L.S($"{w["mins"]}분 넘게 {w["cpu"]}% 이상입니다. 지금 {s.Cpu:0}%.", $"Above {w["cpu"]}% for {w["mins"]} minutes, now {s.Cpu:0}%.")); } } else { s.CpuAt = 0; if (s.Cpu < w.Int("cpu") * 0.8) s.CpuTold = false; } }
            if (w.Int("mem") > 0) { long lim = (long)w.Int("mem") << 20; if (s.Mem >= lim && !s.MemTold) { s.MemTold = true; Event(exe, "mem"); Tell("mem", "warn", L.S($"메모리를 많이 씁니다: {exe}", $"Using a lot of memory: {exe}"), L.S($"지금 {U.Size(s.Mem)}, 정한 기준은 {U.Size(lim)} 입니다.", $"Now {U.Size(s.Mem)}, your mark is {U.Size(lim)}.")); } else if (s.Mem < lim * 0.9) s.MemTold = false; }
        }
    }

    // ── 앱마다 쓴 양 (켜 둘 때만, 이 PC 안에만, 30일) ──
    readonly Dictionary<string, Dictionary<string, double[]>> _use = new(); readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase); Dictionary<int, (long cpu, long io, long start)> _last; long _useAt; bool _dirty;
    void Use(List<Obj> ps)
    {
        double mins = _useAt == 0 ? 0 : Math.Min(3, (Tick - _useAt) / 60000.0); var t = WProcs.Totals; var old = _last; long since = Now - (long)Math.Ceiling((Tick - _useAt) / 1000.0) - 1; _useAt = Tick; _last = t; if (old == null || ReferenceEquals(old, t)) return; var day = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); lock (_lk)
        {
            if (!_use.TryGetValue(day, out var d)) { _use[day] = d = new(StringComparer.OrdinalIgnoreCase); foreach (var k in _use.Keys.Order().SkipLast(30).ToList()) _use.Remove(k); } var ran = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in ps) { int pid = p.Int("pid"); if (pid <= 4 || !t.TryGetValue(pid, out var n)) continue; bool had = old.TryGetValue(pid, out var o) && o.start == n.start; if (!had) { if (p.Long("start") < since) continue; o = (0, 0, n.start); } var exe = p.Str("name"); if (!d.TryGetValue(exe, out var v)) { if (d.Count >= 600) continue; d[exe] = v = new double[4]; } v[0] += Math.Max(0, n.cpu - o.cpu) / 1e7; v[1] += Math.Max(0, n.io - o.io); ran[exe] = ran.GetValueOrDefault(exe) + p.Long("mem"); if (p.Str("desc", "").Length > 0) _names[exe] = p.Str("desc"); }
            foreach (var (exe, m) in ran) { d[exe][2] += mins; d[exe][3] = Math.Max(d[exe][3], m); } _dirty = true;
        }
    }
    public object Usage(int days)
    {
        Here(); if (Demo.On) return new Obj("on", true, "days", days, "items", new[] { ("blender.exe", "Blender", 41200.0, 8.2, 0.02, 1310.0, 6.1), ("chrome.exe", "Google Chrome", 15800, 3.1, 14.2, 4020, 2.4), ("obs64.exe", "OBS Studio", 9900, 21.5, 6.8, 640, 0.9), ("Code.exe", "Visual Studio Code", 6100, 1.9, 0.4, 2100, 1.3), ("jellyfin.exe", "Jellyfin Media Server", 2400, 64, 88, 10080, 0.5) }.Select(x => (object)new Obj("exe", x.Item1, "name", x.Item2, "cpu", x.Item3 * days / 7, "io", (long)(x.Item4 * days / 7 * (1 << 30)), "mins", x.Item6 * days / 7, "mem", (long)(x.Item7 * (1 << 30)))).ToList());
        var from = DateTime.Now.AddDays(1 - days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); lock (_lk) { var r = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase); foreach (var (_, d) in _use.Where(x => string.CompareOrdinal(x.Key, from) >= 0)) foreach (var (e, v) in d) { if (!r.TryGetValue(e, out var s)) r[e] = s = new double[4]; for (int i = 0; i < 3; i++) s[i] += v[i]; s[3] = Math.Max(s[3], v[3]); } return new Obj("on", S.Bool("usage"), "days", days, "since", _use.Count == 0 ? null : _use.Keys.Min(), "items", r.OrderByDescending(x => x.Value[0]).Take(300).Select(x => (object)new Obj("exe", x.Key, "name", _names.GetValueOrDefault(x.Key, WMem.Bare(x.Key)), "cpu", Math.Round(x.Value[0], 1), "io", (long)x.Value[1], "mins", Math.Round(x.Value[2], 1), "mem", (long)x.Value[3])).ToList()); }
    }
    /// <summary>쓴 양 적기 켜고 끄기 · 적은 것 지우기</summary>
    public object Keep(Ctx c, Obj a) { Here(); NeedAlways(c); if (a.Bool("clear")) { lock (_lk) { _use.Clear(); _last = null; _useAt = 0; _dirty = true; } Store(); } if (a.Has("on")) Save("usage", a.Bool("on")); return new Obj("ok", true); }

    // ── 다른 PC ──
    static bool Reach(Ctx c) => Near(c) || c.S?.Role >= Role.Admin && c.S.Progs;
    /// <summary>이어 둔 PC 의 같은 일을 대신 물음. 그쪽에서도 이 PC 가 받은 권한으로 다시 검사함</summary>
    public object Far(Ctx c, Obj a)
    {
        if (!Reach(c)) throw new Fail("forbidden", L.S("다른 PC 의 프로그램은 관리자이면서 프로그램 권한이 있는 접속만 볼 수 있습니다.", "Only an admin connection with the program permission can reach programs on other PCs.")); if (!h.Cfg.IsOn("peer")) throw new Fail("module_off", L.S("이 PC 에서 꺼 둔 기능입니다.", "This feature is turned off on the PC.")); var what = a.Str("do", ""); var x = Copy(a.Sub("args") ?? new()); bool read = what is "list" or "detail" or "icons" or "usage" or "log"; if (!read && what is not ("act" or "undo" or "set" or "watch" or "keep" or "startup")) throw new Fail("args", "do");
        if (what is "set" or "watch" or "keep") NeedAlways(c); if (what == "act" && x.Str("act") is "end" or "close" || what == "set" && x.Bool("block")) { Ops.Sure(c, a); x["confirm"] = true; } else x.Remove("confirm"); if (Demo.On) return what == "startup" ? new Obj("ok", true) : Ops.All["prog." + what].Run(c, x); string pc = a.Str("pc", ""), name = h.Peers.NameOf(pc), t = $"pc={name} {what} {x.Str("act")} {x.Str("exe") ?? x.Str("id")}".Trim();
        try { var r = h.Peers.Ask(pc, what == "startup" ? "startup.set" : "prog." + what, x); if (r is Obj o) o.Remove("pcs"); if (!read) Ops.Audit(c, "prog.far", t, true); return r; } catch (Exception ex) when (!read) { Ops.Audit(c, "prog.far", t, false, ex.Message); throw; }
    }

    // ── 돌기 ──
    Thread _t; volatile bool _stop; readonly AutoResetEvent _wake = new(false); long _seen = -1L << 40, _storeAt; readonly object _run = new(); string P => Path.Combine(App.DataDir, "prog-state.json");
    public void Start()
    {
        if (Demo.On) { Seed(); return; } if (!App.Win) return; Load(); h.Helper.Changed += () => { lock (_lk) if (h.Helper.Ready) { var bad = _state.Where(x => !x.Value.Bool("ok")).Select(x => x.Value.Int("pid")).ToHashSet(); _done.RemoveWhere(k => bad.Contains(k.Item1)); } _wake.Set(); };
        _t = new Thread(() => { while (!_stop) { var rs = Of("apps"); var ws = Of("watch"); bool use = S.Bool("usage"), on = h.Cfg.IsOn("process") && (rs.Count > 0 || ws.Count > 0 || use); if (on) try { lock (_run) Once(use); } catch (Exception ex) { Log.Write("prog: " + ex.Message); } if (_dirty && Tick - _storeAt > 300000) Store(); _wake.WaitOne(_quick ? 300 : rs.Any(r => r.Bool("block")) ? 2000 : on ? 5000 : 60000); } }) { IsBackground = true, Name = "prog", Priority = ThreadPriority.BelowNormal }; _t.Start();
    }
    void Once(bool use)
    {
        var ps = h.Col.Procs(); var rs = Of("apps"); if (rs.Count > 0) Standing(ps, rs); Watching(ps, Of("watch")); if (use && Tick - _useAt >= (_quick ? 900 : 30000)) Use(ps); var alive = ps.Select(K).ToHashSet(); lock (_lk) { _done.RemoveWhere(k => !alive.Contains((k.Item1, k.Item2))); foreach (var k in _cpu.Keys.Where(k => !alive.Contains(k)).ToList()) _cpu.Remove(k); foreach (var k in _mem.Keys.Where(k => !alive.Contains(k)).ToList()) _mem.Remove(k); } foreach (var k in _orig.Keys.Where(k => !alive.Contains(k)).ToList()) _orig.Remove(k);
    }
    void Load() { try { if (!File.Exists(P)) return; var o = Json.ParseObj(File.ReadAllText(P)); _log.AddRange((o.List("log") ?? new()).OfType<Obj>()); if (o.Sub("names") is { } n) foreach (var kv in n) _names[kv.Key] = kv.Value as string ?? ""; if (o.Sub("use") is { } u) foreach (var d in u) if (d.Value is Obj x) { var m = _use[d.Key] = new(StringComparer.OrdinalIgnoreCase); foreach (var e in x) if (e.Value is List<object> { Count: 4 } v) m[e.Key] = v.Select(q => Convert.ToDouble(q, CultureInfo.InvariantCulture)).ToArray(); } } catch (Exception ex) { Log.Write("prog state: " + ex.Message); } }
    void Store() { _storeAt = Tick; string t; lock (_lk) { _dirty = false; var u = new Obj(); foreach (var (d, m) in _use) { var x = new Obj(); foreach (var (e, v) in m) x[e] = v.Select(q => (object)Math.Round(q, 2)).ToList(); u[d] = x; } var n = new Obj(); foreach (var (e, v) in _names) if (_use.Values.Any(m => m.ContainsKey(e))) n[e] = v; t = Json.Write(new Obj("log", _log.Cast<object>().ToList(), "use", u, "names", n)); } try { App.WriteAtomic(P, t); } catch (Exception ex) { Log.Write("prog state: " + ex.Message); } }
    public void Dispose() { _stop = true; _wake.Set(); _t?.Join(2000); if (_t != null && _dirty) Store(); WProg.Free(); }
    void Seed()
    {
        if (Of("apps").Count > 0) return; h.Cfg.Prog = Clean(new Obj("usage", true, "apps", new List<object> { new Obj("exe", "python.exe", "eco", true, "cpu", 40), new Obj("exe", "obs64.exe", "priority", "above") }, "watch", new List<object> { new Obj("exe", "jellyfin.exe", "down", true, "cpu", 60, "mins", 10), new Obj("exe", "postgres.exe", "down", true, "mem", 2048) })); long n = Now;
        foreach (var e in new[] { "python.exe", "obs64.exe" }) _state[e] = new Obj("t", n - 4000, "ok", true); _w["jellyfin.exe"] = new W_ { Run = true, At = n - 90000, Cpu = 1.1, Mem = 428L << 20 }; _w["postgres.exe"] = new W_ { Run = true, At = n - 400000, Cpu = .9, Mem = 168L << 20 }; _log.Add(new Obj("t", n - 90100, "exe", "jellyfin.exe", "kind", "down")); _log.Add(new Obj("t", n - 90000, "exe", "jellyfin.exe", "kind", "up"));
    }
}
