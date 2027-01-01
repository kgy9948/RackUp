// 지금 꺼도 되나 · 조용해지면 끄기: 이 PC 를 쓰고 있다는 낌새(사람 · 전체 화면 · 바쁜 CPU · 디스크 · 네트워크 · 공유 폴더 · 원격 접속 · 설치 · RackUp 이 하는 일)를 살핌.
//  정한 동안 아무 낌새가 없으면 1분 예고를 띄우고 함 (그사이 누가 쓰기 시작하면 그만둠). 정한 때까지 조용하지 않으면 하지 않고 알림.
//  RackUp 이 꺼지면 이 예약은 사라짐: 다시 켜진 PC 가 또 꺼지는 일이 없게.
namespace RackUp;

public sealed partial class PowerPlan : IDisposable
{
    /// <summary>127.0.0.1 로 묶은 시험 호스트는 진짜 전원을 절대 건드리지 않음: 하려던 일을 파일에 적기만</summary>
    static readonly Action<string> Trial = Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" && !App.Demo ? x => { try { File.AppendAllText(Path.Combine(App.DataDir, "power-did.log"), x + "\n"); } catch { } } : null;
    static readonly string Test = Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" ? Environment.GetEnvironmentVariable("RACKUP_TEST_QUIET") : null; static int Step => Test != null ? 250 : 15000;
    sealed class Q { public string Act, Who, Lang; public int Mins; public long Until, Since, From, Warned; public List<Obj> Busy = new(); } Q _q; Timer _qt; int _qb;
    static string Human => L.S("PC 앞에 사람이 있는지", "Whether someone is at the PC");
    object QuietState() { var q = _q; return q == null ? null : new Obj("act", q.Act, "mins", q.Mins, "until", q.Until, "since", q.Since, "busy", q.Busy.Cast<object>().ToList()); }
    void StopQuiet() { _q = null; _qt?.Dispose(); _qt = null; }
    public void Dispose() { lock (_lk) { StopQuiet(); _t?.Dispose(); } }

    public object Quiet(Ctx c, Obj a)
    {
        var act = a.Str("act"); if (act is not ("shutdown" or "restart" or "sleep" or "hibernate")) throw new Fail("args", "act"); int mins = Math.Clamp(a.Int("mins", 10), 2, 240), hours = Math.Clamp(a.Int("hours", 12), 1, 72);
        // 모르면서 끄지 않음
        if (Signs(mins).unknown.Contains(Human)) throw new Fail("unsupported", L.S("이 PC 에서는 앞에 사람이 있는지 알 수 없어 저절로 끄지 않습니다. RackUp 앱이 켜져 있는지 보세요.", "This PC cannot tell whether someone is using it, so it is not turned off by itself. Check that the RackUp app is running."));
        lock (_lk) { if (_act != null) throw new Fail("busy", L.S("이미 예약한 전원 작업이 있습니다. 먼저 취소하세요.", "A power action is already scheduled. Cancel it first.")); StopQuiet(); _q = new Q { Act = act, Who = c.Who, Lang = L.Lang, Mins = mins, From = U.Now, Until = U.Now + hours * 3600L }; _qt = new Timer(_ => Watch(), null, 200, Step); }
        Changed?.Invoke(); return State();
    }
    /// <summary>예고하는 1분 동안에도 계속 봄: 누가 쓰기 시작하면 취소하고 다시 기다림</summary>
    void Watch()
    {
        var q = _q; if (q == null || Interlocked.Exchange(ref _qb, 1) == 1) return; try
        {
            L.Lang = q.Lang; var (busy, no) = Signs(q.Mins); long now = U.Now; if (no.Contains(Human)) busy.Insert(0, new Obj("id", "user", "text", L.S("PC 앞에 사람이 있는지 알 수 없어 하지 않습니다.", "Not done, because it cannot tell whether someone is at the PC."))); if (_q != q) return; bool was = q.Busy.Count > 0; q.Busy = busy; if (busy.Count > 0) q.Since = 0; else if (q.Since == 0) q.Since = now;
            if (q.Warned > 0)
            {
                if (_act == null) { lock (_lk) if (_q == q && _act == null) StopQuiet(); Changed?.Invoke(); return; }   // 했거나 누가 취소함
                if (busy.Count > 0) { lock (_lk) { if (_q != q || _act == null) return; if (!CancelNow()) return; } q.Warned = 0; Log.Write("quiet: someone is back, " + busy[0].Str("id")); Changed?.Invoke(); }
                return;
            }
            if (now >= q.Until) { lock (_lk) { if (_q != q) return; StopQuiet(); } h.Alerts?.Now("quiet:" + now, "warn", L.S($"{Name(q.Act)}: 조용한 때가 없어 하지 않았습니다", $"{Name(q.Act)}: not done, the PC was never quiet"), busy.Count > 0 ? busy[0].Str("text") : "", "power/act"); Changed?.Invoke(); return; }
            if (q.Since > 0 && now - q.Since >= (Test != null ? 1 : Math.Min(q.Mins, 2) * 60)) { Do_(q); return; }   // 사람이 쓴 지 정한 시간이 지났는지는 Signs 가 봄. 나머지 낌새는 2분 이어서 없어야 함
            if (was != busy.Count > 0) Changed?.Invoke();
        }
        catch (Exception ex) { Log.Write("quiet: " + ex.Message); } finally { Volatile.Write(ref _qb, 0); }
    }
    void Do_(Q q)
    {
        h.Audit?.Add(L.S("조용해지면", "When quiet"), "", "loop", "power.quiet", q.Act + " · " + q.Who, true); Log.Write("quiet: " + q.Act); q.Warned = U.Now; int secs = Test != null ? 2 : 60;
        lock (_lk)
        {
            if (_q != q) return; var tm = _qt; _q = null; _qt = null;   // Do 는 기다리던 예약을 지우므로, 예고하는 동안 계속 살필 수 있게 잠깐 빼 둠
            try { Do(q.Act, secs, false, q.Who); _q = q; _qt = tm; } catch (Exception ex) { tm?.Dispose(); Log.Write("quiet: " + ex.Message); h.Alerts?.Now("quiet:" + U.Now, "warn", L.S($"{Name(q.Act)}: 하지 못했습니다", $"{Name(q.Act)} failed"), U.Clean(ex.Message, 200), "power/act"); }
        }
        if (q.Warned > 0 && _act != null && !(App.Win && q.Act is "shutdown" or "restart")) h.Alerts?.Now("quiet:" + q.Warned, "warn", L.S($"{Name(q.Act)}: 1분 뒤에 합니다", $"{Name(q.Act)} in one minute"), L.S("아무도 쓰지 않아 정해 둔 대로 합니다. PC 를 쓰기 시작하거나 RackUp 의 전원 화면에서 취소하면 하지 않습니다.", "Nobody is using the PC, as you asked. Use the PC, or cancel on the Power page of RackUp, to stop it."), "power/act");   // 끄기 · 다시 시작은 Windows 가 화면에 직접 알림
        Changed?.Invoke();
    }
    static string Name(string act) => act switch { "restart" => L.S("다시 시작", "Restart"), "sleep" => L.S("절전", "Sleep"), "hibernate" => L.S("최대 절전", "Hibernate"), _ => L.S("끄기", "Shut down") };

