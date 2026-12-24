// 파일 탐색기: 허용한 폴더(루트) 안에서만. 주소는 "/<루트 이름표>/하위/파일" 이라 절대 경로를 받지 않는다.
//  - '..' · 드라이브 · 다른 스트림(:) · 장치 이름 · 끝의 점과 빈칸을 거절
//  - 중간의 링크(바로 가기 폴더 · 심볼릭 링크)가 루트 밖을 가리키면 거절, 파일은 연 다음 실제 위치를 한 번 더 확인
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RackUp;

public sealed class Files(Config cfg)
{
    public sealed record Root(string Id, string Path, bool Write, string Name);
    public List<Root> Roots() => cfg.Roots.Select(r => { var p = Trim(r.Str("path")); return new Root(U.Sha(p.ToLowerInvariant())[..8], p, r.Bool("write"), Name(p)); }).ToList();
    static string Trim(string p) { var t = p.TrimEnd('\\', '/'); return t.Length == 0 ? "/" : t.Length == 2 && t[1] == ':' ? t + "\\" : t; }
    static string Name(string p) => Path.GetFileName(p) is { Length: > 0 } n ? n : p;
    static readonly HashSet<string> Dev = new(StringComparer.OrdinalIgnoreCase) { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "CONIN$", "CONOUT$" };
    static Fail No(string why = null) => new("path", why ?? L.S("허용한 폴더 밖입니다.", "Outside the allowed folders."));

