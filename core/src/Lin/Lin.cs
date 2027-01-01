// Linux 구현: /proc · /sys · systemd · 배포판 도구. 결과의 모양은 Windows 와 같다
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace RackUp.Lin;

static class S
{
    public static string Read(string p) { try { return File.ReadAllText(p).Trim(); } catch { return ""; } }
    public static long Num(string p) => long.TryParse(Read(p), out var v) ? v : -1;
    public static bool Has(string exe) => Which(exe) != null;
    public static string Which(string exe) => new[] { "/usr/bin/", "/bin/", "/usr/sbin/", "/sbin/", "/usr/local/bin/" }.Select(d => d + exe).FirstOrDefault(File.Exists);
    public static string Run(string exe, params string[] a) => RunT(exe, 20000, a);
    public static string RunT(string exe, int ms, params string[] a) { var f = Which(exe) ?? throw new Fail("unsupported", L.S($"{exe} 이(가) 설치되어 있지 않습니다.", $"{exe} is not installed.")); var (c, o) = U.Run(f, a, ms); if (c != 0) { if (!Win.N.IsAdmin && Regex.IsMatch(o, "[Pp]ermission denied|[Aa]ccess denied|authentication required|must be root|are you root|[Oo]peration not permitted|Interactive authentication")) throw new NeedAdmin(); throw new Fail("run", U.Clean(o, 250) is { Length: > 0 } m ? m : exe + " " + c); } return o; }
    public static string Try(string exe, params string[] a) { try { var f = Which(exe); return f == null ? "" : U.Run(f, a, 8000).output; } catch { return ""; } }
    public static void Root() { if (!Win.N.IsAdmin) throw new NeedAdmin(); }
    public static Dictionary<string, string> Kv(string text, char sep) { var d = new Dictionary<string, string>(); foreach (var l in text.Split('\n')) { int i = l.IndexOf(sep); if (i > 0) d[l[..i].Trim()] = l[(i + 1)..].Trim().Trim('"'); } return d; }
    [DllImport("libc", SetLastError = true)] public static extern int kill(int pid, int sig);
    [DllImport("libc", SetLastError = true)] public static extern int setpriority(int which, int who, int prio);
    [DllImport("libc", SetLastError = true)] public static extern int sched_setaffinity(int pid, IntPtr size, ref ulong mask);
    [DllImport("libc", SetLastError = true)] public static extern int sched_getaffinity(int pid, IntPtr size, ref ulong mask);
    public static Exception Err() { int e = Marshal.GetLastWin32Error(); return e switch { 1 or 13 => new NeedAdmin(), 3 => new Fail("gone", L.S("이미 끝난 프로세스입니다.", "The process has already ended.")), _ => new Fail("os", "errno " + e) }; }
}

