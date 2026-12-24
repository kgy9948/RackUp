// 메모리 지켜보기: 자동 정리(프리셋 · 직접 정한 기준) · 앱마다의 상한 · 새는 앱 찾기 · 게임과 쉬는 시간 · 앞뒤 기록.
//  MemNow 1.6.0 (커밋 ed37630) 의 Presets · Labs · Procs.Leaks · History 를 옮김. 처음에는 모두 꺼져 있음.
//  MemNow 와 달리: '극한'도 메모리가 넉넉하면 쉬고, 비워도 소용이 없으면 간격을 늘림 (비우고 → 다시 읽고 → 비우는 헛일을 막으려고).
using RackUp.Win;

namespace RackUp;

public sealed class MemAuto(Host h) : IDisposable
{
    static long Tick => Environment.TickCount64; Obj S => h.Cfg.Mem; bool On(string k) => S.Bool(k); string Preset => S.Str("preset", "off"); List<string> Skip => S.Strs("skip");
    Thread _t; volatile bool _stop; readonly AutoResetEvent _wake = new(false); readonly object _lk = new(); long _seen, _cleanAt = -1L << 40, _lookAt; Obj _look = new(); int _waste; string _why; readonly bool _quick = WMem.Fake;
    static readonly string[] Presets = { "off", "optimal", "efficient", "extreme", "custom" }, Flags = { "full", "idle", "guard", "min", "forecast", "paging", "leak" };
    public static List<string> Level(string l) => l switch { "light" => new() { "low" }, "standby" => new() { "standby" }, "all" => new() { "ws", "modified", "cache", "standby", "combine" }, "apps" => new() { "apps" }, _ => throw new Fail("args", "level") };

