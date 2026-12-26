// 켜짐 · 꺼짐 · 다시 시작 · 절전 · 갑자기 꺼짐의 기록.
//  근거: Windows 시스템 기록(41 · 42 · 107 · 1074 · 6005 · 6006 · 6008 · 12 · 13 · 27) + 30초마다 남기는 '살아 있음' 표시. 기록에 없으면 모른다고 말함.
//  꺼지기 직전에는 접속한 기기들에 무엇 때문인지 먼저 알림 (Ending).
using System.Runtime.InteropServices;

namespace RackUp;

public sealed class PowerLog(Host h) : IDisposable
{
    readonly object _lk = new(); List<Obj> _e = new(), _spans = new(); Timer _beat; IntPtr _reg; static PowerLog _self; string P => Path.Combine(App.DataDir, "power.json"); string PBeat => Path.Combine(App.DataDir, "alive.json");
    /// <summary>지금 켜진 때 (이 값이 바뀌면 다시 켜진 것)</summary>
    public long Boot { get; private set; } = TickBoot(); public string Source = "beat"; long _start = U.Now;
    /// <summary>꺼지는 중이면 무엇인지: shutdown · restart · off(둘 중 모름) · sleep · app(RackUp 만 끝남)</summary>
    public string Going { get; private set; } public int Seq { get; private set; } = 1; TaskCompletionSource _tick = new(TaskCreationOptions.RunContinuationsAsynchronously);
    static long TickBoot() => App.Win ? U.Now - Environment.TickCount64 / 1000 : Lin.LPower.Boot(); static int Every => !App.Win && Lin.LPower.OnBattery ? 120000 : 30000;
    /// <summary>리눅스: 절전 · 끄기 알림(systemd-logind)을 듣는 것. 창과 한 파일인 리눅스 앱이 넣어 줌</summary>
    public static Func<PowerLog, IDisposable> Watcher; IDisposable _w;

    public void Start()
    {
        _self = this; try { if (File.Exists(P)) { var o = Json.ParseObj(File.ReadAllText(P)); _e = o.List("entries")?.OfType<Obj>().ToList() ?? new(); _spans = o.List("spans")?.OfType<Obj>().ToList() ?? new(); } } catch (Exception ex) { Log.Write("power log: " + ex.Message); }
        try { if (File.Exists(PBeat) && Json.TryObj(File.ReadAllText(PBeat)) is { } b && b.Long("t") > 0) { _spans.Add(b); if (_spans.Count > 200) _spans.RemoveRange(0, 50); } } catch { }
        var last = Demo.On ? null : _spans.LastOrDefault(); Beat(null); _beat = new Timer(_ => { Beat(null); int e = Every; try { _beat?.Change(e, e); } catch (ObjectDisposedException) { } }, null, 30000, 30000); if (App.Win && !Demo.On) Watch(); else if (!Demo.On) _w = Watcher?.Invoke(this);
        _ = Task.Run(() => { Refresh(); Tell(last); });
    }
    void Beat(string end) { if (Demo.On) return; try { App.WriteAtomic(PBeat, new Obj("from", _start, "t", U.Now, "boot", Boot, "end", end).ToString()); } catch { } }
    /// <summary>시스템 기록을 다시 읽어 시간표를 새로 만듦. 기록에서 이미 밀려난 옛것은 저장해 둔 것을 씀</summary>
    public void Refresh()
    {
        if (Demo.On) { lock (_lk) { _e = DemoEntries(); Boot = Demo.Boot; Source = "log"; } return; }
        List<Obj> ev = null; try { ev = Environment.GetEnvironmentVariable("RACKUP_TEST_EVENTS") is { Length: > 0 } f ? (Json.Parse(File.ReadAllText(f)) as List<object>)?.OfType<Obj>().ToList() : App.Win ? Win.WPowerEvents.Read(90) : Lin.LPower.Read(90); } catch (Exception ex) { Log.Write("power log: " + ex.Message); }
        lock (_lk)
        {
            var now = new Obj("from", _start, "t", U.Now, "boot", TickBoot()); var n = Build(ev ?? new(), _spans.Append(now).ToList()); long first = ev?.Count > 0 ? ev.Min(x => x.Long("t")) : long.MaxValue; if (ev is { Count: > 0 }) { _e = _e.Where(x => x.Long("t") < first).Concat(n).ToList(); Source = "log"; } else _e = n;
            if (_e.Count > 1500) _e.RemoveRange(0, _e.Count - 1500); var on = _e.LastOrDefault(x => x.Str("kind") == "on"); var was = Boot; Boot = on != null && ev is { Count: > 0 } ? on.Long("t") : TickBoot(); if (Math.Abs(was - Boot) > 60) Poke(); try { App.WriteAtomic(P, new Obj("entries", _e.Cast<object>().ToList(), "spans", _spans.Cast<object>().ToList()).ToString()); } catch { }
        }
    }
    void Poke() { TaskCompletionSource t; lock (_lk) { Seq++; t = _tick; _tick = new(TaskCreationOptions.RunContinuationsAsynchronously); } t.TrySetResult(); }
    /// <summary>다른 PC 의 RackUp 이 기다리는 곳: 바뀌거나 시간이 지나면 돌아옴</summary>
    public async Task Changed(int seen, int ms, CancellationToken ct) { Task t; lock (_lk) { if (seen != Seq) return; t = _tick.Task; } await Task.WhenAny(t, Task.Delay(ms, ct)); }