public sealed class LStats : IStats
{
    long[][] _c; readonly Dictionary<string, (long r, long w, long b)> _d = new(); readonly Dictionary<string, (long rx, long tx)> _n = new(); long _at; readonly Win.Nvml _nv = Win.Nvml.Open(); static readonly string CpuT = FindTemp("coretemp", "k10temp", "zenpower", "cpu_thermal"), GpuT = FindTemp("amdgpu");
    static string FindTemp(params string[] names) { try { foreach (var h in Directory.GetDirectories("/sys/class/hwmon")) if (names.Contains(S.Read(h + "/name"))) { var f = h + "/temp1_input"; if (File.Exists(f)) return f; } if (names.Contains("coretemp")) foreach (var z in Directory.GetDirectories("/sys/class/thermal", "thermal_zone*")) if (S.Read(z + "/type") is "x86_pkg_temp" or "cpu-thermal" or "soc_thermal") return z + "/temp"; } catch { } return null; }
    /// <summary>보드 · 저장 장치 · 무선 등 이 컴퓨터가 알려 주는 온도 모두 (이름은 드라이버가 붙인 그대로)</summary>
    static readonly (string name, string file)[] Temps = Dirs("/sys/class/hwmon", "*").SelectMany(h => { var n = S.Read(h + "/name"); try { return Directory.GetFiles(h, "temp*_input").OrderBy(f => f, StringComparer.Ordinal).Take(n is "coretemp" or "k10temp" ? 1 : 3).Select(f => ((S.Read(f[..^6] + "_label") is { Length: > 0 } l ? n + " · " + l : n), f)).ToArray(); } catch { return []; } }).Take(16).ToArray();
    static bool Phys(string d) => !Regex.IsMatch(d, @"^(loop|ram|zram|dm-|sr|md|fd)") && (Regex.IsMatch(d, @"^(nvme\d+n\d+|mmcblk\d+)$") || Regex.IsMatch(d, @"^(sd|vd|hd|xvd)[a-z]+$"));
    public Obj Sample()
    {
        long now = Environment.TickCount64; double dt = _at == 0 ? 1 : Math.Max(0.05, (now - _at) / 1000.0); _at = now; var ls = File.ReadLines("/proc/stat").TakeWhile(l => l.StartsWith("cpu")).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(long.Parse).ToArray()).ToArray(); var per = new List<object>(); double all = 0;
        for (int i = 0; i < ls.Length; i++) { double p = 0; if (_c != null && i < _c.Length) { long t = ls[i].Sum() - _c[i].Sum(), idle = ls[i][3] + ls[i][4] - _c[i][3] - _c[i][4]; p = t > 0 ? Math.Clamp(100.0 * (t - idle) / t, 0, 100) : 0; } if (i == 0) all = p; else per.Add(Math.Round(p, 1)); } _c = ls;
        var mhz = S.Num("/sys/devices/system/cpu/cpu0/cpufreq/scaling_cur_freq"); var cpu = new Obj("pct", Math.Round(all, 1), "cores", per, "mhz", mhz > 0 ? mhz / 1000 : LSys.CpuMhz()); if (CpuT != null && S.Num(CpuT) is > 0 and var ct) cpu["temp"] = ct / 1000;
        var m = S.Kv(S.Read("/proc/meminfo"), ':'); long K(string k) => m.TryGetValue(k, out var v) && long.TryParse(v.Split(' ')[0], out var n) ? n * 1024 : 0; long tot = K("MemTotal"), av = K("MemAvailable"); var mem = new Obj("total", tot, "used", tot - av, "avail", av, "pct", Math.Round(100.0 * (tot - av) / Math.Max(1, tot), 1), "commit", K("Committed_AS"), "commitMax", K("CommitLimit"), "cache", K("Cached") + K("Buffers"), "swap", K("SwapTotal") - K("SwapFree"), "swapMax", K("SwapTotal"));
        var disks = new List<object>(); double r0 = 0, w0 = 0; foreach (var l in File.ReadLines("/proc/diskstats")) { var f = l.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (f.Length < 13 || !Phys(f[2])) continue; long r = long.Parse(f[5]) * 512, w = long.Parse(f[9]) * 512, b = long.Parse(f[12]); if (_d.TryGetValue(f[2], out var o)) { double a = (r - o.r) / dt, c = (w - o.w) / dt; r0 += a; w0 += c; disks.Add(new Obj("id", f[2], "vols", "", "read", Math.Round(a), "write", Math.Round(c), "busy", Math.Round(Math.Clamp((b - o.b) / dt / 10, 0, 100), 1))); } _d[f[2]] = (r, w, b); }
        var nets = new List<object>(); double rx = 0, tx = 0; var defs = LNet.DefaultIfs(); foreach (var l in File.ReadLines("/proc/net/dev").Skip(2)) { int i = l.IndexOf(':'); var n = l[..i].Trim(); if (n == "lo") continue; var f = l[(i + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries); long r = long.Parse(f[0]), t = long.Parse(f[8]); if (_n.TryGetValue(n, out var o)) { double a = Math.Max(0, (r - o.rx) / dt), c = Math.Max(0, (t - o.tx) / dt); bool mn = defs.Contains(n); if (mn) { rx += a; tx += c; } nets.Add(new Obj("name", n, "rx", Math.Round(a), "tx", Math.Round(c), "main", mn, "speed", Math.Max(0, S.Num($"/sys/class/net/{n}/speed")) * 1000000)); } _n[n] = (r, t); }
        var gpu = new List<object>(); if (_nv?.Read() is { } nv) { var o = new Obj("name", "NVIDIA GPU", "pct", 0.0); foreach (var kv in nv) o[kv.Key] = kv.Value; gpu.Add(o); } else foreach (var d in Dirs("/sys/class/drm", "card?")) if (S.Num(d + "/device/gpu_busy_percent") is >= 0 and var gp) { var o = new Obj("name", "AMD GPU", "pct", (double)gp, "memUsed", Math.Max(0, S.Num(d + "/device/mem_info_vram_used")), "memTotal", Math.Max(0, S.Num(d + "/device/mem_info_vram_total"))); if (GpuT != null && S.Num(GpuT) is > 0 and var gt) o["temp"] = gt / 1000; gpu.Add(o); } else if (S.Read(d + "/device/vendor") == "0x8086") gpu.Add(new Obj("name", "Intel GPU", "mhz", Math.Max(0, S.Num(d + "/gt_act_freq_mhz")))); /* 쓰는 비율은 root 만 볼 수 있어 적지 않음 (모르는 것을 0 으로 보이지 않게) */
        int np = 0; foreach (var d in Directory.EnumerateDirectories("/proc")) if (char.IsAsciiDigit(d[6])) np++; var up = double.TryParse(S.Read("/proc/uptime").Split(' ')[0], CultureInfo.InvariantCulture, out var u) ? u : 0;
        var res = new Obj("t", U.Now, "cpu", cpu, "mem", mem, "gpu", gpu, "disk", new Obj("read", Math.Round(r0), "write", Math.Round(w0), "list", disks), "net", new Obj("rx", Math.Round(rx), "tx", Math.Round(tx), "list", nets), "procs", np, "threads", int.TryParse(S.Read("/proc/loadavg").Split(' ').ElementAtOrDefault(3)?.Split('/').LastOrDefault(), out var th) ? th : 0, "load", S.Read("/proc/loadavg").Split(' ').Take(3).Select(x => (object)x).ToList(), "uptime", (long)up);
        if (Temps.Length > 0) res["temps"] = Temps.Select(t => new Obj("name", t.name, "c", Math.Round(S.Num(t.file) / 1000.0, 1))).Where(o => o.Num("c") > 0).ToList(); foreach (var b in Dirs("/sys/class/power_supply", "BAT*")) { res["battery"] = new Obj("pct", S.Num(b + "/capacity"), "ac", S.Read(b + "/status") != "Discharging", "left", -1); break; } return res;
    }
    public static string[] Dirs(string d, string p) { try { return Directory.GetDirectories(d, p); } catch { return []; } }
    public void Dispose() { }
}

