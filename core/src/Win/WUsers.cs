// 공유 폴더 · 사용자 · 그룹 (netapi32). 바꾸는 일은 모두 관리자 권한
using System.Runtime.InteropServices;

namespace RackUp.Win;

public static unsafe class WUsers
{
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserEnum(string s, int lvl, int filter, out IntPtr b, int max, out int n, out int tot, ref int res);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserGetInfo(string s, string u, int lvl, out IntPtr b);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserSetInfo(string s, string u, int lvl, void* b, out int err);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserAdd(string s, int lvl, void* b, out int err);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserDel(string s, string u);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetLocalGroupEnum(string s, int lvl, out IntPtr b, int max, out int n, out int tot, IntPtr res);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetLocalGroupGetMembers(string s, string g, int lvl, out IntPtr b, int max, out int n, out int tot, IntPtr res);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetLocalGroupAddMembers(string s, string g, int lvl, void* b, int n);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetLocalGroupDelMembers(string s, string g, int lvl, void* b, int n);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetShareEnum(string s, int lvl, out IntPtr b, int max, out int n, out int tot, IntPtr res);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetShareAdd(string s, int lvl, void* b, out int err);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetShareDel(string s, string n, int r);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetSessionEnum(string s, string c, string u, int lvl, out IntPtr b, int max, out int n, out int tot, IntPtr res);
    [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr b);

    static void Ok(int e, string what = null)
    {
        if (e == 0) return; if (e == 5) throw new NeedAdmin();
        throw new Fail("win", e switch { 2221 => L.S("그런 사용자가 없습니다.", "No such user."), 2224 => L.S("같은 이름의 사용자가 있습니다.", "That user already exists."), 2245 => L.S("암호가 이 PC 의 규칙(길이 · 복잡성)에 맞지 않습니다.", "The password does not meet this PC's rules."), 2118 => L.S("같은 이름의 공유가 있습니다.", "That share already exists."), 1377 => L.S("이 그룹의 구성원이 아닙니다.", "Not a member of the group."), 1378 => L.S("이미 이 그룹에 있습니다.", "Already in the group."), _ => N.ErrText(e) + $" ({e})" });
    }
    static string Name(string n, int max = 20) { n = U.Clean(n, 64); if (n.Length == 0 || n.Length > max || n.IndexOfAny(['"', '/', '\\', '[', ']', ':', ';', '|', '=', ',', '+', '*', '?', '<', '>', '@']) >= 0) throw new Fail("args", L.S("이름에 쓸 수 없는 글자가 있거나 너무 깁니다.", "The name is too long or has characters that are not allowed.")); return n; }

    public static List<Obj> Users()
    {
        int res = 0; Ok(NetUserEnum(null, 0, 2, out var b, -1, out int n, out _, ref res)); var r = new List<Obj>(); var admins = Members(AdminGroup()); var me = Environment.UserName;
        try
        {
            for (int i = 0; i < n; i++)
            {
                var name = N.Str(*(IntPtr*)((byte*)b + i * 8)); if (NetUserGetInfo(null, name, 4, out var q) != 0) continue;
                byte* p = (byte*)q; uint fl = *(uint*)(p + 40); long last = *(uint*)(p + 96);   // USER_INFO_4
                r.Add(new Obj("name", name, "full", N.Str(*(IntPtr*)(p + 64)), "note", N.Str(*(IntPtr*)(p + 32)), "on", (fl & 2) == 0, "locked", (fl & 0x10) != 0, "noPw", (fl & 0x20) != 0, "never", (fl & 0x10000) != 0, "last", last, "admin", admins.Contains(name, StringComparer.OrdinalIgnoreCase), "me", name.Equals(me, StringComparison.OrdinalIgnoreCase)));
                NetApiBufferFree(q);
            }
        }
        finally { NetApiBufferFree(b); }
        return r;
    }
    static string _adm;
    static string AdminGroup() { if (_adm != null) return _adm; var sid = stackalloc byte[16] { 1, 2, 0, 0, 0, 0, 0, 5, 32, 0, 0, 0, 0x20, 2, 0, 0 }; var s = N.SidName((IntPtr)sid); return _adm = s.Length > 0 ? s : "Administrators"; }
    static List<string> Members(string g) { var r = new List<string>(); if (NetLocalGroupGetMembers(null, g, 1, out var b, -1, out int n, out _, 0) != 0) return r; for (int i = 0; i < n; i++) r.Add(N.Str(*(IntPtr*)((byte*)b + i * 24 + 16))); NetApiBufferFree(b); return r; }
    public static List<Obj> Groups() { Ok(NetLocalGroupEnum(null, 1, out var b, -1, out int n, out _, 0)); var r = new List<Obj>(); for (int i = 0; i < n; i++) { var g = N.Str(*(IntPtr*)((byte*)b + i * 16)); r.Add(new Obj("name", g, "note", N.Str(*(IntPtr*)((byte*)b + i * 16 + 8)), "members", Members(g))); } NetApiBufferFree(b); return r; }

