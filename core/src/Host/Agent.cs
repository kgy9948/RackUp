// 일꾼: 서비스(LocalService)로 돌 때 파일 · 터미널 · 화면 잠금처럼 '로그인한 사용자'로 해야 하는 일을 사용자 앱이 대신 한다.
// 서비스가 아닐 때는 같은 프로세스에서 바로 함.
using System.Collections.Concurrent;
using RackUp.Win;

namespace RackUp;

public interface ITerm : IDisposable { Task<int> Read(byte[] b, CancellationToken ct); void Write(ReadOnlySpan<byte> b); void Resize(int c, int r); }

public static class Agent
{
    static readonly string[] Side = { "file.", "clean.", "disk.map", "job.", "startup.", "proc.start", "mem.trim" };
    public static bool Is(string op) => Side.Any(x => op.StartsWith(x, StringComparison.Ordinal));
    public static Line Need(Host h) => h.Pipe?.Agent ?? throw new Fail("no_user", L.S("PC 에 로그인해서 RackUp 앱이 켜져 있어야 쓸 수 있습니다.", "Someone must be signed in on the PC with the RackUp app running."));
    public static object Forward(Host h, string op, Obj a) => Need(h).Call("run", new Obj("op", op, "args", a, "roots", h.Cfg.Roots), 600000);

    // ── 파일 조각 ──
    /// <summary>지금 오가는 파일 조각 수 (끄기 전에 살필 때). 조각 사이의 짧은 틈은 20초까지 이어진 것으로 봄</summary>
    public static int Busy => Math.Max(Volatile.Read(ref _moving), Environment.TickCount64 - Volatile.Read(ref _moved) < 20000 ? 1 : 0); static int _moving; static long _moved = -1L << 40;
    static async Task<T> Move<T>(Func<Task<T>> f) { Interlocked.Increment(ref _moving); try { return await f(); } finally { Interlocked.Decrement(ref _moving); Volatile.Write(ref _moved, Environment.TickCount64); } }
    public static Task Download(Host h, string path, long from, long to, Func<string, long, Task> head, Stream o, CancellationToken ct) => Move(async () => { await Download1(h, path, from, to, head, o, ct); return 0; });
    static async Task Download1(Host h, string path, long from, long to, Func<string, long, Task> head, Stream o, CancellationToken ct)
    {
        if (!App.Split)
        {
            var (f, name) = h.Files.OpenRead(path); await using (f) { long n = f.Length; if (to < 0 || to >= n) to = n - 1; if (from < 0) from = 0; await head(name, n); if (from >= n) return; f.Position = from; var b = new byte[1 << 17]; long left = to - from + 1; while (left > 0) { int r = await f.ReadAsync(b.AsMemory(0, (int)Math.Min(b.Length, left)), ct); if (r == 0) break; await o.WriteAsync(b.AsMemory(0, r), ct); left -= r; } } return;
        }
        var g = Need(h); bool first = true; long pos = Math.Max(0, from);
        while (true) { var r = (Obj)g.Call("read", new Obj("path", path, "off", pos, "len", 1 << 19, "roots", h.Cfg.Roots)); long n = r.Long("size"); if (first) { await head(r.Str("name"), n); first = false; if (to < 0 || to >= n) to = n - 1; } var d = Convert.FromBase64String(r.Str("data", "")); if (d.Length == 0 || pos > to) return; int c = (int)Math.Min(d.Length, to - pos + 1); await o.WriteAsync(d.AsMemory(0, c), ct); pos += c; if (pos > to) return; }
    }
    static readonly ConcurrentDictionary<string, (long off, Obj r, long at)> Fin = new();
    /// <summary>tag = 파일 하나를 올리는 동안 같은 값. 마지막 조각의 답만 못 받고 다시 보낸 것이면 앞의 답을 그대로 줌 (같은 파일이 두 번 생기지 않게)</summary>
    public static async Task<Obj> Upload(Host h, string dir, string name, long off, bool end, Stream i, CancellationToken ct, string tag = null, long size = -1, bool id = false)
    {
        var key = tag + "/" + dir + "/" + name; if (id && end && Fin.TryGetValue(key, out var was) && was.off == off) { await i.CopyToAsync(Stream.Null, ct); return was.r; }
        var r = await Move(() => Upload1(h, dir, name, off, end, i, ct, tag, size)); if (id && end) { foreach (var k in Fin.Where(x => U.Now - x.Value.at > 600).Select(x => x.Key)) Fin.TryRemove(k, out _); Fin[key] = (off, r, U.Now); } return r;
    }
    public static object Drop(Host h, string dir, string name, string tag) => App.Split ? Need(h).Call("drop", new Obj("dir", dir, "name", name, "tag", tag, "roots", h.Cfg.Roots)) : h.Files.Drop(dir, name, tag);
    static async Task<Obj> Upload1(Host h, string dir, string name, long off, bool end, Stream i, CancellationToken ct, string tag, long size)
    {
        if (!App.Split) { var (f, part, fin) = h.Files.OpenWrite(dir, name, off, tag, size); long pos; try { await using (f) { await i.CopyToAsync(f, 1 << 17, ct); await f.FlushAsync(ct); pos = f.Position; } } catch (IOException ex) when (ex is not Microsoft.AspNetCore.Connections.ConnectionResetException) { throw RackUp.Files.Broke(ex, part); } if (end && size >= 0 && pos != size) throw new Fail("offset", L.S("받은 크기가 보낸 것과 다릅니다. 다시 올리세요.", "The received size differs from what was sent. Upload it again.")); return new Obj("pos", pos, "name", end ? Files.Finish(part, fin) : null); }
        var g = Need(h); var b = new byte[1 << 19]; Obj last = new("pos", off);
        while (true) { int n = await i.ReadAtLeastAsync(b, b.Length, false, ct); bool fin = n < b.Length; last = (Obj)g.Call("write", new Obj("dir", dir, "name", name, "off", off, "tag", tag, "size", size, "data", Convert.ToBase64String(b, 0, n), "end", end && fin, "roots", h.Cfg.Roots)); off += n; if (fin) return last; }
    }

