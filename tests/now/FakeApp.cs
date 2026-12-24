// 시험용 가짜 Now 앱. 이름만 바꿔 복사해 씀. 명령으로 부르면 fake\<명령>.out 을 그대로 답하고, 그냥 켜면 보이지 않는 창으로 돌다가 '저장하고 끝내라' 신호에 끝남
using System; using System.IO; using System.Linq; using System.Diagnostics; using System.Runtime.InteropServices; using System.Threading; using System.Windows.Forms;
static class P
{
    [DllImport("kernel32.dll")] static extern void ExitProcess(uint c);
    static string D = AppDomain.CurrentDomain.BaseDirectory, F = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fake"); static bool Has(string n) { return File.Exists(Path.Combine(F, n)); }
    static void Note(string s) { for (int i = 0; i < 50; i++) try { File.AppendAllText(Path.Combine(D, "calls.log"), s + "\n"); return; } catch (IOException) { Thread.Sleep(10); } }
    [STAThread] static int Main(string[] a)
    {
        Directory.CreateDirectory(F); Note(string.Join("|", a)); if (a.Length == 0 || a[0] == "--tray") { File.Delete(Path.Combine(F, "stop")); Application.Run(new W()); Note("bye"); return 0; }
        var k = string.Join("_", a.Where(x => x != "--json" && x != "-y").ToArray()).Replace("+", "p"); var o = Console.OpenStandardOutput(); if (Has(k + ".hang")) Thread.Sleep(600000);
        if (Has(k + ".huge")) { var b = new byte[65536]; for (int i = 0; i < b.Length; i++) b[i] = 65; try { while (true) o.Write(b, 0, b.Length); } catch { return 9; } }
        if (Has(k + ".ask")) { var l = Console.In.ReadLine(); var e = System.Text.Encoding.UTF8.GetBytes("비밀번호: 비밀번호가 맞지 않습니다."); Console.OpenStandardError().Write(e, 0, e.Length); return 3; }
        if (k == "quit") File.WriteAllText(Path.Combine(F, "stop"), "");
        var r = Has(k + ".out") ? File.ReadAllBytes(Path.Combine(F, k + ".out")) : System.Text.Encoding.UTF8.GetBytes("{\"ok\":true}\n"); o.Write(r, 0, r.Length); return Has(k + ".code") ? int.Parse(File.ReadAllText(Path.Combine(F, k + ".code"))) : 0;
    }
    class W : Form
    {
        public W() { ShowInTaskbar = false; var t = new System.Windows.Forms.Timer { Interval = 100 }; t.Tick += delegate { if (Has("crash")) { File.Delete(Path.Combine(F, "crash")); ExitProcess(0xC0000005); } if (Has("stop")) { File.Delete(Path.Combine(F, "stop")); Application.Exit(); } }; t.Start(); var h = Handle; FormClosing += delegate(object s, FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing || Has("refuse")) e.Cancel = true; Note("closing " + e.CloseReason + (e.Cancel ? " refused" : "")); }; }
        protected override void SetVisibleCore(bool v) { base.SetVisibleCore(false); }
    }
}
