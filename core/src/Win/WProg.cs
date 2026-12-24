// 프로그램 하나를 다루는 데 필요한 Windows 일: 지금 값 읽기 · CPU 상한(작업 개체) · 부드럽게 닫기 · 아이콘
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace RackUp.Win;

public static unsafe class WProg
{
    /// <summary>바꾸기 전에 읽어 두는 값 (되돌리기용). 읽을 수 없으면 null</summary>
    public static Obj Peek(int pid)
    {
        if (Demo.On) return new Obj("priority", "normal", "cores", "FFFF", "all", "FFFF", "eco", false); if (!App.Win) return null; var h = N.OpenProcess(N.QUERY, false, pid); if (h == 0) return null; try
        {
            var pc = WProcs.PriName(N.GetPriorityClass(h)); if (pc.Length == 0 || !N.GetProcessAffinityMask(h, out var m, out var all)) return null; var s = stackalloc uint[3]; s[0] = 1; bool eco = N.GetProcessInformation(h, 4, s, 12) && (s[2] & 1) != 0;
            return new Obj("priority", pc, "cores", ((ulong)m).ToString("X"), "all", ((ulong)all).ToString("X"), "eco", eco);
        }
        finally { N.CloseHandle(h); }
    }

    // ── CPU 상한 ──
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateJobObjectW(IntPtr sa, IntPtr name); [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int cls, void* p, int len); [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr p); [DllImport("kernel32.dll", SetLastError = true)] static extern bool IsProcessInJob(IntPtr p, IntPtr job, out bool yes);
    static bool Rate(IntPtr job, int pct) { var v = stackalloc uint[2]; v[0] = pct > 0 ? 5u : 0; v[1] = pct > 0 ? (uint)pct * 100 : 0; return SetInformationJobObject(job, 15, v, 8); }
    static readonly Dictionary<string, IntPtr> _shared = new(StringComparer.OrdinalIgnoreCase); static readonly Dictionary<(int, long), IntPtr> _one = new();
    /// <summary>CPU 를 PC 전체의 pct% 까지만 (0 = 풀기). 같은 key 의 프로세스는 한도 하나를 나눠 씀.
    /// 이미 다른 작업 개체에 든 것(브라우저의 탭 등)은 함께 묶을 수 없어 따로 묶음 → each = true</summary>
    public static Obj Cpu(int pid, long start, string key, int pct, IEnumerable<string> extra)
    {
        if (pct is < 0 or > 99) throw new Fail("args", "pct"); WProcs.Check(pid, start, extra); if (App.Split && !Helper.InHelper) throw new NeedAdmin(); if (string.IsNullOrEmpty(key)) key = "pid" + pid; lock (_shared)
        {
            bool known = _shared.TryGetValue(key, out var j), own = _one.TryGetValue((pid, start), out var o); if (own) { if (!Rate(o, pct)) throw N.Err(); return new Obj("ok", true, "each", true); }
            var h = N.OpenProcess(N.QUERY | N.SETQUOTA | N.TERM, false, pid); if (h == 0) { int e = Marshal.GetLastWin32Error(); throw e == 87 ? new Fail("gone", L.S("이미 끝난 프로세스입니다.", "The process has already ended.")) : N.Err(e); } try
            {
                if (known && IsProcessInJob(h, j, out var yes) && yes) { if (!Rate(j, pct)) throw N.Err(); return new Obj("ok", true); } if (pct == 0) return new Obj("ok", true);
                if (!known) { j = CreateJobObjectW(0, 0); if (j == 0) throw N.Err(); } if (Rate(j, pct) && AssignProcessToJobObject(j, h)) { _shared[key] = j; return new Obj("ok", true); } if (!known) N.CloseHandle(j);
                o = CreateJobObjectW(0, 0); if (o == 0) throw N.Err(); if (!Rate(o, pct) || !AssignProcessToJobObject(o, h)) { var x = N.Err(); N.CloseHandle(o); throw x; } _one[(pid, start)] = o; return new Obj("ok", true, "each", true);
            }
            finally { N.CloseHandle(h); }
        }
    }
    /// <summary>RackUp 이 꺼질 때: 상한을 풀어 둠 (손잡이를 잃으면 아무도 풀 수 없으므로)</summary>
    public static void Free() { if (!App.Win) return; lock (_shared) { foreach (var j in _shared.Values.Concat(_one.Values)) { Rate(j, 0); N.CloseHandle(j); } _shared.Clear(); _one.Clear(); } WMem.Free(); }

