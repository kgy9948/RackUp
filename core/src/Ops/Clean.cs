// 저장소 도구: 폴더별 사용량 · 찌꺼기 · 큰 파일 · 같은 파일 (StoraNow 에서 가져온 규칙). 오래 걸려서 모두 '작업'으로 돌고 중간에 멈출 수 있음
using System.Collections.Concurrent;
using System.IO.Enumeration;
using System.Security.Cryptography;

namespace RackUp;

public sealed class Job
{
    public string Id = U.B64(U.Rand(6)), Kind, Title, Error, Now = ""; public bool Done; public long Files, Bytes, Started = U.Now; public double Pct = -1; public Obj Result; public readonly CancellationTokenSource Cts = new();
    public readonly Dictionary<string, (long size, DateTime time)> Marks = new(); public readonly Dictionary<string, string> Paths = new();   // 지울 수 있는 것: 번호 → 실제 경로 (화면은 번호만 보냄)
    public Obj ToObj() => new("id", Id, "kind", Kind, "title", Title, "done", Done, "error", Error, "files", Files, "bytes", Bytes, "pct", Pct, "now", Now, "started", Started, "result", Done ? Result : null);
}

public sealed class Jobs
{
    readonly ConcurrentDictionary<string, Job> _j = new();
    public Job Start(string kind, string title, Action<Job> run)
    {
        if (_j.Values.Count(x => !x.Done) >= 4) throw new Fail("busy", L.S("다른 검사가 끝난 뒤에 하세요.", "Wait until the other scans finish.")); foreach (var o in _j.Values.Where(x => x.Done).OrderByDescending(x => x.Started).Skip(12)) _j.TryRemove(o.Id, out _);
        var j = new Job { Kind = kind, Title = title }; _j[j.Id] = j; var lang = L.Lang;
        new Thread(() => { L.Lang = lang; try { run(j); } catch (OperationCanceledException) { j.Error = L.S("멈췄습니다.", "Stopped."); } catch (Exception ex) { j.Error = ex.Message; } j.Done = true; }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start(); return j;
    }
    public Job Get(string id) => _j.TryGetValue(id ?? "", out var j) ? j : throw new Fail("gone", L.S("그 작업이 없습니다.", "No such job."));
    public List<Obj> List() => _j.Values.OrderByDescending(x => x.Started).Select(x => { var o = x.ToObj(); o.Remove("result"); return o; }).ToList();
    public void Stop(string id) => Get(id).Cts.Cancel();
}

public static class Clean
{
    static readonly EnumerationOptions One = new() { IgnoreInaccessible = true, AttributesToSkip = 0, RecurseSubdirectories = false };
    readonly record struct Ent(string Name, bool Dir, long Size, DateTime Time, DateTime Born);
    static IEnumerable<Ent> Ls(string dir) => new FileSystemEnumerable<Ent>(dir, (ref FileSystemEntry e) => new Ent(e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, e.LastWriteTimeUtc.UtcDateTime, e.CreationTimeUtc.UtcDateTime), One) { ShouldIncludePredicate = (ref FileSystemEntry e) => (e.Attributes & FileAttributes.ReparsePoint) == 0 };

