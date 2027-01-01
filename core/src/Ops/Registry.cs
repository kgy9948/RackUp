// 할 수 있는 일(op)의 고정 목록. 웹 · 앱 · 명령줄 · 권한 도우미가 모두 이 목록만 쓴다 ("아무 명령이나 실행" 통로는 없음).
//  역할 · 모듈 켜짐 · 다시 확인 · 이 PC 에서만 · 감사 기록을 한곳에서 검사한다.
namespace RackUp;

public sealed record Module(string Id, string Ko, string En, string DescKo, string DescEn, bool Win = true, bool Lin = true) { public string Name => L.S(Ko, En); }
public static class Modules
{
    public static readonly Module[] All =
    {
        new("system", "한눈에", "Overview", "CPU · 메모리 · 디스크 · 네트워크 상태와 그래프", "CPU, memory, disk and network state with graphs"),
        new("care", "돌보기", "Care", "오늘의 PC · 바로 고침 · 전후 비교", "Today's report, one-press fixes, before and after"),
        new("process", "프로세스", "Processes", "실행 중인 프로그램 보기 · 끝내기 · 우선순위", "See, end and prioritise running programs"),
        new("service", "서비스", "Services", "서비스 시작 · 중지 · 시작 유형", "Start, stop and configure services"),
        new("task", "예약 작업", "Scheduled tasks", "정해진 때에 실행되는 작업", "Things that run on a schedule"),
        new("startup", "시작 프로그램", "Startup apps", "로그인할 때 켜지는 프로그램", "Programs that open at sign-in"),
        new("storage", "저장소", "Storage", "드라이브 · 디스크 건강 · 폴더별 사용량", "Drives, disk health and folder sizes"),
        new("clean", "정리", "Clean-up", "찌꺼기 · 큰 파일 · 같은 파일", "Junk, large and duplicate files"),
        new("memory", "메모리", "Memory", "메모리 상태와 비우기", "Memory state and trimming"),
        new("network", "네트워크", "Network", "어댑터 · 연결 · DNS · Wi-Fi · 기기 깨우기", "Adapters, connections, DNS, Wi-Fi, wake on LAN"),
        new("firewall", "방화벽", "Firewall", "규칙 보기 · RackUp 규칙 만들기", "View rules, add RackUp rules"),
        new("share", "공유 폴더", "Shared folders", "네트워크로 나눠 쓰는 폴더", "Folders shared on the network"),
        new("user", "사용자 · 그룹", "Users & groups", "이 PC 의 계정", "Accounts on this PC"),
        new("update", "시스템 업데이트", "System updates", "설치할 업데이트와 기록", "Pending updates and history"),
        new("event", "이벤트 기록", "Event log", "시스템이 남긴 기록", "What the system recorded"),
        new("app", "설치한 프로그램", "Installed programs", "목록 · 제거", "List and uninstall"),
        new("hardware", "하드웨어", "Hardware", "부품 · 장치 · 드라이버", "Parts, devices and drivers"),
        new("peer", "다른 PC", "Other PCs", "다른 PC 가 켜져 있는지 보기 · 깨우기", "See whether other PCs are on, wake them"),
        new("auto", "자동화", "Automation", "장면: 여러 일을 한 번에 · 규칙: 이럴 때 저절로", "Scenes run several steps at once, rules act by themselves", Lin: false),
        new("power", "전원", "Power", "끄기 · 다시 시작 · 절전 · 잠금", "Shut down, restart, sleep, lock"),
        new("file", "파일", "Files", "허용한 폴더 안의 파일 보기 · 올리기 · 받기", "Browse, upload and download in allowed folders"),
        new("terminal", "터미널", "Terminal", "브라우저에서 명령 입력 (기본 꺼짐)", "Command line in the browser (off by default)"),
        new("alert", "알림", "Alerts", "문제가 생기면 알려 주기", "Tell you when something is wrong"),
        new("now", "Now 앱", "Now apps", "설치한 Now 앱의 상태 보기와 다루기", "See and control the Now apps on this PC", Lin: false),
        new("log", "기록", "Logs", "누가 무엇을 했는지", "Who did what"),
    };
    public static bool Here(string id) { var m = All.FirstOrDefault(x => x.Id == id); return m != null && (App.Win || App.Demo ? m.Win : m.Lin); }
}

public sealed class Ctx
{
    public Host H; public Session S; public string Ip = "", Via; public CancellationToken Ct;
    /// <summary>이 PC 의 앱 · 명령줄에서 온 것</summary>
    public bool Local; public bool InHelper;
    /// <summary>규칙 · 자동 정리가 스스로 한 일: 관리 권한 도우미의 '안 쓰면 꺼짐'을 늦추지 않음</summary>
    public bool Auto; public string By;
    public Role Role => Local ? Role.Admin : S?.Role ?? Role.None;
    public string Who => By ?? (Local ? L.S("이 PC", "This PC") : S?.Name ?? "?");
    public string NetKey => Local ? "loop" : S?.Net.Key() ?? "";
}

