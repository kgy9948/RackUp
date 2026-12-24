// 시험용: 인자만큼의 스레드로 CPU 를 바쁘게 씀. win = 창을 하나 띄움(보이지 않는 데스크톱에서만 켤 것). 3분 뒤 스스로 끝남
using System; using System.Threading; using System.Windows.Forms;
static class P
{
    [STAThread] static int Main(string[] a)
    {
        int n = a.Length > 0 ? int.Parse(a[0]) : 0; for (int i = 0; i < n; i++) new Thread(() => { double x = 1; while (true) x = Math.Sqrt(x + 1); }) { IsBackground = true }.Start();
        if (a.Length > 1 && a[1] == "win") { var f = new Form { Text = "busy" }; var t = new System.Windows.Forms.Timer { Interval = 180000 }; t.Tick += delegate { f.Close(); }; t.Start(); Application.Run(f); return 0; }
        Thread.Sleep(180000); return 0;
    }
}
