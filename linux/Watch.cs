// systemd-logind 의 알림: 절전에 들어감 · 깨어남 · 꺼지는 중 (물어보지 않고 듣기만)
using System;
using System.Threading.Tasks;
using RackUp;
using Tmds.DBus.Protocol;

namespace RackUpApp
{
    sealed class Watch : IDisposable
    {
        DBusConnection _c; bool _gone; Microsoft.Win32.SafeHandles.SafeFileHandle _lock; readonly System.Threading.SemaphoreSlim _one = new(1); public Watch(PowerLog p) => _ = Run(p);
        /// <summary>'잠깐만' 표시(delay): 꺼지거나 잠들기 직전에 접속한 기기들에 알리고 적을 시간을 얻음. 다 하면 바로 놓음 (길어야 1초 남짓)</summary>
        async Task Hold()
        {
            var c = _c; if (c == null || _gone) return; await _one.WaitAsync(); try
            {
                if (_lock != null) return; MessageBuffer M() { using var m = c.GetMessageWriter(); m.WriteMethodCallHeader("org.freedesktop.login1", "/org/freedesktop/login1", "org.freedesktop.login1.Manager", "Inhibit", "ssss"); m.WriteString("shutdown:sleep"); m.WriteString("RackUp"); m.WriteString("Writes down when and tells connected devices"); m.WriteString("delay"); return m.CreateMessage(); }
                _lock = await c.CallMethodAsync(M(), (Message m, object s) => m.GetBodyReader().ReadHandle<Microsoft.Win32.SafeHandles.SafeFileHandle>()).WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (Exception ex) { RackUp.Log.Write("logind inhibit: " + ex.Message); } finally { _one.Release(); }
        }
        void Free() { _lock?.Dispose(); _lock = null; }
        async Task Run(PowerLog p)
        {
            for (int i = 0; !_gone; i++)
            {
                try
                {
                    var c = new DBusConnection(DBusAddress.System); await c.ConnectAsync(); _c = c; const string I = "org.freedesktop.login1.Manager", P = "/org/freedesktop/login1";
                    MatchRule On(string m) => new() { Type = MessageType.Signal, Sender = "org.freedesktop.login1", Interface = I, Member = m, Path = P };
                    await c.AddMatchAsync(On("PrepareForSleep"), (Message m, object s) => m.GetBodyReader().ReadBool(), (Exception ex, bool on, object a, object b) => { if (ex == null) _ = Task.Run(() => { if (on) { p.Ending("sleep", 100); Free(); } else { p.Awake(); _ = Hold(); } }); }, ObserverFlags.None, null, null, false);
                    // 새 판(systemd 255 부터)은 끄는지 다시 켜는지도 알려 줌. 옛 판은 '꺼지는 중' 만
                    await c.AddMatchAsync(On("PrepareForShutdownWithMetadata"), (Message m, object s) => { var r = m.GetBodyReader(); bool on = r.ReadBool(); var d = r.ReadDictionaryOfStringToVariantValue(); return (on, d.TryGetValue("type", out var t) && t.Type == VariantValueType.String ? t.GetString() : ""); }, (Exception ex, (bool on, string type) x, object a, object b) => { if (ex == null && x.on) _ = Task.Run(() => p.Ending(x.type.Contains("reboot") ? "restart" : x.type.Contains("off") || x.type == "halt" ? "shutdown" : "off", 300)).ContinueWith(_ => Free()); }, ObserverFlags.None, null, null, false);
                    await c.AddMatchAsync(On("PrepareForShutdown"), (Message m, object s) => m.GetBodyReader().ReadBool(), (Exception ex, bool on, object a, object b) => { if (ex == null && on) _ = Task.Run(async () => { await Task.Delay(150); p.Ending(RackUp.Lin.LPower.Stopping() ?? "off", 300); Free(); }); }, ObserverFlags.None, null, null, false);
                    await Hold(); await c.DisconnectedAsync(); Free();
                }
                catch (Exception ex) { if (i == 0) RackUp.Log.Write("logind: " + ex.Message); }
                if (!_gone) await Task.Delay(TimeSpan.FromMinutes(Math.Min(30, 1 << Math.Min(i, 5))));
            }
        }
        public void Dispose() { _gone = true; Free(); _c?.Dispose(); }
    }
}
