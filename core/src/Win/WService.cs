// Windows 서비스 두 개 (사용자가 켤 때만 설치, UAC 한 번):
//   RackUp       : 웹 · 인증. 권한이 거의 없는 LocalService 로 돈다 (네트워크를 받는 쪽)
//   RackUpHelper : LocalSystem. 네트워크를 받지 않고, RackUp 서비스의 파이프로 온 고정된 일만 한다
// 실행 파일은 관리자만 바꿀 수 있는 Program Files 에 따로 복사한다 (사용자 폴더의 파일을 SYSTEM 이 실행하지 않게).
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RackUp.Win;

public static unsafe class WService
{
    public const string HostName = "RackUp", HelpName = "RackUpHelper";
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool StartServiceCtrlDispatcherW(IntPtr* t);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr RegisterServiceCtrlHandlerExW(string n, delegate* unmanaged<uint, uint, IntPtr, IntPtr, uint> f, IntPtr c);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetServiceStatus(IntPtr h, uint* s);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManagerW(string m, string d, uint a);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenServiceW(IntPtr h, string n, uint a);
    [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h); [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceStatusEx(IntPtr s, int l, uint* b, int n, int* need);
    /// <summary>돌고 있는 서비스의 프로세스 번호 (없으면 -1). 파이프 이름을 가로챈 프로그램과 구별</summary>
    public static int Pid(string n) { var m = OpenSCManagerW(null, null, 1); if (m == 0) return -1; var s = OpenServiceW(m, n, 4); int r = -1; if (s != 0) { var b = stackalloc uint[9]; int need; if (QueryServiceStatusEx(s, 0, b, 36, &need) && b[7] != 0) r = (int)b[7]; CloseServiceHandle(s); } CloseServiceHandle(m); return r; }

    static IntPtr _h; static string _name; static Action<CancellationToken> _run; static readonly CancellationTokenSource Stop = new();
    static void Status(uint state, uint wait = 0) { var s = stackalloc uint[7]; s[0] = 0x10; s[1] = state; s[2] = state == 4 ? 5u : 0; s[3] = 0; s[4] = 0; s[5] = 0; s[6] = wait; SetServiceStatus(_h, s); }
    /// <summary>PC 가 꺼지는 중 (서비스 관리자가 알려 줌)</summary>
    public static Action Ending;
    [UnmanagedCallersOnly] static uint Ctl(uint c, uint t, IntPtr d, IntPtr x) { if (c == 5) try { Ending?.Invoke(); } catch { } if (c is 1 or 5) { Status(3, 10000); Stop.Cancel(); } return 0; }
    [UnmanagedCallersOnly] static void MainProc(uint n, IntPtr a)
    {
        _h = RegisterServiceCtrlHandlerExW(_name, &Ctl, 0); Status(2, 10000);
        try { var t = new Thread(() => { try { _run(Stop.Token); } catch (Exception ex) { Log.Write("service: " + ex); } Stop.Cancel(); }); t.Start(); Status(4); Stop.Token.WaitHandle.WaitOne(); t.Join(9000); } catch (Exception ex) { Log.Write("service: " + ex.Message); }
        Status(1);
    }
    /// <summary>서비스 관리자가 켰을 때의 시작점</summary>
    public static int Run(string name, Action<CancellationToken> run)
    {
        _name = name; _run = run; var n = Marshal.StringToHGlobalUni(name); var t = stackalloc IntPtr[4]; t[0] = n; t[1] = (IntPtr)(delegate* unmanaged<uint, IntPtr, void>)&MainProc; t[2] = 0; t[3] = 0; return StartServiceCtrlDispatcherW(t) ? 0 : Marshal.GetLastWin32Error();
    }

    public static bool Installed(string n = HostName) { var m = OpenSCManagerW(null, null, 1); if (m == 0) return false; var s = OpenServiceW(m, n, 4); bool r = s != 0; if (r) CloseServiceHandle(s); CloseServiceHandle(m); return r; }
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NAMU.LABS", "RackUp Service");
    public static string ExePath => Path.Combine(Dir, "rackup-service.exe");
    /// <summary>설정도 Program Files 안에 둠: ProgramData 는 아무 사용자나 폴더를 먼저 만들어 둘 수 있어, 서비스가 심어 둔 설정을 읽게 될 수 있음</summary>
    public static string Data => Path.Combine(Dir, "data");
    public static string InstalledVersion() { try { return File.Exists(ExePath) ? FileVersionInfo.GetVersionInfo(ExePath).FileVersion ?? "" : ""; } catch { return ""; } }
    static void Sc(params string[] a) { var (c, o) = U.Run(U.Sys32("sc.exe"), a, 60000); if (c is not (0 or 1060 or 1062 or 1072 or 1056)) throw new Fail("run", "sc " + a[0] + ": " + U.Clean(o, 200)); }
    static void Icacls(params string[] a) { var (c, o) = U.Run(U.Sys32("icacls.exe"), a, 60000); if (c != 0) throw new Fail("run", "icacls: " + U.Clean(o, 200)); }

    /// <summary>설치 (관리자). cfg · secrets = 지금 설정을 그대로 옮김, owner = 켠 사용자의 SID</summary>
    public static object Install(string cfg, Obj secrets, string owner)
    {
        if (!N.IsAdmin) throw new NeedAdmin(); if (!System.Text.RegularExpressions.Regex.IsMatch(owner ?? "", @"^S-1-(5-21|12-1)(-\d+)+$")) throw new Fail("args", "owner"); Uninstall(false);
        NoLink(Path.GetDirectoryName(Dir)); NoLink(Dir); Directory.CreateDirectory(Dir); File.Copy(App.Exe, ExePath, true);
        var add = Path.Combine(Dir, Path.GetFileName(NowSpec.ExtraFile)); if (File.Exists(NowSpec.ExtraFile)) File.Copy(NowSpec.ExtraFile, add, true); else if (File.Exists(add)) File.Delete(add);
        // 데이터 폴더: SYSTEM · 관리자 · 이 서비스만
        Directory.CreateDirectory(Data); Icacls(Data, "/inheritance:r", "/grant:r", "*S-1-5-18:(OI)(CI)F", "*S-1-5-32-544:(OI)(CI)F", "*" + PipeNet.ServiceSid(HostName) + ":(OI)(CI)M");
        var c = Json.ParseObj(cfg); var ui = c.Sub("ui") ?? new Obj(); ui["ownerSid"] = owner; c["ui"] = ui; App.WriteAtomic(Path.Combine(Data, "config.json"), Json.Write(c, true));
        bool was = App.AsService; App.AsService = true; try { App.WriteAtomic(Path.Combine(Data, "secrets.json"), Json.Write(Reseal(secrets), true)); if (secrets.Str("certPfx") is { Length: > 0 } pfx) App.WriteAtomic(Path.Combine(Data, "cert.bin"), Vault.Seal(Convert.FromBase64String(pfx))); } finally { App.AsService = was; }
        Sc("create", HelpName, "binPath=", $"\"{ExePath}\" svc-helper", "start=", "auto", "obj=", "LocalSystem", "DisplayName=", "RackUp 권한 도우미"); Sc("description", HelpName, "RackUp 이 맡긴 고정된 관리 작업만 합니다. 네트워크를 받지 않습니다."); Sc("failure", HelpName, "reset=", "86400", "actions=", "restart/5000/restart/30000//");
        Sc("create", HostName, "binPath=", $"\"{ExePath}\" svc-host", "start=", "auto", "obj=", @"NT AUTHORITY\LocalService", "depend=", HelpName + "/Tcpip", "DisplayName=", "RackUp"); Sc("description", HostName, "이 PC 를 웹 페이지와 앱으로 관리합니다. 로그인하기 전에도 연결됩니다."); Sc("sidtype", HostName, "unrestricted"); Sc("privs", HostName, "SeChangeNotifyPrivilege/SeCreateGlobalPrivilege/SeImpersonatePrivilege"); Sc("failure", HostName, "reset=", "86400", "actions=", "restart/5000/restart/30000//");
        Sc("start", HelpName); Sc("start", HostName); return new Obj("ok", true);
    }
    static void NoLink(string d) { if (Directory.Exists(d) && File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint)) throw new Fail("run", d); }
    /// <summary>사용자 키로 잠긴 비밀을 PC 키로 다시 잠그기 (푼 값은 파이프로만 옴)</summary>
    static Obj Reseal(Obj s) { foreach (var a in s.List("accounts")?.OfType<Obj>() ?? []) if (a.Str("plainSeed") is { } p) { a["seed"] = p.Length > 0 ? Vault.Seal(p) : ""; a.Remove("plainSeed"); } if (s.Str("plainP2p") is { } q) { s["p2p"] = q.Length > 0 ? Vault.Seal(q) : ""; s.Remove("plainP2p"); } var o = new Obj(); foreach (var kv in s) if (kv.Key != "certPfx") o[kv.Key] = kv.Value; return o; }
    public static object Uninstall(bool data)
    {
        if (!N.IsAdmin) throw new NeedAdmin(); foreach (var n in new[] { HostName, HelpName }) if (Installed(n)) { Sc("stop", n); for (int i = 0; i < 40; i++) { if (U.Run(U.Sys32("sc.exe"), new[] { "query", n }).output.Contains("STOPPED")) break; Thread.Sleep(250); } Sc("delete", n); }
        for (int i = 0; i < 20; i++) try { if (File.Exists(ExePath)) File.Delete(ExePath); break; } catch { Thread.Sleep(300); } if (data) try { Directory.Delete(Data, true); } catch { } try { if (Directory.Exists(Dir) && !Directory.EnumerateFileSystemEntries(Dir).Any()) Directory.Delete(Dir); } catch { } return new Obj("ok", true);
    }
}
