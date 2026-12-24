// 다른 Now 앱 (호스트 쪽): 앱마다 지금 상태를 모아 두고, 바뀐 일을 기록하고, 허락된 접속만 다루게 한다.
//  실제로 앱에 말을 거는 것은 NowUser (서비스일 때는 로그인한 사용자의 일꾼).
//  앱에 묻는 일은 프로그램을 하나 켜는 것이라 공짜가 아니다 → 보는 사람이 있을 때만 자주, 아니면 '기록하기'로 고른 앱만 가끔. 켜짐 · 꺼짐은 언제나 가볍게 본다.
using System.Collections.Concurrent;

namespace RackUp;

public sealed class NowApps(Host h) : IDisposable
{
    sealed class St { public string Id; public Obj Spec, Scan; public readonly Obj Root = new(); public readonly Dictionary<string, (long due, int fails, string why, bool busy)> Ask = new(); public readonly Dictionary<string, string> Last = new(); public long At; public string Latest; public bool Update; public int Lock; public long Stuck, Meant = -1L << 40; public bool Run => Scan?.List("pids")?.Count > 0; public string Ver => Scan?.Str("ver") ?? ""; }
    readonly ConcurrentDictionary<string, St> _s = new(StringComparer.OrdinalIgnoreCase); List<Obj> _other = new(); readonly object _lk = new(), _scanLk = new(); long _seen, _scanAt, _errAt, _checked; bool _first = true, _elev; string _why; Thread _t; volatile bool _stop; readonly AutoResetEvent _wake = new(false);
    static long Tick => Environment.TickCount64; bool Viewed => Tick - Interlocked.Read(ref _seen) < 15000;
    Obj Set => h.Cfg.Now; List<object> Extra => Set.List("extra") ?? new();

    object Call(string what, Obj a, int ms = 60000)
    {
        a["extra"] = Extra; if (Demo.On) return NowDemo.Do(h, what, a); if (App.Split) return Agent.Need(h).Call("now", new Obj("what", what, "args", a), ms); return NowUser.Do(h, what, a);
    }