    /// <summary>여러 스레드로 폴더를 훑음. dir(부모 경로, 항목들)</summary>
    static void Walk(IEnumerable<string> roots, Job j, Action<string, List<Ent>> visit)
    {
        var q = new BlockingCollection<string>(new ConcurrentStack<string>()); int open = 0; foreach (var r in roots) { Interlocked.Increment(ref open); q.Add(r); } if (open == 0) return; int n = Math.Clamp(Environment.ProcessorCount / 2, 2, 8);
        var ths = Enumerable.Range(0, n).Select(_ => new Thread(() =>
        {
            try
            {
                foreach (var d in q.GetConsumingEnumerable(j.Cts.Token)) try
                {
                    List<Ent> l; try { l = Ls(d).ToList(); } catch { l = new(); } foreach (var e in l) if (e.Dir) { Interlocked.Increment(ref open); q.Add(Path.Combine(d, e.Name)); } else { Interlocked.Increment(ref j.Files); Interlocked.Add(ref j.Bytes, e.Size); }
                    j.Now = d; visit(d, l);
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { Log.Write("scan: " + ex.Message); }   // 폴더 하나가 이상해도 나머지를 살펴보고 꼭 끝남
                finally { if (Interlocked.Decrement(ref open) == 0) q.CompleteAdding(); }
            }
            catch (OperationCanceledException) { }
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }).ToList(); ths.ForEach(t => t.Start()); ths.ForEach(t => t.Join()); j.Cts.Token.ThrowIfCancellationRequested();
    }

    // ── 폴더별 사용량 ──
    public static void Map(Job j, string root)
    {
        long used = 0; try { var di = new DriveInfo(App.Win ? Path.GetPathRoot(root) : root); used = root.TrimEnd('\\', '/').Length <= 3 ? di.TotalSize - di.TotalFreeSpace : 0; } catch { }
        var own = new ConcurrentDictionary<string, (long own, int files)>(); var kids = new ConcurrentDictionary<string, List<Ent>>(); var ext = new ConcurrentDictionary<string, long>();
        Walk(new[] { root }, j, (d, l) => { long s = 0; int c = 0; foreach (var e in l) if (!e.Dir) { s += e.Size; c++; ext.AddOrUpdate(Kind(e.Name), e.Size, (_, v) => v + e.Size); } own[d] = (s, c); kids[d] = l.Where(e => e.Dir).Concat(l.Where(e => !e.Dir).OrderByDescending(e => e.Size).Take(20)).ToList(); if (used > 0) j.Pct = Math.Min(99, 100.0 * j.Bytes / used); });
        // 아래에서 위로 더하기
        j.Now = ""; var tot = own.ToDictionary(x => x.Key, x => x.Value.own); foreach (var d in own.Keys.OrderByDescending(x => x.Length)) { var p = Path.GetDirectoryName(d); if (d != root && p != null && tot.ContainsKey(p)) tot[p] += tot[d]; }
        Obj Node(string d, int depth, long all) { var o = new Obj("name", d == root ? root : Path.GetFileName(d), "size", tot.GetValueOrDefault(d), "dir", true); if (depth > 0) { var ch = kids[d].Select(e => e.Dir ? (e, s: tot.GetValueOrDefault(Path.Combine(d, e.Name))) : (e, s: e.Size)).OrderByDescending(x => x.s).ToList(); var show = ch.Where(x => x.s > all / 2000).Take(40).ToList(); var l = show.Select(x => (object)(x.e.Dir ? Node(Path.Combine(d, x.e.Name), depth - 1, all) : new Obj("name", x.e.Name, "size", x.s, "dir", false))).ToList(); long rest = tot[d] - show.Sum(x => x.s); if (rest > 0) l.Add(new Obj("name", "", "size", rest, "rest", true)); o["kids"] = l; } return o; }
        long sum = tot.GetValueOrDefault(root); j.Result = new Obj("root", Node(root, 5, sum), "total", sum, "files", j.Files, "kinds", ext.OrderByDescending(x => x.Value).Select(x => new Obj("kind", x.Key, "size", x.Value)).ToList());
    }
    static readonly Dictionary<string, string> Kinds = new(StringComparer.OrdinalIgnoreCase);
    static Clean()
    {
        foreach (var (k, l) in new[] { ("video", "mp4 mkv avi mov webm ts m2ts wmv flv m4v"), ("image", "jpg jpeg png gif webp bmp tif tiff heic avif psd raw cr2 nef arw dng svg"), ("audio", "mp3 flac wav ogg opus m4a aac wma aiff"), ("archive", "zip 7z rar gz xz zst bz2 tar cab iso img vhd vhdx vmdk msi msix appx"), ("doc", "pdf doc docx xls xlsx ppt pptx hwp hwpx txt md csv json xml html epub"), ("app", "exe dll sys so ocx pak bin dat apk jar node pyd lib a o obj pdb") }) foreach (var e in l.Split(' ')) Kinds["." + e] = k;
    }
    static string Kind(string n) => Kinds.GetValueOrDefault(Path.GetExtension(n), "etc");

    // ── 큰 파일 · 같은 파일 (사용자 폴더 · 고른 드라이브. Windows 와 프로그램 폴더는 뺌) ──
    static bool SkipDir(string d) { var n = Path.GetFileName(d); if (!App.Win) return d is "/proc" or "/sys" or "/dev" or "/run" or "/snap" or "/boot" or "/usr" or "/lib" or "/etc" || n is ".git" or "node_modules"; var r = Path.GetPathRoot(d); return n is "$Recycle.Bin" or "System Volume Information" or ".git" or "node_modules" || Path.GetDirectoryName(d) == r && n is "Windows" or "ProgramData" or "Recovery" or "$WinREAgent" && Path.GetDirectoryName(d) == r; }
    static List<string> Starts(string root) { var l = new List<string>(); try { foreach (var d in Directory.GetDirectories(root)) if (!SkipDir(d) && (new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) == 0) l.Add(d); } catch { } return l; }
    static List<(string p, long s, DateTime t)> Files(Job j, string root, long min) { var b = new ConcurrentBag<(string, long, DateTime)>(); void V(string d, List<Ent> l) { foreach (var e in l) if (!e.Dir && e.Size >= min) b.Add((Path.Combine(d, e.Name), e.Size, e.Time)); } var o = Ls(root).Where(e => !e.Dir).ToList(); V(root, o); Walk(Starts(root), j, (d, l) => { l.RemoveAll(e => e.Dir && SkipDir(Path.Combine(d, e.Name))); V(d, l); }); return b.ToList(); }
    static Obj Item(Job j, (string p, long s, DateTime t) f) { var id = (j.Paths.Count + 1).ToString(); j.Paths[id] = f.p; j.Marks[id] = (f.s, f.t); return new Obj("id", id, "name", Path.GetFileName(f.p), "dir", Path.GetDirectoryName(f.p), "size", f.s, "time", U.Unix(f.t), "kind", Kind(f.p)); }
    public static void Large(Job j, string root, long min) { var l = Files(j, root, Math.Max(min, 1 << 20)); j.Result = new Obj("items", l.OrderByDescending(x => x.s).Take(300).Select(x => Item(j, x)).ToList(), "count", l.Count, "size", l.Sum(x => x.s)); }
    public static void Dup(Job j, string root, long min)
    {
        var l = Files(j, root, Math.Max(min, 64 << 10)); var gs = l.GroupBy(x => x.s).Where(g => g.Count() > 1).OrderByDescending(g => g.Key).ToList(); var res = new List<Obj>(); long waste = 0; int done = 0;
        foreach (var g in gs)
        {
            j.Cts.Token.ThrowIfCancellationRequested(); j.Pct = 100.0 * done++ / gs.Count; j.Now = g.First().p;
            // 앞뒤 64 KB 로 거르고, 남은 것만 전체를 비교
            foreach (var g2 in g.GroupBy(x => Hash(x.p, x.s, false, j)).Where(x => x.Key != null && x.Count() > 1)) foreach (var g3 in g2.GroupBy(x => g.Key <= 131072 ? g2.Key : Hash(x.p, x.s, true, j)).Where(x => x.Key != null && x.Count() > 1))
                { waste += g.Key * (g3.Count() - 1); res.Add(new Obj("size", g.Key, "items", g3.OrderBy(x => x.t).Select(x => Item(j, x)).ToList())); if (res.Count >= 300) goto end; }
        }
        end: j.Pct = 100; j.Result = new Obj("groups", res.OrderByDescending(x => x.Long("size") * ((List<Obj>)x["items"]).Count).ToList(), "waste", waste);
    }
    static string Hash(string p, long size, bool full, Job j)
    {
        try
        {
            using var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan); using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); var b = new byte[full ? 1 << 20 : 65536]; int n;
            if (full) while ((n = f.Read(b)) > 0) { j.Cts.Token.ThrowIfCancellationRequested(); h.AppendData(b, 0, n); } else { n = f.ReadAtLeast(b, b.Length, false); h.AppendData(b, 0, n); if (size > b.Length) { f.Seek(-Math.Min(b.Length, size - b.Length), SeekOrigin.End); n = f.ReadAtLeast(b, b.Length, false); h.AppendData(b, 0, n); } } return U.Hex(h.GetHashAndReset());
        }
        catch (OperationCanceledException) { throw; } catch { return null; }
    }
    /// <summary>검사 결과에 있던 것만 휴지통으로 (화면이 보낸 경로는 쓰지 않음)</summary>
    public static object Delete(Job j, List<string> ids, bool forever = false)
    {
        // 검사한 뒤에 바뀌거나 없어진 것은 세지 않음: 남겨 둔다던 한 벌이 그사이에 없어졌으면 마지막 것을 지우게 됨
        bool Same(string id) { try { if (!j.Paths.TryGetValue(id, out var p) || !j.Marks.TryGetValue(id, out var m)) return false; var f = new FileInfo(p); return f.Exists && f.Length == m.size && Math.Abs((f.LastWriteTimeUtc - m.time).TotalSeconds) < 2; } catch { return false; } }
        if (!j.Done || j.Kind is not ("large" or "dup")) throw new Fail("args", "job"); int n = 0, skip = 0, changed = 0; long freed = 0; var nobin = new List<object>(); string why = null;
        if (j.Kind == "dup") foreach (var g in (List<Obj>)j.Result["groups"]) if (((List<Obj>)g["items"]).Any(x => ids.Contains(x.Str("id"))) && !((List<Obj>)g["items"]).Any(x => !ids.Contains(x.Str("id")) && Same(x.Str("id")))) throw new Fail("args", L.S("같은 파일 가운데 하나는 남겨 두어야 합니다.", "Keep at least one copy of each file.") + L.S(" 남기려는 것이 검사한 뒤에 바뀌었을 수도 있으니 다시 살펴보세요.", " The one you keep may have changed since the scan; scan again."));
        foreach (var id in ids.Distinct()) if (j.Paths.TryGetValue(id, out var p)) { if (!Same(id)) { changed++; skip++; why ??= L.S("검사한 뒤에 바뀐 파일은 그대로 두었습니다.", "Files changed since the scan were left alone."); continue; } try { long s = new FileInfo(p).Length; if (forever) RackUp.Files.Erase(p); else RackUp.Files.Trash(p); freed += s; n++; j.Paths.Remove(id); } catch (Fail f) when (f.Code == "nobin") { nobin.Add(id); skip++; } catch (Exception ex) { skip++; why ??= ex is IOException io && ex is not FileNotFoundException ? RackUp.Files.Say(io) : ex.Message; } }
        return new Obj("deleted", n, "skipped", skip, "freed", freed, "nobin", nobin, "changed", changed, "why", why);
    }