    // ── 꺼지기 직전 · 절전 ──
    /// <summary>PC 가 꺼지거나 앱이 끝나는 중. 접속한 기기들이 받을 시간을 조금 줌</summary>
    public void Ending(string act, int wait = 400)
    {
        if (Going is not (null or "sleep")) return; if (act == "app" && !App.Win && !Demo.On) act = Lin.LPower.Stopping() ?? "app"; if (act == "pc" && !App.Win) act = Demo.On ? "off" : Lin.LPower.Stopping() ?? "off"; if (act == "pc") { act = "off"; try { var t = Win.WPowerEvents.Read(0).LastOrDefault(x => x.Int("id") == 1074); if (t != null && U.Now - t.Long("t") < 300) act = ActOf(t.Sub("data")) ?? "off"; } catch { } }
        Going = act; Beat(act); Log.Write("going: " + act); Poke(); h.Fire("going", new Obj("act", act, "t", U.Now)); Task a = act is "shutdown" or "restart" or "off" ? h.Alerts?.PcOff(act) : null; Thread.Sleep(wait); try { a?.Wait(2500); } catch { }
    }
    public void Awake() { if (Going == null) return; Going = null; Poke(); h.Fire("going", new Obj("act", null)); _ = Task.Run(async () => { await Task.Delay(6000); Refresh(); h.Fire("host", new Obj("changed", true)); }); }
    [DllImport("powrprof.dll")] static extern uint PowerRegisterSuspendResumeNotification(int flags, IntPtr recipient, out IntPtr handle); [DllImport("powrprof.dll")] static extern uint PowerUnregisterSuspendResumeNotification(IntPtr h);
    static IntPtr _sub;
    [UnmanagedCallersOnly] static uint OnPower(IntPtr c, uint type, IntPtr s) { try { if (type == 4) _self?.Ending("sleep", 300); else if (type is 7 or 0x12) _self?.Awake(); } catch { } return 0; }
    unsafe void Watch() { try { if (_sub == 0) { _sub = Marshal.AllocHGlobal(16); Marshal.WriteIntPtr(_sub, (IntPtr)(delegate* unmanaged<IntPtr, uint, IntPtr, uint>)&OnPower); Marshal.WriteIntPtr(_sub, 8, 0); } PowerRegisterSuspendResumeNotification(2, _sub, out _reg); } catch (Exception ex) { Log.Write("power watch: " + ex.Message); } }
    public void Dispose() { _beat?.Dispose(); _w?.Dispose(); if (_reg != 0) { PowerUnregisterSuspendResumeNotification(_reg); _reg = 0; } if (Going is null or "sleep") Beat("app"); if (_self == this) _self = null; }

