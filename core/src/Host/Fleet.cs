// 여러 PC 한 번에: 이 PC 와 이어 둔 PC 들에 같은 일을 하고 결과를 한 표로. 새 권한은 없음:
//  이 PC 의 일은 부른 사람의 권한으로, 다른 PC 의 일은 그 PC 가 이 PC 에 준 권한으로 다시 검사됨. 할 수 있는 일은 아래 목록뿐.
namespace RackUp;

public sealed class Fleet(Host h)
{
    sealed record Do_(string Op, bool Safe, string Ko, string En);
    static readonly Dictionary<string, Do_> All = new()
    {
        ["today"] = new("care.today", true, "오늘 어땠는지 보기", "See how today went"), ["space"] = new("disk.volumes", true, "남은 공간 보기", "See free space"), ["updates"] = new("upd.state", true, "기다리는 업데이트 보기", "See waiting updates"),
        ["snap"] = new("snap.take", true, "지금 모습 찍어 두기 (전후 비교용)", "Take a snapshot for before and after"), ["trim"] = new("mem.trim", false, "쉬는 앱의 메모리 돌려받기", "Take back memory from idle apps"), ["dns"] = new("net.flush", false, "주소 기록(DNS) 비우기", "Clear the DNS cache"), ["svc"] = new("svc.act", false, "서비스 켜기", "Start a service"),
        ["wake"] = new("", false, "꺼진 PC 깨우기", "Wake PCs that are off"), ["restart"] = new("power.do", false, "다시 시작 (1분 뒤, 취소할 수 있음)", "Restart (in one minute, can be cancelled)"), ["shutdown"] = new("power.do", false, "끄기 (1분 뒤, 취소할 수 있음)", "Shut down (in one minute, can be cancelled)"), ["cancel"] = new("power.cancel", false, "예약한 끄기 · 다시 시작 취소", "Cancel a waiting shutdown or restart"),
    };
    static bool Near(Ctx c) => c.Local || c.S?.Via == "ticket"; static bool Reach(Ctx c) => Near(c) || c.S?.Role >= Role.Admin && c.S.Apps;
    public object List(Ctx c) => new Obj("can", Reach(c), "acts", All.Select(x => (object)new Obj("id", x.Key, "name", L.S(x.Value.Ko, x.Value.En), "safe", x.Value.Safe)).ToList(), "pcs", new List<object> { new Obj("id", "", "name", h.Cfg.ShownName, "state", "on", "linked", true, "me", true) }.Concat(h.Peers.List(false).Select(p => (object)new Obj("id", p["id"], "name", p["name"], "state", p["state"], "sure", p["sure"], "linked", p.Bool("linked") || Demo.On, "wake", p["canWake"]))).ToList());
    public object Run(Ctx c, Obj a)
    {
        if (!Reach(c)) throw new Fail("forbidden", L.S("여러 PC 에 한 번에 하는 일은 관리자이면서 앱 권한이 있는 접속만 할 수 있습니다.", "Only an admin connection with the app permission can act on several PCs at once.")); var what = a.Str("do", ""); if (!All.TryGetValue(what, out var d)) throw new Fail("args", "do"); var ids = a.Strs("pcs").Distinct().Take(61).ToList(); if (ids.Count == 0) throw new Fail("args", L.S("PC 를 고르세요.", "Choose at least one PC.")); if (!d.Safe) Ops.Sure(c, a); var svc = U.Clean(a.Str("name"), 200); if (what == "svc" && svc.Length == 0) throw new Fail("args", L.S("서비스 이름을 넣으세요.", "Enter the service name."));
        var known = h.Peers.List(false).ToDictionary(x => x.Str("id")); Obj Args() => what switch { "snap" => new("name", U.Clean(a.Str("name"), 60) is { Length: > 0 } n ? n : L.S("여러 PC 한 번에", "Several PCs at once")), "svc" => new("name", svc, "act", "start", "confirm", true), "restart" or "shutdown" => new("act", what, "secs", 60, "force", false, "confirm", true), _ => new("confirm", true) }; var lang = L.Lang;
        var rows = ids.Select(id => Task.Factory.StartNew(() =>
        {
            L.Lang = lang; long t0 = Environment.TickCount64; known.TryGetValue(id, out var p); var o = new Obj("pc", id, "name", id.Length == 0 ? h.Cfg.ShownName : p?.Str("name") ?? "?"); try
            {
                if (id.Length > 0 && p == null) throw new Fail("gone", L.S("목록에 없는 PC 입니다.", "That PC is not in the list.")); var st = id.Length == 0 ? "on" : p.Str("state");
                if (what == "wake") { if (st == "on") { o["state"] = "same"; o["text"] = L.S("이미 켜져 있음", "already on"); } else { if (c.Role < Role.Operate || !c.Local && !h.Cfg.IsOn("peer")) throw new Fail("forbidden", "wake"); h.Peers.Wake(id); o["state"] = "ok"; o["text"] = L.S("깨우기 신호를 보냄", "wake signal sent"); } }
                else if (st != "on") { o["state"] = "off"; o["text"] = st == "sleep" ? L.S("절전 중", "asleep") : L.S("꺼져 있거나 응답 없음", "off or not answering"); }
                else { var r = id.Length == 0 ? Ops.Invoke(c, d.Op, Args()) : Demo.On ? DemoSay(what, id) : h.Peers.Ask(id, d.Op, Args()); o["state"] = "ok"; o["text"] = r as string ?? Say(what, r, svc, o); }
            }
            catch (Exception ex) { o["state"] = "bad"; o["text"] = U.Clean(ex.GetBaseException().Message, 200); } o["ms"] = Environment.TickCount64 - t0; return o;
        }, TaskCreationOptions.LongRunning)).ToArray(); Task.WaitAll(rows); var l = rows.Select(x => x.Result).ToList();
        if (!d.Safe) Ops.Audit(c, "fleet.run", $"{what} {svc} pc×{l.Count}", l.All(x => x.Str("state") != "bad"), string.Join(", ", l.Where(x => x.Str("state") == "bad").Select(x => x.Str("name")))); return new Obj("do", what, "t", U.Now, "rows", l, "undo", what is "restart" or "shutdown" && l.Any(x => x.Str("state") == "ok") ? "cancel" : null);
    }
    static string Say(string what, object r, string svc, Obj row)
    {
        var o = r as Obj; List<Obj> L_(object x) => x is System.Collections.IEnumerable e and not string ? e.OfType<Obj>().ToList() : new(); switch (what)
        {
            case "today": row["level"] = o?.Str("level"); return o?.Str("head") + (L_(o?["lines"]).Where(x => x.Str("level") is "warn" or "bad").Select(x => x.Str("text")).ToList() is { Count: > 0 } w ? " " + string.Join(" · ", w.Select(x => x.TrimEnd('.'))) : ""); case "space": { var v = L_(r).Where(x => x.Str("kind") == "fixed" && x.Long("total") > 0).ToList(); if (v.Any(x => 10 * x.Long("free") < x.Long("total"))) row["level"] = "warn"; return string.Join(" · ", v.Select(x => L.S($"{x.Str("id")} {U.Size(x.Long("free"))} 남음", $"{x.Str("id")} {U.Size(x.Long("free"))} free"))); }
            case "updates": { int n = L_(o?["pending"]).Count; if (n > 0 || o?.Bool("reboot") == true) row["level"] = "warn"; return (n == 0 ? L.S("기다리는 업데이트 없음", "nothing waiting") : L.S($"{n}개 기다림", $"{n} waiting")) + (o?.Bool("reboot") == true ? L.S(" · 다시 시작해야 함", " · restart needed") : ""); } case "snap": return L.S($"찍음 ({o?["count"]}가지)", $"taken ({o?["count"]} items)"); case "trim": return L.S($"{U.Size(o?.Num("freed") ?? 0)} 비움", $"{U.Size(o?.Num("freed") ?? 0)} freed");
            case "dns": return L.S("비움", "cleared"); case "svc": return svc + (o?.Str("state") == "running" ? L.S(": 켜짐", ": running") : ": " + o?.Str("state")); case "restart": return L.S("1분 뒤 다시 시작", "restarts in one minute"); case "shutdown": return L.S("1분 뒤 꺼짐", "shuts down in one minute"); default: return L.S("했음", "done");
        }
    }
    static object DemoSay(string what, string id) => what switch { "today" => new Obj("level", "good", "head", L.S("별일 없는 하루입니다.", "An uneventful day so far."), "lines", new List<object>()), "space" => new List<object> { new Obj("id", "C:", "kind", "fixed", "total", 466L << 30, "free", 188L << 30), new Obj("id", "D:", "kind", "fixed", "total", 7452L << 30, "free", 2210L << 30) }, "updates" => new Obj("pending", new List<object> { new Obj("title", "KB5070001") }, "reboot", false), "snap" => new Obj("count", 341), "trim" => new Obj("freed", 730L << 20), "svc" => new Obj("state", "running"), _ => new Obj() };
}
