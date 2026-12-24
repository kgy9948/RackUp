// Windows API 모음 (NativeAOT 에서도 되게 단순한 형식만)
using System.Runtime.InteropServices;
using System.Text;

namespace RackUp.Win;

public static unsafe class N
{
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool SetPriorityClass(IntPtr h, uint c);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern uint GetPriorityClass(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool SetProcessAffinityMask(IntPtr h, UIntPtr m);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetProcessAffinityMask(IntPtr h, out UIntPtr p, out UIntPtr s);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool SetProcessInformation(IntPtr h, int cls, void* p, int len);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetProcessInformation(IntPtr h, int cls, void* p, int len);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(IntPtr h, int fl, char* b, ref int n);
    [DllImport("kernel32.dll")] public static extern bool IsProcessCritical(IntPtr h, out bool crit);
    [DllImport("ntdll.dll")] public static extern int NtQuerySystemInformation(int cls, void* p, int len, out int ret);
    [DllImport("ntdll.dll")] public static extern int NtSetSystemInformation(int cls, void* p, int len);
    [DllImport("ntdll.dll")] public static extern int NtQueryInformationProcess(IntPtr h, int cls, void* p, int len, out int ret);
    [DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr h);
    [DllImport("ntdll.dll")] public static extern int NtResumeProcess(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true)] public static extern bool OpenProcessToken(IntPtr h, uint a, out IntPtr t);
    [DllImport("advapi32.dll", SetLastError = true)] public static extern bool GetTokenInformation(IntPtr t, int cls, void* p, int len, out int ret);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool LookupAccountSidW(string sys, IntPtr sid, char* name, ref int n, char* dom, ref int d, out int use);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValueW(string sys, string name, out long luid);
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct TP { public uint Count; public long Luid; public uint Attr; }
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr tok, bool all, ref TP n, int len, IntPtr prev, IntPtr ret);
    [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern IntPtr CreateFileW(string f, uint acc, uint share, IntPtr sa, uint disp, uint fl, IntPtr t);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool DeviceIoControl(IntPtr h, uint code, void* i, int il, void* o, int ol, out int ret, IntPtr ov);
    [DllImport("kernel32.dll")] public static extern IntPtr LocalFree(IntPtr p);

    public const uint QUERY = 0x1000, QUERY_FULL = 0x400, SETINFO = 0x200, TERM = 1, SUSPEND = 0x800, VMREAD = 0x10, SETQUOTA = 0x100;

    static bool? _admin;
    /// <summary>지금 이 프로세스가 관리자 권한으로 도는지</summary>
    public static bool IsAdmin
    {
        get
        {
            if (_admin != null) return _admin.Value;
            if (!App.Win) return (_admin = geteuid() == 0).Value;
            bool r = false;
            if (OpenProcessToken(GetCurrentProcess(), 8, out var t)) { int e = 0; if (GetTokenInformation(t, 20, &e, 4, out _)) r = e != 0; CloseHandle(t); }
            return (_admin = r).Value;
        }
    }
    [DllImport("libc")] static extern uint geteuid();

    static readonly HashSet<string> _priv = new();
    public static bool Privilege(string name)
    {
        lock (_priv)
        {
            if (_priv.Contains(name)) return true;
            if (!OpenProcessToken(GetCurrentProcess(), 0x28, out var t)) return false;
            try
            {
                if (!LookupPrivilegeValueW(null, name, out var l)) return false;
                var tp = new TP { Count = 1, Luid = l, Attr = 2 };
                if (!AdjustTokenPrivileges(t, false, ref tp, 0, 0, 0) || Marshal.GetLastWin32Error() != 0) return false;
                _priv.Add(name); return true;
            }
            finally { CloseHandle(t); }
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int FormatMessageW(int fl, IntPtr src, int id, int lang, char* b, int n, IntPtr a);
    public static string ErrText(int code) { var b = stackalloc char[512]; int n = FormatMessageW(0x1200, 0, code, L.Ko ? 0x412 : 0x409, b, 512, 0); if (n == 0) n = FormatMessageW(0x1200, 0, code, 0, b, 512, 0); return n > 0 ? new string(b, 0, n).Trim() : "0x" + code.ToString("X"); }
    /// <summary>마지막 Windows 오류를 알아볼 말로. 5 = 관리자 권한 필요</summary>
    public static Exception Err(int code, string what = null)
    {
        if (code is 5 or 1314) return new NeedAdmin();
        return new Fail("win", (what == null ? "" : what + ": ") + ErrText(code) + $" ({code})");
    }
    public static Exception Err(string what = null) => Err(Marshal.GetLastWin32Error(), what);

    static readonly Dictionary<string, string> _sid = new();
    public static string SidName(IntPtr sid)
    {
        if (sid == 0) return "";
        int len = 8 + 4 * Marshal.ReadByte(sid, 1); var raw = new byte[len]; Marshal.Copy(sid, raw, 0, len); var k = Convert.ToHexString(raw);
        lock (_sid) if (_sid.TryGetValue(k, out var v)) return v;
        var nb = stackalloc char[256]; var db = stackalloc char[256]; int n = 256, d = 256; string r = "";
        if (LookupAccountSidW(null, sid, nb, ref n, db, ref d, out _)) r = new string(nb);
        lock (_sid) _sid[k] = r; return r;
    }
    public static string ImagePath(int pid)
    {
        var h = OpenProcess(QUERY, false, pid); if (h == 0) return "";
        try { var b = stackalloc char[1024]; int n = 1024; return QueryFullProcessImageNameW(h, 0, b, ref n) ? new string(b, 0, n) : ""; } finally { CloseHandle(h); }
    }

    // ── PDH (성능 카운터, 영어 이름으로 더해 어느 언어의 Windows 에서도 됨) ──
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] public static extern int PdhOpenQueryW(string ds, IntPtr u, out IntPtr q);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] public static extern int PdhAddEnglishCounterW(IntPtr q, string path, IntPtr u, out IntPtr c);
    [DllImport("pdh.dll")] public static extern int PdhCollectQueryData(IntPtr q);
    [DllImport("pdh.dll")] public static extern int PdhCloseQuery(IntPtr q);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] public static extern int PdhGetFormattedCounterArrayW(IntPtr c, uint fmt, ref int size, out int count, IntPtr buf);
    [StructLayout(LayoutKind.Sequential)] public struct PV { public uint Status; public double Val; }

    public sealed class Counters : IDisposable
    {
        IntPtr _q; readonly Dictionary<string, IntPtr> _c = new();
        public Counters() { PdhOpenQueryW(null, 0, out _q); }
        public bool Add(string key, string path) { if (_q == 0 || PdhAddEnglishCounterW(_q, path, 0, out var c) != 0) return false; _c[key] = c; return true; }
        public bool Collect() => _q != 0 && PdhCollectQueryData(_q) == 0;
        /// <summary>인스턴스 이름 → 값 (같은 이름이 여럿이면 모두)</summary>
        public List<(string name, double val)> Get(string key)
        {
            var r = new List<(string, double)>(); if (!_c.TryGetValue(key, out var c)) return r;
            int size = 0; int st = PdhGetFormattedCounterArrayW(c, 0x200 | 0x8000, ref size, out int n, 0);
            if ((uint)st != 0x800007D2 || size == 0) return r;
            var buf = Marshal.AllocHGlobal(size + 1024); size += 1024;
            try
            {
                if (PdhGetFormattedCounterArrayW(c, 0x200 | 0x8000, ref size, out n, buf) != 0) return r;
                for (int i = 0; i < n; i++)   // PDH_FMT_COUNTERVALUE_ITEM_W { LPWSTR name; { DWORD status; pad; double } } = 24바이트
                {
                    var p = buf + i * 24; uint s = (uint)Marshal.ReadInt32(p + 8); if (s > 1) continue;
                    r.Add((Marshal.PtrToStringUni(Marshal.ReadIntPtr(p)) ?? "", BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p + 16))));
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
            return r;
        }
        public double One(string key, double def = 0) { var l = Get(key); return l.Count > 0 ? l[^1].val : def; }
        public void Dispose() { if (_q != 0) { PdhCloseQuery(_q); _q = 0; } }
    }

    public static string Str(IntPtr p) => p == 0 ? "" : Marshal.PtrToStringUni(p) ?? "";
}
