// 서비스 (SCM): 목록 · 시작 · 중지 · 다시 시작 · 시작 유형 · 의존 관계
using System.Runtime.InteropServices;

namespace RackUp.Win;

public static unsafe class WServices
{
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManagerW(string m, string d, uint a);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenServiceW(IntPtr h, string n, uint a);
    [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool EnumServicesStatusExW(IntPtr h, int lvl, uint type, uint state, void* b, int n, out int need, out int cnt, ref int resume, IntPtr grp);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceConfigW(IntPtr h, void* b, int n, out int need);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceConfig2W(IntPtr h, int lvl, void* b, int n, out int need);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceStatusEx(IntPtr h, int lvl, void* b, int n, out int need);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool ControlService(IntPtr h, int c, void* st);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool StartServiceW(IntPtr h, int n, IntPtr a);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool ChangeServiceConfigW(IntPtr h, uint type, uint start, uint err, string bin, string grp, IntPtr tag, string dep, string acc, string pw, string disp);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool ChangeServiceConfig2W(IntPtr h, int lvl, void* b);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool EnumDependentServicesW(IntPtr h, uint st, void* b, int n, out int need, out int cnt);

    static readonly string[] St = { "", "stopped", "starting", "stopping", "running", "resuming", "pausing", "paused" };
    static readonly string[] Ty = { "boot", "system", "auto", "manual", "disabled" };
    /// <summary>멈추거나 끄면 Windows · 원격 관리가 망가지는 서비스</summary>
    static readonly HashSet<string> Core = new(StringComparer.OrdinalIgnoreCase) { "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "SamSs", "Power", "PlugPlay", "ProfSvc", "SystemEventsBroker", "BrokerInfrastructure", "CoreMessagingRegistrar", "Schedule", "gpsvc", "EventLog", "WinDefend", "mpssvc", "BFE", "CryptSvc", "Winmgmt", "UserManager", "StateRepository", "TrustedInstaller", "Netman", "nsi", "Dhcp", "Dnscache", "NlaSvc", "netprofm", "SgrmBroker", "SecurityHealthService", "wscsvc", "RackUp", "RackUpHelper" };
    public static bool Protected(string n) => Core.Contains(n);
    public static string WhyNot(string name, string act) => Core.Contains(name) && (act is "stop" or "restart" or "disabled")
        ? L.S($"{name} 은(는) Windows 나 이 원격 관리에 꼭 필요해서 막아 두었습니다.", $"{name} is needed by Windows or by this remote access, so it is locked.") : null;

    static IntPtr Scm(uint a = 5) { var h = OpenSCManagerW(null, null, a); return h != 0 ? h : throw N.Err(); }
    static T With<T>(string name, uint acc, Func<IntPtr, T> f)
    {
        var m = Scm(1); try { var s = OpenServiceW(m, name, acc); if (s == 0) { int e = Marshal.GetLastWin32Error(); throw e == 1060 ? new Fail("gone", L.S("그런 서비스가 없습니다.", "No such service.")) : N.Err(e); } try { return f(s); } finally { CloseServiceHandle(s); } } finally { CloseServiceHandle(m); }
    }

    public static List<Obj> List(bool config = true)
    {
        var m = Scm(); var r = new List<Obj>(350);
        try
        {
            int resume = 0; EnumServicesStatusExW(m, 0, 0x30, 3, null, 0, out int need, out _, ref resume, 0); int size = need + 65536; var b = Marshal.AllocHGlobal(size);
            try
            {
                resume = 0; if (!EnumServicesStatusExW(m, 0, 0x30, 3, (void*)b, size, out need, out int cnt, ref resume, 0)) throw N.Err();
                for (int i = 0; i < cnt; i++)
                {
                    byte* p = (byte*)b + i * 56; string name = new(*(char**)p), disp = new(*(char**)(p + 8)); uint st = *(uint*)(p + 20), ctl = *(uint*)(p + 24); int pid = *(int*)(p + 44);
                    var o = new Obj("name", name, "title", disp, "state", st < St.Length ? St[st] : "", "pid", pid, "canStop", (ctl & 1) != 0); if (st == 1) o["exit"] = (long)*(uint*)(p + 28); if (Protected(name)) o["sys"] = true;
                    if (config) { var h = OpenServiceW(m, name, 1); if (h != 0) { try { Cfg(h, o, false); } finally { CloseServiceHandle(h); } } }
                    r.Add(o);
                }
            }
            finally { Marshal.FreeHGlobal(b); }
        }
        finally { CloseServiceHandle(m); }
        return r;
    }
    static void Cfg(IntPtr h, Obj o, bool full)
    {
        var b = Marshal.AllocHGlobal(8192);
        try
        {
            if (QueryServiceConfigW(h, (void*)b, 8192, out _))
            {
                byte* p = (byte*)b; uint st = *(uint*)(p + 4); o["start"] = st < Ty.Length ? Ty[st] : ""; o["path"] = N.Str(*(IntPtr*)(p + 16)); o["account"] = N.Str(*(IntPtr*)(p + 48));
                int d; if (st == 2 && QueryServiceConfig2W(h, 3, &d, 4, out _) && d != 0) o["start"] = "delayed"; if (st == 2) { var tb = stackalloc byte[4096]; if (QueryServiceConfig2W(h, 8, tb, 4096, out int tn) ? *(uint*)tb > 0 : tn > 4096) o["trig"] = true; }   // 필요할 때만 켜지는 서비스
                if (full) { var dep = new List<object>(); char* q = *(char**)(p + 40); while (q != null && *q != 0) { var s = new string(q); if (!s.StartsWith('+')) dep.Add(s); q += s.Length + 1; } o["needs"] = dep; }
            }
            if (QueryServiceConfig2W(h, 1, (void*)b, 8192, out _)) { var d = N.Str(*(IntPtr*)b); o["desc"] = d; }
        }
        finally { Marshal.FreeHGlobal(b); }
    }
    public static Obj Detail(string name) => With(name, 1 | 4 | 8, h =>
    {
        var o = List(false).FirstOrDefault(x => x.Str("name").Equals(name, StringComparison.OrdinalIgnoreCase)) ?? new Obj("name", name); Cfg(h, o, true);
        o["usedBy"] = Dependents(h, 3).Select(x => (object)x).ToList(); o["why"] = WhyNot(name, "stop"); return o;
    });
    static List<string> Dependents(IntPtr h, uint state)
    {
        var r = new List<string>(); EnumDependentServicesW(h, state, null, 0, out int need, out _); if (need == 0) return r; var b = Marshal.AllocHGlobal(need);
        try { if (EnumDependentServicesW(h, state, (void*)b, need, out _, out int c)) for (int i = 0; i < c; i++) r.Add(new string(*(char**)((byte*)b + i * 48))); } finally { Marshal.FreeHGlobal(b); } return r;
    }
    public static List<object> ByPid(int pid) { try { return pid <= 4 ? new() : List(false).Where(x => x.Int("pid") == pid).Select(x => (object)x.Str("name")).ToList(); } catch { return new(); } }

    static uint State(IntPtr h) { var b = stackalloc byte[36]; return QueryServiceStatusEx(h, 0, b, 36, out _) ? *(uint*)(b + 4) : 0; }
    static void WaitFor(IntPtr h, uint want, int ms = 30000) { for (int t = 0; t < ms; t += 200) { if (State(h) == want) return; Thread.Sleep(200); } throw new Fail("timeout", L.S("서비스가 30초 안에 응답하지 않았습니다.", "The service did not respond in 30 seconds.")); }

    /// <summary>start · stop · restart. 이 서비스에 기대는 것이 돌고 있으면 deps=true 일 때만 함께</summary>
    public static object Control(string name, string act, bool deps)
    {
        var why = WhyNot(name, act); if (why != null) throw new Fail("protected", why);
        return With(name, 4 | 8 | 0x10 | 0x20, h =>
        {
            var again = new List<string>(); var left = new List<object>(); void Back() { foreach (var d in Enumerable.Reverse(again)) try { Control(d, "start", false); } catch (Exception ex) { left.Add(d); Log.Write($"service {d} not started again: {ex.Message}"); } again.Clear(); }
            try
            {
            if (act is "stop" or "restart" && State(h) != 1)
            {
                var dep = Dependents(h, 1);
                if (dep.Count > 0 && !deps) throw new Fail("deps", L.S("이 서비스를 쓰는 다른 서비스도 함께 멈춥니다: ", "These services will stop too: ") + string.Join(", ", dep)) { Extra = new Obj("deps", dep) };
                foreach (var d in dep) { if (WhyNot(d, "stop") is { } w) throw new Fail("protected", w); Control(d, "stop", true); again.Add(d); }
                var st = stackalloc byte[28]; if (!ControlService(h, 1, st)) { int e = Marshal.GetLastWin32Error(); if (e != 1062) throw N.Err(e); } WaitFor(h, 1);
            }
            if (act is "start" or "restart" && State(h) != 4)
            {
                if (!StartServiceW(h, 0, 0)) { int e = Marshal.GetLastWin32Error(); if (e != 1056) throw N.Err(e); } WaitFor(h, 4);
                if (act == "restart") Back();
            }
            }
            // 다시 시작하다 그만두면 먼저 멈춘 다른 서비스가 꺼진 채 남음: 도로 켜 놓고 까닭을 알림
            catch when (act == "restart" && again.Count > 0) { try { if (State(h) == 1) { StartServiceW(h, 0, 0); WaitFor(h, 4); } } catch { } Back(); throw; }
            uint now = State(h); var res = new Obj("state", now < St.Length ? St[now] : ""); if (left.Count > 0) res["left"] = left; return res;
        });
    }
    public static object StartType(string name, string type)
    {
        uint v = type switch { "auto" or "delayed" => 2, "manual" => 3, "disabled" => 4, _ => throw new Fail("args", "type") };
        if (WhyNot(name, type) is { } w) throw new Fail("protected", w); if (Protected(name)) throw new Fail("protected", L.S("이 서비스의 시작 유형은 바꿀 수 없게 막아 두었습니다.", "The startup type of this service is locked."));
        return With(name, 1 | 2, h =>
        {
            if (!ChangeServiceConfigW(h, 0xFFFFFFFF, v, 0xFFFFFFFF, null, null, 0, null, null, null, null)) throw N.Err();
            if (v == 2) { int d = type == "delayed" ? 1 : 0; ChangeServiceConfig2W(h, 3, &d); } return new Obj("ok", true);
        });
    }
}
