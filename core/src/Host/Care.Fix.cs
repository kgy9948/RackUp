// 바로 고침: 확실한 것만 카드로. 카드에는 까닭 · 정확히 할 일 · 되돌리는 방법이 적혀 있고, 누르면 적힌 그대로만 함.
//  지우거나 끝내야 하는 문제는 직접 고르는 화면으로 안내만 함. 한 시간에 12번까지.
namespace RackUp;

public sealed partial class Care
{
    sealed record Step(string Op, Obj Args, string Say);
    sealed class Card
    {
        public string Id, Level = "warn", Title, Why, Page, UndoSay; public List<Step> Do = new(), Back = new(); public Role Role = Role.Operate; public string Module = "system"; public bool Admin;
        /// <summary>보여 준 것과 하는 것이 같은지 견줄 값</summary>
        public string Seen => U.Sha(string.Join("\n", Do.Select(s => s.Op + Json.Write(s.Args))))[..12];
    }
    HashSet<string> _hide = new(); List<Obj> _slowTasks = new(), _slowDev = new(); long _slowAt = -1L << 40; int _slowBusy; readonly List<long> _fixed = new(); const int PerHour = 12;
    /// <summary>오래 걸리는 목록(예약 작업 · 장치)은 뒤에서 읽어 두고 10분마다만</summary>
    void Slow()
    {
        if (Tick - _slowAt < 600000 || Interlocked.Exchange(ref _slowBusy, 1) == 1) return; void Go() { try { _slowTasks = Rows(Read("task.list")); _slowDev = Rows(Read("hw.devices")); } catch (Exception ex) { Log.Write("care list: " + ex.Message); } finally { _slowAt = Tick; Volatile.Write(ref _slowBusy, 0); } } if (Demo.On || Fake != null) Go(); else _ = Task.Run(() => { Go(); h.Fire("care", new Obj("fix", true)); });
    }
    /// <summary>'자동'이지만 할 일을 마치면 스스로 꺼지는 것이 정상인 서비스</summary>
    static readonly string[] Sleepers = { "MapsBroker", "sppsvc", "gupdate", "edgeupdate", "GoogleUpdater", "clr_optimization", "TrustedInstaller", "BraveUpdate", "brave", "MozillaMaintenance", "WaaSMedicSvc" };
    List<Card> Cards(Ctx c)
    {
        var r = new List<Card>(); void Try(string module, Role role, Action f) { if (See(c, module, role)) try { f(); } catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Write("fix " + module + ": " + ex.Message); } } Slow();
        Try("service", Role.View, () =>
        {
            if (Now - h.PLog.Boot < 300) return;   // 켜진 지 얼마 안 되면 아직 켜지는 중일 수 있음
            foreach (var s in Rows(Read("svc.list")).Where(s => s.Str("start") is "auto" or "delayed" && (s.Str("state") == "stopped" || !App.Win && s.Str("state") == "failed") && !s.Bool("trig") && !Sleepers.Any(x => s.Str("name", "").StartsWith(x, StringComparison.OrdinalIgnoreCase)) && (Demo.On || s.Long("exit") != 0 || s.Str("state") == "failed")).Take(8))
            {
                var n = s.Str("name"); var t = s.Str("title", n); r.Add(new Card { Id = "svc:" + n, Module = "service", Admin = true, Title = L.S($"늘 켜져 있어야 할 서비스가 멈춰 있습니다: {t}", $"A service that should always run has stopped: {t}"), Why = L.S("시작 유형이 '자동'인데 지금 꺼져 있고, 스스로 정상으로 끝난 것이 아닙니다.", "Its startup type is Automatic, it is not running, and it did not end normally.") + (s.Long("exit") is not 0 and var x ? L.S($" (끝난 코드 {x})", $" (exit code {x})") : ""), Do = { new("svc.act", new Obj("name", n, "act", "start"), L.S($"서비스 {t} 시작", $"Start the service {t}")) }, Back = { new("svc.act", new Obj("name", n, "act", "stop"), L.S($"서비스 {t} 중지", $"Stop the service {t}")) }, UndoSay = L.S("다시 멈춥니다.", "Stops it again.") });
            }
        });
        Try("startup", Role.View, () => { foreach (var s in Rows(Read("startup.list")).Where(s => s.Bool("missing") && s.Bool("on")).Take(8)) r.Add(new Card { Id = "startup:" + s.Str("id"), Module = "startup", Level = "info", Admin = s.Bool("admin"), Title = L.S($"없는 파일을 켜려는 시작 프로그램: {s.Str("name")}", $"A startup entry points to a missing file: {s.Str("name")}"), Why = L.S("로그인할 때마다 실행하려 하지만 그 파일이 없습니다: ", "It is started at every sign-in, but the file is gone: ") + U.Cut(s.Str("cmd"), 160), Do = { new("startup.set", new Obj("id", s["id"], "on", false), L.S($"시작 프로그램 {s.Str("name")} 끄기", $"Turn off the startup entry {s.Str("name")}")) }, Back = { new("startup.set", new Obj("id", s["id"], "on", true), L.S($"시작 프로그램 {s.Str("name")} 켜기", $"Turn on the startup entry {s.Str("name")}")) }, UndoSay = L.S("다시 켭니다. 등록은 지우지 않습니다.", "Turns it back on. The entry itself is not deleted.") }); });
        Try("task", Role.View, () => { foreach (var s in _slowTasks.Where(s => s.Bool("on") && s.Str("result", "") is "-2147024894" or "2147942402" or "0x80070002" && !s.Str("path", "").StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase)).Take(8)) r.Add(new Card { Id = "task:" + s.Str("path"), Module = "task", Role = Role.Admin, Level = "info", Admin = true, Title = L.S($"실행할 파일이 없는 예약 작업: {s.Str("name")}", $"A scheduled task has nothing to run: {s.Str("name")}"), Why = L.S("지난번에 '파일을 찾을 수 없음'으로 끝났습니다: ", "Last time it ended with “file not found”: ") + U.Cut(s.Str("cmd"), 160), Do = { new("task.act", new Obj("path", s["path"], "act", "disable"), L.S($"예약 작업 {s.Str("name")} 끄기", $"Disable the task {s.Str("name")}")) }, Back = { new("task.act", new Obj("path", s["path"], "act", "enable"), L.S($"예약 작업 {s.Str("name")} 켜기", $"Enable the task {s.Str("name")}")) }, UndoSay = L.S("다시 켭니다. 작업은 지우지 않습니다.", "Enables it again. The task itself is not deleted.") }); });
        Try("memory", Role.View, () => { var m = h.Col.Last?.Sub("mem"); if (m?.Num("pct") >= 88 && (App.Win || Demo.On)) r.Add(new Card { Id = "mem", Module = "memory", Title = L.S($"메모리를 {m.Num("pct"):0}% 쓰고 있습니다", $"Memory is {m.Num("pct"):0}% used"), Why = L.S("쉬는 앱이 잡고 있는 메모리를 돌려받으면 여유가 생깁니다. 앱은 꺼지지 않습니다.", "Idle apps can give back memory they are holding. No app is closed."), Do = { new("mem.trim", new Obj(), L.S("쉬는 앱의 메모리 돌려받기", "Take back memory from idle apps")) }, UndoSay = L.S("되돌릴 것이 없습니다. 앱이 다시 쓰면 저절로 늘어납니다.", "Nothing to undo. Apps take it again when they need it.") }); });
        // ── 여기부터는 안내만: 무엇을 할지는 사람이 고름 ──
        Try("storage", Role.View, () => { foreach (var v in Volumes().Where(v => v.Str("kind") == "fixed" && v.Long("total") > 0 && (100.0 * v.Long("free") / v.Long("total") < 10))) r.Add(new Card { Id = "disk:" + v.Str("id"), Module = "clean", Title = L.S($"{v.Str("id")} 드라이브가 {100 - 100.0 * v.Long("free") / v.Long("total"):0}% 찼습니다 ({U.Size(v.Long("free"))} 남음)", $"Drive {v.Str("id")} is {100 - 100.0 * v.Long("free") / v.Long("total"):0}% full ({U.Size(v.Long("free"))} left)"), Why = L.S("지울 것은 직접 고르세요. RackUp 이 알아서 지우지 않습니다.", "Choose what to delete yourself. RackUp never deletes on its own."), Page = v.Bool("system") ? "storage/junk" : "storage/large" }); });
        Try("hardware", Role.View, () => { var bad = _slowDev.Where(d => d.Int("problem") is not (0 or 22 or 45)).ToList(); int un = bad.Count(d => d.Str("name", "").Length == 0); if (un > 0) r.Add(new Card { Id = "dev:?", Module = "hardware", Level = "info", Title = L.S($"드라이버가 없어 이름을 모르는 장치가 {un}개 있습니다", $"{un} unnamed device{(un == 1 ? "" : "s")} without a driver"), Why = L.S("메인보드나 PC 제조사의 칩셋 드라이버를 깔면 대개 해결됩니다. 쓰는 데 불편이 없다면 그대로 두어도 됩니다.", "Chipset drivers from the board or PC maker usually fix this. If nothing is missing, you can leave it."), Page = "hardware" }); foreach (var d in bad.Where(d => d.Str("name", "").Length > 0).Take(5)) r.Add(new Card { Id = "dev:" + d.Str("name"), Module = "hardware", Level = "info", Title = L.S($"제대로 돌지 않는 장치: {d.Str("name")}", $"A device is not working properly: {d.Str("name")}"), Why = L.S($"Windows 의 문제 번호 {d["problem"]}. 뽑았다 꽂거나 드라이버를 살펴보세요.", $"Windows problem code {d["problem"]}. Try reconnecting it or check its driver."), Page = "hardware" }); });
        Try("power", Role.View, () => { var n = h.PLog.State(30, false).Int("lost30"); if (n >= 2) r.Add(new Card { Id = "lost", Module = "power", Title = L.S($"30일 동안 {n}번 갑자기 꺼졌습니다", $"{n} unexpected power losses in 30 days"), Why = App.Win || Demo.On ? L.S("언제였는지와 Windows 가 남긴 까닭을 볼 수 있습니다.", "See when it happened and what Windows recorded.") : L.S("정상으로 끈 기록 없이 다시 켜졌습니다. 언제였는지 볼 수 있습니다. 까닭은 리눅스가 남기지 않습니다.", "It started again without a record of a normal shutdown. See when it happened; Linux does not record why."), Page = "power/log" }); });
        return r;
    }
    public object Fixes(Ctx c)
    {
        var l = Cards(c); Obj Show(Card x) => new("id", x.Id, "level", x.Level, "title", x.Title, "why", x.Why, "will", x.Do.Select(s => (object)s.Say).ToList(), "undo", x.UndoSay, "page", x.Page, "seen", x.Page == null ? x.Seen : null, "can", x.Page == null && c.Role >= x.Role && See(c, x.Module), "admin", x.Admin && !(h.Helper?.Ready == true || Win.N.IsAdmin || Demo.On || Fake != null), "hidden", _hide.Contains(x.Id));
        lock (_lk) return new Obj("items", l.Where(x => !_hide.Contains(x.Id)).Select(Show).ToList(), "hidden", l.Where(x => _hide.Contains(x.Id)).Select(Show).ToList(), "reading", _slowAt < 0, "perHour", PerHour, "log", _acts.Where(x => x.Str("kind") == "fix").TakeLast(20).Reverse().Select(Shown).ToList());
    }
    public object Fix(Ctx c, Obj a)
    {
        var x = Cards(c).FirstOrDefault(y => y.Id == a.Str("id")) ?? throw new Fail("gone", L.S("이미 해결되었거나 없어진 문제입니다.", "That is already solved or gone.")); if (x.Page != null) throw new Fail("args", L.S("직접 골라야 하는 일입니다.", "This one is for you to choose.")); if (c.Role < x.Role) throw new Fail("forbidden", L.S("관리자 권한의 접속만 할 수 있습니다.", "Only an admin connection can do that.")); if (a.Str("seen") is { } sn && sn != x.Seen) throw new Fail("changed", L.S("그사이에 할 일이 달라졌습니다. 다시 보고 눌러 주세요.", "What it would do has changed. Please look again."));
        lock (_fixed) { _fixed.RemoveAll(t => Now - t >= 3600); if (_fixed.Count >= PerHour) throw new Fail("busy", L.S($"한 시간에 {PerHour}번까지만 합니다. 같은 문제가 되풀이된다면 까닭을 먼저 찾아보세요.", $"At most {PerHour} fixes an hour. If the same thing keeps coming back, look for the cause first.")); _fixed.Add(Now); }
        var did = new List<object>(); var back = new List<object>(); try { for (int i = 0; i < x.Do.Count; i++) { var s = x.Do[i]; var v = Copy(s.Args); v["confirm"] = true; var res = Act(c, s.Op, v) as Obj; did.Add(s.Say + (s.Op == "mem.trim" && res != null ? L.S($" ({U.Size(res.Num("freed"))} 비움)", $" ({U.Size(res.Num("freed"))} freed)") : "")); if (i < x.Back.Count) back.Add(new Obj("op", x.Back[i].Op, "args", x.Back[i].Args, "say", x.Back[i].Say)); } }
        catch (Exception ex) when (ex is Fail) { if (did.Count > 0) Noted("fix", x.Title, c.Who, did, back, false); throw; }
        if (x.Id.StartsWith("task:")) _slowAt = -1L << 40; h.Col.Stale(); return new Obj("ok", true, "act", Shown(Noted("fix", x.Title, c.Who, did, back, true)));
    }
    /// <summary>이대로 괜찮은 것은 목록에서 내려 둠</summary>
    public object Hide(Obj a) { var id = U.Cut(a.Str("id", ""), 300); if (id.Length == 0) throw new Fail("args", "id"); lock (_lk) { if (a.Bool("on", true)) { if (_hide.Count < 300) _hide.Add(id); } else _hide.Remove(id); } Save(); h.Fire("care", new Obj("fix", true)); return new Obj("ok", true); }
}
