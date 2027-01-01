// op 등록: 이름 · 모듈 · 필요한 역할 · 할 일. Windows 와 Linux 의 구현을 여기서 고름
using RackUp.Lin;
using RackUp.Win;

namespace RackUp;

public static partial class Ops
{
    static readonly bool W = App.Win;
    static object Ok => new Obj("ok", true);
    static Fail FwOnly => new("unsupported", L.S("리눅스에서는 방화벽을 보여 주기만 합니다. 터미널에서 직접 바꾸세요.", "On Linux the firewall is only shown. Change it yourself in a terminal."));

    static void Register()
    {
        const Role V = Role.View, O = Role.Operate, A = Role.Admin;
        // ── 한눈에 ──
        Add("sys.info", "system", V, (c, a) => { var o = W ? WHw.Info() : LSys.Info(); if (c.H?.Cfg.HideName == true && !c.Local) { o["host"] = c.H.Cfg.ShownName; o["user"] = ""; } o["name"] = c.H?.Cfg.ShownName ?? Environment.MachineName; return o; });
        Add("sys.stats", "system", V, (c, a) => { if (c.S?.Via == "local" && a.Bool("look")) c.H.Col.Looking(); return c.H.Col.Last ?? c.H.Col.SampleNow(); });
        Add("sys.history", "system", V, (c, a) => c.H.Hist.Read(Need(a, "range"), a.Strs("keys")));
        // ── 돌보기: 오늘의 PC · 바로 고침 · 전후 비교 (하는 일은 모두 위아래의 op 를 부른 사람의 권한으로 다시 지남) ──
        Add("care.today", "care", V, (c, a) => c.H.Care.Today(c, Math.Clamp(a.Int("back"), 0, 6)), quiet: true); Add("care.log", "care", V, (c, a) => c.H.Care.Acts(c, Math.Clamp(a.Int("max", 50), 1, 200)), quiet: true);
        Add("fix.list", "care", V, (c, a) => c.H.Care.Fixes(c), quiet: true); Add("fix.do", "care", O, (c, a) => c.H.Care.Fix(c, a), danger: true); Add("fix.undo", "care", O, (c, a) => c.H.Care.Undo(c, a), danger: true); Add("fix.hide", "care", O, (c, a) => c.H.Care.Hide(a));
        Add("snap.list", "care", V, (c, a) => c.H.Care.SnapList(c), quiet: true); Add("snap.take", "care", O, (c, a) => c.H.Care.SnapTake(c, a)); Add("snap.diff", "care", O, (c, a) => c.H.Care.SnapDiff(c, a), quiet: true); Add("snap.del", "care", O, (c, a) => c.H.Care.SnapDel(a), danger: true); Add("snap.daily", "care", A, (c, a) => c.H.Care.SnapAuto(c, a));
        Add("moment.list", "care", V, (c, a) => c.H.Care.Moments(c), quiet: true); Add("moment.get", "care", V, (c, a) => c.H.Care.Moment(c, a.Long("t"), Math.Clamp(a.Int("mins", 15), 5, 180)), quiet: true); Add("note.add", "care", O, (c, a) => c.H.Care.NoteAdd(c, a), quiet: true); Add("note.del", "care", O, (c, a) => c.H.Care.NoteDel(Need(a, "id"))); Add("care.box", "care", A, (c, a) => c.H.Care.BoxSet(c, a));
        Add("care.forecast", "care", V, (c, a) => c.H.Care.Forecast(c), quiet: true);
        // ── 프로세스 ──
        Add("proc.list", "process", V, (c, a) => c.H.Col.Procs());
        Add("proc.detail", "process", V, (c, a) => { var o = W ? WProcs.Detail(Pid(a)) : LProcs.Detail(Pid(a)); if (c.Role < O) { o.Remove("cmd"); o.Remove("modules"); } return o; }, elevate: true);
        Add("proc.kill", "process", O, (c, a) => W ? WProcs.Kill(Pid(a), a.Long("start"), a.Bool("tree"), Guarded(c, a)) : LProcs.Kill(Pid(a), a.Long("start"), a.Bool("tree"), a.Bool("force"), Guarded(c, a)), danger: true, elevate: true);
        Add("proc.priority", "process", O, (c, a) => W ? WProcs.Priority(Pid(a), Need(a, "level"), Guarded(c, a), a.Long("start")) : LProcs.Priority(Pid(a), Need(a, "level"), Guarded(c, a)), elevate: true);
        Add("proc.affinity", "process", O, (c, a) => { if (!ulong.TryParse(Need(a, "mask", 16), System.Globalization.NumberStyles.HexNumber, null, out var m)) throw new Fail("args", "mask"); return W ? WProcs.Affinity(Pid(a), m, Guarded(c, a), a.Long("start")) : LProcs.Affinity(Pid(a), m, Guarded(c, a)); }, elevate: true);
        Add("proc.eco", "process", O, (c, a) => W ? WProcs.Eco(Pid(a), a.Bool("on"), Guarded(c, a), a.Long("start")) : throw new Fail("unsupported", L.S("Linux 에는 없는 기능입니다. 우선순위를 낮추세요.", "Not on Linux. Lower the priority instead.")), elevate: true);
        Add("proc.suspend", "process", O, (c, a) => W ? WProcs.Suspend(Pid(a), a.Bool("on", true), Guarded(c, a), a.Long("start")) : LProcs.Suspend(Pid(a), a.Bool("on", true), Guarded(c, a)), elevate: true);
        Add("proc.cpu", "process", O, (c, a) => { if (!c.InHelper && !c.Auto) throw new Fail("args", "prog.act"); return W ? WProg.Cpu(Pid(a), a.Long("start"), a.Str("key"), a.Int("pct"), Guarded(c, a)) : throw new Fail("unsupported", "Linux"); }, elevate: true, quiet: true);
        // ── 프로그램 (앱마다 묶어 보고 다루기) ──
        Add("prog.list", "process", V, (c, a) => c.H.Progs.List(c), quiet: true); Add("prog.detail", "process", V, (c, a) => c.H.Progs.Detail(c, Need(a, "id")), quiet: true); Add("prog.icons", "process", V, (c, a) => c.H.Progs.Icons(a.Strs("ids")), quiet: true);
        Add("prog.act", "process", O, (c, a) => c.H.Progs.Act(c, a)); Add("prog.undo", "process", O, (c, a) => c.H.Progs.Undo(c, Need(a, "id")));
        Add("prog.set", "process", A, (c, a) => c.H.Progs.Set(c, a)); Add("prog.watch", "process", A, (c, a) => c.H.Progs.Watch(c, a)); Add("prog.keep", "process", A, (c, a) => c.H.Progs.Keep(c, a));
        Add("prog.log", "process", V, (c, a) => c.H.Progs.Logs(Math.Clamp(a.Int("max", 100), 1, 300)), quiet: true); Add("prog.usage", "process", O, (c, a) => c.H.Progs.Usage(Math.Clamp(a.Int("days", 7), 1, 30)), quiet: true);
        Add("prog.far", "process", O, (c, a) => c.H.Progs.Far(c, a), quiet: true);
        // 새로 실행은 도우미로 넘기지 않음: 언제나 보통 사용자 권한
        Add("proc.start", "process", A, (c, a) => W ? WProcs.Start(Need(a, "file"), U.Cut(a.Str("args", ""), 2000), a.Str("dir")) : LProcs.Start(Need(a, "file"), U.Cut(a.Str("args", ""), 2000), a.Str("dir")), danger: true);
        // ── 서비스 ──
        Add("svc.list", "service", V, (c, a) => W ? WServices.List() : LServices.List());
        Add("svc.detail", "service", V, (c, a) => W ? WServices.Detail(Need(a, "name")) : LServices.Detail(Need(a, "name")), elevate: true);
        Add("svc.act", "service", O, (c, a) => { var act = Need(a, "act"); if (act is not ("start" or "stop" or "restart")) throw new Fail("args", "act"); if (Guarded(c, a).Contains(Need(a, "name"), StringComparer.OrdinalIgnoreCase) && act != "start") throw new Fail("protected", L.S("보호 목록에 있는 서비스입니다.", "That service is on your protected list.")); return W ? WServices.Control(Need(a, "name"), act, a.Bool("deps")) : LServices.Control(Need(a, "name"), act); }, danger: true, elevate: true);
        Add("svc.type", "service", A, (c, a) => W ? WServices.StartType(Need(a, "name"), Need(a, "type")) : LServices.StartType(Need(a, "name"), Need(a, "type")), danger: true, elevate: true);
        // ── 예약 작업 · 시작 프로그램 ──
        Add("task.list", "task", V, (c, a) => W ? WTasks.List() : LTasks.List(), prefer: true);
        Add("task.act", "task", O, (c, a) => { if (a.Str("act") is "delete" or "enable" or "disable" && !c.InHelper && c.Role < A) throw new Fail("forbidden", L.S("관리자 권한의 접속만 할 수 있습니다.", "Only an admin connection can do that.")); return W ? WTasks.Act(Need(a, "path"), Need(a, "act")) : LTasks.Act(Need(a, "path"), Need(a, "act")); }, danger: true, elevate: true);
        // 새 작업은 도우미로 넘기지 않음 (SYSTEM 으로 아무 명령이나 돌리는 길이 되지 않게)
        Add("task.new", "task", A, (c, a) => W ? WTasks.Create(Need(a, "name"), Need(a, "cmd"), Need(a, "when"), a.Str("time"), a.Str("day")) : LTasks.Create(Need(a, "name"), Need(a, "cmd"), Need(a, "when"), a.Str("time"), a.Str("day")), danger: true);
        Add("startup.list", "startup", V, (c, a) => W || App.Demo ? WStartup.List() : LStartup.List());
        Add("startup.set", "startup", O, (c, a) => W ? WStartup.Set(Need(a, "id"), a.Bool("on")) : LStartup.Set(Need(a, "id"), a.Bool("on")), elevate: W);
        // ── 저장소 · 정리 ──
        Add("disk.volumes", "storage", V, (c, a) => W ? WDisks.Volumes() : LDisks.Volumes());
        Add("disk.physical", "storage", V, (c, a) => W ? WDisks.Physical() : LDisks.Physical(), prefer: true);
        Add("disk.map", "storage", O, (c, a) => { var r = Vol(a); return c.H.Jobs.Start("map", r, j => Clean.Map(j, r)).ToObj(); }, quiet: true);
        Add("clean.junk", "clean", O, (c, a) => c.H.Jobs.Start("junk", L.S("찌꺼기 검사", "Junk scan"), Clean.JunkScan).ToObj(), quiet: true);
        Add("clean.run", "clean", A, (c, a) => { var ids = a.Strs("ids"); if (ids.Count == 0) throw new Fail("args", L.S("지울 것을 고르세요.", "Pick what to delete.")); return c.H.Jobs.Start("junkrun", L.S("찌꺼기 정리", "Junk clean-up"), j => Clean.JunkClean(j, ids)).ToObj(); }, danger: true);
        Add("clean.large", "clean", O, (c, a) => { var r = Vol(a); long m = a.Long("min", 100 << 20); return c.H.Jobs.Start("large", L.S("큰 파일 ", "Large files ") + r, j => Clean.Large(j, r, m)).ToObj(); }, quiet: true);
        Add("clean.dup", "clean", O, (c, a) => { var r = Vol(a); long m = a.Long("min", 1 << 20); return c.H.Jobs.Start("dup", L.S("같은 파일 ", "Duplicates ") + r, j => Clean.Dup(j, r, m)).ToObj(); }, quiet: true);
        Add("clean.delete", "clean", A, (c, a) => Clean.Delete(c.H.Jobs.Get(a.Str("job")), a.Strs("ids"), a.Bool("forever")), danger: true);
        Add("job.get", "system", O, (c, a) => c.H.Jobs.Get(a.Str("id")).ToObj(), quiet: true); Add("job.list", "system", O, (c, a) => c.H.Jobs.List(), quiet: true); Add("job.stop", "system", O, (c, a) => { c.H.Jobs.Stop(a.Str("id")); return Ok; }, quiet: true);
        // ── 메모리 ──
        Add("mem.status", "memory", V, (c, a) => W ? WDisks.MemStatus() : LDisks.MemStatus(), prefer: true);
        Add("mem.trim", "memory", O, (c, a) => { if (!W) throw new Fail("unsupported", L.S("Linux 는 메모리를 스스로 정리합니다. '캐시 비우기'만 쓸 수 있습니다.", "Linux manages this itself. Only cache dropping is available.")); long b = WDisks.Avail(); int n = WMem.Fake ? 0 : WProcs.TrimMine(); Thread.Sleep(300); long e = WDisks.Avail(); return new Obj("count", n, "freed", Math.Max(0, e - b), "before", b, "after", e, "done", new List<object> { "apps" }); });
        Add("mem.clean", "memory", O, (c, a) =>
        {
            if (!W) return LDisks.MemClean(a.Strs("what")); if (a.Str("level") is { } lv) a["what"] = MemAuto.Level(lv); if (!c.InHelper && !c.Auto && c.H?.Cfg.Mem.Strs("skip") is { Count: > 0 } sk) a["skip"] = sk; return WMem.Clean(a.Strs("what"), a.Strs("skip"), (a.List("keep") ?? new()).Select(x => (int)Convert.ToInt64(x)).ToList(), Math.Max(50L << 20, a.Long("min", 150L << 20)));
        }, elevate: true);
        Add("mem.one", "memory", O, (c, a) => { var act = Need(a, "act"); if (act is "soft" or "hard" && !c.InHelper && !c.Auto) throw new Fail("args", "act"); return new Obj("ok", W ? WMem.One(Pid(a), a.Long("start"), act, a.Long("mb"), Guarded(c, a)) : throw new Fail("unsupported", "Linux")); }, elevate: true);
        Add("mem.auto", "memory", V, (c, a) => c.H.Mem.State(c), quiet: true); Add("mem.history", "memory", V, (c, a) => c.H.Mem.Hist(Math.Clamp(a.Int("max", 100), 1, 500)), quiet: true); Add("mem.leaks", "memory", V, (c, a) => c.H.Mem.Leaks(), quiet: true);
        Add("mem.set", "memory", A, (c, a) => c.H.Mem.Set(c, a)); Add("mem.tune", "memory", A, (c, a) => c.H.Mem.Tune(c, Need(a, "id"), a.Bool("on")), danger: true);
        // 도우미 전용: 정해진 세 가지 설정만 (값은 프로그램 안에 있음)
        Add("mem.reg", "memory", A, (c, a) => { if (!c.Auto && !c.InHelper) throw new Fail("args", "mem.tune"); if (a.Bool("read")) return WMem.Tunes.Where(t => t.Machine).Select(WMem.TuneState).ToList(); var t = WMem.Tunes.FirstOrDefault(x => x.Id == a.Str("id") && x.Machine) ?? throw new Fail("args", "id"); return WMem.TuneSet(t.Id, a.Bool("on"), a.Str("back")); }, elevate: true, quiet: true);
        // ── 네트워크 ──
        Add("net.ifaces", "network", V, (c, a) => NetTools.Ifaces());
        Add("net.conns", "network", V, (c, a) => W ? WNet.Conns(true) : LNet.Conns(true), prefer: !W);
        Add("net.flush", "network", O, (c, a) => W ? WNet.FlushDns() : LNet.FlushDns());
        Add("net.dns", "network", A, (c, a) => W ? WNet.SetDns(Need(a, "id"), a.Strs("servers").Take(4).ToList()) : LNet.SetDns(Need(a, "id"), a.Strs("servers").Take(4).ToList()), danger: true, elevate: true);
        Add("net.nic", "network", A, (c, a) => W ? WNet.SetNic(Need(a, "id"), a.Bool("on"), a.Str("_via") ?? c.Via) : LNet.SetNic(Need(a, "id"), a.Bool("on"), a.Str("_via") ?? c.Via), danger: true, elevate: true);
        Add("door.list", "network", V, (c, a) => c.H.Doors.List(c), quiet: true); Add("door.ok", "network", O, (c, a) => c.H.Doors.Ok(a)); Add("door.watch", "network", A, (c, a) => c.H.Doors.Watch(a));
        Add("spot.list", "network", V, (c, a) => c.H.Spots.List(), quiet: true); Add("spot.check", "network", O, (c, a) => c.H.Spots.Check(Need(a, "id")), quiet: true); Add("spot.set", "network", A, (c, a) => c.H.Spots.Set(a)); Add("spot.del", "network", A, (c, a) => c.H.Spots.Del(Need(a, "id")));
        Add("net.wifi", "network", V, (c, a) => W ? WNet.Wifi(a.Bool("scan")) : LNet.Wifi(a.Bool("scan")));
        Add("net.ping", "network", O, (c, a) => NetTools.Ping(Need(a, "host", 253), Math.Clamp(a.Int("count", 4), 1, 20)), quiet: true); Add("net.trace", "network", O, (c, a) => NetTools.Trace(Need(a, "host", 253)), quiet: true); Add("net.lookup", "network", O, (c, a) => NetTools.Lookup(Need(a, "host", 253)), quiet: true);
        Add("net.wol", "network", O, (c, a) => NetTools.Wake(Need(a, "mac", 20))); Add("net.scan", "network", O, (c, a) => NetTools.Neighbours(), quiet: true);
        Add("fw.list", "firewall", V, (c, a) => W ? WNet.Firewall() : LNet.Firewall(), prefer: !W);
        Add("fw.add", "firewall", A, (c, a) => W ? WNet.FwAdd(a.Str("name"), a.Str("dir"), a.Str("proto"), a.Str("port"), a.Bool("allow", true), a.Str("profile")) : throw FwOnly, danger: true, elevate: W);
        Add("fw.del", "firewall", A, (c, a) => W ? WNet.FwDel(Need(a, "id")) : throw FwOnly, danger: true, elevate: W);
        Add("fw.set", "firewall", A, (c, a) => W ? WNet.FwSet(Need(a, "id"), a.Bool("on")) : throw FwOnly, danger: true, elevate: W);
        // ── 공유 · 사용자 ──
        Add("share.list", "share", V, (c, a) => W ? WUsers.Shares() : LUsers.Shares(), prefer: true);
        Add("share.add", "share", A, (c, a) => W ? WUsers.ShareAdd(a.Str("name"), a.Str("path"), a.Str("note")) : LUsers.ShareAdd(a.Str("name"), a.Str("path"), a.Str("note")), danger: true, elevate: true);
        Add("share.del", "share", A, (c, a) => W ? WUsers.ShareDel(Need(a, "name")) : LUsers.ShareDel(Need(a, "name")), danger: true, elevate: true);
        Add("user.list", "user", O, (c, a) => W ? WUsers.Users() : LUsers.Users(), quiet: true); Add("group.list", "user", O, (c, a) => W ? WUsers.Groups() : LUsers.Groups(), quiet: true);
        Add("user.add", "user", A, (c, a) => W ? WUsers.Add(a.Str("name"), a.Str("password"), a.Str("full", "")) : LUsers.Add(a.Str("name"), a.Str("password"), a.Str("full", "")), danger: true, elevate: true);
        Add("user.del", "user", A, (c, a) => W ? WUsers.Del(a.Str("name")) : LUsers.Del(a.Str("name")), danger: true, elevate: true);
        Add("user.enable", "user", A, (c, a) => W ? WUsers.Enable(a.Str("name"), a.Bool("on")) : LUsers.Enable(a.Str("name"), a.Bool("on")), danger: true, elevate: true);
        Add("user.password", "user", A, (c, a) => W ? WUsers.Password(a.Str("name"), a.Str("password")) : LUsers.Password(a.Str("name"), a.Str("password")), danger: true, elevate: true);
        Add("user.group", "user", A, (c, a) => W ? WUsers.Group(a.Str("group"), a.Str("user"), a.Bool("on")) : LUsers.Group(a.Str("group"), a.Str("user"), a.Bool("on")), danger: true, elevate: true);
        // ── 업데이트 · 이벤트 · 프로그램 · 하드웨어 ──
        Add("upd.state", "update", V, (c, a) => W ? WUpdate.State(a.Bool("fresh")) : LUpdate.State(a.Bool("fresh")));
        Add("upd.install", "update", A, (c, a) => W ? WUpdate.Install() : LUpdate.Install(), danger: true, elevate: W);
        Add("evt.read", "event", O, (c, a) => W ? WEvents.Read(Need(a, "channel"), a.Int("level"), Math.Clamp(a.Int("hours", 24), 0, 24 * 366), a.Str("source"), a.Int("max", 200)) : LEvents.Read(Need(a, "channel"), a.Int("level"), Math.Clamp(a.Int("hours", 24), 0, 24 * 366), a.Str("source"), a.Int("max", 200)), elevate: true, quiet: true);
        Add("evt.channels", "event", O, (c, a) => (W ? WEvents.Channels : LEvents.Channels).ToList(), quiet: true);
        Add("app.list", "app", V, (c, a) => W ? WApps.List() : LApps.List());
        Add("app.uninstall", "app", A, (c, a) => W ? WApps.Uninstall(Need(a, "id"), a.Bool("quiet")) : LApps.Uninstall(Need(a, "id")), danger: true, elevate: W);
        Add("hw.devices", "hardware", V, (c, a) => (W ? WHw.Devices(true) : LSys.Devices()).Select(x => { x.Remove("hwid"); return x; }).ToList());
        // ── 전원 ──
        Add("power.do", "power", O, (c, a) => c.H.Power.Do(Need(a, "act"), Math.Clamp(a.Int("secs", 30), 0, 86400), a.Bool("force"), c.Who), danger: true); Add("power.cancel", "power", O, (c, a) => c.H.Power.Cancel()); Add("power.state", "power", V, (c, a) => c.H.Power.State());
        Add("power.ready", "power", O, (c, a) => c.H.Power.Ready(), quiet: true); Add("power.quiet", "power", O, (c, a) => c.H.Power.Quiet(c, a), danger: true);
        // ── 파일 ──
        Add("file.list", "file", V, (c, a) => c.H.Files.List(a.Str("path")), files: true); Add("file.text", "file", V, (c, a) => c.H.Files.Text(Need(a, "path", 2000)), files: true);
        Add("file.save", "file", O, (c, a) => c.H.Files.SaveText(Need(a, "path", 2000), a.Str("text"), a.Long("time"), a.Str("ver"), a.Bool("utf8")), files: true); Add("file.mkdir", "file", O, (c, a) => c.H.Files.MkDir(Need(a, "path", 2000), a.Str("name")), files: true);
        Add("file.rename", "file", O, (c, a) => c.H.Files.Rename(Need(a, "path", 2000), a.Str("name")), files: true); Add("file.delete", "file", O, (c, a) => c.H.Files.Delete(a.Strs("paths"), a.Bool("forever")), danger: true, files: true);
        Add("file.paste", "file", O, (c, a) => c.H.Files.Paste(a.Strs("from"), Need(a, "to", 2000), a.Bool("move")), files: true);
        // ── 알림 · 기록 ──
        Add("alert.get", "alert", O, (c, a) => c.H.Alerts.Settings(), quiet: true); Add("alert.set", "alert", A, (c, a) => c.H.Alerts.Set(a)); Add("alert.pause", "alert", O, (c, a) => c.H.Alerts.Pause(c, a)); Add("alert.test", "alert", A, (c, a) => c.H.Alerts.Test()); Add("alert.list", "alert", V, (c, a) => c.H.Alerts.Recent());
        Add("log.audit", "log", A, (c, a) => new Obj("items", c.H.Audit.Read(Math.Clamp(a.Int("max", 300), 1, 2000), a.Str("find")), "broken", c.H.Audit.Verify()), quiet: true); Add("log.app", "log", A, (c, a) => Log.Tail(Math.Clamp(a.Int("max", 300), 1, 2000)), quiet: true);
        // ── 다른 Now 앱 (다루기는 '앱' 권한이 따로 있어야 함: Now/Apps.cs 의 May) ──
        Add("now.list", "now", V, (c, a) => c.H.Now.List(c, a), quiet: true); Add("now.icons", "now", V, (c, a) => { var o = new Obj(); foreach (var id in NowSpec.All.Keys) if (NowSpec.Icon(id) is { } i) o[id] = i; return o; }, quiet: true); Add("now.events", "now", V, (c, a) => c.H.Now.Events(Math.Clamp(a.Int("days", 14), 1, 366), a.Str("id"), Math.Clamp(a.Int("max", 200), 1, 1000)), quiet: true);
        Add("now.act", "now", O, (c, a) => c.H.Now.Do(c, a)); Add("now.log", "now", O, (c, a) => c.H.Now.LogOf(c, a)); Add("now.report", "now", O, (c, a) => c.H.Now.Report(c, a)); Add("now.set", "now", A, (c, a) => c.H.Now.Change(c, a));
        Add("now.check", "now", O, (c, a) => c.H.Now.Launch(c, "list", a), quiet: true); Add("now.checked", "now", O, (c, a) => c.H.Now.Checked(a.Str("job")), quiet: true); Add("now.update", "now", A, (c, a) => c.H.Now.Launch(c, "update", a)); Add("now.install", "now", A, (c, a) => c.H.Now.Launch(c, "install", a)); Add("now.remove", "now", A, (c, a) => c.H.Now.Launch(c, "remove", a));
        Add("now.fleet", "now", V, (c, a) => c.H.Now.Fleet(c), quiet: true); Add("now.far", "now", O, (c, a) => c.H.Now.Far(c, a));
        // ── 자동화: 장면과 규칙 (만들기는 '자동화' 권한, 누르기는 '앱' 권한: Host/Rules.cs) ──
        Add("auto.list", "auto", V, (c, a) => c.H.Rules.List(c), quiet: true); Add("auto.choices", "auto", A, (c, a) => c.H.Rules.Choices(c), quiet: true); Add("auto.log", "auto", V, (c, a) => c.H.Rules.Logs(Math.Clamp(a.Int("max", 100), 1, 500)), quiet: true);
        Add("scene.set", "auto", A, (c, a) => c.H.Rules.Set(c, a, false)); Add("scene.del", "auto", A, (c, a) => c.H.Rules.Del(c, Need(a, "id"), false)); Add("scene.run", "auto", O, (c, a) => c.H.Rules.Scene(c, a, false)); Add("scene.undo", "auto", O, (c, a) => c.H.Rules.Scene(c, a, true));
        Add("rule.set", "auto", A, (c, a) => c.H.Rules.Set(c, a, true)); Add("rule.del", "auto", A, (c, a) => c.H.Rules.Del(c, Need(a, "id"), true)); Add("rule.on", "auto", A, (c, a) => c.H.Rules.Switch(c, a)); Add("rule.test", "auto", A, (c, a) => c.H.Rules.Test(c, a));
        Add("promise.list", "auto", V, (c, a) => c.H.Care.KeepList(c), quiet: true); Add("promise.set", "auto", A, (c, a) => c.H.Care.KeepSet(c, a)); Add("promise.del", "auto", A, (c, a) => c.H.Care.KeepDel(c, Need(a, "id"))); Add("promise.on", "auto", A, (c, a) => c.H.Care.KeepOn(c, a));
        Add("auto.rehearse", "auto", A, (c, a) => c.H.Rules.Rehearse(c, a), quiet: true);
        HostOps.Register(Add);
    }
    /// <summary>검사할 곳: 고정 드라이브의 맨 위만 (임의 경로를 받지 않음)</summary>
    static string Vol(Obj a)
    {
        var id = Need(a, "volume", 200); var vs = W ? WDisks.Volumes() : LDisks.Volumes(); return vs.FirstOrDefault(v => v.Str("id") == id && v.Bool("ready"))?.Str("path") ?? (App.Demo ? id : throw new Fail("args", L.S("그 드라이브가 없습니다.", "No such drive.")));
    }
}
