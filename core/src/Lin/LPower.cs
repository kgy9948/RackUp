// Linux 구현 3: 켜짐 · 꺼짐 · 절전의 근거 (systemd 기록 → 없으면 wtmp), 배터리, 시작 프로그램, 사용자 서비스로 켜 두기, 소켓 상대 확인
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace RackUp.Lin;

/// <summary>PowerLog.Build 가 아는 모양(Windows 사건 번호)으로 바꿔 줌: 12 켜짐 · 1074 끄기 요청 · 13 정상으로 꺼짐 · 41/6008 정상으로 꺼진 표시가 없음 · 42 절전 · 107 깨어남</summary>
public static class LPower
{
    /// <summary>커널이 켜진 때. TickCount 는 절전 동안 멈춰 있어서 쓰면 안 됨 (깨어날 때마다 다시 켜진 것으로 보임)</summary>
    public static long Boot() { try { foreach (var l in File.ReadLines("/proc/stat")) if (l.StartsWith("btime ")) return long.Parse(l.AsSpan(6)); } catch { } return U.Now - Environment.TickCount64 / 1000; }
    /// <summary>시스템 전체 기록을 읽을 수 있는 사용자인지 (systemd-journal · adm · wheel 모임). 아니면 제 것만 보이므로 근거로 쓰지 않음</summary>
    public static bool CanJournal { get { if (_can is { } v && Environment.TickCount64 - _canAt < 600000) return v; _canAt = Environment.TickCount64; return (_can = J(["-n", "1", "-o", "json", "_TRANSPORT=kernel"]).Count > 0).Value; } }
    static bool? _can; static long _canAt;
    static List<Obj> J(string[] a) { var f = S.Which("journalctl"); if (f == null) return new(); var (c, o) = U.Run(f, ["--no-pager", "-q", .. a], 25000); return c != 0 ? new() : o.Split('\n').Select(Json.TryObj).Where(x => x != null).ToList(); }
    static long T(Obj o, string k = "__REALTIME_TIMESTAMP") => long.TryParse(o.Str(k), out var v) ? v / 1000000 : o.Long(k) / 1000000;

