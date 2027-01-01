// rackup: 호스트 · 명령줄 · top. 인자가 없으면 시스템 정보를 보여 줌
using System.Collections;
using System.Text;
using RackUp;
using RackUp.Tui;
using Host = RackUp.Host;

public static partial class Cli
{
    static bool _json, _yes; static List<string> A; static Host _h;
    static string Opt(string n, string def = null) { for (int i = 0; i < A.Count; i++) { if (A[i].StartsWith(n + "=")) { var v = A[i][(n.Length + 1)..]; A.RemoveAt(i); return v; } if (A[i] == n && i + 1 < A.Count) { var v = A[i + 1]; A.RemoveRange(i, 2); return v; } } return def; }
    static bool Flag(params string[] n) { int i = A.FindIndex(n.Contains); if (i < 0) return false; A.RemoveAt(i); return true; }

    public static int Main2(string[] args)
    {
        A = args.ToList(); try { if (App.Win && !Console.IsOutputRedirected) Console.OutputEncoding = new UTF8Encoding(false); else if (Console.IsOutputRedirected) { Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true }); Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true }); } } catch { }
        _json = Flag("--json"); _yes = Flag("-y", "--yes"); if (Flag("--demo") || Environment.GetEnvironmentVariable("RACKUP_DEMO") == "1") App.Demo = true; if (Opt("--lang") is { } lg && lg is "ko" or "en") L.Default = lg; if (Opt("--data") is { } dd) App.DataDir = Path.GetFullPath(dd); Directory.CreateDirectory(App.Demo && Environment.GetEnvironmentVariable("RACKUP_DATA") == null ? App.DataDir = Path.Combine(Path.GetTempPath(), "rackup-demo") : ".");
        var cmd = A.Count > 0 && !A[0].StartsWith("--") ? A[0].ToLowerInvariant() : ""; if (cmd != "") A.RemoveAt(0);
        try { return Run(cmd); }
        catch (NeedAdmin) { return Bad("need_admin", L.S("관리자 권한이 필요합니다. ", "Administrator rights are required. ") + (App.Win ? L.S("관리자 권한 터미널에서 다시 실행하거나, RackUp 앱에서 '관리 권한'을 켜세요.", "Run it from an elevated terminal, or turn on admin rights in the RackUp app.") : L.S("sudo 를 붙여 다시 실행하세요.", "Run it again with sudo."))); }
        catch (Fail f) { return Bad(f.Code, f.Message); } catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Write(ex.ToString()); return Bad("error", ex.Message); }
    }
    static int Bad(string code, string msg) { if (_json) Console.WriteLine(new Obj("ok", false, "code", code, "error", msg)); else Console.Error.WriteLine(msg); return 1; }
    static Host H { get { if (_h == null) { _h = Host.Light(); if (!App.Demo) try { var c = Config.Load(); _h.Cfg.Protect = c.Protect; _h.Cfg.HostName = c.HostName; } catch { } } return _h; } }
    /// <summary>이 프로세스에서 바로 하고, 권한이 모자라면 켜져 있는 호스트(도우미)에 맡김</summary>
    static object Op(string name, Obj a = null) { a ??= new(); a["confirm"] = true; try { return Ops.Invoke(new Ctx { H = H, Local = true }, name, a); } catch (NeedAdmin) { using var l = LocalPipe.Connect(); if (l == null) throw; return l.Call(name, a); } }
    static object Pipe(string name, Obj a = null) { using var l = LocalPipe.Connect(1500) ?? throw new Fail("no_host", L.S("RackUp 이 꺼져 있습니다. 앱을 켜거나 'rackup host' 를 실행하세요.", "RackUp is not running. Open the app or run: rackup host")); a ??= new(); a["confirm"] = true; return l.Call(name, a); }
    static List<Obj> List(object o) => o is IEnumerable e ? e.OfType<Obj>().ToList() : new();
    static int Out(object o, Action text) { if (_json) Console.WriteLine(Json.Write(o, !Console.IsOutputRedirected)); else text(); return 0; }
    static void Table(string[] head, IEnumerable<string[]> rows, string right = "")
    {
        var all = rows.ToList(); int n = head.Length; var w = new int[n]; for (int i = 0; i < n; i++) w[i] = Math.Max(Term.Width(head[i]), all.Count == 0 ? 0 : all.Max(r => Term.Width(r[i] ?? ""))); int tw = Console.IsOutputRedirected ? 100000 : Math.Max(60, Console.WindowWidth - 1); int over = w.Sum() + 2 * (n - 1) - tw; for (int g = 0; over > 0 && g < 3; g++) { int k = Array.IndexOf(w, w.Max()); int cut = Math.Min(over, w[k] - 12); if (cut <= 0) break; w[k] -= cut; over -= cut; } bool c = Term.Ansi(); string Ln(string[] r) => string.Join("  ", r.Select((x, i) => i == n - 1 && !right.Contains((char)('0' + i)) ? Term.Fit(x ?? "", w[i]).TrimEnd() : Term.Fit(x ?? "", w[i], right.Contains((char)('0' + i))))); Console.WriteLine(c ? "\x1b[1m" + Ln(head) + "\x1b[0m" : Ln(head)); foreach (var r in all) Console.WriteLine(Ln(r));
    }
    static bool Ask(string q) { if (_yes) return true; if (_json || Console.IsInputRedirected) throw new Fail("confirm", L.S("확인이 필요합니다. --yes 를 붙이세요.", "Confirmation needed. Add --yes.")); Console.Write(q + " [y/N] "); return Console.ReadLine()?.Trim().ToLowerInvariant() is "y" or "yes" or "예" or "ㅛ"; }
    static Palette Pal() { var t = Opt("--theme") ?? Opt("--palette"); if (t == null) return null; return t.StartsWith("NOWP1.") ? Palette.FromCode(t) ?? throw new Fail("args", L.S("팔레트 코드가 맞지 않습니다.", "The palette code is not valid.")) : Palette.All().FirstOrDefault(p => p.Id == t || p.Name.Equals(t, StringComparison.OrdinalIgnoreCase)) ?? throw new Fail("args", L.S("그런 테마가 없습니다: ", "No such theme: ") + string.Join(", ", Palette.All().Select(p => p.Id))); }
    static string Arg(string what) { if (A.Count == 0) throw new Fail("args", L.S("빠진 값: ", "Missing: ") + what); var v = A[0]; A.RemoveAt(0); return v; }
    static string When(long t) => t <= 0 ? "-" : DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime.ToString("yyyy-MM-dd HH:mm");

    static int Run(string cmd)
    {
        switch (cmd)
        {
            case "": case "info": case "fetch":
            {
                if (Flag("--help", "-h", "help")) return Help(); if (Flag("--version")) { Console.WriteLine("RackUp " + App.Version); return 0; } bool hide = Flag("--hide-name", "--hide"), nologo = Flag("--no-logo"); var pal = Pal() ?? Palette.BuiltIn()[0]; bool forced = Flag("--color"); Unknown(); var d = Fetch.Data(H, hide); return Out(d, () => { bool c = Term.Ansi() || forced; int w = 120; try { if (!Console.IsOutputRedirected) w = Console.WindowWidth - 1; } catch { } Console.Write((c ? "\n" : "") + Fetch.Render(d, pal, c, !nologo && w >= 76, w) + (c ? "\n" : "")); });
            }
            case "help": case "-h": case "/?": return Help(); case "version": Console.WriteLine("RackUp " + App.Version); return 0;
            case "top": { var pal = Pal(); if (Opt("--shot") is { } sh) { var wh = sh.Split('x').Select(int.Parse).ToArray(); Console.Write(Top.Shot(H, pal, wh[0], wh[1], Flag("--color"), Opt("--mode", ""))); return 0; } if (Flag("--themes")) { foreach (var p in Palette.All()) Console.WriteLine($"{p.Id,-14} {p.Name}"); return 0; } Unknown(); return Top.Run(H, pal); }
            case "today": case "fix": case "snap": case "promise": case "promises": return CareCmd(cmd);
            case "moment": return MomentCmd(); case "note": return NoteCmd(); case "doors": return DoorsCmd(); case "spots": return SpotsCmd(); case "alerts": return AlertsCmd();
            case "ps": return Ps(); case "kill": return Kill(); case "services": case "service-list": case "svc": return Services(); case "disks": case "disk": return Disks(); case "net": return Net_(); case "power": return Power(); case "mem": return Mem(); case "events": return Events(); case "peers": case "peer": return PeersCmd(); case "now": return NowCmd(); case "scene": case "scenes": return SceneCmd(); case "rule": case "rules": return RuleCmd(); case "prog": case "program": return ProgCmd(); case "apps": { var l = List(Op("app.list")); var f = A.FirstOrDefault(); if (f != null) l = l.Where(x => x.Str("name").Contains(f, StringComparison.OrdinalIgnoreCase)).ToList(); return Out(l, () => Table(new[] { L.S("이름", "Name"), L.S("버전", "Version"), L.S("만든 곳", "Publisher"), L.S("크기", "Size") }, l.Select(x => new[] { x.Str("name"), x.Str("version"), x.Str("company"), x.Long("size") > 0 ? U.Size(x.Long("size")) : "" }), "3")); }
            case "updates": { var o = (Obj)Op("upd.state", new Obj("fresh", Flag("--check"))); return Out(o, () => { var p = List(o["pending"]); Console.WriteLine(p.Count == 0 && !App.Win && o.Long("checked") <= 0 ? L.S("이 PC 는 업데이트 목록을 받아 온 적이 없어 알 수 없습니다.", "Not known: this PC has never fetched its list of updates.") : p.Count == 0 ? L.S("설치할 업데이트가 없습니다.", "No updates waiting.") : L.S($"설치할 업데이트 {p.Count}개", $"{p.Count} updates waiting")); foreach (var x in p) Console.WriteLine("  " + x.Str("title")); Console.WriteLine(L.S("마지막 확인: ", "Last checked: ") + When(o.Long("checked"))); }); }
            case "tasks": { var l = List(Op("task.list")); if (!Flag("--all")) l = l.Where(x => !x.Str("folder", "").StartsWith("\\Microsoft")).ToList(); return Out(l, () => Table(new[] { L.S("이름", "Name"), L.S("켜짐", "On"), L.S("언제", "When"), L.S("다음", "Next") }, l.Select(x => new[] { x.Str("name"), x.Bool("on", true) ? "●" : "○", x.Str("when"), x.Str("next") }))); }
            case "startup": { if (A.Count > 1 && A[0] is "on" or "off") { bool on = Arg("on|off") == "on"; var id = Arg("id"); var r = Op("startup.set", new Obj("id", id, "on", on)); return Out(r, () => Console.WriteLine(L.S("바꿨습니다.", "Changed."))); } var l = List(Op("startup.list")); return Out(l, () => Table(new[] { L.S("이름", "Name"), L.S("켜짐", "On"), L.S("어디", "Where"), "ID" }, l.Select(x => new[] { x.Str("name"), x.Bool("on") ? "●" : "○", x.Str("where"), x.Str("id") }))); }
            case "wake": { var r = Op("net.wol", new Obj("mac", Arg("MAC"))); return Out(r, () => Console.WriteLine(L.S("깨우기 신호를 보냈습니다.", "Wake signal sent."))); }
            case "op": { var n = Arg("op"); var a = A.Count > 0 ? Json.ParseObj(A[0]) : new Obj(); Console.WriteLine(Json.Write(Flag("--pipe") || n.StartsWith("host.") || n.StartsWith("dev.") || n.StartsWith("acc.") || n.StartsWith("p2p.") ? Pipe(n, a) : Op(n, a), true)); return 0; }
            // ── 호스트 ──
            case "host": return HostCmd(); case "pin": return PinCmd(); case "devices": return Devices(); case "open": { var o = (Obj)Pipe("host.ticket"); Console.WriteLine(o.Str("url") + "#t=" + o.Str("ticket")); Console.Error.WriteLine(L.S("30초 안에 브라우저에서 여세요. 이 PC 에서 한 번만 통합니다.", "Open it in a browser within 30 seconds. Works once, on this PC.")); return 0; }
            case "kick": { bool forget = Flag("--forget"); if (!Ask(forget ? L.S("모든 연결을 끊고 기억한 기기도 지울까요?", "End every connection and forget all devices?") : L.S("모든 연결을 끊을까요?", "End every connection?"))) return 1; var o = (Obj)Pipe("host.kick", new Obj("forget", forget, "close", Flag("--close"))); return Out(o, () => Console.WriteLine(L.S($"{o["ended"]}개를 끊었습니다.", $"Ended {o["ended"]}."))); }
            case "connect": { var o = (Obj)(LocalPipe.Connect() is { } l ? l.Call("p2p.open", new Obj("code", Arg("code"))) : RackUp.P2p.Client.Open(Arg("code"), false)); Console.WriteLine("https://" + o.Str("addr") + "/   " + o.Str("name")); if (LocalPipe.Connect() == null) { Console.Error.WriteLine(L.S("이 창을 닫으면 끊깁니다 (Ctrl+C).", "Closing this window disconnects (Ctrl+C).")); Thread.Sleep(-1); } return 0; }
            case "service": return ServiceCmd();
            // ── 내부 ──
            case "agent": return Agent.Run(CancellationToken.None); case "helper": return Helper.RunUser(Opt("--pipe", ""), int.TryParse(Opt("--parent"), out var pp) ? pp : 0);
            case "svc-host": App.AsService = true; return RackUp.Win.WService.Run(RackUp.Win.WService.HostName, ct => { var h = Host.Full(); h.Start(); h.Wait(ct); h.Stop(); }); case "svc-helper": App.AsService = true; return RackUp.Win.WService.Run(RackUp.Win.WService.HelpName, Helper.RunService);
            case "unlock": { using var l = LocalPipe.Connect(3000) ?? throw new Fail("no_host", "no host"); l.Call("unlock", new Obj("key", Opt("--key"))); return 0; } case "--unregister": return Unregister();
        }
        return Bad("args", L.S($"모르는 명령입니다: {cmd}  (rackup help)", $"Unknown command: {cmd}  (rackup help)"));
    }
    static void Unknown() { if (A.Count > 0) throw new Fail("args", L.S("모르는 옵션입니다: ", "Unknown option: ") + A[0]); }

    static int Ps()
    {
        var sort = Opt("--sort", "cpu"); int top = int.TryParse(Opt("--top", _json ? "0" : "25"), out var n) ? n : 25; bool tree = Flag("--tree"), all = Flag("--all"); var f = A.FirstOrDefault(); H.Col.Procs(); if (!App.Demo) { Thread.Sleep(950); } var l = List(Op("proc.list")); if (f != null) l = l.Where(p => p.Str("name").Contains(f, StringComparison.OrdinalIgnoreCase) || p["pid"].ToString() == f).ToList(); l = (sort switch { "mem" => l.OrderByDescending(p => p.Num("mem")), "pid" => l.OrderBy(p => p.Int("pid")), "name" => l.OrderBy(p => p.Str("name"), StringComparer.OrdinalIgnoreCase), "io" => l.OrderByDescending(p => p.Num("io")), _ => l.OrderByDescending(p => p.Num("cpu")).ThenByDescending(p => p.Num("mem")) }).ToList(); int tot = l.Count; if (top > 0 && !all) l = l.Take(top).ToList(); return Out(l, () => { Table(new[] { "PID", L.S("프로그램", "Program"), "CPU", L.S("메모리", "Memory"), L.S("사용자", "User"), L.S("설명", "Description") }, l.Select(p => new[] { p["pid"].ToString(), p.Str("name"), p.Num("cpu").ToString("0.0") + "%", U.Size(p.Num("mem")), p.Str("user", ""), p.Str("desc", "") }), "023"); if (l.Count < tot) Console.WriteLine(L.S($"… {tot}개 가운데 {l.Count}개 (--all 로 모두)", $"… {l.Count} of {tot} (--all for everything)")); });
    }
    static int Kill()
    {
        bool tree = Flag("--tree"), force = Flag("--force"); var who = Arg("PID | name"); var l = List(Op("proc.list")); var hit = int.TryParse(who, out var id) ? l.Where(p => p.Int("pid") == id).ToList() : l.Where(p => p.Str("name").Equals(who, StringComparison.OrdinalIgnoreCase) || p.Str("name").Equals(who + ".exe", StringComparison.OrdinalIgnoreCase)).ToList(); if (hit.Count == 0) throw new Fail("gone", L.S("그런 프로세스가 없습니다: ", "No such process: ") + who); if (!Ask(L.S($"{hit[0].Str("name")} {hit.Count}개를 끝낼까요?", $"End {hit.Count} × {hit[0].Str("name")}?"))) return 1; int n = 0; string err = null; foreach (var p in hit) try { n += ((Obj)Op("proc.kill", new Obj("pid", p.Int("pid"), "start", p.Long("start"), "tree", tree, "force", force))).Int("killed"); } catch (Fail f2) when (hit.Count > 1) { err = f2.Message; } if (n == 0 && err != null) throw new Fail("run", err); return Out(new Obj("ok", true, "killed", n), () => Console.WriteLine(L.S($"{n}개를 끝냈습니다.", $"Ended {n}.")));
    }
    static int Services()
    {
        var act = A.FirstOrDefault(); if (act is "start" or "stop" or "restart" or "enable" or "disable" or "auto" or "manual") { A.RemoveAt(0); var n = Arg("name"); if (!Ask(L.S($"'{n}' 서비스: {act} 할까요?", $"Service '{n}': {act}?"))) return 1; var r = act is "start" or "stop" or "restart" ? Op("svc.act", new Obj("name", n, "act", act, "deps", Flag("--deps"))) : Op("svc.type", new Obj("name", n, "type", act switch { "enable" => "auto", "disable" => "disabled", _ => act })); return Out(r, () => Console.WriteLine(L.S("했습니다.", "Done."))); }
        bool run = Flag("--running"), stop = Flag("--stopped"); var f = A.FirstOrDefault(); var l = List(Op("svc.list")); if (run) l = l.Where(s => s.Str("state") == "running").ToList(); if (stop) l = l.Where(s => s.Str("state") != "running").ToList(); if (f != null) l = l.Where(s => s.Str("name").Contains(f, StringComparison.OrdinalIgnoreCase) || s.Str("title", "").Contains(f, StringComparison.OrdinalIgnoreCase)).ToList(); l = l.OrderBy(s => s.Str("state") == "running" ? 0 : 1).ThenBy(s => s.Str("name"), StringComparer.OrdinalIgnoreCase).ToList(); string T(string s) => s switch { "running" => L.S("● 실행 중", "● running"), "stopped" => L.S("○ 멈춤", "○ stopped"), "failed" => L.S("✕ 실패", "✕ failed"), _ => s }; string S(string s) => s switch { "auto" => L.S("자동", "auto"), "delayed" => L.S("자동(늦게)", "auto (late)"), "manual" => L.S("수동", "manual"), "disabled" => L.S("안 함", "disabled"), _ => s }; return Out(l, () => Table(new[] { L.S("상태", "State"), L.S("이름", "Name"), L.S("시작", "Start"), L.S("설명", "Title") }, l.Select(s => new[] { T(s.Str("state")), s.Str("name"), S(s.Str("start", "")), s.Str("title") })));
    }
    static int Disks()
    {
        var v = List(Op("disk.volumes")); var p = List(Op("disk.physical")); return Out(new Obj("volumes", v, "disks", p), () => { Table(new[] { L.S("드라이브", "Drive"), L.S("이름", "Label"), L.S("전체", "Total"), L.S("남음", "Free"), L.S("사용", "Used"), L.S("형식", "FS") }, v.Where(x => x.Bool("ready")).Select(x => new[] { x.Str("id"), x.Str("label"), U.Size(x.Num("total")), U.Size(x.Num("free")), $"{100 * (x.Num("total") - x.Num("free")) / Math.Max(1, x.Num("total")):0}%", x.Str("fs") }), "234"); Console.WriteLine(); Table(new[] { "#", L.S("디스크", "Disk"), L.S("연결", "Bus"), L.S("크기", "Size"), L.S("온도", "Temp"), L.S("건강", "Health"), L.S("쓴 시간", "Hours") }, p.Select(x => new[] { x["id"].ToString(), x.Str("model"), x.Str("bus"), U.Size(x.Num("size")), x.Has("temp") ? x["temp"] + "°C" : "-", x.Str("health") switch { "good" => L.S("좋음", "good"), "warn" => L.S("주의", "watch"), "bad" => L.S("나쁨", "bad"), _ => x.Bool("needAdmin") ? L.S("관리자 필요", "needs admin") : "-" }, x.Has("hours") ? x["hours"].ToString() : "-" }), "346"); });
    }
    static int Net_()
    {
        var sub = A.FirstOrDefault() ?? "if"; if (A.Count > 0) A.RemoveAt(0); switch (sub)
        {
            case "ports": case "conns": { var l = List(Op("net.conns")); if (sub == "ports") l = l.Where(x => x.Str("state") == "listen" || x.Str("proto").StartsWith("udp")).ToList(); return Out(l, () => Table(new[] { L.S("종류", "Proto"), L.S("이 PC", "Local"), L.S("상대", "Remote"), L.S("상태", "State"), "PID", L.S("프로그램", "Program") }, l.OrderBy(x => x.Int("lport")).Select(x => new[] { x.Str("proto"), x.Str("local") + ":" + x["lport"], x.Str("remote", "").Length > 0 ? x.Str("remote") + ":" + x["rport"] : "", x.Str("state"), x["pid"].ToString(), x.Str("name") }), "4")); }
            case "ping": { var r = (Obj)Op("net.ping", new Obj("host", Arg("host"))); return Out(r, () => Console.WriteLine($"{r.Str("ip")}  {string.Join(" ", ((List<object>)r["times"]).Select(x => x == null ? "×" : x + "ms"))}  " + L.S("평균 ", "avg ") + $"{r.Num("avg"):0.#} ms")); } case "trace": { var r = (Obj)Op("net.trace", new Obj("host", Arg("host"))); return Out(r, () => { foreach (var h in List(r["hops"])) Console.WriteLine($"{h["hop"],3}  {h.Str("ip") ?? "*",-40} {(h["ms"] == null ? "" : h["ms"] + " ms")}"); }); } case "flush": Op("net.flush"); return Out(new Obj("ok", true), () => Console.WriteLine(L.S("DNS 기록을 비웠습니다.", "DNS cache cleared.")));
            case "if": { var l = List(Op("net.ifaces")); return Out(l, () => Table(new[] { "", L.S("이름", "Name"), L.S("주소", "Address"), L.S("속도", "Speed"), "MAC" }, l.Select(x => new[] { x.Bool("up") ? "●" : "○", x.Str("name"), string.Join(", ", ((IEnumerable)x["ips"]).Cast<object>().Take(2)), x.Long("speed") > 0 ? x.Long("speed") / 1000000 + " Mbps" : "", x.Str("mac") }))); }
        }
        throw new Fail("args", "net [if|ports|conns|ping|trace|flush]");
    }
    static int Power() { var act = A.FirstOrDefault(); if (act == null) { using var l = LocalPipe.Connect(); var s = l == null ? new Obj("act", null) : (Obj)l.Call("power.state", null); return Out(s, () => Console.WriteLine(s.Sub("quiet") is { } qt ? L.S($"{qt["act"]}: {qt["mins"]}분 동안 쓰지 않으면 합니다", $"{qt["act"]}: once it has not been used for {qt["mins"]} minutes") : s.Str("act") == null ? L.S("예약한 것이 없습니다.", "Nothing is scheduled.") : s.Str("act") + L.S($" · {s["left"]}초 남음", $" · {s["left"]}s left"))); } A.RemoveAt(0); if (act is "ready" or "quiet") return QuietCmd(act); if (act == "cancel") { using (var l = LocalPipe.Connect()) l?.Call("power.cancel", null); if (App.Win && !App.Demo) RackUp.Win.WPower.Abort(); return Out(new Obj("ok", true), () => Console.WriteLine(L.S("취소했습니다.", "Cancelled."))); } int sec = int.TryParse(Opt("--in", "30"), out var v) ? v : 30; if (!Ask(L.S($"{sec}초 뒤에 {act} 할까요?", $"{act} in {sec} seconds?"))) return 1; using (var l = LocalPipe.Connect()) { var a = new Obj("act", act, "secs", sec, "force", Flag("--force"), "confirm", true); var r = l != null ? l.Call("power.do", a) : Op("power.do", a); if (l == null && sec > 0 && act is not ("shutdown" or "restart")) Thread.Sleep(sec * 1000 + 1500); return Out(r, () => Console.WriteLine(L.S($"{sec}초 뒤에 합니다. 취소: rackup power cancel", $"In {sec} seconds. Cancel: rackup power cancel"))); } }
    static int Mem() { if (A.FirstOrDefault() is "auto" or "leaks" or "history" or "limit" or "skip" or "clean") return MemMore(Arg("")); var s = H.Col.SampleNow().Sub("mem"); if (Flag("--trim")) { var r = (Obj)Op("mem.trim"); return Out(r, () => Console.WriteLine(L.S("비운 메모리: ", "Freed: ") + U.Size(r.Num("freed")))); } if (Opt("--clean") is { } w) { var r = (Obj)Op("mem.clean", new Obj("what", w.Split(',').Select(x => (object)x).ToList())); return Out(r, () => Console.WriteLine(L.S("비운 메모리: ", "Freed: ") + U.Size(r.Num("freed")))); } return Out(s, () => { Console.WriteLine(L.S("전체      ", "Total     ") + U.Size(s.Num("total"))); Console.WriteLine(L.S("사용 중   ", "Used      ") + U.Size(s.Num("used")) + $" ({s.Num("pct"):0}%)"); Console.WriteLine(L.S("쓸 수 있음 ", "Available ") + U.Size(s.Num("avail"))); Console.WriteLine(L.S("캐시      ", "Cached    ") + U.Size(s.Num("cache"))); }); }
    /// <summary>메모리: 켜져 있는 RackUp 이 맡은 자동 정리 · 상한 · 기록</summary>
    static int MemMore(string sub)
    {
        if (sub == "clean") { var lv = Flag("--light") ? "light" : Flag("--all") ? "all" : Flag("--apps") ? "apps" : "standby"; Flag("--standby"); Unknown(); object r0; using (var l = LocalPipe.Connect(400)) r0 = l != null ? l.Call("mem.clean", new Obj("level", lv, "confirm", true)) : Op("mem.clean", new Obj("level", lv)); var r = (Obj)r0; return Out(r, () => Console.WriteLine(L.S("남은 메모리 ", "Free memory ") + U.Size(r.Num("before")) + " → " + U.Size(r.Num("after")))); }
        if (sub == "history") { var l = List(Pipe("mem.history", new Obj("max", int.TryParse(Opt("--n"), out var n) ? n : 20))); return Out(l, () => Table(new[] { L.S("언제", "When"), L.S("누가", "By"), L.S("무엇을", "What"), L.S("앞", "Before"), L.S("뒤", "After"), L.S("늘어남", "Gained") }, l.Select(x => new[] { When(x.Long("t")), x.Str("by"), string.Join(" ", x.Strs("done")), U.Size(x.Num("before")), U.Size(x.Num("after")), U.Size(x.Num("freed")) }))); }
        if (sub == "leaks") { var o = (Obj)Pipe("mem.leaks"); var l = List(o["items"]); return Out(o, () => { Console.WriteLine(L.S($"{o.Num("mins"):0.#}분 동안 지켜봄", $"watched for {o.Num("mins"):0.#} min")); Table(new[] { L.S("이름", "Name"), "PID", L.S("1분에", "Per minute"), L.S("지금", "Now"), L.S("확실한 정도", "Sure") }, l.Select(x => new[] { x.Str("name"), x["pid"].ToString(), x.Num("rate").ToString("0.0") + " MB", U.Size(x.Num("now")), x.Num("fit").ToString("P0") })); }); }
        var st = ((Obj)Pipe("mem.auto")); var set = st.Sub("set"); Obj Put(params object[] kv) => (Obj)Pipe("mem.set", new Obj(kv));
        if (sub == "auto") { if (A.Count > 0) { var p = Arg("preset"); if (p is not ("off" or "optimal" or "efficient" or "extreme" or "custom")) throw new Fail("args", "mem auto [off|optimal|efficient|extreme|custom]"); st = Put("preset", p); } return Out(st, () => { Console.WriteLine(L.S("자동 정리: ", "Automatic: ") + st.Sub("set").Str("preset") + (st.Str("why") is { Length: > 0 } w ? "  · " + w : "")); if (st.Sub("last") is { } x) Console.WriteLine(L.S("마지막: ", "Last: ") + When(x.Long("t")) + "  " + U.Size(x.Num("before")) + " → " + U.Size(x.Num("after"))); }); }
        var act = A.Count > 0 ? Arg("") : "list"; if (sub == "skip") { var l = set.Strs("skip"); if (act == "add") l = Put("skip", l.Append(Arg("exe")).ToList()).Sub("set").Strs("skip"); else if (act == "remove") { var e = RackUp.Win.WMem.Bare(Arg("exe")); l = Put("skip", l.Where(x => !RackUp.Win.WMem.Bare(x).Equals(e, StringComparison.OrdinalIgnoreCase)).ToList()).Sub("set").Strs("skip"); } else if (act != "list") throw new Fail("args", "mem skip [list|add EXE|remove EXE]"); return Out(l, () => { foreach (var x in l) Console.WriteLine(x); }); }
        var lim = List(set["limits"]); if (act == "add") { bool hard = Flag("--hard"), low = Flag("--low"); var e = Arg("exe"); int mb = low ? 0 : int.TryParse(Arg("MB"), out var m) ? m : throw new Fail("args", "MB"); lim = lim.Where(x => !RackUp.Win.WMem.Bare(x.Str("exe")).Equals(RackUp.Win.WMem.Bare(e), StringComparison.OrdinalIgnoreCase)).Append(new Obj("exe", e, "mode", hard ? "hard" : low ? "low" : "soft", "mb", mb)).ToList(); lim = List(Put("limits", lim).Sub("set")["limits"]); } else if (act == "remove") { var e = RackUp.Win.WMem.Bare(Arg("exe")); lim = List(Put("limits", lim.Where(x => !RackUp.Win.WMem.Bare(x.Str("exe")).Equals(e, StringComparison.OrdinalIgnoreCase)).ToList()).Sub("set")["limits"]); } else if (act != "list") throw new Fail("args", "mem limit [list|add EXE MB [--hard|--low]|remove EXE]"); return Out(lim, () => Table(new[] { L.S("프로그램", "Program"), L.S("종류", "Kind"), "MB" }, lim.Select(x => new[] { x.Str("exe"), x.Str("mode"), x["mb"].ToString() })));
    }
    static Obj Pick(string k, string name) { var l = List(((Obj)Pipe("auto.list"))[k]); return l.FirstOrDefault(x => x.Str("id") == name) ?? l.FirstOrDefault(x => x.Str("name").Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new Fail("gone", L.S("목록에 없습니다: ", "Not in the list: ") + name); }
    static void ShowSteps(IEnumerable<Obj> l) { foreach (var x in l) Console.WriteLine("  " + (x.Str("state") switch { "ok" => "✓", "same" => "=", "bad" => "×", "skip" => "-", _ => "·" }) + " " + x.Str("say") + (x.Str("note") is { } n ? "  (" + n + ")" : "")); }
    static int SceneCmd()
    {
        var sub = A.Count > 0 ? Arg("") : "list"; if (sub == "list") { var l = List(((Obj)Pipe("auto.list"))["scenes"]); return Out(l, () => { foreach (var x in l) { Console.WriteLine(x.Str("name")); ShowSteps(List(x["steps"])); } }); }
        if (sub is not ("run" or "undo")) throw new Fail("args", "scene [list|run NAME|undo NAME]"); var s = Pick("scenes", Arg("name")); if (List(s["steps"]).Any(x => x.Bool("danger")) && !Ask(L.S($"'{s.Str("name")}' 을(를) 할까요?", $"{(sub == "run" ? "Run" : "Undo")} '{s.Str("name")}'?"))) return 1; using var p = LocalPipe.Connect(1500); var r = ((Obj)p.Call("scene." + sub, new Obj("id", s["id"], "wait", true, "confirm", true), 660000)).Sub("last"); Out(r, () => ShowSteps(List(r["steps"]))); return r.Bool("ok") ? 0 : 1;
    }
    static int ProgCmd()
    {
        var sub = A.Count > 0 ? Arg("") : "list"; var pc = Opt("--pc"); bool all = Flag("--all"); object Do(string op, Obj a = null) { a ??= new(); a["confirm"] = true; if (pc == null) return Pipe("prog." + op, a); var p = List(Pipe("peer.list")).FirstOrDefault(x => x.Str("name").Equals(pc, StringComparison.OrdinalIgnoreCase) || x.Str("id") == pc) ?? throw new Fail("gone", L.S("목록에 없는 PC 입니다: ", "Not in the list: ") + pc); return Pipe("prog.far", new Obj("pc", p["id"], "do", op, "args", a)); }
        string Exe(string n) => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n : n + ".exe"; Obj Find(string n) { var l = List(((Obj)Do("list"))["apps"]); var hit = l.Where(x => x.Str("exe").Equals(n, StringComparison.OrdinalIgnoreCase) || x.Str("exe").Equals(Exe(n), StringComparison.OrdinalIgnoreCase) || x.Str("name").Equals(n, StringComparison.OrdinalIgnoreCase) || x.Str("id") == n).ToList(); return hit.Count == 1 ? hit[0] : throw new Fail(hit.Count == 0 ? "gone" : "args", hit.Count == 0 ? L.S("그런 프로그램이 없습니다: ", "No such program: ") + n : L.S("같은 이름이 여럿입니다. id 로 고르세요: ", "Several match, use the id: ") + string.Join(", ", hit.Select(x => x.Str("id")))); }
        int Did(object r) => Out(r, () => { var o = (Obj)r; Console.WriteLine(L.S($"프로세스 {o.Int("done")}개에 했습니다", $"Done for {o.Int("done")} processes") + (o.Str("why") is { } w ? " · " + w : "") + (o.Str("undo") is { } u ? L.S("  되돌리기: rackup prog undo ", "  undo: rackup prog undo ") + u : "")); }); int Num(string s) => int.TryParse(s.TrimEnd('%'), out var n) ? n : throw new Fail("args", s);
        switch (sub)
        {
            case "list": { if (!App.Demo) { Do("list"); Thread.Sleep(1100); } var o = (Obj)Do("list"); var f = A.FirstOrDefault(); var l = List(o["apps"]).Where(x => (all || x.Str("kind") != "win") && (f == null || x.Str("exe").Contains(f, StringComparison.OrdinalIgnoreCase) || x.Str("name").Contains(f, StringComparison.OrdinalIgnoreCase))).OrderByDescending(x => x.Num("cpu")).ThenByDescending(x => x.Num("mem")).ToList(); return Out(l, () => Table(new[] { L.S("프로그램", "Program"), L.S("파일", "File"), L.S("개수", "Count"), "CPU", L.S("메모리", "Memory"), L.S("연결", "Connections"), "" }, l.Select(x => new[] { x.Str("name"), x.Str("exe"), x["n"].ToString(), x.Num("cpu").ToString("0.0") + "%", U.Size(x.Num("mem")), x.Int("conns") > 0 ? x["conns"].ToString() : "", (x.Int("paused") > 0 ? L.S("멈춤 ", "paused ") : "") + (x.Int("limit") > 0 ? "≤" + x["limit"] + "% " : "") + (x.Has("rule") ? L.S("늘", "always") : "") }), "2345")); }
            case "end": case "close": { var x = Find(Arg("NAME")); if (!Ask(sub == "end" ? L.S($"{x.Str("name")} ({x["n"]}개)을 끝낼까요? 저장하지 않은 것은 사라집니다.", $"End {x.Str("name")} ({x["n"]} processes)? Unsaved work is lost.") : L.S($"{x.Str("name")} 을 닫을까요?", $"Close {x.Str("name")}?"))) return 1; return Did(Do("act", new Obj("id", x["id"], "act", sub))); }
            case "suspend": case "resume": return Did(Do("act", new Obj("id", Find(Arg("NAME"))["id"], "act", sub)));
            case "eco": { var x = Find(Arg("NAME")); return Did(Do("act", new Obj("id", x["id"], "act", A.FirstOrDefault() == "off" ? "eco.off" : "eco.on"))); } case "priority": { var x = Find(Arg("NAME")); return Did(Do("act", new Obj("id", x["id"], "act", "priority", "level", Arg("idle|below|normal|above|high")))); }
            case "cpu": { var x = Find(Arg("NAME")); return Did(Do("act", new Obj("id", x["id"], "act", "cpu", "pct", Num(Arg("PERCENT"))))); } case "mem": { var x = Find(Arg("NAME")); return Did(Do("act", new Obj("id", x["id"], "act", "mem", "mb", Num(Arg("MB"))))); } case "cores": { var x = Find(Arg("NAME")); return Did(Do("act", new Obj("id", x["id"], "act", "cores", "mask", Arg("HEX")))); }
            case "undo": { var id = A.FirstOrDefault() ?? List(((Obj)Do("list"))["undo"]).FirstOrDefault()?.Str("id") ?? throw new Fail("gone", L.S("되돌릴 것이 없습니다.", "Nothing to undo.")); var r = (Obj)Do("undo", new Obj("id", id)); return Out(r, () => Console.WriteLine(L.S("되돌렸습니다: ", "Undone: ") + r.Str("text"))); }
            case "always": { if (A.Count == 0) { var l = List(((Obj)Do("list"))["rules"]); return Out(l, () => Table(new[] { L.S("파일", "File"), L.S("늘", "Always") }, l.Select(x => new[] { x.Str("exe"), string.Join(" ", x.Where(k => k.Key is not ("exe" or "last")).Select(k => k.Key + "=" + k.Value)) }))); } var a = new Obj("exe", Exe(Arg("NAME"))); if (Flag("--clear")) a["clear"] = true; if (Flag("--eco")) a["eco"] = true; if (Opt("--priority") is { } p) a["priority"] = p; if (Opt("--cpu") is { } c) a["cpu"] = Num(c); if (Opt("--cores") is { } k) a["cores"] = k; if (Flag("--block")) { if (!Ask(L.S($"{a.Str("exe")} 이(가) 켜질 때마다 바로 끝낼까요?", $"End {a.Str("exe")} whenever it starts?"))) return 1; a["block"] = true; } return Out(Do("set", a), () => Console.WriteLine(L.S("저장했습니다", "Saved"))); }
            case "watch": { if (A.Count == 0) { var l = List(((Obj)Do("list"))["watch"]); return Out(l, () => Table(new[] { L.S("파일", "File"), L.S("상태", "State") }, l.Select(x => new[] { x.Str("exe"), x.Bool("run") ? L.S("켜져 있음", "running") : L.S("꺼짐", "not running") }))); } var a = new Obj("exe", Exe(Arg("NAME")), "down", true, "up", Flag("--up"), "cpu", Num(Opt("--cpu", "0")), "mem", Num(Opt("--mem", "0")), "mins", Num(Opt("--mins", "5"))); if (Flag("--off")) a["off"] = true; return Out(Do("watch", a), () => Console.WriteLine(L.S("저장했습니다", "Saved"))); }
            case "usage": { var o = (Obj)Do("usage", new Obj("days", Num(Opt("--days", "7")))); return Out(o, () => { if (!o.Bool("on")) Console.WriteLine(L.S("지금은 적지 않습니다. RackUp 의 프로세스 › 쓴 양에서 켭니다.", "Not recording. Turn it on under Processes › Use.")); Table(new[] { L.S("프로그램", "Program"), L.S("CPU 시간", "CPU time"), L.S("켜 둔 시간", "Running"), L.S("디스크", "Disk") }, List(o["items"]).Select(x => new[] { x.Str("name"), U.Dur((long)x.Num("cpu")), U.Dur((long)(x.Num("mins") * 60)), U.Size(x.Num("io")) }), "123"); }); }
        }
        throw new Fail("args", "prog list|end|close|suspend|resume|eco|priority|cpu|mem|cores|undo|always|watch|usage");
    }
    static int RuleCmd()
    {
        var sub = A.Count > 0 ? Arg("") : "list"; if (sub == "list") { var l = List(((Obj)Pipe("auto.list"))["rules"]); return Out(l, () => { foreach (var x in l) { Console.WriteLine((x.Bool("on") ? "● " : "○ ") + x.Str("name") + "  · " + x.Str("say")); ShowSteps(List(x["steps"])); } }); }
        if (sub == "log") { var l = List(Pipe("auto.log", new Obj("max", int.TryParse(Opt("--n"), out var n) ? n : 20))); return Out(l, () => { foreach (var x in l) { Console.WriteLine($"{When(x.Long("t"))}  {x.Str("name")}  · {x.Str("why")}"); ShowSteps(List(x["steps"])); } }); }
        if (sub is not ("on" or "off" or "test")) throw new Fail("args", "rule [list|on NAME|off NAME|test NAME|log]"); var r = Pick("rules", Arg("name")); if (sub == "test") { if (!Ask(L.S($"'{r.Str("name")}' 을(를) 지금 한 번 할까요?", $"Run '{r.Str("name")}' once now?"))) return 1; Pipe("rule.test", new Obj("id", r["id"], "wait", true)); var x = List(Pipe("auto.log")).First(y => y.Str("id") == r.Str("id")); Out(x, () => ShowSteps(List(x["steps"]))); return x.Bool("ok") ? 0 : 1; } var o = Pipe("rule.on", new Obj("id", r["id"], "on", sub == "on")); return Out(o, () => Console.WriteLine(L.S("바꿨습니다.", "Changed.")));
    }
    static int PowerEvents()
    {
        int days = int.TryParse(Opt("--days"), out var d) ? Math.Clamp(d, 1, 366) : 30; var from = Opt("--from"); Unknown(); Obj o;
        // --from: 다른 곳에서 가져온 기록 파일로 시간표만 만들어 봄
        if (from != null) { var j = Json.ParseObj(File.ReadAllText(from)); var l = PowerLog.Build(j.List("events")?.OfType<Obj>().ToList() ?? new(), j.List("spans")?.OfType<Obj>().ToList() ?? new()); o = PowerLog.View(l, l.LastOrDefault(x => x.Str("kind") == "on")?.Long("t") ?? 0, j.Long("now", U.Now), "file", days, true, null); }
        else { using var l = LocalPipe.Connect(); if (l != null) o = (Obj)l.Call("power.log", new Obj("days", days)); else { var h = H; h.PLog = new PowerLog(h); h.PLog.Refresh(); o = h.PLog.State(days, true); } }
        return Out(o, () => { Console.WriteLine(L.S("켜진 때    ", "On since   ") + When(o.Long("boot")) + "  (" + U.Dur(o.Long("now") - o.Long("boot")) + ")"); if (o["up"] != null) Console.WriteLine(L.S("켜져 있던 비율  7일 ", "Time on   7 days ") + o["up"] + "%" + L.S(" · 30일 ", " · 30 days ") + o["up30"] + "%"); Console.WriteLine(); foreach (var e in List(o["entries"])) Console.WriteLine($"{When(e.Long("t"))}  {(e.Str("kind") == "lost" ? "!!" : e.Str("kind") is "on" or "wake" ? "● " : "○ ")} {PowerLog.Text(e)}"); if (o.Str("source") == "beat") Console.WriteLine(L.S("\n시스템 기록을 읽지 못해 RackUp 이 켜져 있던 때만으로 만들었습니다.", "\nThe system log could not be read. This is based only on when RackUp was running.")); });
    }
    static int PeersCmd()
    {
        var sub = A.FirstOrDefault(); if (sub != null) A.RemoveAt(0); string St(Obj x) => (x.Str("state") switch { "on" => L.S("켜짐", "on"), "off" => x.Bool("sure") ? L.S("꺼짐", "off") : L.S("응답 없음 (꺼짐 또는 네트워크 끊김)", "no answer (off or network down)"), "sleep" => L.S("절전", "asleep"), "restarting" => L.S("다시 시작 중", "restarting"), "stopping" => L.S("끄는 중", "shutting down"), "app" => L.S("PC 는 켜져 있고 RackUp 만 꺼짐", "PC on, RackUp not running"), "nonet" => L.S("이 PC 의 네트워크가 끊김", "this PC is offline"), "cert" => L.S("인증서가 바뀜", "certificate changed"), _ => "?" });
        Obj Find(string n) => List(Pipe("peer.list")).FirstOrDefault(x => x.Str("id") == n || x.Str("name").Equals(n, StringComparison.OrdinalIgnoreCase)) ?? throw new Fail("gone", L.S("목록에 없는 PC 입니다: ", "Not in the list: ") + n);
        switch (sub)
        {
            case null: case "list": { var l = List(Pipe("peer.list")); return Out(l, () => Table(new[] { L.S("이름", "Name"), L.S("상태", "State"), L.S("언제부터", "Since"), L.S("주소", "Address"), "MAC", L.S("묶음", "Group") }, l.Select(x => new[] { x.Str("name"), St(x), When(x.Long("since")), x.Str("addr"), x.Str("mac"), x.Str("group") }))); }
            case "add": { var k = (Obj)Pipe("peer.look", new Obj("text", Arg("address"))); if (!k.Bool("sure")) { Console.Error.WriteLine($"{k.Str("name")}  {k.Str("addr")}\n{L.S("지문: ", "Fingerprint: ")}{k.Str("fp")}"); if (!Ask(L.S("그 PC 의 RackUp 에 보이는 지문과 같습니까?", "Does it match the fingerprint shown in RackUp on that PC?"))) return 1; } k["name"] = Opt("--name") ?? k.Str("name"); if (Opt("--mac") is { } m) k["mac"] = m; if (Opt("--group") is { } g) k["group"] = g; var r = (Obj)Pipe("peer.set", k); return Out(r, () => Console.WriteLine(L.S("추가했습니다: ", "Added: ") + r.Str("name"))); }
            case "remove": { var x = Find(Arg("name")); if (!Ask(L.S($"'{x.Str("name")}' 을(를) 목록에서 지울까요?", $"Remove '{x.Str("name")}'?"))) return 1; var r = Pipe("peer.del", new Obj("id", x["id"])); return Out(r, () => Console.WriteLine(L.S("지웠습니다.", "Removed."))); }
            case "wake": { var r = Pipe("peer.wake", new Obj("id", Find(Arg("name"))["id"])); return Out(r, () => Console.WriteLine(L.S("깨우기 신호를 보냈습니다.", "Wake signal sent."))); }
        }
        throw new Fail("args", "peers [list|add address|remove name|wake name]");
    }
    /// <summary>다른 Now 앱: 켜져 있는 RackUp 이 있으면 거기에 묻고, 없으면 이 프로세스가 직접 봄</summary>
    static int NowCmd()
    {
        object Ask(string n, Obj a) { a["confirm"] = true; using var l = LocalPipe.Connect(400); return l != null ? l.Call(n, a, 900000) : Ops.Invoke(new Ctx { H = H, Local = true }, n, a); } string Mark(Obj x) => x.Bool("run") ? "●" : "○"; string Id(string s) => NowSpec.All.Values.FirstOrDefault(x => x.Str("id").Equals(s, StringComparison.OrdinalIgnoreCase) || x.Str("name").Replace(" ", "").Equals(s.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))?.Str("id") ?? throw new Fail("args", L.S("모르는 앱입니다: ", "Unknown app: ") + s);
        // 새 버전 확인 · 설치는 오래 걸리는 일: 끝날 때까지 이어서 봄. 직접 볼 때는 이 프로세스 안의 일
        Obj Job(string n, Obj a) { using var l = LocalPipe.Connect(400); Obj C(string op, Obj q) { q["confirm"] = true; return (Obj)(l != null ? l.Call(op, q) : Ops.Invoke(new Ctx { H = H, Local = true }, op, q)); } var j = C(n, a); if (j.Sub("job") is { } k) j = k; if (!j.Has("done")) return j; var id = j.Str("id"); while (!j.Bool("done")) { Thread.Sleep(400); j = C("job.get", new Obj("id", id)); } if (j.Str("error") is { } er) throw new Fail("app", er); if (n == "now.check") C("now.checked", new Obj("job", id)); return j.Sub("result") ?? new Obj("ok", true); }
        var sub = A.FirstOrDefault() ?? "list"; if (A.Count > 0) A.RemoveAt(0); switch (sub)
        {
            case "list": { var o = (Obj)Ask("now.list", new Obj("wait", true)); return Out(o, () => { if (o.Str("why") is { } w) Console.WriteLine(w); Table(new[] { "", L.S("앱", "App"), L.S("버전", "Version"), "CPU", L.S("메모리", "Memory"), L.S("상태", "State") }, List(o["apps"]).Select(x => new[] { Mark(x), x.Str("name"), x.Str("ver"), x.Bool("run") ? x.Num("cpu").ToString("0.0") + "%" : "", x.Bool("run") ? U.Size(x.Num("mem")) : "", x.Str("bad") ?? x.Str("line") ?? "" }), "34"); }); }
            case "show": { var id = Id(Arg("app")); var o = (Obj)Ask("now.list", new Obj("wait", true)); var x = List(o["apps"]).FirstOrDefault(y => y.Str("id") == id) ?? throw new Fail("gone", L.S("이 PC 에 설치되어 있지 않습니다.", "Not installed on this PC.")); return Out(x, () => { Console.WriteLine($"{Mark(x)} {x.Str("name")} {x.Str("ver")}   {x.Str("line")}"); foreach (var f in List(x["fields"])) Console.WriteLine($"  {f.Str("label")}: {f.Str("text")}"); if (x.Str("bad") is { } b) Console.WriteLine("  ! " + b); Console.WriteLine(L.S("  할 수 있는 일: ", "  Actions: ") + string.Join(", ", List(x["acts"]).Select(q => $"{q.Str("id")} ({q.Str("label")})").Prepend("start, quit, restart, auto.on, auto.off"))); }); }
            case "do": case "start": case "quit": case "restart": case "open": { var id = Id(Arg("app")); var act = sub == "do" ? Arg("action") : sub; Unknown(); if ((act is "quit" or "restart" || List(((Obj)Ask("now.list", new Obj("wait", true)))["apps"]).FirstOrDefault(y => y.Str("id") == id) is { } x && List(x["acts"]).Any(q => q.Str("id") == act && q.Bool("danger"))) && !Ask2(id, act)) return 1; var r = Job("now.act", new Obj("id", id, "act", act)); return Out(r, () => Console.WriteLine(r.Str("text") ?? r.Str("note") ?? L.S("했습니다.", "Done."))); }
            case "check": { var r = Job("now.check", new()); return Out(r, () => { var l = List(r["apps"]).Where(x => x.Bool("update")).ToList(); if (l.Count == 0) Console.WriteLine(L.S("모두 최신입니다.", "Everything is up to date.")); else Table(new[] { L.S("앱", "App"), L.S("지금", "Now"), L.S("새 버전", "New") }, l.Select(x => new[] { x.Str("id"), x.Str("ver"), x.Str("latest") })); }); }
            case "update": { var id = Id(Arg("app")); if (!Ask2(id, "update")) return 1; var r = Job("now.update", new Obj("id", id)); return Out(r, () => Console.WriteLine(r.Str("text") ?? L.S("했습니다.", "Done."))); }
            case "log": { var r = (Obj)Ask("now.log", new Obj("id", Id(Arg("app")))); return Out(r, () => { foreach (var x in r.Strs("lines")) Console.WriteLine(x); }); }
            case "events": { var l = List(Ask("now.events", new Obj("days", int.TryParse(Opt("--days"), out var d) ? d : 14))); return Out(l, () => { foreach (var e in l) Console.WriteLine($"{When(e.Long("t"))}  {e.Str("name")}  {e.Str("text")}"); }); }
        }
        throw new Fail("args", "now [list|show APP|start|quit|restart APP|do APP ACTION|check|update APP|log APP|events]"); bool Ask2(string id, string act) => Program_Ask(L.S($"{id}: {act} 할까요?", $"{id}: {act}?"));
    }
    static bool Program_Ask(string q) => Ask(q);
    static int Events() { if (A.FirstOrDefault() == "power") { A.RemoveAt(0); return PowerEvents(); } var ch = Opt("--log", App.Win ? "System" : "all"); int lv = Opt("--level") switch { "critical" => 1, "error" => 2, "warning" => 3, "info" => 4, _ => 0 }; var l = List(Op("evt.read", new Obj("channel", ch, "level", lv, "hours", int.TryParse(Opt("--hours"), out var h) ? h : 24, "max", int.TryParse(Opt("--max"), out var m) ? m : 30))); return Out(l, () => { foreach (var e in l) Console.WriteLine($"{When(e.Long("t"))}  {e.Int("level") switch { 1 => "!!", 2 => "✕ ", 3 => "▲ ", _ => "· " }} {e.Str("source")} {(e.Int("id") > 0 ? e["id"] : "")}  {U.Clean(e.Str("msg"), 160)}"); }); }

    static int HostCmd()
    {
        var sub = A.Count > 0 && !A[0].StartsWith("-") ? A[0] : null; if (sub != null) A.RemoveAt(0);
        if (sub == null) return RunHost(); if (sub == "stop") { Pipe("quit"); return Out(new Obj("ok", true), () => Console.WriteLine(L.S("껐습니다.", "Stopped."))); }
        if (sub == "status") { var s = (Obj)Pipe("host.state"); return Out(s, () => { var c = s.Sub("config"); Console.WriteLine($"RackUp {s.Str("version")} · {s.Str("name")}" + (s.Bool("service") ? L.S(" · 서비스", " · service") : "")); var w = s.Sub("web"); Console.WriteLine(w.Bool("on") ? L.S("웹 페이지: 켜짐", "Web page: on") : L.S("웹 페이지: ", "Web page: ") + w.Str("error")); foreach (var u in (IEnumerable)s["urls"]) Console.WriteLine("  " + u); Console.WriteLine(L.S("지문: ", "Fingerprint: ") + w.Str("fp")); if (c != null) { Console.WriteLine(L.S("다른 기기 접속: ", "Other devices: ") + (c.Bool("remote") ? L.S("받음", "allowed") : L.S("받지 않음 (이 PC 만)", "not allowed (this PC only)"))); if (c.Bool("wan")) Console.WriteLine(L.S("인터넷에 열려 있습니다", "Open to the internet") + (c.Bool("upnp") ? " (UPnP)" : "")); if (((List<object>)c["openNets"]).Count > 0) Console.WriteLine(L.S("인증 없는 접속이 켜져 있습니다: ", "Open access without sign-in: ") + string.Join(", ", (List<object>)c["openNets"])); } Console.WriteLine(L.S("연결된 세션: ", "Sessions: ") + s["sessions"]); }); }
        if (sub == "set") { var o = new Obj(); foreach (var kv in A) { int i = kv.IndexOf('='); if (i <= 0) throw new Fail("args", "key=value"); var k = kv[..i]; var v = kv[(i + 1)..]; o[k] = v is "on" or "true" ? true : v is "off" or "false" ? false : long.TryParse(v, out var n) ? n : k is "openNets" or "extraHosts" or "openCidrs" or "vpnRanges" or "protect" ? v.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => (object)x).ToList() : v; } if ((o.Bool("upnp") || o.Bool("wan")) && !Ask(L.S("인터넷 어디서나 이 PC 의 로그인 화면에 닿을 수 있게 됩니다. 켤까요?", "Anyone on the internet will be able to reach this PC's sign-in page. Turn on?"))) return 1; if (o.List("openNets")?.Count > 0 && !Ask(L.S("고른 네트워크의 누구나 인증 없이 이 PC 를 볼 수 있게 됩니다. 켤까요?", "Anyone on the chosen networks can open this PC without signing in. Turn on?"))) return 1; o["sure"] = _yes; Pipe("host.set", o); return Out(new Obj("ok", true), () => Console.WriteLine(L.S("바꿨습니다.", "Changed."))); }
        throw new Fail("args", "host [status|set key=value …|stop]");
    }
    static int RunHost()
    {
        if (Flag("--service")) { if (!App.Win) throw new Fail("args", "host --background"); App.AsService = true; } Flag("--background"); if (!App.Win && !App.Demo && RackUp.Win.N.IsAdmin) throw new Fail("unsupported", L.S("네트워크를 받는 호스트는 root 로 켜지 않습니다. sudo 없이 실행하세요.", "The host answers the network, so it is not run as root. Run it without sudo.")); Log.Echo = Flag("--verbose"); int parent = int.TryParse(Opt("--parent"), out var pp) ? pp : 0; if (int.TryParse(Opt("--port"), out var port)) Environment.SetEnvironmentVariable("RACKUP_PORT", port.ToString()); Unknown();
        using (var l = LocalPipe.Connect(300)) if (l != null) { Console.Error.WriteLine(L.S("이미 켜져 있습니다.", "Already running.")); return 3; } var h = Host.Full(); if (port > 0) { h.Cfg.Port = port; h.Cfg.WanPort = port + 1; } h.Start(); using var cts = new CancellationTokenSource(); Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); }; using var term = !App.Win ? System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, c => { c.Cancel = true; cts.Cancel(); }) : null;
        // 리눅스: 켠 창이 쥐고 있는 입력 통로가 닫히면 끝남 (다른 프로세스가 끝나길 기다리면 1초에 여러 번 깨어남)
        if (parent > 0 && !App.Win) new Thread(() => { try { using var i = Console.OpenStandardInput(); while (i.ReadByte() >= 0) { } } catch { } cts.Cancel(); }) { IsBackground = true, Name = "parent" }.Start(); else if (parent > 0) try { var p = System.Diagnostics.Process.GetProcessById(parent); p.EnableRaisingEvents = true; p.Exited += (_, _) => cts.Cancel(); if (p.HasExited) cts.Cancel(); } catch { cts.Cancel(); }
        Console.WriteLine($"RackUp {App.Version}  https://127.0.0.1:{h.Cfg.Port}/" + (h.Web.Error.Length == 0 ? "" : "  ! " + h.Web.Error)); h.Wait(cts.Token); h.Stop(); return 0;
    }
    static int PinCmd() { var a = new Obj("role", Opt("--role", "admin"), "trust", Opt("--for", "always") switch { "once" => "once", "always" => "always", var x => "multi" }, "term", Flag("--terminal"), "apps", Flag("--apps"), "auto", Flag("--auto"), "files", !Flag("--no-files"), "minutes", int.TryParse(Opt("--minutes"), out var m) ? m : 0); if (int.TryParse(Opt("--uses"), out var u)) { a["trust"] = "multi"; a["uses"] = u; } if (int.TryParse(Opt("--days"), out var d)) { a["trust"] = "multi"; a["days"] = d; } Unknown(); var o = (Obj)Pipe("pin.new", a); return Out(o, () => { Console.WriteLine($"PIN  {o.Str("pin")[..3]} {o.Str("pin")[3..]}   ({L.S($"{When(o.Long("until"))[11..]} 까지 · 한 번", $"until {When(o.Long("until"))[11..]}, once")})"); foreach (var x in (IEnumerable)o["urls"]) Console.WriteLine("  " + x); Console.WriteLine(L.S("지문 ", "Fingerprint ") + o.Str("fp")); if (Term.Ansi()) { var q = Qr.Make(o.Str("link")); if (q != null) Console.WriteLine(Qr.Text(q)); } }); }
    static int Devices() { var sub = A.FirstOrDefault(); if (sub == "remove") { A.RemoveAt(0); var r = Pipe("dev.del", new Obj("id", Arg("id"))); return Out(r, () => Console.WriteLine(L.S("지웠습니다.", "Removed."))); } var o = (Obj)Pipe("dev.list"); return Out(o, () => { Table(new[] { "ID", L.S("이름", "Name"), L.S("권한", "Role"), L.S("기간", "Trust"), L.S("마지막", "Last seen"), "IP" }, List(o["devices"]).Select(x => new[] { x.Str("id"), x.Str("name"), Ops.RoleName(Roles.Parse(x.Str("role"))), x.Str("trust") == "always" ? L.S("계속", "always") : x.Int("left") >= 0 ? L.S($"{x["left"]}번 남음", $"{x["left"]} left") : L.S($"{When(x.Long("until"))[..10]} 까지", $"until {When(x.Long("until"))[..10]}"), When(x.Long("lastSeen")), x.Str("lastIp") })); Console.WriteLine(); Console.WriteLine(L.S("지금 연결", "Connected now") + ": " + (List(o["sessions"]) is { Count: > 0 } s ? string.Join(", ", s.Select(x => $"{x.Str("name")} ({x.Str("net")} · {x.Str("ip")})")) : "-")); }); }
    static int ServiceCmd()
    {
        var sub = A.FirstOrDefault() ?? "status"; if (App.Win) { if (sub == "status") { bool on = !App.Demo && RackUp.Win.WService.Installed(); return Out(new Obj("installed", on, "version", RackUp.Win.WService.InstalledVersion()), () => Console.WriteLine(on ? L.S("서비스 켜짐 (로그인 전에도 연결됨)", "Service on (reachable before sign-in)") : L.S("서비스 꺼짐", "Service off"))); } if (!RackUp.Win.N.IsAdmin) throw new NeedAdmin(); if (sub == "on") { var c = Config.Load(); RackUp.Win.WService.Install(Json.Write(c.ToObj()), HostOps.Secrets(c), PipeNet.UserSid); } else if (sub == "off") RackUp.Win.WService.Uninstall(Flag("--data")); else throw new Fail("args", "service [on|off|status]"); return Out(new Obj("ok", true), () => Console.WriteLine(L.S("했습니다.", "Done."))); }
        if (sub == "status") { bool on = RackUp.Lin.LService.On, ling = RackUp.Lin.LService.Linger; return Out(new Obj("installed", on, "linger", ling), () => { Console.WriteLine(on ? L.S("늘 켜 두기: 켜짐 (내 systemd 사용자 서비스)", "Kept running: on (my systemd user service)") : L.S("늘 켜 두기: 꺼짐", "Kept running: off")); if (on && !ling) Console.WriteLine(L.S("로그인한 동안만 돕니다. 로그인 전에도 켜 두려면 직접 실행하세요: loginctl enable-linger", "It runs while you are signed in. To run before sign-in too, run this yourself: loginctl enable-linger")); }); } if (sub is not ("on" or "off")) throw new Fail("args", "service [on|off|status]");
        int r = RackUp.Lin.LService.Set(sub == "on"); if (r == 0) Console.WriteLine(sub == "on" ? L.S("켰습니다. 다른 기기에 넣을 PIN 은 'rackup pin' 으로 만드세요.", "On. Make a PIN for another device with: rackup pin") : L.S("껐습니다.", "Off.")); return r;
    }
    /// <summary>제거할 때 설치 프로그램이 부름: UPnP 닫기 · 서비스 지우기 · 방화벽 규칙 지우기</summary>
    static int Unregister() { try { using var l = LocalPipe.Connect(); l?.Call("quit", null, 5000); } catch { } if (App.Win) { try { if (!RackUp.Win.N.IsAdmin && (RackUp.Win.WService.Installed() || RackUp.Win.WNet.FwSelfAny())) return 5; if (RackUp.Win.N.IsAdmin) { if (RackUp.Win.WService.Installed()) RackUp.Win.WService.Uninstall(true); RackUp.Win.WNet.FwSelf(App.Exe, false, []); } } catch (Exception ex) { Log.Write("unregister: " + ex.Message); } } return 0; }

    static int Help()
    {
        Console.WriteLine(L.S("""
            RackUp — 이 PC 를 보고 관리합니다

              rackup                      시스템 정보 (--hide-name 이름 숨김, --no-logo)
              rackup top                  전체 화면 상태 · 프로세스 (--theme 이름 또는 NOWP1.… 코드, --themes 목록)

              rackup ps [찾기]            프로세스 (--sort cpu|mem|io|pid|name, --top N, --all)
              rackup kill PID|이름        끝내기 (--tree 딸린 것도)
              rackup services [찾기]      서비스 (--running, --stopped)
              rackup services start|stop|restart|auto|manual|disable 이름
              rackup disks                드라이브와 디스크 건강
              rackup net [if|ports|conns|ping 주소|trace 주소|flush]
              rackup mem [clean [--light|--standby|--all|--apps]]   메모리 상태 · 비우기
              rackup mem auto [off|optimal|efficient|extreme] · leaks · history · limit · skip   자동 정리와 앱마다의 상한
              rackup scene [run 이름|undo 이름] · rule [on|off|test 이름|log]   장면과 규칙
              rackup power shutdown|restart|sleep|hibernate|lock|signout [--in 초] · power cancel
              rackup power ready          지금 꺼도 되는지 (누가 쓰고 있는지)
              rackup power quiet shutdown|restart|sleep|hibernate [--mins 10] [--hours 12]   쓰지 않게 되면 하기
              rackup moment [때] [--mins 15]   눈에 띄는 때 · 그때 있었던 일 (14:30, "2027-01-02 14:30", -3h)
              rackup note 글 [--at 때]     메모 남기기
              rackup doors [--all|ok]     열린 문: 어느 프로그램에 누가 닿을 수 있는지
              rackup spots [add 주소|remove 이름]   지켜볼 곳 (https://… · 주소:포트 · 주소)
              rackup alerts pause 30m|2h|off   알림 잠시 멈추기
              rackup apps · updates · tasks · startup · events · wake MAC
              rackup events power [--days N]   켜짐 · 꺼짐 · 다시 시작 · 절전 · 갑자기 꺼짐의 기록
              rackup today [N]            오늘(또는 N일 전)의 PC 를 몇 줄로
              rackup fix [do 번호|undo 번호]   바로 고칠 수 있는 것 · 고치기 · 되돌리기
              rackup snap [take 이름|diff [이름]]   지금 모습 찍어 두기 · 지금과 견주기
              rackup promise              약속이 지켜지고 있는지
              rackup peers [add 주소|remove 이름|wake 이름]   다른 PC 가 켜져 있는지 보고 깨우기

              rackup now [show 앱]        다른 Now 앱의 상태 (start · quit · restart 앱, do 앱 할일, check, update 앱, log 앱, events)

              rackup host                 호스트 켜기 (앱이 켜져 있으면 필요 없음)
              rackup host status | set 이름=값 | stop
              rackup pin                  다른 기기에 넣을 PIN 만들기 (--role view|operate|admin, --for once|always, --uses N, --days N)
              rackup devices [remove ID]  기억한 기기
              rackup kick [--forget] [--close]   모두 끊기
              rackup open                 이 PC 의 브라우저로 여는 주소
              rackup connect 코드         연결 코드로 다른 PC 에 닿기
              rackup service on|off       로그인 전에도 연결되게 (관리자)

              공통: --json  --yes  --lang ko|en  --demo
            """, """
            RackUp — see and manage this computer

              rackup                      system info (--hide-name, --no-logo)
              rackup top                  full-screen monitor (--theme NAME or a NOWP1.… code, --themes)

              rackup ps [find]            processes (--sort cpu|mem|io|pid|name, --top N, --all)
              rackup kill PID|name        end a process (--tree)
              rackup services [find]      services (--running, --stopped)
              rackup services start|stop|restart|auto|manual|disable NAME
              rackup disks                drives and disk health
              rackup net [if|ports|conns|ping HOST|trace HOST|flush]
              rackup mem [clean [--light|--standby|--all|--apps]]   memory state, free memory
              rackup mem auto [off|optimal|efficient|extreme] · leaks · history · limit · skip   automatic clean-up and limits
              rackup prog [list|end|close|suspend|resume|eco|priority|cpu|mem|cores NAME …|undo|always|watch|usage] [--pc NAME]   programs
              rackup scene [run NAME|undo NAME] · rule [on|off|test NAME|log]   scenes and rules
              rackup power shutdown|restart|sleep|hibernate|lock|signout [--in SEC] · power cancel
              rackup power ready          whether it is fine to turn off now (who is using it)
              rackup power quiet shutdown|restart|sleep|hibernate [--mins 10] [--hours 12]   do it once nobody uses the PC
              rackup moment [TIME] [--mins 15]   notable times, and what happened around one (14:30, "2027-01-02 14:30", -3h)
              rackup note TEXT [--at TIME]   leave a note
              rackup doors [--all|ok]     open doors: which programs can be reached, and by whom
              rackup spots [add ADDRESS|remove NAME]   watched addresses (https://…, HOST:PORT, HOST)
              rackup alerts pause 30m|2h|off   pause alerts
              rackup apps · updates · tasks · startup · events · wake MAC
              rackup events power [--days N]   on, off, restart, sleep and unexpected loss history
              rackup today [N]            today (or N days ago) in a few lines
              rackup fix [do NUMBER|undo NUMBER]   what can be fixed at once, fix it, undo it
              rackup snap [take NAME|diff [NAME]]   take a snapshot, compare with now
              rackup promise              whether your promises are kept
              rackup peers [add ADDRESS|remove NAME|wake NAME]   see whether other PCs are on, and wake them

              rackup now [show APP]       state of the other Now apps (start, quit, restart APP, do APP ACTION, check, update APP, log APP, events)

              rackup host                 run the host (not needed while the app is open)
              rackup host status | set KEY=VALUE | stop
              rackup pin                  make a PIN for another device (--role view|operate|admin, --for once|always, --uses N, --days N)
              rackup devices [remove ID]  remembered devices
              rackup kick [--forget] [--close]   end every connection
              rackup open                 address for a browser on this PC
              rackup connect CODE         reach another PC by connection code
              rackup service on|off       reachable before sign-in (administrator)

              Common: --json  --yes  --lang ko|en  --demo
            """)); return 0;
    }
}
