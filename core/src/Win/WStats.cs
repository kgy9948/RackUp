// 실시간 상태 (Windows): CPU 코어별 · 메모리 · GPU · 디스크 · 네트워크 · 온도. 커널 드라이버 없이 읽을 수 있는 것만.
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace RackUp.Win;

public sealed unsafe class WStats : IStats
{
    [StructLayout(LayoutKind.Sequential)] struct MEMSTAT { public uint len, load; public ulong tp, ap, tpf, apf, tv, av, aev; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(MEMSTAT* m);
    [StructLayout(LayoutKind.Sequential)] struct PERF { public uint cb; public nuint CommitTotal, CommitLimit, CommitPeak, PhysTotal, PhysAvail, Cache, KTotal, KPaged, KNon, Page; public uint Handles, Procs, Threads; }
    [DllImport("psapi.dll")] static extern bool GetPerformanceInfo(PERF* p, int size);
    [StructLayout(LayoutKind.Sequential)] struct PWR { public byte Ac, Bat, Pct, Sys; public int Life, Full; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(PWR* p);
    [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

    readonly N.Counters _pdh = new(); readonly N.Counters _slow = new();
    long[] _pt, _pi; long _lastTick; readonly Dictionary<string, (long rx, long tx)> _net = new();
    readonly Nvml _nv = Nvml.Open(); readonly Adl _amd = Adl.Open(); static readonly int BaseMhz = WHw.CpuBaseMhz();
    int _n; List<(string name, double val)> _therm = new(); List<Obj> _gpuStatic;

    public WStats()
    {
        _pdh.Add("perf", @"\Processor Information(_Total)\% Processor Performance");
        _pdh.Add("dr", @"\PhysicalDisk(*)\Disk Read Bytes/sec"); _pdh.Add("dw", @"\PhysicalDisk(*)\Disk Write Bytes/sec"); _pdh.Add("di", @"\PhysicalDisk(*)\% Idle Time");
        _pdh.Add("ge", @"\GPU Engine(*)\Utilization Percentage"); _pdh.Add("gm", @"\GPU Adapter Memory(*)\Dedicated Usage"); _pdh.Add("gpm", @"\GPU Process Memory(*)\Dedicated Usage");
        _slow.Add("tz", @"\Thermal Zone Information(*)\Temperature");
        _pdh.Collect();
    }

    /// <summary>pid → GPU 사용률 % · 전용 메모리 (프로세스 목록에서 씀)</summary>
    public Dictionary<int, (double pct, long mem)> GpuByPid = new();

    static int Pid(string inst) { int i = inst.IndexOf("pid_", StringComparison.Ordinal); if (i < 0) return -1; int v = 0; for (i += 4; i < inst.Length && char.IsAsciiDigit(inst[i]); i++) v = v * 10 + inst[i] - '0'; return v; }
    static string Part(string inst, string key, string end) { int i = inst.IndexOf(key, StringComparison.Ordinal); if (i < 0) return ""; i += key.Length; int j = end == null ? -1 : inst.IndexOf(end, i, StringComparison.Ordinal); return j < 0 ? inst[i..] : inst[i..j]; }

    public Obj Sample()
    {
        long now = Environment.TickCount64; double dt = _lastTick == 0 ? 1 : Math.Max(0.05, (now - _lastTick) / 1000.0); _lastTick = now;
        _pdh.Collect(); if (_n++ % 5 == 0) { _slow.Collect(); _therm = _slow.Get("tz"); }
        // CPU: 코어별 시간 차이
        int cores = Environment.ProcessorCount; var buf = new long[(cores + 8) * 6]; int got = 0; var per = new List<object>(); double all = 0;
        fixed (long* b = buf) N.NtQuerySystemInformation(8, b, buf.Length * 8, out got);
        int n = got / 48; var t = new long[n]; var idle = new long[n]; long st = 0, si = 0;
        for (int i = 0; i < n; i++) { idle[i] = buf[i * 6]; t[i] = buf[i * 6 + 1] + buf[i * 6 + 2]; }
        if (_pt != null && _pt.Length == n) for (int i = 0; i < n; i++) { long a = t[i] - _pt[i], c = idle[i] - _pi[i]; st += a; si += c; per.Add(a > 0 ? Math.Round(Math.Clamp(100.0 * (a - c) / a, 0, 100), 1) : 0.0); }
        else for (int i = 0; i < n; i++) per.Add(0.0);
        all = st > 0 ? 100.0 * (st - si) / st : 0; _pt = t; _pi = idle;
        double perf = _pdh.One("perf", 100);
        var cpu = new Obj("pct", Math.Round(Math.Clamp(all, 0, 100), 1), "cores", per, "mhz", Math.Round(BaseMhz * perf / 100));
        var tz = _therm.Where(x => x.val > 273 && x.val < 400).Select(x => x.val - 273.15).DefaultIfEmpty(double.NaN).Max();
        if (!double.IsNaN(tz)) cpu["temp"] = Math.Round(tz);
        // 메모리
        MEMSTAT m; m.len = (uint)sizeof(MEMSTAT); GlobalMemoryStatusEx(&m); PERF p; GetPerformanceInfo(&p, sizeof(PERF)); long pg = (long)p.Page;
        var mem = new Obj("total", (long)m.tp, "used", (long)(m.tp - m.ap), "avail", (long)m.ap, "pct", Math.Round(100.0 * (m.tp - m.ap) / Math.Max(1, m.tp), 1), "commit", (long)p.CommitTotal * pg, "commitMax", (long)p.CommitLimit * pg, "cache", (long)p.Cache * pg, "paged", (long)p.KPaged * pg, "nonpaged", (long)p.KNon * pg);
        // GPU: 어댑터마다 엔진 종류별 합계의 최댓값 (작업 관리자와 같은 셈)
        var gpus = Gpus();
        // 디스크
        var dr = _pdh.Get("dr"); var dw = _pdh.Get("dw"); var di = _pdh.Get("di"); var disks = new List<object>(); double r0 = 0, w0 = 0;
        foreach (var (name, v) in dr)
        {
            double w = dw.FirstOrDefault(x => x.name == name).val, idl = di.FirstOrDefault(x => x.name == name).val;
            if (name == "_Total") { r0 = v; w0 = w; continue; }
            int sp = name.IndexOf(' '); disks.Add(new Obj("id", sp > 0 ? name[..sp] : name, "vols", sp > 0 ? name[(sp + 1)..] : "", "read", Math.Round(v), "write", Math.Round(w), "busy", Math.Round(Math.Clamp(100 - idl, 0, 100), 1)));
        }
        // 네트워크
        double rx = 0, tx = 0; var nets = new List<object>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType is NetworkInterfaceType.Loopback) continue;
                if (ni.Name.Contains("-WFP ") || ni.Name.Contains("-Npcap") || ni.Name.Contains("-QoS ") || ni.Name.Contains("LightWeight Filter") || ni.Name.Contains("Native WiFi Filter") || ni.Name.Contains("Virtual WiFi Filter")) continue;
                var s = ni.GetIPStatistics(); if (_net.TryGetValue(ni.Id, out var o))
                {
                    double a = Math.Max(0, (s.BytesReceived - o.rx) / dt), c = Math.Max(0, (s.BytesSent - o.tx) / dt);
                    bool phys = ni.GetIPProperties().GatewayAddresses.Any(g => !g.Address.Equals(System.Net.IPAddress.Any)); if (phys) { rx += a; tx += c; }
                    nets.Add(new Obj("name", ni.Name, "rx", Math.Round(a), "tx", Math.Round(c), "main", phys, "speed", ni.Speed));
                }
                _net[ni.Id] = (s.BytesReceived, s.BytesSent);
            }
        }
        catch { }
        var res = new Obj("t", U.Now, "cpu", cpu, "mem", mem, "gpu", gpus, "disk", new Obj("read", Math.Round(r0), "write", Math.Round(w0), "list", disks), "net", new Obj("rx", Math.Round(rx), "tx", Math.Round(tx), "list", nets),
            "procs", p.Procs, "threads", p.Threads, "handles", p.Handles, "uptime", (long)(GetTickCount64() / 1000));
        PWR pw; if (GetSystemPowerStatus(&pw) && pw.Bat != 255 && (pw.Bat & 128) == 0 && pw.Pct <= 100) res["battery"] = new Obj("pct", (int)pw.Pct, "ac", pw.Ac == 1, "left", pw.Life);
        return res;
    }

