// 공통 도구: 저장 위치 · 기록 · 언어 · 프로그램 실행 · 크기 표시
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace RackUp;

/// <summary>사용자에게 보여 줄 오류. Code 는 화면이 구분하는 짧은 이름</summary>
public class Fail(string code, string msg) : Exception(msg) { public readonly string Code = code; public Obj Extra; }
/// <summary>관리자 권한이 있어야 하는 일 → 권한 도우미로 넘기거나 안내</summary>
public sealed class NeedAdmin(string msg = null) : Fail("need_admin", msg ?? L.S("관리자 권한이 필요합니다.", "Administrator rights are required."));

/// <summary>두 언어 문장. 요청마다 언어가 다를 수 있어 AsyncLocal</summary>
public static class L
{
    static readonly AsyncLocal<string> _lang = new();
    public static string Default = DetectSystem();
    public static string Lang { get => _lang.Value ?? Default; set => _lang.Value = value is "ko" or "en" ? value : null; }
    public static bool Ko => Lang != "en";
    public static string S(string ko, string en) => Ko ? ko : en;
    public static string DetectSystem()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return (GetUserDefaultUILanguage() & 0x3FF) == 0x12 ? "ko" : "en";
            var v = Environment.GetEnvironmentVariable("LC_ALL") ?? Environment.GetEnvironmentVariable("LANG") ?? "";
            return v.StartsWith("ko") ? "ko" : "en";
        }
        catch { return "en"; }
    }
    [DllImport("kernel32.dll")] static extern ushort GetUserDefaultUILanguage();
}

public static class App
{
    public const string Name = "RackUp";
    public static string Version => typeof(App).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";
    public static readonly bool Win = OperatingSystem.IsWindows();
    public static string Exe => Environment.ProcessPath ?? Environment.GetCommandLineArgs()[0];
    /// <summary>예시 화면: 진짜 PC 정보 · 명령을 하나도 쓰지 않음</summary>
    public static bool Demo;
    /// <summary>서비스로 도는 중 (로그인 전에도 연결됨)</summary>
    public static bool AsService;
    /// <summary>Windows 서비스: 웹(LocalService) · 도우미(SYSTEM) · 사용자 일꾼으로 나뉘어 돎. Linux 서비스는 root 하나로 돎</summary>
    public static bool Split => AsService && Win;

    static string _data;
    /// <summary>설정 · 기록 폴더. 포터블(portable.txt) = exe 옆 data, 서비스 = ProgramData, 보통 = 사용자 폴더</summary>
    public static string DataDir
    {
        get
        {
            if (_data != null) return _data;
            var env = Environment.GetEnvironmentVariable("RACKUP_DATA");
            var dir = Path.GetDirectoryName(Exe) ?? ".";
            string d = !string.IsNullOrEmpty(env) ? env
                : AsService ? (Win ? RackUp.Win.WService.Data : "/var/lib/rackup")
                : File.Exists(Path.Combine(dir, "portable.txt")) ? Path.Combine(dir, "data")
                : Win ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NAMU.LABS", Name)
                : Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"), "NAMU.LABS", Name);
            Directory.CreateDirectory(d);
            if (!Win) try { File.SetUnixFileMode(d, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); } catch { }
            return _data = d;
        }
        set => _data = value;
    }

    /// <summary>파일을 통째로 바꿔 쓰기 (쓰는 중 꺼져도 옛 파일이 남음). Linux 는 0600</summary>
    public static void WriteAtomic(string path, byte[] data)
    {
        var tmp = path + ".tmp" + Environment.ProcessId + "-" + Environment.CurrentManagedThreadId;
        var fo = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
        if (!Win) fo.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        try
        {
            using (var f = new FileStream(tmp, fo)) { f.Write(data); f.Flush(true); }
            // 검사 프로그램이 잠깐 잡고 있는 일이 있어 조금 기다렸다가 다시
            for (int i = 0; ; i++) try { File.Move(tmp, path, true); return; } catch (Exception ex) when (i < 8 && ex is IOException or UnauthorizedAccessException && File.Exists(tmp)) { Thread.Sleep(60); }
        }
        catch { try { File.Delete(tmp); } catch { } throw; }
    }
    /// <summary>쓰다가 꺼져서 남은 임시 파일 치우기 (켜질 때 한 번)</summary>
    public static void Sweep() { try { foreach (var f in Directory.GetFiles(DataDir, "*.tmp*")) if (System.Text.RegularExpressions.Regex.IsMatch(f, @"\.(json|bin|key|bak)\.tmp\d+(-\d+)?$")) try { if (DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromMinutes(2)) File.Delete(f); } catch { } } catch { } }
    public static void WriteAtomic(string path, string text) => WriteAtomic(path, new UTF8Encoding(false).GetBytes(text));
}

