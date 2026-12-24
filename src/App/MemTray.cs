// 알림 영역의 메모리 값과, 메모리를 바로 비우는 단축키 (둘 다 처음에는 꺼짐). MemNow 가 하던 일
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace RackUpApp
{
    public static class MemTray
    {
        [StructLayout(LayoutKind.Sequential)] struct MS { public uint len, load; public ulong tp, ap, a, b, c, d, e; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MS m); [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk); [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        public const int WM_HOTKEY = 0x312, Id = 0x4D31; static Timer _t; static int _shown = -1; static Icon _ic;
        public static bool On { get { return Kit.GetBool("tray.mem", false); } set { Kit.Set("tray.mem", value); } }
        /// <summary>고를 수 있는 단축키: 다른 앱과 겹치기 어려운 것만</summary>
        public static readonly string[] Keys = { "", "Ctrl + Alt + Shift + M", "Ctrl + Alt + Shift + F12", "Ctrl + Shift + Pause" };
        static readonly uint[][] Codes = { null, new uint[] { 7, 0x4D }, new uint[] { 7, 0x7B }, new uint[] { 6, 0x03 } };
        public static int Key { get { int i = (int)Kit.GetNum("mem.key", 0); return i > 0 && i < Keys.Length ? i : 0; } set { Kit.Set("mem.key", value); } }
        public static readonly string[] Levels = { "apps", "light", "standby", "all" };
        public static string Level { get { var v = Kit.Get("mem.keylevel", "apps"); return Array.IndexOf(Levels, v) >= 0 ? v : "apps"; } set { Kit.Set("mem.keylevel", value); } }
        public static int Load() { var m = new MS { len = (uint)Marshal.SizeOf(typeof(MS)) }; return GlobalMemoryStatusEx(ref m) ? (int)m.load : 0; }

        /// <summary>알림 영역 아이콘을 숫자로 (5초마다, 값이 바뀔 때만 다시 그림)</summary>
        public static void Sync(NotifyIcon tray, Icon normal)
        {
            if (tray == null) return; if (!On) { _t?.Stop(); _shown = -1; if (tray.Icon != normal) tray.Icon = normal; _ic?.Dispose(); _ic = null; return; }
            if (_t == null) { _t = new Timer { Interval = 5000 }; _t.Tick += (s, e) => Draw(tray); } _t.Start(); _shown = -1; Draw(tray);
        }
        static void Draw(NotifyIcon tray) { if (!On) { _t.Stop(); return; } int v = Load(); if (v == _shown) return; _shown = v; var old = _ic; _ic = Make(v, SystemInformation.SmallIconSize.Width); tray.Icon = _ic; old?.Dispose(); }
        public static Icon Make(int pct, int size)
        {
            using (var b = new Bitmap(size, size)) using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; var c = pct >= 90 ? Color.FromArgb(200, 60, 50) : pct >= 75 ? Color.FromArgb(176, 112, 24) : Color.FromArgb(0x2C, 0x7A, 0x2E);
                using (var p = new GraphicsPath()) { float r = size * .24f, d = r * 2, w = size - 1; p.AddArc(0, 0, d, d, 180, 90); p.AddArc(w - d, 0, d, d, 270, 90); p.AddArc(w - d, w - d, d, d, 0, 90); p.AddArc(0, w - d, d, d, 90, 90); p.CloseFigure(); using (var br = new SolidBrush(c)) g.FillPath(br, p); }
                var s = pct >= 100 ? "!!" : pct.ToString(); using (var f = new Font("Segoe UI", size * .62f, FontStyle.Bold, GraphicsUnit.Pixel)) using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(s, f, Brushes.White, new RectangleF(0, size * .02f, size, size), sf);
                var h = b.GetHicon(); try { using (var t = Icon.FromHandle(h)) return (Icon)t.Clone(); } finally { DestroyIcon(h); }
            }
        }

        // ── 단축키 ──
        /// <summary>창이 새로 만들어질 때마다 다시 등록. 다른 앱이 쓰고 있으면 false</summary>
        public static bool Register(Form f) { if (f == null || !f.IsHandleCreated) return true; UnregisterHotKey(f.Handle, Id); if (Key == 0 || Program.Quiet || Program.Demo) return true; var c = Codes[Key]; return RegisterHotKey(f.Handle, Id, c[0] | 0x4000, c[1]); }
        static bool _busy;
        public static async Task<string> Clean()
        {
            if (_busy) return null; _busy = true; try
            {
                var r = await HostLink.Call("mem.clean", MiniJson.O("level", Level)) as J; long b = Num(r, "before"), a = Num(r, "after"); return a > b ? I18n.F("남은 메모리 {0} → {1}", Kit.Size(b), Kit.Size(a)) : I18n.T("비웠지만 남은 메모리는 늘지 않았습니다.");
            }
            catch (HostError ex) { return ex.Message; } finally { _busy = false; }
        }
        static long Num(J o, string k) { object v; return o != null && o.TryGetValue(k, out v) && v != null ? Convert.ToInt64(v) : 0; }
    }
}
