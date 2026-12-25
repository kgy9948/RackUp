// 예약 작업 (schtasks) · 시작 프로그램 (Run 키 · 시작 폴더 · StartupApproved)
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

namespace RackUp.Win;

public static class WTasks
{
    static string Exe => U.Sys32("schtasks.exe");
    static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    static bool Bad(string n) => string.IsNullOrEmpty(n) || n.Length > 300 || !n.StartsWith('\\') || n.IndexOfAny(['"', '<', '>', '|', '\r', '\n', '*', '?', '%']) >= 0;

    public static List<Obj> List()
    {
        // XML 은 언어와 상관없고, 상태 · 시각은 CSV 의 열 순서로 (제목은 언어마다 다름)
        var (c1, csv) = U.Run(Exe, new[] { "/Query", "/V", "/FO", "CSV", "/NH" }, 60000); var by = new Dictionary<string, Obj>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in csv.Split('\n'))
        {
            var f = Csv(line.TrimEnd('\r')); if (f.Count < 20 || !f[1].StartsWith('\\')) continue; if (by.TryGetValue(f[1], out var e)) { e["triggers"] = e.Int("triggers", 1) + 1; continue; }
            by[f[1]] = new Obj("path", f[1], "name", f[1][(f[1].LastIndexOf('\\') + 1)..], "folder", f[1][..Math.Max(1, f[1].LastIndexOf('\\'))], "next", f[2], "status", f[3], "last", f[5], "result", f[6], "author", f[7], "cmd", f[8], "dir", f[9], "desc", f[10], "enabled", f[11], "user", f[14], "kind", f[18], "triggers", 1);
        }
        try
        {
            var (_, xml) = U.Run(Exe, new[] { "/Query", "/XML", "ONE" }, 60000); int i = xml.IndexOf("<Tasks", StringComparison.Ordinal); string name = null;
            foreach (var n in XDocument.Parse(xml[i..]).Root!.Nodes())
            {
                if (n is XComment c) name = c.Value.Trim(); else if (n is XElement t && name != null && by.TryGetValue(name, out var o))
                {
                    var st = t.Element(Ns + "Settings"); o["on"] = (string)st?.Element(Ns + "Enabled") != "false"; o["hidden"] = (string)st?.Element(Ns + "Hidden") == "true";
                    o["admin"] = t.Descendants(Ns + "RunLevel").Any(x => x.Value == "HighestAvailable"); o["when"] = string.Join(", ", (t.Element(Ns + "Triggers")?.Elements() ?? []).Select(When)); name = null;
                }
            }
        }
        catch (Exception ex) { Log.Write("tasks xml: " + ex.Message); }
        foreach (var o in by.Values) o["running"] = o.Str("status") is { } s && (s.Contains("Running") || s.Contains("실행 중"));
        return by.Values.OrderBy(o => o.Str("folder").StartsWith("\\Microsoft") ? 1 : 0).ThenBy(o => o.Str("path")).ToList();
    }
    static string When(XElement t)
    {
        var at = ((string)t.Element(Ns + "StartBoundary") ?? ""); var hm = at.Length >= 16 ? at.Substring(11, 5) : "";
        return t.Name.LocalName switch
        {
            "LogonTrigger" => L.S("로그인할 때", "At sign-in"), "BootTrigger" => L.S("켤 때", "At startup"), "IdleTrigger" => L.S("쉴 때", "When idle"), "EventTrigger" => L.S("이벤트가 생길 때", "On an event"),
            "TimeTrigger" => at.Replace('T', ' ').TrimEnd('Z') is { Length: >= 16 } x ? x[..16] : L.S("한 번", "Once"), "RegistrationTrigger" => L.S("등록할 때", "When registered"),
            "SessionStateChangeTrigger" => L.S("잠그거나 풀 때", "On lock or unlock"), "CalendarTrigger" => (t.Element(Ns + "ScheduleByDay") != null ? L.S("매일 ", "Daily ") : t.Element(Ns + "ScheduleByWeek") != null ? L.S("매주 ", "Weekly ") : L.S("매달 ", "Monthly ")) + hm,
            _ => t.Name.LocalName
        };
    }
    static List<string> Csv(string s)
    {
        var r = new List<string>(); int i = 0;
        while (i < s.Length) { if (s[i] == '"') { var sb = new StringBuilder(); i++; while (i < s.Length) { if (s[i] == '"') { if (i + 1 < s.Length && s[i + 1] == '"') { sb.Append('"'); i += 2; continue; } i++; break; } sb.Append(s[i++]); } r.Add(sb.ToString()); if (i < s.Length && s[i] == ',') i++; } else { int j = s.IndexOf(',', i); if (j < 0) j = s.Length; r.Add(s[i..j]); i = j + 1; } }
        return r;
    }
    static object Do(params string[] a) { var (c, o) = U.Run(Exe, a, 30000); if (c != 0) { if (o.Contains("Access is denied") || o.Contains("액세스가 거부")) throw new NeedAdmin(); throw new Fail("run", U.Clean(o, 200)); } return new Obj("ok", true); }
    public static object Act(string path, string act)
    {
        if (Bad(path)) throw new Fail("args", "path");
        // Windows 자체의 작업은 끄거나 지우지 못하게 (업데이트 · 보안 검사 등)
        if (act is "disable" or "delete" && path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase)) throw new Fail("protected", L.S("Windows 자체의 작업이라 막아 두었습니다. 꼭 필요하면 작업 스케줄러에서 직접 바꾸세요.", "This task belongs to Windows and is locked. Use Task Scheduler if you must."));
        return act switch { "run" => Do("/Run", "/TN", path), "end" => Do("/End", "/TN", path), "enable" => Do("/Change", "/TN", path, "/ENABLE"), "disable" => Do("/Change", "/TN", path, "/DISABLE"), "delete" => Do("/Delete", "/TN", path, "/F"), _ => throw new Fail("args", "act") };
    }
    public static object Create(string name, string cmd, string when, string time, string day)
    {
        name = U.Clean(name, 80); if (name.Length == 0 || name.IndexOfAny(['\\', '/', '"', '<', '>', '|', '*', '?', '%', ':']) >= 0) throw new Fail("args", L.S("이름에 쓸 수 없는 글자가 있습니다.", "The name has characters that are not allowed."));
        if (string.IsNullOrWhiteSpace(cmd) || cmd.Length > 260 || cmd.Any(char.IsControl)) throw new Fail("args", L.S("실행할 명령은 260자 안으로 넣으세요.", "Keep the command within 260 characters."));
        var a = new List<string> { "/Create", "/TN", @"\RackUp\" + name, "/TR", cmd, "/F" };
        if (when is "daily" or "weekly" or "once" && !TimeOnly.TryParseExact(time, "HH:mm", out _)) throw new Fail("args", L.S("시각은 14:30 처럼 넣으세요.", "Enter the time like 14:30."));
        if (U.Run(Exe, new[] { "/Query", "/TN", @"\RackUp\" + name }, 30000).code == 0) throw new Fail("exists", L.S("같은 이름의 작업이 이미 있습니다. 다른 이름을 쓰거나 그 작업을 먼저 지우세요.", "There is already a task with that name. Use another name, or delete that task first."));
        switch (when)
        {
            case "daily": a.AddRange(["/SC", "DAILY", "/ST", time]); break;
            case "weekly": if (day is not ("MON" or "TUE" or "WED" or "THU" or "FRI" or "SAT" or "SUN")) throw new Fail("args", "day"); a.AddRange(["/SC", "WEEKLY", "/D", day, "/ST", time]); break;
            case "logon": a.AddRange(["/SC", "ONLOGON"]); break; case "boot": a.AddRange(["/SC", "ONSTART"]); break; case "once": a.AddRange(["/SC", "ONCE", "/ST", time]); break;
            default: throw new Fail("args", "when");
        }
        return Do(a.ToArray());
    }
}

public static class WStartup
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Ok = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    static readonly (string id, bool lm, string key, string app)[] Regs = { ("hkcu", false, Run, "Run"), ("hklm", true, Run, "Run"), ("hklm32", true, Run32, "Run32") };
    static string Dir(bool all) => Environment.GetFolderPath(all ? Environment.SpecialFolder.CommonStartup : Environment.SpecialFolder.Startup);
    static RegistryKey Hive(bool lm) => lm ? Registry.LocalMachine : Registry.CurrentUser;
    static bool On(bool lm, string app, string name) { using var k = Hive(lm).OpenSubKey(Ok + app); return !(k?.GetValue(name) is byte[] b && b.Length > 0 && (b[0] & 1) == 1); }
    public static List<Obj> List()
    {
        var r = new List<Obj>();
        foreach (var (id, lm, key, app) in Regs) { using var k = Hive(lm).OpenSubKey(key); if (k == null) continue; foreach (var n in k.GetValueNames().Where(x => x.Length > 0)) r.Add(new Obj("id", id + "|" + n, "name", n, "cmd", Convert.ToString(k.GetValue(n)) ?? "", "where", lm ? L.S("모든 사용자", "All users") : L.S("나만", "Only me"), "on", On(lm, app, n), "admin", lm)); }
        foreach (var all in new[] { false, true }) try { foreach (var f in Directory.GetFiles(Dir(all)).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase))) { var n = Path.GetFileName(f); r.Add(new Obj("id", (all ? "dirall|" : "dir|") + n, "name", Path.GetFileNameWithoutExtension(n), "cmd", f, "where", L.S("시작 폴더", "Startup folder"), "on", On(all, "StartupFolder", n), "admin", all)); } } catch { }
        foreach (var o in r) { var p = ExePart(o.Str("cmd")); o["missing"] = p.Length > 0 && Path.IsPathFullyQualified(p) && !File.Exists(p); }
        return r.OrderBy(o => o.Str("name"), StringComparer.OrdinalIgnoreCase).ToList();
    }
    public static string ExePart(string c) { c = Environment.ExpandEnvironmentVariables(c ?? "").Trim(); if (c.StartsWith('"')) { int e = c.IndexOf('"', 1); return e > 0 ? c[1..e] : ""; } int x = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); return x > 0 ? c[..(x + 4)] : c; }
    /// <summary>작업 관리자의 '사용 안 함'과 같은 방식 (항목은 지우지 않음 → 언제든 되돌림)</summary>
    public static object Set(string id, bool on)
    {
        var it = List().FirstOrDefault(x => x.Str("id") == id) ?? throw new Fail("gone", L.S("그 항목이 없습니다.", "No such item."));
        var p = id.Split('|', 2); bool lm = p[0] is "hklm" or "hklm32" or "dirall"; string app = p[0] switch { "hklm32" => "Run32", "dir" or "dirall" => "StartupFolder", _ => "Run" };
        var v = new byte[12]; v[0] = (byte)(on ? 2 : 3); if (!on) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(v, 4);
        try { using var k = Hive(lm).CreateSubKey(Ok + app); k.SetValue(p[1], v, RegistryValueKind.Binary); } catch (UnauthorizedAccessException) { throw new NeedAdmin(); }
        return new Obj("ok", true);
    }
}
