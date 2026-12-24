// 웹 터미널 (Windows ConPTY). 이 프로그램과 같은 사용자 권한으로만 돈다 (권한 도우미를 거치지 않음)
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RackUp.Win;

public interface IPty : IDisposable { Stream Out { get; } Stream In { get; } void Resize(int cols, int rows); int Pid { get; } }

public sealed unsafe class WPty : IPty
{
    [DllImport("kernel32.dll")] static extern int CreatePseudoConsole(uint size, IntPtr i, IntPtr o, uint f, out IntPtr h);
    [DllImport("kernel32.dll")] static extern int ResizePseudoConsole(IntPtr h, uint size);
    [DllImport("kernel32.dll")] static extern void ClosePseudoConsole(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CreatePipe(out IntPtr r, out IntPtr w, IntPtr sa, int n);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool InitializeProcThreadAttributeList(IntPtr l, int n, int f, ref nint size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool UpdateProcThreadAttribute(IntPtr l, uint f, IntPtr a, IntPtr v, nint size, IntPtr p, IntPtr r);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, char* cmd, IntPtr pa, IntPtr ta, bool inh, uint fl, IntPtr env, string dir, void* si, long* pi);
    [DllImport("kernel32.dll")] static extern bool TerminateJobObject(IntPtr h, uint c);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObjectW(IntPtr a, string n);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);

    IntPtr _pc, _hp, _job; public Stream Out { get; private set; } public Stream In { get; private set; } public int Pid { get; private set; }
    static uint Sz(int c, int r) => (uint)(ushort)Math.Clamp(c, 10, 500) | ((uint)(ushort)Math.Clamp(r, 3, 300) << 16);
    public static WPty Open(string shell, string dir, int cols, int rows)
    {
        string exe = shell == "cmd" ? U.Sys32("cmd.exe") : Pwsh() is { } p && shell == "pwsh" ? p : U.PowerShell, cmd = "\"" + exe + "\"" + (shell == "cmd" ? "" : " -NoLogo");
        var t = new WPty(); if (!CreatePipe(out var ir, out var iw, 0, 0) || !CreatePipe(out var or, out var ow, 0, 0)) throw N.Err(); if (CreatePseudoConsole(Sz(cols, rows), ir, ow, 0, out t._pc) != 0) throw new Fail("win", "ConPTY"); N.CloseHandle(ir); N.CloseHandle(ow);
        nint size = 0; InitializeProcThreadAttributeList(0, 1, 0, ref size); var al = Marshal.AllocHGlobal(size); InitializeProcThreadAttributeList(al, 1, 0, ref size); UpdateProcThreadAttribute(al, 0, 0x20016, t._pc, IntPtr.Size, 0, 0);
        var si = stackalloc byte[112]; new Span<byte>(si, 112).Clear(); *(int*)si = 112; *(int*)(si + 60) = 0x100; *(IntPtr*)(si + 104) = al; var pi = stackalloc long[3];
        fixed (char* c = cmd + "\0")
            if (!CreateProcessW(null, c, 0, 0, false, 0x80000 | 0x4 | 0x400, 0, Directory.Exists(dir) ? dir : null, si, pi)) { var e = N.Err(); ClosePseudoConsole(t._pc); throw e; }
        Marshal.FreeHGlobal(al); t._hp = (IntPtr)pi[0]; t.Pid = (int)pi[2]; t._job = CreateJobObjectW(0, null); AssignProcessToJobObject(t._job, t._hp); ResumeThread((IntPtr)pi[1]); N.CloseHandle((IntPtr)pi[1]);
        t.Out = new FileStream(new SafeFileHandle(or, true), FileAccess.Read, 1); t.In = new FileStream(new SafeFileHandle(iw, true), FileAccess.Write, 1); return t;
    }
    [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    public static string Pwsh() { var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PowerShell\7\pwsh.exe"); return File.Exists(p) ? p : null; }
    public bool Ended => WaitForSingleObject(_hp, 0) == 0;
    public void Resize(int c, int r) => ResizePseudoConsole(_pc, Sz(c, r));
    /// <summary>창을 닫으면 그 안에서 켠 것도 함께 끝남</summary>
    public void Dispose() { if (_pc != 0) { var h = _pc; _pc = 0; new Thread(() => ClosePseudoConsole(h)) { IsBackground = true }.Start(); } if (_job != 0) { TerminateJobObject(_job, 0); N.CloseHandle(_job); _job = 0; } if (_hp != 0) { N.CloseHandle(_hp); _hp = 0; } try { In?.Dispose(); } catch { } }
}
