// 이벤트 기록 · Windows 업데이트 · 설치한 프로그램 · 전원
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace RackUp.Win;

public static unsafe class WEvents
{
    [DllImport("wevtapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr EvtQuery(IntPtr s, string path, string q, uint fl);
    [DllImport("wevtapi.dll", SetLastError = true)] static extern bool EvtNext(IntPtr q, int n, IntPtr* ev, int to, int fl, out int got);
    [DllImport("wevtapi.dll", SetLastError = true)] static extern bool EvtRender(IntPtr c, IntPtr ev, int fl, int size, void* b, out int used, out int props);
    [DllImport("wevtapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr EvtOpenPublisherMetadata(IntPtr s, string p, string f, int loc, int fl);
    [DllImport("wevtapi.dll", SetLastError = true)] static extern bool EvtFormatMessage(IntPtr m, IntPtr ev, int id, int n, IntPtr v, int fl, int size, char* b, out int used);
    [DllImport("wevtapi.dll")] static extern bool EvtClose(IntPtr h);
    static readonly XNamespace Ns = "http://schemas.microsoft.com/win/2004/08/events/event";
    public static readonly string[] Channels = { "System", "Application", "Setup", "Security", "Microsoft-Windows-WindowsUpdateClient/Operational", "Microsoft-Windows-TaskScheduler/Operational", "Microsoft-Windows-Windows Defender/Operational", "Microsoft-Windows-PowerShell/Operational", "Microsoft-Windows-NetworkProfile/Operational" };

    static string Iso(long t) => DateTimeOffset.FromUnixTimeSeconds(t).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.000Z", System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>두 때 사이의 위험 · 오류 · 경고, 그리고 설치 · 제거(MsiInstaller) · Windows 업데이트 · 새로 만든 서비스</summary>
    public static List<Obj> Between(long from, long to)
    {
        var when = $"TimeCreated[@SystemTime>='{Iso(from)}' and @SystemTime<='{Iso(to)}']"; var r = new List<Obj>();
        foreach (var (ch, pick, what) in new[] { ("System", "(Level=1 or Level=2 or Level=3)", null), ("Application", "(Level=1 or Level=2)", null), ("System", "(Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and (EventID=19 or EventID=20) or Provider[@Name='Service Control Manager'] and EventID=7045)", "install"), ("Application", "Provider[@Name='MsiInstaller'] and (EventID=1033 or EventID=1034)", "install") })
            try { foreach (var x in Ask(ch, $"*[System[{pick} and {when}]]", 80)) { if (what != null) { x["what"] = what; r.RemoveAll(y => y.Long("t") == x.Long("t") && y.Int("id") == x.Int("id") && y.Str("what") == null); } r.Add(x); } } catch (Exception ex) { Log.Write("events " + ch + ": " + ex.Message); }
        return r.OrderBy(x => x.Long("t")).ToList();
    }
    /// <summary>level 1 위험 2 오류 3 경고 4 정보 (0 = 모두), hours = 최근 몇 시간</summary>
    public static List<Obj> Read(string channel, int level, int hours, string source, int max)
    {
        if (!Channels.Contains(channel)) throw new Fail("args", "channel"); max = Math.Clamp(max, 1, 500); var cond = new List<string>();
        if (level is >= 1 and <= 4) cond.Add(level == 4 ? "(Level=4 or Level=0)" : $"Level={level}"); if (hours > 0) cond.Add($"TimeCreated[timediff(@SystemTime) <= {hours * 3600000L}]");
        if (!string.IsNullOrEmpty(source)) { if (source.Contains('\'') || source.Contains('"') || source.Length > 200) throw new Fail("args", "source"); cond.Add($"Provider[@Name='{source}']"); }
        return Ask(channel, cond.Count == 0 ? "*" : "*[System[" + string.Join(" and ", cond) + "]]", max);
    }
    static List<Obj> Ask(string channel, string query, int max)
    {
        var q = EvtQuery(0, channel, query, 0x1 | 0x200); if (q == 0) throw N.Err();
        var r = new List<Obj>(); var pub = new Dictionary<string, IntPtr>(); var b = Marshal.AllocHGlobal(1 << 18); var ev = stackalloc IntPtr[32];
        try
        {
            while (r.Count < max && EvtNext(q, Math.Min(32, max - r.Count), ev, 3000, 0, out int got))
                for (int i = 0; i < got; i++)
                {
                    try
                    {
                        if (!EvtRender(0, ev[i], 1, 1 << 18, (void*)b, out int used, out _)) continue; var x = XElement.Parse(new string((char*)b, 0, Math.Max(0, used / 2 - 1))); var s = x.Element(Ns + "System"); var src = (string)s.Element(Ns + "Provider")?.Attribute("Name") ?? "";
                        if (!pub.TryGetValue(src, out var m)) pub[src] = m = EvtOpenPublisherMetadata(0, src, null, 0, 0); string msg = null;
                        if (m != 0 && EvtFormatMessage(m, ev[i], 0, 0, 0, 1, 1 << 16, (char*)b, out int len) && len > 1) msg = new string((char*)b, 0, len - 1);
                        msg ??= string.Join(" · ", x.Descendants(Ns + "Data").Select(d => d.Value).Where(v => v.Length > 0).Take(8)); int lv = (int?)s.Element(Ns + "Level") ?? 4; DateTime.TryParse((string)s.Element(Ns + "TimeCreated")?.Attribute("SystemTime"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var t);
                        r.Add(new Obj("t", U.Unix(t), "level", lv == 0 ? 4 : lv, "source", src.StartsWith("Microsoft-Windows-") ? src[18..] : src, "provider", src, "id", (int?)s.Element(Ns + "EventID") ?? 0, "msg", U.Cut(msg.Trim(), 4000)));
                    }
                    catch { } finally { EvtClose(ev[i]); }
                }
        }
        finally { foreach (var m in pub.Values) if (m != 0) EvtClose(m); EvtClose(q); Marshal.FreeHGlobal(b); }
        return r;
    }
}

public static class WUpdate
{
    static (long at, Obj o) _c;
    /// <summary>업데이트 상태 · 기록 (Windows Update COM 을 고정 스크립트로 읽기만)</summary>
    public static Obj State(bool fresh)
    {
        if (!fresh && _c.o != null && U.Now - _c.at < 900) return _c.o;
        var o = Json.ParseObj(U.Ps("""
            $s = New-Object -ComObject Microsoft.Update.Session
            $q = $s.CreateUpdateSearcher(); $q.Online = ($env:MN_ONLINE -eq '1')
            $hist = @(); $n = $q.GetTotalHistoryCount(); if ($n -gt 0) { $hist = @($q.QueryHistory(0, [Math]::Min($n, 80)) | Where-Object { $_.Title } | ForEach-Object { [ordered]@{ title = [string]$_.Title; t = [long](($_.Date - [datetime]'1970-01-01').TotalSeconds); result = [int]$_.ResultCode; op = [int]$_.Operation; code = [int]$_.HResult } }) }
            $pend = @(); $err = ''
            try { $r = $q.Search("IsInstalled=0 and IsHidden=0"); $pend = @($r.Updates | ForEach-Object { [ordered]@{ title = [string]$_.Title; size = [long]$_.MaxDownloadSize; kb = (@($_.KBArticleIDs) -join ','); down = [bool]$_.IsDownloaded; reboot = [int]$_.InstallationBehavior.RebootBehavior; type = [int]$_.Type } }) } catch { $err = $_.Exception.Message }
            $au = (New-Object -ComObject Microsoft.Update.AutoUpdate).Results
            [ordered]@{ history = $hist; pending = $pend; error = $err; checked = $(if ($au.LastSearchSuccessDate) { [long](($au.LastSearchSuccessDate - [datetime]'1970-01-01').TotalSeconds) } else { 0 }); installed = $(if ($au.LastInstallationSuccessDate) { [long](($au.LastInstallationSuccessDate - [datetime]'1970-01-01').TotalSeconds) } else { 0 }) } | ConvertTo-Json -Depth 4 -Compress
            """, fresh ? 180000 : 60000, ("MN_ONLINE", fresh ? "1" : "0")).Trim());
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")) o["reboot"] = k != null;
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings")) o["pausedUntil"] = k?.GetValue("PauseUpdatesExpiryTime") as string;
        _c = (U.Now, o); return o;
    }
    /// <summary>찾아 둔 업데이트 받기 · 설치 시작 (Windows 자체 업데이트 도구에 맡김)</summary>
    public static object Install() { if (!N.IsAdmin) throw new NeedAdmin(); foreach (var a in new[] { "StartScan", "StartDownload", "StartInstall" }) { U.Run(U.Sys32("UsoClient.exe"), new[] { a }, 30000); Thread.Sleep(300); } _c = default; return new Obj("ok", true); }
}

public static class WApps
{
    static readonly (RegistryHive h, RegistryView v, string id)[] Src = { (RegistryHive.LocalMachine, RegistryView.Registry64, "lm64"), (RegistryHive.LocalMachine, RegistryView.Registry32, "lm32"), (RegistryHive.CurrentUser, RegistryView.Default, "cu") };
    const string K = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    public static List<Obj> List()
    {
        var r = new List<Obj>(); var seen = new HashSet<string>();
        foreach (var (h, v, id) in Src)
        {
            using var b = RegistryKey.OpenBaseKey(h, v); using var k = b.OpenSubKey(K); if (k == null) continue;
            foreach (var s in k.GetSubKeyNames())
            {
                using var a = k.OpenSubKey(s); var name = (a?.GetValue("DisplayName") as string)?.Trim(); if (string.IsNullOrEmpty(name) || Convert.ToInt32(a.GetValue("SystemComponent") ?? 0) == 1 || a.GetValue("ParentKeyName") != null) continue;
                var ver = a.GetValue("DisplayVersion") as string ?? ""; if (!seen.Add(id[..2] + name + ver)) continue; var un = a.GetValue("UninstallString") as string ?? ""; var q = a.GetValue("QuietUninstallString") as string ?? ""; bool msi = Convert.ToInt32(a.GetValue("WindowsInstaller") ?? 0) == 1 && Guid.TryParse(s, out _);
                r.Add(new Obj("id", id + "|" + s, "name", name, "version", ver, "company", a.GetValue("Publisher") as string ?? "", "date", a.GetValue("InstallDate") as string ?? "", "size", Convert.ToInt64(a.GetValue("EstimatedSize") ?? 0) * 1024, "where", a.GetValue("InstallLocation") as string ?? "", "can", msi || un.Length > 0, "quiet", msi || q.Length > 0, "all", id != "cu"));
            }
        }
        return r.OrderBy(o => o.Str("name"), StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    /// <summary>제거. quiet = 창 없이(가능한 것만), 아니면 PC 화면에 그 프로그램의 제거 창이 뜸</summary>
    public static object Uninstall(string id, bool quiet)
    {
        var p = (id ?? "").Split('|', 2); var src = Src.FirstOrDefault(x => x.id == p[0]); if (src.id == null || p.Length < 2 || p[1].Contains('\\')) throw new Fail("args", "id");
        // 사용자 영역에 적힌 제거 명령은 누구나 바꿀 수 있으므로 관리자 권한으로 실행하지 않음
        if (src.id == "cu" && Helper.InHelper) throw new Fail("forbidden", "per-user uninstall in helper");
        using var b = RegistryKey.OpenBaseKey(src.h, src.v); using var a = b.OpenSubKey(K + "\\" + p[1]) ?? throw new Fail("gone", L.S("이미 제거했습니다.", "Already removed.")); if (((a.GetValue("DisplayName") as string) ?? "").StartsWith("RackUp")) throw new Fail("protected", L.S("RackUp 은 PC 에서 직접 제거하세요.", "Remove RackUp on the PC itself."));
        bool msi = Convert.ToInt32(a.GetValue("WindowsInstaller") ?? 0) == 1 && Guid.TryParse(p[1], out _); if (quiet && src.id != "cu" && !N.IsAdmin) throw new NeedAdmin();
        if (msi) { var g = p[1]; if (!quiet) { using var x = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(U.Sys32("msiexec.exe"), "/x " + g) { UseShellExecute = true }); return new Obj("shown", true); } var (c, o) = U.Run(U.Sys32("msiexec.exe"), new[] { "/x", g, "/qn", "/norestart" }, 900000); if (c is not (0 or 3010 or 1641)) throw new Fail("run", "msiexec " + c); return new Obj("ok", true, "reboot", c == 3010); }
        var cmd = Environment.ExpandEnvironmentVariables((quiet ? a.GetValue("QuietUninstallString") : a.GetValue("UninstallString")) as string ?? ""); if (cmd.Length == 0) throw new Fail("args", L.S("창 없이 제거하는 방법이 없는 프로그램입니다.", "This program has no silent uninstall."));
        var exe = WStartup.ExePart(cmd); var rest = cmd.Trim().StartsWith('"') ? cmd.Trim()[(exe.Length + 2)..] : cmd.Trim()[Math.Min(cmd.Trim().Length, exe.Length)..];
        using var pr = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, rest.Trim()) { UseShellExecute = !quiet, CreateNoWindow = quiet }); if (!quiet) return new Obj("shown", true); if (!pr.WaitForExit(900000)) throw new Fail("timeout", L.S("제거가 아직 끝나지 않았습니다.", "The uninstaller is still running.")); return new Obj("ok", true, "code", pr.ExitCode);
    }
}

public static unsafe class WPower
{
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool InitiateSystemShutdownExW(string m, string msg, uint to, bool force, bool reboot, uint why);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool AbortSystemShutdownW(string m);
    [DllImport("powrprof.dll", SetLastError = true)] static extern bool SetSuspendState(bool hib, bool force, bool noWake);
    [DllImport("user32.dll", SetLastError = true)] static extern bool LockWorkStation();
    [DllImport("user32.dll", SetLastError = true)] static extern bool ExitWindowsEx(uint f, uint r);
    /// <summary>끄기 · 다시 시작은 Windows 의 예약을 써서 PC 화면에도 안내가 나옴</summary>
    public static void Shutdown(bool reboot, int secs, bool force, string msg) { N.Privilege("SeShutdownPrivilege"); if (!InitiateSystemShutdownExW(null, msg, (uint)secs, force, reboot, 0x80000000 | 0x40000)) throw N.Err(); }
    public static bool Abort() { N.Privilege("SeShutdownPrivilege"); return AbortSystemShutdownW(null) || Marshal.GetLastWin32Error() == 1116; }   // 1116 = 이미 누가 취소함
    public static void Now(string act)
    {
        switch (act)
        {
            case "sleep": case "hibernate": N.Privilege("SeShutdownPrivilege"); if (!SetSuspendState(act == "hibernate", false, false)) throw N.Err(); break;
            case "lock": if (!LockWorkStation()) throw N.Err(); break; case "signout": if (!ExitWindowsEx(0, 0x80000000 | 0x40000)) throw N.Err(); break;
        }
    }
}
