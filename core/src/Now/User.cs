// 다른 Now 앱을 '로그인한 사용자'로 다루는 쪽: 찾기 · 상태 묻기 · 켜기 · 끄기 · 자동 실행 · 기록 · 업데이트.
//  서비스로 돌 때는 사용자 앱의 일꾼(Agent)이, 아닐 때는 같은 프로세스가 한다.
//  받는 것은 앱 이름과 정해진 일의 이름뿐이다. 실행할 파일은 설치 기록에서, 인자는 우리 설명 파일에서만 가져온다 (밖에서 온 글은 명령줄에 들어가지 않음, 셸을 거치지 않음).
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RackUp.Win;

namespace RackUp;

public static class NowUser
{
    // ── 시험(127.0.0.1 로 묶음)에서는 진짜 설치 기록 · 앱을 절대 보지 않음: 가짜 앱 폴더만, 없으면 앱이 하나도 없는 PC ──
    static readonly string Fake = Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" ? Environment.GetEnvironmentVariable("RACKUP_TEST_NOW") ?? App.DataDir : null;
    public static object Do(Host h, string what, Obj a) => what switch
    {
        "scan" => Scan(h, a), "status" => Status(One(h, a), a), "act" => Act(h, One(h, a), a), "start" => Start(One(h, a), a), "quit" => Quit(One(h, a)), "kill" => Kill(One(h, a)), "auto" => Auto(One(h, a), a.Bool("on")),
        "log" => LogText(One(h, a), a.Int("max", 300)), "report" => Report(One(h, a)), "launch" => Launch(h, a), "check" => CheckDir(a.Str("dir")), _ => throw new Fail("no_op", what)
    };

    // ── 찾기 ──
    sealed class Inst { public Obj Spec; public string Id, Dir, Ver, Src; public bool All; public List<Obj> Procs = new(); public string Exe => Path.Combine(Dir, NowSpec.ExeIn(Spec, Dir) ?? NowSpec.Exe(Spec)); public string Cli { get { var c = Path.ChangeExtension(Exe, ".com"); return File.Exists(c) ? c : Exe; } } public bool Portable => File.Exists(Path.Combine(Dir, "portable.txt")); }
    static readonly object Lk = new(); static List<Inst> _inst; static long _instAt; static string _instKey = ""; static readonly ConcurrentDictionary<int, (IntPtr h, string id, long start)> _open = new(); static readonly ConcurrentQueue<Obj> _ended = new();
    static readonly EnumerationOptions Top = new() { IgnoreInaccessible = true };

