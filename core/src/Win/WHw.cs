// 하드웨어 · OS 정보 (Windows): 레지스트리 · SMBIOS · 화면 API. WMI 를 쓰지 않아 빠르다
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace RackUp.Win;

public static unsafe class WHw
{
    static string Reg(string key, string name, RegistryKey root = null) { try { using var k = (root ?? Registry.LocalMachine).OpenSubKey(key); return Convert.ToString(k?.GetValue(name)) ?? ""; } catch { return ""; } }
    const string Cpu0 = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", NT = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", Bios = @"HARDWARE\DESCRIPTION\System\BIOS";
    public static int CpuBaseMhz() => int.TryParse(Reg(Cpu0, "~MHz"), out var v) ? v : 0;
    public static string CpuName() => System.Text.RegularExpressions.Regex.Replace(Reg(Cpu0, "ProcessorNameString"), @"\s+", " ").Trim();

    public static List<Obj> Gpus()
    {
        var r = new List<Obj>();
        using var c = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        foreach (var s in c?.GetSubKeyNames().Where(x => x.Length == 4 && x.All(char.IsAsciiDigit)) ?? [])
            try
            {
                using var k = c.OpenSubKey(s); var n = k?.GetValue("DriverDesc") as string; if (n == null || !Present(k.GetValue("MatchingDeviceId") as string)) continue; long v = k.GetValue("HardwareInformation.qwMemorySize") switch { long l => l, byte[] b when b.Length >= 8 => BitConverter.ToInt64(b), _ => k.GetValue("HardwareInformation.MemorySize") switch { int i => (uint)i, byte[] b when b.Length >= 4 => BitConverter.ToUInt32(b), _ => 0L } };
                if (n.Contains("Basic", StringComparison.OrdinalIgnoreCase) && r.Count > 0 || r.Any(x => x.Str("name") == n)) continue;
                r.Add(new Obj("name", n, "vram", v, "driver", k.GetValue("DriverVersion") as string ?? "", "date", k.GetValue("DriverDate") as string ?? ""));
            }
            catch { }
        // 가상 화면 장치는 뒤로
        return r.OrderBy(x => x.Str("name").Contains("Virtual", StringComparison.OrdinalIgnoreCase) || x.Long("vram") == 0).ThenByDescending(x => x.Long("vram")).ToList();
    }
    static HashSet<string> _hw;
    static string VenDev(string id) { var m = System.Text.RegularExpressions.Regex.Match(id ?? "", @"VEN_\w{4}&DEV_\w{4}", System.Text.RegularExpressions.RegexOptions.IgnoreCase); return (m.Success ? m.Value : id ?? "").ToLowerInvariant(); }
    static bool Present(string match) { if (string.IsNullOrEmpty(match)) return true; _hw ??= Devices().SelectMany(d => d.List("hwid").OfType<string>()).Select(VenDev).ToHashSet(); return _hw.Count == 0 || _hw.Contains(VenDev(match)); }

    [StructLayout(LayoutKind.Sequential)] struct DEVMODE { fixed char name[32]; public ushort spec, drv, size, extra; public uint fields; public int x, y; public uint orient, fixedOut; public short color, duplex, yres, tt, collate; fixed char form[32]; public ushort logpix; public uint bpp, w, h, flags, hz, a, b, c, d, e, f, g, h2; }
    [StructLayout(LayoutKind.Sequential)] struct DISPDEV { public uint cb; public fixed char name[32]; public fixed char str[128]; public uint flags; public fixed char id[128]; public fixed char key[128]; }
    [DllImport("user32.dll")] static extern bool EnumDisplayDevicesW(char* d, uint i, DISPDEV* o, uint f);
    [DllImport("user32.dll")] static extern bool EnumDisplaySettingsW(char* d, int m, DEVMODE* o);
    public static List<Obj> Displays()
    {
        var r = new List<Obj>();
        for (uint i = 0; i < 32; i++)
        {
            DISPDEV d; d.cb = (uint)sizeof(DISPDEV); if (!EnumDisplayDevicesW(null, i, &d, 0)) break; if ((d.flags & 1) == 0) continue;
            DEVMODE m = default; m.size = (ushort)sizeof(DEVMODE); if (!EnumDisplaySettingsW(d.name, -1, &m)) continue; DISPDEV mo; mo.cb = (uint)sizeof(DISPDEV); string mon = EnumDisplayDevicesW(d.name, 0, &mo, 0) ? new string(mo.str) : "";
            r.Add(new Obj("name", mon, "w", m.w, "h", m.h, "hz", m.hz, "main", (d.flags & 4) != 0));
        }
        return r;
    }

