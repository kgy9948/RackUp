// 그때 보기: 고른 때의 앞뒤에 있었던 일을 한 줄기로 모음 (그래프 · 켜짐과 꺼짐 · 알림 · RackUp 이 한 일 · 앱 · 다른 PC · 시스템 기록 · 설치 · 메모).
//  새로 재는 것은 없고 이미 적어 둔 것을 때로 묶음. 꺼 둔 기능과 권한이 모자란 내용은 빠짐.
//  블랙박스(처음에는 꺼짐): 1분에 한 번 바쁜 프로그램 이름과 켜지고 꺼진 프로그램을 디스크까지 적어, 갑자기 꺼진 뒤에도 마지막 모습이 남음. 7일 · 이 PC 안에만.
//  메모: 사람이 적어 두는 한 줄. 같은 줄기에 나옴.
using System.Globalization;

namespace RackUp;

public sealed partial class Care
{
    static string Clock(long t, string f = "HH:mm") => DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime.ToString(f, CultureInfo.InvariantCulture);

    // ── 메모 ──
    List<Obj> _notes = new();
    public object NoteAdd(Ctx c, Obj a)
    {
        var x = U.Clean(a.Str("text"), 300); if (x.Length == 0) throw new Fail("args", L.S("메모를 적으세요.", "Write a note.")); long t = a.Long("t"); if (t <= 0 || t > Now) t = Now; if (t < Now - 366 * 86400L) throw new Fail("args", L.S("1년 안의 때를 고르세요.", "Pick a time within the last year."));
        var o = new Obj("id", U.B64(U.Rand(6)), "t", t, "text", x, "who", c.Who); lock (_lk) { if (_notes.Count >= 500) throw new Fail("args", L.S("메모는 500개까지 둘 수 있습니다. 쓰지 않는 것을 먼저 지우세요.", "You can keep up to 500 notes. Delete some first.")); _notes.Add(o); } Save(); h.Fire("care", new Obj("note", true)); return o;
    }
    public object NoteDel(string id) { int n; lock (_lk) n = _notes.RemoveAll(x => x.Str("id") == id); if (n == 0) throw new Fail("gone", L.S("이미 지운 메모입니다.", "That note is already deleted.")); Save(); h.Fire("care", new Obj("note", true)); return new Obj("ok", true); }