    static List<Inst> Installed(Obj a, bool fresh = false)
    {
        var extra = a.List("extra")?.OfType<Obj>().ToList() ?? new(); var key = Json.Write(extra);
        lock (Lk)
        {
            if (!fresh && _inst != null && key == _instKey && Environment.TickCount64 - _instAt < 30000) return _inst; var r = new List<Inst>();
            void Add(Obj s, string dir, string ver, string src, bool all) { try { if (string.IsNullOrWhiteSpace(dir)) return; dir = Path.GetFullPath(Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"'))).TrimEnd('\\'); if (dir.StartsWith(@"\\") || r.Any(x => x.Id == s.Str("id")) || NowSpec.ExeIn(s, dir) is not { } exe) return; if (string.IsNullOrEmpty(ver)) ver = FileVersionInfo.GetVersionInfo(Path.Combine(dir, exe)).ProductVersion ?? ""; r.Add(new Inst { Spec = s, Id = s.Str("id"), Dir = dir, Ver = U.Clean(ver.Split('+')[0], 20), Src = src, All = all }); } catch (Exception ex) when (ex is not Fail) { } }
            foreach (var s in NowSpec.All.Values)
            {
                if (Fake != null) { if (File.Exists(Path.Combine(Fake, "apps.json"))) foreach (var f in (Json.Parse(File.ReadAllText(Path.Combine(Fake, "apps.json"))) as List<object>).OfType<Obj>().Where(x => x.Str("id") == s.Str("id"))) Add(s, f.Str("dir"), f.Str("ver"), "setup", false); }
                else if (App.Win)
                {
                    foreach (var kn in new[] { NowSpec.Base(s), s.Str("id") }.Distinct(StringComparer.OrdinalIgnoreCase)) foreach (var (hv, vw) in new[] { (RegistryHive.CurrentUser, RegistryView.Default), (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32) })
                        try { using var b = RegistryKey.OpenBaseKey(hv, vw); using var k = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + kn); if (k == null) continue; var d = k.GetValue("InstallLocation") as string; if (string.IsNullOrEmpty(d) && k.GetValue("DisplayIcon") is string ic) d = Path.GetDirectoryName(WStartup.ExePart(ic.Split(',')[0])); Add(s, d, k.GetValue("DisplayVersion") as string, "setup", hv == RegistryHive.LocalMachine); } catch { }
                    if (s.Sub("find") is { } fi)
                    {
                        if (fi.Str("service") is { } sv) try { using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + sv); var img = WStartup.ExePart(k?.GetValue("ImagePath") as string); if (img.Length > 0) { Add(s, Path.GetDirectoryName(img), null, "service", true); Add(s, Path.GetDirectoryName(Path.GetDirectoryName(img)), null, "service", true); } } catch { }
                        foreach (var fo in fi.Strs("folder")) Add(s, fo, null, "folder", true);
                    }
                }
                foreach (var x in extra.Where(x => x.Str("id") == s.Str("id"))) Add(s, x.Str("dir"), null, "added", false);
            }
            _inst = r; _instKey = key; _instAt = Environment.TickCount64; return r;
        }
    }
    static Inst One(Host h, Obj a) { if (!a.Has("status")) h.Col.Stale(); var id = a.Str("id"); NowSpec.Get(id); var i = Installed(a).FirstOrDefault(x => x.Id == id) ?? Installed(a, true).FirstOrDefault(x => x.Id == id) ?? throw new Fail("gone", L.S("이 PC 에 설치되어 있지 않습니다.", "Not installed on this PC.")); Fill(h, new() { i }); return i; }
    static object CheckDir(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Path.IsPathFullyQualified(dir) || dir.StartsWith(@"\\")) throw new Fail("args", L.S("이 PC 의 폴더 주소를 통째로 넣으세요. 예: D:\\Apps\\PackRat", "Enter a full folder path on this PC, e.g. D:\\Apps\\PackRat")); dir = Path.GetFullPath(dir).TrimEnd('\\'); if (File.Exists(dir)) dir = Path.GetDirectoryName(dir);
        var s = NowSpec.All.Values.FirstOrDefault(x => NowSpec.ExeIn(x, dir) != null) ?? throw new Fail("gone", L.S("그 폴더에 Now 앱이 없습니다.", "There is no Now app in that folder.")); return new Obj("id", s.Str("id"), "dir", dir);
    }
    /// <summary>실행 중인 것: 이름과 자리가 모두 맞는 것만. 자리가 다른 것은 '다른 폴더에서 켜짐'으로만 알림</summary>
    static List<Obj> Fill(Host h, List<Inst> l)
    {
        var ps = h.Col.Procs(); lock (OwnLk) { }   // 방금 켠 '묻는 프로그램'의 번호가 적힐 때까지 기다림 (앱이 켜진 것으로 잘못 보지 않게)
        var by = ps.Where(p => p.Int("session") != 0 || true).GroupBy(p => p.Str("name", ""), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase); var other = new List<Obj>(); foreach (var i in l) i.Procs = new();
        foreach (var s in l.Select(i => i.Spec).Concat(l.Count > 1 ? NowSpec.All.Values : Array.Empty<Obj>()).DistinctBy(x => x.Str("id")))
        {
            var i = l.FirstOrDefault(x => x.Id == s.Str("id")); foreach (var n in NowSpec.Exes(s)) if (by.TryGetValue(n, out var hit)) foreach (var p in hit)
            {
                var path = p.Str("path", ""); if (_own.ContainsKey(p.Int("pid"))) continue;
                if (i != null && (path.Length == 0 && Fake == null || Path.GetDirectoryName(path) is { } d && d.Equals(i.Dir, StringComparison.OrdinalIgnoreCase))) i.Procs.Add(p); else if (Fake == null && path.Length > 0 && !other.Any(x => x.Str("id") == s.Str("id"))) other.Add(new Obj("id", s.Str("id"), "dir", Path.GetDirectoryName(path), "ver", Ver(path)));
            }
        }
        return other;
    }
    static string Ver(string f) { try { return U.Clean((FileVersionInfo.GetVersionInfo(f).ProductVersion ?? "").Split('+')[0], 20); } catch { return ""; } }
    static readonly object OwnLk = new(); static readonly ConcurrentDictionary<int, object> _own = new();   // 상태를 물으려고 잠깐 켠 것 (앱이 켜진 것으로 세지 않음)

