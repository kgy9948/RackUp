// RackUp — 리눅스. 창 하나 + ../core/src 의 호스트 · 웹 페이지 · 명령줄이 한 파일
using System;
using System.Collections.Generic;
using System.Linq;
using NowKit;
using NowKit.UI;

namespace RackUpApp
{
    static class Program
    {
        static readonly HashSet<string> KitWords = new() { "autostart", "menu", "self-update" };
        [STAThread]
        static int Main(string[] args)
        {
            string a0 = args.Length > 0 ? args[0] : ""; RackUp.PowerLog.Watcher = p => new Watch(p);
            // 관리자 도우미와 호스트는 창 · 테마 · 업데이트 코드를 거치지 않음
            if (a0.Length > 0 && !a0.StartsWith('-') && !KitWords.Contains(a0) || a0 is "--help" or "-h" or "--version" or "--json" or "--demo" or "--hide-name" or "--hide" or "--no-logo" or "--lang" or "--data" or "--theme" or "--palette" or "--color" or "--yes" or "-y" || a0.StartsWith("--lang=") || a0.StartsWith("--data=")) return Cli.Main2(a0 is "--help" or "-h" ? new[] { "help" } : a0 == "--version" ? new[] { "version" } : args);
            var meta = new AppMeta
            {
                Name = "RackUp", Repo = "kgy9948/RackUp", Brand = System.Drawing.Color.FromArgb(0x2C, 0x7A, 0x2E), BrandDark = System.Drawing.Color.FromArgb(0x3E, 0xAB, 0x40), DescKo = "내 컴퓨터를 서버처럼 돌보기", DescEn = "Look after your computer like a server",
                UpdateKo = "RackUp 이 닫혔다가 다시 열립니다. 그동안 다른 기기의 접속이 잠깐 끊기고, 저절로 다시 이어집니다. 설정과 기록은 그대로입니다.", UpdateEn = "RackUp closes and opens again. Other devices disconnect for a moment and reconnect by themselves. Settings and history stay.",
                Categories = "System;Monitor;", CanAutostart = true, Boot = () => (BootScene.Light, BootScene.Dark, BootScene.Ms, BootScene.Parts),
            };
            return NowApp.Run(args, meta, () => new MainWindow(), null, () => Cli.Main2(new[] { "help" }));
        }
    }
}
