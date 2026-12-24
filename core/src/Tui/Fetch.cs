// rackup (명령만): 로고와 함께 OS · 부품 · 상태를 보여 줌 (screenfetch · neofetch 처럼)
using System.Text;

namespace RackUp.Tui;

public static class Fetch
{
    // 나무(NAMU) 로고. 1 = 잎 밝은 쪽 2 = 잎 어두운 쪽 3 = 줄기 4 = 땅
    static readonly string[] Tree =
    {
        "              1▄▄▄▄▄▄",
        "          1▄██████████▄▄",
        "       1▄███████2▀▀1███████▄",
        "      1███████2▄1▀ 2▄▄1▀███████",
        "     1▐██████2▄██3▄2███▄1▐█████▌",
        "      1█████2▐████3█2████▌1█████",
        "   1▄▄▄█████2▄▀██3▐█▌2██▀▄1████▄▄▄",
        "  1▐███████2███▄3▀██▀2▄███1███████▌",
        "   1▀██████2▀███▄3██2▄███▀1██████▀",
        "      1▀▀▀2▀▀████3██2████▀▀1▀▀▀",
        "            2▀▀3▐██▌2▀▀",
        "              3▐██▌",
        "              3████",
        "         4▄▄▄▄3██████4▄▄▄▄",
        "       4▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀",
    };
    const int LogoW = 36;

    public static Obj Data(Host h, bool hide)
    {
        var c = new Ctx { H = h, Local = true }; var i = (Obj)Ops.Invoke(c, "sys.info", null); var s = h.Col.SampleNow(); var o = new Obj(); if (!hide) { o["user"] = i.Str("user"); o["host"] = i.Str("host"); }
        o["os"] = i.Str("os") + (i.Str("ver") is { Length: > 0 } v && App.Win ? " " + v : "") + " " + i.Str("arch"); if (i.Str("build", "").Length > 0) o["build"] = i.Str("build"); o["kernel"] = i.Str("kernel"); if (i.Str("model", "").Length > 0) o["model"] = (i.Str("maker") + " " + i.Str("model")).Trim(); if (i.Str("board", "").Length > 0) o["board"] = i.Str("board"); o["uptime"] = s.Long("uptime"); try { o["packages"] = Packages(c); } catch { } o["shell"] = Shell(); o["terminal"] = Terminal();
        o["displays"] = (i["displays"] as System.Collections.IEnumerable)?.OfType<Obj>().Select(d => (object)$"{d["w"]}x{d["h"]} @ {d["hz"]}Hz").ToList(); o["theme"] = i.Str("theme"); o["accent"] = i.Str("accent"); o["cpu"] = i.Str("cpu"); o["cores"] = i["cores"]; o["threads"] = i["threads"]; o["cpuPct"] = s.Sub("cpu")["pct"]; if (s.Sub("cpu").Has("temp")) o["cpuTemp"] = s.Sub("cpu")["temp"]; o["gpus"] = (i["gpus"] as System.Collections.IEnumerable)?.OfType<Obj>().Select(g => (object)(g.Str("name") + (g.Long("vram") > 0 ? $" ({U.Size(g.Long("vram"))})" : ""))).ToList(); o["memUsed"] = s.Sub("mem")["used"]; o["memTotal"] = s.Sub("mem")["total"]; var mod = (i["modules"] as System.Collections.IEnumerable)?.OfType<Obj>().ToList(); if (mod?.Count > 0) o["memType"] = $"{mod[0].Str("type")}-{mod[0]["mhz"]} ×{mod.Count}";
        o["disks"] = ((System.Collections.IEnumerable)Ops.Invoke(c, "disk.volumes", null)).OfType<Obj>().Where(d => d.Bool("ready") && d.Long("total") > 0).Select(d => (object)new Obj("id", d.Str("id"), "used", d.Long("total") - d.Long("free"), "total", d.Long("total"), "fs", d.Str("fs"))).ToList(); if (s.Sub("battery") is { } b) o["battery"] = b["pct"]; return o;
    }
    static int Packages(Ctx c) => ((System.Collections.IEnumerable)Ops.Invoke(c, "app.list", null)).OfType<Obj>().Count();
    static string Shell()
    {
        if (App.Demo) return "PowerShell 7.5.4"; if (!App.Win) return Path.GetFileName(Environment.GetEnvironmentVariable("SHELL") ?? "sh"); try { var l = Win.WProcs.List(); int pid = Environment.ProcessId; for (int i = 0; i < 6; i++) { var p = l.FirstOrDefault(x => x.Int("pid") == pid); if (p == null) break; var n = p.Str("name", "").ToLowerInvariant(); if (n is "pwsh.exe" or "powershell.exe" or "cmd.exe" or "bash.exe" or "nu.exe" or "zsh.exe" or "fish.exe") { var v = ""; try { v = System.Diagnostics.FileVersionInfo.GetVersionInfo(p.Str("path")).ProductVersion?.Split('+', ' ')[0]; } catch { } return n switch { "pwsh.exe" => "PowerShell ", "powershell.exe" => "Windows PowerShell ", "cmd.exe" => "Command Prompt ", _ => n[..^4] + " " } + v; } pid = p.Int("ppid"); } } catch { } return "";
    }
    static string Terminal() => App.Demo ? "Windows Terminal" : Environment.GetEnvironmentVariable("WT_SESSION") != null ? "Windows Terminal" : Environment.GetEnvironmentVariable("TERM_PROGRAM") is { Length: > 0 } t ? t : App.Win ? "Console Host" : Environment.GetEnvironmentVariable("TERM") ?? "";