    // ── 지켜보기 ──
    public void Start() { LoadEvents(); _t = new Thread(() => { while (!_stop) { try { if (h.Cfg.IsOn("now")) { Scan(false); Poll(false); } } catch (Fail f) { _why = f.Message; } catch (Exception ex) { Log.Write("now: " + ex.Message); } _wake.WaitOne(Viewed ? 3000 : 15000); } }) { IsBackground = true, Name = "now", Priority = ThreadPriority.BelowNormal }; _t.Start(); }
    public void Dispose() { _stop = true; _wake.Set(); _t?.Join(2000); SaveEvents(true); }
    readonly Dictionary<int, long> _codes = new();
    void Scan(bool force, bool fresh = false)
    {
        lock (_scanLk)
        {
            if (!force && Tick - _scanAt < 2500) return; bool err = Viewed && Tick - _errAt > 20000 || fresh || _first; var o = (Obj)Call("scan", new Obj("err", err, "net", Viewed, "fresh", fresh, "force", force)); _scanAt = Tick; if (err) _errAt = Tick; _why = null; _elev = o.Bool("elevated"); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var y in o.List("ended").OfType<Obj>()) { if (_codes.Count > 200) _codes.Clear(); _codes[y.Int("pid")] = y.Long("code", -1); } bool ch = false;   // 끝난 코드는 목록에서 사라지는 것보다 먼저 올 수 있어 따로 들고 있음
            foreach (var x in o.List("apps").OfType<Obj>())
            {
                var id = x.Str("id"); seen.Add(id); bool nw = !_s.TryGetValue(id, out var s); if (nw) { s = new St { Id = id, Spec = NowSpec.Get(id) }; ch = true; } bool was = s.Run; if (!err && s.Scan?.Has("err") == true) x["err"] = s.Scan["err"]; var oldPid = s.Scan?.List("pids")?.FirstOrDefault(); if (s.Scan != null && s.Ver != x.Str("ver")) { s.Update = false; s.Latest = null; lock (s) { s.Ask.Clear(); s.Root.Remove("role"); } } s.Scan = x; if (nw) _s[id] = s; bool now = s.Run;
                // 고장으로 세는 끝난 코드: 0xC… 와 0x80000003 만 (0xFFFFFFFF 은 다른 프로그램이 끝낸 것)
                bool same = was && now && Equals(oldPid?.ToString(), x.List("pids")[0]?.ToString()) || was && now && x.List("pids").Any(p => p.ToString() == oldPid?.ToString()); if (_first || was == now && (same || !now)) continue; ch = true; lock (s) s.Ask.Clear(); long code = oldPid != null && _codes.Remove(Convert.ToInt32(oldPid), out var cd) ? cd : -1; bool crash = code is >= 0xC0000000 and < 0xD0000000 or 0x80000003; if (was) { Add(new Obj("id", id, "kind", crash ? "crash" : "stop", "code", code > 0 ? code : null)); if (Tick - s.Meant > 90000 && !now) h.Rules?.On("app.stop", new Obj("app", id, "crash", crash, "body", crash ? $"0x{code:X8}" : null)); } if (now) { s.Meant = -1L << 40; Add(new Obj("id", id, "kind", "start")); if (!was) h.Rules?.On("app.start", new Obj("app", id)); } if (!now) lock (s) foreach (var q in NowSpec.Rows(s.Spec, "status").Where(q => q.Str("need") == "run")) { s.Root.Remove(q.Str("id")); s.Root.Remove("#" + q.Str("id")); }
            }
            foreach (var k in _s.Keys.Where(k => !seen.Contains(k)).ToList()) { _s.TryRemove(k, out _); ch = true; } _other = o.List("other").OfType<Obj>().ToList(); _first = false; if (ch) h.Fire("now", new Obj("changed", true));
        }
    }
    bool Watched(string id) => Set.Strs("watch").Contains(id) || h.Rules?.Watches(id) == true;
    /// <summary>(설치됨, 켜짐)</summary>
    public (bool here, bool run) Has(string id) => _s.TryGetValue(id, out var s) ? (true, s.Run) : (false, false);
    /// <summary>그 앱의 지금 모습 (장면 · 규칙이 하기 전에 봄). ask = 앱에도 물음: 켜고 끄기에는 필요 없어 바쁜 PC 에서도 바로 함</summary>
    public Obj Fresh(string id, bool ask) { var s = Get(id); Scan(true); if (ask) Poll(false, id); return Row(s, false, true); }
    /// <summary>물을 때가 된 상태를 물음. wait = 끝날 때까지 기다림 (명령줄)</summary>
    void Poll(bool wait, string only = null)
    {
        bool v = Viewed || wait || only != null; var todo = new ConcurrentQueue<(St s, Obj q, string id)>(); if (_elev) return;
        foreach (var s in _s.Values.Where(s => only == null || s.Id == only)) foreach (var q in NowSpec.Rows(s.Spec, "status"))
        {
            var id = q.Str("id"); if (!v && !(Watched(s.Id) && s.Run)) continue; lock (s) { if (q.Str("if") is { } c && NowSpec.Known(s.Root, c) && !NowSpec.If(s.Root, c)) continue; s.Ask.TryGetValue(id, out var k); if (k.busy || k.due > Tick && only == null) continue; k.busy = true; s.Ask[id] = k; } todo.Enqueue((s, q, id));
        }
        var ts = Enumerable.Range(0, Math.Min(2, todo.Count)).Select(_ => { var t = new Thread(() => { while (todo.TryDequeue(out var x)) AskOne(x.s, x.q, x.id); }) { IsBackground = true, Name = "now ask", Priority = ThreadPriority.BelowNormal }; t.Start(); return t; }).ToList(); long end = Tick + 25000; if (wait || only != null) foreach (var t in ts) t.Join((int)Math.Max(1, end - Tick)); bool Busy(St s) { lock (s) return s.Ask.Values.Any(k => k.busy); } if (wait || only != null) while (Tick < end && _s.Values.Any(s => (only == null || s.Id == only) && Busy(s))) Thread.Sleep(50);   // 답 없는 앱 하나 때문에 화면이 멈추지 않게
    }
    void AskOne(St s, Obj q, string id)
    {
        Obj r; try { r = (Obj)Call("status", new Obj("id", s.Id, "status", id)); } catch (Exception ex) { r = new Obj("bad", "call", "why", ex is Fail ? ex.Message : L.S("상태를 묻지 못했습니다.", "Could not ask for the state.")); if (ex is not Fail) Log.Write("now " + s.Id + ": " + ex.Message); }
        bool ch = false; lock (s)
        {
            s.Ask.TryGetValue(id, out var k); int every = Math.Max(q.Int("every", 20), Viewed ? 2 : 30);
            if (r.Has("bad")) { k.fails++; k.why = r.Str("why"); ch = k.fails == 1; k.due = Tick + Math.Min(600, every * (1 << Math.Min(6, k.fails))) * 1000L; if (k.fails == 1) Log.Write($"now {s.Id}/{id}: {r.Str("bad")}"); }
            else
            {
                k.fails = 0; k.why = null; k.due = Tick + every * 1000L; if (r.Bool("off")) { s.Root.Remove(id); s.Root.Remove("#" + id); } else if (r.Bool("old")) { s.Root[id] = new Obj(); s.Root["#" + id] = null; k.due = Tick + 3600_000; } else { var was = Json.Write(s.Root[id]); s.Root[id] = r["data"]; s.Root["#" + id] = r["code"]; ch = Json.Write(r["data"]) != was; s.At = U.Now; }
                if (ch) Changes(s);
            }
            k.busy = false; s.Ask[id] = k;
        }
        if (ch) h.Fire("now", new Obj("id", s.Id));
    }
    /// <summary>'기록할 만한 값'이 바뀌었으면 시간표에 적음 (개인 정보로 표시한 값은 적지 않음)</summary>
    void Changes(St s) { foreach (var f in NowSpec.Rows(s.Spec, "fields").Where(f => !f.Bool("priv") && (f.Bool("event") || h.Rules?.WatchesField(s.Id, f.Str("id")) == true))) { if (NowSpec.Field(f, s.Root) is not { } v) continue; var id = f.Str("id"); var now = Convert.ToString(v.v, System.Globalization.CultureInfo.InvariantCulture); if (s.Last.TryGetValue(id, out var was) && was != now) { if (f.Bool("event")) Add(new Obj("id", s.Id, "kind", "field", "f", id, "from", was, "v", v.v)); h.Rules?.On("app.field", new Obj("app", s.Id, "field", id, "from", was, "v", v.v, "body", v.text)); } s.Last[id] = now; } }

    // ── 보여 주기 ──
    static bool Near(Ctx c) => c.Local || c.S?.Via == "ticket";
    public static bool May(Ctx c) => Near(c) || c.S?.Role >= Role.Operate && c.S.Apps; bool Priv(Ctx c) => Near(c) || Set.Bool("priv");
    public object List(Ctx c, Obj a)
    {
        bool cold = _first; Interlocked.Exchange(ref _seen, Tick); if (a.Bool("wait")) { try { Scan(true, a.Bool("fresh")); Poll(true); Poll(true); } catch (Fail f) { _why = f.Message; } } else if (cold) { try { Scan(true); } catch (Fail f) { _why = f.Message; } _wake.Set(); } else _wake.Set(); bool priv = Priv(c), may = May(c);
        var apps = _s.Values.OrderByDescending(s => s.Run).ThenBy(s => s.Spec.Str("name"), StringComparer.OrdinalIgnoreCase).Select(s => (object)Row(s, priv, may)).ToList(); var o = new Obj("apps", apps, "can", may, "priv", priv, "why", _why, "elevated", _elev, "launcher", _s.Values.Any(s => s.Spec.Bool("launcher")), "checked", _checked); if (a.Bool("brief")) return o;
        o["other"] = _other.Where(x => !_s.ContainsKey(x.Str("id"))).Select(x => new Obj("id", x["id"], "name", NowSpec.Get(x.Str("id")).Str("name"), "ver", x["ver"], "dir", Near(c) ? x["dir"] : null)).ToList(); o["rest"] = NowSpec.All.Values.Where(x => !_s.ContainsKey(x.Str("id")) && !x.Bool("ro") && x.Str("ctl") == null && !(x.Bool("launcher"))).Select(x => new Obj("id", x["id"], "name", x["name"], "sub", NowSpec.T(x))).ToList(); o["watch"] = Set.List("watch") ?? new(); if (Near(c)) o["extra"] = Extra; o["privOn"] = Set.Bool("priv"); return o;
    }
    Obj Row(St s, bool priv, bool may)
    {
        lock (s)
        {
            var x = s.Scan; bool ro = s.Spec.Bool("ro"), svc = s.Spec.Str("ctl") == "service"; var o = new Obj("id", s.Id, "name", s.Spec["name"], "sub", NowSpec.T(s.Spec), "color", s.Spec["color"], "ver", s.Ver, "run", s.Run, "since", x["since"], "cpu", x["cpu"], "mem", x["mem"], "io", x["io"], "conns", x["conns"], "auto", x["auto"], "src", x["src"], "at", s.At, "latest", s.Latest, "update", s.Update, "admin", s.Spec.Bool("admin")); if (priv) o["dir"] = x["dir"];
            if (x.Sub("err") is { } er) o["err"] = new Obj("t", er["t"], "text", priv ? er["text"] : null); o["line"] = NowSpec.Line(s.Root, NowSpec.Rows(s.Spec, "line")); var bad = s.Ask.Values.Where(k => k.fails > 0).Select(k => k.why).FirstOrDefault(); if (bad != null) o["bad"] = bad; o["wait"] = s.Ask.Values.Any(k => k.busy) && s.At == 0;
            var fs = new List<object>(); foreach (var f in NowSpec.Rows(s.Spec, "fields")) if (NowSpec.Field(f, s.Root) is { } v) { bool p = f.Bool("priv"); var r = new Obj("id", f["id"], "label", NowSpec.T(f), "text", p && !priv ? null : v.text); if (p) r["priv"] = true; if (p && !priv) r["hidden"] = true; if (f.Bool("warn")) r["warn"] = true; if (f.Sub("hint") is { } hi) r["hint"] = NowSpec.T(hi); if (f.Str("as") is "bool" or "num" or "count" or "pct" && !p) r["v"] = v.v; fs.Add(r); } o["fields"] = fs;
            var ac = new List<object>(); if (!ro) foreach (var q in NowSpec.Rows(s.Spec, "actions")) { var cond = q.Str("if"); if (!NowSpec.AtLeast(s.Ver, q.Str("min")) || q.Str("need") == "run" && !s.Run || !NowSpec.Known(s.Root, cond) || !NowSpec.If(s.Root, cond)) continue; ac.Add(new Obj("id", q["id"], "label", NowSpec.T(q), "danger", q.Int("danger") > 0, "ask", NowSpec.T(q.Sub("ask")), "hint", NowSpec.T(q.Sub("hint")), "group", q["group"], "job", q.Bool("job"))); } o["acts"] = ac;
            o["ctl"] = new Obj("start", !s.Run && !svc && !ro, "open", s.Run && !svc && !ro, "quit", s.Run && !svc, "ask", NowSpec.T(s.Spec.Sub("quitask")), "kill", s.Run && Tick - s.Stuck < 120000 && s.Stuck > 0, "why", svc ? L.S("Windows 서비스로 돕니다. '서비스' 페이지에서 켜고 끕니다.", "Runs as a Windows service. Use the Services page.") : null); return o;
        }
    }

    // ── 하기 ──
    St Get(string id) { NowSpec.Get(id); if (_s.TryGetValue(id, out var s)) return s; Scan(true, true); return _s.TryGetValue(id, out s) ? s : throw new Fail("gone", L.S("이 PC 에 설치되어 있지 않습니다.", "Not installed on this PC.")); }
    static void Need(Ctx c) { if (!May(c)) throw new Fail("forbidden", L.S("이 접속에는 앱을 다루는 권한이 없습니다. 그 PC 앞에서 줄 수 있습니다.", "This connection may not control apps. That permission is given at the PC.")); }
    public object Do(Ctx c, Obj a)
    {
        Need(c); var s = Get(a.Str("id")); var act = a.Str("act") ?? ""; var id = s.Id; Obj q = null; bool basic = act is "start" or "open" or "quit" or "restart" or "kill" or "auto.on" or "auto.off";
        if (!basic) { if (s.Spec.Bool("ro")) throw new Fail("unsupported", L.S("보기만 되는 앱입니다.", "This app is view only.")); q = NowSpec.Rows(s.Spec, "actions").FirstOrDefault(x => x.Str("id") == act) ?? throw new Fail("args", L.S("그 앱에 없는 일입니다.", "That app has no such action.")); }
        if (act is "quit" or "restart" or "kill" || q?.Int("danger") > 0) Ops.Sure(c, a); if (act == "kill" && (s.Stuck == 0 || Tick - s.Stuck > 120000)) throw new Fail("args", L.S("먼저 보통 방법으로 꺼 보세요.", "Try closing it normally first.")); if (Interlocked.CompareExchange(ref s.Lock, 1, 0) != 0) throw new Fail("busy", L.S("앞의 일이 아직 끝나지 않았습니다.", "The previous action is still running."));
        try
        {
            object r; var b = new Obj("id", id, "near", Near(c));
            if (act is "quit" or "restart" or "kill") s.Meant = Tick;   // 일부러 끈 것 → 규칙이 되살리지 않음
            switch (act)
            {
                case "start": case "open": b["open"] = act == "open"; r = Call("start", b); break; case "kill": r = Call("kill", b); s.Stuck = 0; break; case "auto.on": case "auto.off": b["on"] = act == "auto.on"; r = Call("auto", b); break;
                case "quit": case "restart": try { r = Call("quit", b); s.Stuck = 0; } catch (Fail f) when (f.Code is "refused" or "still") { s.Stuck = Tick; throw; } if (act == "restart") r = Call("start", b); break;
                default: b["act"] = act; r = Call("act", b, 60000 + q.Int("ms", 30000)); break;
            }
            Add(new Obj("id", id, "kind", "act", "act", act, "by", c.Who)); if (act is "start" or "restart") for (int i = 0; i < 25; i++) { Scan(true); if (s.Run) break; Thread.Sleep(200); } else if (basic) Scan(true); lock (s) foreach (var k in s.Ask.Keys.ToList()) { var v = s.Ask[k]; v.due = 0; s.Ask[k] = v; } if (!basic && !q.Bool("job")) Poll(false, id); h.Fire("now", new Obj("id", id));
            var o = r as Obj ?? new Obj("ok", true); var res = new Obj("ok", true, "text", o["text"], "note", o["note"], "app", Row(s, Priv(c), true)); if (q?.Bool("job") == true) res["job"] = o; if (q?.Str("undo") is { } un && NowSpec.Rows(s.Spec, "actions").FirstOrDefault(x => x.Str("id") == un) is { } uq) res["undo"] = new Obj("act", un, "label", NowSpec.T(uq)); return res;
        }
        finally { s.Lock = 0; }
    }
    public object Launch(Ctx c, string act, Obj a) { Need(c); if (act is not "list") Ops.Sure(c, a); if (act is "update" or "remove") Get(a.Str("id")).Meant = Tick + 600000; else if (act == "install") NowSpec.Get(a.Str("id")); if (act == "remove" && NowSpec.Get(a.Str("id")).Bool("launcher")) throw new Fail("unsupported", L.S("NowDock 은 그 PC 에서 직접 제거하세요.", "Remove NowDock on that PC.")); var r = Call("launch", new Obj("act", act, "id", a.Str("id"))); if (act != "list") Add(new Obj("id", a.Str("id"), "kind", "act", "act", act, "by", c.Who)); _wake.Set(); return r; }
    /// <summary>새 버전 확인이 끝난 결과를 앱 목록에 붙임 (화면이 결과를 받은 뒤 부름)</summary>
    public object Checked(string job) { var j = App.Split ? (Obj)Agent.Forward(h, "job.get", new Obj("id", job)) : h.Jobs.Get(job).ToObj(); if (j.Sub("result")?.List("apps") is { } l) { foreach (var x in l.OfType<Obj>()) if (_s.TryGetValue(x.Str("id", ""), out var s)) { s.Latest = x.Str("latest"); s.Update = x.Bool("update"); } _checked = U.Now; h.Fire("now", new Obj("changed", true)); } return new Obj("ok", true); }
    public object LogOf(Ctx c, Obj a) { Need(c); if (!Priv(c)) throw new Fail("private", L.S("기록에는 파일 이름 같은 개인 정보가 있어 그 PC 에서 허락해야 보입니다.", "Logs can hold private details such as file names. Allow them on that PC first.")); Get(a.Str("id")); return Call("log", new Obj("id", a.Str("id"), "max", a.Int("max", 300))); }
    /// <summary>문제 묶음: 이름 · 주소 · 토큰을 가린 것이라 앱 권한만 있으면 받을 수 있음</summary>
    public object Report(Ctx c, Obj a) { Need(c); Get(a.Str("id")); return Call("report", new Obj("id", a.Str("id"))); }
    public object Change(Ctx c, Obj a)
    {
        if ((a.Has("priv") || a.Has("add") || a.Has("drop")) && !Near(c)) throw new Fail("local_only", L.S("보안을 위해 그 PC 앞에서만 바꿀 수 있습니다.", "For safety this can only be changed at the PC itself.")); var o = new Obj(); foreach (var kv in Set) o[kv.Key] = kv.Value;
        if (a.Has("priv")) o["priv"] = a.Bool("priv"); if (a.Has("watch")) o["watch"] = a.Strs("watch").Where(NowSpec.All.ContainsKey).Distinct().Select(x => (object)x).ToList();
        if (a.Str("add") is { } dir) { var f = (Obj)Call("check", new Obj("dir", dir)); if (_s.ContainsKey(f.Str("id"))) throw new Fail("args", L.S($"{NowSpec.Get(f.Str("id")).Str("name")} 은(는) 이미 목록에 있습니다.", $"{NowSpec.Get(f.Str("id")).Str("name")} is already listed.")); o["extra"] = Extra.Append(new Obj("id", f["id"], "dir", f["dir"])).ToList(); } if (a.Str("drop") is { } id) o["extra"] = Extra.Where(x => (x as Obj)?.Str("id") != id).ToList();
        h.Cfg.Now = Clean(o); h.Cfg.Save(); try { Scan(true, true); } catch (Fail) { } return new Obj("ok", true);
    }
    /// <summary>설정 파일에서 읽은 것도 같은 규칙으로 거름</summary>
    public static Obj Clean(Obj o) => new("priv", o.Bool("priv"), "watch", o.Strs("watch").Take(100).Select(x => (object)U.Cut(x, 40)).ToList(), "extra", (o.List("extra") ?? new()).OfType<Obj>().Where(x => x.Str("id") != null && x.Str("dir") is { } d && Path.IsPathFullyQualified(d) && !d.StartsWith(@"\\")).Select(x => (object)new Obj("id", U.Cut(x.Str("id"), 40), "dir", U.Cut(x.Str("dir"), 400))).Take(50).ToList());

    // ── 있었던 일 ──
    readonly List<Obj> _ev = new(); bool _dirty; long _saved; string P => Path.Combine(App.DataDir, "now-events.json");
    void LoadEvents() { if (Demo.On) { lock (_ev) _ev.AddRange(NowDemo.Events()); return; } try { if (File.Exists(P)) lock (_ev) _ev.AddRange((Json.Parse(File.ReadAllText(P)) as List<object>).OfType<Obj>()); } catch (Exception ex) { Log.Write("now events: " + ex.Message); } }
    void SaveEvents(bool force) { if (Demo.On || !_dirty || !force && Tick - _saved < 10000) return; try { string t; lock (_ev) { t = Json.Write(_ev); _dirty = false; } App.WriteAtomic(P, t); _saved = Tick; } catch (Exception ex) { Log.Write("now events: " + ex.Message); } }
    void Add(Obj e) { var o = new Obj("t", U.Now); foreach (var kv in e) if (kv.Value != null) o[kv.Key] = kv.Value; lock (_ev) { _ev.Add(o); if (_ev.Count > 2000) _ev.RemoveRange(0, 500); _dirty = true; } SaveEvents(true); }
    public List<Obj> Events(int days, string id, int max)
    {
        List<Obj> l; long from = U.Now - days * 86400L; lock (_ev) l = _ev.Where(e => e.Long("t") >= from && (id == null || e.Str("id") == id)).TakeLast(max).Reverse().ToList();
        return l.Select(e => { NowSpec.All.TryGetValue(e.Str("id", ""), out var s); if (s == null) return null; return new Obj("t", e["t"], "id", e["id"], "name", s["name"], "kind", e["kind"], "text", Say(s, e)); }).Where(x => x?.Str("text") != null).ToList();
    }
    static string Say(Obj s, Obj e)
    {
        var by = e.Str("by") is { } w ? " · " + w : ""; switch (e.Str("kind"))
        {
            case "start": return L.S("켜짐", "Started"); case "stop": return L.S("꺼짐", "Closed"); case "crash": return L.S($"갑자기 꺼짐 (0x{e.Long("code"):X8})", $"Crashed (0x{e.Long("code"):X8})");
            case "act": return (e.Str("act") switch { "start" => L.S("켜기", "Start"), "open" => L.S("창 열기", "Open window"), "quit" => L.S("끄기", "Quit"), "restart" => L.S("다시 켜기", "Restart"), "kill" => L.S("강제로 끄기", "Force close"), "auto.on" => L.S("로그인할 때 켜기: 켬", "Start at sign-in: on"), "auto.off" => L.S("로그인할 때 켜기: 끔", "Start at sign-in: off"), "update" => L.S("업데이트", "Update"), "install" => L.S("설치", "Install"), "remove" => L.S("제거", "Remove"), var x => NowSpec.T(NowSpec.Rows(s, "actions").FirstOrDefault(q => q.Str("id") == x)) ?? x }) + by;
            case "field": { var f = NowSpec.Rows(s, "fields").FirstOrDefault(q => q.Str("id") == e.Str("f")); if (f == null) return null; var k = f.Str("as"); var v = k == "bool" ? NowSpec.T(f.Sub(e.Bool("v") ? "on" : "off")) : k == "map" ? NowSpec.T(f.Sub("map")?.Sub(e.Str("v", ""))) ?? e.Str("v") : Convert.ToString(e["v"], System.Globalization.CultureInfo.InvariantCulture) + NowSpec.T(f.Sub("unit")); return NowSpec.T(f) + ": " + v; }
        }
        return null;
    }

    // ── 연결한 다른 PC 의 앱 ──
    readonly ConcurrentDictionary<string, (long at, Obj o, string why, bool busy)> _far = new();
    public object Fleet(Ctx c)
    {
        var me = (Obj)List(c, new Obj("brief", true)); me["pc"] = ""; me["name"] = h.Cfg.ShownName; var r = new List<object> { me }; if (c.Role < Role.Operate) return r; bool priv = Priv(c), may = Near(c) || c.S?.Role >= Role.Admin && c.S.Apps;
        foreach (var (id, name, state, linked) in h.Peers?.Linked() ?? new()) { if (!linked) continue; _far.TryGetValue(id, out var f); if (state == "on" && !f.busy && Tick - f.at > 8000) { f.busy = true; _far[id] = f; _ = Task.Run(() => Fetch(id)); } var o = new Obj("pc", id, "name", name, "state", state, "why", state == "on" ? f.why : null, "can", may && f.o?.Bool("can") == true, "apps", state != "on" ? null : priv ? f.o?["apps"] : Strip(f.o?.List("apps"))); r.Add(o); } return r;
    }
    static List<object> Strip(List<object> l) => l?.OfType<Obj>().Select(a => { var o = new Obj(); foreach (var kv in a) o[kv.Key] = kv.Value; o.Remove("dir"); if (o.Sub("err") is { } e) o["err"] = new Obj("t", e["t"]); o["fields"] = (o.List("fields") ?? new()).OfType<Obj>().Where(f => !f.Bool("priv")).Cast<object>().ToList(); return (object)o; }).ToList();
    void Fetch(string id) { Obj o = null; string why = null; try { o = h.Peers.Ask(id, "now.list", new Obj("brief", true)) as Obj; } catch (Exception ex) { why = ex is Fail ? ex.Message : L.S("그 PC 에 닿지 못했습니다.", "Could not reach that PC."); } _far.TryGetValue(id, out var was); _far[id] = (Tick, o ?? (why == null ? null : was.o), why, false); if (Json.Write(o) != Json.Write(was.o)) h.Fire("now", new Obj("pc", id)); }
    public object Far(Ctx c, Obj a)
    {
        if (!(Near(c) || c.S?.Role >= Role.Admin && c.S.Apps)) throw new Fail("forbidden", L.S("다른 PC 의 앱은 관리자이면서 앱 권한이 있는 접속만 다룰 수 있습니다.", "Only an admin connection with the app permission can control apps on other PCs.")); var act = a.Str("act", ""); _far.TryGetValue(a.Str("pc", ""), out var f); var app = f.o?.List("apps")?.OfType<Obj>().FirstOrDefault(x => x.Str("id") == a.Str("id")); if (act is "quit" or "restart" or "kill" || app?.List("acts")?.OfType<Obj>().FirstOrDefault(x => x.Str("id") == act)?.Bool("danger") != false && act is not ("start" or "open" or "auto.on" or "auto.off")) Ops.Sure(c, a);
        var r = h.Peers.Ask(a.Str("pc"), "now.act", new Obj("id", a.Str("id"), "act", act, "confirm", true)); Add(new Obj("id", a.Str("id"), "kind", "act", "act", act, "by", c.Who + " → " + h.Peers.NameOf(a.Str("pc")))); Fetch(a.Str("pc")); return r;
    }
}
