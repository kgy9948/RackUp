// 이 PC 안의 통로 (이름 있는 파이프). 한 줄에 JSON 하나.
//  ① 앱 · 명령줄 → 호스트  : 같은 사용자만. 서비스일 때는 주인 사용자만 보기 권한으로 붙고, 관리자 확인(UAC)을 한 번 받아야 잠금이 풀림
//  ② 호스트 → 권한 도우미  : 고정된 목록(Op.Elevate)만. 서로의 실행 파일을 확인
//  ③ 서비스 → 로그인한 사용자의 앱(일꾼): 파일 · 터미널 · 화면 잠금처럼 사용자 권한으로 해야 하는 일
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace RackUp;

/// <summary>한 줄 JSON 으로 말하는 통로 하나. 요청(id) ↔ 답(re), 알림(ev)</summary>
public sealed class Line : IDisposable
{
    readonly Stream _s; readonly StreamReader _r; readonly SemaphoreSlim _w = new(1); readonly ConcurrentDictionary<long, TaskCompletionSource<Obj>> _wait = new(); long _id; volatile bool _closed;
    public Func<string, Obj, object> OnCall; public Action<string, Obj> OnEvent; public event Action Closed; public bool Open => !_closed; const int Max = 24 << 20;
    public Line(Stream s) { _s = s; _r = new StreamReader(s, new UTF8Encoding(false), false, 65536, true); }
    async Task Send(Obj o) { var b = Encoding.UTF8.GetBytes(Json.Write(o) + "\n"); await _w.WaitAsync(); try { await _s.WriteAsync(b); await _s.FlushAsync(); } finally { _w.Release(); } }
    async Task<string> ReadLine() { var l = await _r.ReadLineAsync(); return l != null && l.Length > Max ? throw new IOException("too long") : l; }
    public async Task Loop()
    {
        try
        {
            while (await ReadLine() is { } l)
            {
                var o = Json.TryObj(l); if (o == null) continue;
                if (o.Has("re")) { if (_wait.TryRemove(o.Long("re"), out var t)) t.TrySetResult(o); }
                else if (o.Str("ev") is { } ev) { try { OnEvent?.Invoke(ev, o.Sub("data") ?? new()); } catch (Exception ex) { Log.Write("pipe ev: " + ex.Message); } }
                else if (o.Str("op") is { } op)
                    _ = Task.Run(async () =>
                    {
                        long id = o.Long("id"); L.Lang = o.Str("lang"); Obj a;
                        try { a = new Obj("re", id, "data", OnCall == null ? throw new Fail("no_op", op) : OnCall(op, o.Sub("args") ?? new())); }
                        catch (Fail f) { a = new Obj("re", id, "code", f.Code, "error", f.Message, "extra", f.Extra); } catch (Exception ex) { Log.Write("pipe " + op + ": " + ex); a = new Obj("re", id, "code", "error", "error", ex.Message); }
                        try { await Send(a); } catch { }
                    });
            }
        }
        catch { }
        Dispose();
    }
    public object Call(string op, Obj args, int ms = 120000)
    {
        if (_closed) throw new Fail("closed", L.S("연결이 끊겼습니다.", "Disconnected.")); long id = Interlocked.Increment(ref _id); var t = new TaskCompletionSource<Obj>(TaskCreationOptions.RunContinuationsAsynchronously); _wait[id] = t;
        try { Send(new Obj("id", id, "op", op, "args", args ?? new(), "lang", L.Lang)).Wait(); if (!t.Task.Wait(ms)) throw new Fail("timeout", L.S("응답이 없습니다.", "No answer.")); } catch (AggregateException ex) { throw new Fail("closed", ex.InnerException?.Message ?? ex.Message); } finally { _wait.TryRemove(id, out _); }
        var r = t.Task.Result; if (r.Str("code") is { } c) throw c == "need_admin" ? new NeedAdmin(r.Str("error")) : new Fail(c, r.Str("error")) { Extra = r.Sub("extra") }; return r["data"];
    }
    public void Event(string ev, Obj data) { if (_closed) return; _ = Send(new Obj("ev", ev, "data", data)).ContinueWith(t => { if (t.IsFaulted) Dispose(); }); }
    public void Dispose() { if (_closed) return; _closed = true; try { _s.Dispose(); } catch { } foreach (var w in _wait.Values) w.TrySetResult(new Obj("code", "closed", "error", L.S("연결이 끊겼습니다.", "Disconnected."))); try { Closed?.Invoke(); } catch { } }
}

