// 고장 예보(실험): 날마다 적은 숫자의 흐름으로 어림. 언제나 '추정'이라고 말하고, 무엇을 며칠치 보고 셌는지 함께 줌.
//  모자란 자료로는 아무 말도 하지 않음. 디스크가 스스로 나쁘다고 하는 것은 예보가 아니라 알림(Alerts)의 일.
namespace RackUp;

public sealed partial class Care
{
    const int MinDays = 7;
    /// <summary>가운데 기울기(Theil–Sen): 하루 튀는 값에 끌려가지 않음. x = 날</summary>
    public static (double rate, double at0, double lo, double hi) Trend(List<(double x, double y)> p)
    {
        var s = new List<double>(); for (int i = 0; i < p.Count; i++) for (int j = i + 1; j < p.Count; j++) if (p[j].x - p[i].x > 0.5) s.Add((p[j].y - p[i].y) / (p[j].x - p[i].x)); if (s.Count == 0) return (0, p.Count > 0 ? p[^1].y : 0, 0, 0); s.Sort(); double m = s[s.Count / 2]; var b = p.Select(q => q.y - m * q.x).Order().ToList(); return (m, b[b.Count / 2], s[s.Count / 4], s[s.Count * 3 / 4]);
    }
    /// <summary>두 때의 날짜가 며칠 떨어졌는지. 적은 시각은 날마다 다르므로 지난 초가 아니라 날짜로 셈 (저녁 → 다음 날 아침도 하루)</summary>
    static int Gap(long a, long b) { static DateTime D(long t) => DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime.Date; return (int)Math.Round((D(b) - D(a)).TotalDays); }
    static List<object> Dots(List<(double x, double y)> p, long t0) { int k = Math.Max(1, p.Count / 60); return p.Where((_, i) => i % k == 0 || i == p.Count - 1).Select(q => (object)new List<object> { t0 + (long)(q.x * 86400), Math.Round(q.y, 2) }).ToList(); }
    static string Around(double days) => days < 14 ? L.S($"{Math.Max(1, Math.Round(days)):0}일쯤", $"about {Math.Max(1, Math.Round(days)):0} days") : days < 70 ? L.S($"{days / 7:0}주쯤", $"about {days / 7:0} weeks") : days < 700 ? L.S($"{days / 30.4:0}달쯤", $"about {days / 30.4:0} months") : L.S("2년 넘게", "more than two years");
    static string Sure(int days, double lo, double hi) => days < 21 ? "low" : lo * hi > 0 && Math.Max(Math.Abs(lo), Math.Abs(hi)) < 3 * Math.Min(Math.Abs(lo), Math.Abs(hi)) && days >= 30 ? "high" : "mid";
    public object Forecast(Ctx c)
    {
        NeedLab(h, "forecast"); List<Obj> ds; lock (_lk) ds = _days.TakeLast(120).ToList(); var r = new List<object>(); int have = ds.Count == 0 ? 0 : Gap(ds[0].Long("t"), ds[^1].Long("t")) + 1; long t0 = ds.Count > 0 ? ds[0].Long("t") : Now;
        void Add(string id, string title, string text, string basis, string sure, List<object> pts, string unit, string page, bool note) => r.Add(new Obj("id", id, "title", title, "text", text, "basis", basis, "sure", sure, "points", pts, "unit", unit, "page", page, "note", note));
        if (See(c, "storage"))
        {
            // 남은 공간: 최근 60일. 줄고 있을 때만 날짜를 말함
            foreach (var v in ds.Count == 0 ? new List<string>() : ds[^1].Sub("free")?.Keys.ToList() ?? new())
            {
                var p = ds.Where(d => d.Long("t") > Now - 60 * 86400L && d.Sub("free")?.Has(v) == true).Select(d => ((double)Gap(t0, d.Long("t")), d.Sub("free").Num(v) / (1L << 30))).ToList(); if (p.Count < MinDays || p[^1].Item1 - p[0].Item1 < MinDays - 1) continue; var (m, _, lo, hi) = Trend(p); double now = p[^1].Item2; int n = (int)Math.Round(p[^1].Item1 - p[0].Item1) + 1; var basis = L.S($"최근 {n}일 가운데 {p.Count}일의 남은 공간", $"free space on {p.Count} of the last {n} days"); double left = m < 0 ? now / -m : -1;
                if (m < -0.05 && left < 730) { double a = lo < 0 ? now / -lo : left, b = hi < 0 ? now / -hi : -1; Add("vol:" + v, L.S($"{v} 남은 공간", $"Free space on {v}"), L.S($"지금처럼 줄면 {Around(left)} 뒤에 가득 찹니다. ", $"At this pace it fills up in {Around(left)}. ") + (b > 0 && Around(a) != Around(b) ? L.S($"{Around(a)}에서 {Around(b)} 사이로 봅니다. ", $"Anywhere from {Around(a)} to {Around(b)} would fit the data. ") : "") + L.S($"하루에 {-m:0.0} GB 씩 줄고 있습니다.", $"It shrinks by {-m:0.0} GB a day."), basis, Sure(n, lo, hi), Dots(p, t0), "GB", "storage", left < 60); }
                else Add("vol:" + v, L.S($"{v} 남은 공간", $"Free space on {v}"), L.S("눈에 띄게 줄고 있지 않습니다.", "It is not shrinking noticeably."), basis, Sure(n, 1, 1), Dots(p, t0), "GB", "storage", false);
            }
            foreach (var id in ds.SelectMany(d => Rows(d.List("disks"))).Select(x => x.Str("id")).Distinct().ToList())
            {
                List<(double x, double y)> S(string k) => ds.Select(d => (d, o: Rows(d.List("disks")).FirstOrDefault(x => x.Str("id") == id))).Where(x => x.o?.Has(k) == true).Select(x => ((double)Gap(t0, x.d.Long("t")), x.o.Num(k))).ToList(); var name = ds.SelectMany(d => Rows(d.List("disks"))).First(x => x.Str("id") == id).Str("model", id); var w = S("wear"); int n;
                if (w.Count >= MinDays && (n = (int)(w[^1].x - w[0].x) + 1) >= MinDays) { double up = w[^1].y - w[0].y; var b = L.S($"{n}일 동안 디스크가 스스로 말한 닳은 정도 ({w[0].y:0}% → {w[^1].y:0}%)", $"wear the drive itself reported over {n} days ({w[0].y:0}% → {w[^1].y:0}%)"); Add("wear:" + id, name, up <= 0 ? L.S($"닳은 정도는 {w[^1].y:0}% 이고 그동안 달라지지 않았습니다.", $"Wear is {w[^1].y:0}% and has not changed in that time.") : L.S($"닳은 정도는 {w[^1].y:0}% 입니다. 지금처럼 쓰면 보증된 양을 다 쓰기까지 {Around((100 - w[^1].y) / (up / n))} 남았습니다. 다 써도 바로 고장 나는 것은 아닙니다.", $"Wear is {w[^1].y:0}%. At this pace its rated endurance lasts {Around((100 - w[^1].y) / (up / n))}. Reaching it does not mean it fails right away."), b, up <= 0 ? Sure(n, 1, 1) : n >= 60 ? "mid" : "low", Dots(w, t0), "%", "storage", false); }
                foreach (var (k, ko, en) in new[] { ("realloc", "바꿔 쓴 섹터", "Reallocated sectors"), ("pending", "읽기 어려운 섹터", "Pending sectors"), ("errors", "디스크가 센 오류", "Errors the drive counted") }) { var p = S(k); if (p.Count < MinDays || (n = (int)(p[^1].x - p[0].x) + 1) < MinDays || p[^1].y <= p[0].y) continue; Add(k + ":" + id, name + " · " + L.S(ko, en), L.S($"{p[0].y:0}개에서 {p[^1].y:0}개로 늘었습니다. 늘고 있는 디스크는 바꿀 때가 다가온 경우가 많습니다. 중요한 파일이 다른 곳에도 있는지 확인해 두면 좋습니다.", $"It went from {p[0].y:0} to {p[^1].y:0}. A drive where this grows is often nearing replacement. It is a good time to check that important files also exist elsewhere."), L.S($"{n}일 동안 디스크가 스스로 말한 숫자 {p.Count}개", $"{p.Count} readings from the drive over {n} days"), n >= 30 ? "mid" : "low", Dots(p, t0), "", "storage", true); }
            }
        }
        if (See(c, "system") && Heat() is { } ht) r.Add(ht); return new Obj("have", have, "need", MinDays, "items", r.OfType<Obj>().OrderByDescending(x => x.Bool("note")).Cast<object>().ToList());
    }
    /// <summary>비슷하게 바쁠 때(CPU 10 ~ 50%)의 온도를 최근 2주와 두세 달 전으로 견줌. 6도 넘게 오르면 말함</summary>
    Obj Heat()
    {
        if (Demo.On) return HeatOf(Enumerable.Range(0, 90).SelectMany(d => Enumerable.Range(0, 40).Select(i => (Now - 86400L * (90 - d) + i * 900, 20f + i % 20, 51f + d * 0.09f + i % 5))).ToList()); return HeatOf(h.Hist.Points(Now - 100 * 86400L, Now, true).Where(x => !float.IsNaN(x.v[8]) && !float.IsNaN(x.v[0])).Select(x => (x.t, x.v[0], x.v[8])).ToList());
    }
    static Obj HeatOf(List<(long t, float cpu, float temp)> all)
    {
        var p = all.Where(x => x.cpu is >= 10 and <= 50 && x.temp > 0).ToList(); double Mid(IEnumerable<(long t, float cpu, float temp)> l) { var s = l.Select(x => (double)x.temp).Order().ToList(); return s[s.Count / 2]; } var a = p.Where(x => x.t < Now - 45 * 86400L).ToList(); var b = p.Where(x => x.t > Now - 14 * 86400L).ToList(); if (a.Count < 96 || b.Count < 96) return null; double x0 = Mid(a), x1 = Mid(b); bool up = x1 - x0 >= 6;
        return new Obj("id", "heat", "title", L.S("비슷하게 쓸 때의 CPU 온도", "CPU temperature at similar load"), "text", up ? L.S($"예전에는 {x0:0}°C, 요즘은 {x1:0}°C 입니다. 먼지가 쌓였거나 팬이 약해졌을 때 이렇게 오르기도 하고, 계절 탓일 수도 있습니다.", $"It used to be {x0:0} °C and is {x1:0} °C lately. Dust or a weaker fan can do this, and so can the season.") : L.S($"예전 {x0:0}°C, 요즘 {x1:0}°C 로 크게 다르지 않습니다.", $"{x0:0} °C before and {x1:0} °C lately, not much different."), "basis", L.S($"CPU 를 10 ~ 50% 쓸 때의 온도 {a.Count + b.Count}개 (45 ~ 100일 전과 최근 14일)", $"{a.Count + b.Count} readings at 10 to 50% CPU load (45 to 100 days ago and the last 14 days)"), "sure", a.Count > 500 && b.Count > 500 ? "mid" : "low", "points", p.GroupBy(x => x.t / 86400).Select(g => (object)new List<object> { g.Key * 86400 + 43200, Math.Round(Mid(g), 1) }).ToList(), "unit", "°C", "page", "home", "note", up);
    }
}
