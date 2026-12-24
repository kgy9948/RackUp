// RackUp.exe: 창 · 알림 영역. 명령줄은 옆의 rackup-core.exe (core/) 가 맡는다. 터미널의 rackup 은 이 파일의 콘솔판 사본 RackUp.com 이고, 받은 것을 그대로 넘김.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NowKit;

namespace RackUpApp
{
    internal static class Program
    {
        /// <summary>예시 화면 · 시험(창을 앞으로 가져오지 않고 알림도 안 띄움)</summary>
        public static bool Demo, Quiet, TestTray; static bool _data;
        public static string MutexName => @"Local\NAMU.LABS.RackUp." + (_data ? Math.Abs(Kit.DataDir.ToLowerInvariant().GetHashCode()).ToString() : Kit.Portable ? "p" + Math.Abs(Kit.ExeDir.ToLowerInvariant().GetHashCode()) : "window");
        public static string ShownPath(string p) { var r = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); return p.StartsWith(r, StringComparison.OrdinalIgnoreCase) ? "%APPDATA%" + p.Substring(r.Length) : p; }

        [STAThread]
        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta { Name = "RackUp", Repo = "kgy9948/RackUp", Brand = Color.FromArgb(0x2C, 0x7A, 0x2E), BrandDark = Color.FromArgb(0x3E, 0xAB, 0x40), DescKo = "내 PC 를 서버처럼 돌보는 관리 프로그램", DescEn = "Looks after your PC like a server", SelfUpdate = true, ExtraThemes = false, Cli = true, TrayArg = "--tray", UpdateKo = "바꾸는 동안 원격 접속과 규칙, 다른 PC 지켜보기가 1분쯤 멈춥니다. 켜 둔 관리 권한은 꺼지고, 걸어 둔 CPU · 메모리 상한은 풀렸다가 다시 걸립니다.", UpdateEn = "Remote access, rules and watching other PCs stop for about a minute. Admin rights turn off, and CPU and memory limits are lifted and set again." };
            if (args.Length > 0 && args[0] == "--apply-update") { try { Updater.HandleApplyUpdate(args); } catch (Exception ex) { Kit.Log("업데이트: " + ex.Message); } return 0; }
            string a0 = args.Length > 0 ? args[0] : "";
            // 관리자 확인(UAC)을 거쳐 옆의 rackup-core.exe 를 켜는 다리. 정해진 세 가지만 받음 (확인 창에 앱 이름이 나오고, 아무 명령이나 관리자로 켜는 길이 되지 않게)
            if (a0 == "--elevate") return Elevate(args.Skip(1).ToArray());
            if (Kit.ExePath.EndsWith(".com", StringComparison.OrdinalIgnoreCase) && a0 != "--unregister") return Cli_(args, true);
            if (a0 == "--unregister") { Unregister(); return 0; }
            Demo = args.Contains("--demo"); Quiet = args.Contains("--quiet-ui"); TestTray = args.Contains("--test-tray");
            var env = Environment.GetEnvironmentVariable("RACKUP_DATA"); if (Demo && string.IsNullOrEmpty(env)) env = Path.Combine(Path.GetTempPath(), "rackup-demo-app");
            if (!string.IsNullOrEmpty(env)) { env = Path.GetFullPath(env); Directory.CreateDirectory(env); typeof(Kit).GetField("_data", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, env); Environment.SetEnvironmentVariable("RACKUP_DATA", env); _data = true; }
            Support.ExtraLogs.Add(Path.Combine(Kit.DataDir, "rackup.log"));
            if (Demo) Environment.SetEnvironmentVariable("RACKUP_DEMO", "1");
            if (a0 == "--shot-firstrun" && args.Length > 1) { Demo = true; FirstRun.Shot(args[1], args.Contains("--en"), Setup.Steps); return 0; }
            if (a0 == "--shot" && args.Length > 1) { HostLink.Start(); DevShot.Run(args, () => new MainForm()); HostLink.Quit(); return 0; }
            if (a0.Length > 0 && !a0.StartsWith("--")) return Cli_(args, false);
            if (args.Contains("--first-run")) Kit.Set(FirstRun.DoneKey, false);
            bool tray = args.Contains("--tray"); int pi = Array.IndexOf(args, "--page"); string page = pi >= 0 && pi + 1 < args.Length && Regex.IsMatch(args[pi + 1], "^[a-z]{2,12}(/[a-z]{2,12})?$") ? args[pi + 1] : "";
            if (!Instance.First(tray ? "tray" : args.Contains("--exit") ? "exit" : page)) return 0; if (args.Contains("--exit")) return 0;
            MainForm.StartInTray = tray; HostLink.Start(); try { Kit.RunGui(() => new MainForm()); } finally { HostLink.Quit(); Instance.Release(); } return 0;
        }

        /// <summary>명령 → 같은 콘솔에서 rackup-core.exe 가 처리</summary>
        static int Cli_(string[] args, bool console) { if (console) Console.CancelKeyPress += (s, e) => e.Cancel = true; else Cli.Begin(); try { using (var p = Process.Start(new ProcessStartInfo(HostLink.Core, Kit.JoinArgs(args)) { UseShellExecute = false })) { p.WaitForExit(); return p.ExitCode; } } catch (Exception ex) { Cli.Err(ex.Message); return 1; } }

        static int Elevate(string[] a)
        {
            var s = string.Join(" ", a); if (!Kit.IsAdmin || !(Regex.IsMatch(s, @"^helper --pipe RackUp\.h\.[A-Za-z0-9_-]{16,40} --parent \d{1,10}$") || Regex.IsMatch(s, @"^unlock --key [A-Za-z0-9_-]{8,40}$") || s == "unregister")) return 2;
            var si = new ProcessStartInfo(HostLink.Core, s == "unregister" ? "--unregister" : s) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Kit.ExeDir };
            using (var p = Process.Start(si)) { if (s.StartsWith("helper")) return 0; return p.WaitForExit(60000) ? p.ExitCode : 1; }
        }
        /// <summary>제거할 때: 자동 실행 · 서비스 · 방화벽 규칙을 원래대로. 관리자 권한이 필요한 것이 있을 때만 UAC</summary>
        static void Unregister()
        {
            try { MainForm.AutoStart = false; } catch { } try { Process.Start(new ProcessStartInfo(Kit.ExePath, "--exit") { UseShellExecute = false })?.WaitForExit(5000); } catch { }
            int r = 0; try { using (var p = Process.Start(new ProcessStartInfo(HostLink.Core, "--unregister") { UseShellExecute = false, CreateNoWindow = true })) r = p.WaitForExit(30000) ? p.ExitCode : 0; } catch { }
            if (r == 5) Kit.RelaunchElevated("--elevate unregister", true);
        }
    }
}