public static class PipeNet
{
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeClientProcessId(IntPtr h, out int pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeServerProcessId(IntPtr h, out int pid);
    public static int ClientPid(NamedPipeServerStream p) { if (!App.Win) return 0; return GetNamedPipeClientProcessId(p.SafePipeHandle.DangerousGetHandle(), out var i) ? i : 0; }
    public static int ServerPid(NamedPipeClientStream p) { if (!App.Win) return 0; return GetNamedPipeServerProcessId(p.SafePipeHandle.DangerousGetHandle(), out var i) ? i : 0; }
    /// <summary>같은 폴더의 RackUp.exe (창). 명령줄 · 호스트는 rackup-core.exe</summary>
    public static string AppExe { get { var e = Path.Combine(Path.GetDirectoryName(App.Exe) ?? ".", "RackUp.exe"); return App.Win && !string.Equals(e, App.Exe, StringComparison.OrdinalIgnoreCase) && File.Exists(e) ? e : null; } }
    /// <summary>파이프에 붙은 것이 우리 프로그램인가 (같은 사용자의 아무 프로그램이나 관리 통로를 쓰지 못하게). 서비스는 실행 파일이 따로 있으므로 이름 · 버전 정보로는 믿지 않고 권한으로만 가름</summary>
    public static bool Ours(int pid) => SameExe(pid) || AppExe is { } e && SameExe(pid, e);
    public static bool SameExe(int pid, string exe = null) => pid > 0 && Win.N.ImagePath(pid) is { } q && (string.Equals(q, exe ?? App.Exe, StringComparison.OrdinalIgnoreCase) || exe == null && string.Equals(q, Win.N.ImagePath(Environment.ProcessId), StringComparison.OrdinalIgnoreCase));
    /// <summary>서비스 이름의 SID (NT SERVICE\이름): 이름의 SHA-1 로 정해짐</summary>
    public static SecurityIdentifier ServiceSid(string name) { var h = System.Security.Cryptography.SHA1.HashData(Encoding.Unicode.GetBytes(name.ToUpperInvariant())); return new SecurityIdentifier("S-1-5-80-" + string.Join("-", Enumerable.Range(0, 5).Select(i => BitConverter.ToUInt32(h, i * 4)))); }
    public static string UserSid => WindowsIdentity.GetCurrent().User?.Value ?? "";
    /// <summary>호스트 파이프 이름: 데이터 폴더마다 하나 (포터블 · 시험이 겹치지 않게)</summary>
    public static string Name(bool service) => service ? "RackUp.service" : "RackUp." + U.Sha(App.DataDir.ToLowerInvariant())[..16];
    public static NamedPipeServerStream Listen(string name, bool first, params (SecurityIdentifier sid, PipeAccessRights r)[] who)
    {
        if (!App.Win) return new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var ps = new PipeSecurity(); ps.SetAccessRuleProtection(true, false); foreach (var (s, r) in who) ps.AddAccessRule(new PipeAccessRule(s, r, AccessControlType.Allow)); ps.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        // first: 같은 이름을 다른 프로그램이 먼저 차지했으면 실패 (가로채기 막기)
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | (first ? (PipeOptions)0x80000 : 0), 65536, 65536, ps);
    }
    public static (SecurityIdentifier, PipeAccessRights) Me => (WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl);
    public static (SecurityIdentifier, PipeAccessRights) Admins => (new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize);
    public static (SecurityIdentifier, PipeAccessRights) Rw(SecurityIdentifier s) => (s, PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize);
}

