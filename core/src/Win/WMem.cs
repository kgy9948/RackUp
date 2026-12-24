// 메모리 (Windows): 비우기 · 앱마다의 상한과 우선순위 · 페이지 파일 · 앞 창과 쉬는 시간 · 되돌릴 수 있는 시스템 설정.
//  MemNow 1.6.0 (커밋 ed37630) 의 Mem.cs · Procs.cs · Extras.cs · Labs2.cs 에서 옮겨 와 RackUp 에 맞게 고침.
//  시험(127.0.0.1 로 묶음)에서는 진짜 메모리를 절대 건드리지 않음: RACKUP_TEST_MEM 폴더 안의 프로그램만 다루고, 시스템 명령은 그 폴더의 cmds.log 에 적기만 함.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace RackUp.Win;

public static unsafe class WMem
{
    static readonly string Only = Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" ? Path.GetFullPath(Environment.GetEnvironmentVariable("RACKUP_TEST_MEM") ?? App.DataDir) : null;
    public static bool Fake => Only != null; public static bool CanAdmin => N.IsAdmin || Only != null && File.Exists(Path.Combine(Only, "admin"));
    /// <summary>시험: 그 폴더의 json 을 진짜 대신 씀</summary>
    public static Obj FakeOf(string n) { if (Only == null) return null; try { var p = Path.Combine(Only, n + ".json"); return File.Exists(p) ? Json.ParseObj(File.ReadAllText(p)) : null; } catch { return null; } }
    public static bool Mine(int pid) => Only == null || N.ImagePath(pid).StartsWith(Only + "\\", StringComparison.OrdinalIgnoreCase); static void Note(string s) { try { lock (Lk) File.AppendAllText(Path.Combine(Only, "cmds.log"), s + "\n"); } catch { } }
    static readonly object Lk = new();

    // ── 시스템 명령 (관리자) ──
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetSystemFileCacheSize(IntPtr min, IntPtr max, int flags);
    [StructLayout(LayoutKind.Sequential)] struct COMBINE { public IntPtr h; public UIntPtr pages; public uint flags; }
    static void Cmd(int c) { if (Only != null) { Note("cmd " + c); return; } int x = c; int st = N.NtSetSystemInformation(80, &x, 4); if (st != 0) throw new Fail("win", "NTSTATUS 0x" + st.ToString("X8")); }
    public static readonly string[] Kinds = { "apps", "ws", "modified", "cache", "low", "standby", "combine" };
    /// <summary>apps 쉬는 앱의 메모리 줄이기(뺀 앱 · 앞의 앱은 두고) · ws 모든 작업 집합 · modified 바뀐 것 쓰기 · cache 파일 캐시 · low 덜 쓰는 캐시만 · standby 캐시 전부 · combine 같은 내용 합치기.
    /// 비운 양은 '쓸 수 있는 메모리'의 앞뒤 차이만 말함 (줄었으면 0)</summary>
    public static Obj Clean(List<string> what, List<string> skip, List<int> keep, long min)
    {
        what = Kinds.Where(what.Contains).ToList(); if (what.Count == 0) throw new Fail("args", L.S("비울 것을 고르세요.", "Pick what to free.")); if (what.Any(x => x != "apps") && !CanAdmin) throw new NeedAdmin(); if (App.Split && !Helper.InHelper) throw new NeedAdmin();
        if (N.IsAdmin && Only == null) foreach (var p in new[] { "SeProfileSingleProcessPrivilege", "SeIncreaseQuotaPrivilege", "SeDebugPrivilege" }) N.Privilege(p);
        long before = WDisks.Avail(); var done = new List<object>(); int n = 0; bool out_ = skip.Count > 0 || keep.Count > 0; void Trim(bool all) { foreach (var p in WProcs.List()) { int id = p.Int("pid"); if (id <= 4 || id == Environment.ProcessId || keep.Contains(id) || Skipped(p.Str("name"), skip) || !all && (p.Int("session") == 0 || p.Long("ws") < min || p.Bool("sys"))) continue; if (TrimOne(id)) n++; } }
        foreach (var k in what) { switch (k) { case "apps": if (!what.Contains("ws")) Trim(false); else continue; break; case "ws": if (out_ || Only != null) Trim(true); else Cmd(2); break; case "modified": Cmd(3); break; case "cache": if (Only != null) Note("cache"); else if (!SetSystemFileCacheSize(-1, -1, 0)) continue; break; case "low": if (what.Contains("standby")) continue; Cmd(5); break; case "standby": Cmd(4); break; case "combine": if (Only != null) { Note("combine"); break; } var c = new COMBINE(); if (N.NtSetSystemInformation(130, &c, sizeof(COMBINE)) != 0) continue; break; } done.Add(k); }
        Thread.Sleep(250); long after = WDisks.Avail(); return new Obj("freed", Math.Max(0, after - before), "before", before, "after", after, "done", done, "count", n);
    }
    public static bool Skipped(string name, List<string> skip) { if (skip.Count == 0) return false; var b = Bare(name); return skip.Any(x => Bare(x).Equals(b, StringComparison.OrdinalIgnoreCase)); }
    public static string Bare(string n) => (n ?? "").EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n ?? "";