    // ── 블랙박스 ──
    public bool BoxOn => S.Bool("box"); long _boxAt = -1L << 40; int _boxBusy; HashSet<string> _boxWas; static string BoxFile(long t) => Path.Combine(App.DataDir, "box-" + Clock(t, "yyyyMMdd") + ".jsonl");
    /// <summary>프로그램 이름을 적는 것이라 켜기는 '프로그램' 권한이 있는 관리자만, 끄기는 관리자면 누구나. 끄면 적어 둔 것도 지움</summary>
    public object BoxSet(Ctx c, Obj a)
    {
        bool on = a.Bool("on"); if (on && !Progs.May(c)) throw new Fail("forbidden", L.S("블랙박스는 프로그램 이름을 적으므로 '프로그램' 권한이 있는 관리자 접속만 켤 수 있습니다.", "The black box writes down program names, so only an admin connection with the program permission can turn it on."));
        Set("box", on); _boxAt = -1L << 40; _boxWas = null; if (!on) foreach (var f in BoxFiles()) try { File.Delete(f); } catch { } return new Obj("ok", true);
    }
    static string[] BoxFiles() { try { return Directory.GetFiles(App.DataDir, "box-????????.jsonl"); } catch { return []; } }
    static readonly int BoxEvery = Fake != null ? 1000 : 60000;
    void Box(Obj st)
    {
        if (Tick - _boxAt < BoxEvery || Interlocked.Exchange(ref _boxBusy, 1) == 1) return; _boxAt = Tick; _ = Task.Run(() =>
        {
            try
            {
                var g = h.Col.Procs().Where(p => !p.Bool("sys") || p.Num("cpu") > 5).GroupBy(p => p.Str("name", "")).Where(x => x.Key.Length > 0 && x.Key is not ("System Idle Process" or "Idle")).Select(x => (n: x.Key, c: x.Sum(p => p.Num("cpu")), m: x.Sum(p => p.Num("mem")))).ToList(); var names = g.Select(x => x.n).ToHashSet(StringComparer.OrdinalIgnoreCase); long t = Now;
                List<object> Top(Func<(string n, double c, double m), double> f, double least, int dig) => g.Where(x => f(x) >= least).OrderByDescending(f).Take(4).Select(x => (object)new List<object> { U.Cut(x.n, 60), Math.Round(f(x), dig) }).ToList();
                var o = new Obj("t", t, "cpu", st.Sub("cpu")?["pct"], "mem", st.Sub("mem")?["pct"], "temp", st.Sub("cpu")?["temp"], "c", Top(x => x.c, 1, 1), "m", Top(x => x.m / 1048576, 200, 0)); if (_boxWas is { } w) { var a = names.Except(w, StringComparer.OrdinalIgnoreCase).Take(20).Cast<object>().ToList(); var b = w.Except(names, StringComparer.OrdinalIgnoreCase).Take(20).Cast<object>().ToList(); if (a.Count > 0) o["s"] = a; if (b.Count > 0) o["e"] = b; } bool start = _boxWas == null; _boxWas = names;
                var f = BoxFile(t); bool fresh = !File.Exists(f); using (var s = new FileStream(f, FileMode.Append, FileAccess.Write, FileShare.Read)) { s.Write(System.Text.Encoding.UTF8.GetBytes((start && !fresh ? "\n" : "") + Json.Write(o) + "\n")); s.Flush(true); }   // 전원이 나가도 남게 디스크까지. 켠 뒤 첫 줄 앞에는 줄바꿈: 지난번에 쓰다 만 토막에 붙지 않게
                if (fresh) foreach (var old in BoxFiles().OrderDescending().Skip(8)) try { File.Delete(old); } catch { }
            }
            catch (Exception ex) { Log.Write("box: " + ex.Message); } finally { Volatile.Write(ref _boxBusy, 0); }
        });
    }
    static List<Obj> BoxRows(long from, long to)
    {
        if (Demo.On) return DemoBox(from, to); var r = new List<Obj>(); foreach (var f in BoxFiles().Order()) { var d = Path.GetFileName(f)[4..12]; if (string.CompareOrdinal(d, Clock(from, "yyyyMMdd")) < 0 || string.CompareOrdinal(d, Clock(to, "yyyyMMdd")) > 0) continue; try { using var s = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); while (s.ReadLine() is { } l) if (l.Length < 8000 && Json.TryObj(l) is { } o && o.Long("t") >= from && o.Long("t") <= to) r.Add(o); } catch { } } return r;
    }

    // ── 눈에 띄는 때 ──
    public object Moments(Ctx c)
    {
        var l = new List<(long t, string lv, string text)>(); long from = Now - 30 * 86400L;
        if (See(c, "power")) foreach (var x in h.PLog.State(30, false).List("entries").OfType<Obj>().Where(x => x.Str("kind") == "lost")) l.Add((x.Long("t"), "bad", x.Str("text")));
        if (See(c, "alert")) foreach (var x in h.Alerts.Recent().Where(x => x.Str("level") is "warn" or "bad" && x.Long("t") >= from && x.Str("key", "").StartsWith("pc:lost") == false)) l.Add((x.Long("t"), x.Str("level"), x.Str("title")));
        if (See(c, "now")) foreach (var x in h.Now.Events(30, null, 1000).Where(x => x.Str("kind") == "crash")) l.Add((x.Long("t"), "warn", L.S($"{x.Str("name")} 앱이 갑자기 꺼짐", $"{x.Str("name")} crashed")));
        var r = new List<Obj>(); foreach (var (t, lv, text) in l.OrderByDescending(x => x.t)) { var p = r.LastOrDefault(); if (p != null && p.Long("t") - t < 600) { p["n"] = p.Int("n") + 1; if (lv == "bad" && p.Str("level") != "bad") { p["level"] = lv; p["text"] = text; p["t"] = t; } continue; } if (r.Count >= 40) break; r.Add(new Obj("t", t, "level", lv, "text", text, "n", 0)); }
        List<object> n; lock (_lk) n = _notes.OrderByDescending(x => x.Long("t")).Take(100).Cast<object>().ToList(); return new Obj("items", r, "notes", n, "box", BoxOn || Demo.On, "canBox", Progs.May(c), "canOff", c.Role >= Role.Admin);
    }

    // ── 그때 ──
    public object Moment(Ctx c, long t, int mins)
    {
        long now = Now; if (t <= 0 || t > now) t = now; t = Math.Max(t, now - 366 * 86400L); long from = t - mins * 60, to = Math.Min(now, t + mins * 60); var l = new List<Obj>(); var miss = new List<object>();
        void Add(long at, string kind, string lv, string text, string sub = null, string page = null, string id = null) { if (at < from || at > to || string.IsNullOrEmpty(text)) return; var o = new Obj("t", at, "kind", kind, "level", lv, "text", U.Cut(text, 300)); if (!string.IsNullOrEmpty(sub)) o["sub"] = U.Cut(sub, 300); if (page != null) o["page"] = page; if (id != null) o["id"] = id; l.Add(o); }
        void Try(bool see, Action f) { if (see) try { f(); } catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Write("moment: " + ex.Message); if (ex is NeedAdmin or Fail { Code: "timeout" }) miss.Add(U.Clean(ex.Message, 200)); } }
        Obj lost = null, off = null, last = null; bool op = c.Role >= Role.Operate;
        Try(See(c, "power"), () => { foreach (var x in h.PLog.State(366, op).List("entries").OfType<Obj>().Where(x => x.Long("t") >= from && x.Long("t") <= to)) { var k = x.Str("kind"); if (k == "lost") lost = x; else if (k == "off") off = x; Add(x.Long("t"), "power", k == "lost" ? "bad" : "info", x.Str("text"), null, "power/log"); } });
        // 그래프: 7일 안은 1분마다, 더 옛것은 15분마다
        var pts = new List<object>(); bool rough = false; Try(See(c, "system"), () =>
        {
            var p = h.Hist.Points(from, to, false); if (p.Count == 0) { p = h.Hist.Points(from - 900, to, true); rough = p.Count > 0; } object R(float v, int d = 0) => float.IsNaN(v) ? null : Math.Round(v, d); foreach (var (at, v) in p) pts.Add(new List<object> { at, R(v[0], 1), R(v[1], 1), R(v[2], 1), R(v[8]), R(v[9]), R(v[4] + v[5]), R(v[6] + v[7]) });
            if (lost != null) { var b = h.Hist.Points(lost.Long("t") - 1800, lost.Long("t"), false).LastOrDefault(); if (b.v != null) last = new Obj("t", b.t, "cpu", R(b.v[0]), "mem", R(b.v[1]), "temp", R(Math.Max(float.IsNaN(b.v[8]) ? 0 : b.v[8], float.IsNaN(b.v[9]) ? 0 : b.v[9]))); }
        });
        var busy = new List<object>(); Try(See(c, "process", Role.Operate) && (BoxOn || Demo.On), () =>
        {
            var rows = BoxRows(from, to); var cp = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); var mm = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); foreach (var x in rows) { foreach (var q in (x.List("c") ?? new()).OfType<List<object>>().Where(q => q.Count == 2)) cp[q[0] as string ?? ""] = cp.GetValueOrDefault(q[0] as string ?? "") + Convert.ToDouble(q[1], CultureInfo.InvariantCulture); foreach (var q in (x.List("m") ?? new()).OfType<List<object>>().Where(q => q.Count == 2)) mm[q[0] as string ?? ""] = Math.Max(mm.GetValueOrDefault(q[0] as string ?? ""), Convert.ToDouble(q[1], CultureInfo.InvariantCulture)); if (x.Strs("s") is { Count: > 0 } s) Add(x.Long("t"), "start", "info", L.S("켜짐: ", "Started: ") + string.Join(", ", s), null, "process"); if (x.Strs("e") is { Count: > 0 } e) Add(x.Long("t"), "end", "info", L.S("꺼짐: ", "Ended: ") + string.Join(", ", e), null, "process"); }
            foreach (var k in cp.OrderByDescending(k => k.Value).Take(5)) busy.Add(new Obj("name", k.Key, "cpu", Math.Round(k.Value / Math.Max(1, rows.Count), 1), "mem", mm.GetValueOrDefault(k.Key) > 0 ? (long)(mm[k.Key] * 1048576) : null));
            if (lost != null) { var b = BoxRows(lost.Long("t") - 1800, lost.Long("t")).LastOrDefault(); if (b != null) { last ??= new Obj("t", b["t"], "cpu", b["cpu"], "mem", b["mem"], "temp", b["temp"]); if (b.Long("t") > last.Long("t")) { last["t"] = b["t"]; foreach (var k in new[] { "cpu", "mem", "temp" }) if (b[k] != null) last[k] = b[k]; } last["busy"] = string.Join(", ", (b.List("c") ?? new()).OfType<List<object>>().Where(q => q.Count == 2).Select(q => $"{q[0]} {Convert.ToDouble(q[1], CultureInfo.InvariantCulture):0}%")); } }
        });
        Try(See(c, "alert"), () => { foreach (var x in h.Alerts.Recent(300)) Add(x.Long("t"), "alert", x.Str("level", "info"), x.Str("title"), x.Str("body"), x.Str("page") ?? "alert"); });
        Try(See(c, "care"), () => { List<Obj> a, n; lock (_lk) { a = _acts.ToList(); n = _notes.ToList(); } foreach (var x in a) { Add(x.Long("t"), "act", x.Bool("ok") ? "info" : "warn", string.Join(" · ", x.Strs("did")) is { Length: > 0 } d ? d : x.Str("title"), x.Str("who"), x.Str("kind") == "promise" ? "auto/promise" : "care/fix"); } foreach (var x in n) Add(x.Long("t"), "note", "info", x.Str("text"), x.Str("who"), null, x.Str("id")); foreach (var x in Snaps()) Add(x.Long("t"), "snap", "info", L.S("전후 비교를 위해 찍음: ", "Snapshot taken: ") + x.Str("name"), null, "care/snap"); });
        Try(See(c, "auto"), () => { foreach (var x in ((IEnumerable<object>)h.Rules.Logs(600)).OfType<Obj>()) Add(x.Long("t"), "auto", x.Bool("ok") ? "info" : "warn", x.Str("name"), x.Str("why"), "auto/log"); });
        Try(See(c, "now"), () => { foreach (var x in h.Now.Events(Math.Clamp((int)((now - from) / 86400) + 1, 1, 366), null, 2000)) Add(x.Long("t"), "app", x.Str("kind") == "crash" ? "warn" : "info", (x.Str("name") ?? "") + ": " + (x.Str("text") ?? x.Str("kind")), null, "now/log"); });
        Try(See(c, "peer"), () => { foreach (var p in h.Peers.List(false)) foreach (var x in (p.List("hist") ?? new()).OfType<Obj>()) Add(x.Long("t"), "peer", "info", x.Str("kind") switch { "off" => L.S($"{p.Str("name")}: 꺼졌거나 응답이 없음", $"{p.Str("name")} went off or silent"), "on" => L.S($"{p.Str("name")}: 켜짐", $"{p.Str("name")} came on"), "restart" => L.S($"{p.Str("name")}: 다시 시작됨", $"{p.Str("name")} restarted"), "sleep" => L.S($"{p.Str("name")}: 절전", $"{p.Str("name")} went to sleep"), "cert" => L.S($"{p.Str("name")}: 인증서가 바뀜", $"{p.Str("name")}: certificate changed"), _ => L.S($"{p.Str("name")}: 다시 응답함", $"{p.Str("name")} answers again") }, null, "peers"); });
        Try(See(c, "network"), () => { foreach (var x in h.Spots.Past()) Add(x.Long("t"), "spot", x.Str("kind") == "down" ? "warn" : "info", x.Str("text"), x.Str("why"), "network/spots"); foreach (var x in h.Doors.Past()) Add(x.Long("t"), "door", "info", x.Str("text"), null, "network/doors"); });
        Try(See(c, "log", Role.Admin), () => { foreach (var x in h.Audit.Between(from, to, 200).Where(x => x.Str("act") is not ("fix.do" or "fix.undo" or "rule.run" or "note.add" or "host.proof"))) Add(x.Long("t"), "who", x.Bool("ok") ? "info" : "warn", x.Str("act") + (x.Str("target") is { Length: > 0 } tg ? " · " + tg : ""), x.Str("who"), "log"); });
        Try(See(c, "event", Role.Operate), () => { foreach (var g in Happened(from, to).Where(x => !(x.Int("id") == 10016 && x.Str("source") == "DistributedCOM")).GroupBy(x => (x.Str("source"), x.Int("id"), x.Str("what")))) { var x = g.First(); var m = U.Clean(string.Join(" · ", (x.Str("msg") ?? "").Split('\n').Select(y => y.Trim()).Where(y => y.Length > 0).Take(2)), 220); Add(x.Long("t"), x.Str("what") ?? "event", x.Str("what") == "install" ? "info" : x.Int("level") <= 2 && x.Int("level") > 0 ? "warn" : "info", m.Length > 0 ? m : x.Str("source") + " " + x["id"], x.Str("source") + (x.Int("id") > 0 ? " " + x["id"] : "") + (g.Count() > 1 ? " ×" + g.Count() : ""), x.Str("what") == "install" ? null : "event"); } });
        l = l.OrderBy(x => x.Long("t")).ToList(); int more = Math.Max(0, l.Count - 200); if (more > 0) l = l.OrderByDescending(x => x.Str("level") is "bad" or "warn").ThenBy(x => Math.Abs(x.Long("t") - t)).Take(200).OrderBy(x => x.Long("t")).ToList(); int odd = l.Count(x => x.Str("level") is "warn" or "bad");
        string head = lost != null ? L.S($"{Clock(lost.Long("t"))} 무렵 PC 가 갑자기 꺼졌습니다.", $"The PC went off unexpectedly around {Clock(lost.Long("t"))}.") : off != null ? (off.Str("act") == "restart" ? L.S($"{Clock(off.Long("t"))} 에 PC 를 다시 시작했습니다.", $"The PC was restarted at {Clock(off.Long("t"))}.") : L.S($"{Clock(off.Long("t"))} 에 PC 를 껐습니다.", $"The PC was shut down at {Clock(off.Long("t"))}.")) : odd > 0 ? L.S($"살펴볼 만한 일이 {odd}가지 있습니다.", $"{odd} thing{(odd == 1 ? "" : "s")} worth a look.") : l.Count > 0 ? L.S("특별히 나쁜 일은 없던 때입니다.", "Nothing bad stands out at this time.") : L.S("이때의 기록이 없습니다.", "Nothing was recorded at this time.");
        string before = last == null ? null : L.S($"꺼지기 전 마지막 기록({Clock(last.Long("t"))}): ", $"Last reading before that ({Clock(last.Long("t"))}): ") + string.Join(", ", new[] { last["cpu"] != null ? $"CPU {last.Num("cpu"):0}%" : null, last["mem"] != null ? L.S("메모리 ", "memory ") + $"{last.Num("mem"):0}%" : null, last.Num("temp") > 0 ? L.S("온도 ", "temperature ") + $"{last.Num("temp"):0}°C" : null }.Where(x => x != null)) + (last.Str("busy") is { Length: > 0 } bz ? L.S(". 바쁘던 것: ", ". Busy: ") + bz : "");
        return new Obj("t", t, "from", from, "to", to, "mins", mins, "now", now, "head", head, "before", before, "level", lost != null ? "bad" : odd > 0 ? "warn" : "good", "points", pts, "rough", rough, "lines", l, "more", more, "busy", busy, "box", BoxOn || Demo.On, "missing", miss);
    }
    /// <summary>시스템 기록에서 그 사이의 경고 · 오류와, 설치 · 제거 · 업데이트 · 새 서비스</summary>
    List<Obj> Happened(long from, long to)
    {
        if (Fake != null || Demo.On) return Rows(Read("evt.read", new Obj("channel", "System"))).Where(x => x.Long("t") >= from && x.Long("t") <= to && (x.Int("level") <= 3 || x.Str("what") != null)).Select(x => { var o = Copy(x); if (o.Str("source") == "WindowsUpdateClient") o["what"] = "install"; return o; }).ToList();
        return App.Win ? Win.WEvents.Between(from, to) : Lin.LEvents.Between(from, to);
    }
    static List<Obj> DemoBox(long from, long to)
    {
        var r = new List<Obj>(); for (long m = from / 60 + 1; m <= to / 60; m++) { double w = 20 + 14 * Math.Sin(m / 7.0), q = 9 + 5 * Math.Sin(m / 3.0); var o = new Obj("t", m * 60, "cpu", Math.Round(w + q), "mem", 58, "temp", Math.Round(48 + w / 2), "c", new List<object> { new List<object> { "blender.exe", Math.Round(w, 1) }, new List<object> { "chrome.exe", Math.Round(q, 1) }, new List<object> { "jellyfin.exe", 3.1 } }, "m", new List<object> { new List<object> { "chrome.exe", 4210.0 }, new List<object> { "blender.exe", 2890.0 } }); if (m % 41 == 0) o["s"] = new List<object> { "obs64.exe" }; if (m % 41 == 17) o["e"] = new List<object> { "obs64.exe" }; r.Add(o); } return r;
    }
}
