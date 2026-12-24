// 감사 기록: 누가 · 어디서 · 무엇을 · 결과. 한 줄 JSON, 앞줄의 해시를 이어 붙여 중간이 지워지거나 바뀌면 알 수 있음.
using System.Security.Cryptography;
using System.Text;

namespace RackUp;

public sealed class Audit
{
    readonly object _lk = new(); readonly string _p; string _last = "";
    const long MaxBytes = 5 << 20; const int Keep = 5;
    public event Action<Obj> Added;
    public Audit(string path) { _p = path; try { if (File.Exists(_p)) _last = Json.TryObj(File.ReadLines(_p).LastOrDefault() ?? "")?.Str("h") ?? ""; } catch { } }

    static string Chain(string prev, Obj o) { o.Remove("h"); return U.Hex(SHA256.HashData(Encoding.UTF8.GetBytes(prev + Json.Write(o))))[..32]; }
    public void Add(string who, string ip, string net, string act, string target, bool ok, string note = null)
    {
        var o = new Obj("t", U.Now, "who", U.Clean(who, 60), "ip", ip ?? "", "net", net ?? "", "act", act, "target", U.Clean(target, 200), "ok", ok);
        if (!string.IsNullOrEmpty(note)) o["note"] = U.Clean(note, 200);
        lock (_lk)
        {
            try
            {
                var fi = new FileInfo(_p);
                if (fi.Exists && fi.Length > MaxBytes) { for (int i = Keep - 1; i >= 1; i--) if (File.Exists(_p + "." + i)) File.Move(_p + "." + i, _p + "." + (i + 1), true); File.Move(_p, _p + ".1", true); }
                var h = Chain(_last, o); o["h"] = h; _last = h;
                File.AppendAllText(_p, Json.Write(o) + "\n");
            }
            catch (Exception ex) { Log.Write("audit: " + ex.Message); }
        }
        try { Added?.Invoke(o); } catch { }
    }
    public List<Obj> Read(int n, string find = null)
    {
        lock (_lk)
            try
            {
                if (!File.Exists(_p)) return new();
                IEnumerable<string> l = File.ReadLines(_p);
                if (!string.IsNullOrEmpty(find)) l = l.Where(x => x.Contains(find, StringComparison.OrdinalIgnoreCase));
                return l.TakeLast(n).Select(Json.TryObj).Where(o => o != null).Reverse().ToList();
            }
            catch { return new(); }
    }
    /// <summary>이어진 해시 검사. 문제 있는 첫 줄 번호 (없으면 0)</summary>
    public int Verify()
    {
        lock (_lk)
        {
            if (!File.Exists(_p)) return 0;
            string prev = null; int i = 0;
            foreach (var line in File.ReadLines(_p))
            {
                i++; var o = Json.TryObj(line); var h = o?.Str("h"); if (h == null) return i;
                if (prev != null && Chain(prev, o) != h) return i;   // 첫 줄은 옛 파일에서 이어진 것이라 기준으로만
                prev = h;
            }
            return 0;
        }
    }
}
