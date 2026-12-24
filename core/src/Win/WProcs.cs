// 프로세스 (Windows): 목록 · 자세히 · 끝내기 · 우선순위 · 코어 · 효율 모드 · 잠시 멈춤 · 새로 실행
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace RackUp.Win;

public static unsafe class WProcs
{
    sealed class Info { public string User = "", Path = "", Desc = "", Company = ""; }
    static readonly Dictionary<(int, long), Info> _info = new(); static readonly Dictionary<string, (string d, string c)> _ver = new(StringComparer.OrdinalIgnoreCase);
    static Dictionary<int, (long cpu, long io, long start)> _prev = new(); static long _prevAt; static readonly object Lk = new();

    /// <summary>모든 프로세스 (NtQuerySystemInformation 한 번 → 가볍다). cpu 는 PC 전체 기준 %</summary>
    public static List<Obj> List(Dictionary<int, (double pct, long mem)> gpu = null)
    {
        lock (Lk)
        {
            int size = 1 << 20; IntPtr buf; int ret;
            while (true) { buf = Marshal.AllocHGlobal(size); int st = N.NtQuerySystemInformation(5, (void*)buf, size, out ret); if (st == 0) break; Marshal.FreeHGlobal(buf); if ((uint)st != 0xC0000004 || size > 1 << 28) throw new Fail("win", "process list"); size = Math.Max(size * 2, ret + 65536); }
            var r = new List<Obj>(400); var cur = new Dictionary<int, (long, long, long)>(400); long now = Stopwatch.GetTimestamp(); double dt = _prevAt == 0 ? 0 : (now - _prevAt) / (double)Stopwatch.Frequency; int cores = Environment.ProcessorCount;
            try
            {
                byte* p = (byte*)buf; var alive = new HashSet<(int, long)>();
                while (true)
                {
                    uint next = *(uint*)p, thr = *(uint*)(p + 4); long wsp = *(long*)(p + 8);   // WorkingSetPrivateSize
                    long start = *(long*)(p + 0x20), user = *(long*)(p + 0x28), kern = *(long*)(p + 0x30); ushort nl = *(ushort*)(p + 0x38); char* np = *(char**)(p + 0x40);
                    int pid = (int)*(long*)(p + 0x50), ppid = (int)*(long*)(p + 0x58); uint hnd = *(uint*)(p + 0x60), ses = *(uint*)(p + 0x64);
                    long ws = *(long*)(p + 0x90), pf = *(long*)(p + 0xB8), io = *(long*)(p + 0xE8) + *(long*)(p + 0xF0);
                    string name = pid == 0 ? "Idle" : np != null && nl > 0 ? new string(np, 0, nl / 2) : pid == 4 ? "System" : "?";
                    long cpu = user + kern; double pct = 0, iops = 0;
                    if (dt > 0.1 && _prev.TryGetValue(pid, out var o) && o.start == start) { pct = 100.0 * (cpu - o.cpu) / (dt * 1e7 * cores); iops = (io - o.io) / dt; }
                    cur[pid] = (cpu, io, start);
                    if (pid != 0)
                    {
                        var key = (pid, start); alive.Add(key); if (!_info.TryGetValue(key, out var inf)) _info[key] = inf = Fill(pid);
                        var ob = new Obj("pid", pid, "ppid", ppid, "name", name, "cpu", Math.Round(Math.Clamp(pct, 0, 100), 1), "mem", wsp > 0 ? wsp : ws, "ws", ws, "commit", pf, "io", Math.Round(Math.Max(0, iops)), "threads", thr, "handles", hnd, "session", ses,
                            "user", inf.User, "start", start > 0 ? (start - 116444736000000000L) / 10000000 : 0, "time", cpu / 10000000, "path", inf.Path, "desc", inf.Desc, "company", inf.Company, "pri", *(int*)(p + 0x48));
                        if (gpu != null && gpu.TryGetValue(pid, out var g)) { ob["gpu"] = Math.Round(g.pct, 1); ob["vram"] = g.mem; }
                        if (thr > 0 && next != 0 && 0x100 + thr * 0x50 <= next && pid > 4) { bool all = true; for (uint k = 0; k < thr && all; k++) { var q = p + 0x100 + k * 0x50; all = *(uint*)(q + 0x44) == 5 && *(uint*)(q + 0x48) == 5; } if (all) ob["paused"] = true; } if (_held.TryGetValue(pid, out var hd)) { if (hd.start != start || pct > 0.5 && Environment.TickCount64 - hd.at > 15000) _held.Remove(pid); else ob["paused"] = true; }   // 모든 스레드가 멈춰 있음
                        if (Protected(name, pid)) ob["sys"] = true;
                        r.Add(ob);
                    }
                    if (next == 0) break; p += next;
                }
                foreach (var k in _info.Keys.Where(k => !alive.Contains(k)).ToList()) _info.Remove(k);
            }
            finally { Marshal.FreeHGlobal(buf); }
            if (dt > 0.1 || _prevAt == 0) { _prev = cur; _prevAt = now; }
            return r;
        }
    }
    /// <summary>마지막으로 읽은 합계: CPU(100ns) · 읽고 쓴 양</summary>
    public static Dictionary<int, (long cpu, long io, long start)> Totals { get { lock (Lk) return _prev; } }
    /// <summary>RackUp 이 멈춘 것. PC 가 아주 바쁘면 느린 스레드는 한참 뒤에야 멈춘 것으로 보이므로, 두 번 멈추지 않게 적어 둠</summary>
    static readonly Dictionary<int, (long start, long at)> _held = new();
    public static void Held(int pid, bool on) { lock (Lk) { if (!on) _held.Remove(pid); else if (_prev.TryGetValue(pid, out var p)) _held[pid] = (p.start, Environment.TickCount64); } }
    static Info Fill(int pid)
    {
        var i = new Info(); var h = N.OpenProcess(N.QUERY, false, pid); if (h == 0) return i;
        try
        {
            var b = stackalloc char[1024]; int n = 1024; if (N.QueryFullProcessImageNameW(h, 0, b, ref n)) i.Path = new string(b, 0, n);
            if (N.OpenProcessToken(h, 8, out var t)) { try { var tb = stackalloc byte[256]; if (N.GetTokenInformation(t, 1, tb, 256, out _)) i.User = N.SidName(*(IntPtr*)tb); } finally { N.CloseHandle(t); } }
        }
        finally { N.CloseHandle(h); }
        if (i.Path.Length > 0)
        {
            if (!_ver.TryGetValue(i.Path, out var v)) { try { var f = FileVersionInfo.GetVersionInfo(i.Path); v = (f.FileDescription?.Trim() ?? "", f.CompanyName?.Trim() ?? ""); } catch { v = ("", ""); } _ver[i.Path] = v; }
            i.Desc = v.d; i.Company = v.c;
        }
        return i;
    }

