// 전후 비교: 지금의 모습(설치한 프로그램 · 시작 프로그램 · 서비스 · 예약 작업 · 방화벽 · 드라이버 · 남은 공간)을 적어 두고, 나중에 무엇이 달라졌는지 봄.
//  파일 내용은 적지 않음. 20개까지, 저절로 찍은 것은 7개까지. 꺼 둔 기능의 내용은 원격에 주지 않음.
namespace RackUp;

public sealed partial class Care
{
    // 묶음: 이름표 · 어느 기능의 것인지 · 읽는 법 → (열쇠, 이름, 값)
    static readonly (string id, string ko, string en, string module, string op)[] Groups = { ("app", "설치한 프로그램", "Installed programs", "app", "app.list"), ("startup", "시작 프로그램", "Startup apps", "startup", "startup.list"), ("svc", "서비스", "Services", "service", "svc.list"), ("task", "예약 작업", "Scheduled tasks", "task", "task.list"), ("fw", "방화벽 규칙", "Firewall rules", "firewall", "fw.list"), ("drv", "드라이버", "Drivers", "hardware", "hw.devices") };
    static (string k, string n, string v)? Entry(string g, Obj x)
    {
        string on(bool b) => b ? "on" : "off"; switch (g)
        {
            case "app": return (x.Str("id"), x.Str("name"), x.Str("version", "")); case "startup": return (x.Str("id"), x.Str("name"), on(x.Bool("on"))); case "svc": return x.Str("start") is { Length: > 0 } st ? (x.Str("name"), x.Str("title", x.Str("name")), st == "delayed" ? "auto" : st) : null;
            case "task": return x.Str("path", "").StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase) ? null : (x.Str("path"), x.Str("name"), on(x.Bool("on", true)));
            case "fw": return ($"{x.Str("name")}|{x.Str("dir")}|{x.Str("proto")}|{x.Str("port")}|{x.Str("app")}", x.Str("name"), on(x.Bool("on")) + (x.Bool("allow", true) ? " allow" : " block")); case "drv": return x.Str("driver", "").Length > 0 ? (x.Str("name") + "|" + x.Str("class"), x.Str("name"), x.Str("driver")) : null;
        }
        return null;
    }
    Obj Capture(string name, bool auto, string who)
    {
        var o = new Obj("id", U.Hex(U.Rand(8)), "name", name, "t", Now, "auto", auto, "who", who); var gs = new Obj(); foreach (var g in Groups) try
            {
                var raw = Read(g.op); var rows = Rows(raw is Obj q ? q["rules"] : raw); if (rows.Count == 0) continue; var m = new Obj(); foreach (var x in rows) if (Entry(g.id, x) is { k: not null } e && !m.Has(e.k)) m[U.Cut(e.k, 300)] = new List<object> { U.Cut(e.n ?? "", 160), U.Cut(e.v ?? "", 80) }; gs[g.id] = m;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Write("snap " + g.id + ": " + ex.Message); }
        o["groups"] = gs; var f = new Obj(); foreach (var v in Volumes(true)) if (v.Str("kind") == "fixed") f[v.Str("id")] = v.Long("free"); o["free"] = f; if (h.Col.Last?.Sub("mem") is { } mem) o["mem"] = mem.Long("used"); return o;
    }
    static string Dir { get { var d = Path.Combine(App.DataDir, "snaps"); Directory.CreateDirectory(d); return d; } } readonly List<Obj> _demoSnaps = new(); readonly object _snap = new();
    List<Obj> Snaps() { if (Demo.On) return _demoSnaps.OrderByDescending(x => x.Long("t")).ToList(); var l = new List<Obj>(); foreach (var f in new DirectoryInfo(Dir).GetFiles("*.json")) try { if (f.Length < 8 << 20) l.Add(Json.ParseObj(File.ReadAllText(f.FullName))); } catch { } return l.OrderByDescending(x => x.Long("t")).ToList(); }
    static string FileOf(Obj s) { var id = s.Str("id", ""); if (id.Length != 16 || !id.All(char.IsAsciiHexDigit)) throw new Fail("args", "id"); return Path.Combine(Dir, id + ".json"); }
    Obj Snap(string id) => Snaps().FirstOrDefault(x => x.Str("id") == id) ?? throw new Fail("gone", L.S("그 기록이 없습니다.", "No such snapshot."));
    static Obj Brief(Obj s) => new("id", s["id"], "name", s["name"], "t", s["t"], "auto", s["auto"], "who", s["who"], "count", s.Sub("groups")?.Sum(g => (g.Value as Obj)?.Count ?? 0) ?? 0);
    public object SnapList(Ctx c) => new Obj("items", Snaps().Select(x => (object)Brief(x)).ToList(), "daily", S.Bool("daily"), "canDaily", Rules.Can(c));
    public object SnapTake(Ctx c, Obj a) { lock (_snap) { if (Snaps().Count(x => !x.Bool("auto")) >= 20) throw new Fail("args", L.S("20개까지 둘 수 있습니다. 쓰지 않는 것을 먼저 지우세요.", "You can keep up to 20. Delete one you no longer need first.")); var n = U.Clean(a.Str("name"), 60); return Brief(Keep_(Capture(n.Length > 0 ? n : L.S("이름 없는 기록", "Unnamed"), false, c.Who))); } }
    Obj Keep_(Obj s)
    {
        if (Demo.On) { _demoSnaps.Add(s); return s; } App.WriteAtomic(FileOf(s), Json.Write(s)); var l = Snaps(); foreach (var x in l.Where(x => x.Bool("auto")).Skip(7).Concat(l.Where(x => !x.Bool("auto")).Skip(20))) try { File.Delete(FileOf(x)); } catch { } h.Fire("care", new Obj("snap", true)); return s;
    }
    public object SnapDel(Obj a) { var s = Snap(a.Str("id")); if (Demo.On) _demoSnaps.Remove(s); else File.Delete(FileOf(s)); h.Fire("care", new Obj("snap", true)); return new Obj("ok", true); }
    public object SnapAuto(Ctx c, Obj a) { Rules.May(c); Set("daily", a.Bool("on")); if (a.Bool("on")) _dayAt = -1L << 40; return new Obj("ok", true); }
    void Daily() { if (_snapDay == 0) _snapDay = Snaps().Where(x => x.Bool("auto")).Select(x => x.Long("t")).DefaultIfEmpty(1).Max(); if (Day(_snapDay) == Day(Now)) return; _snapDay = Now; lock (_snap) Keep_(Capture(L.S("날마다 찍기", "Daily"), true, "RackUp")); }

    public object SnapDiff(Ctx c, Obj a)
    {
        var x = Snap(a.Str("a")); Obj y; lock (_snap) y = a.Str("b") is { Length: > 0 } b ? Snap(b) : Capture(L.S("지금", "Now"), false, ""); if (x.Long("t") > y.Long("t")) (x, y) = (y, x); var o = Diff(x, y, g => See(c, g)); o["a"] = Brief(x); o["b"] = Brief(y); return o;
    }
    static string Bare(string n) => System.Text.RegularExpressions.Regex.Replace(n ?? "", @"[\d.]+", "#").Trim();
    /// <summary>둘의 차이. 판 번호만 다른 같은 이름의 프로그램은 '바뀜'으로 묶음</summary>
    static Obj Diff(Obj a, Obj b, Func<string, bool> see)
    {
        var r = new List<object>(); int n = 0, off = 0; foreach (var g in Groups)
        {
            if (!see(g.module)) { off++; continue; } var x = a.Sub("groups")?.Sub(g.id); var y = b.Sub("groups")?.Sub(g.id); if (x == null || y == null) continue; string N(object v) => (v as List<object>)?[0] as string ?? ""; string V(object v) => (v as List<object>)?[1] as string ?? "";
            var add = y.Where(k => !x.Has(k.Key)).Select(k => (n: N(k.Value), v: V(k.Value))).ToList(); var del = x.Where(k => !y.Has(k.Key)).Select(k => (n: N(k.Value), v: V(k.Value))).ToList(); var ch = y.Where(k => x.Has(k.Key) && V(x[k.Key]) != V(k.Value)).Select(k => (n: N(k.Value), a: V(x[k.Key]), b: V(k.Value))).ToList();
            foreach (var d in del.ToList()) { int i = add.FindIndex(q => Bare(q.n) == Bare(d.n)); if (i < 0) continue; if (add[i].v != d.v || add[i].n != d.n) ch.Add((add[i].n, d.v, add[i].v)); add.RemoveAt(i); del.Remove(d); }
            if (add.Count + del.Count + ch.Count == 0) continue; n += add.Count + del.Count + ch.Count; List<object> T<Q>(IEnumerable<Q> l, Func<Q, Obj> f, Func<Q, string> k) => l.OrderBy(k, StringComparer.CurrentCultureIgnoreCase).Take(200).Select(q => (object)f(q)).ToList();
            r.Add(new Obj("id", g.id, "name", L.S(g.ko, g.en), "page", g.module, "added", T(add, q => new Obj("name", q.n, "v", Say(g.id, q.v)), q => q.n), "removed", T(del, q => new Obj("name", q.n, "v", Say(g.id, q.v)), q => q.n), "changed", T(ch, q => new Obj("name", q.n, "from", Say(g.id, q.a), "to", Say(g.id, q.b)), q => q.n)));
        }
        var vol = new List<object>(); if (see("storage") && b.Sub("free") is { } fb) foreach (var k in fb) if (a.Sub("free")?.Has(k.Key) == true) vol.Add(new Obj("id", k.Key, "from", a.Sub("free").Long(k.Key), "to", fb.Long(k.Key))); return new Obj("groups", r, "count", n, "vols", vol, "mem", a.Has("mem") && b.Has("mem") ? new Obj("from", a["mem"], "to", b["mem"]) : null, "off", off);
    }
    static string Say(string g, string v) => g switch { "startup" or "task" => v == "on" ? L.S("켜짐", "on") : L.S("꺼짐", "off"), "svc" => v switch { "auto" => L.S("자동", "automatic"), "manual" => L.S("수동", "manual"), "disabled" => L.S("사용 안 함", "disabled"), _ => v }, "fw" => (v.StartsWith("on") ? L.S("켜짐", "on") : L.S("꺼짐", "off")) + (v.EndsWith("block") ? L.S(" · 막음", " · block") : L.S(" · 허용", " · allow")), _ => v };

    Obj DemoSnap(string name, int days)
    {
        var s = Capture(name, false, L.S("이 PC", "This PC")); s["t"] = Now - days * 86400L - 3000; var g = s.Sub("groups"); long gb = 1L << 30; if (g.Sub("app") is { } ap) { if (days > 3) { ap["1"] = new List<object> { "Blender", "4.3.0" }; ap["x1"] = new List<object> { "Old Codec Pack", "2.1" }; ap.Remove("7"); } ap["2"] = new List<object> { "Google Chrome", "142.0.7444.60" }; }
        if (g.Sub("startup") is { } st) { st.Remove("hkcu|Discord"); if (days > 3) st["hkcu|Steam"] = new List<object> { "Steam", "on" }; } if (days > 3 && g.Sub("svc") is { } sv) { sv.Remove("Tailscale"); sv["sshd"] = new List<object> { "OpenSSH SSH Server", "disabled" }; } if (days > 3 && g.Sub("drv") is { } dr) foreach (var k in dr.Keys.Where(k => k.StartsWith("NVIDIA")).ToList()) dr[k] = new List<object> { "NVIDIA GeForce RTX 4070", "32.0.15.8812" };
        s["free"] = new Obj("C:", (long)((214 + 1.7 * days) * gb), "D:", (long)((317.4 + 3.9 * days) * gb)); s["mem"] = (long)(15.1 * gb); return s;
    }
}