    [DllImport("kernel32.dll")] static extern int GetSystemFirmwareTable(uint sig, uint id, void* b, int n);
    static List<Obj> _mods; static int _slots;
    /// <summary>메모리 모듈 (SMBIOS 17번 표)</summary>
    public static List<Obj> MemModules()
    {
        if (_mods != null) return _mods; var r = new List<Obj>(); int n = GetSystemFirmwareTable(0x52534D42, 0, null, 0); if (n <= 8) return _mods = r; var a = new byte[n]; fixed (byte* p = a) GetSystemFirmwareTable(0x52534D42, 0, p, n);
        int i = 8;
        while (i + 4 < n)
        {
            int ty = a[i], len = a[i + 1]; if (len < 4) break; int s = i + len; var strs = new List<string>(); while (s < n && a[s] != 0) { int e = s; while (e < n && a[e] != 0) e++; strs.Add(Encoding.ASCII.GetString(a, s, e - s).Trim()); s = e + 1; } if (strs.Count == 0) s++; s++;
            if (ty == 17 && len >= 0x15)
            {
                _slots++; string S(int off) => off < len && a[i + off] > 0 && a[i + off] <= strs.Count ? strs[a[i + off] - 1] : ""; long mb = BitConverter.ToUInt16(a, i + 0xC); if (mb == 0x7FFF && len >= 0x20) mb = BitConverter.ToUInt32(a, i + 0x1C) & 0x7FFFFFFF; else if ((mb & 0x8000) != 0) mb = (mb & 0x7FFF) / 1024;
                if (mb > 0) { int sp = len >= 0x22 ? BitConverter.ToUInt16(a, i + 0x20) : 0; int top = len >= 0x17 ? BitConverter.ToUInt16(a, i + 0x15) : 0; if (sp == 0) sp = top; r.Add(new Obj("slot", S(0x10), "size", mb << 20, "type", a[i + 0x12] switch { 0x18 => "DDR3", 0x1A => "DDR4", 0x1B => "LPDDR", 0x1C => "LPDDR2", 0x1D => "LPDDR3", 0x1E => "LPDDR4", 0x22 => "DDR5", 0x23 => "LPDDR5", _ => "RAM" }, "mhz", sp, "rated", top > 0 && top < 0xFFFF ? top : null, "maker", S(0x17), "part", S(0x1A))); }
            }
            if (ty == 127) break; i = s;
        }
        return _mods = r;
    }