/// <summary>① 앱 · 명령줄이 붙는 문</summary>
public sealed class LocalPipe(Host h)
{
    readonly List<Line> _l = new(); volatile bool _stop; public readonly ConcurrentDictionary<int, bool> Pids = new(); public Line Agent; public string Name = PipeNet.Name(App.AsService);
    public int Count { get { lock (_l) return _l.Count; } }
    public void Broadcast(string ev, Obj d) { List<Line> l; lock (_l) l = _l.ToList(); foreach (var x in l) x.Event(ev, d); }
    public void Start() => _ = Task.Run(async () =>
    {
        bool first = true;
        while (!_stop)
        {
            NamedPipeServerStream p;
            try
            {
                if (!App.Win) p = PipeNet.Listen(Name, first); else if (!App.AsService) p = PipeNet.Listen(Name, first, PipeNet.Me);
                else { var w = new List<(SecurityIdentifier, PipeAccessRights)> { PipeNet.Me, PipeNet.Admins }; if (h.Cfg.Ui.Str("ownerSid") is { Length: > 0 } o) w.Add(PipeNet.Rw(new SecurityIdentifier(o))); p = PipeNet.Listen(Name, first, w.ToArray()); }
                first = false;
            }
            catch (Exception ex) { Log.Write("pipe: " + ex.Message); await Task.Delay(3000); continue; }
            try { await p.WaitForConnectionAsync(); } catch { p.Dispose(); continue; }
            _ = Task.Run(() => Serve(p));
        }
    });
    void Serve(NamedPipeServerStream p)
    {
        int pid = PipeNet.ClientPid(p); bool? elev = null; if (App.Win && !App.AsService && !PipeNet.Ours(pid)) { Log.Write("pipe: refused " + U.Clean(Path.GetFileName(Win.N.ImagePath(pid) ?? "?"), 60)); p.Dispose(); return; }
        // 붙은 쪽이 관리자 권한인지: 첫 줄을 읽은 뒤에야 물어볼 수 있음 (Windows 규칙)
        bool Elevated() { if (elev is { } v) return v; if (!App.Win || !App.AsService) return (elev = false).Value; bool r = false; try { p.RunAsClient(() => { using var id = WindowsIdentity.GetCurrent(); r = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }); } catch (Exception ex) { Log.Write("pipe who: " + ex.Message); } elev = r; return r; }
        // 서비스일 때: 권한 상승이 안 된 앱은 보기만. 관리자 확인을 한 번 받으면 풀림 (사용자 권한의 나쁜 프로그램이 조용히 SYSTEM 일을 시키지 못하게)
        bool open = !App.AsService; var l = new Line(p); var key = U.B64(U.Rand(12)); var s = new Session { Id = "pipe" + pid, Name = L.S("이 PC 의 앱", "App on this PC"), Net = Net.Loop, Ip = "127.0.0.1", Role = Role.View, Via = "local", Files = true }; if (pid > 0) Pids[pid] = true;
        l.OnCall = (op, a) =>
        {
            if (!open && Elevated()) open = true;
            switch (op)
            {
                case "hello": return new Obj("version", App.Version, "service", App.AsService, "open", open, "key", key, "demo", App.Demo, "pid", Environment.ProcessId, "helper", h.Helper.Ready);
                case "unlock": if (App.AsService && !Elevated()) throw new NeedAdmin(); return Unlock(a.Str("key")) ? new Obj("ok", true) : throw new Fail("gone", "key");
                case "agent": if (!App.Split || Agent is { Open: true }) throw new Fail("args", "agent"); Agent = l; return new Obj("ok", true);
                case "quit": if (App.AsService || !open) throw new Fail("forbidden", "quit"); _ = Task.Run(async () => { await Task.Delay(100); h.Quit(); }); return new Obj("ok", true);
            }
            return Ops.Invoke(new Ctx { H = h, Local = open, S = s, Ip = "127.0.0.1", Via = "127.0.0.1" }, op, a);
        };
        lock (_unlock) _unlock[key] = () => { open = true; l.Event("unlocked", new()); }; lock (_l) _l.Add(l);
        l.Closed += () => { lock (_l) _l.Remove(l); lock (_unlock) _unlock.Remove(key); Pids.TryRemove(pid, out _); if (Agent == l) Agent = null; }; l.Loop().Wait();
    }
    readonly Dictionary<string, Action> _unlock = new(); bool Unlock(string k) { lock (_unlock) if (k != null && _unlock.TryGetValue(k, out var f)) { f(); return true; } return false; }
    public void Stop() { _stop = true; List<Line> l; lock (_l) l = _l.ToList(); foreach (var x in l) x.Dispose(); }