    // ── 보호: 끄면 Windows 가 멈추는 것 ──
    static readonly HashSet<string> Core = new(StringComparer.OrdinalIgnoreCase) { "System", "Registry", "Secure System", "Memory Compression", "smss.exe", "csrss.exe", "wininit.exe", "winlogon.exe", "services.exe", "lsass.exe", "lsaiso.exe", "svchost.exe", "fontdrvhost.exe", "dwm.exe", "sihost.exe", "LogonUI.exe", "MsMpEng.exe", "NisSrv.exe", "SecurityHealthService.exe" };
    public static bool Protected(string name, int pid) => pid <= 4 || Core.Contains(name);
    /// <summary>끄거나 멈추면 안 되는 프로세스면 이유</summary>
    public static string WhyNot(int pid, IEnumerable<string> extra)
    {
        if (pid == Environment.ProcessId || Helper.IsOurs(pid)) return L.S("RackUp 자신입니다.", "This is RackUp itself.");
        if (pid <= 4) return L.S("Windows 핵심입니다.", "This is the Windows core.");
        var name = NameOf(pid);
        if (Core.Contains(name)) return L.S($"{name} 은(는) 끄면 Windows 가 멈추거나 로그아웃됩니다.", $"Ending {name} would crash or sign out Windows.");
        if (extra != null && extra.Contains(name, StringComparer.OrdinalIgnoreCase)) return L.S($"{name} 은(는) 보호 목록에 있습니다.", $"{name} is on your protected list.");
        var h = N.OpenProcess(N.QUERY, false, pid); if (h != 0) try { if (N.IsProcessCritical(h, out var c) && c) return L.S("Windows 가 '중요'로 표시한 프로세스입니다.", "Windows marks this process as critical."); } finally { N.CloseHandle(h); }
        return null;
    }
    public static string NameOf(int pid) { var p = N.ImagePath(pid); if (p.Length > 0) return Path.GetFileName(p); try { using var x = Process.GetProcessById(pid); return x.ProcessName; } catch { throw new Fail("gone", L.S("이미 끝난 프로세스입니다.", "The process has already ended.")); } }
    static IntPtr Open(int pid, uint acc) { var h = N.OpenProcess(acc, false, pid); if (h == 0) { int e = Marshal.GetLastWin32Error(); throw e == 87 ? new Fail("gone", L.S("이미 끝난 프로세스입니다.", "The process has already ended.")) : N.Err(e); } return h; }
    static void Guard(int pid, IEnumerable<string> extra) { var w = WhyNot(pid, extra); if (w != null) throw new Fail("protected", w); }
    /// <summary>화면에서 고른 그 프로세스가 맞는지 (번호가 다시 쓰였을 수 있음)</summary>
    static void Same(int pid, long start) { if (start <= 0) return; try { using var x = Process.GetProcessById(pid); if (Math.Abs(U.Unix(x.StartTime) - start) > 1) throw new Fail("gone", L.S("그 프로세스는 이미 끝났고 번호를 다른 것이 쓰고 있습니다.", "That process ended; its number is used by another one.")); } catch (Fail) { throw; } catch { } }

