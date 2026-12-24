// 터미널 색: 기본 테마 · 클로드 에디션 · 모든 Now 앱이 함께 쓰는 팔레트 코드(NOWP1.…)
using System.Text;

namespace RackUp.Tui;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Hex(string h) => new(Convert.ToByte(h[1..3], 16), Convert.ToByte(h[3..5], 16), Convert.ToByte(h[5..7], 16));
    public Rgb Mix(Rgb o, double t) { t = Math.Clamp(t, 0, 1); return new((byte)(R + (o.R - R) * t), (byte)(G + (o.G - G) * t), (byte)(B + (o.B - B) * t)); }
    double Ch(byte c) { double v = c / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
    public double Lum => 0.2126 * Ch(R) + 0.7152 * Ch(G) + 0.0722 * Ch(B);
    public double Contrast(Rgb o) { double a = Lum + 0.05, b = o.Lum + 0.05; return a > b ? a / b : b / a; }
}

public sealed class Palette
{
    public string Id, Name; public bool Dark; public Rgb Window, Surface, Surface2, Line, Text, Sub, Accent, OnAccent, Accent2, Good, Warn, Danger;
    static Palette P(string id, string ko, string en, bool dark, string c) { var h = c.Split(' ').Select(x => Rgb.Hex("#" + x)).ToArray(); return new Palette { Id = id, Name = L.S(ko, en), Dark = dark, Window = h[0], Surface = h[1], Surface2 = h[2], Line = h[3], Text = h[4], Sub = h[5], Accent = h[6], OnAccent = h[7], Accent2 = h[8], Good = h[9], Warn = h[10], Danger = h[11] }; }
    // 순서: window surface surface2 line text sub accent onAccent accent2 good warn danger
    public static List<Palette> BuiltIn() => new()
    {
        P("simple-dark", "심플 다크", "Simple dark", true, "111317 191C21 23272E 3A404A E8EBF0 9AA3B0 8FA6CC 10151D 6FC3B2 6CC58A E5B65C EF7C7C"),
        P("simple-light", "심플 라이트", "Simple light", false, "F6F7F9 FFFFFF EDF0F4 C9CFD8 1C2128 5B6573 4A5D7C FFFFFF 2B8577 2C8A4B 9A6500 C23B3B"),
        P("claude-dark", "클로드 에디션 다크", "Claude Edition dark", true, "1D1B20 27242A 332F36 443F46 EEE6D8 B5AAA0 EB9670 2A1409 8AC2BC 93C48C E3B45F F2938F"),
        P("claude-light", "클로드 에디션 라이트", "Claude Edition light", false, "F3EFE6 FBF8F1 EAE4D7 D5CCBA 26242C 625C58 A8492A FFFAF2 2A6468 3A6B3C 855600 A32B34"),
        P("night", "밤바다", "Night sea", true, "0B1622 122131 1B3044 2C4760 DCEAF5 8FA9BF 58B6E8 06202E 7BE0C3 74D69A F1C56B F58A86"),
        P("forest", "숲", "Forest", true, "10160F 182017 223022 37493A E2ECDD 9BB09A 8CC66A 0E1A08 D9B35B 7ED07A E8BE5A EC8068"),
        P("contrast", "고대비", "High contrast", true, "000000 000000 1A1A1A 8A8A8A FFFFFF D0D0D0 FFE04A 000000 5AD7FF 5CFF7A FFC34A FF7A7A"),
    };
    /// <summary>팔레트 코드 읽기. 형식이 조금이라도 다르면 null</summary>
    public static Palette FromCode(string code)
    {
        try
        {
            code = (code ?? "").Trim(); if (!code.StartsWith("NOWP1.") || code.Length > 1200) return null; var o = Json.TryObj(Encoding.UTF8.GetString(U.UnB64(code[6..]))); var c = o?.List("c"); if (o == null || o.Int("v") != 1 || c?.Count != 12 || c.Any(x => x is not string s || !System.Text.RegularExpressions.Regex.IsMatch(s, "^#[0-9A-Fa-f]{6}$"))) return null;
            return P("code", "", "", o.Bool("d"), string.Join(" ", c.Select(x => ((string)x)[1..]))).Named(U.Clean(o.Str("n", ""), 40));
        }
        catch { return null; }
    }
    Palette Named(string n) { Name = n.Length > 0 ? n : L.S("내 팔레트", "My palette"); return this; }
    /// <summary>PC 의 Now 앱들이 함께 쓰는 팔레트 파일</summary>
    public static List<Palette> Shared()
    {
        var r = new List<Palette>(); try
        {
            var p = App.Win ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"NAMU.LABS\Shared\palettes.json") : Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "/.config", "NAMU.LABS/palettes.json"); if (!File.Exists(p) || new FileInfo(p).Length > 1 << 20) return r; var j = Json.Parse(File.ReadAllText(p)); var l = j as List<object> ?? (j as Obj)?.List("palettes") ?? (j as Obj)?.List("items"); int i = 0;
            foreach (var o in l?.Take(50) ?? []) { var pal = o is string s ? FromCode(s) : o is Obj b ? FromCode("NOWP1." + U.B64(Encoding.UTF8.GetBytes(new Obj("v", 1, "n", b.Str("n") ?? b.Str("name", ""), "d", b["d"] ?? b["dark"], "c", b["c"]).ToString()))) : null; if (pal == null) continue; pal.Id = "my" + ++i; r.Add(pal); }
        }
        catch { } return r;
    }
    public static List<Palette> All() => BuiltIn().Concat(Shared()).ToList();
    public Rgb Heat(double t) => t < 0.5 ? Good.Mix(Warn, t * 2) : Warn.Mix(Danger, (t - 0.5) * 2);
}
