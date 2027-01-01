// 상태 수집: 보는 사람이 있으면 1초마다, 없으면 15초마다. 마지막 값과 그래프용 기록(자체 링 파일)을 가짐
using System.Runtime.InteropServices;

namespace RackUp;

public sealed class Collector : IDisposable
{
    readonly Host _h; IStats _st; Thread _t; volatile bool _stop; readonly object _lk = new(); readonly AutoResetEvent _wake = new(false);
    public Obj Last; public int Viewers, ProcViewers; public event Action<Obj> Stats; public event Action<List<Obj>> ProcsTick;
    List<Obj> _procs; long _procsAt;
    public Collector(Host h) { _h = h; }
    IStats St { get { lock (_lk) return _st ??= Demo.On ? new Demo.Stats() : App.Win ? new Win.WStats() : new Lin.LStats(); } }
    public Obj SampleNow() { var s = St.Sample(); if (s.Sub("cpu").Num("pct") == 0) { Thread.Sleep(250); s = St.Sample(); } return Last = s; }
    public List<Obj> Procs()
    {
        lock (_lk)
        {
            if (_procs != null && Environment.TickCount64 - _procsAt < 900) return _procs;
            if (Demo.On) return _procs = Demo.Procs(); var g = (_st as Win.WStats)?.GpuByPid; _procs = App.Win ? Win.WProcs.List(g) : Lin.LProcs.List(); _procsAt = Environment.TickCount64; return _procs;
        }
    }
    /// <summary>다음 Procs() 는 새로 읽게 (방금 켜거나 끈 뒤)</summary>
    public void Stale() { lock (_lk) _procs = null; }
    public void Wake() => _wake.Set(); long _look;
    /// <summary>이 PC 의 창이 보고 있음: 몇 초 동안 자주</summary>
    public void Looking() { bool was = Environment.TickCount64 < _look; _look = Environment.TickCount64 + 6000; if (!was) _wake.Set(); }
    public void Start()
    {
        _t = new Thread(() =>
        {
            int n = 0; long lastHist = 0;
            while (!_stop)
            {
                long t0 = Environment.TickCount64;
                try
                {
                    var s = St.Sample(); Last = s; if (U.Now - lastHist >= 10 || Viewers > 0) { _h.Hist?.Add(s); lastHist = U.Now; } Stats?.Invoke(s);
                    if (ProcViewers > 0 && n % 2 == 0) ProcsTick?.Invoke(Procs()); _h.Alerts?.Tick(s); _h.Rules?.Look(s); _h.Care?.Look(s); n++;
                }
                catch (Exception ex) { if (n++ % 60 == 0) Log.Write("collect: " + ex.Message); }
                int wait = Viewers > 0 || ProcViewers > 0 || Environment.TickCount64 < _look ? 1000 : !App.Win && Lin.LPower.OnBattery ? 60000 : 15000; _wake.WaitOne(Math.Max(50, wait - (int)(Environment.TickCount64 - t0)));
            }
        }) { IsBackground = true, Name = "collect", Priority = ThreadPriority.BelowNormal }; _t.Start();
    }
    public void Dispose() { _stop = true; _wake.Set(); _t?.Join(3000); _st?.Dispose(); }
}

