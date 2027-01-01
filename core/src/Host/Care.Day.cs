// 오늘의 PC: 하루를 몇 줄로. 점수를 매기지 않고, 있었던 일과 숫자만 말함. 기록이 없으면 없다고 함
namespace RackUp;

public sealed partial class Care
{
    static readonly string[] Lv = { "good", "info", "warn", "bad" };
    public Obj Today(Ctx c, int back)
    {
        long from = DayStart(back), to = back == 0 ? Now : DayStart(back - 1); var l = new List<Obj>(); void Add(string id, string lv, string text, string page) => l.Add(new Obj("id", id, "level", lv, "text", text, "page", page)); bool today = back == 0;
        if (See(c, "power"))
        {
            var d = Rows(h.PLog.Calendar(back + 1)["days"]).FirstOrDefault(); if (d != null)
            {
                if (d.Int("lost") > 0) Add("lost", "bad", L.S($"PC 가 갑자기 꺼진 적이 {d["lost"]}번 있습니다.", $"The PC went off unexpectedly {(d.Int("lost") == 1 ? "once" : d["lost"] + " times")}."), "power/log");
                if (d.Long("none") * 2 >= d.Long("len")) Add("on", "info", L.S("켜짐 기록이 모자란 날입니다.", "There is little on/off history for this day."), "power/log");
                else { bool all = !today && d.Long("on") >= d.Long("len") - 60; var x = all ? L.S("하루 종일 켜져 있었습니다", "On all day") : L.S($"{U.Dur(d.Long("on"))} 켜져 있{(today ? "습니다" : "었습니다")}", $"On for {U.Dur(d.Long("on"))}"); if (d.Long("sleep") > 600) x += L.S($", 절전 {U.Dur(d.Long("sleep"))}", $", asleep for {U.Dur(d.Long("sleep"))}"); if (d.Int("boots") > 0) x += L.S($". 켜거나 다시 시작한 것은 {d["boots"]}번", $". Started {(d.Int("boots") == 1 ? "once" : d["boots"] + " times")}"); Add("on", "good", x + ".", "power/cal"); }
            }
        }
        if (See(c, "system") && Load(from, to) is { } u)
        {
            Add("load", u.Num("memTop") >= 95 ? "warn" : "good", L.S($"CPU 는 평균 {u["cpu"]}%, 가장 바쁠 때 {u["cpuTop"]}%. 메모리는 평균 {u["mem"]}%, 많을 때 {u["memTop"]}% 를 썼습니다.", $"CPU averaged {u["cpu"]}% with a peak of {u["cpuTop"]}%. Memory averaged {u["mem"]}% with a peak of {u["memTop"]}%."), "home");
            if (u.Num("hot") > 0) Add("heat", u.Num("hot") >= 95 ? "warn" : "good", L.S($"가장 뜨거웠을 때는 {u["hot"]}°C ({u.Str("hotAt")} 무렵, {u.Str("hotOf")}) 입니다.", $"The hottest moment was {u["hot"]}°C (around {u.Str("hotAt")}, {u.Str("hotOf")})."), "home");
        }
        if (See(c, "storage")) foreach (var x in Space(from, to, today)) l.Add(x);
        if (today && See(c, "process", Role.Operate) && h.Cfg.Prog.Bool("usage")) try { var t = Rows(((Obj)h.Progs.Usage(1))["items"]).Where(x => x.Num("cpu") > 60).Take(3).Select(x => x.Str("name")).ToList(); if (t.Count > 0) Add("busy", "info", L.S("가장 바빴던 프로그램: ", "Busiest programs: ") + string.Join(", ", t), "process/usage"); } catch (Fail) { }
        if (See(c, "now")) { var n = h.Now.Events(back + 1, null, 1000).Where(x => x.Str("kind") == "crash" && x.Long("t") >= from && x.Long("t") < to).GroupBy(x => x.Str("name")).ToList(); if (n.Count > 0) Add("crash", "warn", L.S("갑자기 꺼진 앱: ", "Apps that crashed: ") + string.Join(", ", n.Select(g => g.Key + (g.Count() > 1 ? " ×" + g.Count() : ""))), "now/log"); }
        if (See(c, "alert")) { var n = h.Alerts.Recent().Where(x => x.Str("level") is "warn" or "bad" && x.Long("t") >= from && x.Long("t") < to).ToList(); if (n.Count > 0) Add("alert", n.Any(x => x.Str("level") == "bad") ? "bad" : "warn", (n.Count > 1 ? L.S($"알림 {n.Count}개. 가장 최근: ", $"{n.Count} alerts. Latest: ") : L.S("알림: ", "Alert: ")) + n[0].Str("title"), "alert"); }
        if (See(c, "auto"))
        {
            int n = ((IEnumerable<object>)h.Rules.Logs(500)).OfType<Obj>().Count(x => x.Str("kind") is "rule" && !x.Bool("test") && x.Long("t") >= from && x.Long("t") < to), k; lock (_lk) k = _acts.Count(x => x.Str("kind") == "promise" && x.Long("t") >= from && x.Long("t") < to); if (n + k > 0) Add("self", "info", L.S($"정해 둔 대로 RackUp 이 스스로 한 일이 {n + k}번 있습니다.", $"RackUp acted by itself {(n + k == 1 ? "once" : n + k + " times")}, as you set it up."), "auto/log");
            if (today) foreach (var p in Promises().Where(x => x.Bool("on"))) { Keeping s; lock (_lk) _st.TryGetValue(p.Str("id"), out s); if (s?.Ok == false) Add("promise", "warn", L.S($"지금 지켜지지 않는 약속: {p.Str("name")}", $"A promise is not being kept: {p.Str("name")}"), "auto/promise"); }
        }
        if (today && See(c, "care")) { int n = Cards(c).Count(x => x.Level != "info"); if (n > 0) Add("fix", "info", L.S($"바로 고칠 수 있는 것이 {n}가지 있습니다.", $"{n} thing{(n == 1 ? "" : "s")} can be fixed right away."), "care/fix"); }
        if (See(c, "care")) { List<Obj> ns; lock (_lk) ns = _notes.Where(x => x.Long("t") >= from && x.Long("t") < to).OrderBy(x => x.Long("t")).Take(5).ToList(); foreach (var x in ns) Add("note:" + x.Str("id"), "info", L.S("메모: ", "Note: ") + x.Str("text"), "care/moment/" + x["t"]); }
        int bad = l.Count(x => x.Str("level") is "warn" or "bad"); l = l.OrderByDescending(x => Array.IndexOf(Lv, x.Str("level")) >= 2).ToList();
        return new Obj("t", Now, "day", Day(from), "back", back, "level", l.Any(x => x.Str("level") == "bad") ? "bad" : bad > 0 ? "warn" : "good", "head", bad > 0 ? L.S($"살펴볼 것이 {bad}가지 있습니다.", $"{bad} thing{(bad == 1 ? "" : "s")} to look at.") : l.Count == 0 ? L.S("이날의 기록이 없습니다.", "Nothing was recorded that day.") : today ? L.S("별일 없는 하루입니다.", "An uneventful day so far.") : L.S("별일 없던 하루입니다.", "It was an uneventful day."), "lines", l, "forecast", Lab("forecast"));
    }
    /// <summary>그 시간의 평균과 가장 높은 값 (1분마다 적은 것에서). 10분치도 없으면 null</summary>
    Obj Load(long from, long to)
    {
        var p = h.Hist.Points(from, to, false); if (p.Count < 10) return null; double Avg(int i) => p.Where(x => !float.IsNaN(x.v[i])).Select(x => (double)x.v[i]).DefaultIfEmpty(0).Average(); double Top(int i) => p.Where(x => !float.IsNaN(x.v[i])).Select(x => (double)x.v[i]).DefaultIfEmpty(0).Max();
        var o = new Obj("mins", p.Count, "cpu", Math.Round(Avg(0)), "cpuTop", Math.Round(Top(0)), "mem", Math.Round(Avg(1)), "memTop", Math.Round(Top(1)), "hot", 0.0); double c = Top(8), g = Top(9); if (Math.Max(c, g) > 0) { int i = c >= g ? 8 : 9; double m = Math.Max(c, g); o["hot"] = Math.Round(m); o["hotOf"] = i == 8 ? "CPU" : L.S("그래픽", "graphics"); o["hotAt"] = DateTimeOffset.FromUnixTimeSeconds(p.First(x => x.v[i] == (float)m).t).LocalDateTime.ToString("HH:mm"); } return o;
    }
    /// <summary>전날과 견준 남은 공간. 1 GB 넘게 달라진 것만, 거의 찬 것은 언제나</summary>
    List<Obj> Space(long from, long to, bool today)
    {
        Obj a, b; lock (_lk) { b = _days.LastOrDefault(x => x.Long("t") >= from && x.Long("t") < to); a = _days.LastOrDefault(x => x.Long("t") < from); } var r = new List<Obj>(); if (b?.Sub("free") is not { } f) return r;
        foreach (var kv in f) { long n = f.Long(kv.Key), all = b.Sub("all")?.Long(kv.Key) ?? 0; double pct = all > 0 ? 100.0 * n / all : 100; long? was = a?.Sub("free")?.Has(kv.Key) == true && from - a.Long("t") < 3 * 86400 ? a.Sub("free").Long(kv.Key) : null; long df = was is { } w ? n - w : 0; if (Math.Abs(df) < 1L << 30 && pct >= 10) continue; var x = L.S($"{kv.Key} 에 {U.Size(n)} 남{(today ? "아 있습니다" : "았습니다")}", $"{U.Size(n)} free on {kv.Key}"); if (Math.Abs(df) >= 1L << 30) x += L.S($" (전날보다 {U.Size(Math.Abs(df))} {(df < 0 ? "줄었음" : "늘었음")})", $" ({U.Size(Math.Abs(df))} {(df < 0 ? "less" : "more")} than the day before)"); r.Add(new Obj("id", "space:" + kv.Key, "level", pct < 10 ? "warn" : "good", "text", x + ".", "page", "storage")); } return r;
    }
}
