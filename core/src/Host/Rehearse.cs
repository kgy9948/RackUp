// 연습(실험): 규칙이나 약속을 지난 기록에 대 보고, 있었다면 언제 움직였을지 셈. 아무것도 하지 않고, 기록에 없는 것은 셀 수 없다고 말함.
//  함께, 약속(Care)이 규칙의 할 일을 빌려 쓰는 문.
using System.Globalization;

namespace RackUp;

public sealed partial class Rules
{
    public (string note, bool already, Obj undo) Do1(Obj s, string by) => Do(s, by, null);
    public string Say(Obj s) => Text(s);
    public void Note(Obj o) => Log_(o);
    /// <summary>프로그램 · 앱을 다루는 일에는 그 권한이 따로 있어야 함</summary>
    public static void Allowed(Ctx c, Obj s) { if (s.Str("do") == "prog" && !Progs.May(c)) throw new Fail("forbidden", L.S("프로그램을 다루는 일에는 '프로그램' 권한도 있어야 합니다.", "Steps that manage programs also need the program permission.")); if (s.Str("do") == "app" && !NowApps.May(c)) throw new Fail("forbidden", L.S("앱을 다루는 일에는 '앱' 권한도 있어야 합니다.", "Steps that control apps also need the app permission.")); }

    public object Rehearse(Ctx c, Obj a)
    {
        if (!h.Cfg.Labs.Bool("rehearse")) throw new Fail("labs_off", L.S("설정 › LABS 에서 ‘연습’을 켜면 쓸 수 있습니다.", "Turn on “Rehearsal” in Settings › LABS to use this.")); May(c); if (a.Str("promise") is { } pid) return h.Care.Rehearse(pid);
        var r = One("rules", a.Str("id")); var w = r.Sub("when"); var on = w.Str("on"); long now = U.Now; var hits = new List<(long t, string body)>(); long from = now - 7 * 86400; string basis = null, no = null;
        switch (on)
        {
            case "cpu": case "mem": { int i = on == "cpu" ? 0 : 1; var p = h.Hist.Points(from, now, false).Select(x => (x.t, (double)x.v[i])).ToList(); if (p.Count == 0) no = ""; else { from = p[0].Item1; hits = Over(p, w.Int("pct"), w.Int("mins") * 60, 5).Select(x => (x.t, $"{x.v:0}%")).ToList(); basis = L.S("1분마다 적어 둔 평균값으로 셌습니다. 1분 안에 오르내린 것은 보이지 않습니다.", "Based on one-minute averages, so shorter spikes are not seen."); } break; }
            case "disk": { var d = h.Care.DiskDays(w.Str("vol", "")); if (d.Count == 0) no = ""; else { from = d.Min(x => x.t); bool was = false; foreach (var g in d.GroupBy(x => x.t).OrderBy(x => x.Key)) { var full = g.Where(x => x.pct >= w.Int("pct") - (was ? 2 : 0)).ToList(); if (full.Count > 0 && !was) hits.Add((g.Key, string.Join(", ", full.Select(x => $"{x.vol} {x.pct:0}%")))); was = full.Count > 0; } basis = L.S("하루에 하나씩 적어 둔 남은 공간으로 셌습니다.", "Based on free space recorded once a day."); } break; }
            case "time": { from = now - 14 * 86400; var l = h.PLog.State(30, false).List("entries").OfType<Obj>().OrderBy(x => x.Long("t")).ToList(); if (l.Count > 0) from = Math.Max(from, l[0].Long("t")); var days = w.List("days"); int off = 0; for (int i = 14; i >= 0; i--) { var d = DateTime.Today.AddDays(-i); var at = d + TimeOnly.ParseExact(w.Str("at"), "HH:mm", CultureInfo.InvariantCulture).ToTimeSpan(); long t = U.Unix(DateTime.SpecifyKind(at, DateTimeKind.Local)); if (t < from || t > now || days.Count > 0 && !days.Any(x => Convert.ToInt32(x) == (int)d.DayOfWeek)) continue; if (l.LastOrDefault(x => x.Long("t") <= t)?.Str("kind") is "off" or "lost" or "sleep") off++; else hits.Add((t, "")); } basis = off > 0 ? L.S($"PC 가 꺼져 있거나 절전이라 지나갔을 때가 {off}번 있습니다.", $"{off} more would have been missed because the PC was off or asleep.") : L.S("PC 가 켜져 있던 때만 셌습니다.", "Only counts times when the PC was on."); break; }
            case "pc": { from = now - 30 * 86400; foreach (var x in h.PLog.State(30, false).List("entries").OfType<Obj>().Where(x => x.Str("kind") == "on").Reverse()) { var st = x.Str("after") == "lost" ? "lost" : x.Str("after") == "restart" ? "restart" : "on"; if (w.Str("state") == "any" || w.Str("state") == st) hits.Add((x.Long("t"), x.Str("text"))); } basis = L.S("켜짐 · 꺼짐 기록 30일로 셌습니다.", "Based on 30 days of on and off history."); break; }
            case "peer": { from = now - 30 * 86400; foreach (var p in h.Peers.List(false).Where(p => w.Str("pc") == "" || p.Str("id") == w.Str("pc"))) foreach (var x in p.List("hist").OfType<Obj>().Where(x => x.Long("t") >= from)) { var k = x.Str("kind") is "wake" or "back" ? "on" : x.Str("kind"); if (k == w.Str("state")) hits.Add((x.Long("t"), p.Str("name"))); } hits.Sort(); basis = L.S("다른 PC 마다 남아 있는 최근 기록으로 셌습니다.", "Based on the recent history kept for each PC."); break; }
            case "spot": { from = now - 30 * 86400; foreach (var x in h.Spots.Past(w.Str("spot")).Where(x => x.Str("kind") == w.Str("state") && x.Long("t") >= from).OrderBy(x => x.Long("t"))) hits.Add((x.Long("t"), x.Str("text"))); basis = L.S("지켜본 곳마다 남아 있는 끊긴 기록으로 셌습니다.", "Based on the outages kept for each watched place."); break; }
            case "app.stop": case "app.start": { from = now - 14 * 86400; foreach (var x in h.Now.Events(14, w.Str("app"), 1000).AsEnumerable().Reverse()) if (on == "app.start" ? x.Str("kind") == "start" : x.Str("kind") == "crash" || !w.Bool("crash") && x.Str("kind") == "stop") hits.Add((x.Long("t"), x.Str("text"))); basis = L.S("앱이 켜지고 꺼진 14일 기록으로 셌습니다.", "Based on 14 days of app starts and closes."); break; }
            default: no = L.S("이 조건은 지난 기록을 남기지 않아 연습할 수 없습니다. ‘시험’으로 한 번 해 볼 수 있습니다.", "Nothing is recorded for this trigger, so it cannot be rehearsed. You can use Test instead."); break;
        }
        return Report(r.Str("name"), Text2(w), hits, r.Int("max", 3), from, basis, no == "" ? L.S("아직 쌓인 기록이 없습니다. 하루쯤 뒤에 다시 해 보세요.", "Nothing recorded yet. Try again in a day or so.") : no, r.List("steps").OfType<Obj>().Select(Text));
    }
    /// <summary>찾은 때들에 '한 시간에 몇 번까지'를 대어, 했을 것과 쉬었을 것을 나눔</summary>
    public static Obj Report(string name, string when, List<(long t, string body)> hits, int max, long from, string basis, string no, IEnumerable<string> steps)
    {
        var runs = new List<long>(); var l = new List<object>(); int act = 0, rest = 0; foreach (var (t, b) in hits) { runs.RemoveAll(x => t - x >= 3600); bool ok = runs.Count < max; if (ok) { runs.Add(t); act++; } else rest++; l.Add(new Obj("t", t, "body", b, "act", ok)); }
        l.Reverse(); return new Obj("name", name, "when", when, "from", from, "days", Math.Round((U.Now - from) / 86400.0, 1), "can", no == null, "why", no, "basis", basis, "act", act, "rest", rest, "steps", steps.Cast<object>().ToList(), "hits", l.Take(100).ToList());
    }
    /// <summary>값이 한도 이상으로 그 시간만큼 이어진 때들. 3분 넘게 빈 곳이 있으면 처음부터 다시 셈. down 만큼 내려와야 다음 것을 셈</summary>
    public static List<(long t, double v)> Over(List<(long t, double v)> p, double lim, int secs, double down)
    {
        var r = new List<(long, double)>(); long hold = 0, prev = 0; bool was = false; foreach (var (t, v) in p) { if (prev > 0 && t - prev > 180) { hold = 0; was = false; } prev = t; if (double.IsNaN(v)) continue; if (v < lim) { hold = 0; if (v < lim - down) was = false; continue; } if (hold == 0) hold = t; if (t - hold >= secs && !was) { was = true; r.Add((t, v)); } } return r;
    }
}