    // ── 부드럽게 닫기: 창의 닫기 단추를 누른 것과 같음 ──
    delegate bool EnumProc(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c); [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid); [DllImport("user32.dll")] static extern int GetWindowTextLengthW(IntPtr h); [DllImport("user32.dll", SetLastError = true)] static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    /// <summary>로그인한 사용자 쪽에서. 닫으라고 전한 창의 수 (관리자 권한으로 도는 창에는 전해지지 않음)</summary>
    public static int Close(HashSet<int> pids) { int n = 0; EnumWindows((w, _) => { if (IsWindowVisible(w) && GetWindow(w, 4) == 0 && GetWindowTextLengthW(w) > 0) { GetWindowThreadProcessId(w, out var p); if (pids.Contains(p) && PostMessageW(w, 0x10, 0, 0)) n++; } return true; }, 0); return n; }

    // ── 아이콘 → PNG ──
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIconsW(string f, int i, int cx, int cy, IntPtr* icons, uint* ids, uint n, uint fl); [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h); [StructLayout(LayoutKind.Sequential)] struct II { public int icon, x, y; public IntPtr mask, color; } [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out II i);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc); [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint s, uint n, void* bits, void* bi, uint use);
    static readonly Dictionary<string, string> _icons = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>실행 파일의 그림 (data: 주소). 없으면 빈 글자</summary>
    public static string Icon(string path)
    {
        if (!App.Win || Demo.On || string.IsNullOrEmpty(path)) return ""; lock (_icons) if (_icons.TryGetValue(path, out var c)) return c; var r = ""; try { if (Png(path, 48) is { } b) r = "data:image/png;base64," + Convert.ToBase64String(b); } catch (Exception ex) { Log.Write("icon: " + ex.Message); } lock (_icons) { if (_icons.Count > 1000) _icons.Clear(); _icons[path] = r; } return r;
    }
    static byte[] Png(string path, int n)
    {
        IntPtr ic; uint id; uint got = PrivateExtractIconsW(path, 0, n, n, &ic, &id, 1, 0); if (got is 0 or uint.MaxValue || ic == 0) return null; try
        {
            if (!GetIconInfo(ic, out var i)) return null; try
            {
                if (i.color == 0) return null; var px = new byte[n * n * 4]; var bi = stackalloc int[11]; bi[0] = 40; bi[1] = n; bi[2] = -n; bi[3] = 1 | 32 << 16; var dc = GetDC(0); try { fixed (byte* p = px) if (GetDIBits(dc, i.color, 0, (uint)n, p, bi, 0) != n) return null; bool any = false; for (int k = 3; k < px.Length; k += 4) if (px[k] != 0) { any = true; break; } if (!any) { var m = new byte[px.Length]; fixed (byte* p = m) GetDIBits(dc, i.mask, 0, (uint)n, p, bi, 0); for (int k = 0; k < px.Length; k += 4) px[k + 3] = (byte)(m[k] == 0 ? 255 : 0); } } finally { ReleaseDC(0, dc); }
                var raw = new byte[n * (n * 4 + 1)]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { int s = (y * n + x) * 4, d = y * (n * 4 + 1) + 1 + x * 4; raw[d] = px[s + 2]; raw[d + 1] = px[s + 1]; raw[d + 2] = px[s]; raw[d + 3] = px[s + 3]; }
                using var z = new MemoryStream(); using (var zl = new ZLibStream(z, CompressionLevel.Optimal, true)) zl.Write(raw); using var o = new MemoryStream(); o.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]); Chunk(o, "IHDR", [0, 0, 0, (byte)n, 0, 0, 0, (byte)n, 8, 6, 0, 0, 0]); Chunk(o, "IDAT", z.ToArray()); Chunk(o, "IEND", []); return o.ToArray();
            }
            finally { if (i.color != 0) DeleteObject(i.color); if (i.mask != 0) DeleteObject(i.mask); }
        }
        finally { DestroyIcon(ic); }
    }
    static void Chunk(Stream o, string t, byte[] d) { void Be(uint v) => o.Write([(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]); var b = System.Text.Encoding.ASCII.GetBytes(t).Concat(d).ToArray(); Be((uint)d.Length); o.Write(b); uint c = ~0u; foreach (var x in b) { c ^= x; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; } Be(~c); }
}