/// <summary>잃으면 안 되는 파일(설정 · 기기 · 다른 PC)의 읽기와 쓰기. 깨졌으면 바로 앞의 것(.bak)으로 되살리고 깨진 것은 .bad 로 남김.
/// 아예 읽지 못한 파일은 이번에 켜져 있는 동안 덮어쓰지 않음: 잠깐 못 읽었다고 빈 목록으로 바꿔 쓰던 것을 막음</summary>
public static class Store
{
    static readonly HashSet<string> _hold = new(StringComparer.OrdinalIgnoreCase); public static readonly List<string> Restored = new(), Lost = new();
    public static void Read(string p, Action<string> take)
    {
        if (!File.Exists(p)) return; string s = null; for (int i = 0; ; i++) try { s = File.ReadAllText(p); break; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { if (i < 30) { Thread.Sleep(100); continue; } Log.Write("cannot read " + Path.GetFileName(p) + ": " + ex.Message); lock (_hold) _hold.Add(p); Lost.Add(Path.GetFileName(p)); return; }
        try { take(s); return; } catch (Exception ex) { Log.Write("broken " + Path.GetFileName(p) + ": " + ex.Message); try { File.Copy(p, p + ".bad", true); } catch { } }
        try { if (File.Exists(p + ".bak")) { take(File.ReadAllText(p + ".bak")); Restored.Add(Path.GetFileName(p)); Log.Write("restored " + Path.GetFileName(p)); return; } } catch (Exception ex) { Log.Write("broken backup " + Path.GetFileName(p) + ": " + ex.Message); } Lost.Add(Path.GetFileName(p));
    }
    public static void Write(string p, string text)
    {
        lock (_hold) if (_hold.Contains(p)) throw new IOException(L.S($"켤 때 {Path.GetFileName(p)} 를 읽지 못해 덮어쓰지 않았습니다. RackUp 을 다시 켜세요.", $"{Path.GetFileName(p)} could not be read at start, so it is not overwritten. Restart RackUp."));
        App.WriteAtomic(p, text); App.WriteAtomic(p + ".bak", text);
    }
}

public static class Log
{
    static readonly object Lk = new();
    static string P => Path.Combine(App.DataDir, "rackup.log");
    public static bool Echo; public static Action<string> Sink;
    public static void Write(string s)
    {
        var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s.Replace('\r', ' ').Replace('\n', ' ');
        if (Echo) Console.Error.WriteLine(line); if (Sink is { } sk) { try { sk(U.Clean(s, 2000)); } catch { } return; }
        lock (Lk)
            try
            {
                var fi = new FileInfo(P);
                if (fi.Exists && fi.Length > 2 << 20) { File.Move(P, P + ".1", true); }
                File.AppendAllText(P, line + "\n");
            }
            catch { }
    }
    public static List<string> Tail(int n) { lock (Lk) try { return File.Exists(P) ? File.ReadLines(P).TakeLast(n).ToList() : new(); } catch { return new(); } }
}

public static class U
{
    public static string Size(double b)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB", "PB" }; int i = 0;
        while (Math.Abs(b) >= 1024 && i < u.Length - 1) { b /= 1024; i++; }
        return (i == 0 ? b.ToString("0", CultureInfo.InvariantCulture) : b.ToString(b < 10 ? "0.0" : "0", CultureInfo.InvariantCulture)) + " " + u[i];
    }
    public static string Dur(double sec)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, sec));
        if (t.TotalDays >= 1) return L.S($"{(int)t.TotalDays}일 {t.Hours}시간", $"{(int)t.TotalDays}d {t.Hours}h");
        if (t.TotalHours >= 1) return L.S($"{t.Hours}시간 {t.Minutes}분", $"{t.Hours}h {t.Minutes}m");
        if (t.TotalMinutes >= 1) return L.S($"{t.Minutes}분 {t.Seconds}초", $"{t.Minutes}m {t.Seconds}s");
        return L.S($"{t.Seconds}초", $"{t.Seconds}s");
    }
    public static long Unix(DateTime t) => new DateTimeOffset(t.ToUniversalTime()).ToUnixTimeSeconds();
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public static DateTime FromUnix(long s) => DateTimeOffset.FromUnixTimeSeconds(s).UtcDateTime;
    public static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();
    public static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static byte[] UnB64(string s) { s = s.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4)); }
    public static byte[] Rand(int n) => RandomNumberGenerator.GetBytes(n);
    public static string Sha(string s) => Hex(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    public static bool Same(string a, string b) => a != null && b != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
    public static string Cut(string s, int n) => s == null ? null : s.Length <= n ? s : s[..n];
    /// <summary>제어 문자를 뺀 한 줄</summary>
    public static string Clean(string s, int max) { if (s == null) return ""; var sb = new StringBuilder(); foreach (var c in s) if (!char.IsControl(c) && c is not ('\u202E' or '\u202D' or '\u200F' or '\u200E')) sb.Append(c); return Cut(sb.ToString().Trim(), max); }

    /// <summary>프로그램을 창 없이 실행하고 출력을 받음. 인자는 목록으로만 (셸을 거치지 않음)</summary>
    public static (int code, string output) Run(string file, IEnumerable<string> args, int ms = 20000, string stdin = null, Encoding enc = null)
    {
        var si = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = enc ?? Oem, StandardErrorEncoding = enc ?? Oem };
        foreach (var a in args) si.ArgumentList.Add(a);
        if (!App.Win) { si.Environment["LC_ALL"] = "C.UTF-8"; }
        using var p = Process.Start(si) ?? throw new Fail("run", file);
        var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
        if (stdin != null) p.StandardInput.Write(stdin);
        p.StandardInput.Close();
        if (!p.WaitForExit(ms)) { try { p.Kill(true); } catch { } throw new Fail("timeout", L.S("시간이 너무 오래 걸려 멈췄습니다: ", "Timed out: ") + Path.GetFileName(file)); }
        // 끝난 프로그램이 켜 둔 다른 프로그램이 출력 통로를 쥐고 있으면 끝없이 기다리게 됨: 조금만 더 기다리고 받은 데까지
        if (!Task.WaitAll([o, e], 5000)) return (p.ExitCode, o.IsCompleted ? o.Result : "");
        var err = e.Result; var os = o.Result;
        return (p.ExitCode, os.Length > 0 && err.Length > 0 ? os + "\n" + err : os + err);
    }
    static Encoding _oem;
    public static Encoding Oem
    {
        get
        {
            if (_oem != null) return _oem;
            if (!App.Win) return _oem = new UTF8Encoding(false);
            try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); 
                // 이 exe 는 UTF-8 로 표시돼 있어 GetOEMCP 가 65001 을 돌려준다 → 시스템 값을 레지스트리에서
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Nls\CodePage"); return _oem = Encoding.GetEncoding(int.Parse(k?.GetValue("OEMCP") as string ?? "437"));
             } catch { return _oem = Encoding.UTF8; }
        }
    }
    public static string Sys32(string f) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), f);
    public static string PowerShell => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
    /// <summary>고정된 PowerShell 스크립트 실행 (사용자 값은 환경 변수로만 넘김 → 스크립트에 끼워 넣지 않음)</summary>
    public static string Ps(string script, int ms, params (string k, string v)[] env)
    {
        var si = new ProcessStartInfo(PowerShell) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes("$ProgressPreference='SilentlyContinue';$ErrorActionPreference='Stop';[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false);\n" + script)) }) si.ArgumentList.Add(a);
        foreach (var (k, v) in env) si.Environment[k] = v;
        using var p = Process.Start(si); p.StandardInput.Close();
        var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(ms)) { try { p.Kill(true); } catch { } throw new Fail("timeout", L.S("시간이 너무 오래 걸려 멈췄습니다.", "Timed out.")); }
        if (!Task.WaitAll([o, e], 15000)) throw new Fail("timeout", L.S("시간이 너무 오래 걸려 멈췄습니다.", "Timed out."));
        if (p.ExitCode != 0)
        {
            var t = e.Result; if (t.Contains("Access is denied") || t.Contains("0x80070005") || t.Contains("UnauthorizedAccess") || t.Contains("PermissionDenied")) throw new NeedAdmin();
            var m = System.Text.RegularExpressions.Regex.Match(t, "<S S=\"Error\">(.*?)</S>"); throw new Fail("run", Clean(m.Success ? m.Groups[1].Value.Replace("_x000D__x000A_", " ") : t, 300));
        }
        return o.Result;
    }
}
