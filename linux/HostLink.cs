// 창 ↔ 호스트 통로. 켜질 때 돌고 있는 호스트(늘 켜 두기 서비스 등)를 찾고, 없으면 'rackup host' 를 창 없이 켬. 끊기면 다시 이음
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using NowKit;
using RackUp;

namespace RackUpApp
{
    static class HostLink
    {
        static Line _l; static Process _host; static volatile bool _quit; static readonly AutoResetEvent _kick = new(false); public static string Error;
        public static bool Up => _l?.Open == true || Fake != null; public static event Action Changed; public static event Action<string, Obj> Event; public static Func<string, Obj, object> Fake;
        /// <summary>이 창이 켠 호스트인지 (창을 끝내면 함께 끝남). 아니면 서비스로 따로 도는 것</summary>
        public static bool Mine => _host != null;
        public static void Start() { if (Fake != null) return; new Thread(Run) { IsBackground = true, Name = "host-link" }.Start(); }
        static void Run()
        {
            RackUp.L.Default = I18n.En ? "en" : "ko"; int bad = 0; while (!_quit)
            {
                try
                {
                    var l = LocalPipe.Connect(400); if (l == null)
                    {
                        if (_host is { HasExited: true } dead) { Error = dead.ExitCode == 3 ? null : I18n.F("RackUp 호스트가 켜지지 않았습니다. (코드 {0})", dead.ExitCode); dead.Dispose(); _host = null; bad++; }
                        if (_host == null) { var p = Kit.Psi(Kit.ExePath, new[] { "host", "--parent", Environment.ProcessId.ToString(), "--lang", RackUp.L.Default }); p.RedirectStandardInput = p.RedirectStandardOutput = p.RedirectStandardError = true; _host = Process.Start(p); _host.OutputDataReceived += (s, e) => { }; _host.ErrorDataReceived += (s, e) => { if (e.Data != null) Kit.Log("host: " + e.Data); }; _host.BeginOutputReadLine(); _host.BeginErrorReadLine(); }
                        for (int i = 0; i < 100 && l == null && !_quit && !_host.HasExited; i++) { Thread.Sleep(100); l = LocalPipe.Connect(300); }
                    }
                    if (l != null) { bad = 0; Error = null; l.OnEvent = (ev, d) => Event?.Invoke(ev, d); l.Closed += () => { _kick.Set(); Changed?.Invoke(); }; _l = l; Changed?.Invoke(); _kick.WaitOne(); if (_quit) return; Changed?.Invoke(); continue; }
                }
                catch (Exception ex) { Error = ex.Message; Kit.Log("호스트 연결: " + ex.Message); bad++; }
                Changed?.Invoke(); _kick.WaitOne(Math.Min(60, 2 << Math.Min(bad, 5)) * 1000);
            }
        }
        public static void Again() => _kick.Set();
        public static Task<object> Call(string op, params object[] kv) => Task.Run(() => { RackUp.L.Lang = I18n.En ? "en" : "ko"; var a = new Obj(kv); if (Fake != null) return Fake(op, a); return (_l ?? throw new Fail("no_host", I18n.T("RackUp 호스트에 연결하는 중입니다."))).Call(op, a); });
        public static async Task<Obj> Get(string op, params object[] kv) => await Call(op, kv) as Obj;
        public static async Task<List<Obj>> List(string op, params object[] kv) => Rows(await Call(op, kv));
        public static List<Obj> Rows(object o) { var r = new List<Obj>(); if (o is System.Collections.IEnumerable e) foreach (var x in e) if (x is Obj j) r.Add(j); return r; }
        public static List<string> Rows2(object o) { var r = new List<string>(); if (o is System.Collections.IEnumerable e) foreach (var x in e) if (x is string s) r.Add(s); return r; }
        /// <summary>끝낼 때: 이 창이 켠 호스트만 정리하고 끝나길 잠깐 기다림</summary>
        public static void Stop() { _quit = true; try { _host?.StandardInput.Close(); _l?.Dispose(); _host?.WaitForExit(4000); } catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException) { } _kick.Set(); }
        /// <summary>서비스로 켜 두기를 켜기 전: 이 창이 켠 호스트를 끝내 자리를 비움</summary>
        public static void Give() { try { _host?.StandardInput.Close(); _host?.WaitForExit(5000); _host?.Dispose(); } catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException) { } _host = null; }
    }
}
