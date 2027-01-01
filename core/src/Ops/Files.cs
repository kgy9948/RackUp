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
        var root = Roots().FirstOrDefault(r => r.Id == parts[0]) ?? throw No(); if (parts.Length > 1) NotOwn(Path.GetFullPath(Path.Combine(root.Path, string.Join(Path.DirectorySeparatorChar, parts.Skip(1)))));
        if (write && !root.Write) throw new Fail("readonly", L.S("읽기만 허용한 폴더입니다.", "This folder is read-only."));
        var full = root.Path; var real = Real(root.Path);
        for (int i = 1; i < parts.Length; i++)
        {
            // 이미 있는 파일은 이상한 이름(끝에 점 등)일 수 있지만, 우회에 쓰이는 것은 모두 막는다
            full = Path.Combine(full, SafeName(parts[i])); bool last = i == parts.Length - 1;
            if (!Exists(full)) { if (last && !mustExist) break; throw new Fail("gone", L.S("그 파일이나 폴더가 없습니다.", "No such file or folder.")); }
            if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) { var t = Real(full); if (!Inside(real, t)) throw No(L.S("링크가 허용한 폴더 밖을 가리킵니다.", "The link points outside the allowed folders.")); }
        }
        if (!Inside(root.Path, Path.GetFullPath(full))) throw No(); if (parts.Length > 1) NotOwn(At(full)); return (full, root);
    }
    /// <summary>RackUp 자신의 폴더면 거절. 같은 폴더로 가는 다른 길(바로 가기 폴더 'Documents and Settings', 짧은 이름)로 와도 알아보게 진짜 자리로도 견줌</summary>
    static void NotOwn(string p) { if (Own.Any(d => Inside(d, p))) throw No(L.S("RackUp 의 프로그램과 설정 폴더는 여기서 열지 않습니다.", "RackUp's own program and settings folders are not opened here.")); }
    /// <summary>RackUp 의 폴더를 품은 폴더는 옮기거나 베끼거나 지우지 못하게: 통째로 베껴 가면 안의 비밀도 함께 나가고, 옮기면 RackUp 이 설정을 잃음</summary>
    static void NotHolding(string p) { if (!Directory.Exists(p)) return; var at = At(p); if (Own.Any(d => Inside(p, d) || Inside(at, d))) throw No(L.S("안에 RackUp 의 프로그램이나 설정이 들어 있어 통째로 다루지 않습니다. 안의 것을 골라서 하세요.", "RackUp's own program or settings are inside this folder, so it is not handled as a whole. Pick the items inside instead.")); }
    /// <summary>링크를 모두 따라간 진짜 자리. 아직 없는 것은 그 위 폴더의 자리에 이름을 붙임. 알 수 없으면 받은 그대로</summary>
    static string At(string p)
    {
        try
        {
            string name = null; if (!Exists(p)) { name = Path.GetFileName(p); p = Path.GetDirectoryName(p) ?? p; } string r;
            if (App.Win) { using var h = CreateFileW(p, 0, 7, 0, 3, 0x02000000, 0); r = h.IsInvalid ? null : Final(h); } else { var b = realpath(p, 0); r = b == 0 ? null : Marshal.PtrToStringUTF8(b); if (b != 0) free(b); } r ??= p; return name == null ? r : Path.Combine(r, name);
        }
        catch { return p; }
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string n, uint access, int share, IntPtr sa, int how, int flags, IntPtr t); [DllImport("libc")] static extern IntPtr realpath([MarshalAs(UnmanagedType.LPUTF8Str)] string p, IntPtr to); [DllImport("libc")] static extern void free(IntPtr p);
    static unsafe string Final(SafeFileHandle h) { var b = stackalloc char[4096]; int n = GetFinalPathNameByHandleW(h, b, 4096, 0); if (n is <= 0 or >= 4096) return null; var p = new string(b, 0, n); return p.StartsWith(@"\\?\UNC\") ? @"\\" + p[8..] : p.StartsWith(@"\\?\") ? p[4..] : p; }
    /// <summary>RackUp 자신의 설정(기기 · 암호 해시 · 인증서)과 실행 파일: 드라이브 전체를 허용했어도 읽거나 바꾸지 못하게</summary>
    static readonly string[] Own = Mine(); static string[] Mine() { try { var l = new List<string> { App.DataDir }; var d = Path.GetDirectoryName(App.Exe); if (d != null && File.Exists(Path.Combine(d, "rackup-core.exe"))) l.Add(d); return l.Select(x => Path.GetFullPath(x)).SelectMany(x => new[] { x, At(x) }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); } catch { return []; } }
    static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);
    static string Real(string p) { if (App.Win && Path.GetPathRoot(p) is { Length: > 0 } rt && p.TrimEnd('\\').Length <= rt.TrimEnd('\\').Length) return rt.TrimEnd('\\') + "\\"; try { FileSystemInfo f = Directory.Exists(p) ? new DirectoryInfo(p) : new FileInfo(p); return (f.ResolveLinkTarget(true)?.FullName ?? f.FullName).TrimEnd('\\', '/') is { Length: > 0 } r ? r : "/"; } catch (IOException) { throw No(); } }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern unsafe int GetFinalPathNameByHandleW(SafeFileHandle h, char* b, int n, uint f);
    /// <summary>연 파일이 정말 루트 안인지 (확인과 열기 사이에 링크로 바꿔치기하는 것 막기)</summary>
    public static unsafe void Verify(FileStream f, Root root)
    {
        // 진짜 자리를 말해 주지 않는 드라이브(일부 가상 · 네트워크 드라이브)에서는 링크를 따라간 경로로 견줌
        string p; if (App.Win) p = Final(f.SafeFileHandle) ?? Real(f.Name);
        else p = new FileInfo("/proc/self/fd/" + f.SafeFileHandle.DangerousGetHandle()).ResolveLinkTarget(true)?.FullName ?? f.Name;
        if (!Inside(Real(root.Path), p) && !Inside(At(root.Path), p)) { f.Dispose(); throw No(); } try { NotOwn(p); } catch { f.Dispose(); throw; }
    }

    public Obj List(string addr)
    {
        if (string.IsNullOrEmpty(addr) || addr == "/") return new Obj("path", "/", "write", false, "items", Roots().Select(r => (object)new Obj("name", r.Name, "path", "/" + r.Id, "dir", true, "write", r.Write, "hint", r.Path, "there", Directory.Exists(r.Path))).ToList());
        var (full, root) = Resolve(addr); if (!Directory.Exists(full)) throw new Fail("gone", L.S("폴더가 아닙니다.", "Not a folder.")); var l = new List<object>(); int more = 0;
        try
        {
            foreach (var f in new DirectoryInfo(full).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }))
            {
                if (Part.IsMatch(f.Name)) continue; if (l.Count >= 5000) { more++; continue; } bool d = (f.Attributes & FileAttributes.Directory) != 0;
                l.Add(new Obj("name", f.Name, "path", addr.TrimEnd('/') + "/" + f.Name, "dir", d, "size", d ? 0 : ((FileInfo)f).Length, "time", U.Unix(f.LastWriteTimeUtc), "hidden", (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || f.Name.StartsWith('.'), "link", (f.Attributes & FileAttributes.ReparsePoint) != 0));
            }
        }
        catch (UnauthorizedAccessException) { throw new NeedAdmin(L.S("이 폴더를 볼 권한이 없습니다.", "No permission to view this folder.")); }
        return new Obj("path", addr, "write", root.Write, "items", l.Cast<Obj>().OrderByDescending(x => x.Bool("dir")).ThenBy(x => x.Str("name"), StringComparer.OrdinalIgnoreCase).ToList(), "more", more, "free", Free(full));
    }
    static long Free(string p) { try { return new DriveInfo(App.Win ? Path.GetPathRoot(p) : p).AvailableFreeSpace; } catch { return -1; } }
    static T Io<T>(Func<T> f) { try { return f(); } catch (UnauthorizedAccessException) { throw new NeedAdmin(L.S("권한이 없어 바꿀 수 없습니다.", "No permission to change this.")); } catch (IOException ex) { throw new Fail("io", Say(ex)); } }
    static bool Full(IOException ex) => (ex.HResult & 0xFFFF) is 112 or 39;
    /// <summary>Windows 의 까닭을 사람 말로 (경로와 영어 문장이 그대로 나오던 것)</summary>
    public static string Say(IOException ex) => (ex.HResult & 0xFFFF) switch
    {
        112 or 39 => L.S("저장 공간이 모자랍니다.", "There is not enough space on the drive."), 32 or 33 => L.S("다른 프로그램이 쓰고 있는 파일입니다. 그 프로그램을 닫고 다시 하세요.", "The file is in use by another program. Close it and try again."), 2 or 3 => L.S("그 파일이나 폴더가 없습니다.", "No such file or folder."),
        206 or 111 => L.S("경로가 너무 깁니다.", "The path is too long."), 19 => L.S("쓰기가 막힌 드라이브입니다.", "The drive is write-protected."), 21 => L.S("드라이브가 준비되지 않았습니다.", "The drive is not ready."), 80 or 183 => L.S("같은 이름이 이미 있습니다.", "That name is taken."), _ => ex.Message
    };

    public object MkDir(string addr, string name) => Io(() => { SafeName(name); var (p, _) = Resolve(addr + "/" + name, true, false); if (Exists(p)) throw new Fail("exists", L.S("같은 이름이 이미 있습니다.", "That name is taken.")); Directory.CreateDirectory(p); return new Obj("ok", true); });
    public object Rename(string addr, string name) => Io(() =>
    {
        SafeName(name); var (p, r) = Resolve(addr, true); NotRoot(p, r); NotHolding(p); var to = Path.Combine(Path.GetDirectoryName(p)!, name); if (Exists(to) && !to.Equals(p, StringComparison.OrdinalIgnoreCase)) throw new Fail("exists", L.S("같은 이름이 이미 있습니다.", "That name is taken."));
        if (Directory.Exists(p)) Directory.Move(p, to); else File.Move(p, to); return new Obj("ok", true);
    });
    static void NotRoot(string p, Root r) { if (Trim(p).Equals(Trim(r.Path), StringComparison.OrdinalIgnoreCase)) throw No(L.S("허용한 폴더 자체는 바꿀 수 없습니다.", "The allowed folder itself cannot be changed.")); }
    /// <summary>Windows = 휴지통으로. Linux = 휴지통(XDG)으로. forever 는 휴지통에 들어가지 않는 것을 다시 물어본 뒤에만</summary>
    public object Delete(List<string> addrs, bool forever = false) => Each(addrs, "deleted", a => { var (p, r) = Resolve(a, true); NotRoot(p, r); NotHolding(p); if (forever) Erase(p); else Trash(p); });
    /// <summary>여러 개에 같은 일: 하나가 안 돼도 나머지는 하고, 몇 개가 왜 안 됐는지 알려 줌. 모두 안 되면 까닭을 던짐</summary>
    static object Each(List<string> l, string did, Action<string> f)
    {
        int n = 0; var bad = new List<object>(); Exception last = null; string code = null; foreach (var a in l.Take(1000)) try { Io(() => { f(a); return 0; }); n++; } catch (Fail x) { last ??= x; if (code != "nobin") code = x.Code; bad.Add(a); }
        if (n == 0 && last != null) throw last is NeedAdmin ? last : new Fail(code, last.Message) { Extra = new Obj("failed", bad) }; return new Obj(did, n, "failed", bad, "why", last?.Message, "code", code, "left", Math.Max(0, l.Count - 1000));
    }
    public static void Erase(string p) { if (Directory.Exists(p)) { if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) Directory.Delete(p); else Directory.Delete(p, true); } else { var a = File.GetAttributes(p); if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(p, a & ~FileAttributes.ReadOnly); File.Delete(p); } }
    public static void Trash(string p)
    {
        if (App.Win) { Win.WBin.Recycle(p); return; }
        var dir = Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } x ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share"), "Trash"); Directory.CreateDirectory(dir + "/files"); Directory.CreateDirectory(dir + "/info");
        var n = Path.GetFileName(p); var to = n; for (int i = 2; Exists(dir + "/files/" + to); i++) to = n + "." + i;
        File.WriteAllText(dir + "/info/" + to + ".trashinfo", "[Trash Info]\nPath=" + Uri.EscapeDataString(p).Replace("%2F", "/") + "\nDeletionDate=" + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + "\n");
        if (Directory.Exists(p)) { try { Directory.Move(p, dir + "/files/" + to); } catch (IOException) { CopyTree(p, dir + "/files/" + to); Directory.Delete(p, true); } } else File.Move(p, dir + "/files/" + to);
    }
    public object Paste(List<string> from, string toDir, bool move)
    {
        var (dst, _) = Resolve(toDir, true); if (!Directory.Exists(dst)) throw No(); long links = 0;
        var r2 = (Obj)Each(from, "done", a =>
        {
            var (p, r) = Resolve(a, move); NotRoot(p, r); NotHolding(p); bool dir = Directory.Exists(p); if (dir && Inside(p, dst)) throw No(L.S("폴더를 자기 안으로 옮길 수 없습니다.", "A folder cannot go inside itself.")); if (move && Path.GetDirectoryName(p)!.TrimEnd('\\', '/').Equals(dst.TrimEnd('\\', '/'), App.Win ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) return; var to = Free(dst, Path.GetFileName(p));
            if (!dir) { if (move) File.Move(p, to); else File.Copy(p, to); return; }
            if (move) try { Directory.Move(p, to); return; } catch (IOException ex) when (Path.GetPathRoot(p)?.Equals(Path.GetPathRoot(to), StringComparison.OrdinalIgnoreCase) != true || (ex.HResult & 0xFFFF) == 17) { if (Exists(to)) throw; }   // 다른 드라이브일 때만 베낀 뒤 지움
            // 폴더 안의 링크는 베끼지 않으므로, 옮기기라면 원래 것을 지우기 전에 거절
            if (move && Links(p) is > 0 and var k) throw new Fail("links", L.S($"안에 링크가 {k}개 있어 다른 드라이브로 옮기지 않았습니다. 복사한 뒤 직접 지우세요: ", $"Not moved to the other drive, because it contains {k} links. Copy it and delete the original yourself: ") + Path.GetFileName(p));
            try { links += CopyTree(p, to); if (move && Count(p) != Count(to)) throw new IOException(L.S("옮기는 동안 폴더 안이 바뀌었습니다. 원래 폴더는 그대로입니다.", "The folder changed while it was being moved. The original is untouched.")); } catch { try { if (Directory.Exists(to)) Directory.Delete(to, true); } catch { } throw; }
            if (move) Directory.Delete(p, true);
        }); if (links > 0) r2["links"] = links; return r2;
    }
    static string Free(string dir, string name) { var to = Path.Combine(dir, name); for (int i = 2; Exists(to); i++) to = Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + " (" + i + ")" + Path.GetExtension(name)); return to; }
    static readonly EnumerationOptions Every = new() { AttributesToSkip = 0, IgnoreInaccessible = false };
    static bool Link(FileSystemInfo f) => (f.Attributes & FileAttributes.ReparsePoint) != 0 && f.LinkTarget != null;   // 클라우드 자리 표시 · 압축 파일도 이 표시를 달지만 링크는 아님
    static long Links(string d) { long n = 0; foreach (var f in new DirectoryInfo(d).EnumerateFileSystemInfos("*", Every)) if (Link(f)) n++; else if (f is DirectoryInfo) n += Links(f.FullName); return n; }
    static (long files, long bytes) Count(string d) { long n = 0, b = 0; foreach (var f in new DirectoryInfo(d).EnumerateFileSystemInfos("*", Every)) if (Link(f)) { } else if (f is DirectoryInfo) { var (x, y) = Count(f.FullName); n += x + 1; b += y; } else { n++; b += ((FileInfo)f).Length; } return (n, b); }
    static long CopyTree(string a, string b)
    {
        long skip = 0; Directory.CreateDirectory(b);
        foreach (var f in new DirectoryInfo(a).EnumerateFileSystemInfos("*", Every)) { if (Link(f)) { skip++; continue; } var t = Path.Combine(b, f.Name); if (f is DirectoryInfo) skip += CopyTree(f.FullName, t); else File.Copy(f.FullName, t); }
        try { Directory.SetLastWriteTimeUtc(b, Directory.GetLastWriteTimeUtc(a)); } catch { } return skip;
    }
    /// <summary>글 파일 보기 (1 MB 까지)</summary>
    public Obj Text(string addr) => Io(() =>
    {
        var (p, r) = Resolve(addr); using var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); Verify(f, r); if (f.Length > 1 << 20) throw new Fail("big", L.S("1 MB 가 넘는 파일은 받아서 보세요.", "Files over 1 MB must be downloaded."));
        var b = new byte[f.Length]; f.ReadExactly(b); var (e, bom, name) = Enc(b); if (bom == 0 && b.Take(8000).Any(x => x == 0)) throw new Fail("binary", L.S("글 파일이 아닙니다.", "Not a text file."));
        var t = e.GetString(b, bom, b.Length - bom); bool same = e.GetBytes(t).AsSpan().SequenceEqual(b.AsSpan(bom));   // 읽은 대로 다시 적으면 똑같은지: 아니면 고치지 못하게 (저장하는 순간 글자가 깨짐)
        return new Obj("text", t, "write", r.Write && same, "time", U.Unix(File.GetLastWriteTimeUtc(p)), "ver", Ver(b), "enc", name, "why", r.Write && !same ? L.S("알 수 없는 글자 방식이라 보기만 할 수 있습니다.", "The text encoding is not known, so it can only be viewed.") : null);
    });
    static string Ver(byte[] b) => U.Hex(System.Security.Cryptography.SHA256.HashData(b))[..16];
    /// <summary>글자 방식: BOM → 바른 UTF-8 → 이 PC 의 옛 방식(한국어 Windows 는 CP949)</summary>
    static (System.Text.Encoding e, int bom, string name) Enc(byte[] b)
    {
        if (b.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) return (new System.Text.UTF8Encoding(false), 3, "UTF-8 BOM"); if (b.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE })) return (new System.Text.UnicodeEncoding(false, false), 2, "UTF-16 LE"); if (b.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF })) return (new System.Text.UnicodeEncoding(true, false), 2, "UTF-16 BE");
        try { new System.Text.UTF8Encoding(false, true).GetCharCount(b); return (new System.Text.UTF8Encoding(false), 0, "UTF-8"); } catch (ArgumentException) { }
        try { _ = U.Oem; int cp = 0; if (App.Win) { using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Nls\CodePage"); int.TryParse(k?.GetValue("ACP") as string, out cp); } if (cp is not 0 and not 65001) return (System.Text.Encoding.GetEncoding(cp), 0, cp == 949 ? "CP949" : "CP" + cp); } catch { } return (new System.Text.UTF8Encoding(false), 0, "?");
    }
    /// <summary>저장: 원래의 글자 방식 · BOM · 줄 끝을 그대로 지키고, 옆에 다 적은 뒤에 한 번에 바꿈 (쓰다가 꺼져도 옛 파일이 남음)</summary>
    public object SaveText(string addr, string text, long time, string ver = null, bool utf8 = false) => Io(() =>
    {
        var (p, r) = Resolve(addr, true); text = (text ?? "").Replace("\r\n", "\n"); if (text.Length > 1 << 20) throw new Fail("big", L.S("1 MB 가 넘는 글은 저장할 수 없습니다.", "Text over 1 MB cannot be saved.")); byte[] was; using (var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { Verify(f, r); if (f.Length > 4 << 20) throw new Fail("big", "4 MB"); was = new byte[f.Length]; f.ReadExactly(was); }
        if (ver != null ? ver != Ver(was) : time > 0 && Math.Abs(U.Unix(File.GetLastWriteTimeUtc(p)) - time) > 1) throw new Fail("changed", L.S("그사이에 다른 곳에서 바뀐 파일입니다. 쓴 글을 복사해 두고 다시 열어 보세요.", "The file changed meanwhile. Copy your text and open it again."));
        var (e, bom, name) = Enc(was); var old = e.GetString(was, bom, was.Length - bom); int lf = old.Count(c => c == '\n'), cr = 0; for (int i = 1; i < old.Length; i++) if (old[i] == '\n' && old[i - 1] == '\r') cr++; if (cr > lf - cr) text = text.Replace("\n", "\r\n");
        if (utf8) { e = new System.Text.UTF8Encoding(false); bom = 0; } var body = e.GetBytes(text); if (e.GetString(body) != text) throw new Fail("enc", L.S($"이 파일의 글자 방식({name})으로는 적을 수 없는 글자가 있습니다.", $"Some characters cannot be written in this file's encoding ({name})."));
        var all = bom > 0 ? was.AsSpan(0, bom).ToArray().Concat(body).ToArray() : body; if (all.AsSpan().SequenceEqual(was)) return new Obj("ok", true, "time", U.Unix(File.GetLastWriteTimeUtc(p)), "ver", Ver(all)); if ((File.GetAttributes(p) & FileAttributes.ReadOnly) != 0) throw new Fail("readonly", L.S("읽기 전용으로 된 파일입니다.", "The file is marked read-only."));
        var tmp = Path.Combine(Path.GetDirectoryName(p)!, "." + U.Hex(U.Rand(4)) + ".mnsave"); bool half = false; try
        {
            using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { Verify(f, r); f.Write(all); f.Flush(true); }
            try { File.Replace(tmp, p, null); }   // 권한 · 만든 때는 원래 것 그대로
            catch (Exception ex) when (ex is IOException or PlatformNotSupportedException or UnauthorizedAccessException) { using var f = new FileStream(p, FileMode.Open, FileAccess.Write, FileShare.Read); Verify(f, r); half = true; f.Write(all); f.SetLength(all.Length); f.Flush(true); half = false; }   // 바꿔 끼울 수 없는 드라이브: 다 적은 사본이 옆에 있는 채로 덮어씀
        }
        catch (IOException ex) when (half) { var keep = Path.Combine(Path.GetDirectoryName(p)!, Path.GetFileName(p) + ".rackup-" + DateTime.Now.ToString("HHmmss")); try { File.Move(tmp, keep); } catch { keep = tmp; } throw new Fail("io", Say(ex) + L.S($" 저장이 도중에 끊겼습니다. 쓴 글은 옆의 파일에 그대로 있습니다: {Path.GetFileName(keep)}", $" Saving was cut off. Your whole text is in the file next to it: {Path.GetFileName(keep)}")); }
        finally { try { File.Delete(tmp); } catch { } }
        return new Obj("ok", true, "time", U.Unix(File.GetLastWriteTimeUtc(p)), "ver", Ver(all));
    });
    public (FileStream f, string name) OpenRead(string addr) { var (p, r) = Resolve(addr); if (Directory.Exists(p)) throw new Fail("args", L.S("폴더는 받을 수 없습니다.", "Folders cannot be downloaded.")); return Io(() => { var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan); Verify(f, r); return (f, Path.GetFileName(p)); }); }
    static readonly System.Text.RegularExpressions.Regex Part = new(@"^\..*\.([0-9a-f]{12}\.)?mnpart$|^\.[0-9a-f]{8}\.mnsave$");
    /// <summary>올리기: 임시 이름으로 받고 끝나면 제 이름으로 (끊기면 이어서). 같은 이름이 있으면 '(2)'. tag = 올리는 쪽마다 다른 값: 두 기기가 같은 이름을 함께 올려도 내용이 섞이지 않게</summary>
    public (FileStream f, string part, string final) OpenWrite(string dirAddr, string name, long offset, string tag = null, long size = -1)
    {
        SafeName(name); var (dir, root) = Resolve(dirAddr, true); if (!Directory.Exists(dir)) throw No(); var part = Path.Combine(dir, "." + U.Cut(name, 100) + "." + U.Sha((tag ?? "") + "/" + name)[..12] + ".mnpart"); if (offset > 0 && !File.Exists(part)) throw new Fail("offset", L.S("올리던 파일이 없어졌습니다. 처음부터 다시 올리세요.", "The unfinished upload is gone. Start again."));
        if (offset == 0) { try { foreach (var o in Directory.EnumerateFiles(dir, "*.mnpart")) if (Part.IsMatch(Path.GetFileName(o)) && DateTime.UtcNow - File.GetLastWriteTimeUtc(o) > TimeSpan.FromDays(2)) File.Delete(o); } catch { } if (size > 0 && Free(dir) is >= 0 and var left && left < size) throw new Fail("io", L.S($"저장 공간이 모자랍니다. {U.Size(left)} 남았습니다.", $"Not enough space: {U.Size(left)} left.")); }
        return Io(() => { var f = new FileStream(part, offset == 0 ? FileMode.Create : FileMode.Open, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous); Verify(f, root); if (offset > f.Length) { f.Dispose(); throw new Fail("offset", "offset"); } f.Position = offset; f.SetLength(offset); return (f, part, Path.Combine(dir, name)); });
    }
    public static string Finish(string part, string final) => Io(() => { for (int i = 0; ; i++) { var to = Free(Path.GetDirectoryName(final)!, Path.GetFileName(final)); try { File.Move(part, to); return Path.GetFileName(to); } catch (IOException) when (i < 5 && Exists(to)) { } } });   // 그 틈에 같은 이름이 생겼으면 다음 번호로
    /// <summary>그만둔 올리기의 임시 파일 치우기</summary>
    public object Drop(string dirAddr, string name, string tag) { var (f, part, _) = OpenWrite(dirAddr, name, 0, tag); f.Dispose(); try { File.Delete(part); } catch { } return new Obj("ok", true); }
    /// <summary>받아 적기 하나. 자리가 모자라면 받던 것을 지워 남은 공간을 돌려줌</summary>
    public static Fail Broke(IOException ex, string part) { if (Full(ex)) try { File.Delete(part); } catch { } return new Fail("io", Say(ex)); }
}
