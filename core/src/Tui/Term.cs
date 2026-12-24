// 터미널 화면: 셀 버퍼 두 장을 비교해 바뀐 칸만 그림. 키보드 · 마우스 입력 (Windows 는 콘솔 이벤트, Linux 는 raw + SGR 마우스)
using System.Runtime.InteropServices;
using System.Text;

namespace RackUp.Tui;

public readonly record struct Ev(string Key, char Ch = '\0', int X = -1, int Y = -1, bool Ctrl = false);
struct Cell { public int Ch; public Rgb F, B; public bool Bold; public bool Skip; }

public sealed unsafe class Term : IDisposable
{
    [StructLayout(LayoutKind.Explicit)] struct Rec { [FieldOffset(0)] public ushort Type; [FieldOffset(4)] public int Down; [FieldOffset(8)] public ushort Rep; [FieldOffset(10)] public ushort Vk; [FieldOffset(14)] public char Ch; [FieldOffset(16)] public uint Ctl; [FieldOffset(4)] public short Mx; [FieldOffset(6)] public short My; [FieldOffset(8)] public uint Btn; [FieldOffset(16)] public uint Mf; }
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n); [DllImport("kernel32.dll")] static extern bool GetConsoleMode(IntPtr h, out uint m); [DllImport("kernel32.dll")] static extern bool SetConsoleMode(IntPtr h, uint m); [DllImport("kernel32.dll")] static extern bool ReadConsoleInputW(IntPtr h, Rec* r, int n, out int got); [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms); [DllImport("kernel32.dll")] static extern bool SetConsoleOutputCP(uint c); [DllImport("kernel32.dll")] static extern bool GetConsoleScreenBufferInfo(IntPtr h, short* i);
    public int W, H; Cell[] _a = [], _b = []; readonly Stream _o = Console.OpenStandardOutput(); uint _mi, _mo; readonly IntPtr _hi, _ho; string _stty; Rgb _bg, _fg; bool _ended; readonly System.Collections.Concurrent.BlockingCollection<Ev> _q = new();

    /// <summary>색 · 줄 그리기가 되는 출력 켜기 (명령 한 번 출력용). 파이프면 false</summary>
    public static bool Ansi() { if (Console.IsOutputRedirected || Environment.GetEnvironmentVariable("NO_COLOR") is { Length: > 0 }) return false; if (!App.Win) return Environment.GetEnvironmentVariable("TERM") is not (null or "dumb"); var h = GetStdHandle(-11); SetConsoleOutputCP(65001); return GetConsoleMode(h, out var m) && SetConsoleMode(h, m | 4 | 1); }
    public Term()
    {
        if (App.Win) { _hi = GetStdHandle(-10); _ho = GetStdHandle(-11); GetConsoleMode(_hi, out _mi); GetConsoleMode(_ho, out _mo); SetConsoleOutputCP(65001); SetConsoleMode(_ho, _mo | 4 | 1 | 8); SetConsoleMode(_hi, 0x80 | 0x10 | 0x8); }
        else { _stty = Stty("-g"); Stty("raw", "-echo"); }
        Write("\x1b[?1049h\x1b[?25l\x1b[?7l" + (App.Win ? "" : "\x1b[?1002h\x1b[?1006h")); Size(); new Thread(App.Win ? ReadWin : ReadLin) { IsBackground = true }.Start(); Console.CancelKeyPress += (_, e) => { e.Cancel = true; _q.Add(new Ev("quit")); }; AppDomain.CurrentDomain.ProcessExit += (_, _) => Dispose();
    }
    static string Stty(params string[] a) { var s = new System.Diagnostics.ProcessStartInfo("stty") { RedirectStandardOutput = true, UseShellExecute = false }; foreach (var x in a) s.ArgumentList.Add(x); using var p = System.Diagnostics.Process.Start(s); var o = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); return o; }
    void Write(string s) { var b = Encoding.UTF8.GetBytes(s); _o.Write(b); _o.Flush(); }
    public bool Size()
    {
        int w = 80, h = 24; if (App.Win) { var i = stackalloc short[11]; if (GetConsoleScreenBufferInfo(_ho, i)) { w = i[7] - i[5] + 1; h = i[8] - i[6] + 1; } } else try { w = Console.WindowWidth; h = Console.WindowHeight; } catch { } w = Math.Clamp(w, 20, 600); h = Math.Clamp(h, 8, 300); if (w == W && h == H) return false; W = w; H = h; _a = new Cell[w * h]; _b = new Cell[w * h]; Array.Fill(_b, new Cell { Ch = -1 }); Write("\x1b[2J"); return true;
    }
    public Ev? Wait(int ms) => _q.TryTake(out var e, ms) ? e : null;

    // ── 그리기 ──
    public void Clear(Rgb bg, Rgb fg) { _bg = bg; _fg = fg; Array.Fill(_a, new Cell { Ch = ' ', F = fg, B = bg }); }
    public static int Wide(int c) => c >= 0x1100 && (c <= 0x115F || c is >= 0x2E80 and <= 0xA4CF || c is >= 0xAC00 and <= 0xD7A3 || c is >= 0xF900 and <= 0xFAFF || c is >= 0xFE30 and <= 0xFE6F || c is >= 0xFF00 and <= 0xFF60 || c is >= 0xFFE0 and <= 0xFFE6 || c is >= 0x1F300 and <= 0x1FAFF) ? 2 : 1;
    public static int Width(string s) { int w = 0; foreach (var r in (s ?? "").EnumerateRunes()) w += Wide(r.Value); return w; }
    public static string Fit(string s, int w, bool right = false) { if (w <= 0) return ""; var sb = new StringBuilder(); int n = 0; int tot = Width(s); foreach (var r in (s ?? "").EnumerateRunes()) { int k = Wide(r.Value); if (n + k > (tot > w ? w - 1 : w)) { sb.Append('…'); n++; break; } sb.Append(r); n += k; } return right ? new string(' ', Math.Max(0, w - n)) + sb : sb + new string(' ', Math.Max(0, w - n)); }
    public void Put(int x, int y, string s, Rgb? f = null, Rgb? b = null, bool bold = false, int max = 9999)
    {
        if (y < 0 || y >= H) return; int end = Math.Min(W, x + max); foreach (var r in (s ?? "").EnumerateRunes()) { int v = r.Value < 32 ? ' ' : r.Value, k = Wide(v); if (x + k > end) return; if (x >= 0) { ref var c = ref _a[y * W + x]; c = new Cell { Ch = v, F = f ?? _fg, B = b ?? c.B, Bold = bold }; if (k == 2) _a[y * W + x + 1] = new Cell { Skip = true, B = b ?? c.B }; } x += k; }
    }
    public void Fill(int x, int y, int w, int h, Rgb b) { for (int j = Math.Max(0, y); j < Math.Min(H, y + h); j++) for (int i = Math.Max(0, x); i < Math.Min(W, x + w); i++) _a[j * W + i] = new Cell { Ch = ' ', F = _fg, B = b }; }
    public void Box(int x, int y, int w, int h, string title, Rgb line, Rgb text, Rgb hot, char key = '\0')
    {
        if (w < 2 || h < 2) return; Put(x, y, "╭" + new string('─', w - 2) + "╮", line); for (int j = 1; j < h - 1; j++) { Put(x, y + j, "│", line); Put(x + w - 1, y + j, "│", line); } Put(x, y + h - 1, "╰" + new string('─', w - 2) + "╯", line); if (title == null) return; int p = x + 2; Put(p, y, "┤", line); p++; if (key != '\0') { Put(p, y, key.ToString(), hot, bold: true); p++; } Put(p, y, title, text, bold: true); Put(p + Width(title), y, "├", line);
    }
    static readonly int[] L4 = { 0, 0x40, 0x44, 0x46, 0x47 }, R4 = { 0, 0x80, 0xA0, 0xB0, 0xB8 };
    /// <summary>점자 그래프: 칸 하나 = 값 두 개 × 높이 4. v 는 0~1</summary>
    public void Graph(int x, int y, int w, int h, IReadOnlyList<double> v, Func<double, Rgb> color, bool down = false)
    {
        for (int i = 0; i < w; i++) { double Val(int k) { int idx = v.Count - (w - i) * 2 + k; return idx >= 0 && idx < v.Count ? Math.Clamp(v[idx], 0, 1) : -1; } double a = Val(0), b = Val(1); if (a < 0 && b < 0) continue; for (int j = 0; j < h; j++) { int row = down ? j : h - 1 - j; int La = Lv(a, j, h), Lb = Lv(b, j, h); int c = down ? Flip(L4[La], R4[Lb]) : L4[La] | R4[Lb]; if (c == 0) { if (j == 0) Put(x + i, y + row, "⣀"[..1], color(0)); continue; } Put(x + i, y + row, ((char)(0x2800 + c)).ToString(), color((j + 0.5) / h)); } }
    }
    static int Lv(double v, int j, int h) => v < 0 ? 0 : (int)Math.Clamp(Math.Ceiling(v * h * 4 - j * 4), 0, 4);
    static int Flip(int l, int r) { int R(int m) { int o = 0; if ((m & 0x40) != 0) o |= 1; if ((m & 4) != 0) o |= 2; if ((m & 2) != 0) o |= 4; if ((m & 1) != 0) o |= 0x40; if ((m & 0x80) != 0) o |= 8; if ((m & 0x20) != 0) o |= 0x10; if ((m & 0x10) != 0) o |= 0x20; if ((m & 8) != 0) o |= 0x80; return o; } return R(l) | R(r); }
    public void Meter(int x, int y, int w, double v, Func<double, Rgb> color, Rgb off) { int n = (int)Math.Round(Math.Clamp(v, 0, 1) * w); for (int i = 0; i < w; i++) Put(x + i, y, "■", i < n ? color((i + 0.5) / w) : off); }

    public void Flush()
    {
        var sb = new StringBuilder("\x1b[?2026h"); Rgb? f = null, b = null; bool bold = false; int cx = -1, cy = -1;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            ref var c = ref _a[y * W + x]; ref var o = ref _b[y * W + x]; if (c.Skip) { o = c; continue; } if (c.Ch == o.Ch && c.F == o.F && c.B == o.B && c.Bold == o.Bold && !o.Skip) continue; if (cx != x || cy != y) sb.Append("\x1b[").Append(y + 1).Append(';').Append(x + 1).Append('H'); if (c.Bold != bold) { sb.Append(c.Bold ? "\x1b[1m" : "\x1b[22m"); bold = c.Bold; }
            if (f != c.F) { f = c.F; sb.Append("\x1b[38;2;").Append(c.F.R).Append(';').Append(c.F.G).Append(';').Append(c.F.B).Append('m'); } if (b != c.B) { b = c.B; sb.Append("\x1b[48;2;").Append(c.B.R).Append(';').Append(c.B.G).Append(';').Append(c.B.B).Append('m'); } sb.Append(char.ConvertFromUtf32(c.Ch)); cx = x + Wide(c.Ch); cy = y; o = c;
        }
        sb.Append("\x1b[0m\x1b[?2026l"); Write(sb.ToString());
    }
    /// <summary>시험 · 화면 파일용: 지금 그린 것을 글자로</summary>
    public string Dump(bool ansi) { var sb = new StringBuilder(); Rgb? f = null, b = null; for (int y = 0; y < H; y++) { for (int x = 0; x < W; x++) { var c = _a[y * W + x]; if (c.Skip) continue; if (ansi) { if (f != c.F) { f = c.F; sb.Append($"\x1b[38;2;{c.F.R};{c.F.G};{c.F.B}m"); } if (b != c.B) { b = c.B; sb.Append($"\x1b[48;2;{c.B.R};{c.B.G};{c.B.B}m"); } } sb.Append(char.ConvertFromUtf32(c.Ch)); } sb.Append('\n'); } return sb.ToString(); }
    public Term(int w, int h) { _ended = true; W = w; H = h; _a = new Cell[w * h]; _b = new Cell[w * h]; }

    // ── 입력 ──
    void ReadWin()
    {
        var r = stackalloc Rec[32]; short* s = stackalloc short[11]; uint last = 0; try
        {
            while (!_ended)
            {
                if (WaitForSingleObject(_hi, 500) != 0) continue; if (!ReadConsoleInputW(_hi, r, 32, out int n)) return;
                for (int i = 0; i < n; i++)
                {
                    var e = r[i]; if (e.Type == 1 && e.Down != 0) { bool ct = (e.Ctl & 0xC) != 0; var k = e.Vk switch { 0x26 => "up", 0x28 => "down", 0x25 => "left", 0x27 => "right", 0x21 => "pgup", 0x22 => "pgdn", 0x24 => "home", 0x23 => "end", 0x0D => "enter", 0x1B => "esc", 0x08 => "back", 0x2E => "del", 0x09 => "tab", 0x70 => "f1", 0x71 => "f2", _ => null }; if (k != null) _q.Add(new Ev(k)); else if (ct && e.Vk == 'C') _q.Add(new Ev("quit")); else if (e.Ch >= 32) _q.Add(new Ev("char", e.Ch)); }
                    else if (e.Type == 2) { short x = e.Mx, y = e.My; if (GetConsoleScreenBufferInfo(_ho, s)) y -= s[6]; if (e.Mf == 4) _q.Add(new Ev((int)e.Btn > 0 ? "wheelup" : "wheeldown", X: x, Y: y)); else if (e.Mf is 0 or 2 && (e.Btn & 1) != 0 && (last & 1) == 0) _q.Add(new Ev(e.Mf == 2 ? "dbl" : "click", X: x, Y: y)); if (e.Mf != 4) last = e.Btn; } else if (e.Type == 4) _q.Add(new Ev("resize"));
                }
            }
        }
        catch { }
    }
    void ReadLin()
    {
        var s = Console.OpenStandardInput(); var b = new byte[256]; long lastClick = 0; try
        {
            while (!_ended)
            {
                int n = s.Read(b, 0, b.Length); if (n <= 0) return; var t = Encoding.UTF8.GetString(b, 0, n); int i = 0;
                while (i < t.Length)
                {
                    char c = t[i]; if (c == '\x1b' && i + 1 < t.Length && t[i + 1] is '[' or 'O' && c == '\x1b')
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(t[i..], @"^\x1b\[<(\d+);(\d+);(\d+)([Mm])"); if (m.Success) { i += m.Length; int bt = int.Parse(m.Groups[1].Value), x = int.Parse(m.Groups[2].Value) - 1, y = int.Parse(m.Groups[3].Value) - 1; if (bt == 64) _q.Add(new Ev("wheelup", X: x, Y: y)); else if (bt == 65) _q.Add(new Ev("wheeldown", X: x, Y: y)); else if (bt == 0 && m.Groups[4].Value == "M") { long now = Environment.TickCount64; _q.Add(new Ev(now - lastClick < 350 ? "dbl" : "click", X: x, Y: y)); lastClick = now; } continue; }
                        m = System.Text.RegularExpressions.Regex.Match(t[i..], @"^\x1b[\[O]([0-9;]*)([A-Za-z~])"); if (m.Success) { i += m.Length; var k = m.Groups[2].Value switch { "A" => "up", "B" => "down", "C" => "right", "D" => "left", "H" => "home", "F" => "end", "P" => "f1", "Q" => "f2", "~" => m.Groups[1].Value switch { "5" => "pgup", "6" => "pgdn", "3" => "del", "1" => "home", "4" => "end", _ => null }, _ => null }; if (k != null) _q.Add(new Ev(k)); continue; }
                    }
                    i++; _q.Add(c switch { '\x1b' => new Ev("esc"), '\r' or '\n' => new Ev("enter"), '\x7f' or '\b' => new Ev("back"), '\t' => new Ev("tab"), '\x03' => new Ev("quit"), < ' ' => new Ev("none"), _ => new Ev("char", c) });
                }
            }
        }
        catch { }
    }
    public void Dispose() { if (_ended) return; _ended = true; Write((App.Win ? "" : "\x1b[?1002l\x1b[?1006l") + "\x1b[0m\x1b[?7h\x1b[?25h\x1b[?1049l"); if (App.Win) { SetConsoleMode(_hi, _mi); SetConsoleMode(_ho, _mo); } else if (_stty is { Length: > 0 }) Stty(_stty); }
}
