// 감사 기록: 누가 · 어디서 · 무엇을 · 결과. 한 줄 JSON, 앞줄의 해시를 이어 붙여 중간이 지워지거나 바뀌면 알 수 있음.
using System.Security.Cryptography;
using System.Text;

namespace RackUp;

public sealed class Audit
{
    readonly object _lk = new(); readonly string _p; string _last = ""; bool _torn;
    const long MaxBytes = 5 << 20; const int Keep = 5;
    public event Action<Obj> Added;
    public Audit(string path)
    {
        _p = path; bool cut = Mend(); Last(); if (cut) Add("RackUp", "", "", "log.cut", "", true, L.S("적다가 꺼져 끝나지 않은 마지막 줄을 뺐습니다.", "Dropped an unfinished last line left by a sudden stop."));
    }
    /// <summary>쓰다가 꺼지면 마지막 줄이 반만 남음: 다음 줄이 거기에 붙어 버리고 '바뀐 흔적'으로 보이던 것. 줄바꿈 뒤의 토막을 잘라 냄</summary>
    bool Mend()
    {
        try
        {
            if (!File.Exists(_p)) return false; using var f = new FileStream(_p, FileMode.Open, FileAccess.ReadWrite, FileShare.Read); long n = f.Length; if (n == 0) return false; var b = new byte[(int)Math.Min(n, 65536)]; f.Position = n - b.Length; f.ReadExactly(b); if (b[^1] == (byte)'\n') return false; int i = Array.LastIndexOf(b, (byte)'\n'); f.SetLength(n - b.Length + i + 1); return true;
        }
        catch (Exception ex) { Log.Write("audit: " + ex.Message); return false; }
    }
    void Last() { try { if (File.Exists(_p)) _last = Json.TryObj(File.ReadLines(_p).LastOrDefault() ?? "")?.Str("h") ?? ""; } catch { } }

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
                if (fi.Exists && fi.Length > MaxBytes) { for (int i = Keep - 1; i >= 1; i--) if (File.Exists(_p + "." + i)) File.Move(_p + "." + i, _p + "." + (i + 1), true); File.Move(_p, _p + ".1", true); } if (_torn) { Mend(); _torn = false; }
                var h = Chain(_last, o); o["h"] = h; _torn = true; File.AppendAllText(_p, Json.Write(o) + "\n"); _torn = false; _last = h;   // 다 적힌 뒤에만 다음 줄의 바탕이 됨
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
    /// <summary>그 사이의 것 (오래된 것부터). 지금 파일과 바로 앞 파일에서</summary>
    public List<Obj> Between(long from, long to, int max)
    {
        var r = new List<Obj>(); lock (_lk) foreach (var f in new[] { _p + ".1", _p }) try { if (File.Exists(f)) foreach (var l in File.ReadLines(f)) { int i = l.IndexOf("\"t\":", StringComparison.Ordinal); if (i < 0 || !long.TryParse(l.AsSpan(i + 4, Math.Max(0, l.IndexOfAny([',', '}'], i + 4) - i - 4)), out var t) || t < from || t > to) continue; if (Json.TryObj(l) is { } o) r.Add(o); if (r.Count >= max) return r; } } catch { } return r;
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
