// 시험용: 창 없이 돌면서 인자만큼(MB) 메모리를 잡고, grow 를 주면 0.2초마다 그만큼(MB) 더 잡음. 5분 뒤 스스로 끝남
using System; using System.Collections.Generic; using System.Threading;
static class P
{
    static int Main(string[] a)
    {
        var l = new List<byte[]>(); Func<int, bool> take = mb => { try { var b = new byte[mb << 20]; for (int i = 0; i < b.Length; i += 4096) b[i] = 1; l.Add(b); return true; } catch (OutOfMemoryException) { Console.WriteLine("oom"); Environment.Exit(7); return false; } };
        take(int.Parse(a[0])); int grow = a.Length > 1 ? int.Parse(a[1]) : 0; for (int i = 0; i < 1500; i++) { Thread.Sleep(200); if (grow > 0) take(grow); } return 0;
    }
}