    List<object> Gpus()
    {
        var byLuid = new Dictionary<string, Dictionary<string, double>>(); var pid = new Dictionary<int, (double, long)>(); var pidEng = new Dictionary<(int, string), double>();
        foreach (var (name, v) in _pdh.Get("ge"))
        {
            if (v <= 0) continue; string luid = Part(name, "luid_", "_phys"), eng = Part(name, "engtype_", null); int id = Pid(name);
            if (!byLuid.TryGetValue(luid, out var d)) byLuid[luid] = d = new(); d[eng] = d.GetValueOrDefault(eng) + v;
            if (id > 0) pidEng[(id, eng)] = pidEng.GetValueOrDefault((id, eng)) + v;
        }
        foreach (var g in pidEng) { pid.TryGetValue(g.Key.Item1, out var c); pid[g.Key.Item1] = (Math.Max(c.Item1, Math.Min(100, g.Value)), c.Item2); }
        foreach (var (name, v) in _pdh.Get("gpm")) { int id = Pid(name); if (id <= 0 || v <= 0) continue; pid.TryGetValue(id, out var c); pid[id] = (c.Item1, c.Item2 + (long)v); }
        GpuByPid = pid;
        var mem = new Dictionary<string, double>(); foreach (var (name, v) in _pdh.Get("gm")) { var l = Part(name, "luid_", "_phys"); mem[l] = mem.GetValueOrDefault(l) + v; }
        _gpuStatic ??= WHw.Gpus(); var r = new List<object>();
        // PDH 는 이름을 주지 않는다 → 전용 메모리를 많이 쓰는 순서와 VRAM 이 큰 순서를 맞춘다
        var luids = mem.OrderByDescending(x => x.Value).Select(x => x.Key).ToList(); var cards = _gpuStatic.OrderByDescending(x => x.Long("vram")).ToList();
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i]; string l = i < luids.Count ? luids[i] : null; double pct = l != null && byLuid.TryGetValue(l, out var e) && e.Count > 0 ? Math.Min(100, e.Values.Max()) : 0;
            var o = new Obj("name", c.Str("name"), "pct", Math.Round(pct, 1), "memUsed", l == null ? 0 : (long)mem[l], "memTotal", c.Long("vram"));
            if (_nv != null && c.Str("name").Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) && _nv.Read() is { } nv) foreach (var kv in nv) o[kv.Key] = kv.Value;
            else if (_amd != null && System.Text.RegularExpressions.Regex.IsMatch(c.Str("name"), "AMD|Radeon") && _amd.Read() is { } am) foreach (var kv in am) o[kv.Key] = kv.Value;
            r.Add(o);
        }
        return r;
    }
    public void Dispose() { _pdh.Dispose(); _slow.Dispose(); }
}

