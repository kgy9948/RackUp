// 명령줄: 오늘의 PC · 바로 고침 · 전후 비교 · 약속 (켜져 있는 RackUp 에 물음)
using RackUp;

public static partial class Cli
{
    static int CareCmd(string cmd)
    {
        string Mark(Obj x) => x.Str("level") switch { "bad" => "!!", "warn" => " !", _ => "  " }; int Nth(string s, int n) => int.TryParse(s, out var i) && i >= 1 && i <= n ? i - 1 : throw new Fail("args", L.S($"1 부터 {n} 까지의 번호를 넣으세요.", $"Use a number from 1 to {n}."));
        switch (cmd)
        {
            case "today": { int back = 0; if (A.Count > 0 && !int.TryParse(Arg(""), out back)) throw new Fail("args", "today [0-6]"); Unknown(); var o = (Obj)Pipe("care.today", new Obj("back", back)); return Out(o, () => { Console.WriteLine(o.Str("day") + "  " + o.Str("head")); foreach (var x in List(o["lines"])) Console.WriteLine(Mark(x) + " " + x.Str("text")); }); }
            case "fix":
            {
                var sub = A.Count > 0 ? Arg("") : "list"; if (sub is not ("list" or "do" or "undo")) throw new Fail("args", "fix [list|do N|undo N]"); if (sub == "undo") { var l = List(Pipe("care.log")).Where(x => x.Bool("undo")).ToList(); if (A.Count == 0) { return Out(l, () => { for (int i = 0; i < l.Count; i++) Console.WriteLine($"{i + 1}. {DateTimeOffset.FromUnixTimeSeconds(l[i].Long("t")).LocalDateTime:MM-dd HH:mm}  {string.Join(" · ", l[i].Strs("did"))}"); }); } var a = l[Nth(Arg(""), l.Count)]; Unknown(); if (!Ask(L.S("되돌릴까요? ", "Undo? ") + string.Join(" · ", a.Strs("did")))) return 1; var u = (Obj)Pipe("fix.undo", new Obj("id", a["id"])); return Out(u, () => Console.WriteLine(string.Join("\n", u.Strs("said")))); }
                var f = List(((Obj)Pipe("fix.list"))["items"]); if (sub == "list") { Unknown(); return Out(f, () => { if (f.Count == 0) Console.WriteLine(L.S("고칠 것이 없습니다.", "Nothing needs fixing.")); for (int i = 0; i < f.Count; i++) { Console.WriteLine($"{i + 1}. {f[i].Str("title")}"); Console.WriteLine("   " + f[i].Str("why")); foreach (var w in f[i].Strs("will")) Console.WriteLine("   → " + w); } }); }
                var x = f[Nth(Arg(L.S("번호", "number")), f.Count)]; Unknown(); if (x.Str("page") != null) throw new Fail("args", x.Str("why")); if (!Ask(string.Join(" · ", x.Strs("will")) + "?")) return 1; var r = (Obj)Pipe("fix.do", new Obj("id", x["id"], "seen", x["seen"])); return Out(r, () => Console.WriteLine(string.Join("\n", r.Sub("act").Strs("did")) + "\n" + L.S("되돌리기: rackup fix undo 1", "Undo: rackup fix undo 1")));
            }
            case "snap":
            {
                var sub = A.Count > 0 ? Arg("") : "list"; if (sub == "take") { var n = A.Count > 0 ? Arg("") : ""; Unknown(); var s = (Obj)Pipe("snap.take", new Obj("name", n)); return Out(s, () => Console.WriteLine(L.S($"찍었습니다: {s.Str("name")} ({s["count"]}가지)", $"Taken: {s.Str("name")} ({s["count"]} items)"))); }
                var l = List(((Obj)Pipe("snap.list"))["items"]); if (sub == "list") { Unknown(); return Out(l, () => { foreach (var x in l) Console.WriteLine($"{DateTimeOffset.FromUnixTimeSeconds(x.Long("t")).LocalDateTime:yyyy-MM-dd HH:mm}  {x.Str("name")}"); }); } if (sub != "diff") throw new Fail("args", "snap [list|take NAME|diff NAME]"); if (l.Count == 0) throw new Fail("gone", L.S("찍어 둔 것이 없습니다. 먼저: rackup snap take", "No snapshots yet. First: rackup snap take")); var name = A.Count > 0 ? Arg("") : null; Unknown(); var a = name == null ? l[0] : l.FirstOrDefault(x => x.Str("name") == name || x.Str("id") == name) ?? throw new Fail("gone", name);
                var d = (Obj)Pipe("snap.diff", new Obj("a", a["id"])); return Out(d, () => { Console.WriteLine($"{a.Str("name")} → {L.S("지금", "now")}: " + L.S($"{d["count"]}가지", $"{d["count"]} differences")); foreach (var g in List(d["groups"])) { Console.WriteLine(g.Str("name")); foreach (var x in List(g["added"])) Console.WriteLine($"  + {x.Str("name")}  {x.Str("v")}"); foreach (var x in List(g["removed"])) Console.WriteLine($"  - {x.Str("name")}  {x.Str("v")}"); foreach (var x in List(g["changed"])) Console.WriteLine($"  ~ {x.Str("name")}  {x.Str("from")} → {x.Str("to")}"); } foreach (var v in List(d["vols"])) Console.WriteLine($"{v.Str("id")}  {U.Size(v.Long("from"))} → {U.Size(v.Long("to"))}"); });
            }
            default: { if (A.Count > 0 && A[0] == "list") A.RemoveAt(0); Unknown(); var l = List(((Obj)Pipe("promise.list"))["items"]); return Out(l, () => { if (l.Count == 0) Console.WriteLine(L.S("약속이 없습니다.", "No promises.")); foreach (var x in l) Console.WriteLine((x.Bool("on") ? x["ok"] is bool b ? b ? "OK " : " ! " : " ? " : " - ") + x.Str("name") + "  " + x.Str("now", "")); }); }
        }
    }
}