    // ── 찌꺼기 ──
    sealed class Cat { public string Id, Name, Desc; public bool On, Admin, Special; public double Days; public Func<IEnumerable<string>> Dirs = () => []; public string[] Ext; public Func<IEnumerable<string>> Files = () => []; }
    static string LA => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); static string RA => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); static string PD => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); static string WinDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows); static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static IEnumerable<string> Sub(string d, string pat = "*") { try { return Directory.Exists(d) ? Directory.GetDirectories(d, pat) : []; } catch { return []; } }
    static readonly string[] CacheSubs = { "Cache", "Code Cache", "GPUCache", "Service Worker/CacheStorage", "Service Worker/ScriptCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache" };
    static IEnumerable<string> Browsers()
    {
        string[] ch = App.Win ? new[] { @"Google\Chrome", @"Microsoft\Edge", @"BraveSoftware\Brave-Browser", @"Naver\Naver Whale", "Vivaldi", "Chromium" }.Select(x => Path.Combine(LA, x, "User Data")).ToArray() : new[] { "google-chrome", "chromium", "microsoft-edge", "BraveSoftware/Brave-Browser", "vivaldi" }.Select(x => Home + "/.cache/" + x).ToArray();
        foreach (var u in ch) foreach (var p in Sub(u).Where(p => Path.GetFileName(p) is "Default" or "Guest Profile" || Path.GetFileName(p).StartsWith("Profile "))) foreach (var c in CacheSubs) yield return Path.Combine(p, c);
        foreach (var p in Sub(App.Win ? LA + @"\Mozilla\Firefox\Profiles" : Home + "/.cache/mozilla/firefox")) { yield return Path.Combine(p, "cache2"); yield return Path.Combine(p, "startupCache"); }
    }
    static List<Cat> Cats() => App.Win ? new()
    {
        new() { Id = "temp", On = true, Days = 1, Name = L.S("임시 파일", "Temporary files"), Desc = L.S("하루 넘게 쓰지 않은 사용자 임시 파일", "Your temporary files older than a day"), Dirs = () => [Path.GetTempPath()] },
        new() { Id = "wintemp", On = true, Days = 1, Admin = true, Name = L.S("Windows 임시 파일", "Windows temporary files"), Desc = L.S("Windows\\Temp 의 하루 넘은 파일", "Files in Windows\\Temp older than a day"), Dirs = () => [Path.Combine(WinDir, "Temp")] },
        new() { Id = "bin", Special = true, Name = L.S("휴지통", "Recycle Bin"), Desc = L.S("모든 드라이브의 휴지통. 비우면 되살릴 수 없습니다", "All drives. Emptied files cannot be restored") },
        new() { Id = "wu", On = true, Admin = true, Days = 3, Name = L.S("받아 둔 Windows 업데이트", "Downloaded Windows updates"), Desc = L.S("설치를 마친 업데이트 파일", "Files of updates already installed"), Dirs = () => [Path.Combine(WinDir, @"SoftwareDistribution\Download")] },
        new() { Id = "do", On = true, Admin = true, Name = L.S("배달 최적화 캐시", "Delivery Optimization cache"), Desc = L.S("다른 PC 와 업데이트를 나누려고 둔 파일", "Kept to share updates with other PCs"), Dirs = () => [Path.Combine(WinDir, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache")] },
        new() { Id = "wer", On = true, Name = L.S("오류 보고서", "Error reports"), Desc = L.S("앱이 멈췄을 때 Windows 가 남긴 기록", "Records Windows keeps when apps crash"), Dirs = () => [Path.Combine(PD, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(PD, @"Microsoft\Windows\WER\ReportQueue"), Path.Combine(LA, @"Microsoft\Windows\WER")] },
        new() { Id = "logs", On = true, Admin = true, Days = 7, Name = L.S("오래된 Windows 기록", "Old Windows logs"), Desc = L.S("7일 넘은 설치 · 구성 요소 기록", "Setup and component logs older than 7 days"), Ext = [".log", ".etl", ".cab", ".old"], Dirs = () => [Path.Combine(WinDir, "Logs"), Path.Combine(WinDir, "Panther")] },
        new() { Id = "browser", On = true, Name = L.S("브라우저 캐시", "Browser caches"), Desc = L.S("로그인과 방문 기록은 그대로 둡니다", "Sign-ins and history are kept"), Dirs = Browsers },
        new() { Id = "apps", On = true, Name = L.S("앱 캐시", "App caches"), Desc = "Discord · Slack · Teams · VS Code · Notion", Dirs = () => new[] { "discord", "Slack", @"Microsoft\Teams", "Code", "Notion" }.SelectMany(a => CacheSubs.Append("CachedData").Select(c => Path.Combine(RA, a, c))) },
        new() { Id = "shader", Name = L.S("셰이더 캐시", "Shader caches"), Desc = L.S("지우면 게임이 처음 켜질 때 잠시 느려집니다", "Games start slower once after clearing"), Dirs = () => [Path.Combine(LA, "D3DSCache"), Path.Combine(LA, @"NVIDIA\DXCache"), Path.Combine(LA, @"NVIDIA\GLCache"), Path.Combine(LA, @"AMD\DxCache"), Path.Combine(LA, @"AMD\VkCache")] },
        new() { Id = "dumps", Admin = true, Name = L.S("메모리 덤프", "Memory dumps"), Desc = L.S("파란 화면 · 앱 멈춤 분석용 파일", "For analysing blue screens and crashes"), Ext = [".dmp", ".mdmp", ".hdmp"], Dirs = () => [Path.Combine(WinDir, "Minidump"), Path.Combine(WinDir, "LiveKernelReports"), Path.Combine(LA, "CrashDumps")], Files = () => [Path.Combine(WinDir, "MEMORY.DMP")] },
        new() { Id = "dev", Name = L.S("개발 도구 캐시", "Developer caches"), Desc = L.S("npm · pip · NuGet · Yarn 이 받아 둔 파일 (다시 받아집니다)", "npm, pip, NuGet, Yarn downloads (fetched again when needed)"), Dirs = () => [Path.Combine(LA, "npm-cache"), Path.Combine(LA, @"pip\Cache"), Path.Combine(LA, @"NuGet\v3-cache"), Path.Combine(LA, @"Yarn\Cache")] },
    } : new()
    {
        new() { Id = "temp", On = true, Days = 7, Name = L.S("임시 파일", "Temporary files"), Desc = L.S("/tmp · /var/tmp 의 7일 넘은 내 파일", "Your files in /tmp and /var/tmp older than 7 days"), Dirs = () => ["/tmp", "/var/tmp"] },
        new() { Id = "thumbs", On = true, Name = L.S("미리보기 그림", "Thumbnails"), Desc = "~/.cache/thumbnails", Dirs = () => [Home + "/.cache/thumbnails"] },
        new() { Id = "browser", On = true, Name = L.S("브라우저 캐시", "Browser caches"), Desc = L.S("로그인과 방문 기록은 그대로 둡니다", "Sign-ins and history are kept"), Dirs = Browsers },
        new() { Id = "bin", On = false, Days = 0, Name = L.S("휴지통", "Trash"), Desc = L.S("비우면 되살릴 수 없습니다", "Emptied files cannot be restored"), Dirs = () => [Home + "/.local/share/Trash/files", Home + "/.local/share/Trash/info"] },
        new() { Id = "apt", On = true, Admin = true, Name = L.S("받아 둔 패키지", "Downloaded packages"), Desc = "/var/cache/apt/archives", Ext = [".deb"], Dirs = () => ["/var/cache/apt/archives"] },
        new() { Id = "dev", Name = L.S("개발 도구 캐시", "Developer caches"), Desc = "npm · pip · yarn", Dirs = () => [Home + "/.npm/_cacache", Home + "/.cache/pip", Home + "/.cache/yarn"] },
    };
    /// <summary>리눅스의 /tmp 에는 도는 프로그램의 통로(크기 0 인 소켓 · 잠금 파일)와 그 폴더가 오래된 채로 있음: 지우면 tmux · X · ssh 가 끊기므로 둠</summary>
    static bool Live(string d) => System.Text.RegularExpressions.Regex.IsMatch(d, @"^/(var/)?tmp/(\.[^/]+-unix|\.X\d+-lock|tmux-|screen|ssh-|systemd-private-|snap[.-]|\.mount_|dbus-)");
    static List<(string p, long s)> Find(Cat c, Job j)
    {
        var b = new ConcurrentBag<(string, long)>(); var cut = DateTime.UtcNow.AddDays(-c.Days); foreach (var f in c.Files()) try { var i = new FileInfo(f); if (i.Exists) b.Add((f, i.Length)); } catch { }
        Walk(c.Dirs().Where(Directory.Exists).Distinct().ToList(), j, (d, l) => { foreach (var e in l) if (!e.Dir && (App.Win || c.Id != "temp" || e.Size > 0 && !Live(d)) && (c.Days <= 0 || e.Time < cut && e.Born < cut) && (c.Ext == null || c.Ext.Contains(Path.GetExtension(e.Name).ToLowerInvariant()))) b.Add((Path.Combine(d, e.Name), e.Size)); }); return b.ToList();
    }
    public static void JunkScan(Job j)
    {
        var r = new List<Obj>(); var cs = Cats(); int i = 0;
        foreach (var c in cs) { j.Pct = 100.0 * i++ / cs.Count; j.Now = c.Name; long s; long n; if (c.Special) (s, n) = Win.WDisks.Bin(); else { var l = Find(c, j); s = l.Sum(x => x.s); n = l.Count; } r.Add(new Obj("id", c.Id, "name", c.Name, "desc", c.Desc, "on", c.On && s > 0, "size", s, "count", n, "admin", c.Admin)); }
        j.Pct = 100; j.Result = new Obj("cats", r);
    }
    public static void JunkClean(Job j, List<string> ids)
    {
        long freed = 0; int skip = 0, n = 0; var cs = Cats().Where(c => ids.Contains(c.Id)).ToList(); int k = 0;
        foreach (var c in cs)
        {
            j.Pct = 100.0 * k++ / cs.Count; j.Now = c.Name; if (c.Special) { freed += Win.WDisks.Bin().size; Win.WDisks.EmptyBin(); freed -= Win.WDisks.Bin().size; continue; }
            foreach (var (p, s) in Find(c, j)) { j.Cts.Token.ThrowIfCancellationRequested(); try { var a = File.GetAttributes(p); if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(p, a & ~FileAttributes.ReadOnly); File.Delete(p); freed += s; n++; } catch { skip++; } } foreach (var d in c.Dirs().Where(Directory.Exists)) Empty(d, DateTime.UtcNow.AddDays(-c.Days));
        }
        j.Pct = 100; j.Result = new Obj("freed", freed, "deleted", n, "skipped", skip);
    }
    /// <summary>빈 폴더 치우기. 방금 만든 폴더는 도는 프로그램이 곧 쓸 것이라 둠 (지우기 전의 때로 봄: 안의 것을 지우면 폴더의 때가 바뀜)</summary>
    static void Empty(string d, DateTime cut) { try { foreach (var s in Directory.GetDirectories(d)) { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue; if (Directory.GetCreationTimeUtc(s) > cut || !App.Win && Live(s)) continue; Empty(s, cut); try { Directory.Delete(s); } catch { } } } catch { } }
}