    /// <summary>켜진 뒤 처음: 지난번에 갑자기 꺼졌으면 알림</summary>
    void Tell(Obj last)
    {
        List<Obj> l; lock (_lk) l = _e.ToList(); var on = l.LastOrDefault(x => x.Str("kind") == "on"); if (on == null || last == null || U.Now - on.Long("t") > 1800 || last.Long("t") >= on.Long("t") + 60) return;   // 이미 알렸거나 오래됨
        var down = l.LastOrDefault(x => x.Str("kind") is "off" or "lost" && x.Long("t") <= on.Long("t")); h.Alerts?.PcOn(on, down); h.Rules?.On("pc", new Obj("state", down?.Str("kind") == "lost" ? "lost" : on.Str("after") == "restart" ? "restart" : "on"));
    }

    // ── 시간표 만들기 (순수 계산. 시험은 지어낸 기록으로) ──
    static string ActOf(Obj d) { var s = (d?.Str("param5") ?? "").ToLowerInvariant(); return s.Contains("restart") || s.Contains("다시 시작") || s.Contains("reboot") ? "restart" : s.Contains("power off") || s.Contains("전원 끄기") || s.Contains("shutdown") || s.Contains("shut down") || s.Contains("종료") ? "shutdown" : null; }
    static bool LogOff(Obj d) { var s = (d.Str("param5") ?? "").ToLowerInvariant(); return s.Contains("logoff") || s.Contains("log off") || s.Contains("sign out") || s.Contains("로그오프") || s.Contains("로그아웃"); }
    /// <summary>적힌 말이 있으면 그것, 없으면 까닭. '기타(계획되지 않음)' 처럼 뜻 없는 말은 뺌</summary>
    static string Why(Obj d) { var c = U.Clean(d?.Str("param6"), 200); if (c.Length > 0) return c; c = U.Clean(d?.Str("param3"), 200); return c.StartsWith("기타") || c.StartsWith("Other (") || c.Contains("제목 찾지") || c.Contains("제목을 찾") || c.StartsWith("No title") ? "" : c; }
    static string Who(string w) { w = U.Clean(w, 100); var me = Environment.MachineName + "\\"; return w.StartsWith(me, StringComparison.OrdinalIgnoreCase) ? w[me.Length..] : w; }
    static string WhoBy(string exe) => Path.GetFileName((exe ?? "").Split(" (")[0].Trim().Replace('\\', '/'));
    public static List<Obj> Build(List<Obj> events, List<Obj> spans)
    {
        var r = new List<Obj>(); spans = spans.OrderBy(x => x.Long("t")).ToList(); var ev = events.OrderBy(x => x.Long("t")).ToList();
        if (ev.Count == 0) return FromBeats(spans);
        Obj req = null, stop = null, on = null; bool lost = false; Obj p41 = null; long t6008 = 0, code = 0;
        long Alive(long before) { var after = r.LastOrDefault(x => x.Str("kind") is "on" or "wake")?.Long("t") ?? 0; return spans.Where(s => s.Long("t") < before && s.Long("t") > after).Select(s => s.Long("t")).DefaultIfEmpty(0).Max(); }
        void Close()   // 켜짐 하나를 마무리: 그 앞이 어떻게 꺼졌는지 정함
        {
            if (on == null) return; long t = on.Long("t"); bool resumeOnly = on.Int("type", -1) == 2; if (resumeOnly && !lost) { Wake(t, "", null); on = null; return; }
            if (stop != null || req != null && !lost) { long ot = stop?.Long("t") ?? req.Long("t"); var d = req?.Sub("data"); var act = req != null ? ActOf(d) : null; act ??= t - ot < 180 ? "restart" : "off"; r.Add(new Obj("t", ot, "kind", "off", "act", act, "by", req == null ? "" : WhoBy(d.Str("param1")), "why", Why(d), "who", Who(d?.Str("param7")))); }
            else if (lost) { long a = Alive(t), lt = t6008 > 0 && t6008 < t ? t6008 : a; if (a > lt) lt = a; var pd = p41?.Sub("data"); long bug = code != 0 ? code : Num(pd?.Str("BugcheckCode")); bool button = Num(pd?.Str("PowerButtonTimestamp")) > 0; r.Add(new Obj("t", lt > 0 ? lt : t, "kind", "lost", "approx", true, "known", lt > 0, "why", bug != 0 ? "crash" : button ? "button" : pd?.Bool("unknown") == true ? "unknown" : "power", "code", bug != 0 ? "0x" + bug.ToString("X") : "")); }
            var prev = r.LastOrDefault(); if (prev != null && prev.Str("kind") is "off" or "lost" && prev.Long("t") > t) prev["t"] = t; r.Add(new Obj("t", t, "kind", "on", "fast", on.Int("type", -1) == 1, "after", prev?.Str("kind") == "lost" ? "lost" : prev?.Str("act") ?? "", "down", prev != null && prev.Str("kind") is "off" or "lost" && prev.Bool("known", true) ? t - prev.Long("t") : null));
            on = req = stop = p41 = null; lost = false; t6008 = code = 0;
        }
        void Wake(long t, string by, long? slept) { var l = r.LastOrDefault(); if (l?.Str("kind") == "wake" && t - l.Long("t") < 180) { if (by.Length > 0) l["by"] = by; return; } if (l?.Str("kind") is not "sleep") return; r.Add(new Obj("t", t, "kind", "wake", "by", by, "down", t - l.Long("t"))); }
        foreach (var e in ev)
        {
            long t = e.Long("t"); var d = e.Sub("data") ?? new Obj(); int id = e.Int("id"); bool booting = id is 12 or 27 or 41 or 6008 or 6005 or 1001;
            if (on != null && (!booting || t - on.Long("t") > 900)) if (!(id is 107 or 1)) Close();
            switch (id)
            {
                case 1074: if (LogOff(d)) break; req = e; stop = null; break;
                case 13: case 6006: stop = e; if (req != null && t - req.Long("t") > 1800) req = null; break;
                case 42: if (req != null && t - req.Long("t") < 900 || stop != null) { stop ??= e; break; } r.Add(new Obj("t", t, "kind", "sleep", "hib", d.Str("TargetState") == "5", "why", d.Str("Reason") ?? "")); break;
                case 506: r.Add(new Obj("t", t, "kind", "sleep", "hib", false, "modern", true)); break;
                case 507: { var l = r.LastOrDefault(); if (l?.Bool("modern") == true && t - l.Long("t") < 300) r.Remove(l); else Wake(t, "", null); break; }
                case 107: if (on == null) Wake(t, "", null); break; case 1: if (on == null) Wake(t, U.Clean(d.Str("WakeSourceText"), 120), null); break;
                case 12: case 27: case 6005: case 41: case 6008: case 1001:
                    if (id == 1001 && on == null) break;
                    on ??= new Obj("t", t, "type", -1); if (id == 27) on["type"] = (int)Num(d.Str("BootType")); if (id == 41) { lost = true; p41 = e; } if (id == 6008) { lost = true; t6008 = e.Long("at"); } if (id == 1001) { lost = true; var c = d.Str("param1") ?? ""; code = Num(c.Split(' ')[0]); } break;
            }
        }
        Close(); return r;
    }
    static long Num(string s) { if (string.IsNullOrEmpty(s)) return 0; try { return s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? (long)Convert.ToUInt64(s[2..], 16) : long.TryParse(s, out var v) ? v : 0; } catch { return 0; } }
    /// <summary>시스템 기록이 없을 때: '살아 있음' 표시만으로. 켜진 때가 달라졌을 때만 꺼졌던 것으로 봄</summary>
    static List<Obj> FromBeats(List<Obj> s)
    {
        var r = new List<Obj>(); for (int i = 0; i < s.Count; i++) { var x = s[i]; if (i > 0) { var p = s[i - 1]; if (Math.Abs(p.Long("boot") - x.Long("boot")) < 120) continue; var end = p.Str("end"); bool clean = end is "shutdown" or "restart" or "off"; r.Add(new Obj("t", p.Long("t"), "kind", clean ? "off" : "lost", "act", clean ? end : null, "approx", !clean, "known", true, "why", clean ? "" : "unknown")); r.Add(new Obj("t", x.Long("boot"), "kind", "on", "after", clean ? end : "lost", "down", Math.Max(0, x.Long("boot") - p.Long("t")))); } else if (x.Long("boot") > 0) r.Add(new Obj("t", x.Long("boot"), "kind", "on", "after", "")); } return r;
    }