public sealed class Op
{
    public string Name, Module; public Role Role; public Func<Ctx, Obj, object> Run;
    /// <summary>되돌리기 어렵거나 다른 것에 영향을 줌 → confirm:true 와 (설정에 따라) 암호 다시 확인</summary>
    public bool Danger;
    /// <summary>권한이 모자라면 관리자 도우미가 대신 할 수 있음 (도우미는 이것만 받음)</summary>
    public bool Elevate;
    /// <summary>도우미가 있으면 처음부터 도우미로 (관리자여야 다 보이는 정보)</summary>
    public bool Prefer;
    /// <summary>이 PC 앞에서만 바꿀 수 있음</summary>
    public bool LocalOnly;
    public bool Files, Quiet;
}

public static partial class Ops
{
    static readonly Dictionary<string, Op> _all = new(StringComparer.Ordinal);
    public static IReadOnlyDictionary<string, Op> All { get { if (_all.Count == 0) lock (_all) if (_all.Count == 0) Register(); return _all; } }
    static Op Add(string name, string module, Role role, Func<Ctx, Obj, object> run, bool danger = false, bool elevate = false, bool prefer = false, bool local = false, bool files = false, bool quiet = false)
        => _all[name] = new Op { Name = name, Module = module, Role = role, Run = run, Danger = danger, Elevate = elevate || prefer, Prefer = prefer, LocalOnly = local, Files = files, Quiet = quiet };