/// <summary>AMD 드라이버에 들어 있는 ADL: 온도 · 팬 · 전력 · 클록</summary>
public sealed unsafe class Adl
{
    IntPtr _ctx; int _idx = -1; delegate* unmanaged[Stdcall]<IntPtr, int, int*, int> _pm;
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])] static IntPtr Alloc(int n) => Marshal.AllocHGlobal(n);
    public static Adl Open()
    {
        try
        {
            var path = U.Sys32("atiadlxx.dll"); if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out var lib)) return null; IntPtr F(string n) => NativeLibrary.TryGetExport(lib, n, out var p) ? p : 0;
            var create = (delegate* unmanaged[Stdcall]<delegate* unmanaged[Stdcall]<int, IntPtr>, int, IntPtr*, int>)F("ADL2_Main_Control_Create"); var num = (delegate* unmanaged[Stdcall]<IntPtr, int*, int>)F("ADL2_Adapter_NumberOfAdapters_Get"); var o = new Adl { _pm = (delegate* unmanaged[Stdcall]<IntPtr, int, int*, int>)F("ADL2_New_QueryPMLogData_Get") };
            if (create == null || num == null || o._pm == null) return null; IntPtr c; if (create(&Alloc, 1, &c) != 0) return null; o._ctx = c; int n; if (num(c, &n) != 0) return null; var b = stackalloc int[600];
            for (int i = 0; i < n && i < 64; i++) { new Span<int>(b, 600).Clear(); if (o._pm(c, i, b) == 0 && b[1 + 8 * 2] != 0) { o._idx = i; return o; } } return null;
        }
        catch { return null; }
    }
    public Obj Read()
    {
        // ADLPMLogDataOutput { int size; { int supported, value }[256] }: 1 클록 · 8 온도 · 15 팬 % · 23 전력
        var b = stackalloc int[600]; new Span<int>(b, 600).Clear(); if (_pm(_ctx, _idx, b) != 0) return null; var o = new Obj(); void S(int i, string k, int lo, int hi, int* p) { if (p[1 + i * 2] != 0 && p[2 + i * 2] >= lo && p[2 + i * 2] <= hi) o[k] = p[2 + i * 2]; } S(8, "temp", 1, 130, b); S(15, "fan", 0, 100, b); S(23, "watt", 0, 1500, b); S(1, "mhz", 0, 6000, b); return o;
    }
}