    public static string Render(Obj o, Palette p, bool color, bool logo, int width)
    {
        string C(Rgb c, string s, bool b = false) => color ? $"\x1b[{(b ? "1;" : "")}38;2;{c.R};{c.G};{c.B}m{s}\x1b[0m" : s; var l = new List<string>(); var leaf = Rgb.Hex("#7FCB6B"); var dark = Rgb.Hex("#3E8E4E"); var wood = Rgb.Hex("#B9814A"); var soil = p.Accent; int max = Math.Max(20, width - (logo ? LogoW + 3 : 0)); if (o.Has("host")) { var t = o.Str("user") + "@" + o.Str("host"); l.Add(C(p.Accent, o.Str("user"), true) + C(p.Sub, "@") + C(p.Accent, o.Str("host"), true)); l.Add(C(p.Line.Mix(p.Sub, 0.4), new string('─', Term.Width(t)))); } else { l.Add(C(p.Accent, "RackUp", true)); l.Add(C(p.Line.Mix(p.Sub, 0.4), "─────────")); }
        void R(string k, string v) { if (string.IsNullOrWhiteSpace(v)) return; int kw = 11; var kk = k + new string(' ', Math.Max(1, kw - Term.Width(k))); l.Add(C(p.Accent2, kk, true) + C(p.Text, Term.Width(v) > max - kw ? Term.Fit(v, max - kw).TrimEnd() : v)); }
        string Bar(double v) { int n = (int)Math.Round(Math.Clamp(v, 0, 1) * 10); return color ? C(p.Heat(v), new string('■', n)) + C(p.Line, new string('■', 10 - n)) : "[" + new string('#', n) + new string('-', 10 - n) + "]"; } void B(string k, double u, double t, string ex) { var kk = k + new string(' ', Math.Max(1, 11 - Term.Width(k))); l.Add(C(p.Accent2, kk, true) + Bar(u / t) + " " + C(p.Text, $"{U.Size(u)} / {U.Size(t)}") + C(p.Sub, $" ({100 * u / t:0}%)" + (ex?.Length > 0 ? " " + ex : ""))); }
        R("OS", o.Str("os")); R(L.S("빌드", "Build"), o.Str("build")); R(L.S("커널", "Kernel"), o.Str("kernel")); R(L.S("기종", "Model"), o.Str("model")); R(L.S("메인보드", "Board"), o.Str("board")); R(L.S("켜진 지", "Uptime"), U.Dur(o.Long("uptime"))); if (o.Has("packages")) R(L.S("프로그램", "Packages"), o["packages"] + L.S("개", "")); R(L.S("셸", "Shell"), o.Str("shell")); R(L.S("터미널", "Terminal"), o.Str("terminal")); R(L.S("화면", "Resolution"), string.Join(", ", o["displays"] as List<object> ?? new())); R(L.S("테마", "Theme"), (o.Str("theme") == "dark" ? L.S("다크", "Dark") : L.S("라이트", "Light")) + (o.Str("accent", "").Length > 0 ? " · " + o.Str("accent") : "")); R("CPU", $"{o.Str("cpu")} ({o["cores"]}C/{o["threads"]}T)"); R(L.S("CPU 사용", "CPU load"), $"{o.Num("cpuPct"):0}%" + (o.Has("cpuTemp") ? $" · {o.Num("cpuTemp"):0}°C" : "")); foreach (var g in o["gpus"] as List<object> ?? new()) R("GPU", (string)g); B(L.S("메모리", "Memory"), o.Num("memUsed"), Math.Max(1, o.Num("memTotal")), o.Str("memType")); foreach (var d in (o["disks"] as List<object> ?? new()).OfType<Obj>().Take(8)) B(L.S("디스크 ", "Disk ") + U.Cut(d.Str("id"), 12), d.Num("used"), d.Num("total"), d.Str("fs")); if (o.Has("battery")) R(L.S("배터리", "Battery"), o["battery"] + "%"); if (color) { l.Add(""); l.Add(string.Concat(new[] { p.Danger, p.Warn, p.Good, p.Accent2, p.Accent, p.Sub, p.Line, p.Text }.Select(c => C(c, "███")))); }
        if (!logo) return string.Join("\n", l) + "\n"; var lg = Tree.Select(s => { var sb = new StringBuilder(); int cur = 0, w = 0; foreach (var ch in s) { if (ch is >= '1' and <= '4') { cur = ch - '0'; if (color) { var c = cur switch { 1 => leaf, 2 => dark, 3 => wood, _ => soil }; sb.Append($"\x1b[38;2;{c.R};{c.G};{c.B}m"); } continue; } sb.Append(ch); w++; } if (color) sb.Append("\x1b[0m"); return sb + new string(' ', Math.Max(0, LogoW - w)); }).ToList(); int off = Math.Max(0, (l.Count - lg.Count) / 3), n = Math.Max(l.Count, lg.Count + off); var r = new StringBuilder(); for (int i = 0; i < n; i++) r.Append((i - off >= 0 && i - off < lg.Count ? lg[i - off] : new string(' ', LogoW)) + "  " + (i < l.Count ? l[i] : "")).Append('\n'); return r.ToString();
    }
}