    /// <summary>돌고 있는 호스트에 붙기. 없으면 null</summary>
    public static Line Connect(int ms = 400)
    {
        foreach (var svc in App.Win && !App.Demo && Environment.GetEnvironmentVariable("RACKUP_DATA") == null ? new[] { false, true } : new[] { false })
        {
            var name = PipeNet.Name(svc); if (App.Win && !File.Exists(@"\\.\pipe\" + name)) continue; var p = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Impersonation);
            try { p.Connect(ms); if (svc && PipeNet.ServerPid(p) != Win.WService.Pid(Win.WService.HostName) || !svc && App.Win && !PipeNet.SameExe(PipeNet.ServerPid(p))) { p.Dispose(); continue; } var l = new Line(p); _ = l.Loop(); return l; } catch { p.Dispose(); }
        }
        return null;
    }
}

/// <summary>② 권한 도우미. 관리자 권한으로 돌면서 고정된 일만 한다</summary>
public sealed class Helper(Host h)
{
    Line _l; int _pid; static int _helperPid, _hostPid; public bool Ready => _l?.Open == true; public string State = ""; public event Action Changed; public const string SvcPipe = "RackUp.helper";
    /// <summary>RackUp 이 켠 프로세스 (끄지 못하게)</summary>
    public static bool IsOurs(int pid) => pid == _helperPid || pid == _hostPid || Host.Current?.Pipe?.Pids.ContainsKey(pid) == true;
    public object Call(string op, Obj a, bool quiet = false) => (quiet ? _l ?? throw new NeedAdmin() : Use()).Call(op, a, 900000);
    /// <summary>쓰는 동안만: 30분 동안 맡긴 일이 없으면 저절로 꺼짐</summary>
    Line Use() { _used = Environment.TickCount64; return _l ?? throw new NeedAdmin(); }

    /// <summary>UAC 창을 띄워 도우미 켜기 (PC 앞의 사용자가 허용해야 함)</summary>
    public object Launch()
    {
        if (Ready) return new Obj("ok", true); if (App.Demo) return new Obj("ok", true); if (!App.Win) throw new Fail("unsupported", L.S("Linux 에서는 'sudo rackup service on' 으로 시스템 서비스로 켜세요.", "On Linux run it as a system service: sudo rackup service on")); if (App.AsService) throw new Fail("unsupported", "service");
        var name = "RackUp.h." + U.B64(U.Rand(18)); var p = PipeNet.Listen(name, true, PipeNet.Me, PipeNet.Admins); bool ok = false;
        try
        {
            // 옆에 RackUp.exe 가 있으면 그것이 다리가 됨 (확인 창에 앱 이름이 나오고, 정해진 인자만 받음)
            var via = PipeNet.AppExe; try { using var pr = Process.Start(new ProcessStartInfo(via ?? App.Exe, $"{(via != null ? "--elevate " : "")}helper --pipe {name} --parent {Environment.ProcessId}") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); } catch (System.ComponentModel.Win32Exception) { throw new Fail("denied", L.S("관리자 확인을 취소했습니다.", "The administrator prompt was cancelled.")); }
            var t = p.WaitForConnectionAsync(); if (!t.Wait(20000)) throw new Fail("timeout", L.S("도우미가 켜지지 않았습니다.", "The helper did not start.")); int pid = PipeNet.ClientPid(p); if (!PipeNet.SameExe(pid)) throw new Fail("denied", "helper");
            Attach(new Line(p), pid); ok = true; return new Obj("ok", true);
        }
        finally { if (!ok) p.Dispose(); }
    }
    void Attach(Line l, int pid) { _l = l; _pid = _helperPid = pid; l.Closed += () => { if (_l == l) { _l = null; _helperPid = 0; Changed?.Invoke(); } }; _ = l.Loop(); Log.Write("helper on"); _used = Environment.TickCount64; if (!App.AsService) { _idle ??= new Timer(_ => { if (Ready && Environment.TickCount64 - _used > 30 * 60000) { Log.Write("helper off (idle)"); Stop(); } }, null, 60000, 60000); } l.OnEvent = (ev, d) => { if (ev == "log") Log.Write("helper: " + U.Clean(d.Str("t"), 400)); }; Changed?.Invoke(); }
    Timer _idle; long _used;
    /// <summary>서비스로 돌 때: SYSTEM 도우미 서비스에 붙기 (끊기면 다시)</summary>
    public void AttachService() => _ = Task.Run(async () =>
    {
        while (true)
        {
            if (!Ready) try { var p = new NamedPipeClientStream(".", SvcPipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification); await p.ConnectAsync(3000); if (PipeNet.SameExe(PipeNet.ServerPid(p))) Attach(new Line(p), PipeNet.ServerPid(p)); else p.Dispose(); } catch { }
            await Task.Delay(3000);
        }
    });
    public void Stop() => _l?.Dispose();

    // ── 도우미 쪽 ──
    /// <summary>목록에 있는 일만. 인자 검사와 보호 검사는 op 안에서 한 번 더 함</summary>
    public static object Serve(string op, Obj a)
    {
        if (!Ops.All.TryGetValue(op, out var o) || !o.Elevate) { Log.Write("helper refused: " + U.Clean(op, 60)); throw new Fail("forbidden", "not allowed in helper: " + U.Clean(op, 60)); }
        L.Lang = a.Str("_lang"); if (o.Role >= Role.Operate) Log.Write("helper: " + op); return o.Run(new Ctx { InHelper = true, Local = true, Via = a.Str("_via") }, a);
    }
    public static int RunUser(string pipe, int parent)
    {
        if (!Win.N.IsAdmin || !pipe.StartsWith("RackUp.h.")) return 2; using var p = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        p.Connect(10000); int sp = PipeNet.ServerPid(p); if (sp != parent || !PipeNet.SameExe(sp)) { Log.Write("helper: wrong caller"); return 3; } _hostPid = parent;
        var l = new Line(p) { OnCall = Serve };
        // 관리자 권한으로는 사용자 폴더에 파일을 쓰지 않음 (바로가기를 심어 다른 파일을 덮게 하는 것 막기). 기록은 파이프로 호스트에
        InHelper = true; Log.Sink = t => l.Event("log", new Obj("t", t)); try { using var pp = Process.GetProcessById(parent); pp.EnableRaisingEvents = true; pp.Exited += (_, _) => { Win.WProg.Free(); Environment.Exit(0); }; l.Loop().Wait(); } catch { } Win.WProg.Free(); return 0;   // 묶어 둔 상한은 풀고 끝남
    }
    /// <summary>이 프로세스가 관리자 권한 도우미인지</summary>
    public static bool InHelper;
    public static void RunService(CancellationToken ct)
    {
        InHelper = true;
        var host = PipeNet.ServiceSid(Win.WService.HostName); bool first = true;
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream p; try { p = PipeNet.Listen(SvcPipe, first, PipeNet.Me, PipeNet.Rw(host)); first = false; } catch (Exception ex) { Log.Write("helper pipe: " + ex.Message); if (ct.WaitHandle.WaitOne(3000)) return; continue; }
            try { p.WaitForConnectionAsync(ct).Wait(ct); int pid = PipeNet.ClientPid(p); if (!PipeNet.SameExe(pid)) { p.Dispose(); continue; } _hostPid = pid; _ = new Line(p) { OnCall = Serve }.Loop().ContinueWith(_ => Win.WProg.Free()); } catch { p.Dispose(); }
        }
    }
}