public sealed partial class Care
{
    /// <summary>날마다 적은 드라이브의 찬 비율. vol 이 비면 모두</summary>
    public List<(long t, string vol, double pct, double gb)> DiskDays(string vol) { var r = new List<(long, string, double, double)>(); lock (_lk) foreach (var d in _days) if (d.Sub("free") is { } f) foreach (var k in f) { double all = d.Sub("all")?.Num(k.Key) ?? 0; if (all > 0 && (vol == "" || vol == k.Key)) r.Add((d.Long("t"), k.Key, 100 * (all - f.Num(k.Key)) / all, f.Num(k.Key) / (1L << 30))); } return r; }
    public object Rehearse(string id)
    {
        var p = Promises().FirstOrDefault(x => x.Str("id") == id) ?? throw new Fail("gone", L.S("그 약속이 없습니다.", "No such promise.")); long now = Now, from = now - 7 * 86400; var hits = new List<(long, string)>(); string no = null, basis = null; const string None = "";
        switch (p.Str("kind"))
        {
            case "disk": { var d = DiskDays(p.Str("vol")); if (d.Count == 0) { no = None; break; } from = d.Min(x => x.t); bool bad = false; foreach (var x in d) { double lim = p.Int("gb") + (bad ? Math.Min(2, p.Int("gb") * 0.05) : 0); if (x.gb < lim && !bad) { bad = true; hits.Add((x.t, L.S($"{x.gb:0.#} GB 남음", $"{x.gb:0.#} GB free"))); } else if (x.gb >= lim) bad = false; } basis = L.S("하루에 하나씩 적어 둔 남은 공간으로 셌습니다.", "Based on free space recorded once a day."); break; }
            case "temp": case "mem": { bool m = p.Str("kind") == "mem"; var l = h.Hist.Points(from, now, false).Select(x => (x.t, m ? x.v[1] : float.IsNaN(x.v[8]) ? x.v[9] : float.IsNaN(x.v[9]) ? x.v[8] : Math.Max(x.v[8], x.v[9]))).Select(x => (x.t, (double)x.Item2)).Where(x => !double.IsNaN(x.Item2)).ToList(); if (l.Count == 0) { no = None; break; } from = l[0].t; hits = Rules.Over(l, p.Int(m ? "pct" : "c") + 0.001, p.Int("mins") * 60, 3).Select(x => (x.t, m ? $"{x.v:0}%" : $"{x.v:0}°C")).ToList(); basis = L.S("1분마다 적어 둔 평균값으로 셌습니다. 1분 안에 오르내린 것은 보이지 않습니다.", "Based on one-minute averages, so shorter spikes are not seen."); break; }
            case "up": { from = now - 90 * 86400L; var e = h.PLog.State(90, false).List("entries").OfType<Obj>().Where(x => x.Str("kind") == "on").Select(x => x.Long("t")).Order().ToList(); if (e.Count == 0) { no = None; break; } from = Math.Max(from, e[0]); for (int i = 0; i < e.Count; i++) { long end = i + 1 < e.Count ? e[i + 1] : now, lim = e[i] + p.Int("days") * 86400L; if (lim < end) hits.Add((lim, L.S($"켜진 지 {p["days"]}일", $"up for {p["days"]} days"))); } basis = L.S("켜짐 · 꺼짐 기록으로 셌습니다.", "Based on the on and off history."); break; }
            default: no = L.S("이 약속은 지난 기록을 남기지 않아 연습할 수 없습니다.", "Nothing is recorded for this promise, so it cannot be rehearsed."); break;
        }
        return Rules.Report(p.Str("name"), Text(p), hits, p.Int("max", 2), from, basis, no == None ? L.S("아직 쌓인 기록이 없습니다. 하루쯤 뒤에 다시 해 보세요.", "Nothing recorded yet. Try again in a day or so.") : no, Rows(p.List("steps")).Select(Say));
    }
}