/// <summary>그래프 기록: 고정 크기 링 파일 하나 (분 7일 · 15분 1년 + 최근 10분은 메모리). 값은 float, 빈칸은 NaN</summary>
public sealed class History : IDisposable
{
    public static readonly string[] Keys = { "cpu", "mem", "gpu", "vram", "diskR", "diskW", "netR", "netW", "cpuT", "gpuT" };
    const int Min = 7 * 1440, Qtr = 366 * 96, Rec = 4 + 4 * 10, Head = 16; readonly FileStream _f; readonly object _lk = new();
    readonly Queue<(long t, float[] v)> _live = new(); long _curMin, _curQ; float[] _sumM = new float[10], _sumQ = new float[10]; int[] _cM = new int[10], _cQ = new int[10];
    public History(string path)
    {
        try
        {
            _f = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read); long want = Head + (long)(Min + Qtr) * Rec; var h = new byte[Head]; if (_f.Length == want) { _f.ReadExactly(h); if (BitConverter.ToInt32(h) == 0x484E4D31) return; }
            _f.SetLength(0); _f.SetLength(want); _f.Position = 0; BitConverter.GetBytes(0x484E4D31).CopyTo(h, 0); _f.Write(h); _f.Flush();
        }
        catch (Exception ex) { Log.Write("history: " + ex.Message); _f = null; }
    }
    static float[] Row(Obj s)
    {
        var g = s["gpu"] as List<object>; var g0 = g?.OfType<Obj>().FirstOrDefault(); float F(Obj o, string k) => o != null && o.Has(k) ? (float)o.Num(k) : float.NaN;
        return new[] { F(s.Sub("cpu"), "pct"), F(s.Sub("mem"), "pct"), F(g0, "pct"), g0 != null && g0.Num("memTotal") > 0 ? (float)(100 * g0.Num("memUsed") / g0.Num("memTotal")) : float.NaN, F(s.Sub("disk"), "read"), F(s.Sub("disk"), "write"), F(s.Sub("net"), "rx"), F(s.Sub("net"), "tx"), F(s.Sub("cpu"), "temp"), F(g0, "temp") };
    }
    public void Add(Obj s) => Add(s.Long("t"), Row(s));
    public void Add(long t, float[] v)
    {
        lock (_lk)
        {
            _live.Enqueue((t, v)); while (_live.Count > 0 && _live.Peek().t < t - 600) _live.Dequeue(); long m = t / 60, q = t / 900;
            if (_curMin != 0 && m != _curMin) { Put(0, Min, _curMin, _sumM, _cM); Array.Clear(_sumM); Array.Clear(_cM); } if (_curQ != 0 && q != _curQ) { Put(Min, Qtr, _curQ, _sumQ, _cQ); Array.Clear(_sumQ); Array.Clear(_cQ); } _curMin = m; _curQ = q;
            for (int i = 0; i < 10; i++) if (!float.IsNaN(v[i])) { _sumM[i] += v[i]; _cM[i]++; _sumQ[i] += v[i]; _cQ[i]++; }
        }
    }
    void Put(int at, int n, long slot, float[] sum, int[] c)
    {
        if (_f == null) return; var b = new byte[Rec]; BitConverter.GetBytes((uint)slot).CopyTo(b, 0); for (int i = 0; i < 10; i++) BitConverter.GetBytes(c[i] > 0 ? sum[i] / c[i] : float.NaN).CopyTo(b, 4 + i * 4); try { _f.Position = Head + (at + slot % n) * (long)Rec; _f.Write(b); _f.Flush(); } catch { }
    }
    /// <summary>적힌 그대로의 값들 (오래된 것부터). qtr = 15분마다 1년치, 아니면 1분마다 7일치</summary>
    public List<(long t, float[] v)> Points(long from, long to, bool qtr)
    {
        var r = new List<(long, float[])>(); int unit = qtr ? 900 : 60, n = qtr ? Qtr : Min, at = qtr ? Min : 0; if (_f == null) return r; var all = new byte[(long)n * Rec]; lock (_lk) { _f.Position = Head + at * (long)Rec; _f.ReadExactly(all); }
        for (long slot = Math.Max(from / unit, to / unit - n + 1); slot <= to / unit; slot++) { int o = (int)(slot % n) * Rec; if (BitConverter.ToUInt32(all, o) != (uint)slot) continue; var v = new float[10]; for (int i = 0; i < 10; i++) v[i] = BitConverter.ToSingle(all, o + 4 + i * 4); r.Add((slot * unit, v)); } return r;
    }
    /// <summary>방금 몇 초 동안의 값들</summary>
    public List<float[]> Recent(int secs) { long t = U.Now - secs; lock (_lk) return _live.Where(x => x.t >= t).Select(x => x.v).ToList(); }
    /// <summary>range: 10m · 1h · 6h · 24h · 7d · 30d · 1y → {t0, step, series:{키:[…]}} (최대 약 700점)</summary>
    public Obj Read(string range, List<string> keys)
    {
        var ks = keys.Count == 0 ? Keys : Keys.Where(keys.Contains).ToArray(); long now = U.Now; var ser = new Obj();
        lock (_lk)
        {
            if (range == "10m") { var l = _live.Where(x => x.t > now - 600).ToList(); foreach (var k in ks) { int i = Array.IndexOf(Keys, k); var a = new object[120]; foreach (var g in l.GroupBy(x => (x.t - (now - 600)) / 5)) if (g.Key is >= 0 and < 120) { var v = g.Select(x => x.v[i]).Where(x => !float.IsNaN(x)).ToList(); if (v.Count > 0) a[g.Key] = Math.Round(v.Average(), 1); } ser[k] = a; } return new Obj("t0", now - 600, "step", 5, "series", ser); }
            var (span, qtr, per) = range switch { "1h" => (3600, false, 1), "6h" => (21600, false, 1), "24h" => (86400, false, 3), "7d" => (604800, false, 15), "30d" => (2592000, true, 4), "1y" => (31536000, true, 48), _ => throw new Fail("args", "range") };
            int unit = qtr ? 900 : 60, n = qtr ? Qtr : Min, at = qtr ? Min : 0, cnt = span / unit / per; long first = now / unit - (long)cnt * per + 1; var arr = ks.ToDictionary(k => k, _ => new object[cnt]); if (_f == null) return new Obj("t0", first * unit, "step", unit * per, "series", ser);
            var all = new byte[(long)n * Rec]; _f.Position = Head + at * (long)Rec; _f.ReadExactly(all);
            for (int p = 0; p < cnt; p++)
            {
                var sum = new double[10]; var c = new int[10]; for (int x = 0; x < per; x++) { long slot = first + (long)p * per + x; int o = (int)(slot % n) * Rec; if (BitConverter.ToUInt32(all, o) != (uint)slot) continue; for (int i = 0; i < 10; i++) { float v = BitConverter.ToSingle(all, o + 4 + i * 4); if (!float.IsNaN(v)) { sum[i] += v; c[i]++; } } }
                foreach (var k in ks) { int i = Array.IndexOf(Keys, k); if (c[i] > 0) arr[k][p] = Math.Round(sum[i] / c[i], 1); }
            }
            foreach (var k in ks) ser[k] = arr[k]; return new Obj("t0", first * unit, "step", unit * per, "series", ser);
        }
    }
    public void Dispose() { lock (_lk) { if (_curMin != 0) Put(0, Min, _curMin, _sumM, _cM); if (_curQ != 0) Put(Min, Qtr, _curQ, _sumQ, _cQ); _f?.Dispose(); } }
}