/// <summary>NVIDIA 드라이버에 들어 있는 NVML: 온도 · 팬 · 전력 · 클록</summary>
public sealed unsafe class Nvml
{
    readonly IntPtr _lib, _dev; delegate* unmanaged[Cdecl]<IntPtr, uint, uint*, int> _temp; delegate* unmanaged[Cdecl]<IntPtr, uint*, int> _fan, _pow; delegate* unmanaged[Cdecl]<IntPtr, uint, uint*, int> _clk; delegate* unmanaged[Cdecl]<IntPtr, ulong*, int> _mem; delegate* unmanaged[Cdecl]<IntPtr, uint*, int> _util;
    Nvml(IntPtr lib, IntPtr dev) { _lib = lib; _dev = dev; }
    public static Nvml Open()
    {
        try
        {
            string path = App.Win ? U.Sys32("nvml.dll") : "libnvidia-ml.so.1"; if (App.Win && !File.Exists(path) || !NativeLibrary.TryLoad(path, out var lib)) return null;
            IntPtr F(string n) => NativeLibrary.TryGetExport(lib, n, out var p) ? p : 0;
            var init = (delegate* unmanaged[Cdecl]<int>)F("nvmlInit_v2"); var get = (delegate* unmanaged[Cdecl]<uint, IntPtr*, int>)F("nvmlDeviceGetHandleByIndex_v2");
            if (init == null || get == null || init() != 0) return null; IntPtr d; if (get(0, &d) != 0) return null;
            var o = new Nvml(lib, d);
            o._temp = (delegate* unmanaged[Cdecl]<IntPtr, uint, uint*, int>)F("nvmlDeviceGetTemperature"); o._fan = (delegate* unmanaged[Cdecl]<IntPtr, uint*, int>)F("nvmlDeviceGetFanSpeed"); o._pow = (delegate* unmanaged[Cdecl]<IntPtr, uint*, int>)F("nvmlDeviceGetPowerUsage");
            o._clk = (delegate* unmanaged[Cdecl]<IntPtr, uint, uint*, int>)F("nvmlDeviceGetClockInfo"); o._mem = (delegate* unmanaged[Cdecl]<IntPtr, ulong*, int>)F("nvmlDeviceGetMemoryInfo"); o._util = (delegate* unmanaged[Cdecl]<IntPtr, uint*, int>)F("nvmlDeviceGetUtilizationRates");
            return o;
        }
        catch { return null; }
    }
    public Obj Read()
    {
        try
        {
            var o = new Obj(); uint v;
            if (_temp != null && _temp(_dev, 0, &v) == 0) o["temp"] = v;
            if (_fan != null && _fan(_dev, &v) == 0) o["fan"] = v;
            if (_pow != null && _pow(_dev, &v) == 0) o["watt"] = Math.Round(v / 1000.0);
            if (_clk != null && _clk(_dev, 0, &v) == 0) o["mhz"] = v;
            var m = stackalloc ulong[3]; if (_mem != null && _mem(_dev, m) == 0) { o["memTotal"] = (long)m[0]; o["memUsed"] = (long)m[2]; }
            if (!App.Win) { var u = stackalloc uint[2]; if (_util != null && _util(_dev, u) == 0) o["pct"] = (double)u[0]; }
            return o;
        }
        catch { return null; }
    }
}