    public object Ready() { var (b, u) = Signs(5); return new Obj("ok", b.Count == 0 && !u.Contains(Human), "busy", b.Cast<object>().ToList(), "unknown", u.Cast<object>().ToList()); }
    /// <summary>쓰고 있다는 낌새와, 이 PC 에서 알 수 없는 것. mins = 사람이 손을 뗀 지 이만큼 지나야 안 쓰는 것으로 봄</summary>
    (List<Obj> busy, List<string> unknown) Signs(int mins)
    {
        var b = new List<Obj>(); var no = new List<string>(); void Add(string id, string ko, string en, string page = null) => b.Add(new Obj("id", id, "text", L.S(ko, en), "page", page)); void Try(string what, Action f) { try { f(); } catch (Exception ex) { if (what != null) no.Add(what); Log.Write("signs: " + ex.Message); } }
        if (Test != null) { var tj = Json.TryObj(File.ReadAllText(Test)); foreach (var x in tj?.Strs("busy") ?? new()) Add(x, x, x); if (tj?.Bool("blind") == true) no.Add(Human); return (b, no); }
        if (Demo.On) { Add("share", "공유 폴더를 1대가 쓰고 있습니다.", "1 device is using shared folders.", "share"); Add("net", "네트워크로 많이 주고받고 있습니다 (초당 12 MB).", "A lot of data is moving over the network (12 MB/s).", "network/conns"); return (b, no); }
        var human = Human; Try(human, () =>
        {
            if (!App.Win) { var idle = Lin.LSys.Idle(); if (idle == null) no.Add(human); else if (idle < mins * 60) Add("user", idle < 60 ? "누가 PC 앞에서 쓰고 있습니다." : $"PC 앞에서 쓴 지 {U.Dur(idle.Value)} 되었습니다.", idle < 60 ? "Someone is using the PC right now." : $"Someone used the PC {U.Dur(idle.Value)} ago."); return; }
            if (App.Split && h.Pipe?.Agent == null) { if (h.Col.Procs().Any(p => p.Str("name", "").Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))) no.Add(human); return; }   // 바탕 화면이 없으면 로그인한 사람이 없음. 있는데 RackUp 앱이 꺼져 있으면 알 수 없음
            var k = h.Mem.Look(); if (!k.Has("idle")) { no.Add(human); return; } long i = k.Long("idle"); if (i < mins * 60) Add("user", i < 60 ? "누가 PC 앞에서 쓰고 있습니다." : $"PC 앞에서 쓴 지 {U.Dur(i)} 되었습니다.", i < 60 ? "Someone is using the PC right now." : $"Someone used the PC {U.Dur(i)} ago."); if (k.Int("full") > 0) { var n = h.Col.Procs().FirstOrDefault(p => p.Int("pid") == k.Int("full"))?.Str("name") ?? "?"; Add("full", $"{n} 이(가) 화면을 가득 채우고 있습니다.", $"{n} fills the screen."); }
        });
        Try(null, () => { var l = h.Hist?.Recent(180); if (l is { Count: > 0 }) { double c = l.Average(x => float.IsNaN(x[0]) ? 0 : x[0]), d = l.Average(x => (float.IsNaN(x[4]) ? 0 : x[4]) + (float.IsNaN(x[5]) ? 0 : x[5])), n = l.Average(x => (float.IsNaN(x[6]) ? 0 : x[6]) + (float.IsNaN(x[7]) ? 0 : x[7])); if (c >= 30) { var top = h.Col.Procs().OrderByDescending(p => p.Num("cpu")).FirstOrDefault()?.Str("name") ?? ""; Add("cpu", $"CPU 가 바쁩니다 (평균 {c:0}%, {top}).", $"The CPU is busy ({c:0}% on average, {top}).", "process"); } if (d >= 30 << 20) Add("disk", $"디스크를 많이 쓰고 있습니다 (초당 {U.Size(d)}).", $"The disks are busy ({U.Size(d)}/s).", "process"); if (n >= 2 << 20) Add("net", $"네트워크로 많이 주고받고 있습니다 (초당 {U.Size(n)}).", $"A lot of data is moving over the network ({U.Size(n)}/s).", "network/conns"); } });
        if (App.Win) Try(null, () =>
        {
            static List<Obj> Rows(object o) => (o as System.Collections.IEnumerable)?.OfType<Obj>().ToList() ?? new(); var s = Ops.Self(h, "share.list", new()) as Obj; var mine = Rows(s?["shares"]).Where(x => !x.Bool("system") && x.Str("kind") == "disk").ToList(); if (mine.Count == 0) return;
            if (!Win.N.IsAdmin && h.Helper?.Ready != true) { no.Add(L.S("공유 폴더를 누가 쓰는지 (관리 권한이 켜져 있을 때만 보임)", "Who is using shared folders (only visible with admin rights on)")); return; }
            var on = Rows(s["sessions"]).Where(x => x.Long("idle") < mins * 60).ToList(); if (on.Count > 0) Add("share", $"공유 폴더를 {on.Count}대가 쓰고 있습니다.", $"{on.Count} device{(on.Count == 1 ? " is" : "s are")} using shared folders.", "share");
        });
        Try(null, () => { var l = App.Win ? Win.WNet.Conns() : Lin.LNet.Conns(false); var far = l.Where(x => x.Str("state") == "established" && x.Int("lport") is 22 or 3389 or 5900 && x.Str("remote", "").Length > 0 && !(System.Net.IPAddress.TryParse(x.Str("remote"), out var ip) && System.Net.IPAddress.IsLoopback(Addr.Plain(ip)))).ToList(); if (far.Count > 0) Add("remote", $"멀리서 들어와 쓰는 연결이 {far.Count}개 있습니다 ({string.Join(", ", far.Select(x => x.Int("lport") switch { 22 => "SSH", 3389 => L.S("원격 데스크톱", "Remote Desktop"), _ => "VNC" }).Distinct())}).", $"{far.Count} remote session{(far.Count == 1 ? "" : "s")} from other devices ({string.Join(", ", far.Select(x => x.Int("lport") switch { 22 => "SSH", 3389 => "Remote Desktop", _ => "VNC" }).Distinct())}).", "network/conns"); });
        Try(null, () => { if (App.Win && Mutex.TryOpenExisting(@"Global\_MSIExecute", out var m)) using (m) { bool got = false; try { got = m.WaitOne(0); } catch (AbandonedMutexException) { got = true; } if (got) m.ReleaseMutex(); else Add("install", "프로그램을 설치하거나 지우는 중입니다.", "A program is being installed or removed."); } });
        int jobs = h.Jobs.List().Count(x => !x.Bool("done")); if (jobs > 0) Add("job", $"RackUp 이 하는 일이 {jobs}가지 남았습니다 (저장소 검사 · 정리).", $"RackUp is still working on {jobs} job{(jobs == 1 ? "" : "s")} (storage scan, clean-up).", "storage"); int ups = Agent.Busy; if (ups > 0) Add("file", $"RackUp 으로 파일을 {ups}개 올리거나 받는 중입니다.", $"{ups} file{(ups == 1 ? " is" : "s are")} being transferred through RackUp.", "file"); if (h.Web?.Terms > 0) Add("term", "RackUp 의 터미널이 열려 있습니다.", "A RackUp terminal is open.", "terminal"); return (b, no);
    }
}
