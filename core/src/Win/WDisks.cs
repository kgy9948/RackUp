// 저장소 (Windows): 볼륨 · 실제 디스크와 건강(NVMe 상태 기록 · SMART · 온도) · 메모리 도구
using System.Runtime.InteropServices;
using System.Text;

namespace RackUp.Win;

public static unsafe class WDisks
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetVolumeInformationW(string r, char* n, int nl, out uint ser, out uint max, out uint fl, char* fs, int fl2);
    public static List<Obj> Volumes()
    {
        var r = new List<Obj>(); var nb = stackalloc char[261]; var fb = stackalloc char[32];
        foreach (var d in DriveInfo.GetDrives())
        {
            if (d.DriveType is DriveType.NoRootDirectory or DriveType.CDRom && !Ready(d)) continue;
            var o = new Obj("id", d.Name.TrimEnd('\\'), "path", d.Name, "kind", d.DriveType switch { DriveType.Fixed => "fixed", DriveType.Removable => "usb", DriveType.Network => "net", DriveType.CDRom => "cd", _ => "etc" }, "ready", false);
            if (d.DriveType == DriveType.Network) { o["label"] = L.S("네트워크 드라이브", "Network drive"); r.Add(o); continue; }   // 꺼진 서버면 오래 멈춤 → 자세히 읽지 않음
            try { if (d.IsReady) { o["ready"] = true; o["total"] = d.TotalSize; o["free"] = d.AvailableFreeSpace; if (GetVolumeInformationW(d.Name, nb, 261, out _, out _, out uint fl, fb, 32)) { o["label"] = new string(nb); o["fs"] = new string(fb); o["readonly"] = (fl & 0x80000) != 0; } o["disk"] = DiskOf(d.Name[0]); } } catch { }
            o["system"] = string.Equals(d.Name, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase); r.Add(o);
        }
        return r;
    }
    static bool Ready(DriveInfo d) { try { return d.IsReady; } catch { return false; } }
    static int DiskOf(char c) { var h = N.CreateFileW(@"\\.\" + c + ":", 0, 3, 0, 3, 0, 0); if (h == -1) return -1; try { var b = stackalloc byte[12]; return N.DeviceIoControl(h, 0x2D1080, null, 0, b, 12, out _, 0) ? *(int*)(b + 4) : -1; } finally { N.CloseHandle(h); } }

    static string Asc(byte* b, int off, int max) { if (off <= 0 || off >= max) return ""; int n = 0; while (off + n < max && b[off + n] != 0) n++; return Encoding.ASCII.GetString(b + off, n).Trim(); }
    static readonly string[] Bus = { "", "SCSI", "ATAPI", "ATA", "1394", "SSA", "FC", "USB", "RAID", "iSCSI", "SAS", "SATA", "SD", "MMC", "Virtual", "File", "Spaces", "NVMe", "SCM", "UFS" };
    /// <summary>실제 디스크. 온도 · 건강은 관리자 권한이 있을 때 더 많이 보임</summary>
    public static List<Obj> Physical()
    {
        var r = new List<Obj>(); const int SZ = 4096; var b = stackalloc byte[SZ];
        for (int i = 0; i < 32; i++)
        {
            var path = @"\\.\PhysicalDrive" + i; var h = N.CreateFileW(path, 0, 3, 0, 3, 0, 0); if (h == -1) { if (i > 15) break; continue; }
            try
            {
                var q = stackalloc int[3]; q[0] = 0; q[1] = 0; q[2] = 0; new Span<byte>(b, SZ).Clear(); var o = new Obj("id", i);
                int bus = 0; if (N.DeviceIoControl(h, 0x2D1400, q, 12, b, SZ, out _, 0)) { o["model"] = (Asc(b, *(int*)(b + 12), SZ) + " " + Asc(b, *(int*)(b + 16), SZ)).Trim(); o["fw"] = Asc(b, *(int*)(b + 20), SZ); bus = *(int*)(b + 28); o["bus"] = bus >= 0 && bus < Bus.Length ? Bus[bus] : ""; o["usb"] = b[10] != 0; }
                q[0] = 7; if (N.DeviceIoControl(h, 0x2D1400, q, 12, b, SZ, out _, 0)) o["ssd"] = b[8] == 0;
                if (N.DeviceIoControl(h, 0x700A0, null, 0, b, SZ, out _, 0)) o["size"] = *(long*)(b + 24);
                q[0] = 52; new Span<byte>(b, 512).Clear();   // StorageDeviceTemperatureProperty
                if (N.DeviceIoControl(h, 0x2D1400, q, 12, b, SZ, out _, 0) && *(ushort*)(b + 12) > 0) { short c = *(short*)(b + 24 + 2); if (c is > 0 and < 120) o["temp"] = (int)c; }
                if (bus == 17) Nvme(path, h, o); else Smart(path, o);
                r.Add(o);
            }
            finally { N.CloseHandle(h); }
        }
        return r;
    }
    static void Nvme(string path, IntPtr h0, Obj o)
    {
        // IOCTL_STORAGE_QUERY_PROPERTY + StorageDeviceProtocolSpecificProperty(50) · NVMe SMART / Health 로그(2). 0 권한 핸들로도 되는 드라이버가 많다
        const int H = 8 + 40, SZ = H + 512; var b = stackalloc byte[SZ]; new Span<byte>(b, SZ).Clear();
        *(int*)b = 50; *(int*)(b + 8) = 3; *(int*)(b + 12) = 2; *(int*)(b + 16) = 2; *(int*)(b + 20) = 0; *(int*)(b + 24) = 40; *(int*)(b + 28) = 512;
        bool ok = N.DeviceIoControl(h0, 0x2D1400, b, SZ, b, SZ, out _, 0);
        if (!ok) { var h = N.CreateFileW(path, 0xC0000000, 3, 0, 3, 0, 0); if (h == -1) { o["needAdmin"] = true; return; } try { *(int*)b = 50; *(int*)(b + 4) = 0; *(int*)(b + 8) = 3; *(int*)(b + 12) = 2; *(int*)(b + 16) = 2; *(int*)(b + 24) = 40; *(int*)(b + 28) = 512; ok = N.DeviceIoControl(h, 0x2D1400, b, SZ, b, SZ, out _, 0); } finally { N.CloseHandle(h); } }
        if (!ok) return; byte* s = b + H; int k = *(ushort*)(s + 1); if (k is > 273 and < 400) o["temp"] = k - 273;
        o["warn"] = (int)s[0]; o["spare"] = (int)s[3]; o["wear"] = (int)s[5]; o["readBytes"] = (double)*(ulong*)(s + 32) * 512000; o["writeBytes"] = (double)*(ulong*)(s + 48) * 512000; o["cycles"] = *(long*)(s + 112); o["hours"] = *(long*)(s + 128); o["unsafe"] = *(long*)(s + 144); o["errors"] = *(long*)(s + 160);
        o["health"] = s[0] != 0 || s[3] < s[4] ? "bad" : s[5] >= 90 ? "warn" : "good";
    }
    static void Smart(string path, Obj o)
    {
        if (o.Str("bus") is "Virtual" or "File" or "Spaces") return;
        var h = N.CreateFileW(path, 0xC0000000, 3, 0, 3, 0, 0); if (h == -1) { o["needAdmin"] = true; return; }
        try
        {
            // SMART_RCV_DRIVE_DATA (ATA 0xB0 / 0xD0). USB 는 상자에 따라 안 됨
            var i = stackalloc byte[33]; new Span<byte>(i, 33).Clear(); *(int*)i = 512; i[4] = 0xD0; i[5] = 1; i[6] = 1; i[7] = 0x4F; i[8] = 0xC2; i[9] = 0xA0; i[10] = 0xB0; var b = stackalloc byte[528]; new Span<byte>(b, 528).Clear();
            if (!N.DeviceIoControl(h, 0x7C088, i, 32, b, 528, out _, 0)) return; byte* d = b + 16; long re = 0, pend = 0, unc = 0;
            for (int a = 0; a < 30; a++)
            {
                byte* e = d + 2 + a * 12; long raw = *(uint*)(e + 5);
                switch (e[0]) { case 5: re = raw; o["realloc"] = raw; break; case 9: o["hours"] = raw & 0xFFFFFF; break; case 12: o["cycles"] = raw; break; case 194: if (e[5] is > 0 and < 120) o["temp"] = (int)e[5]; break; case 197: pend = raw; o["pending"] = raw; break; case 198: unc = raw; break; case 231 or 233 or 177 or 202: if (!o.Has("wear") && e[3] <= 100) o["wear"] = 100 - e[3]; break; }
            }
            o["health"] = pend > 0 || unc > 0 ? "bad" : re > 0 ? "warn" : "good";
        }
        finally { N.CloseHandle(h); }
    }

    // ── 메모리 (MemNow 의 정리 명령) ──
    public static Obj MemStatus()
    {
        var o = new Obj("pages", WMem.PageFiles()); var mc = WProcs.List().FirstOrDefault(x => x.Str("name") == "Memory Compression"); if (mc != null) o["packed"] = mc["ws"]; if (!N.IsAdmin) { o["detail"] = false; return o; }
        N.Privilege("SeProfileSingleProcessPrivilege"); var p = stackalloc ulong[22]; long pg = Environment.SystemPageSize;
        if (N.NtQuerySystemInformation(80, p, 22 * 8, out _) == 0) { long sb = 0; for (int i = 5; i < 13; i++) sb += (long)p[i]; o["standby"] = sb * pg; o["modified"] = (long)p[2] * pg; o["zero"] = (long)(p[0] + p[1]) * pg; o["detail"] = true; }
        return o;
    }
    [StructLayout(LayoutKind.Sequential)] struct MS { public uint len, load; public ulong tp, ap, a, b, c, d, e; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(MS* m);
    public static long Avail() { MS m; m.len = (uint)sizeof(MS); GlobalMemoryStatusEx(&m); return (long)m.ap; }

    [StructLayout(LayoutKind.Sequential, Pack = 8)] struct RB { public int cb; public long size, n; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBinW(string root, RB* i);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBinW(IntPtr h, string root, int fl);
    public static (long size, long n) Bin() { RB r; r.cb = sizeof(RB); return SHQueryRecycleBinW(null, &r) == 0 ? (r.size, r.n) : (0, 0); }
    public static void EmptyBin() => SHEmptyRecycleBinW(0, null, 7);

    [StructLayout(LayoutKind.Sequential)] struct SHFILEOP { public IntPtr hwnd; public uint func; public char* from, to; public ushort flags; public int aborted; public IntPtr map; public char* title; }
    [DllImport("shell32.dll")] static extern int SHFileOperationW(SHFILEOP* o);
    /// <summary>휴지통으로 (창 없이)</summary>
    public static void Recycle(string path) { fixed (char* p = path + "\0\0") { var o = new SHFILEOP { func = 3, from = p, flags = 0x40 | 0x10 | 0x4 | 0x400 }; int e = SHFileOperationW(&o); if (e != 0 || o.aborted != 0) throw e is 0x78 or 5 ? new NeedAdmin() : new Fail("io", L.S("휴지통으로 옮기지 못했습니다", "Could not move to the Recycle Bin") + $" (0x{e:X})"); } }
}
