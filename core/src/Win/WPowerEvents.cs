// Windows 시스템 기록에서 켜짐 · 꺼짐에 관한 것만 읽기 (보통 권한으로 됨)
using System.Globalization;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace RackUp.Win;

public static unsafe class WPowerEvents
{
    [DllImport("wevtapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr EvtQuery(IntPtr s, string path, string q, uint fl);
    [DllImport("wevtapi.dll", SetLastError = true)] static extern bool EvtNext(IntPtr q, int n, IntPtr* ev, int to, int fl, out int got);
    [DllImport("wevtapi.dll", SetLastError = true)] static extern bool EvtRender(IntPtr c, IntPtr ev, int fl, int size, void* b, out int used, out int props);
    [DllImport("wevtapi.dll")] static extern bool EvtClose(IntPtr h);
    static readonly XNamespace Ns = "http://schemas.microsoft.com/win/2004/08/events/event";
    static readonly (string p, int[] ids)[] Want = { ("EventLog", new[] { 6005, 6006, 6008 }), ("User32", new[] { 1074 }), ("Microsoft-Windows-Kernel-Power", new[] { 41, 42, 107, 506, 507 }), ("Microsoft-Windows-Power-Troubleshooter", new[] { 1 }), ("Microsoft-Windows-Kernel-General", new[] { 12, 13 }), ("Microsoft-Windows-Kernel-Boot", new[] { 27 }), ("Microsoft-Windows-WER-SystemErrorReporting", new[] { 1001 }) };
    /// <summary>오래된 것부터. days 0 = 방금(10분) 것만</summary>
    public static List<Obj> Read(int days)
    {
        long ms = days > 0 ? days * 86400000L : 600000; var r = new List<Obj>(); var b = Marshal.AllocHGlobal(1 << 17); var ev = stackalloc IntPtr[32];
        try
        {
            foreach (var (p, ids) in Want)
            {
                if (days == 0 && p != "User32") continue; var q = EvtQuery(0, "System", $"*[System[Provider[@Name='{p}'] and ({string.Join(" or ", ids.Select(i => "EventID=" + i))}) and TimeCreated[timediff(@SystemTime) <= {ms}]]]", 0x1 | 0x200); if (q == 0) throw N.Err(); int n = 0;
                try
                {
                    while (n < 1500 && EvtNext(q, 32, ev, 3000, 0, out int got))
                        for (int i = 0; i < got; i++)
                            try
                            {
                                n++; if (!EvtRender(0, ev[i], 1, 1 << 17, (void*)b, out int used, out _)) continue; var x = XElement.Parse(new string((char*)b, 0, Math.Max(0, used / 2 - 1))); var s = x.Element(Ns + "System"); if (!DateTime.TryParse((string)s.Element(Ns + "TimeCreated")?.Attribute("SystemTime"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)) continue;
                                var d = new Obj(); int k = 0; foreach (var v in x.Descendants(Ns + "Data")) d[(string)v.Attribute("Name") ?? "param" + ++k] = U.Clean(v.Value, 400); var o = new Obj("t", U.Unix(t), "src", p, "id", (int?)s.Element(Ns + "EventID") ?? 0, "data", d);
                                // 6008 의 이진 자료: SYSTEMTIME 둘 (현지 · UTC) = 마지막으로 살아 있던 때
                                if (o.Int("id") == 6008 && (string)x.Descendants(Ns + "Binary").FirstOrDefault() is { Length: >= 64 } hex) try { var h = Convert.FromHexString(hex[..64]); short S(int i) => BitConverter.ToInt16(h, 16 + i * 2); if (S(0) is > 2000 and < 2200) o["at"] = U.Unix(new DateTime(S(0), S(1), S(3), S(4), S(5), S(6), DateTimeKind.Utc)); } catch { }
                                r.Add(o);
                            }
                            catch { } finally { EvtClose(ev[i]); }
                }
                finally { EvtClose(q); }
            }
        }
        finally { Marshal.FreeHGlobal(b); }
        return r.OrderBy(x => x.Long("t")).ToList();
    }
}