    [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
    [DllImport("kernel32.dll")] static extern bool GetLogicalProcessorInformationEx(int rel, void* b, ref int n);
    public static int PhysCores() { int n = 0; GetLogicalProcessorInformationEx(0, null, ref n); if (n == 0) return Environment.ProcessorCount; var b = new byte[n]; fixed (byte* p = b) { if (!GetLogicalProcessorInformationEx(0, p, ref n)) return Environment.ProcessorCount; int c = 0, i = 0; while (i < n) { c++; i += *(int*)(p + i + 4); } return c; } }

    /// <summary>거의 바뀌지 않는 정보 (한눈에 · rackup 명령)</summary>
    public static Obj Info()
    {
        int build = Environment.OSVersion.Version.Build; var prod = Reg(NT, "ProductName"); if (build >= 22000) prod = prod.Replace("Windows 10", "Windows 11");
        using var th = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); bool light = Convert.ToInt32(th?.GetValue("AppsUseLightTheme") ?? 1) == 1; int accent = Convert.ToInt32(Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM")?.GetValue("AccentColor") ?? 0);
        MemModules();
        return new Obj("os", prod, "osId", build >= 22000 ? "win11" : "win10", "ver", Reg(NT, "DisplayVersion"), "build", build + "." + Reg(NT, "UBR"), "kernel", "NT " + Environment.OSVersion.Version.Major + "." + Environment.OSVersion.Version.Minor + "." + build, "arch", RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(), "host", Environment.MachineName, "user", Environment.UserName, "boot", U.Now - (long)(GetTickCount64() / 1000),
            "cpu", CpuName(), "cores", PhysCores(), "threads", Environment.ProcessorCount, "mhz", CpuBaseMhz(), "gpus", Gpus(), "displays", Displays(), "modules", _mods, "slots", _slots,
            "maker", Reg(Bios, "SystemManufacturer"), "model", Reg(Bios, "SystemProductName"), "board", (Reg(Bios, "BaseBoardManufacturer") + " " + Reg(Bios, "BaseBoardProduct")).Trim(), "bios", (Reg(Bios, "BIOSVersion") + " " + Reg(Bios, "BIOSReleaseDate")).Trim(), "installed", long.TryParse(Reg(NT, "InstallDate"), out var ins) ? ins : 0, "theme", light ? "light" : "dark", "accent", $"#{accent & 0xFF:X2}{(accent >> 8) & 0xFF:X2}{(accent >> 16) & 0xFF:X2}");
    }

    // ── 장치 · 드라이버 (SetupAPI) ──
    [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiGetClassDevsW(IntPtr g, IntPtr e, IntPtr h, uint f);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInfo(IntPtr s, uint i, byte* d);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr s, byte* d, uint p, out uint ty, void* b, int n, out int need);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_Status(out uint st, out uint prob, uint inst, int f);
    public static List<Obj> Devices(bool drivers = false)
    {
        var r = new List<Obj>(); var set = SetupDiGetClassDevsW(0, 0, 0, 2 | 4); if (set == -1) return r; var d = stackalloc byte[32]; const int BN = 4096; var b = stackalloc byte[BN];
        string P(byte* dd, byte* bb, uint p) { if (!SetupDiGetDeviceRegistryPropertyW(set, dd, p, out _, bb, BN - 2, out _)) return ""; return new string((char*)bb); }
        try
        {
            for (uint i = 0; ; i++)
            {
                new Span<byte>(d, 32).Clear(); *(int*)d = 32; if (!SetupDiEnumDeviceInfo(set, i, d)) break; uint inst = *(uint*)(d + 20); var ids = new List<object>(); new Span<byte>(b, BN).Clear();
                if (SetupDiGetDeviceRegistryPropertyW(set, d, 1, out _, b, BN - 4, out _)) { char* q = (char*)b; while (*q != 0) { var s = new string(q); ids.Add(s); q += s.Length + 1; } }
                CM_Get_DevNode_Status(out var st, out var prob, inst, 0); var name = P(d, b, 12); if (name.Length == 0) name = P(d, b, 0); var o = new Obj("name", name, "class", P(d, b, 7), "maker", P(d, b, 11), "problem", (st & 0x400) != 0 ? prob : 0, "on", true, "hwid", ids);
                if (drivers) { var drv = P(d, b, 9); if (drv.Length > 0) { var key = @"SYSTEM\CurrentControlSet\Control\Class\" + drv; o["driver"] = Reg(key, "DriverVersion"); o["date"] = Reg(key, "DriverDate"); o["provider"] = Reg(key, "ProviderName"); } }
                r.Add(o);
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return r;
    }
}