    public static List<Obj> Read(int days)
    {
        if (CanJournal) { var j = FromJournal(days); if (j.Count(x => x.Int("id") == 12) > 1) return j; } var w = FromWtmp(U.Now - days * 86400L); return w.Count > 0 ? w : null;
    }
    const string Down = "98268866d1d54a499c4e98921d93bc40", JStop = "d93fb3c9c24d451a97cea615ce59c00b", Sleep = "6bbd95ee977941e497c48be27c254128", Woke = "8811e6df2a8e40f58a94cea26f8ebf14";
    static List<Obj> FromJournal(int days)
    {
        var r = new List<Obj>(); var f = S.Which("journalctl"); var (c, o) = U.Run(f, ["--no-pager", "-q", "--list-boots", "-o", "json"], 25000); List<Obj> boots; try { boots = c == 0 && o.TrimStart().StartsWith('[') ? (Json.Parse(o) as List<object>).OfType<Obj>().OrderBy(x => x.Long("first_entry")).ToList() : new(); } catch { return r; } if (boots.Count == 0) return r;
        var ev = J([$"--since=-{days}d", "-o", "json", "--output-fields=MESSAGE_ID,SHUTDOWN,SLEEP,UNIT,_BOOT_ID,MESSAGE", "MESSAGE_ID=" + Down, "+", "MESSAGE_ID=" + JStop, "+", "MESSAGE_ID=" + Sleep, "+", "MESSAGE_ID=" + Woke, "+", "UNIT=reboot.target", "+", "UNIT=poweroff.target"]); long from = U.Now - days * 86400L; Obj prev = null;
        foreach (var b in boots)
        {
            long first = b.Long("first_entry") / 1000000, last = b.Long("last_entry") / 1000000; if (last < from) { prev = null; continue; }
            if (prev != null)
            {
                long pl = prev.Long("last_entry") / 1000000; var id = prev.Str("boot_id", ""); var mine = ev.Where(e => e.Str("_BOOT_ID") == id).ToList(); var ask = mine.LastOrDefault(e => (e.Str("MESSAGE_ID") == Down || e.Str("UNIT") is "reboot.target" or "poweroff.target") && pl - T(e) < 900); bool stop = mine.Any(e => e.Str("MESSAGE_ID") == JStop && pl - T(e) < 60);
                if (ask != null) r.Add(new Obj("t", T(ask), "id", 1074, "data", new Obj("param5", (ask.Str("SHUTDOWN") ?? "") + ask.Str("UNIT") + ask.Str("MESSAGE") is { } m && m.Contains("reboot", StringComparison.OrdinalIgnoreCase) ? "restart" : "power off")));
                if (ask != null || stop) r.Add(new Obj("t", pl, "id", 13)); else { r.Add(new Obj("t", first, "id", 41, "data", new Obj("unknown", true))); r.Add(new Obj("t", first, "id", 6008, "at", pl)); }
            }
            r.Add(new Obj("t", first, "id", 12)); prev = b;
        }
        foreach (var e in ev) if (e.Str("MESSAGE_ID") == Sleep) r.Add(new Obj("t", T(e), "id", 42, "data", new Obj("TargetState", (e.Str("SLEEP") ?? "").Contains("hibernate") ? "5" : "4"))); else if (e.Str("MESSAGE_ID") == Woke) r.Add(new Obj("t", T(e), "id", 107)); return r.OrderBy(x => x.Long("t")).ToList();
    }
    /// <summary>wtmp: 켜질 때와 정상으로 꺼질 때 한 줄씩 남음 ('last -x' 와 같은 근거). 꺼진 줄 없이 켜진 줄이 또 나오면 정상으로 꺼진 것이 아님</summary>
    public static List<Obj> FromWtmp(long from, string file = "/var/log/wtmp")
    {
        var r = new List<Obj>(); bool a64 = RuntimeInformation.ProcessArchitecture == Architecture.Arm64; int size = a64 ? 400 : 384; bool down = true, any = false; foreach (var p in new[] { file + ".1", file }) try
            {
                var b = File.ReadAllBytes(p); for (int o = 0; o + size <= b.Length; o += size)
                {
                    int type = BitConverter.ToInt16(b, o); string user = Encoding.UTF8.GetString(b, o + 44, 32).TrimEnd('\0'); long t = a64 ? BitConverter.ToInt64(b, o + 344) : BitConverter.ToUInt32(b, o + 340); if (type == 1 && user == "shutdown") { if (t >= from) r.Add(new Obj("t", t, "id", 13)); down = true; }
                    else if (type == 2) { if (t >= from) { if (!down && any) r.Add(new Obj("t", t, "id", 41, "data", new Obj("unknown", true))); r.Add(new Obj("t", t, "id", 12)); } down = false; any = true; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } return r;
    }
    /// <summary>systemd 가 지금 끄거나 다시 켜는 중이면 무엇인지 (예약된 일을 봄). 아니면 null</summary>
    public static string Stopping() { var j = S.Try("systemctl", "list-jobs", "--no-legend", "--no-pager", "--plain"); return Regex.IsMatch(j, @"\breboot\.target\b") ? "restart" : Regex.IsMatch(j, @"\b(poweroff|halt)\.target\b") ? "shutdown" : Regex.IsMatch(j, @"\bshutdown\.target\s+start\b") ? "off" : null; }
    static readonly string[] Ac = Dirs(d => S.Read(d + "/type") == "Mains"), Bat = Dirs(d => S.Read(d + "/type") == "Battery" && S.Read(d + "/scope") != "Device"); static string[] Dirs(Func<string, bool> f) => LStats.Dirs("/sys/class/power_supply", "*").Where(f).ToArray();
    /// <summary>배터리로 도는 노트북: 아무도 보지 않을 때 덜 자주 깨어나게</summary>
    public static bool OnBattery => Bat.Length > 0 && (Ac.Length > 0 ? Ac.All(d => S.Read(d + "/online") == "0") : Bat.Any(d => S.Read(d + "/status") == "Discharging"));
}

/// <summary>시작 프로그램: 데스크톱의 autostart 폴더. 시스템 항목은 고치지 않고, 내 폴더에 같은 이름으로 '끔' 표시만 둠 (표준 방식 · 언제든 되돌림)</summary>
public static class LStartup
{
    static string Mine => Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"), "autostart"); const string Tag = "X-RackUp-Off=true";
    static IEnumerable<string> Sys => (Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS") is { Length: > 0 } x ? x : "/etc/xdg").Split(':').Where(d => d.StartsWith('/')).Select(d => d + "/autostart");
    static Dictionary<string, string> Entry(string f) { var d = new Dictionary<string, string>(); bool on = false; foreach (var l in File.ReadLines(f).Take(400)) { if (l.StartsWith('[')) { on = l.Trim() == "[Desktop Entry]"; continue; } int i = l.IndexOf('='); if (on && i > 0) d.TryAdd(l[..i].Trim(), l[(i + 1)..].Trim()); } return d; }
    public static List<Obj> List()
    {
        if (Win.N.IsAdmin) throw new Fail("unsupported", "root"); var r = new Dictionary<string, Obj>(); foreach (var dir in new[] { Mine }.Concat(Sys)) { string[] fs; try { fs = Directory.GetFiles(dir, "*.desktop"); } catch { continue; } foreach (var f in fs) try
                {
                    var id = Path.GetFileName(f); var e = Entry(f); bool mine = dir == Mine; if (!mine && r.TryGetValue(id, out var have)) { have["where"] = L.S("모든 사용자", "All users"); if (have.Str("cmd").Length == 0) { have["name"] = Nm(e, id); have["cmd"] = e.GetValueOrDefault("Exec", ""); } have["missing"] = Gone(have.Str("cmd")); continue; } if (r.ContainsKey(id) || !mine && e.GetValueOrDefault("Hidden") == "true") continue;
                    var cmd = e.GetValueOrDefault("Exec", ""); r[id] = new Obj("id", id, "name", Nm(e, id), "cmd", cmd, "where", mine ? L.S("나만", "Only me") : L.S("모든 사용자", "All users"), "on", e.GetValueOrDefault("Hidden") != "true" && e.GetValueOrDefault("X-GNOME-Autostart-enabled") != "false", "missing", Gone(cmd), "admin", false);
                } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } } return r.Values.OrderBy(o => o.Str("name"), StringComparer.OrdinalIgnoreCase).ToList();
    }
    static string Nm(Dictionary<string, string> e, string id) => (L.Ko ? e.GetValueOrDefault("Name[ko]") : null) ?? e.GetValueOrDefault("Name") ?? id[..^8];
    /// <summary>절대 주소로 적힌 실행 파일이 없을 때만 '없음'. 다른 것은 모르는 것으로 둠</summary>
    static bool Gone(string cmd) { var m = Regex.Match(cmd ?? "", @"^(?:""([^""]+)""|(\S+))"); var p = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value; return p.StartsWith('/') && !File.Exists(p) && !Directory.Exists(p); }
    public static object Set(string id, bool on)
    {
        if (!Regex.IsMatch(id, @"^[^/\x00-\x1f]{1,200}\.desktop$") || List().All(x => x.Str("id") != id)) throw new Fail("gone", L.S("그 항목이 없습니다.", "No such item.")); var f = Path.Combine(Mine, id); Directory.CreateDirectory(Mine);
        if (!File.Exists(f)) { if (!on) App.WriteAtomic(f, "[Desktop Entry]\nType=Application\nName=" + id[..^8] + "\nHidden=true\n" + Tag + "\n"); return new Obj("ok", true); } if (new FileInfo(f).LinkTarget != null) throw new Fail("protected", L.S("다른 곳을 가리키는 링크라 고치지 않습니다.", "It is a link to another place, so it is not changed."));
        var l = File.ReadAllLines(f).ToList(); if (l.Contains(Tag)) { if (on) File.Delete(f); return new Obj("ok", true); } l.RemoveAll(x => x.StartsWith("Hidden=") || on && x == "X-GNOME-Autostart-enabled=false"); if (!on) { int i = l.FindIndex(x => x.Trim() == "[Desktop Entry]"); l.Insert(i + 1, "Hidden=true"); } App.WriteAtomic(f, string.Join('\n', l) + "\n"); return new Obj("ok", true);
    }
}

/// <summary>로그인하지 않은 창에서도 켜 두기: 내 systemd 사용자 서비스. 네트워크를 받는 쪽이 root 로 도는 길은 만들지 않음</summary>
public static class LService
{
    public static string UnitFile => Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"), "systemd/user/rackup.service");
    public static bool On => File.Exists(UnitFile); public static bool Can => S.Has("systemctl") && Directory.Exists("/run/systemd/system") && !Win.N.IsAdmin;
    static string Exe => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } a && File.Exists(a) ? a : App.Exe;
    public static bool Linger => File.Exists("/var/lib/systemd/linger/" + Environment.UserName);
    static void Sc(params string[] a) => S.RunT("systemctl", 30000, ["--user", .. a]);
    public static int Set(bool on)
    {
        if (Win.N.IsAdmin) throw new Fail("unsupported", L.S("root 로는 켜지 않습니다. sudo 없이 쓰는 사용자로 실행하세요. 관리자 일은 필요할 때만 따로 확인을 받습니다.", "This is not done as root. Run it as your own user, without sudo. Administrator tasks ask separately, only when needed.")); if (!Can) throw new Fail("unsupported", L.S("systemd 가 없는 시스템입니다. 앱의 '로그인할 때 켜기'를 쓰세요.", "This system does not run systemd. Use “Start at sign-in” in the app."));
        if (!on) { if (On) { try { Sc("disable", "--now", "rackup.service"); } catch (Fail) { } File.Delete(UnitFile); Sc("daemon-reload"); } return 0; } string q = "\"" + Exe.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("%", "%%").Replace("$", "$$") + "\""; Directory.CreateDirectory(Path.GetDirectoryName(UnitFile));
        File.WriteAllText(UnitFile, "[Unit]\nDescription=RackUp - look after this computer from its web page and phone app\nStartLimitIntervalSec=300\nStartLimitBurst=5\n\n[Service]\nExecStart=" + q + " host --background\nRestart=on-failure\nRestartSec=10\n\n[Install]\nWantedBy=default.target\n"); try { Sc("daemon-reload"); Sc("enable", "--now", "rackup.service"); } catch { File.Delete(UnitFile); throw; } return 0;
    }
}

/// <summary>소켓 상대가 누구인지 (커널이 알려 줌: SO_PEERCRED)</summary>
public static unsafe class Peer
{
    [DllImport("libc", SetLastError = true)] static extern int getsockopt(int fd, int level, int name, int* v, uint* len);
    public static (int pid, int uid) Of(IntPtr fd) { var c = stackalloc int[3]; uint n = 12; return getsockopt((int)fd, 1, 17, c, &n) == 0 ? (c[0], c[1]) : (0, -1); }
    [DllImport("libc")] static extern uint getuid(); public static int Me => (int)getuid();
    public static string Exe(int pid) { try { var t = new FileInfo($"/proc/{pid}/exe").LinkTarget; return t?.EndsWith(" (deleted)") == true ? t[..^10] : t; } catch { return null; } }
    static string Image(int pid) { try { return File.ReadAllText($"/proc/{pid}/environ").Split('\0').FirstOrDefault(x => x.StartsWith("APPIMAGE="))?[9..]; } catch { return null; } }
    /// <summary>같은 RackUp 인지: 같은 파일, 또는 같은 AppImage (켤 때마다 다른 곳에 펼쳐짐)</summary>
    public static bool Ours(int pid) { var e = Exe(pid); if (e == null) return false; return e == Exe(Environment.ProcessId) || Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } a && Image(pid) == a; }
    /// <summary>통로를 둘 곳: 로그인한 사용자만 들어가는 폴더. 없으면 내 설정 폴더 (0700)</summary>
    public static string Dir => Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } x && Directory.Exists(x) ? x : App.DataDir;
    /// <summary>root 로 실행해도 되는 파일인지: 파일과 그 위의 모든 폴더를 root 만 바꿀 수 있어야 함 (아니면 다른 프로그램이 바꿔치기한 것을 관리자로 켜게 됨)</summary>
    public static bool RootOnly(string file)
    {
        var l = new List<string>(); for (var p = Path.GetFullPath(file); p != null; p = Path.GetDirectoryName(p)) l.Add(p); var st = S.Which("stat"); if (st == null) return false; var (c, o) = U.Run(st, ["-c", "%u %a", "--", .. l], 5000); if (c != 0) return false; var rows = o.Split('\n', StringSplitOptions.RemoveEmptyEntries); return rows.Length == l.Count && rows.All(r => { var f = r.Split(' '); return f[0] == "0" && (Convert.ToInt32(f[1], 8) & 0x12) == 0; });
    }
}
