// 앱 ↔ 호스트(rackup-core.exe) 통로: 이름 있는 파이프, 한 줄에 JSON 하나 (core/src/Host/Pipes.cs 와 같은 규칙).
//  켜질 때 돌고 있는 호스트(내 것 → 서비스)를 찾고, 없으면 rackup-core.exe host --parent 를 창 없이 켠다. 끊기면 다시 이음.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NowKit;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace RackUpApp
{
    /// <summary>호스트가 돌려준 오류. Code 는 구분용 짧은 이름</summary>
    public sealed class HostError : Exception { public readonly string Code; public HostError(string code, string msg) : base(msg) { Code = code; } }

    public static class HostLink
    {
        static NamedPipeClientStream _p; static StreamWriter _w; static readonly object Lk = new object(); static long _id; static volatile bool _quit; static Process _host, _agent; static Thread _t;
        static readonly Dictionary<long, TaskCompletionSource<J>> Wait = new Dictionary<long, TaskCompletionSource<J>>();
        public static bool Up { get; private set; } public static bool Service { get; private set; } public static bool Open { get; private set; } public static bool Helper { get; private set; }
        public static string Version = "", Error; static string _key;
        /// <summary>이어짐 · 끊김 · 잠금 풀림이 바뀜 / 호스트의 알림 (pair · alert · power · host · going)</summary>
        public static event Action Changed; public static event Action<string, J> Event;

        public static string Core => Path.Combine(Kit.ExeDir, "rackup-core.exe");
        static string PipeName => "RackUp." + BitConverter.ToString(SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(Kit.DataDir.ToLowerInvariant()))).Replace("-", "").ToLowerInvariant().Substring(0, 16);

        public static void Start() { if (_t != null) return; _t = new Thread(Loop) { IsBackground = true, Name = "host link" }; _t.Start(); }
        static void Loop()
        {
            int miss = 0;
            while (!_quit)
            {
                if (TryConnect()) { miss = 0; Read(); Down(); if (_quit) return; Thread.Sleep(400); continue; }
                if (_host == null || _host.HasExited)
                {
                    if (_host != null && miss > 0) { Error = I18n.F("관리 기능이 바로 꺼졌습니다 (코드 {0}).", Code(_host)); Fire(); }
                    if (!File.Exists(Core)) { Error = I18n.F("{0} 파일이 없습니다. RackUp 을 다시 설치하세요.", "rackup-core.exe"); Fire(); Thread.Sleep(5000); continue; }
                    try { _host = Run("host --parent " + Process.GetCurrentProcess().Id); } catch (Exception ex) { Error = ex.Message; Kit.Log("호스트를 켜지 못함: " + ex.Message); Fire(); Thread.Sleep(5000); }
                }
                miss++; Thread.Sleep(Math.Min(5000, 200 + miss * 100));
            }
        }
        static int Code(Process p) { try { return p.ExitCode; } catch { return -1; } }
        static Process Run(string args) => Process.Start(new ProcessStartInfo(Core, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Kit.ExeDir });

        static bool TryConnect()
        {
            bool own = Environment.GetEnvironmentVariable("RACKUP_DATA") != null || Program.Demo;
            foreach (var svc in own ? new[] { false } : new[] { false, true })
            {
                var name = svc ? "RackUp.service" : PipeName;
                var p = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Impersonation);
                try
                {
                    p.Connect(250);
                    // 다른 프로그램이 같은 이름을 차지하고 있으면 말을 걸지 않음
                    if (!GetNamedPipeServerProcessId(p.SafePipeHandle.DangerousGetHandle(), out int pid) || !(svc ? ServicePid("RackUp") == pid : SameFile(ImagePath(pid), Core))) { p.Dispose(); Error = "pipe"; continue; }
                    lock (Lk) { _p = p; _w = new StreamWriter(p, new UTF8Encoding(false)) { NewLine = "\n" }; }
                    Service = svc; _ = Task.Run(Hello); return true;
                }
                catch (TimeoutException) { p.Dispose(); }
                catch (Exception ex) { p.Dispose(); Kit.Log("호스트에 붙지 못함: " + ex.Message); }
            }
            return false;
        }
        static async Task Hello()
        {
            try
            {
                var h = (J)await Call("hello"); Version = S(h, "version"); Open = B(h, "open"); Helper = B(h, "helper"); _key = S(h, "key"); Up = true; Error = null; Fire();
                // 서비스는 로그인한 사용자로 해야 하는 일(파일 · 터미널)을 일꾼에게 맡김
                if (Service && (_agent == null || _agent.HasExited)) _agent = Run("agent");
            }
            catch (Exception ex) { Kit.Log("hello: " + ex.Message); }
        }
        static void Read()
        {
            try
            {
                using (var r = new StreamReader(_p, new UTF8Encoding(false), false, 65536, true))
                {
                    string l;
                    while ((l = r.ReadLine()) != null)
                    {
                        J o; try { o = MiniJson.Obj(MiniJson.Parse(l)); } catch { continue; } if (o == null) continue;
                        if (o.TryGetValue("re", out var re) && re is double id) { TaskCompletionSource<J> t; lock (Wait) { if (Wait.TryGetValue((long)id, out t)) Wait.Remove((long)id); } t?.TrySetResult(o); }
                        else if (S(o, "ev") is string ev && ev.Length > 0)
                        {
                            var d = o.TryGetValue("data", out var x) ? x as J : null;
                            if (ev == "unlocked") { Open = true; Fire(); } else if (ev == "helper") { Helper = B(d, "on"); Fire(); }
                            try { Event?.Invoke(ev, d ?? new J()); } catch (Exception ex) { Kit.Log("알림 처리: " + ex.Message); }
                        }
                    }
                }
            }
            catch (Exception ex) { if (!_quit) Kit.Log("호스트와 끊김: " + ex.Message); }
        }
        static void Down()
        {
            lock (Lk) { try { _p?.Dispose(); } catch { } _p = null; _w = null; } Up = Open = Helper = false; List<TaskCompletionSource<J>> l; lock (Wait) { l = Wait.Values.ToList(); Wait.Clear(); }
            foreach (var t in l) t.TrySetResult(MiniJson.O("code", "closed", "error", I18n.T("연결이 끊겼습니다."))); Fire();
        }
        static void Fire() { try { Changed?.Invoke(); } catch (Exception ex) { Kit.Log("상태 처리: " + ex.Message); } }

        /// <summary>할 일 하나 부르기. 실패하면 HostError</summary>
        public static async Task<object> Call(string op, J args = null, int ms = 60000)
        {
            long id = Interlocked.Increment(ref _id); var t = new TaskCompletionSource<J>(TaskCreationOptions.RunContinuationsAsynchronously); lock (Wait) Wait[id] = t;
            try { lock (Lk) { if (_w == null) throw new HostError("closed", I18n.T("관리 기능이 아직 켜지지 않았습니다.")); _w.WriteLine(MiniJson.Write(MiniJson.O("id", (double)id, "op", op, "args", args ?? new J(), "lang", I18n.En ? "en" : "ko"))); _w.Flush(); } }
            catch (Exception ex) { lock (Wait) Wait.Remove(id); throw ex as HostError ?? new HostError("closed", ex.Message); }
            if (await Task.WhenAny(t.Task, Task.Delay(ms)).ConfigureAwait(false) != t.Task) { lock (Wait) Wait.Remove(id); throw new HostError("timeout", I18n.T("응답이 없습니다.")); }
            var o = t.Task.Result; if (S(o, "code") is string c && c.Length > 0) throw new HostError(c, S(o, "error")); return o.TryGetValue("data", out var d) ? d : null;
        }
        /// <summary>창을 닫거나 PC 가 꺼질 때: 짧게만 기다림</summary>
        public static bool Quick(string op, J args, int ms) { try { return Call(op, args, ms).Wait(ms + 100); } catch { return false; } }

        /// <summary>서비스 잠금 풀기: 관리자 확인(UAC) 한 번. 취소하면 false</summary>
        public static bool Unlock() => _key != null && Kit.RelaunchElevated("--elevate unlock --key " + _key, true);
        /// <summary>앱이 켠 호스트를 끔 (서비스는 그대로 둠)</summary>
        public static void Quit()
        {
            _quit = true; if (!Service && Up) Quick("quit", null, 1500); lock (Lk) { try { _p?.Dispose(); } catch { } }
            foreach (var p in new[] { _host, _agent }) try { if (p != null && !p.HasExited && !p.WaitForExit(p == _agent ? 200 : 4000)) p.Kill(); } catch { }
        }

        // ── 값 꺼내기 ──
        public static string S(J o, string k) => o != null && o.TryGetValue(k, out var v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : "";
        public static bool B(J o, string k) => o != null && o.TryGetValue(k, out var v) && v is bool b && b;
        public static J Sub(J o, string k) => o != null && o.TryGetValue(k, out var v) ? v as J : null;

        // ── 상대 프로세스 확인 ──
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeServerProcessId(IntPtr h, out int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint a, bool i, int pid); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, int f, StringBuilder b, ref int n);
        static string ImagePath(int pid) { var h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null; try { int n = 1024; var b = new StringBuilder(n); return QueryFullProcessImageNameW(h, 0, b, ref n) ? b.ToString() : null; } finally { CloseHandle(h); } }
        static bool SameFile(string a, string b) => a != null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManagerW(string m, string d, uint a); [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenServiceW(IntPtr h, string n, uint a);
        [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h); [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceStatusEx(IntPtr s, int l, int[] b, int n, out int need);
        static int ServicePid(string name)
        {
            var m = OpenSCManagerW(null, null, 1); if (m == IntPtr.Zero) return -1;
            try { var s = OpenServiceW(m, name, 4); if (s == IntPtr.Zero) return -1; try { var b = new int[9]; return QueryServiceStatusEx(s, 0, b, 36, out _) && b[7] != 0 ? b[7] : -1; } finally { CloseServiceHandle(s); } } finally { CloseServiceHandle(m); }
        }
    }
}