    /// <summary>화면 · 명령줄에 주는 것</summary>
    public Obj State(int days, bool full)
    {
        List<Obj> l; lock (_lk) l = _e.ToList(); return View(l, Boot, U.Now, Source, days, full, Going);
    }
    public static Obj View(List<Obj> l, long boot, long now, string src, int days, bool full, string going)
    {
        long from = now - days * 86400L; var o = new List<object>(); foreach (var x in l.Where(x => x.Long("t") >= from)) { var c = new Obj(); foreach (var kv in x) if (full || kv.Key is not ("who" or "by")) c[kv.Key] = kv.Value; c["text"] = Text(c); o.Add(c); }
        o.Reverse(); return new Obj("boot", boot, "now", now, "source", src, "going", going, "days", days, "first", l.Count > 0 ? l[0].Long("t") : now, "up", Share(l, now, 7), "up30", Share(l, now, 30), "lost30", l.Count(x => x.Str("kind") == "lost" && x.Long("t") > now - 30 * 86400L), "entries", o);
    }
    /// <summary>지난 며칠 가운데 켜져 있던 비율 (%). 기록이 그만큼 없으면 있는 만큼만</summary>
    static object Share(List<Obj> l, long now, int days)
    {
        if (l.Count == 0) return null; long from = Math.Max(now - days * 86400L, l[0].Long("t")); if (now - from < 3600) return null; long up = 0, at = from; bool on = l.LastOrDefault(x => x.Long("t") <= from)?.Str("kind") is "on" or "wake"; foreach (var x in l.Where(x => x.Long("t") > from)) { if (on) up += x.Long("t") - at; at = x.Long("t"); on = x.Str("kind") is "on" or "wake"; } if (on) up += now - at; return Math.Round(100.0 * up / (now - from), 1);
    }
    // ── 켜짐 달력 ──
    public Obj Calendar(int days) { List<Obj> l; lock (_lk) l = _e.ToList(); return Days(l, U.Now, days); }
    /// <summary>하루에 하나: 켜짐 · 절전 · 꺼짐 · 모름(초), 켠 횟수, 갑자기 꺼진 횟수. 기록이 시작되기 전은 '모름'</summary>
    public static Obj Days(List<Obj> l, long now, int days)
    {
        var r = new List<object>(); var d0 = DateTimeOffset.FromUnixTimeSeconds(now).LocalDateTime.Date; List<int> ons = new(), offs = new();
        for (int i = days - 1; i >= 0; i--)
        {
            var d = d0.AddDays(-i); long a = U.Unix(DateTime.SpecifyKind(d, DateTimeKind.Local)), b = Math.Min(now, U.Unix(DateTime.SpecifyKind(d.AddDays(1), DateTimeKind.Local))), at = a; var sum = new long[4]; int boots = 0, lost = 0; long on1 = 0, off1 = 0;
            int State(string k) => k switch { "on" or "wake" => 0, "sleep" => 1, null => 3, _ => 2 }; int cur = State(l.LastOrDefault(x => x.Long("t") <= a)?.Str("kind"));
            foreach (var x in l.Where(x => x.Long("t") > a && x.Long("t") < b)) { long t = x.Long("t"); sum[cur] += t - at; at = t; var k = x.Str("kind"); cur = State(k); if (k == "on") boots++; if (k == "lost") lost++; if (cur == 0 && on1 == 0) on1 = t; if (cur is 1 or 2) off1 = t; } sum[cur] += Math.Max(0, b - at);
            r.Add(new Obj("d", d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), "t", a, "len", b - a, "on", sum[0], "sleep", sum[1], "off", sum[2], "none", sum[3], "boots", boots, "lost", lost)); if (i > 0 && sum[3] == 0) { if (on1 > 0) ons.Add((int)((on1 - a) / 60)); if (off1 > 0) { int m = (int)((off1 - a) / 60); offs.Add(m < 300 ? m + 1440 : m); } }
        }
        string Mid(List<int> m) { if (m.Count < 7) return null; m.Sort(); int v = m[m.Count / 2] % 1440; return $"{v / 60:00}:{v % 60:00}"; } var known = r.OfType<Obj>().Where(x => x.Long("none") * 2 < x.Long("len")).ToList();
        return new Obj("now", now, "days", r, "known", known.Count, "avg", known.Count == 0 ? null : (long)known.Average(x => 86400.0 * x.Long("on") / Math.Max(1, x.Long("len"))), "lost", known.Sum(x => x.Int("lost")), "usualOn", Mid(ons), "usualOff", Mid(offs));
    }
    static List<Obj> DemoEntries()
    {
        long b = Demo.Boot, D = 86400; string who = @"NAMU-PC\namu"; var old = new List<Obj>(); var d0 = DateTimeOffset.FromUnixTimeSeconds(b).LocalDateTime.Date; var rnd = new Random(5);
        for (int i = 84; i > 25; i--) { var d = d0.AddDays(-i); if (d.DayOfWeek == DayOfWeek.Sunday && i % 3 == 0) continue; long m = U.Unix(DateTime.SpecifyKind(d, DateTimeKind.Local)); old.Add(new("t", m + 32400 + rnd.Next(4200), "kind", "on", "after", "shutdown")); if (i % 4 == 0) { old.Add(new("t", m + 43200 + rnd.Next(1800), "kind", "sleep", "hib", false)); old.Add(new("t", m + 47000 + rnd.Next(4000), "kind", "wake")); } old.Add(i == 47 ? new("t", m + 70000, "kind", "lost", "approx", true, "known", true, "why", "power", "code", "") : new("t", m + 80000 + rnd.Next(5400), "kind", "off", "act", "shutdown", "by", "StartMenuExperienceHost.exe", "why", "", "who", who)); }
        return new(old)
        {
            new("t", b - 24 * D, "kind", "on", "after", ""), new("t", b - 18 * D, "kind", "off", "act", "restart", "by", "svchost.exe", "why", L.S("Windows 업데이트", "Windows Update"), "who", @"NT AUTHORITY\SYSTEM"), new("t", b - 18 * D + 95, "kind", "on", "after", "restart", "down", 95L), new("t", b - 11 * D - 3600, "kind", "lost", "approx", true, "known", true, "why", "power", "code", ""), new("t", b - 11 * D, "kind", "on", "after", "lost", "down", 3600L),
            new("t", b - 4 * D, "kind", "sleep", "hib", false, "why", "4"), new("t", b - 4 * D + 27000, "kind", "wake", "by", L.S("전원 단추", "Power button"), "down", 27000L), new("t", b - 1200, "kind", "off", "act", "shutdown", "by", "StartMenuExperienceHost.exe", "why", "", "who", who), new("t", b, "kind", "on", "fast", true, "after", "shutdown", "down", 1200L), new("t", b + 2 * D, "kind", "sleep", "hib", false, "why", "7"), new("t", b + 2 * D + 25200, "kind", "wake", "by", L.S("네트워크 어댑터", "Network adapter"), "down", 25200L),
        };
    }
    /// <summary>한 줄 설명</summary>
    public static string Text(Obj x)
    {
        string who = x.Str("who") is { Length: > 0 } w ? " · " + w : "", by = x.Str("by") is { Length: > 0 } b ? " (" + b + ")" : ""; string dn = x["down"] == null ? "" : L.S($" · {U.Dur(x.Long("down"))} 만에", $" · after {U.Dur(x.Long("down"))}"), why = x.Str("why") is { Length: > 0 } y ? " · " + y : "";
        return x.Str("kind") switch
        {
            "on" => (x.Str("after") == "restart" ? L.S("다시 켜짐", "Started again") : L.S("켜짐", "Turned on")) + dn, "wake" => L.S("절전에서 깨어남", "Woke up") + dn + by, "sleep" => x.Bool("hib") ? L.S("최대 절전", "Hibernated") : L.S("절전", "Went to sleep"),
            "off" => (x.Str("act") switch { "restart" => L.S("다시 시작", "Restarted"), "shutdown" => L.S("끔", "Shut down"), _ => L.S("꺼짐", "Turned off") }) + by + who + why,
            _ => x.Str("why") switch { "crash" => L.S("Windows 가 멈춰 꺼짐 (블루 스크린 ", "Windows crashed (stop code ") + x.Str("code") + ")", "button" => L.S("전원 단추를 길게 눌러 꺼짐", "Forced off with the power button"), "power" => L.S("갑자기 꺼짐 (정전이나 전원 문제로 보임)", "Lost power or froze"), _ => L.S("갑자기 꺼짐 (이유는 기록에 없음)", "Went off without a shutdown (reason not recorded)") }
        };
    }
}