    // ── 터미널 ──
    sealed class Direct(IPty p) : ITerm { public async Task<int> Read(byte[] b, CancellationToken ct) => await Task.Run(() => { try { return p.Out.Read(b, 0, b.Length); } catch { return 0; } }, ct); public void Write(ReadOnlySpan<byte> b) { p.In.Write(b); p.In.Flush(); } public void Resize(int c, int r) => p.Resize(c, r); public void Dispose() => p.Dispose(); }
    sealed class Far : ITerm
    {
        readonly Line _l; readonly string _id; readonly System.Threading.Channels.Channel<byte[]> _c = System.Threading.Channels.Channel.CreateUnbounded<byte[]>(); byte[] _rest = []; public static readonly ConcurrentDictionary<string, Far> All = new();
        public Far(Line l, string shell, string dir, int c, int r) { _l = l; _id = U.B64(U.Rand(9)); All[_id] = this; l.OnEvent = (ev, d) => { if (All.TryGetValue(d.Str("id", ""), out var t)) { if (ev == "term") t._c.Writer.TryWrite(Convert.FromBase64String(d.Str("data", ""))); else if (ev == "termend") t._c.Writer.TryComplete(); } }; l.Closed += () => _c.Writer.TryComplete(); l.Call("term", new Obj("id", _id, "shell", shell, "dir", dir, "c", c, "r", r)); }
        public async Task<int> Read(byte[] b, CancellationToken ct) { if (_rest.Length == 0) { try { _rest = await _c.Reader.ReadAsync(ct); } catch (System.Threading.Channels.ChannelClosedException) { return 0; } } int n = Math.Min(b.Length, _rest.Length); Array.Copy(_rest, b, n); _rest = _rest[n..]; return n; }
        public void Write(ReadOnlySpan<byte> b) => _l.Event("termin", new Obj("id", _id, "data", Convert.ToBase64String(b))); public void Resize(int c, int r) => _l.Event("termsize", new Obj("id", _id, "c", c, "r", r)); public void Dispose() { All.TryRemove(_id, out _); _l.Event("termclose", new Obj("id", _id)); }
    }
    public static IPty OpenPty(string shell, string dir, int c, int r) => App.Win ? WPty.Open(shell, dir, c, r) : Lin.LPty.Open(shell, dir, c, r);
    public static ITerm Term(Host h, string shell, int c, int r) { var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); return App.Split ? new Far(Need(h), shell, "", c, r) : new Direct(OpenPty(shell, home, c, r)); }

    /// <summary>사용자 앱 쪽: 서비스에 붙어 맡은 일을 함 (rackup agent)</summary>
    public static int Run(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var l = LocalPipe.Connect(2000); if (l == null) { if (ct.WaitHandle.WaitOne(5000)) break; continue; }
            var h = Host.Light(); var terms = new ConcurrentDictionary<string, IPty>();
            l.OnCall = (op, a) =>
            {
                h.Cfg.Roots = a.List("roots")?.OfType<Obj>().ToList() ?? new();
                switch (op)
                {
                    case "run": { var n = a.Str("op"); if (!Is(n) || !Ops.All.TryGetValue(n, out var o)) throw new Fail("forbidden", n); return o.Run(new Ctx { H = h, Local = true }, a.Sub("args") ?? new()); }
                    case "read": { var (f, name) = h.Files.OpenRead(a.Str("path")); using (f) { var b = new byte[Math.Clamp(a.Int("len"), 1, 1 << 20)]; f.Position = Math.Min(a.Long("off"), f.Length); int n = f.ReadAtLeast(b, b.Length, false); return new Obj("name", name, "size", f.Length, "data", Convert.ToBase64String(b, 0, n)); } }
                    case "write": { var (f, part, fin) = h.Files.OpenWrite(a.Str("dir"), a.Str("name"), a.Long("off"), a.Str("tag"), a.Long("size", -1)); long pos; try { using (f) { f.Write(Convert.FromBase64String(a.Str("data", ""))); pos = f.Position; } } catch (IOException ex) { throw RackUp.Files.Broke(ex, part); } if (a.Bool("end") && a.Long("size", -1) is >= 0 and var sz && pos != sz) throw new Fail("offset", L.S("받은 크기가 보낸 것과 다릅니다. 다시 올리세요.", "The received size differs from what was sent. Upload it again.")); return new Obj("pos", pos, "name", a.Bool("end") ? Files.Finish(part, fin) : null); }
                    case "drop": return h.Files.Drop(a.Str("dir"), a.Str("name"), a.Str("tag"));
                    case "look": return MemAuto.LookHere(); case "close": return new Obj("n", WProg.Close(a.List("pids").Select(x => Convert.ToInt32(x)).ToHashSet())); case "tune": return a.Bool("read") ? WMem.TuneState(WMem.Tunes.First(t => !t.Machine)) : WMem.TuneSet(WMem.Tunes.First(t => !t.Machine).Id, a.Bool("on"), a.Str("back"));
                    case "now": return NowUser.Do(h, a.Str("what"), a.Sub("args") ?? new());
                    case "lock": WPower.Now("lock"); return new Obj("ok", true);
                    case "term":
                    {
                        var id = a.Str("id"); var p = OpenPty(a.Str("shell"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), a.Int("c", 80), a.Int("r", 24)); terms[id] = p;
                        new Thread(() => { var b = new byte[32768]; try { int n; while ((n = p.Out.Read(b, 0, b.Length)) > 0) l.Event("term", new Obj("id", id, "data", Convert.ToBase64String(b, 0, n))); } catch { } l.Event("termend", new Obj("id", id)); if (terms.TryRemove(id, out var q)) q.Dispose(); }) { IsBackground = true }.Start(); return new Obj("ok", true);
                    }
                }
                throw new Fail("no_op", op);
            };
            l.OnEvent = (ev, d) => { if (!terms.TryGetValue(d.Str("id", ""), out var p)) return; if (ev == "termin") { p.In.Write(Convert.FromBase64String(d.Str("data", ""))); p.In.Flush(); } else if (ev == "termsize") p.Resize(d.Int("c", 80), d.Int("r", 24)); else if (ev == "termclose" && terms.TryRemove(d.Str("id"), out var q)) q.Dispose(); };
            try { l.Call("agent", new()); } catch { l.Dispose(); if (ct.WaitHandle.WaitOne(10000)) break; continue; }
            while (l.Open && !ct.WaitHandle.WaitOne(1000)) { } foreach (var t in terms.Values) t.Dispose(); l.Dispose();
        }
        return 0;
    }
}