    public static void Check(int pid, long start, IEnumerable<string> extra) { Guard(pid, extra); Same(pid, start); }
    public static string PriName(uint c) => Pri.FirstOrDefault(x => x.v == c).k ?? (c == 0x100 ? "realtime" : "");
    public static object Kill(int pid, long start, bool tree, IEnumerable<string> extra)
    {
        Guard(pid, extra); Same(pid, start); var ids = new List<int> { pid };
        if (tree)
        {
            var all = List(); for (int i = 0; i < ids.Count; i++) { long ps = all.FirstOrDefault(x => x.Int("pid") == ids[i])?.Long("start") ?? 0; ids.AddRange(all.Where(x => x.Int("ppid") == ids[i] && x.Long("start") >= ps && !ids.Contains(x.Int("pid"))).Select(x => x.Int("pid"))); }
            foreach (var c in ids.Skip(1)) Guard(c, extra);
        }
        int n = 0; Exception last = null;
        foreach (var id in Enumerable.Reverse(ids)) { try { var h = Open(id, N.TERM); try { if (!N.TerminateProcess(h, 1)) throw N.Err(); n++; } finally { N.CloseHandle(h); } } catch (Fail f) when (f.Code == "gone") { } catch (Exception ex) { last = ex; } }
        if (last != null && n < ids.Count) throw last; return new Obj("killed", n);
    }
    static readonly (string k, uint v)[] Pri = { ("idle", 0x40), ("below", 0x4000), ("normal", 0x20), ("above", 0x8000), ("high", 0x80) };
    public static object Priority(int pid, string level, IEnumerable<string> extra, long start = 0)
    {
        Check(pid, start, extra); var v = Pri.FirstOrDefault(x => x.k == level).v; if (v == 0) throw new Fail("args", "level");
        var h = Open(pid, N.SETINFO | N.QUERY); try { if (!N.SetPriorityClass(h, v)) throw N.Err(); } finally { N.CloseHandle(h); } return new Obj("ok", true);
    }
    public static object Affinity(int pid, ulong mask, IEnumerable<string> extra, long start = 0)
    {
        Check(pid, start, extra); var h = Open(pid, N.SETINFO | N.QUERY);
        try { N.GetProcessAffinityMask(h, out _, out var sys); mask &= (ulong)sys; if (mask == 0) throw new Fail("args", L.S("코어를 하나 이상 고르세요.", "Pick at least one core.")); if (!N.SetProcessAffinityMask(h, (UIntPtr)mask)) throw N.Err(); } finally { N.CloseHandle(h); } return new Obj("ok", true);
    }
    /// <summary>효율 모드 (EcoQoS + 낮은 우선순위, 작업 관리자와 같음)</summary>
    public static object Eco(int pid, bool on, IEnumerable<string> extra, long start = 0)
    {
        Check(pid, start, extra); var h = Open(pid, N.SETINFO | N.QUERY);
        try { var s = stackalloc uint[3]; s[0] = 1; s[1] = on ? 1u : 0; s[2] = on ? 1u : 0; if (!N.SetProcessInformation(h, 4, s, 12)) throw N.Err(); N.SetPriorityClass(h, on ? 0x40u : 0x20u); } finally { N.CloseHandle(h); } return new Obj("ok", true);
    }
    public static object Suspend(int pid, bool on, IEnumerable<string> extra, long start = 0)
    {
        if (on) Guard(pid, extra); Same(pid, start); var h = Open(pid, N.SUSPEND); try { int st = on ? N.NtSuspendProcess(h) : N.NtResumeProcess(h); if (st != 0) throw new Fail("win", "NTSTATUS 0x" + st.ToString("X8")); } finally { N.CloseHandle(h); } return new Obj("ok", true);
    }
    public static object Start(string file, string args, string dir)
    {
        var si = new ProcessStartInfo(file, args ?? "") { UseShellExecute = true, WorkingDirectory = string.IsNullOrEmpty(dir) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : dir };
        try { using var p = Process.Start(si); return new Obj("pid", p?.Id ?? 0); } catch (System.ComponentModel.Win32Exception ex) { throw new Fail("win", ex.Message); }
    }