public static class LSys
{
    static string CpuInfo(string k) { foreach (var l in File.ReadLines("/proc/cpuinfo")) if (l.StartsWith(k)) return l[(l.IndexOf(':') + 1)..].Trim(); return ""; }
    public static long CpuMhz() => double.TryParse(CpuInfo("cpu MHz"), CultureInfo.InvariantCulture, out var v) ? (long)v : 0;
    public static Obj Info()
    {
        var os = S.Kv(S.Read("/etc/os-release"), '='); string D(string f) => S.Read("/sys/class/dmi/id/" + f); var name = Regex.Replace(CpuInfo("model name") is { Length: > 0 } c ? c : S.Read("/proc/device-tree/model").Trim('\0'), @"\s+", " "); int cores = 0; try { cores = File.ReadLines("/proc/cpuinfo").Where(l => l.StartsWith("cpu cores")).Select(l => int.Parse(l.Split(':')[1])).FirstOrDefault(); } catch { }
        var gpus = new List<object>(); foreach (Match m in Regex.Matches(S.Try("lspci"), @"(?:VGA compatible|3D|Display) controller: (.+)")) gpus.Add(new Obj("name", Regex.Replace(m.Groups[1].Value, @" \(rev .*\)$", ""), "vram", 0));
        return new Obj("os", os.GetValueOrDefault("PRETTY_NAME", "Linux"), "osId", os.GetValueOrDefault("ID", "linux"), "ver", os.GetValueOrDefault("VERSION_ID", ""), "build", "", "kernel", "Linux " + S.Read("/proc/sys/kernel/osrelease"), "arch", RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(), "host", Environment.MachineName, "user", Environment.UserName, "boot", LPower.Boot(), "cpu", name, "cores", cores > 0 ? cores : Environment.ProcessorCount, "threads", Environment.ProcessorCount, "mhz", CpuMhz(), "gpus", gpus, "displays", new List<object>(), "modules", new List<object>(), "slots", 0, "maker", D("sys_vendor"), "model", D("product_name"), "board", (D("board_vendor") + " " + D("board_name")).Trim(), "bios", (D("bios_version") + " " + D("bios_date")).Trim(), "installed", 0, "theme", "dark", "accent", "");
    }
    public static List<Obj> Devices() => S.Try("lspci", "-k").Split('\n').Aggregate(new List<Obj>(), (l, s) => { if (s.Length > 0 && !char.IsWhiteSpace(s[0])) { var m = Regex.Match(s, @"^\S+ ([^:]+): (.+)$"); if (m.Success) l.Add(new Obj("name", m.Groups[2].Value, "class", m.Groups[1].Value, "maker", "", "problem", 0)); } else if (l.Count > 0 && s.Contains("Kernel driver in use:")) l[^1]["driver"] = s[(s.IndexOf(':') + 1)..].Trim(); return l; });
    /// <summary>이 컴퓨터 앞의 사람이 손을 뗀 지 몇 초 (데스크톱이 logind 에 알려 준 값). 앞에 로그인한 사람이 없으면 아주 큰 값, 알 수 없으면 null</summary>
    public static long? Idle()
    {
        var l = S.Try("loginctl", "list-sessions", "--no-legend").Split('\n').Select(x => x.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()).Where(x => x != null && Regex.IsMatch(x, @"^\w{1,20}$")).ToList(); if (!S.Has("loginctl") || !Directory.Exists("/run/systemd/sessions")) return null; long best = long.MaxValue / 4;
        foreach (var id in l.Take(20)) { var k = S.Kv(S.Try("loginctl", "show-session", id, "-p", "Class", "-p", "Type", "-p", "Remote", "-p", "IdleHint", "-p", "IdleSinceHint", "-p", "Active", "-p", "State"), '='); if (k.GetValueOrDefault("Class") != "user" || k.GetValueOrDefault("Remote") == "yes" || k.GetValueOrDefault("State") == "closing") continue; if (k.GetValueOrDefault("IdleHint") != "yes") { if (k.GetValueOrDefault("Type") is "x11" or "wayland" or "mir") return 0; continue; } if (long.TryParse(k.GetValueOrDefault("IdleSinceHint"), out var us) && us > 0) best = Math.Min(best, Math.Max(0, U.Now - us / 1000000)); } return best;
    }
    public static void Power(string a) => S.Run(a == "lock" ? "loginctl" : "systemctl", a switch { "shutdown" => "poweroff", "restart" => "reboot", "sleep" => "suspend", "hibernate" => "hibernate", _ => "lock-sessions" });
}