    // ── 프로그램 하나 ──
    [DllImport("psapi.dll", SetLastError = true)] static extern bool EmptyWorkingSet(IntPtr h); [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessWorkingSetSizeEx(IntPtr h, IntPtr min, IntPtr max, int flags);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateJobObjectW(IntPtr sa, IntPtr name); [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int cls, void* p, int len); [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr p);
    static bool With(int pid, uint acc, Func<IntPtr, bool> f) { if (!Mine(pid)) return false; var h = N.OpenProcess(acc, false, pid); if (h == 0) return false; try { return f(h); } finally { N.CloseHandle(h); } }
    public static bool TrimOne(int pid) => With(pid, N.QUERY | N.SETQUOTA, EmptyWorkingSet);
    /// <summary>메모리 우선순위 1(먼저 밀려남) ~ 5(보통)</summary>
    public static bool Pri(int pid, uint p) => With(pid, N.SETINFO, h => { uint v = p; return N.SetProcessInformation(h, 0, &v, 4); });
    public static int PriOf(int pid) { int r = 0; With(pid, N.QUERY, h => { uint v = 0; if (N.GetProcessInformation(h, 0, &v, 4)) r = (int)v; return true; }); return r; }
    /// <summary>부드러운 상한: 넘는 만큼 디스크 쪽으로 밀어냄. 앱은 계속 돎. mb 0 = 풀기</summary>
    public static bool Soft(int pid, long mb) => With(pid, N.QUERY | N.SETQUOTA, h => mb > 0 ? SetProcessWorkingSetSizeEx(h, (IntPtr)Math.Min(mb << 18, 64L << 20), (IntPtr)(mb << 20), 0x6) : SetProcessWorkingSetSizeEx(h, (IntPtr)(1 << 20), (IntPtr)(64 << 20), 0xA));
    static readonly Dictionary<(int, long), IntPtr> _jobs = new();
    /// <summary>강한 상한: 넘으면 그 앱의 메모리 요청이 실패함 (앱이 스스로 꺼질 수 있음). mb 0 = 풀기</summary>
    public static bool Hard(int pid, long start, long mb)
    {
        lock (_jobs)
        {
            var b = stackalloc byte[144]; new Span<byte>(b, 144).Clear(); *(uint*)(b + 16) = mb > 0 ? 0x100u : 0; *(long*)(b + 112) = mb << 20; if (_jobs.TryGetValue((pid, start), out var j)) { bool k = SetInformationJobObject(j, 9, b, 144); return k; } if (mb <= 0) return true;
            j = CreateJobObjectW(0, 0); if (j == 0) return false; var bp = (IntPtr)b; bool ok = With(pid, N.SETQUOTA | N.TERM, h => SetInformationJobObject(j, 9, (void*)bp, 144) && AssignProcessToJobObject(j, h)); if (ok) _jobs[(pid, start)] = j; else N.CloseHandle(j); return ok;
        }
    }
    public static void Free() { lock (_jobs) { foreach (var k in _jobs.Keys.ToList()) { Hard(k.Item1, k.Item2, 0); N.CloseHandle(_jobs[k]); } _jobs.Clear(); } }
    public static void Forget(HashSet<(int, long)> alive) { lock (_jobs) foreach (var k in _jobs.Keys.Where(k => !alive.Contains(k)).ToList()) { N.CloseHandle(_jobs[k]); _jobs.Remove(k); } }
    /// <summary>한 프로그램에 하나씩: trim 줄이기 · low · normal 우선순위 · soft · hard 상한</summary>
    public static bool One(int pid, long start, string act, long mb, IEnumerable<string> extra)
    {
        if (act != "trim" && act != "normal" && WProcs.WhyNot(pid, extra) is { } w) throw new Fail("protected", w); if (App.Split && !Helper.InHelper) throw new NeedAdmin(); if (start > 0) try { using var p = Process.GetProcessById(pid); if (Math.Abs(U.Unix(p.StartTime) - start) > 1) throw new Fail("gone", L.S("그 프로세스는 이미 끝났습니다.", "That process has ended.")); } catch (ArgumentException) { throw new Fail("gone", L.S("그 프로세스는 이미 끝났습니다.", "That process has ended.")); } catch (Exception ex) when (ex is not Fail) { }
        bool ok = act switch { "trim" => TrimOne(pid), "low" => Pri(pid, 1), "normal" => Pri(pid, 5), "soft" => Soft(pid, mb), "hard" => Hard(pid, start, mb), _ => throw new Fail("args", "act") }; if (!ok && !N.IsAdmin && Only == null) throw new NeedAdmin(); return ok;
    }

    // ── 자세한 상태 ──
    /// <summary>페이지 파일마다 크기 · 쓰는 양 · 가장 많이 쓴 양</summary>
    public static List<object> PageFiles()
    {
        var r = new List<object>(); int size = 4096; for (int t = 0; t < 5; t++)
        {
            var b = Marshal.AllocHGlobal(size); try
            {
                int st = N.NtQuerySystemInformation(18, (void*)b, size, out int need); if ((uint)st == 0xC0000004) { size = Math.Max(size * 2, need + 256); continue; } if (st != 0 || need == 0) return r; byte* p = (byte*)b; long pg = Environment.SystemPageSize;
                for (int g = 0; g < 32; g++) { uint next = *(uint*)p; int len = *(ushort*)(p + 16); var np = *(char**)(p + 24); var path = np != null && len > 0 ? new string(np, 0, len / 2).Replace(@"\??\", "") : ""; r.Add(new Obj("path", path, "size", *(uint*)(p + 4) * pg, "used", *(uint*)(p + 8) * pg, "peak", *(uint*)(p + 12) * pg)); if (next == 0) break; p += next; } return r;
            }
            finally { Marshal.FreeHGlobal(b); }
        }
        return r;
    }

    // ── 지금 쓰는 모습 (로그인한 사용자의 화면에서만 알 수 있음) ──
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid); [DllImport("user32.dll")] static extern IntPtr GetShellWindow(); [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; } [StructLayout(LayoutKind.Sequential)] struct MI { public int cb; public RECT m, w; public uint f; } [StructLayout(LayoutKind.Sequential)] struct LII { public uint cb, t; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r); [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f); [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr m, ref MI i); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, char* s, int n); [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LII i);
    delegate bool EnumProc(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c); [DllImport("user32.dll")] static extern int GetWindowTextLengthW(IntPtr h);
    /// <summary>fg 앞의 프로그램 · full 화면을 꽉 채운 프로그램(게임) · idle 입력이 없던 초 · min 창이 모두 최소화된 프로그램</summary>
    public static Obj Look()
    {
        if (FakeOf("look") is { } fk) return fk; if (Only != null) return new Obj("fg", 0, "full", 0, "idle", 0, "min", new List<object>());
        var f = GetForegroundWindow(); int fg = 0, full = 0; if (f != 0) { GetWindowThreadProcessId(f, out fg); if (f != GetShellWindow() && f != GetDesktopWindow()) { var c = stackalloc char[64]; int n = GetClassNameW(f, c, 64); var cls = new string(c, 0, Math.Max(0, n)); if (cls is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow") && GetWindowRect(f, out var r)) { var mi = new MI { cb = sizeof(MI) }; if (GetMonitorInfoW(MonitorFromWindow(f, 2), ref mi) && r.L <= mi.m.L && r.T <= mi.m.T && r.R >= mi.m.R && r.B >= mi.m.B) full = fg; } } }
        var li = new LII { cb = 8 }; double idle = GetLastInputInfo(ref li) ? unchecked((uint)Environment.TickCount - li.t) / 1000.0 : 0; var all = new Dictionary<int, bool>(); EnumWindows((h, _) => { if (!IsWindowVisible(h) || GetWindow(h, 4) != 0 || GetWindowTextLengthW(h) == 0) return true; GetWindowThreadProcessId(h, out var pid); all[pid] = IsIconic(h) && all.GetValueOrDefault(pid, true); return true; }, 0);
        return new Obj("fg", fg, "full", full, "idle", Math.Round(idle), "min", all.Where(x => x.Value).Select(x => (object)x.Key).ToList(), "win", all.Keys.Select(x => (object)x).ToList());
    }

    // ── 되돌릴 수 있는 Windows 설정 세 가지 (값은 여기 적힌 것만. 원래 값은 바꾸기 전에 받아 두고, 끄면 그대로 되돌림) ──
    public sealed record Val(bool Machine, string Key, string Name, int V); public sealed record Tune(string Id, bool Reboot, Val[] Vals) { public bool Machine => Vals.Any(v => v.Machine); }
    public static readonly Tune[] Tunes =
    {
        new("kernelram", true, new[] { new Val(true, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "DisablePagingExecutive", 1) }),
        new("edgeboost", false, new[] { new Val(true, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0), new Val(true, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0) }),
        new("bgapps", false, new[] { new Val(false, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1), new Val(false, @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0) }),
    };
    static readonly string Root = Only == null ? null : @"Software\RackUpTest\" + U.Sha(Only)[..12];
    static RegistryKey Base(Val v) => RegistryKey.OpenBaseKey(Root != null || !v.Machine ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, RegistryView.Registry64); static string KeyOf(Val v) => Root != null ? Root + "\\" + (v.Machine ? "HKLM\\" : "HKCU\\") + v.Key : v.Key;
    static string Read(Val v) { using var b = Base(v); using var k = b.OpenSubKey(KeyOf(v)); if (k == null) return "nokey"; if (!k.GetValueNames().Contains(v.Name, StringComparer.OrdinalIgnoreCase)) return "absent"; return k.GetValueKind(v.Name) == RegistryValueKind.DWord ? "dword:" + Convert.ToInt32(k.GetValue(v.Name)) : "other"; }
    public static Obj TuneState(Tune t) { try { var l = t.Vals.Select(Read).ToList(); return new Obj("id", t.Id, "on", t.Vals.Select((v, i) => l[i] == "dword:" + v.V).All(x => x), "now", string.Join("|", l)); } catch { return new Obj("id", t.Id, "on", false, "now", "?"); } }
    /// <summary>켜기: back 이 비면 지금 값을 돌려주고 바꿈. 끄기: back 의 값으로 되돌림 (모양이 맞는 것만 받음)</summary>
    public static Obj TuneSet(string id, bool on, string back)
    {
        var t = Tunes.FirstOrDefault(x => x.Id == id) ?? throw new Fail("args", "id"); if (t.Machine && !CanAdmin) throw new NeedAdmin(); var cur = t.Vals.Select(Read).ToArray();
        if (on)
        {
            if (cur.Contains("other")) throw new Fail("args", L.S("이미 다른 모양의 값이 들어 있어 건드리지 않았습니다.", "A value of another kind is already there, so nothing was changed.")); foreach (var v in t.Vals) { using var b = Base(v); using var k = b.CreateSubKey(KeyOf(v), true); k.SetValue(v.Name, v.V, RegistryValueKind.DWord); }
            if (!TuneState(t).Bool("on")) { Restore(t, cur); throw new Fail("win", L.S("값을 썼지만 확인되지 않아 되돌렸습니다.", "The value was written but not confirmed, so it was put back.")); } return new Obj("back", string.Join("|", cur), "reboot", t.Reboot);
        }
        var o = (back ?? "").Split('|'); if (o.Length != t.Vals.Length || !o.All(x => x is "nokey" or "absent" || x.StartsWith("dword:") && int.TryParse(x[6..], out _))) throw new Fail("args", L.S("원래 값의 기록이 없어 되돌릴 수 없습니다.", "There is no record of the original value.")); Restore(t, o); return new Obj("ok", true, "reboot", t.Reboot);
    }
    static void Restore(Tune t, string[] o)
    {
        for (int i = 0; i < o.Length; i++) { var v = t.Vals[i]; using var b = Base(v); using var k = b.OpenSubKey(KeyOf(v), true); if (k == null) continue; if (o[i].StartsWith("dword:")) k.SetValue(v.Name, int.Parse(o[i][6..]), RegistryValueKind.DWord); else k.DeleteValue(v.Name, false); }
        for (int i = 0; i < o.Length; i++) if (o[i] == "nokey") { var v = t.Vals[i]; using var b = Base(v); bool empty; using (var k = b.OpenSubKey(KeyOf(v))) empty = k is { ValueCount: 0, SubKeyCount: 0 }; if (empty) b.DeleteSubKey(KeyOf(v), false); }
    }
}