    public static Obj Detail(int pid)
    {
        var li = List().FirstOrDefault(x => x.Int("pid") == pid) ?? throw new Fail("gone", L.S("이미 끝난 프로세스입니다.", "The process has already ended."));
        var o = new Obj(); foreach (var kv in li) o[kv.Key] = kv.Value;
        var h = N.OpenProcess(N.QUERY, false, pid);
        if (h != 0) try
        {
            uint pc = N.GetPriorityClass(h); o["priority"] = Pri.FirstOrDefault(x => x.v == pc).k ?? (pc == 0x100 ? "realtime" : "");
            if (N.GetProcessAffinityMask(h, out var pm, out var sm)) { o["affinity"] = ((ulong)pm).ToString("X"); o["cores"] = ((ulong)sm).ToString("X"); }
            var s = stackalloc uint[3]; s[0] = 1; if (N.GetProcessInformation(h, 4, s, 12)) o["eco"] = (s[2] & 1) != 0;
            int need; N.NtQueryInformationProcess(h, 60, null, 0, out need); if (need > 0 && need < 1 << 20) { var b = Marshal.AllocHGlobal(need); try { if (N.NtQueryInformationProcess(h, 60, (void*)b, need, out _) == 0) { int l = *(ushort*)b; o["cmd"] = new string(*(char**)(b + 8), 0, l / 2); } } finally { Marshal.FreeHGlobal(b); } }
            if (N.IsProcessCritical(h, out var cr)) o["critical"] = cr;
        }
        finally { N.CloseHandle(h); }
        o["services"] = WServices.ByPid(pid); o["ports"] = WNet.Conns().Where(c => c.Int("pid") == pid).Take(200).ToList(); o["why"] = WhyNot(pid, null);
        try { using var p = Process.GetProcessById(pid); o["modules"] = p.Modules.Cast<ProcessModule>().Take(400).Select(m => (object)m.FileName).ToList(); } catch { }
        try { if (li.Str("path", "").Length > 0) o["version"] = FileVersionInfo.GetVersionInfo(li.Str("path")).FileVersion; } catch { }
        return o;
    }
    /// <summary>메모리 반납 (작업 집합 비우기)</summary>
    [DllImport("psapi.dll", SetLastError = true)] static extern bool EmptyWorkingSet(IntPtr h);
    public static int TrimMine() { int n = 0; foreach (var p in List()) { int id = p.Int("pid"); if (id <= 4) continue; var h = N.OpenProcess(N.QUERY | N.SETQUOTA, false, id); if (h == 0) continue; if (EmptyWorkingSet(h)) n++; N.CloseHandle(h); } return n; }
}