    static object Scan(Host h, Obj a)
    {
        if (a.Bool("force")) h.Col.Stale(); var l = Installed(a, a.Bool("fresh")); var other = Fill(h, l); var kids = new Dictionary<int, List<Obj>>(); foreach (var p in h.Col.Procs()) { var k = p.Int("ppid"); if (!kids.TryGetValue(k, out var c)) kids[k] = c = new(); c.Add(p); } var au = Autos(); var r = new List<object>();
        foreach (var i in l)
        {
            double cpu = 0, io = 0; long mem = 0; var seen = new HashSet<int>(); void Sum(Obj p) { if (!seen.Add(p.Int("pid"))) return; cpu += p.Num("cpu"); io += p.Num("io"); mem += p.Long("mem"); if (kids.TryGetValue(p.Int("pid"), out var c)) foreach (var x in c) if (x.Long("start") >= p.Long("start")) Sum(x); } foreach (var p in i.Procs) { Sum(p); Watch(p, i.Id); }
            var o = new Obj("id", i.Id, "dir", i.Dir, "ver", i.Ver, "src", i.Src, "all", i.All, "pids", i.Procs.Select(p => (object)p.Int("pid")).ToList(), "tree", seen.Select(x => (object)x).ToList(), "since", i.Procs.Count == 0 ? 0L : i.Procs.Min(p => p.Long("start")), "cpu", Math.Round(cpu, 1), "mem", mem, "io", Math.Round(io)); o["auto"] = AutoOf(i, au); if (a.Bool("err")) o["err"] = LastError(i); r.Add(o);
        }
        Reap(); var ended = new List<object>(); while (_ended.TryDequeue(out var e)) ended.Add(e); if (l.Any(i => i.Procs.Count > 0) && a.Bool("net")) Conns(r); return new Obj("apps", r, "other", other.Cast<object>().ToList(), "ended", ended, "elevated", Split);
    }
    static void Conns(List<object> apps) { try { var c = App.Win ? WNet.Conns(true) : null; if (c is not IEnumerable<Obj> l) return; var n = l.Where(x => x.Str("state") == "established").GroupBy(x => x.Int("pid")).ToDictionary(g => g.Key, g => g.Count()); foreach (var o in apps.OfType<Obj>()) o["conns"] = o.List("tree").Sum(p => n.GetValueOrDefault((int)p)); } catch { } }