public static class LProcs
{
    static Dictionary<int, (long cpu, long io, long st)> _p = new(); static long _at; static readonly Dictionary<string, string> Users = new(); static readonly long Boot = LPower.Boot(); static readonly object Lk = new(); static readonly long Page = Environment.SystemPageSize;
    static string User(string uid) { if (Users.Count == 0) foreach (var l in File.ReadLines("/etc/passwd")) { var f = l.Split(':'); if (f.Length > 2) Users.TryAdd(f[2], f[0]); } return Users.GetValueOrDefault(uid, uid); }
    public static List<Obj> List()
    {
        lock (Lk)
        {
            var r = new List<Obj>(); long now = Environment.TickCount64; double dt = _at == 0 ? 0 : (now - _at) / 1000.0; var cur = new Dictionary<int, (long, long, long)>(); int n = Environment.ProcessorCount;
            foreach (var d in Directory.EnumerateDirectories("/proc"))
            {
                if (!int.TryParse(d.AsSpan(6), out int pid)) continue;
                try
                {
                    var st = File.ReadAllText(d + "/stat"); int a = st.IndexOf('('), b = st.LastIndexOf(')'); var name = st[(a + 1)..b]; var f = st[(b + 2)..].Split(' '); long cpu = long.Parse(f[11]) + long.Parse(f[12]), start = long.Parse(f[19]); var status = S.Kv(File.ReadAllText(d + "/status"), ':'); long rss = long.TryParse(status.GetValueOrDefault("RssAnon", "0").Split(' ')[0], out var x) ? x * 1024 : 0, ws = long.Parse(f[21]) * Page, io = 0;
                    try { foreach (var l in File.ReadLines(d + "/io")) if (l.StartsWith("read_bytes") || l.StartsWith("write_bytes")) io += long.Parse(l[(l.IndexOf(':') + 2)..]); } catch { } double pct = 0, iops = 0; if (dt > 0.1 && _p.TryGetValue(pid, out var o) && o.st == start) { pct = (cpu - o.cpu) / dt / n; iops = Math.Max(0, (io - o.io) / dt); } cur[pid] = (cpu, io, start); string exe = ""; try { exe = new FileInfo(d + "/exe").LinkTarget ?? ""; } catch { } bool kt = f[1] == "2" || pid == 2;
                    r.Add(new Obj("pid", pid, "ppid", int.Parse(f[1]), "name", name, "cpu", Math.Round(Math.Clamp(pct, 0, 100), 1), "mem", rss, "ws", ws, "commit", rss, "io", Math.Round(iops), "threads", int.Parse(f[17]), "handles", 0, "session", int.Parse(f[3]), "user", User(status.GetValueOrDefault("Uid", "0").Split('\t')[0]), "start", Boot + start / 100, "time", cpu / 100, "path", exe, "desc", "", "company", "", "pri", int.Parse(f[16]), "paused", f[0] is "T", "sys", pid == 1 || kt));
                }
                catch { }
            }
            if (dt > 0.1 || _at == 0) { _p = cur; _at = now; } return r;
        }
    }
    static string Name(int pid) => S.Read($"/proc/{pid}/comm") is { Length: > 0 } c ? c : throw new Fail("gone", L.S("이미 끝난 프로세스입니다.", "The process has already ended.")); static readonly string[] Core = { "systemd", "systemd-journal", "systemd-logind", "dbus-daemon", "dbus-broker", "init" };
    public static string WhyNot(int pid, IEnumerable<string> extra) { if (pid == Environment.ProcessId) return L.S("RackUp 자신입니다.", "This is RackUp itself."); var n = Name(pid); if (pid <= 2 || Core.Contains(n)) return L.S($"{n} 은(는) 끄면 시스템이 멈출 수 있습니다.", $"Ending {n} can halt the system."); return extra?.Contains(n) == true ? L.S("보호 목록에 있습니다.", "On your protected list.") : null; }
    static void Guard(int pid, IEnumerable<string> e) { if (WhyNot(pid, e) is { } w) throw new Fail("protected", w); }
    public static object Kill(int pid, long start, bool tree, bool force, IEnumerable<string> ex) { Guard(pid, ex); var all = List(); if (start > 0 && all.FirstOrDefault(x => x.Int("pid") == pid) is { } me && Math.Abs(me.Long("start") - start) > 2) throw new Fail("gone", L.S("그 프로세스는 이미 끝났습니다.", "That process has ended.")); var ids = new List<int> { pid }; if (tree) for (int i = 0; i < ids.Count; i++) ids.AddRange(all.Where(x => x.Int("ppid") == ids[i]).Select(x => x.Int("pid"))); foreach (var c in ids.Skip(1)) Guard(c, ex); int n = 0; foreach (var i in Enumerable.Reverse(ids)) if (S.kill(i, force ? 9 : 15) == 0) n++; else if (i == pid) throw S.Err(); return new Obj("killed", n); }
    public static object Priority(int pid, string l, IEnumerable<string> ex) { Guard(pid, ex); int v = l switch { "idle" => 19, "below" => 10, "normal" => 0, "above" => -5, "high" => -10, _ => throw new Fail("args", "level") }; if (S.setpriority(0, pid, v) != 0) throw S.Err(); return new Obj("ok", true); }
    public static object Affinity(int pid, ulong m, IEnumerable<string> ex) { Guard(pid, ex); if (m == 0) throw new Fail("args", L.S("코어를 하나 이상 고르세요.", "Pick at least one core.")); if (S.sched_setaffinity(pid, 8, ref m) != 0) throw S.Err(); return new Obj("ok", true); }
    public static object Suspend(int pid, bool on, IEnumerable<string> ex) { Guard(pid, ex); if (S.kill(pid, on ? 19 : 18) != 0) throw S.Err(); return new Obj("ok", true); }
    public static object Start(string file, string args, string dir) { if (Win.N.IsAdmin) throw new Fail("unsupported", L.S("root 로는 새 프로그램을 실행하지 않습니다.", "New programs are not started as root.")); using var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, WorkingDirectory = string.IsNullOrEmpty(dir) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : dir }); return new Obj("pid", p.Id); }
    public static Obj Detail(int pid)
    {
        var o = List().FirstOrDefault(x => x.Int("pid") == pid) ?? throw new Fail("gone", L.S("이미 끝난 프로세스입니다.", "The process has already ended.")); o["cmd"] = S.Read($"/proc/{pid}/cmdline").Replace('\0', ' ').Trim(); int nice = 0; try { nice = int.Parse(File.ReadAllText($"/proc/{pid}/stat").Split(") ")[^1].Split(' ')[16]); } catch { } o["priority"] = nice >= 15 ? "idle" : nice > 3 ? "below" : nice >= -2 ? "normal" : nice > -8 ? "above" : "high"; ulong m = 0; if (S.sched_getaffinity(pid, 8, ref m) > 0) { o["affinity"] = m.ToString("X"); o["cores"] = (Environment.ProcessorCount >= 64 ? ulong.MaxValue : (1UL << Environment.ProcessorCount) - 1).ToString("X"); }
        try { o["handles"] = Directory.GetFiles($"/proc/{pid}/fd").Length; } catch { } o["ports"] = LNet.Conns(false).Where(c => c.Int("pid") == pid).ToList(); o["services"] = Regex.Matches(S.Read($"/proc/{pid}/cgroup"), @"([^/]+)\.service").Select(x => (object)x.Groups[1].Value).Distinct().ToList(); o["why"] = WhyNot(pid, null); try { o["modules"] = File.ReadLines($"/proc/{pid}/maps").Select(l => l.Split(' ')[^1]).Where(x => x.StartsWith('/')).Distinct().Take(300).Select(x => (object)x).ToList(); } catch { } return o;
    }
}