    // ── 설정 ──
    public static string Exe(string s) { s = U.Clean(s, 80).Trim(); return s.Length == 0 || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? null : s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s : s + ".exe"; }
    public static Obj Clean(Obj o)
    {
        var r = new Obj("preset", Presets.Contains(o.Str("preset")) ? o.Str("preset") : "off", "who", o.Str("who") is "rackup" or "memnow" ? o.Str("who") : "", "pct", Math.Clamp(o.Int("pct", 85), 50, 98), "mins", Math.Clamp(o.Int("mins", 10), 2, 1440), "what", o.Strs("what").Where(WMem.Kinds.Contains).Distinct().Select(x => (object)x).ToList() is { Count: > 0 } w ? w : new List<object> { "low" });
        foreach (var f in Flags) r[f] = o.Bool(f); r["skip"] = o.Strs("skip").Select(Exe).Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase).Take(100).Select(x => (object)x).ToList();
        r["limits"] = (o.List("limits") ?? new()).OfType<Obj>().Select(x => new Obj("exe", Exe(x.Str("exe", "")), "mode", x.Str("mode") is "hard" or "low" ? x.Str("mode") : "soft", "mb", x.Str("mode") == "low" ? 0 : Math.Clamp(x.Int("mb", 1024), 50, 1 << 20))).Where(x => x.Str("exe") != null).DistinctBy(x => x.Str("exe").ToLowerInvariant()).Take(50).Select(x => (object)x).ToList();
        var b = new Obj(); if (o.Sub("back") is { } ob) foreach (var t in WMem.Tunes) if (ob.Str(t.Id) is { Length: > 0 and < 200 } v) b[t.Id] = v; r["back"] = b; return r;
    }
    public object Set(Ctx c, Obj a)
    {
        Rules.May(c); var o = Clean(S); foreach (var k in new[] { "preset", "who", "pct", "mins", "what", "skip", "limits" }.Concat(Flags)) if (a.Has(k)) o[k] = a[k]; o = Clean(o); foreach (var x in o.List("limits").OfType<Obj>()) if (WProcs.Protected(x.Str("exe"), 99)) throw new Fail("protected", L.S($"{x.Str("exe")} 은(는) Windows 핵심이라 묶을 수 없습니다.", $"{x.Str("exe")} is part of Windows and cannot be limited."));
        if (o.Str("preset") != Preset) { _cleanAt = -1L << 40; _waste = 0; } h.Cfg.Mem = o; h.Cfg.Save(); lock (_done) _done.Clear(); _wake.Set(); h.Fire("mem", new Obj("changed", true)); return State(c);
    }

    // ── 누가 자동으로 정리하나 (MemNow 와 둘 중 하나만) ──
    (bool here, bool run, string preset) MemNow() { var (here, run) = h.Now?.Has("MemNow") ?? (false, false); if (!run && WMem.FakeOf("look")?.Str("memnow") == null && !Demo.On) try { run = h.Col.Procs().Any(p => p.Str("name", "").ToLowerInvariant() is "memup.exe" or "memnow.exe") && !WMem.Fake; } catch { } var p = Look().Str("memnow"); if (WMem.Fake && p != null) here = run = true; return (here || run, run, p); }
    /// <summary>지금 RackUp 이 자동 정리를 쉬는 까닭. null = 맡고 있음</summary>
    string Rest(out string code)
    {
        code = "off"; if (Preset == "off") return ""; var m = MemNow(); if (S.Str("who") == "memnow") { code = "memnow"; return L.S("MemUp 이 맡기로 했습니다.", "MemUp does this."); } if (m.here && S.Str("who") != "rackup") { code = "ask"; return L.S("MemUp 도 설치되어 있습니다. 누가 자동으로 정리할지 먼저 고르세요.", "MemUp is installed too. Choose which one cleans automatically."); }
        if (m.run && m.preset != "off") { code = "both"; return L.S("MemUp 의 자동 정리가 켜져 있어 쉬고 있습니다. MemUp 에서 프리셋을 '끔'으로 바꾸거나 MemUp 을 끄세요.", "Resting because MemUp's own automatic clean-up is on. Set its preset to Off, or quit MemUp."); } code = "on"; return null;
    }
    public Obj Look() { lock (_lk) { if (_look.Count > 0 && Tick - _lookAt < (_quick ? 200 : 8000)) return _look; _lookAt = Tick; } Obj o; try { o = Demo.On || !App.Win ? new Obj("fg", 0) : App.Split ? h.Pipe?.Agent?.Call("look", new(), 5000) as Obj ?? new Obj("fg", 0) : LookHere(); } catch { o = new Obj("fg", 0); } return _look = o; }
    /// <summary>로그인한 사용자 쪽에서: 앞 창 · 쉬는 시간 · MemNow 의 프리셋</summary>
    public static Obj LookHere()
    {
        var o = WMem.Look(); if (WMem.Fake) return o; foreach (var n in new[] { "MemUp", "MemNow" }) try { var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NAMU.LABS", n, "settings.json"); if (!File.Exists(p)) continue; o["memnow"] = Json.ParseObj(File.ReadAllText(p)).Str("preset", "optimal"); break; } catch { } return o;
    }

    // ── 돌기 ──
    public void Start() { Load(); if (Demo.On || !App.Win) return; _t = new Thread(() => { while (!_stop) { bool busy = Preset != "off" || Flags.Any(On) || S.List("limits")?.Count > 0 || Tick - _seen < 30000; if (busy && h.Cfg.IsOn("memory")) try { Once(); } catch (Fail f) { _why = f.Message; } catch (Exception ex) { Log.Write("mem: " + ex.Message); } _wake.WaitOne(_quick ? 250 : busy ? 5000 : 60000); } }) { IsBackground = true, Name = "mem", Priority = ThreadPriority.BelowNormal }; _t.Start(); }
    public void Dispose() { _stop = true; _wake.Set(); _t?.Join(2000); }
    long _recAt; bool _idleDone; string _fullKey = ""; bool _fcst, _page; readonly HashSet<(int, long, string)> _done = new(); readonly HashSet<(int, long)> _guarded = new(); readonly Dictionary<int, long> _minAt = new(); readonly HashSet<int> _minDone = new();
    bool Admin => WMem.CanAdmin || h.Helper?.Ready == true;
    void Once()
    {
        var m = (WMem.FakeOf("stat") ?? h.Col.Last)?.Sub("mem"); if (m == null) return; double used = m.Num("pct"); bool rec = On("leak") || On("guard") || Tick - _seen < 30000; List<Obj> ps = null; List<Obj> Ps() => ps ??= h.Col.Procs();
        lock (_sys) { _sys.Add((Now, m.Num("used"), m.Num("commit"))); _sys.RemoveAll(x => Now - x.t > 600); } if (rec && Tick - _recAt >= (_quick ? 200 : 10000)) { _recAt = Tick; Record(Ps()); }
        Limits(Ps); var lk = Look(); int fg = lk.Int("fg"), full = On("full") ? lk.Int("full") : 0;
        if (Rest(out _) == null) Auto(used, fg, full, Ps); if (On("idle")) { double idle = lk.Num("idle"); if (idle < 60) _idleDone = false; else if (idle >= 300 && !_idleDone) { _idleDone = true; Run("idle", new() { "modified", "standby", "combine" }, null); } }
        if (full > 0) { var k = full + "@" + (Ps().FirstOrDefault(p => p.Int("pid") == full)?.Long("start") ?? 0); if (k != _fullKey) { _fullKey = k; if (Admin) { try { Ops.Self(h, "mem.one", new Obj("pid", full, "act", "normal")); } catch (Fail) { } Run("full", new() { "standby" }, null); } } }
        if (On("guard")) foreach (var l in Find(5, 5, 40L << 20, 0.9)) { var k = (l.Int("pid"), l.Long("start")); if (k.Item1 == fg || WMem.Skipped(l.Str("name"), Skip) || !_guarded.Add(k)) continue; bool ok = false; foreach (var act in new[] { "trim", "low" }) try { ok |= ((Obj)Ops.Self(h, "mem.one", new Obj("pid", k.Item1, "start", k.Item2, "act", act))).Bool("ok"); } catch (Fail) { } if (ok) h.Alerts?.Now("mem:leak:" + k, "warn", L.S($"메모리가 계속 느는 앱: {l.Str("name")}", $"Memory keeps growing: {l.Str("name")}"), L.S($"1분에 {l.Num("rate"):0.0} MB 씩 늘어, 쉬는 메모리를 돌려받고 우선순위를 낮췄습니다.", $"It grows {l.Num("rate"):0.0} MB a minute, so its idle memory was taken back and its priority lowered."), "memory/leaks"); }
        if (On("min")) Minimised(lk, Ps); if (On("forecast")) { var (r, c) = Predict(m); double x = new[] { r, c }.Where(v => v >= 0).DefaultIfEmpty(1e9).Min(); if (x < 20 && !_fcst) { _fcst = true; h.Alerts?.Now("mem:soon:" + Now / 60, "warn", L.S("메모리가 곧 찰 것 같습니다", "Memory will be full soon"), L.S($"지금처럼 늘면 {Math.Max(1, x):0}분쯤 뒤입니다.", $"In about {Math.Max(1, x):0} minutes at this pace."), "memory"); } else if (x > 40) _fcst = false; }
        if (On("paging")) { double cm = m.Num("commitMax") > 0 ? 100 * m.Num("commit") / m.Num("commitMax") : 0; if (cm >= 90 && !_page) { _page = true; h.Alerts?.Now("mem:commit:" + Now / 60, "bad", L.S("쓸 수 있는 메모리의 한도에 가깝습니다", "Close to the memory limit"), L.S($"RAM 과 페이지 파일을 더한 한도의 {cm:0}% 입니다. 곧 '메모리 부족' 오류가 날 수 있습니다.", $"{cm:0}% of RAM plus page file. “Out of memory” errors may follow."), "memory"); } else if (cm < 85) _page = false; }
        if (ps != null) { var alive = ps.Select(p => (p.Int("pid"), p.Long("start"))).ToHashSet(); lock (_done) _done.RemoveWhere(k => !alive.Contains((k.Item1, k.Item2))); _guarded.RemoveWhere(k => !alive.Contains(k)); WMem.Forget(alive); }
    }
    static long Now => U.Now;
    void Auto(double used, int fg, int full, Func<List<Obj>> ps)
    {
        var p = Preset; double free = 100 - used, mins = (Tick - _cleanAt) / (_quick ? 100.0 : 60000.0); if (full > 0 && p != "optimal") return; mins /= 1 << Math.Min(_waste, 4);   // 두 번 잇달아 소용이 없으면 2 · 4 · 8 · 16배로 뜸하게
        var what = p switch { "optimal" when free < 15 && mins >= 2 => new List<string> { "low" }, "efficient" when free < 25 && mins >= 10 => new() { "apps", "standby" }, "extreme" when free < 40 && mins >= 3 => new() { "ws", "modified", "cache", "standby", "combine" }, "custom" when used >= S.Int("pct", 85) && mins >= S.Int("mins", 10) => S.Strs("what"), _ => null }; if (what == null) return;
        if (!Admin) { what = what.Where(x => x == "apps").ToList(); if (what.Count == 0) { _why = L.S("관리 권한이 꺼져 있어 쉬고 있습니다. 켜 두거나 Windows 서비스로 돌리면 됩니다.", "Resting: admin rights are off. Turn them on, or run RackUp as a Windows service."); return; } } _cleanAt = Tick; var r = Run("auto:" + p, what, fg > 0 ? new List<object> { fg } : null); if (r == null) return; _why = null; double gain = r.Num("freed") / Math.Max(1, h.Col.Last?.Sub("mem").Num("total") ?? 1); _waste = gain < 0.01 ? _waste + 1 : 0;
    }
    Obj Run(string by, List<string> what, List<object> keep) { try { var r = (Obj)Ops.Self(h, "mem.clean", new Obj("what", what, "skip", Skip, "keep", keep ?? new())); Did(by, r); return r; } catch (NeedAdmin) { _why = L.S("관리 권한이 필요합니다.", "Admin rights are needed."); return null; } }
    void Limits(Func<List<Obj>> ps)
    {
        var ls = S.List("limits")?.OfType<Obj>().ToList(); if (!(ls?.Count > 0)) return; foreach (var p in ps()) { var l = ls.FirstOrDefault(x => WMem.Bare(x.Str("exe")).Equals(WMem.Bare(p.Str("name")), StringComparison.OrdinalIgnoreCase)); if (l == null || p.Bool("sys")) continue; var k = (p.Int("pid"), p.Long("start"), Json.Write(l)); lock (_done) if (!_done.Add(k)) continue; bool ok = false; string why = null; try { ok = ((Obj)Ops.Self(h, "mem.one", new Obj("pid", k.Item1, "start", k.Item2, "act", l.Str("mode"), "mb", l["mb"]))).Bool("ok"); } catch (Fail f) { why = f.Message; } lock (_limited) _limited[l.Str("exe")] = new Obj("t", Now, "ok", ok, "why", why, "pid", k.Item1); if (!ok) Log.Write($"mem limit {l.Str("exe")} ({k.Item1}): {why ?? "failed"}"); }
    }
    readonly Dictionary<string, Obj> _limited = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>10분 넘게 최소화해 둔 앱의 메모리를 한 번 돌려받음 (다시 열면 다음 번에 또)</summary>
    void Minimised(Obj lk, Func<List<Obj>> ps) { var l = (lk.List("min") ?? new()).Select(x => (int)Convert.ToInt64(x)).ToHashSet(); foreach (var k in _minAt.Keys.Where(k => !l.Contains(k)).ToList()) { _minAt.Remove(k); _minDone.Remove(k); } foreach (var pid in l) { if (!_minAt.TryGetValue(pid, out var at)) { _minAt[pid] = Tick; continue; } if (Tick - at < (_quick ? 500 : 600000) || _minDone.Contains(pid)) continue; _minDone.Add(pid); var p = ps().FirstOrDefault(x => x.Int("pid") == pid); if (p == null || WMem.Skipped(p.Str("name"), Skip)) continue; try { Ops.Self(h, "mem.one", new Obj("pid", pid, "act", "trim")); } catch (Fail) { } } }

    // ── 새는 앱: 꾸준히 늘기만 하는 것 (약속한 메모리를 10초마다, 30분) ──
    readonly Dictionary<(int, long), (string name, List<(double t, double v)> s)> _h = new(); readonly List<(long t, double used, double commit)> _sys = new();
    void Record(List<Obj> ps) { double t = Tick / (_quick ? 200.0 : 60000.0); lock (_h) { var alive = new HashSet<(int, long)>(); foreach (var p in ps) { var k = (p.Int("pid"), p.Long("start")); alive.Add(k); if (!_h.TryGetValue(k, out var x)) _h[k] = x = (p.Str("name"), new()); x.s.Add((t, p.Num("commit"))); if (x.s.Count > 190) x.s.RemoveRange(0, 10); } foreach (var k in _h.Keys.Where(k => !alive.Contains(k)).ToList()) _h.Remove(k); } }
    /// <summary>기울기 · 맞는 정도(R²) · 늘어난 양이 모두 기준을 넘는 것만</summary>
    public static (double rate, double r2) Fit(List<(double t, double v)> s) { double n = s.Count, sx = 0, sy = 0, xx = 0, xy = 0, yy = 0, t0 = s[0].t; foreach (var (t, v) in s) { double x = t - t0, y = v / 1048576; sx += x; sy += y; xx += x * x; xy += x * y; yy += y * y; } double d = n * xx - sx * sx; if (d <= 0) return (0, 0); double k = n * xy - sx * sy, r = k / Math.Sqrt(Math.Max(1e-9, d * (n * yy - sy * sy))); return (k / d, r * r); }
    List<Obj> Find(double min, double rate, long grow, double r2) { lock (_h) return _h.Where(x => x.Value.s.Count >= 6 && x.Value.s[^1].t - x.Value.s[0].t >= min && x.Value.s[^1].v - x.Value.s[0].v >= grow).Select(x => (x, f: Fit(x.Value.s))).Where(x => x.f.rate >= rate && x.f.r2 >= r2).OrderByDescending(x => x.f.rate).Take(50).Select(q => new Obj("pid", q.x.Key.Item1, "start", q.x.Key.Item2, "name", q.x.Value.name, "rate", Math.Round(q.f.rate, 1), "fit", Math.Round(q.f.r2, 2), "from", q.x.Value.s[0].v, "now", q.x.Value.s[^1].v, "mins", Math.Round(q.x.Value.s[^1].t - q.x.Value.s[0].t, 1))).ToList(); }
    public object Leaks() { Interlocked.Exchange(ref _seen, Tick); _wake.Set(); if (Demo.On) return new Obj("mins", 24.0, "items", new List<Obj> { new("pid", 11280, "start", 0L, "name", "node.exe", "rate", 6.4, "fit", 0.97, "from", 390L << 20, "now", 544L << 20, "mins", 24.0) }); double m; lock (_h) m = _h.Count == 0 ? 0 : _h.Values.Max(x => x.s[^1].t - x.s[0].t); return new Obj("mins", Math.Round(m, 1), "items", Find(5, 1, 40L << 20, 0.8)); }
    /// <summary>지금 추세로 RAM · 한도가 찰 때까지 몇 분 (-1 늘지 않음 · -2 아직 모름)</summary>
    (double ram, double commit) Predict(Obj m) { List<(long t, double used, double commit)> l; lock (_sys) l = _sys.Where(x => Now - x.t <= 300).ToList(); if (l.Count < 20 || l[^1].t - l[0].t < 90) return (-2, -2); double S1(Func<(long t, double used, double commit), double> f) => Fit(l.Select(x => (x.t / 60.0, f(x))).ToList()).rate * 1048576; double a = S1(x => x.used), b = S1(x => x.commit); return (a > 2 << 20 ? (m.Num("total") - m.Num("used")) / a : -1, b > 2 << 20 && m.Num("commitMax") > 0 ? (m.Num("commitMax") - m.Num("commit")) / b : -1); }

    // ── 기록 (앞 · 뒤) ──
    readonly List<Obj> _log = new(); string P => Path.Combine(App.DataDir, "mem-history.json");
    void Load() { if (Demo.On) { long n = Now; foreach (var (t, by, d, b, f) in new[] { (86400L, "auto:optimal", "low", 3.9, 0.6), (30000L, "Galaxy S26", "standby", 5.1, 6.2), (5400L, "full", "standby", 7.4, 4.8) }) _log.Add(new Obj("t", n - t, "by", by, "done", new List<object> { d }, "before", (long)(b * (1 << 30)), "after", (long)((b + f) * (1 << 30)), "freed", (long)(f * (1 << 30)))); return; } try { if (File.Exists(P)) _log.AddRange((Json.Parse(File.ReadAllText(P)) as List<object>).OfType<Obj>()); } catch (Exception ex) { Log.Write("mem history: " + ex.Message); } }
    public void Did(string by, Obj r) { if (r == null || !r.Has("done")) return; var o = new Obj("t", Now, "by", by, "done", r["done"], "before", r["before"], "after", r["after"], "freed", r["freed"], "count", r["count"]); lock (_log) { _log.Add(o); if (_log.Count > 600) _log.RemoveRange(0, 100); if (!Demo.On && _t != null) try { App.WriteAtomic(P, Json.Write(_log)); } catch { } } h.Fire("mem", new Obj("freed", r["freed"], "by", by)); }
    public object Hist(int max) { lock (_log) return Enumerable.Reverse(_log).Take(max).ToList(); }

    // ── 보여 주기 · 되돌릴 수 있는 설정 ──
    public Obj State(Ctx c)
    {
        Interlocked.Exchange(ref _seen, Tick); var s = new Obj(); foreach (var kv in Clean(S)) if (kv.Key != "back") s[kv.Key] = kv.Value; var rest = Rest(out var code); var m = MemNow(); Obj last; lock (_log) last = _log.LastOrDefault(); var cur = h.Col.Last?.Sub("mem"); var (r, k) = cur == null ? (-2, -2) : Predict(cur); List<object> lim; lock (_limited) lim = _limited.Where(x => s.List("limits").OfType<Obj>().Any(y => y.Str("exe").Equals(x.Key, StringComparison.OrdinalIgnoreCase))).Select(x => (object)new Obj("exe", x.Key, "t", x.Value["t"], "ok", x.Value["ok"], "why", x.Value["why"])).ToList();
        return new Obj("set", s, "state", code, "why", rest is { Length: > 0 } ? rest : code == "on" ? _why : null, "memnow", m.here ? new Obj("run", m.run, "preset", m.preset) : null, "last", last, "limited", lim, "ram", Math.Round(r, 1), "commit", Math.Round(k, 1), "admin", Admin || Demo.On, "can", Rules.Can(c), "tunes", Tunes());
    }
    List<object> Tunes()
    {
        var back = S.Sub("back") ?? new(); List<Obj> l; try { l = Demo.On || !App.Win ? WMem.Tunes.Select(t => new Obj("id", t.Id, "on", false)).ToList() : WMem.Tunes.Select(t => !t.Machine && App.Split ? h.Pipe?.Agent?.Call("tune", new Obj("read", true), 4000) as Obj ?? new Obj("id", t.Id, "on", false) : WMem.TuneState(t)).ToList(); } catch { l = new(); }
        return l.Select(x => (object)new Obj("id", x["id"], "on", x["on"], "mine", back.Has(x.Str("id")), "admin", WMem.Tunes.First(t => t.Id == x.Str("id")).Machine, "reboot", WMem.Tunes.First(t => t.Id == x.Str("id")).Reboot)).ToList();
    }
    public object Tune(Ctx c, string id, bool on)
    {
        Rules.May(c); var t = WMem.Tunes.FirstOrDefault(x => x.Id == id) ?? throw new Fail("args", "id"); var o = Clean(S); var back = o.Sub("back"); if (on == back.Has(id)) return State(c); if (Demo.On) { if (on) back[id] = "absent"; else back.Remove(id); h.Cfg.Mem = o; return State(c); }
        Obj Go(Obj a) => t.Machine ? (Obj)Ops.Self(h, "mem.reg", a) : App.Split ? (Obj)Agent.Need(h).Call("tune", a) : WMem.TuneSet(id, on, a.Str("back")); var r = Go(new Obj("id", id, "on", on, "back", back.Str(id))); if (on) back[id] = r.Str("back"); else back.Remove(id); h.Cfg.Mem = o; h.Cfg.Save(); return State(c);
    }
}