    // 끝난 까닭: 켜져 있는 동안 손잡이를 쥐고 있다가 종료 코드를 봄
    const uint SYNC = 0x100000; [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms); [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    static void Watch(Obj p, string id) { int pid = p.Int("pid"); if (!App.Win || _open.ContainsKey(pid)) return; var h = N.OpenProcess(N.QUERY | SYNC, false, pid); if (h == 0) h = N.OpenProcess(SYNC, false, pid); if (h != 0) _open[pid] = (h, id, p.Long("start")); }
    static void Reap() { foreach (var (pid, x) in _open.ToArray()) if (WaitForSingleObject(x.h, 0) == 0) { long c = GetExitCodeProcess(x.h, out var e) ? e : -1; _open.TryRemove(pid, out _); N.CloseHandle(x.h); _ended.Enqueue(new Obj("id", x.id, "pid", pid, "code", c)); } }

    /// <summary>관리자 권한으로 나뉘어 켜진 상태(UAC 의 반대쪽): 사용자 폴더의 프로그램을 관리자로 돌리게 되므로 아무 앱도 실행하지 않음</summary>
    static unsafe bool Split { get { if (!App.Win) return false; if (!N.OpenProcessToken(N.GetCurrentProcess(), 8, out var t)) return false; int e = 0; try { return N.GetTokenInformation(t, 18, &e, 4, out _) && e == 2; } finally { N.CloseHandle(t); } } }
    static void Safe() { if (Split && Fake == null) throw new Fail("elevated", L.S("RackUp 이 관리자 권한으로 켜져 있어 다른 앱을 실행하지 않습니다. RackUp 을 보통 방법으로 다시 켜세요.", "RackUp is running as administrator, so it does not start other apps. Start RackUp normally.")); }

    // ── 명령 부르기 ──
    static readonly SemaphoreSlim Turn = new(2); const int MaxOut = 2 << 20; public readonly record struct Out(int Code, string Text, string Err, string Bad);
    /// <summary>앱의 명령줄을 창 없이 부름: 시간 · 크기 제한, 넘으면 끝냄. 입력은 바로 닫음 (암호를 묻는 앱은 실패로 끝남)</summary>
    static Out Run(Inst i, IEnumerable<string> args, int ms, CancellationToken ct = default, bool quiet = false)
    {
        Safe(); var mark = new object(); var si = new ProcessStartInfo(i.Cli) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false), WorkingDirectory = i.Dir }; foreach (var x in args) si.ArgumentList.Add(x); foreach (var k in si.Environment.Keys.Where(k => k.StartsWith("RACKUP_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("WEBVIEW2_", StringComparison.OrdinalIgnoreCase)).ToList()) si.Environment.Remove(k);
        if (!Turn.Wait(Math.Max(ms, 15000), ct)) return new(-1, "", "", "busy"); Process p = null;
        try
        {
            try { lock (OwnLk) { p = Process.Start(si); _own[p.Id] = mark; } } catch (System.ComponentModel.Win32Exception ex) { return new(-1, "", ex.Message, ex.NativeErrorCode == 740 ? "admin" : "start"); }
            if (quiet) try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { } try { p.StandardInput.Close(); } catch { } bool over = false;
            // 읽기는 전용 스레드에서: 스레드 풀이 바쁘면 답이 빈 것처럼 보이는 일이 없게
            StringBuilder to = new(), te = new(); Thread Reader(StreamReader r, StringBuilder sb) { var t = new Thread(() => { try { var b = new char[8192]; int n; while (!over && (n = r.Read(b, 0, b.Length)) > 0) lock (sb) { if (sb.Length + n > MaxOut) { over = true; break; } sb.Append(b, 0, n); } } catch { } }) { IsBackground = true }; t.Start(); return t; }
            var o = Reader(p.StandardOutput, to); var e = Reader(p.StandardError, te); bool ok = false; long end = Environment.TickCount64 + ms; while (Environment.TickCount64 < end && !over && !ct.IsCancellationRequested) if (p.WaitForExit(50)) { ok = true; break; }
            if (!ok || over) { try { p.Kill(true); } catch { } ct.ThrowIfCancellationRequested(); return new(-1, "", "", over ? "huge" : "timeout"); }
            // 끝났는데 딸린 프로그램이 출력을 붙잡고 있으면 조금만 더 기다리고 받은 데까지 씀
            o.Join(2000); e.Join(500); if (over) return new(-1, "", "", "huge"); lock (to) lock (te) return new(p.ExitCode, to.ToString(), U.Cut(te.ToString(), 2000), null);
        }
        // 정말 끝난 뒤에, 내가 적은 표시만 지움 (Windows 는 번호를 곧바로 다시 씀)
        finally { Turn.Release(); if (p != null) { int id = p.Id; var q = p; _ = Task.Run(async () => { try { while (!q.HasExited) await Task.Delay(500); } catch { } await Task.Delay(3000); q.Dispose(); _own.TryRemove(new KeyValuePair<int, object>(id, mark)); }); } }
    }
    static string Why(Out r, Obj j = null) => r.Bad switch { "timeout" => L.S("앱이 제때 답하지 않았습니다.", "The app did not answer in time."), "huge" => L.S("앱의 답이 너무 커서 읽지 않았습니다.", "The app's answer was too large to read."), "admin" => L.S("이 앱은 관리자 확인이 필요해 여기서는 할 수 없습니다. 그 PC 에서 여세요.", "This app needs admin approval. Open it on that PC."), "busy" => L.S("다른 앱의 답을 기다리는 중입니다. 잠시 뒤에 다시 하세요.", "Still waiting for other apps. Try again shortly."), "start" => L.S("앱을 실행하지 못했습니다.", "Could not run the app."), _ => U.Clean(j?.Str("message") ?? j?.Str("error") ?? LastLine(r.Err) ?? LastLine(r.Text) ?? "", 200) is { Length: > 0 } m ? m : L.S($"앱이 하지 못했다고 답했습니다 ({r.Code}).", $"The app reported a failure ({r.Code}).") };
    static string LastLine(string s) => s?.Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0);

    /// <summary>상태 하나: {data, code} 또는 {bad, why}. 답이 JSON 이 아니어도(앱이 고장 나도) 오류로만 다룸</summary>
    static object Status(Inst i, Obj a)
    {
        var s = NowSpec.Rows(i.Spec, "status").FirstOrDefault(x => x.Str("id") == a.Str("status")) ?? throw new Fail("args", "status"); if (!NowSpec.AtLeast(i.Ver, s.Str("min"))) return new Obj("old", true); if (s.Str("need") == "run" && i.Procs.Count == 0) return new Obj("off", true);
        if (s.Str("file") is { } f) { try { var p = Path.GetFullPath(f.Replace("{dir}", i.Dir)); if (!p.StartsWith(i.Dir + "\\", StringComparison.OrdinalIgnoreCase)) throw new Fail("args", "file"); using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); if (fs.Length > MaxOut) return new Obj("bad", "huge", "why", Why(new(0, "", "", "huge"))); return new Obj("data", Json.ParseObj(new StreamReader(fs, Encoding.UTF8).ReadToEnd()), "code", 0L); } catch (Exception ex) when (ex is not Fail) { return new Obj("bad", "file", "why", L.S("상태 파일을 읽지 못했습니다.", "Could not read the status file.")); } }
        var r = Run(i, s.Strs("args"), s.Int("ms", 12000), default, true); if (r.Bad != null) return new Obj("bad", r.Bad, "why", Why(r)); object data;
        if (s.Sub("text") is { } tx) { var o = new Obj(); foreach (var (k, v) in tx) { var x = (string)v; bool cnt = x.StartsWith("count:"); var m = Regex.Matches(r.Text, cnt ? x[6..] : x, RegexOptions.Multiline | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)); o[k] = cnt ? (long)m.Count : m.Count > 0 ? m[0].Groups[1].Value.Trim() : null; } data = o; }
        else if (!s.Strs("args").Contains("--json")) data = new Obj(); else { try { data = Json.Parse(r.Text); } catch (JsonException2 ex) { Log.Write($"now {i.Id}: exit {r.Code}, {r.Text.Length} chars, {ex.Message}"); return new Obj("bad", "json", "why", L.S("앱의 답을 알아볼 수 없습니다.", "The app's answer could not be understood.")); } if (data is not (Obj or List<object>)) return new Obj("bad", "json", "why", L.S("앱의 답을 알아볼 수 없습니다.", "The app's answer could not be understood.")); }
        return new Obj("data", data, "code", (long)r.Code);
    }

    // ── 앱에 정해 둔 일 ──
    static object Act(Host h, Inst i, Obj a)
    {
        var s = NowSpec.Rows(i.Spec, "actions").FirstOrDefault(x => x.Str("id") == a.Str("act")) ?? throw new Fail("args", "act"); if (!NowSpec.AtLeast(i.Ver, s.Str("min"))) throw new Fail("old", L.S($"{i.Spec.Str("name")} {s.Str("min")} 부터 됩니다.", $"Needs {i.Spec.Str("name")} {s.Str("min")} or newer.")); if (s.Str("need") == "run" && i.Procs.Count == 0) throw new Fail("off", L.S("앱이 꺼져 있습니다. 먼저 켜세요.", "The app is not running. Start it first."));
        if (s.Bool("job")) return h.Jobs.Start("now", i.Spec.Str("name") + " · " + NowSpec.T(s), j => { j.Now = NowSpec.T(s); j.Result = Go(j.Cts.Token); }).ToObj(); return Go(default);
        Obj Go(CancellationToken ct)
        {
            var r = Run(i, s.Strs("args"), s.Int("ms", 30000), ct); if (r.Bad != null) throw new Fail(r.Bad, Why(r)); object d = null; if (s.Strs("args").Contains("--json")) try { d = Json.Parse(r.Text); } catch { } var o = d as Obj; bool ok = (s.List("ok")?.Any(x => Convert.ToInt32(x) == r.Code) ?? r.Code == 0) && o?.Bool("ok", true) != false; if (!ok) throw new Fail("app", Why(r, o));
            var rows = NowSpec.Rows(s, "result"); return new Obj("ok", true, "text", d == null || rows.Count == 0 ? null : NowSpec.Line(d, rows, false));
        }
    }

    // ── 켜기 · 끄기 ──
    static object Start(Inst i, Obj a)
    {
        if (i.Spec.Str("ctl") == "service") throw new Fail("unsupported", L.S("Windows 서비스로 도는 앱입니다. '서비스' 페이지에서 켜고 끄세요.", "This runs as a Windows service. Use the Services page.")); bool open = a.Bool("open"); if (i.Procs.Count > 0 && !open) return new Obj("ok", true, "already", true); Safe();
        var si = new ProcessStartInfo(i.Exe) { WorkingDirectory = i.Dir, UseShellExecute = a.Bool("near") }; if (!open && i.Spec.Str("tray") is { } t) si.ArgumentList.Add(t); if (!si.UseShellExecute) foreach (var k in si.Environment.Keys.Where(k => k.StartsWith("RACKUP_", StringComparison.OrdinalIgnoreCase) && Fake == null || k.StartsWith("WEBVIEW2_", StringComparison.OrdinalIgnoreCase)).ToList()) si.Environment.Remove(k);
        try { using var p = Process.Start(si); } catch (System.ComponentModel.Win32Exception ex) { throw ex.NativeErrorCode is 740 or 1223 ? new Fail("admin", L.S("관리자 확인이 필요한 앱입니다. 그 PC 앞에서 켜세요.", "This app needs admin approval. Start it at that PC.")) : new Fail("start", ex.Message); }
        return new Obj("ok", true, "note", i.Spec.Bool("admin") ? L.S("그 PC 화면에 관리자 확인 창이 뜨면 허락해야 켜집니다.", "If that PC shows an admin prompt, it must be approved there.") : null);
    }
    delegate bool EnumProc(IntPtr h, IntPtr p); [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr p); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid); [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
    static bool Alive(Obj p) { var h = N.OpenProcess(SYNC, false, p.Int("pid")); if (h == 0) return Marshal.GetLastWin32Error() == 5; try { return WaitForSingleObject(h, 0) != 0; } finally { N.CloseHandle(h); } }
    static bool Gone(Inst i, int ms) { long end = Environment.TickCount64 + ms; while (i.Procs.Any(Alive)) { if (Environment.TickCount64 > end) return false; Thread.Sleep(100); } return true; }
    /// <summary>정상 종료만: 앱의 끄기 명령 → Windows 가 설치 · 로그아웃 때 쓰는 '저장하고 끝내라' 신호. 강제로 끝내지 않음</summary>
    static object Quit(Inst i)
    {
        if (i.Spec.Str("ctl") == "service") throw new Fail("unsupported", L.S("Windows 서비스로 도는 앱입니다. '서비스' 페이지에서 켜고 끄세요.", "This runs as a Windows service. Use the Services page.")); if (i.Procs.Count == 0) return new Obj("ok", true, "already", true);
        if (i.Spec.List("quit") != null) { var r = Run(i, i.Spec.Strs("quit"), 15000); if (r.Bad == null && r.Code == 0 && Gone(i, 12000)) return new Obj("ok", true); }
        var ids = i.Procs.Select(p => p.Int("pid")).ToHashSet(); var ws = new List<IntPtr>(); EnumWindows((w, _) => { GetWindowThreadProcessId(w, out var pid); if (ids.Contains(pid)) ws.Add(w); return true; }, 0); bool no = false, denied = false, hung = false; const uint QUERY = 0x11, END = 0x16, F = 0x2;
        foreach (var w in ws) { if (SendMessageTimeoutW(w, QUERY, 0, 1, F, 6000, out var r) == 0) { int e = Marshal.GetLastWin32Error(); if (e == 5) denied = true; else if (e is 1460 or 0) hung = true; } else if (r == 0) { no = true; break; } }
        if (no) { foreach (var w in ws) SendMessageTimeoutW(w, END, 0, 1, F, 2000, out _); throw new Fail("refused", L.S("앱이 지금은 끌 수 없다고 했습니다. 저장하지 않은 것이나 물어보는 창이 있는지 그 PC 에서 확인하세요.", "The app refused to close now. Check that PC for unsaved work or an open question.")); }
        foreach (var w in ws) SendMessageTimeoutW(w, END, 1, 1, F, 6000, out _); if (Gone(i, 12000)) return new Obj("ok", true);
        throw denied ? new Fail("admin", L.S("관리자 권한으로 켜진 앱이라 여기서 끌 수 없습니다. 그 PC 에서 끄세요.", "The app runs with admin rights and cannot be closed from here. Close it on that PC.")) : new Fail("still", hung ? L.S("앱이 멈춰 있어 답하지 않습니다.", "The app is not responding.") : L.S("앱에 끝내라고 했지만 아직 켜져 있습니다.", "The app was asked to close but is still running."));
    }
    static object Kill(Inst i) { int n = 0; foreach (var p in i.Procs) try { using var x = Process.GetProcessById(p.Int("pid")); x.Kill(true); n++; } catch (System.ComponentModel.Win32Exception) { throw new Fail("admin", L.S("관리자 권한으로 켜진 앱이라 여기서 끌 수 없습니다. 그 PC 에서 끄세요.", "The app runs with admin rights and cannot be closed from here. Close it on that PC.")); } catch (ArgumentException) { } return new Obj("ok", Gone(i, 5000), "killed", n); }

    // ── 로그인할 때 켜기 (작업 관리자와 같은 자리) ──
    static string AutoFile => Path.Combine(Fake, "autostart.json"); static List<Obj> Autos() { if (Fake != null) return File.Exists(AutoFile) ? (Json.Parse(File.ReadAllText(AutoFile)) as List<object>).OfType<Obj>().ToList() : new(); try { return App.Win ? WStartup.List() : new(); } catch { return new(); } }
    static Obj Entry(Inst i, List<Obj> l) => l.FirstOrDefault(x => string.Equals(WStartup.ExePart(x.Str("cmd")), i.Exe, StringComparison.OrdinalIgnoreCase)) ?? l.FirstOrDefault(x => (x.Str("name") == i.Spec.Str("run") || x.Str("name") == i.Spec.Str("was", "-")) && x.Str("id", "").StartsWith("hkcu|"));
    /// <summary>자동 실행 항목의 이름: 아직 옛 이름으로 설치된 앱은 옛 이름 (이름을 이어받는 설치가 그 이름으로 찾음)</summary>
    static string RunName(Inst i) => i.Spec.Str("was") is { Length: > 0 } w && Path.GetFileNameWithoutExtension(i.Exe).Equals(w, StringComparison.OrdinalIgnoreCase) ? w : i.Spec.Str("run");
    static Obj AutoOf(Inst i, List<Obj> l) { if (i.Spec.Str("ctl") == "service") return new Obj("on", null, "can", false); var e = Entry(i, l); return new Obj("on", e?.Bool("on") == true, "can", !i.Spec.Bool("ro") && !i.Spec.Bool("launcher") && e?.Bool("admin") != true && (e != null || i.Spec.Str("tray") != null)); }
    static object Auto(Inst i, bool on)
    {
        var l = Autos(); if (!AutoOf(i, l).Bool("can")) throw new Fail("unsupported", L.S("이 앱의 자동 실행은 앱의 설정에서 바꾸세요.", "Change this app's start-up in its own settings.")); var e = Entry(i, l); var cmd = $"\"{i.Exe}\" {i.Spec.Str("tray")}".Trim();
        if (Fake != null) { if (e != null) e["on"] = on; else if (on) l.Add(new Obj("id", "hkcu|" + RunName(i), "name", RunName(i), "cmd", cmd, "on", true)); File.WriteAllText(AutoFile, Json.Write(l)); return new Obj("ok", true); }
        if (e == null) { if (!on) return new Obj("ok", true); using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"); k.SetValue(RunName(i), cmd); } else WStartup.Set(e.Str("id"), on); return new Obj("ok", true);
    }

    // ── 기록 · 문제 묶음 ──
    static string LogPath(Inst i)
    {
        if (i.Portable && File.Exists(Path.Combine(i.Dir, @"data\log.txt"))) return Path.Combine(i.Dir, @"data\log.txt"); if (Fake != null) return Path.Combine(i.Dir, "log.txt") is var f && File.Exists(f) ? f : null;
        foreach (var x in i.Spec.Strs("log")) { var p = Environment.ExpandEnvironmentVariables(x.Replace("{dir}", i.Dir)); if (File.Exists(p)) return p; } return null;
    }
    static List<string> Tail(string p, int n) { try { using var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); if (f.Length > 256 << 10) f.Position = f.Length - (256 << 10); return new StreamReader(f, Encoding.UTF8).ReadToEnd().Split('\n').Select(x => x.TrimEnd('\r')).Where(x => x.Length > 0).TakeLast(n).ToList(); } catch { return new(); } }
    static readonly Regex Bad = new("오류|실패|멈춤|예외|\\berror\\b|\\bfail|exception|crash", RegexOptions.IgnoreCase); static readonly ConcurrentDictionary<string, (long stamp, Obj o)> _err = new();
    /// <summary>기록에서 마지막 오류 (이틀 안의 것만)</summary>
    static Obj LastError(Inst i)
    {
        var p = LogPath(i); if (p == null) return null; var t = File.GetLastWriteTimeUtc(p).Ticks; if (_err.TryGetValue(p, out var c) && c.stamp == t) return c.o; var x = Tail(p, 400).LastOrDefault(l => Bad.IsMatch(l)); Obj o = null;
        if (x != null) { var m = Regex.Match(x, @"^\W?(?:(\d{4}-\d\d-\d\d)[ T])?(\d\d-\d\d )?(\d\d:\d\d:\d\d)?"); long at = DateTime.TryParse(m.Groups[1].Value + " " + m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture, out var d) && m.Groups[1].Success ? U.Unix(d) : 0; if (at == 0 || U.Now - at < 2 * 86400) o = new Obj("t", at, "text", U.Clean(at > 0 ? x[m.Length..].Trim(' ', ']', '-') : x, 300)); }
        _err[p] = (t, o); return o;
    }
    static object LogText(Inst i, int max) { var p = LogPath(i); return new Obj("lines", p == null ? new List<object>() : Tail(p, Math.Clamp(max, 1, 2000)).Select(x => (object)U.Cut(x, 2000)).ToList(), "file", p == null ? null : Path.GetFileName(p)); }
    public static string Mask(string s)
    {
        foreach (var (v, to) in new[] { (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%"), (Environment.UserName, "<user>"), (Environment.MachineName, "<pc>") }) if (v.Length > 1) s = Regex.Replace(s, Regex.Escape(v), to, RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"(?i)([a-z]:\\+Users\\+)[^\\\s""<>|]+", "$1<user>"); s = Regex.Replace(s, @"[\w.+-]+@[\w-]+(\.[\w-]+)+", "<mail>"); s = Regex.Replace(s, @"\b(?:\d{1,3}\.){3}\d{1,3}\b", "<ip>"); return Regex.Replace(s, @"\b(?=[A-Za-z0-9_\-]*\d)(?=[A-Za-z0-9_\-]*[A-Za-z])[A-Za-z0-9_\-]{24,}\b", "<token>");
    }
    static object Report(Inst i)
    {
        var m = new MemoryStream(); using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
        {
            void Put(string n, string t) { using var w = new StreamWriter(z.CreateEntry(n, CompressionLevel.Optimal).Open(), new UTF8Encoding(false)); w.Write(Mask(t)); }
            Put("summary.txt", $"{i.Spec.Str("name")} {i.Ver} ({i.Src})\nRackUp {App.Version}\n{Environment.OSVersion.VersionString}\nrunning: {i.Procs.Count}\n{DateTime.Now:yyyy-MM-dd HH:mm}\n"); if (LogPath(i) is { } p) Put("log.txt", string.Join("\n", Tail(p, 4000)));
            foreach (var s in NowSpec.Rows(i.Spec, "status").Where(x => x.Str("file") == null)) try { var r = (Obj)Status(i, new Obj("status", s.Str("id"))); if (r.Has("data")) { var hide = NowSpec.Rows(i.Spec, "fields").Any(f => f.Bool("priv") && f.Str("from", "").StartsWith(s.Str("id"))); Put("status-" + s.Str("id") + ".txt", hide ? "(개인 정보가 들어 있어 뺐습니다 · left out: private details)" : Json.Write(r["data"], true)); } else Put("status-" + s.Str("id") + ".txt", r.Str("why") ?? "-"); } catch { }
        }
        return new Obj("name", i.Id + "-report-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".zip", "data", Convert.ToBase64String(m.ToArray()));
    }

    // ── 설치 · 업데이트 · 제거: LauncherNow 의 명령줄에 맡김 ──
    static Inst Launcher(Obj a, string id) { var l = Installed(a).Where(x => x.Spec.Bool("launcher")).ToList(); return l.FirstOrDefault(x => NowSpec.Added(x.Id)) is { } own && (NowSpec.Added(id ?? "") || l.Count == 1) ? own : l.FirstOrDefault(x => x.Id == "LauncherNow") ?? throw new Fail("no_launcher", L.S("이 PC 에 NowDock 이 없어 여기서는 할 수 없습니다. NowDock 을 설치하면 됩니다.", "NowDock is not installed on this PC. Install it to do this here.")); }
    static object Launch(Host h, Obj a)
    {
        var act = a.Str("act"); var id = a.Str("id"); if (act != "list") NowSpec.Get(id); var la = Launcher(a, id); var args = act switch { "list" => new[] { "list", "--json" }, "update" => new[] { "update", NowSpec.Get(id).Str("id"), "-y" }, "install" => new[] { "install", NowSpec.Get(id).Str("id"), "-y" }, "remove" => new[] { "uninstall", NowSpec.Get(id).Str("id"), "-y" }, _ => throw new Fail("args", "act") }; var name = id == null ? "" : NowSpec.Get(id).Str("name");
        return h.Jobs.Start("now", act switch { "list" => L.S("새 버전 확인", "Checking for updates"), "update" => L.S($"{name} 업데이트", $"Updating {name}"), "install" => L.S($"{name} 설치", $"Installing {name}"), _ => L.S($"{name} 제거", $"Removing {name}") }, j =>
        {
            j.Now = act == "list" ? L.S("NowDock 이 새 버전을 확인하고 있습니다.", "NowDock is checking.") : L.S("NowDock 이 하고 있습니다. 그 PC 에 관리자 확인 창이 뜰 수 있습니다.", "NowDock is working. That PC may show an admin prompt."); var r = Run(la, args, act == "list" ? 90000 : 1800000, act == "list" ? j.Cts.Token : default)   /* 설치는 중간에 끊지 않음 */; if (r.Bad != null) throw new Fail(r.Bad, Why(r));
            if (Regex.IsMatch(r.Err, "비밀번호|password", RegexOptions.IgnoreCase)) throw new Fail("locked", L.S("NowDock 이 잠겨 있습니다. 그 PC 에서 한 번 열어 잠금을 푸세요.", "NowDock is locked. Open it once on that PC."));
            if (act == "list") { List<object> l; try { l = (List<object>)Json.Parse(r.Text); } catch { throw new Fail("json", L.S("앱의 답을 알아볼 수 없습니다.", "The app's answer could not be understood.")); } j.Result = new Obj("apps", l.OfType<Obj>().Where(x => NowSpec.All.ContainsKey(x.Str("id", ""))).Select(x => (object)new Obj("id", x.Str("id"), "ver", x.Str("version"), "latest", x.Str("latest"), "update", x.Bool("update") && !x.Bool("skipped"), "installed", x.Bool("installed"))).ToList()); return; }
            _instAt = 0; if (r.Code != 0) throw new Fail("app", Why(r)); j.Result = new Obj("text", U.Clean(r.Text.Split('\n').LastOrDefault(x => x.Trim().Length > 0) ?? "", 200));
        }).ToObj();
    }
}