    static void NotMe(string u) { if (u.Equals(Environment.UserName, StringComparison.OrdinalIgnoreCase) || Users().Any(x => x.Str("name").Equals(u, StringComparison.OrdinalIgnoreCase) && x.Bool("admin") && Users().Count(y => y.Bool("admin") && y.Bool("on")) <= 1)) throw new Fail("protected", L.S("지금 로그인한 사용자나 마지막 관리자는 끄거나 지울 수 없습니다.", "The signed-in user and the last administrator cannot be disabled or removed.")); }
    public static object Add(string name, string pw, string full)
    {
        name = Name(name); if (string.IsNullOrEmpty(pw)) throw new Fail("args", L.S("암호를 넣으세요.", "Enter a password."));
        fixed (char* n = name, p = pw, f = U.Clean(full, 60)) { var b = stackalloc byte[56]; new Span<byte>(b, 56).Clear(); *(char**)b = n; *(char**)(b + 8) = p; *(int*)(b + 20) = 1; *(uint*)(b + 40) = 0x201; Ok(NetUserAdd(null, 1, b, out _)); if (full?.Length > 0) { char* fp = f; NetUserSetInfo(null, name, 1011, &fp, out _); } }
        // 'Users' 그룹에 넣어야 로그인 화면에 나옴
        var sid = stackalloc byte[16] { 1, 2, 0, 0, 0, 0, 0, 5, 32, 0, 0, 0, 0x21, 2, 0, 0 }; try { Group(N.SidName((IntPtr)sid) is { Length: > 0 } g ? g : "Users", name, true); } catch { } return new Obj("ok", true);
    }
    public static object Del(string name) { name = Name(name); NotMe(name); Ok(NetUserDel(null, name)); return new Obj("ok", true); }
    public static object Enable(string name, bool on) { name = Name(name); if (!on) NotMe(name); Ok(NetUserGetInfo(null, name, 4, out var q)); uint fl = *(uint*)((byte*)q + 40); NetApiBufferFree(q); fl = on ? fl & ~2u : fl | 2u; Ok(NetUserSetInfo(null, name, 1008, &fl, out _)); return new Obj("ok", true); }
    public static object Password(string name, string pw) { name = Name(name); if (string.IsNullOrEmpty(pw)) throw new Fail("args", L.S("암호를 넣으세요.", "Enter a password.")); fixed (char* p = pw) { char* q = p; Ok(NetUserSetInfo(null, name, 1003, &q, out _)); } return new Obj("ok", true); }
    public static object Group(string group, string user, bool add) { group = Name(group, 256); user = Name(user); if (!add && group.Equals(AdminGroup(), StringComparison.OrdinalIgnoreCase)) NotMe(user); fixed (char* u = Environment.MachineName + "\\" + user) { char* q = u; Ok(add ? NetLocalGroupAddMembers(null, group, 3, &q, 1) : NetLocalGroupDelMembers(null, group, 3, &q, 1)); } return new Obj("ok", true); }

    // ── 공유 ──
    public static Obj Shares()
    {
        var r = new List<Obj>(); bool full = true; int e = NetShareEnum(null, 2, out var b, -1, out int n, out _, 0); int step = 56;
        if (e == 5) { full = false; e = NetShareEnum(null, 1, out b, -1, out n, out _, 0); step = 24; } Ok(e);
        for (int i = 0; i < n; i++) { byte* p = (byte*)b + i * step; uint ty = *(uint*)(p + 8); var name = N.Str(*(IntPtr*)p); r.Add(new Obj("name", name, "note", N.Str(*(IntPtr*)(p + 16)), "system", (ty & 0x80000000) != 0, "kind", (ty & 0xFF) switch { 0 => "disk", 1 => "printer", 3 => "ipc", _ => "etc" }, "path", full ? N.Str(*(IntPtr*)(p + 40)) : RegPath(name), "users", full ? *(int*)(p + 32) : 0)); }
        NetApiBufferFree(b); var se = new List<Obj>(); if (NetSessionEnum(null, null, null, 10, out b, -1, out n, out _, 0) == 0) { for (int i = 0; i < n; i++) { byte* p = (byte*)b + i * 24; se.Add(new Obj("from", N.Str(*(IntPtr*)p).TrimStart('\\'), "user", N.Str(*(IntPtr*)(p + 8)), "secs", *(int*)(p + 16), "idle", *(int*)(p + 20))); } NetApiBufferFree(b); }
        return new Obj("shares", r.OrderBy(x => x.Bool("system")).ToList(), "sessions", se);
    }
    static string RegPath(string name) { try { using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\LanmanServer\Shares"); return (k?.GetValue(name) as string[])?.FirstOrDefault(x => x.StartsWith("Path="))?[5..]; } catch { return null; } }
    /// <summary>폴더 공유. 권한은 Windows 기본(모두 읽기) + 폴더 자체 권한(NTFS)이 함께 적용됨</summary>
    public static object ShareAdd(string name, string path, string note)
    {
        name = Name(name, 80); path = Path.GetFullPath(path ?? ""); if (!Directory.Exists(path)) throw new Fail("args", L.S("그 폴더가 없습니다.", "No such folder."));
        if (path.Length <= 3 || path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) throw new Fail("protected", L.S("드라이브 전체나 Windows 폴더는 공유하지 않습니다.", "Whole drives and the Windows folder are not shared from here."));
        fixed (char* n = name, p = path, r = U.Clean(note, 100)) { var b = stackalloc byte[56]; new Span<byte>(b, 56).Clear(); *(char**)b = n; *(char**)(b + 16) = r; *(int*)(b + 28) = -1; *(char**)(b + 40) = p; Ok(NetShareAdd(null, 2, b, out _)); } return new Obj("ok", true);
    }
    public static object ShareDel(string name) { var s = (Shares()["shares"] as List<Obj>).FirstOrDefault(x => x.Str("name").Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new Fail("gone", L.S("그 공유가 없습니다.", "No such share.")); if (s.Bool("system")) throw new Fail("protected", L.S("Windows 가 쓰는 공유라 지우지 않습니다.", "Windows uses this share, so it is kept.")); Ok(NetShareDel(null, s.Str("name"), 0)); return new Obj("ok", true); }
}
