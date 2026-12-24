// QR 코드 만들기 (바이트 모드 · 오류 정정 M · 버전 1~25). 표준 ISO/IEC 18004 대로 직접 계산
using System.Text;

namespace RackUp;

public static class Qr
{
    // 버전별 M 등급: 블록마다 정정 코드 수 · 블록 수
    static readonly int[] EccLen = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28 }, Blocks = { 0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21 };
    static int RawBits(int v) { int r = (16 * v + 128) * v + 64; if (v >= 2) { int n = v / 7 + 2; r -= (25 * n - 10) * n - 55; if (v >= 7) r -= 36; } return r; }
    static int DataLen(int v) => RawBits(v) / 8 - EccLen[v] * Blocks[v];

    public static bool[,] Make(string text)
    {
        var d = Encoding.UTF8.GetBytes(text ?? ""); int v = 1; for (; v <= 25; v++) if (4 + (v < 10 ? 8 : 16) + d.Length * 8 <= DataLen(v) * 8) break; if (v > 25) return null;
        var bits = new List<bool>(); void Add(int val, int n) { for (int i = n - 1; i >= 0; i--) bits.Add((val >> i & 1) != 0); } Add(4, 4); Add(d.Length, v < 10 ? 8 : 16); foreach (var b in d) Add(b, 8); int cap = DataLen(v) * 8; Add(0, Math.Min(4, cap - bits.Count)); while (bits.Count % 8 != 0) bits.Add(false); for (int p = 0xEC; bits.Count < cap; p ^= 0xEC ^ 0x11) Add(p, 8); var data = new byte[bits.Count / 8]; for (int i = 0; i < bits.Count; i++) if (bits[i]) data[i >> 3] |= (byte)(0x80 >> (i & 7));
        // 블록으로 나눠 리드-솔로몬
        int nb = Blocks[v], el = EccLen[v], raw = RawBits(v) / 8, ns = nb - raw % nb, sl = raw / nb; var gen = Gen(el); var bl = new List<byte[]>(); for (int i = 0, k = 0; i < nb; i++) { int n = sl - el + (i < ns ? 0 : 1); var dat = data[k..(k + n)]; k += n; var b = new byte[sl + 1]; dat.CopyTo(b, 0); Rem(dat, gen).CopyTo(b, sl + 1 - el); bl.Add(b); }
        var outp = new List<byte>(); for (int i = 0; i <= sl; i++) for (int j = 0; j < nb; j++) if (i != sl - el || j >= ns) outp.Add(bl[j][i]);
        int s = v * 4 + 17; var m = new bool[s, s]; var fn = new bool[s, s]; void F(int x, int y, bool on) { if (x >= 0 && y >= 0 && x < s && y < s) { m[y, x] = on; fn[y, x] = true; } } for (int i = 0; i < s; i++) { F(6, i, i % 2 == 0); F(i, 6, i % 2 == 0); } foreach (var (cx, cy) in new[] { (3, 3), (s - 4, 3), (3, s - 4) }) for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++) { int r = Math.Max(Math.Abs(dx), Math.Abs(dy)); F(cx + dx, cy + dy, r != 2 && r != 4); }
        var al = Align(v, s); for (int i = 0; i < al.Length; i++) for (int j = 0; j < al.Length; j++) if (!(i == 0 && j == 0 || i == 0 && j == al.Length - 1 || i == al.Length - 1 && j == 0)) for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) F(al[i] + dx, al[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1); if (v >= 7) { int r = v; for (int i = 0; i < 12; i++) r = (r << 1) ^ ((r >> 11) * 0x1F25); int b = v << 12 | r; for (int i = 0; i < 18; i++) { bool on = (b >> i & 1) != 0; F(s - 11 + i % 3, i / 3, on); F(i / 3, s - 11 + i % 3, on); } }
        void Fmt(int mask) { int da = 0 << 3 | mask, r = da; for (int i = 0; i < 10; i++) r = (r << 1) ^ ((r >> 9) * 0x537); int b = (da << 10 | r) ^ 0x5412; bool G(int i) => (b >> i & 1) != 0; for (int i = 0; i <= 5; i++) F(8, i, G(i)); F(8, 7, G(6)); F(8, 8, G(7)); F(7, 8, G(8)); for (int i = 9; i < 15; i++) F(14 - i, 8, G(i)); for (int i = 0; i < 8; i++) F(s - 1 - i, 8, G(i)); for (int i = 8; i < 15; i++) F(8, s - 15 + i, G(i)); F(8, s - 8, true); } Fmt(0);
        int q = 0; for (int right = s - 1; right >= 1; right -= 2) { if (right == 6) right = 5; for (int vert = 0; vert < s; vert++) for (int j = 0; j < 2; j++) { int x = right - j; bool up = (right + 1 & 2) == 0; int y = up ? s - 1 - vert : vert; if (!fn[y, x] && q < outp.Count * 8) { m[y, x] = (outp[q >> 3] >> (7 - (q & 7)) & 1) != 0; q++; } } }
        int best = 0; long low = long.MaxValue; for (int k = 0; k < 8; k++) { Mask(m, fn, k, s); Fmt(k); long p = Penalty(m, s); if (p < low) { low = p; best = k; } Mask(m, fn, k, s); } Mask(m, fn, best, s); Fmt(best); return m;
    }
    static int[] Align(int v, int s) { if (v == 1) return []; int n = v / 7 + 2, step = v == 32 ? 26 : (v * 4 + n * 2 + 1) / (n * 2 - 2) * 2; var r = new int[n]; r[0] = 6; for (int i = n - 1, p = s - 7; i >= 1; i--, p -= step) r[i] = p; return r; }
    static void Mask(bool[,] m, bool[,] fn, int k, int s) { for (int y = 0; y < s; y++) for (int x = 0; x < s; x++) if (!fn[y, x] && k switch { 0 => (x + y) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (x + y) % 3 == 0, 4 => (x / 3 + y / 2) % 2 == 0, 5 => x * y % 2 + x * y % 3 == 0, 6 => (x * y % 2 + x * y % 3) % 2 == 0, _ => ((x + y) % 2 + x * y % 3) % 2 == 0 }) m[y, x] = !m[y, x]; }
    static long Penalty(bool[,] m, int s)
    {
        long r = 0; int dark = 0; for (int a = 0; a < 2; a++) for (int i = 0; i < s; i++) { int run = 0; bool c = false; int hist = 0; for (int j = 0; j < s; j++) { bool b = a == 0 ? m[i, j] : m[j, i]; if (a == 0 && b) dark++; if (j > 0 && b == c) { run++; if (run == 5) r += 3; else if (run > 5) r++; } else { c = b; run = 1; } hist = (hist << 1 | (b ? 1 : 0)) & 0x7FF; if (j >= 10 && hist is 0x05D or 0x5D0) r += 40; } }
        for (int y = 0; y < s - 1; y++) for (int x = 0; x < s - 1; x++) if (m[y, x] == m[y, x + 1] && m[y, x] == m[y + 1, x] && m[y, x] == m[y + 1, x + 1]) r += 3; int t = s * s; r += (Math.Abs(dark * 20 - t * 10) + t - 1) / t * 10 - 10; return r;
    }
    static byte Mul(int x, int y) { int z = 0; for (int i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >> 7) * 0x11D); z ^= (y >> i & 1) * x; } return (byte)z; }
    static byte[] Gen(int n) { var r = new byte[n]; r[n - 1] = 1; int root = 1; for (int i = 0; i < n; i++) { for (int j = 0; j < n; j++) { r[j] = Mul(r[j], root); if (j + 1 < n) r[j] ^= r[j + 1]; } root = Mul(root, 2); } return r; }
    static byte[] Rem(byte[] d, byte[] g) { var r = new byte[g.Length]; foreach (var b in d) { int f = b ^ r[0]; Array.Copy(r, 1, r, 0, r.Length - 1); r[^1] = 0; for (int i = 0; i < r.Length; i++) r[i] ^= Mul(g[i], f); } return r; }

    public static List<object> Rows(bool[,] m) { int s = m.GetLength(0); var l = new List<object>(); for (int y = 0; y < s; y++) { var c = new char[s]; for (int x = 0; x < s; x++) c[x] = m[y, x] ? '1' : '0'; l.Add(new string(c)); } return l; }
    /// <summary>터미널용 (흰 바탕 · 반 칸 글자)</summary>
    public static string Text(bool[,] m) { int s = m.GetLength(0); var sb = new StringBuilder(); bool G(int x, int y) => x >= 0 && y >= 0 && x < s && y < s && m[y, x]; for (int y = -2; y < s + 2; y += 2) { sb.Append("\x1b[38;2;0;0;0;48;2;255;255;255m"); for (int x = -2; x < s + 2; x++) sb.Append((G(x, y), G(x, y + 1)) switch { (true, true) => '█', (true, false) => '▀', (false, true) => '▄', _ => ' ' }); sb.Append("\x1b[0m\n"); } return sb.ToString(); }
}