    /// <summary>설정을 읽고 고쳐 다시 적는 일: 한 번에 하나씩</summary>
    static readonly HashSet<string> Edits = new() { "host.set", "host.module", "host.ui", "dev.set", "dev.del", "acc.set", "acc.del", "acc.totp", "alert.set", "scene.set", "scene.del", "rule.set", "rule.del", "rule.on", "promise.set", "promise.del", "promise.on", "snap.daily", "care.box", "door.watch", "spot.set", "spot.del", "alert.pause", "prog.set", "prog.watch", "prog.keep", "mem.set", "mem.tune", "now.set", "cfg.import" };
    static readonly HashSet<string> Command = new() { "proc.start", "task.new" };
    /// <summary>모든 길(웹 · 파이프 · 명령줄)이 지나는 한곳</summary>
    public static object Invoke(Ctx c, string name, Obj a)
    {
        a ??= new Obj();
        if (!All.TryGetValue(name, out var op)) throw new Fail("no_op", L.S("없는 기능입니다: ", "Unknown action: ") + U.Clean(name, 40));
        if (op.Module != "host") { if (!Modules.Here(op.Module)) throw new Fail("unsupported", L.S("이 운영 체제에서는 쓸 수 없습니다.", "Not available on this system.")); if (!c.Local && c.H?.Cfg.IsOn(op.Module) == false) throw new Fail("module_off", L.S("이 PC 에서 꺼 둔 기능입니다.", "This feature is turned off on the PC.")); }
        if (c.Role < op.Role) { Note(c, op, a, false, "role"); throw new Fail("forbidden", L.S($"이 접속의 권한으로는 할 수 없습니다 (필요: {RoleName(op.Role)}).", $"This connection is not allowed to do that (needs: {RoleName(op.Role)}).")); }
        if (op.LocalOnly && !c.Local && c.S?.Via != "ticket") { Note(c, op, a, false, "local only"); throw new Fail("local_only", L.S("보안을 위해 그 PC 앞에서만 바꿀 수 있습니다.", "For safety this can only be changed at the PC itself.")); }
        if (op.Files && !c.Local && c.S?.Files == false) throw new Fail("forbidden", L.S("이 기기에는 파일 권한이 없습니다.", "This device has no file permission."));
        // 아무 명령이나 실행하는 것과 같은 일은 터미널과 같은 권한이 있어야 함 (관리자 역할만으로는 안 됨)
        if (Command.Contains(name) && !c.Local && c.S?.Term != true) { Note(c, op, a, false, "no command permission"); throw new Fail("forbidden", L.S("프로그램 실행과 예약 작업 만들기는 '명령 실행'을 허락받은 기기만 할 수 있습니다. PC 앞에서 줄 수 있습니다.", "Only devices allowed to run commands can start programs or create tasks. Give that permission at the PC.")); }
        if (op.Danger) Sure(c, a); if (c.H?.Opened is { IsSet: false } w && op.Module != "host") w.Wait(30000);
        try
        {
            int fails = c.H?.Cfg.Fails ?? 0; object r; if (c.H != null && Edits.Contains(op.Name)) lock (c.H.Cfg.Gate) r = Demo.On ? Demo.Run(op, c, a) : Exec(c, op, a); else r = Demo.On ? Demo.Run(op, c, a) : Exec(c, op, a);
            if (op.Role >= Role.Operate && c.H?.Cfg is { SaveError: { } se } cf && cf.Fails > fails) throw new Fail("save", L.S($"바뀌었지만 파일에 적지 못했습니다: {se} 저절로 다시 적어 보고, 그 전에 RackUp 을 끄면 사라집니다.", $"Changed, but it could not be written to disk: {se} It keeps trying, and is lost if RackUp closes before that."));
            if (op.Name is "mem.clean" or "mem.trim") c.H?.Mem?.Did(c.Who, r as Obj); if (op.Role >= Role.Operate && !op.Quiet) Note(c, op, a, true); return r;
        }
        catch (Exception ex) when (op.Role >= Role.Operate && !op.Quiet) { Note(c, op, a, false, ex.Message); throw; }
    }
    /// <summary>되돌리기 어려운 일 앞: 누른 사람의 확인과 (설정에 따라) 암호 다시 묻기</summary>
    public static void Sure(Ctx c, Obj a)
    {
        if (c.Local) return; if (!a.Bool("confirm")) throw new Fail("confirm", L.S("확인이 필요한 일입니다.", "This needs a confirmation.")); if (!c.H.Auth.Proven(c.S)) throw new Fail("need_proof", L.S("암호를 한 번 더 확인합니다.", "Please confirm your password."));
    }
    /// <summary>RackUp 스스로(규칙 · 장면 · 자동 정리) 하는 일. 같은 목록 · 같은 보호 규칙을 지남</summary>
    public static object Self(Host h, string name, Obj a) { var op = All[name]; var c = new Ctx { H = h, Local = true, Auto = true }; return Demo.On ? Demo.Run(op, c, a) : Exec(c, op, a); }
    public static void Audit(Ctx c, string name, string target, bool ok, string note = null) => c.H?.Audit?.Add(c.Who, c.Ip, c.NetKey, name, target, ok, note);
    static object Exec(Ctx c, Op op, Obj a) { var r = Exec1(c, op, a); if (op.Name == "proc.suspend" && App.Win) Win.WProcs.Held(Pid(a), a.Bool("on", true)); return r; }
    static object Exec1(Ctx c, Op op, Obj a)
    {
        if (App.Split && !c.InHelper && Agent.Is(op.Name)) return Agent.Forward(c.H, op.Name, a);
        bool help = op.Elevate && !Win.N.IsAdmin && c.H?.Helper?.Ready == true;
        if (help && op.Prefer) return c.H.Helper.Call(op.Name, Pass(c, a), c.Auto);
        try { return op.Run(c, a); } catch (NeedAdmin) when (help) { return c.H.Helper.Call(op.Name, Pass(c, a), c.Auto); }
    }
    /// <summary>도우미에 넘길 때 함께 보내는 사실: 보호 목록 · 들어온 어댑터 주소</summary>
    static Obj Pass(Ctx c, Obj a) { var o = new Obj(); foreach (var kv in a) if (kv.Key != "confirm") o[kv.Key] = kv.Value; o["_protect"] = c.H.Cfg.Protect; o["_via"] = c.Via; o["_lang"] = L.Lang; return o; }
    public static string RoleName(Role r) => r switch { Role.View => L.S("보기", "View"), Role.Operate => L.S("운영", "Operate"), Role.Admin => L.S("관리자", "Admin"), _ => "-" };
    static readonly string[] Shown = { "name", "pid", "path", "id", "act", "what", "group", "user", "title", "file", "ids", "type", "on", "pc" };
    static void Note(Ctx c, Op op, Obj a, bool ok, string note = null)
    {
        var t = string.Join(" ", Shown.Where(a.Has).Select(k => a[k] is List<object> l ? k + "×" + l.Count : k + "=" + a[k])); c.H?.Audit?.Add(c.Who, c.Ip, c.NetKey, op.Name, t, ok, note);
    }
    static string Need(Obj a, string k, int max = 300) { var s = a.Str(k); if (string.IsNullOrEmpty(s) || s.Length > max || s.Contains('\0')) throw new Fail("args", k); return s; }
    static int Pid(Obj a) { var p = a.Int("pid"); return p > 0 ? p : throw new Fail("args", "pid"); }
    static List<string> Guarded(Ctx c, Obj a) => c.InHelper ? a.Strs("_protect") : c.H?.Cfg.Protect ?? new();
}
