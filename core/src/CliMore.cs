// 명령줄: 그때 보기 · 메모 · 열린 문 · 지켜볼 곳 · 조용해지면 · 알림 잠시 멈춤 (켜져 있는 RackUp 에 물음)
using System.Globalization;
using RackUp;

public static partial class Cli
{
    static string Hm(long t, string f = "MM-dd HH:mm") => DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime.ToString(f, CultureInfo.InvariantCulture);
    /// <summary>14:30 · 2027-01-02 14:30 · -90m · -3h → 유닉스 초. 시각만 적었는데 아직 오지 않은 때면 어제</summary>
    static long TimeArg(string s)
    {
        var m = System.Text.RegularExpressions.Regex.Match(s, @"^-(\d{1,5})([mhd])$"); if (m.Success) return U.Now - long.Parse(m.Groups[1].Value) * m.Groups[2].Value switch { "m" => 60, "h" => 3600, _ => 86400 };
        if (TimeOnly.TryParseExact(s, "H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var c)) { var d = DateTime.Today + c.ToTimeSpan(); if (d > DateTime.Now) d = d.AddDays(-1); return U.Unix(DateTime.SpecifyKind(d, DateTimeKind.Local)); }
        if (DateTime.TryParseExact(s, ["yyyy-MM-dd H:mm", "yyyy-MM-ddTH:mm", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var x)) return U.Unix(DateTime.SpecifyKind(x, DateTimeKind.Local)); throw new Fail("args", L.S("때는 14:30, \"2027-01-02 14:30\", -90m, -3h 처럼 적으세요.", "Write a time like 14:30, \"2027-01-02 14:30\", -90m or -3h."));
    }
    static int Mins(string s) { var m = System.Text.RegularExpressions.Regex.Match(s, @"^(\d{1,5})([mhd]?)$"); return m.Success ? int.Parse(m.Groups[1].Value) * m.Groups[2].Value switch { "h" => 60, "d" => 1440, _ => 1 } : throw new Fail("args", L.S("시간은 30m, 2h 처럼 적으세요.", "Write a length like 30m or 2h.")); }

    static int MomentCmd()
    {
        int mins = int.TryParse(Opt("--mins", "15"), out var v) ? v : 15; if (A.Count == 0)
        {
            var o = (Obj)Pipe("moment.list"); return Out(o, () => { var l = List(o["items"]); if (l.Count == 0) Console.WriteLine(L.S("지난 30일에 눈에 띄는 때가 없습니다.", "Nothing stands out in the last 30 days.")); foreach (var x in l) Console.WriteLine($"{(x.Str("level") == "bad" ? "!!" : " !")} {Hm(x.Long("t"), "yyyy-MM-dd HH:mm")}  {x.Str("text")}{(x.Int("n") > 0 ? $" (+{x["n"]})" : "")}"); foreach (var x in List(o["notes"]).Take(20)) Console.WriteLine($" · {Hm(x.Long("t"), "yyyy-MM-dd HH:mm")}  {x.Str("text")}"); Console.WriteLine(L.S("\n그때 보기: rackup moment \"2027-01-02 14:30\" [--mins 15]", "\nLook at one: rackup moment \"2027-01-02 14:30\" [--mins 15]")); });
        }
        var at = Arg("TIME"); if (A.Count > 0 && System.Text.RegularExpressions.Regex.IsMatch(A[0], @"^\d{1,2}:\d\d$")) at += " " + Arg(""); Unknown(); var r = (Obj)Pipe("moment.get", new Obj("t", TimeArg(at), "mins", mins));
        return Out(r, () => { Console.WriteLine($"{Hm(r.Long("from"), "yyyy-MM-dd HH:mm")} ~ {Hm(r.Long("to"), "HH:mm")}  {r.Str("head")}"); if (r.Str("before") is { } b) Console.WriteLine(b); var w = List(r["busy"]); if (w.Count > 0) Console.WriteLine(L.S("바쁘던 것: ", "Busy: ") + string.Join(", ", w.Select(x => $"{x.Str("name")} {x.Num("cpu"):0}%"))); foreach (var x in List(r["lines"])) Console.WriteLine($"{(x.Str("level") switch { "bad" => "!!", "warn" => " !", _ => "  " })} {Hm(x.Long("t"), "HH:mm")}  {x.Str("text")}{(x.Str("sub") is { Length: > 0 } s ? "  · " + s : "")}"); foreach (var m in r.Strs("missing")) Console.WriteLine(" ? " + m); });
    }
    static int NoteCmd() { var at = Opt("--at"); var x = string.Join(" ", A); A.Clear(); var o = (Obj)Pipe("note.add", new Obj("text", x, "t", at == null ? 0 : TimeArg(at))); return Out(o, () => Console.WriteLine($"{Hm(o.Long("t"))}  {o.Str("text")}")); }
    static int DoorsCmd()
    {
        if (A.FirstOrDefault() == "ok") { A.Clear(); var k = (Obj)Pipe("door.ok", new Obj("all", true)); return Out(k, () => Console.WriteLine(L.S($"새 문 {k["n"]}개를 아는 것으로 적었습니다.", $"Marked {k["n"]} new door{(k.Int("n") == 1 ? "" : "s")} as known."))); } bool all = Flag("--all"); Unknown(); var o = (Obj)Pipe("door.list"); var l = List(o["items"]); if (!all) l = l.Where(x => x.Int("reach") > 0).ToList(); if (_json) return Out(o, null);
        Table(["", L.S("프로그램", "Program"), L.S("포트", "Port"), L.S("쓰임", "Use"), L.S("누가 닿나", "Reached by")], l.Select(x => new[] { x.Bool("new") ? L.S("새것", "new") : "", x.Str("name") + (x.Str("svc") is { } s ? $" ({s})" : ""), x.Str("proto") + " " + x["port"], x.Str("what") ?? "", x.Int("reach") == 0 ? L.S("이 PC 만", "this PC") : (x.Int("reach") == 1 ? "VPN" : L.S("네트워크", "network")) + x.Str("wall") switch { "blocked" => L.S(" · 방화벽이 막음", ", blocked by firewall"), "off" => L.S(" · 방화벽 꺼짐", ", firewall off"), "some" => L.S(" · 몇 곳만", ", some devices"), _ => "" } })); return 0;
    }
    static int SpotsCmd()
    {
        var sub = A.Count > 0 ? Arg("") : "list"; if (sub == "add")
        {
            var mins = int.TryParse(Opt("--mins", "5"), out var v) ? v : 5; bool self = Flag("--self-signed"); var n = Opt("--name", ""); var w = Arg("URL | HOST:PORT | HOST"); Unknown(); var a = new Obj("name", n, "mins", mins, "self", self); if (w.Contains("://")) { a["kind"] = "web"; a["url"] = w; } else if (System.Text.RegularExpressions.Regex.Match(w, @"^(\[[^\]]+\]|[^:]+):(\d{1,5})$") is { Success: true } m) { a["kind"] = "tcp"; a["host"] = m.Groups[1].Value; a["port"] = int.Parse(m.Groups[2].Value); } else { a["kind"] = "ping"; a["host"] = w; }
            var id = ((Obj)Pipe("spot.set", a)).Str("id"); var r = (Obj)Pipe("spot.check", new Obj("id", id)); return Out(r, () => Console.WriteLine(r.Str("name") + ": " + (r["ms"] != null ? L.S($"답함 ({r["ms"]} ms)", $"answers ({r["ms"]} ms)") : L.S("아직 답이 없음", "no answer yet"))));
        }
        var l = List(((Obj)Pipe("spot.list"))["items"]); if (sub == "remove") { var n = Arg("NAME"); var x = l.FirstOrDefault(y => y.Str("id") == n || y.Str("name").Equals(n, StringComparison.OrdinalIgnoreCase)) ?? throw new Fail("gone", L.S("목록에 없습니다: ", "Not in the list: ") + n); if (!Ask(L.S($"'{x.Str("name")}' 을(를) 그만 지켜볼까요? 기록도 지웁니다.", $"Stop watching '{x.Str("name")}'? Its history is deleted too."))) return 1; return Out(Pipe("spot.del", new Obj("id", x["id"])), () => Console.WriteLine(L.S("지웠습니다.", "Removed."))); }
        if (sub != "list") throw new Fail("args", "spots [list | add URL|HOST:PORT|HOST [--name NAME] [--mins N] [--self-signed] | remove NAME]"); Unknown(); return Out(l, () => Table(["", L.S("이름", "Name"), L.S("응답", "Time"), L.S("30일", "30 days"), L.S("언제부터", "Since"), ""], l.Select(x => new[] { x.Str("state") switch { "up" => "●", "down" => "!!", "off" => "○", _ => "?" }, x.Str("name"), x["ms"] == null ? "-" : x["ms"] + " ms", x["up"] == null ? "-" : x["up"] + "%", x.Long("since") > 0 ? Hm(x.Long("since")) : "-", x.Str("why") ?? "" })));
    }
    static int AlertsCmd() { if (A.FirstOrDefault() != "pause") throw new Fail("args", "alerts pause 30m|2h|off"); A.RemoveAt(0); var w = Arg("30m | 2h | off"); Unknown(); var r = (Obj)Pipe("alert.pause", new Obj("mins", w is "off" or "0" ? 0 : Math.Max(1, Mins(w)))); return Out(r, () => Console.WriteLine(r.Long("pause") > 0 ? L.S($"{Hm(r.Long("pause"))} 까지 알림을 보내지 않습니다. 기록은 남깁니다.", $"No alerts are sent until {Hm(r.Long("pause"))}. They are still recorded.") : L.S("알림을 다시 보냅니다.", "Alerts are sent again."))); }
    /// <summary>power ready · power quiet</summary>
    static int QuietCmd(string act)
    {
        if (act == "ready") { Unknown(); var o = (Obj)Pipe("power.ready"); return Out(o, () => { Console.WriteLine(o.Bool("ok") ? L.S("지금 꺼도 될 것 같습니다. 쓰는 낌새가 없습니다.", "It looks fine to turn off now. Nothing is in use.") : List(o["busy"]).Count > 0 ? L.S("아직 쓰고 있습니다:", "Still in use:") : L.S("꺼도 되는지 알 수 없습니다.", "It cannot be told whether it is fine.")); foreach (var x in List(o["busy"])) Console.WriteLine("  ! " + x.Str("text")); foreach (var x in o.Strs("unknown")) Console.WriteLine("  ? " + L.S("알 수 없음: ", "Not known: ") + x); }); }
        int mins = Mins(Opt("--mins", "10")), hours = int.TryParse(Opt("--hours", "12"), out var h) ? h : 12; var w = Arg("shutdown|restart|sleep|hibernate"); Unknown(); if (!Ask(L.S($"{mins}분 동안 쓰지 않으면 {w} 할까요? ({hours}시간 안에)", $"{w} once it has not been used for {mins} minutes? (within {hours} hours)"))) return 1; var r = (Obj)Pipe("power.quiet", new Obj("act", w, "mins", mins, "hours", hours)); return Out(r, () => Console.WriteLine(L.S("기다립니다. 취소: rackup power cancel", "Waiting. Cancel: rackup power cancel")));
    }
}