public static class LServices
{
    static readonly string[] Core = { "dbus", "dbus-broker", "systemd-logind", "systemd-journald", "systemd-udevd", "polkit", "rackup", "NetworkManager", "systemd-networkd", "systemd-resolved" };
    const string U_ = "user:"; static string Bare(string n) => n.StartsWith(U_) ? n[U_.Length..] : n; static string[] Sc(string n, params string[] a) => n.StartsWith(U_) ? ["--user", .. a] : a;
    static string Unit(string n) => Regex.IsMatch(n, @"^[A-Za-z0-9:_.\\@-]{1,200}$") ? Bare(n) + ".service" : throw new Fail("args", "name");
    /// <summary>시스템 서비스 + 내 사용자 서비스 (이름 앞에 user:)</summary>
    public static List<Obj> List() { var r = Of(""); if (!Win.N.IsAdmin) try { r.AddRange(Of(U_)); } catch (Fail) { } return r; }
    static List<Obj> Of(string pre)
    {
        var en = new Dictionary<string, string>(); foreach (var l in S.Run("systemctl", Sc(pre, "list-unit-files", "--type=service", "--no-legend", "--no-pager", "--plain")).Split('\n')) { var f = l.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (f.Length > 1) en[f[0]] = f[1]; } var r = new List<Obj>();
        foreach (var l in S.Run("systemctl", Sc(pre, "list-units", "--type=service", "--all", "--no-legend", "--no-pager", "--plain")).Split('\n')) { var f = l.Trim().Split(' ', 5, StringSplitOptions.RemoveEmptyEntries); if (f.Length < 4 || f[1] == "not-found") continue; var n = f[0].EndsWith(".service") ? f[0][..^8] : f[0]; r.Add(new Obj("name", pre + n, "title", (f.Length > 4 ? f[4].Trim() : n) + (pre.Length > 0 ? L.S(" (내 서비스)", " (my service)") : ""), "state", f[2] switch { "active" => f[3] == "exited" ? "done" : "running", "failed" => "failed", "activating" => "starting", "deactivating" => "stopping", _ => "stopped" }, "pid", 0, "canStop", true, "start", Ty(en.GetValueOrDefault(f[0], "")), "desc", "", "account", pre.Length > 0 ? Environment.UserName : "", "sys", pre.Length == 0 && Core.Contains(n))); } return r;
    }
    static string Ty(string s) => s switch { "enabled" or "enabled-runtime" => "auto", "disabled" => "manual", "masked" => "disabled", "static" or "indirect" or "generated" or "alias" => "static", _ => s };
    public static Obj Detail(string n) { var d = S.Kv(S.Run("systemctl", Sc(n, "show", Unit(n), "--no-pager", "-p", "Id,Description,ActiveState,SubState,MainPID,FragmentPath,User,Requires,RequiredBy,UnitFileState,MemoryCurrent,ExecMainStartTimestamp")), '='); List<object> Dep(string k) => d.GetValueOrDefault(k, "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(x => x.EndsWith(".service")).Select(x => (object)x[..^8]).ToList(); return new Obj("name", n, "title", d.GetValueOrDefault("Description"), "desc", d.GetValueOrDefault("Description"), "state", d.GetValueOrDefault("ActiveState") == "active" ? "running" : d.GetValueOrDefault("ActiveState") == "failed" ? "failed" : "stopped", "pid", int.TryParse(d.GetValueOrDefault("MainPID"), out var p) ? p : 0, "path", d.GetValueOrDefault("FragmentPath"), "account", d.GetValueOrDefault("User") is { Length: > 0 } u ? u : n.StartsWith(U_) ? Environment.UserName : "root", "start", Ty(d.GetValueOrDefault("UnitFileState", "")), "needs", Dep("Requires"), "usedBy", Dep("RequiredBy"), "canStop", true, "why", Core.Contains(n) ? L.S("시스템에 꼭 필요한 서비스라 막아 두었습니다.", "The system needs this service, so it is locked.") : null); }
    public static object Control(string n, string act) { if (act != "start" && Core.Contains(n)) throw new Fail("protected", L.S("시스템에 꼭 필요한 서비스라 막아 두었습니다.", "The system needs this service, so it is locked.")); S.RunT("systemctl", 60000, Sc(n, "--no-ask-password", act, Unit(n))); return new Obj("state", Detail(n).Str("state")); }
    public static object StartType(string n, string t) { if (Core.Contains(n)) throw new Fail("protected", L.S("시스템에 꼭 필요한 서비스라 막아 두었습니다.", "The system needs this service, so it is locked.")); if (t != "disabled") S.Run("systemctl", Sc(n, "--no-ask-password", "unmask", Unit(n))); S.Run("systemctl", Sc(n, "--no-ask-password", t switch { "auto" or "delayed" => "enable", "manual" => "disable", "disabled" => "mask", _ => throw new Fail("args", "type") }, Unit(n))); return new Obj("ok", true); }
}

public static class LTasks
{
    static bool Own(string p) => p.StartsWith("cron:mn:"); static string Cron() => S.Try("crontab", "-l");
    public static List<Obj> List()
    {
        var r = new List<Obj>(); foreach (var l in S.Try("systemctl", "list-timers", "--all", "--no-legend", "--no-pager", "--output=json").Split('\n').Take(1)) try { foreach (var t in (Json.Parse(l) as List<object>).OfType<Obj>()) { string T(string k) => t.Long(k) > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(t.Long(k) / 1000).LocalDateTime.ToString("yyyy-MM-dd HH:mm") : ""; r.Add(new Obj("path", "timer:" + t.Str("unit"), "name", t.Str("unit")?.Replace(".timer", ""), "folder", "systemd", "next", T("next"), "last", T("last"), "status", "", "result", "", "cmd", t.Str("activates"), "user", "root", "on", t.Long("next") > 0, "when", "")); } } catch { }
        int i = 0; foreach (var l in Cron().Split('\n')) { i++; var s = l.Trim(); bool on = true; if (s.StartsWith("#MNOFF ")) { on = false; s = s[7..]; } if (s.Length == 0 || s[0] == '#' || Regex.IsMatch(s, @"^\w+=")) continue; var m = Regex.Match(s, @"^(@\w+|\S+ \S+ \S+ \S+ \S+)\s+(.+?)(?:\s+# mn:(.+))?$"); if (!m.Success) continue; var nm = m.Groups[3].Success ? m.Groups[3].Value : m.Groups[2].Value; r.Insert(0, new Obj("path", (m.Groups[3].Success ? "cron:mn:" + nm : "cron:" + i), "name", U.Cut(nm, 60), "folder", "crontab", "cmd", m.Groups[2].Value, "when", m.Groups[1].Value, "user", Environment.UserName, "on", on, "status", "", "next", "", "last", "", "result", "")); } return r;
    }
    static void Save(IEnumerable<string> l) { var (c, o) = U.Run(S.Which("crontab") ?? throw new Fail("unsupported", "crontab"), new[] { "-" }, 8000, string.Join('\n', l).TrimEnd('\n') + "\n"); if (c != 0) throw new Fail("run", U.Clean(o, 200)); }
    public static object Act(string p, string act)
    {
        if (p.StartsWith("timer:")) { var u = p[6..]; if (!Regex.IsMatch(u, @"^[A-Za-z0-9:_.\\@-]{1,200}\.timer$")) throw new Fail("args", "path"); S.Run("systemctl", ["--no-ask-password", .. act switch { "enable" => new[] { "enable", "--now", u }, "disable" => new[] { "disable", "--now", u }, "run" => new[] { "start", u[..^6] + ".service" }, "end" => new[] { "stop", u[..^6] + ".service" }, _ => throw new Fail("unsupported", L.S("systemd 타이머는 지울 수 없습니다.", "systemd timers cannot be deleted here.")) }]); return new Obj("ok", true); }
        if (!Own(p)) throw new Fail("protected", L.S("RackUp 으로 만든 cron 작업만 바꿀 수 있습니다.", "Only cron jobs made by RackUp can be changed.")); var tag = "# mn:" + p[8..]; var l = Cron().Split('\n').ToList(); int i = l.FindIndex(x => x.EndsWith(tag)); if (i < 0) throw new Fail("gone", L.S("그 작업이 없습니다.", "No such job.")); if (act == "delete") l.RemoveAt(i); else if (act == "disable" && !l[i].StartsWith("#MNOFF ")) l[i] = "#MNOFF " + l[i]; else if (act == "enable" && l[i].StartsWith("#MNOFF ")) l[i] = l[i][7..]; else if (act is "run" or "end") throw new Fail("unsupported", L.S("cron 작업은 정해진 때에만 실행됩니다.", "cron jobs only run at their set time.")); Save(l); return new Obj("ok", true);
    }
    public static object Create(string name, string cmd, string when, string time, string day)
    {
        if (Win.N.IsAdmin) throw new Fail("unsupported", L.S("root 서비스에서는 새 작업을 만들지 않습니다. 사용자로 켠 RackUp 에서 만드세요.", "The root service does not create jobs. Use RackUp run by a user.")); name = U.Clean(name, 60).Replace("#", ""); if (name.Length == 0 || cmd.Length > 500 || cmd.Any(char.IsControl) || cmd.Contains('%')) throw new Fail("args", L.S("이름이나 명령에 쓸 수 없는 글자가 있습니다.", "The name or command has characters that are not allowed.")); int h = 0, m = 0; if (when is "daily" or "weekly") { if (!TimeOnly.TryParseExact(time, "HH:mm", out var t)) throw new Fail("args", L.S("시각은 14:30 처럼 넣으세요.", "Enter the time like 14:30.")); h = t.Hour; m = t.Minute; }
        var sp = when switch { "daily" => $"{m} {h} * * *", "weekly" => $"{m} {h} * * {Array.IndexOf(new[] { "SUN", "MON", "TUE", "WED", "THU", "FRI", "SAT" }, day)}", "boot" => "@reboot", _ => throw new Fail("unsupported", L.S("Linux 에서는 매일 · 매주 · 켤 때만 쓸 수 있습니다.", "On Linux use daily, weekly or at startup.")) }; Save(Cron().TrimEnd('\n').Split('\n').Where(x => x.Length > 0 && !x.EndsWith("# mn:" + name)).Append($"{sp} {cmd} # mn:{name}")); return new Obj("ok", true);
    }
}