    /// <summary>이름 하나가 안전한지 (새 폴더 · 이름 바꾸기 · 올리기)</summary>
    public static string SafeName(string n)
    {
        if (!App.Win) { if (string.IsNullOrEmpty(n) || n.Length > 250 || n is "." or ".." || n.Any(c => char.IsControl(c) || c == '/')) throw No(L.S("쓸 수 없는 이름입니다: ", "This name cannot be used: ") + U.Clean(n, 60)); return n; }
        if (string.IsNullOrWhiteSpace(n) || n.Length > 200 || n is "." or ".." || n.Any(c => char.IsControl(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|') || n.EndsWith('.') || n.EndsWith(' ') || n.StartsWith(' ') || Dev.Contains(n.Split('.')[0].Trim())) throw No(L.S("쓸 수 없는 이름입니다: ", "This name cannot be used: ") + U.Clean(n, 60));
        return n;
    }
    static bool Inside(string root, string p) { var c = App.Win ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal; var r = root.TrimEnd('\\', '/'); return p.Equals(r, c) || p.TrimEnd('\\', '/').Equals(r, c) || p.StartsWith(r + Path.DirectorySeparatorChar, c); }

    /// <summary>주소 → 실제 경로. mustExist=false 면 마지막 이름은 아직 없어도 됨</summary>
    public (string full, Root root) Resolve(string addr, bool write = false, bool mustExist = true)
    {
        if (addr == null || addr.Length > 2000 || addr.Contains('\0')) throw No(); var parts = addr.Split('/', StringSplitOptions.RemoveEmptyEntries); if (parts.Length == 0) throw No();
        var root = Roots().FirstOrDefault(r => r.Id == parts[0]) ?? throw No(); if (write && !root.Write) throw new Fail("readonly", L.S("읽기만 허용한 폴더입니다.", "This folder is read-only."));
        var full = root.Path; var real = Real(root.Path);
        for (int i = 1; i < parts.Length; i++)
        {
            // 이미 있는 파일은 이상한 이름(끝에 점 등)일 수 있지만, 우회에 쓰이는 것은 모두 막는다
            full = Path.Combine(full, SafeName(parts[i])); bool last = i == parts.Length - 1;
            if (!Exists(full)) { if (last && !mustExist) break; throw new Fail("gone", L.S("그 파일이나 폴더가 없습니다.", "No such file or folder.")); }
            if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) { var t = Real(full); if (!Inside(real, t)) throw No(L.S("링크가 허용한 폴더 밖을 가리킵니다.", "The link points outside the allowed folders.")); }
        }
        if (!Inside(root.Path, Path.GetFullPath(full))) throw No(); return (full, root);
    }
    static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);
    static string Real(string p) { try { FileSystemInfo f = Directory.Exists(p) ? new DirectoryInfo(p) : new FileInfo(p); return (f.ResolveLinkTarget(true)?.FullName ?? f.FullName).TrimEnd('\\', '/') is { Length: > 0 } r ? r : "/"; } catch (IOException) { throw No(); } }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern unsafe int GetFinalPathNameByHandleW(SafeFileHandle h, char* b, int n, uint f);
    /// <summary>연 파일이 정말 루트 안인지 (확인과 열기 사이에 링크로 바꿔치기하는 것 막기)</summary>
    public static unsafe void Verify(FileStream f, Root root)
    {
        string p; if (App.Win) { var b = stackalloc char[4096]; int n = GetFinalPathNameByHandleW(f.SafeFileHandle, b, 4096, 0); if (n <= 0 || n >= 4096) return; p = new string(b, 0, n); p = p.StartsWith(@"\\?\UNC\") ? @"\\" + p[8..] : p.StartsWith(@"\\?\") ? p[4..] : p; }
        else p = new FileInfo("/proc/self/fd/" + f.SafeFileHandle.DangerousGetHandle()).ResolveLinkTarget(true)?.FullName ?? f.Name;
        if (!Inside(Real(root.Path), p)) { f.Dispose(); throw No(); }
    }

    public Obj List(string addr)
    {
        if (string.IsNullOrEmpty(addr) || addr == "/") return new Obj("path", "/", "write", false, "items", Roots().Select(r => (object)new Obj("name", r.Name, "path", "/" + r.Id, "dir", true, "write", r.Write, "hint", r.Path, "there", Directory.Exists(r.Path))).ToList());
        var (full, root) = Resolve(addr); if (!Directory.Exists(full)) throw new Fail("gone", L.S("폴더가 아닙니다.", "Not a folder.")); var l = new List<object>(); int more = 0;
        try
        {
            foreach (var f in new DirectoryInfo(full).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }))
            {
                if (l.Count >= 5000) { more++; continue; } bool d = (f.Attributes & FileAttributes.Directory) != 0;
                l.Add(new Obj("name", f.Name, "path", addr.TrimEnd('/') + "/" + f.Name, "dir", d, "size", d ? 0 : ((FileInfo)f).Length, "time", U.Unix(f.LastWriteTimeUtc), "hidden", (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || f.Name.StartsWith('.'), "link", (f.Attributes & FileAttributes.ReparsePoint) != 0));
            }
        }
        catch (UnauthorizedAccessException) { throw new NeedAdmin(L.S("이 폴더를 볼 권한이 없습니다.", "No permission to view this folder.")); }
        return new Obj("path", addr, "write", root.Write, "items", l.Cast<Obj>().OrderByDescending(x => x.Bool("dir")).ThenBy(x => x.Str("name"), StringComparer.OrdinalIgnoreCase).ToList(), "more", more, "free", Free(full));
    }
    static long Free(string p) { try { return new DriveInfo(App.Win ? Path.GetPathRoot(p) : p).AvailableFreeSpace; } catch { return -1; } }
    static T Io<T>(Func<T> f) { try { return f(); } catch (UnauthorizedAccessException) { throw new NeedAdmin(L.S("권한이 없어 바꿀 수 없습니다.", "No permission to change this.")); } catch (IOException ex) { throw new Fail("io", ex.Message); } }

    public object MkDir(string addr, string name) => Io(() => { SafeName(name); var (p, _) = Resolve(addr + "/" + name, true, false); if (Exists(p)) throw new Fail("exists", L.S("같은 이름이 이미 있습니다.", "That name is taken.")); Directory.CreateDirectory(p); return new Obj("ok", true); });
    public object Rename(string addr, string name) => Io(() =>
    {
        SafeName(name); var (p, r) = Resolve(addr, true); NotRoot(p, r); var to = Path.Combine(Path.GetDirectoryName(p)!, name); if (Exists(to) && !to.Equals(p, StringComparison.OrdinalIgnoreCase)) throw new Fail("exists", L.S("같은 이름이 이미 있습니다.", "That name is taken."));
        if (Directory.Exists(p)) Directory.Move(p, to); else File.Move(p, to); return new Obj("ok", true);
    });
    static void NotRoot(string p, Root r) { if (Trim(p).Equals(Trim(r.Path), StringComparison.OrdinalIgnoreCase)) throw No(L.S("허용한 폴더 자체는 바꿀 수 없습니다.", "The allowed folder itself cannot be changed.")); }
    /// <summary>Windows = 휴지통으로. Linux = 휴지통(XDG)으로</summary>
    public object Delete(List<string> addrs) => Io(() => { int n = 0; foreach (var a in addrs.Take(1000)) { var (p, r) = Resolve(a, true); NotRoot(p, r); Trash(p); n++; } return new Obj("deleted", n); });
    public static void Trash(string p)
    {
        if (App.Win) { Win.WDisks.Recycle(p); return; }
        var dir = Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } x ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share"), "Trash"); Directory.CreateDirectory(dir + "/files"); Directory.CreateDirectory(dir + "/info");
        var n = Path.GetFileName(p); var to = n; for (int i = 2; Exists(dir + "/files/" + to); i++) to = n + "." + i;
        File.WriteAllText(dir + "/info/" + to + ".trashinfo", "[Trash Info]\nPath=" + Uri.EscapeDataString(p).Replace("%2F", "/") + "\nDeletionDate=" + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + "\n");
        if (Directory.Exists(p)) { try { Directory.Move(p, dir + "/files/" + to); } catch (IOException) { CopyTree(p, dir + "/files/" + to); Directory.Delete(p, true); } } else File.Move(p, dir + "/files/" + to);
    }
    public object Paste(List<string> from, string toDir, bool move) => Io(() =>
    {
        var (dst, _) = Resolve(toDir, true); int n = 0;
        foreach (var a in from.Take(1000))
        {
            var (p, r) = Resolve(a, move); NotRoot(p, r); if (Inside(p, dst)) throw No(L.S("폴더를 자기 안으로 옮길 수 없습니다.", "A folder cannot go inside itself.")); var to = Free(dst, Path.GetFileName(p));
            if (Directory.Exists(p)) { if (move) try { Directory.Move(p, to); } catch (IOException) { CopyTree(p, to); Directory.Delete(p, true); } else CopyTree(p, to); } else if (move) File.Move(p, to); else File.Copy(p, to); n++;
        }
        return new Obj("done", n);
    });
    static string Free(string dir, string name) { var to = Path.Combine(dir, name); for (int i = 2; Exists(to); i++) to = Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + " (" + i + ")" + Path.GetExtension(name)); return to; }
    static void CopyTree(string a, string b)
    {
        Directory.CreateDirectory(b);
        foreach (var f in new DirectoryInfo(a).EnumerateFileSystemInfos()) { if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue; var t = Path.Combine(b, f.Name); if (f is DirectoryInfo) CopyTree(f.FullName, t); else File.Copy(f.FullName, t); }
    }
    /// <summary>글 파일 보기 (1 MB 까지)</summary>
    public Obj Text(string addr) => Io(() =>
    {
        var (p, r) = Resolve(addr); using var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); Verify(f, r); if (f.Length > 1 << 20) throw new Fail("big", L.S("1 MB 가 넘는 파일은 받아서 보세요.", "Files over 1 MB must be downloaded."));
        var b = new byte[f.Length]; f.ReadExactly(b); if (b.Take(8000).Any(x => x == 0)) throw new Fail("binary", L.S("글 파일이 아닙니다.", "Not a text file.")); return new Obj("text", System.Text.Encoding.UTF8.GetString(b), "write", r.Write, "time", U.Unix(File.GetLastWriteTimeUtc(p)));
    });
    public object SaveText(string addr, string text, long time) => Io(() =>
    {
        var (p, r) = Resolve(addr, true); if ((text ?? "").Length > 1 << 20) throw new Fail("big", "1 MB"); if (time > 0 && Math.Abs(U.Unix(File.GetLastWriteTimeUtc(p)) - time) > 1) throw new Fail("changed", L.S("그사이에 다른 곳에서 바뀐 파일입니다. 다시 열어 보세요.", "The file changed meanwhile. Open it again."));
        using (var f = new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { Verify(f, r); f.SetLength(0); f.Write(new System.Text.UTF8Encoding(false).GetBytes(text ?? "")); } return new Obj("ok", true, "time", U.Unix(File.GetLastWriteTimeUtc(p)));
    });
    public (FileStream f, string name) OpenRead(string addr) { var (p, r) = Resolve(addr); if (Directory.Exists(p)) throw new Fail("args", L.S("폴더는 받을 수 없습니다.", "Folders cannot be downloaded.")); return Io(() => { var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan); Verify(f, r); return (f, Path.GetFileName(p)); }); }
    /// <summary>올리기: 임시 이름으로 받고 끝나면 제 이름으로 (끊기면 이어서). 같은 이름이 있으면 '(2)'</summary>
    public (FileStream f, string part, string final) OpenWrite(string dirAddr, string name, long offset)
    {
        SafeName(name); var (dir, root) = Resolve(dirAddr, true); if (!Directory.Exists(dir)) throw No(); var part = Path.Combine(dir, "." + U.Cut(name, 150) + ".mnpart");
        return Io(() => { var f = new FileStream(part, offset == 0 ? FileMode.Create : FileMode.Open, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous); Verify(f, root); if (offset > f.Length) { f.Dispose(); throw new Fail("offset", "offset"); } f.Position = offset; f.SetLength(offset); return (f, part, Path.Combine(dir, name)); });
    }
    public static string Finish(string part, string final) { var to = Free(Path.GetDirectoryName(final)!, Path.GetFileName(final)); File.Move(part, to); return Path.GetFileName(to); }
}
