// 호스트 설정(config.json)과 비밀(secrets.json: 기기 · 계정). 비밀 값은 해시만 저장하고, TOTP 씨앗 · 연결 코드 · 메일 비밀번호는 이 PC 의 키로 암호화.
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace RackUp;

public enum Role { None = 0, View = 1, Operate = 2, Admin = 3 }

public static class Roles
{
    public static string Key(this Role r) => r switch { Role.View => "view", Role.Operate => "operate", Role.Admin => "admin", _ => "none" };
    public static Role Parse(string s, Role def = Role.None) => s switch { "view" => Role.View, "operate" => Role.Operate, "admin" => Role.Admin, _ => def };
}

/// <summary>여러 줄기가 함께 쓰는 목록: 훑는 동안 다른 쪽이 더하고 빼도 깨지지 않게 그때의 사본을 훑음</summary>
public sealed class SafeList<T> : IEnumerable<T>
{
    volatile T[] _a = []; readonly object _lk = new(); public int Count => _a.Length;
    public void Add(T x) { lock (_lk) _a = [.. _a, x]; }
    public bool Remove(T x) { lock (_lk) { int n = _a.Length; _a = _a.Where(y => !ReferenceEquals(x, y)).ToArray(); return _a.Length < n; } }
    public int RemoveAll(Func<T, bool> f) { lock (_lk) { int n = _a.Length; _a = _a.Where(y => !f(y)).ToArray(); return n - _a.Length; } }
    public void Clear() { lock (_lk) _a = []; } public void Set(IEnumerable<T> l) { var n = l.ToArray(); lock (_lk) _a = n; }
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_a).GetEnumerator(); System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>PC 를 기억한 기기. 토큰은 해시만</summary>
public sealed class Device
{
    public string Id, Name, Hash, Trust = "always", Kind = "web", LastIp = "";
    public Role Role; public int Left = -1; public long Until, Created, LastSeen;
    public bool Term, Files = true, Apps, Auto, Progs; public List<string> Nets = new() { "loop", "lan", "vpn", "p2p", "wan" };
    public Obj ToObj(bool secret) { var o = new Obj("id", Id, "name", Name, "trust", Trust, "kind", Kind, "role", Role.Key(), "left", Left, "until", Until, "created", Created, "lastSeen", LastSeen, "lastIp", LastIp, "term", Term, "files", Files, "apps", Apps, "auto", Auto, "progs", Progs, "nets", Nets); if (secret) o["hash"] = Hash; return o; }
    public static Device From(Obj o) => new() { Id = o.Str("id"), Name = o.Str("name", ""), Hash = o.Str("hash"), Trust = o.Str("trust", "always"), Kind = o.Str("kind", "web"), Role = Roles.Parse(o.Str("role")), Left = o.Int("left", -1), Until = o.Long("until"), Created = o.Long("created"), LastSeen = o.Long("lastSeen"), LastIp = o.Str("lastIp", ""), Term = o.Bool("term"), Files = o.Bool("files", true), Apps = o.Bool("apps"), Auto = o.Bool("auto"), Progs = o.Bool("progs"), Nets = o.Has("nets") ? o.Strs("nets") : new() { "loop", "lan", "vpn", "p2p", "wan" } };
}

/// <summary>암호로 들어오는 계정 (선택)</summary>
public sealed class Account
{
    public string Name, Hash, Totp = ""; public Role Role; public bool Term, Files = true, Apps, Auto, Progs; public long TotpStep;
    /// <summary>적혀 있는데 이 PC 의 키로 풀 수 없는 일회용 코드 씨앗. 켜져 있는 것으로 다룸: 못 읽었다고 암호만으로 들어오게 하지 않음</summary>
    public string Sealed;
    public bool TotpOn => Totp.Length > 0 || Sealed != null;
    public Obj ToObj(bool secret) { var o = new Obj("name", Name, "role", Role.Key(), "totp", TotpOn, "lost", Sealed != null, "term", Term, "files", Files, "apps", Apps, "auto", Auto, "progs", Progs); if (secret) { o["hash"] = Hash; o["seed"] = Sealed ?? (Totp.Length > 0 ? Vault.Seal(Totp) : ""); o["step"] = TotpStep; } return o; }
    public static Account From(Obj o) => new() { Name = o.Str("name"), Role = Roles.Parse(o.Str("role")), Hash = o.Str("hash"), Totp = Vault.Open(o.Str("seed", "")) ?? "", Sealed = o.Str("seed", "") is { Length: > 0 } s && Vault.Open(s) == null ? s : null, Term = o.Bool("term"), Files = o.Bool("files", true), Apps = o.Bool("apps"), Auto = o.Bool("auto"), Progs = o.Bool("progs"), TotpStep = o.Long("step") };
}

/// <summary>작은 비밀을 이 PC 에서만 풀 수 있게 (Windows DPAPI · Linux 는 0600 키 파일 + AES-GCM)</summary>
public static class Vault
{
    [StructLayout(LayoutKind.Sequential)] struct BLOB { public int n; public IntPtr p; }
    [DllImport("crypt32.dll", SetLastError = true)] static extern bool CryptProtectData(ref BLOB i, IntPtr desc, IntPtr ent, IntPtr r, IntPtr prompt, int flags, out BLOB o);
    [DllImport("crypt32.dll", SetLastError = true)] static extern bool CryptUnprotectData(ref BLOB i, IntPtr desc, IntPtr ent, IntPtr r, IntPtr prompt, int flags, out BLOB o);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    static byte[] Dp(byte[] d, bool enc)
    {
        var i = new BLOB { n = d.Length, p = Marshal.AllocHGlobal(Math.Max(1, d.Length)) };
        try
        {
            Marshal.Copy(d, 0, i.p, d.Length); BLOB o;
            // 서비스는 LocalMachine 범위(4) + 폴더 권한, 앱은 사용자 범위. 1 = 창을 띄우지 않음
            int f = 1 | (App.AsService ? 4 : 0);
            if (!(enc ? CryptProtectData(ref i, 0, 0, 0, 0, f, out o) : CryptUnprotectData(ref i, 0, 0, 0, 0, 1, out o))) return null;
            var r = new byte[o.n]; Marshal.Copy(o.p, r, 0, o.n); LocalFree(o.p); return r;
        }
        finally { Marshal.FreeHGlobal(i.p); }
    }
    static byte[] _key;
    static byte[] KeyFile()
    {
        if (_key != null) return _key;
        var p = Path.Combine(App.DataDir, "vault.key");
        if (File.Exists(p)) { var b = File.ReadAllBytes(p); if (b.Length == 32) return _key = b; }
        _key = U.Rand(32); App.WriteAtomic(p, _key); return _key;
    }
    public static string Seal(byte[] b)
    {
        if (App.Win) { var x = Dp(b, true); return x == null ? "" : "d1:" + Convert.ToBase64String(x); }
        var n = U.Rand(12); var ct = new byte[b.Length]; var tag = new byte[16];
        using var g = new AesGcm(KeyFile(), 16); g.Encrypt(n, b, ct, tag);
        return "k1:" + Convert.ToBase64String(n.Concat(tag).Concat(ct).ToArray());
    }
    public static string Seal(string s) => Seal(Encoding.UTF8.GetBytes(s));
    public static byte[] OpenBytes(string s)
    {
        try
        {
            if (string.IsNullOrEmpty(s)) return null;
            var b = Convert.FromBase64String(s[3..]);
            if (s.StartsWith("d1:")) return App.Win ? Dp(b, false) : null;
            var pt = new byte[b.Length - 28]; using var g = new AesGcm(KeyFile(), 16); g.Decrypt(b.AsSpan(0, 12), b.AsSpan(28), b.AsSpan(12, 16), pt); return pt;
        }
        catch { return null; }
    }
    public static string Open(string s) { var b = OpenBytes(s); return b == null ? null : Encoding.UTF8.GetString(b); }
}

public sealed class Config
{
    readonly object _lk = new();
    string PCfg => Path.Combine(App.DataDir, "config.json");
    string PSec => Path.Combine(App.DataDir, "secrets.json");

    // ── 연결 ──
    public int Port = 47600, WanPort = 47601, UpnpPort = 47601;
    /// <summary>다른 기기의 접속을 받음 (꺼짐 = 이 PC 안에서만)</summary>
    public bool Remote;
    public bool Lan = true, Vpn = true, Wan, Upnp, P2p;
    public string P2pCode = "", HostName = "";
    public List<string> ExtraHosts = new(), VpnRanges = new();
    // ── 인증 ──
    public List<string> OpenNets = new(); public Role OpenRole = Role.View; public List<string> OpenCidrs = new();
    public int PinMinutes = 5, IdleMinutes = 30, SessionHours = 12;
    /// <summary>위험한 일을 할 때: click 누르기 · secret 암호 다시 입력</summary>
    public string ConfirmNear = "click", ConfirmFar = "secret";
    /// <summary>다른 PC 의 RackUp 이 이 PC 의 켜짐 · 꺼짐을 알 수 있게 (이름 · 상태는 주지 않음. 인터넷 문에서는 언제나 안 됨)</summary>
    public bool WatchOk = true; public bool AskNew = true;   // 새 기기가 연결을 요청하면 이 PC 에 물어봄
    // ── 기능 ──
    public HashSet<string> Off = new() { "terminal" };   // 꺼 둔 모듈
    public List<Obj> Roots = new();
    public List<string> Protect = new();   // 사용자가 더한 보호 프로그램 이름
    public Obj Alerts = new();
    public Obj Ui = new();
    public Obj Cert = new();
    /// <summary>다른 Now 앱: 개인 정보 보이기 · 직접 더한 폴더 · 늘 지켜볼 앱</summary>
    public Obj Now = new();
    /// <summary>규칙과 장면 (저절로 하는 일)</summary>
    public Obj Auto = new();
    /// <summary>메모리: 자동 정리 · 앱마다의 상한 · 지켜보기</summary>
    public Obj Mem = new();
    /// <summary>프로그램: 늘 지킬 것 · 지켜볼 것 · 쓴 양 적기</summary>
    public Obj Prog = new();
    /// <summary>약속(스스로 지키는 한도) · 하루 한 번 저절로 찍기</summary>
    public Obj Care = new();
    /// <summary>지켜볼 곳: 주소마다 포트 · 웹 · 핑</summary>
    public Obj Spots = new();
    /// <summary>실험 기능 (처음에는 모두 꺼짐)</summary>
    public Obj Labs = new();
    public bool HideName;

    public readonly SafeList<Device> Devices = new();
    public readonly SafeList<Account> Accounts = new(); string _p2pSealed;
    /// <summary>설정을 바꾸는 일은 한 번에 하나씩 (두 화면에서 함께 저장하면 한쪽 것이 사라지던 것)</summary>
    public readonly object Gate = new();
    public event Action Changed;

    public string ShownName => HideName ? L.S("내 PC", "My PC") : HostName.Length > 0 ? HostName : App.Demo ? "NAMU-PC" : Environment.MachineName;
    public bool IsOn(string module) => !Off.Contains(module);

    public static Config Load()
    {
        var c = new Config();
        Store.Read(c.PCfg, t => c.Apply(Json.ParseObj(t)));
        Store.Read(c.PSec, t =>
        {
            var o = Json.ParseObj(t); var d = (o.List("devices") ?? new()).OfType<Obj>().Select(Device.From).ToList(); var a = (o.List("accounts") ?? new()).OfType<Obj>().Select(Account.From).ToList();
            c.Devices.Set(d); c.Accounts.Set(a); var p = o.Str("p2p", ""); c.P2pCode = Vault.Open(p) ?? ""; c._p2pSealed = p.Length > 0 && c.P2pCode.Length == 0 ? p : null;
        });
        if (c.Roots.Count == 0 && !App.AsService) c.Roots.Add(new Obj("path", DefaultRoot(), "write", true));
        return c;
    }
    static string DefaultRoot()
    {
        if (App.Demo) return @"D:\Data";
        var h = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var d = Path.Combine(h, "Downloads"); return Directory.Exists(d) ? d : h;
    }

    static int Port_(int v, int def) => v is >= 1024 and <= 65535 ? v : def;
    public void Apply(Obj o)
    {
        Port = Port_(o.Int("port", Port), Port); WanPort = Port_(o.Int("wanPort", WanPort), WanPort); UpnpPort = Port_(o.Int("upnpPort", UpnpPort), UpnpPort);
        if (WanPort == Port) WanPort = Port == 65535 ? Port - 1 : Port + 1;
        Remote = o.Bool("remote", Remote); Lan = o.Bool("lan", Lan); Vpn = o.Bool("vpn", Vpn); Wan = o.Bool("wan", Wan); Upnp = o.Bool("upnp", Upnp); P2p = o.Bool("p2p", P2p);
        HostName = U.Clean(o.Str("hostName", HostName), 40);
        if (o.Has("extraHosts")) ExtraHosts = o.Strs("extraHosts").Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length is > 0 and < 254 && Uri.CheckHostName(x) != UriHostNameType.Unknown).Distinct().Take(20).ToList();
        if (o.Has("vpnRanges")) VpnRanges = o.Strs("vpnRanges").Where(x => System.Net.IPNetwork.TryParse(x, out var n) && n.PrefixLength >= 8).Take(20).ToList();
        if (o.Has("openNets")) OpenNets = o.Strs("openNets").Where(x => x is "loop" or "lan" or "vpn").Distinct().ToList();   // p2p · wan 은 절대 안 됨
        if (o.Has("openCidrs")) OpenCidrs = o.Strs("openCidrs").Where(x => System.Net.IPNetwork.TryParse(x, out _) || System.Net.IPAddress.TryParse(x, out _)).Take(20).ToList();
        OpenRole = Roles.Parse(o.Str("openRole"), OpenRole);
        PinMinutes = Math.Clamp(o.Int("pinMinutes", PinMinutes), 1, 30); IdleMinutes = Math.Clamp(o.Int("idleMinutes", IdleMinutes), 5, 1440); SessionHours = Math.Clamp(o.Int("sessionHours", SessionHours), 1, 168);
        ConfirmNear = o.Str("confirmNear", ConfirmNear) == "secret" ? "secret" : "click"; ConfirmFar = o.Str("confirmFar", ConfirmFar) == "click" ? "click" : "secret";
        AskNew = o.Bool("askNew", AskNew); WatchOk = o.Bool("watch", WatchOk); HideName = o.Bool("hideName", HideName);
        if (o.Has("off")) Off = o.Strs("off").Where(x => Modules.All.Any(m => m.Id == x)).ToHashSet();
        if (o.List("roots") is { } rl) Roots = rl.OfType<Obj>().Where(r => Path.IsPathFullyQualified(r.Str("path", ""))).Select(r => new Obj("path", Path.GetFullPath(r.Str("path")), "write", r.Bool("write"))).Take(30).ToList();
        if (o.Has("protect")) Protect = o.Strs("protect").Select(x => U.Clean(x, 80)).Where(x => x.Length > 0).Take(100).ToList();
        if (o.Sub("alerts") is { } al) Alerts = al;
        if (o.Sub("ui") is { } ui && ui.ToString().Length < 200_000) Ui = ui;
        if (o.Sub("cert") is { } ce) Cert = ce;
        if (o.Sub("now") is { } nw) Now = NowApps.Clean(nw);
        if (o.Sub("auto") is { } au) Auto = Rules.Clean(au); if (o.Sub("mem") is { } mm) Mem = MemAuto.Clean(mm); if (o.Sub("prog") is { } pg) Prog = Progs.Clean(pg);
        if (o.Sub("care") is { } ca) Care = RackUp.Care.Clean(ca); if (o.Sub("spots") is { } sp) Spots = RackUp.Spots.Clean(sp); if (o.Sub("labs") is { } lb) Labs = new Obj("forecast", lb.Bool("forecast"), "rehearse", lb.Bool("rehearse"));
    }
    public Obj ToObj() => new("port", Port, "wanPort", WanPort, "upnpPort", UpnpPort, "remote", Remote, "lan", Lan, "vpn", Vpn, "wan", Wan, "upnp", Upnp, "p2p", P2p, "hostName", HostName,
        "extraHosts", ExtraHosts, "vpnRanges", VpnRanges, "openNets", OpenNets, "openCidrs", OpenCidrs, "openRole", OpenRole.Key(), "pinMinutes", PinMinutes, "idleMinutes", IdleMinutes, "sessionHours", SessionHours,
        "confirmNear", ConfirmNear, "confirmFar", ConfirmFar, "askNew", AskNew, "watch", WatchOk, "hideName", HideName, "off", Off.ToList(), "roots", Roots, "protect", Protect, "alerts", Alerts, "ui", Ui, "cert", Cert, "now", Now, "auto", Auto, "mem", Mem, "prog", Prog, "care", Care, "spots", Spots, "labs", Labs);

    /// <summary>마지막 저장이 안 된 까닭 (null = 잘 적힘). Fails 는 안 된 횟수: 방금 한 일이 적혔는지 부른 쪽이 앎</summary>
    public string SaveError; public int Fails; string _wasCfg, _wasSec; Timer _again;
    public void Save()
    {
        lock (_lk)
            try
            {
                var c = Json.Write(ToObj(), true); if (c != _wasCfg) { Store.Write(PCfg, c); _wasCfg = c; }
                var key = Json.Write(new Obj("d", Devices.Select(d => d.ToObj(true)).ToList(), "a", Accounts.Select(a => { var o = a.ToObj(true); o["seed"] = a.Sealed ?? U.Sha(a.Totp); return o; }).ToList(), "p", _p2pSealed ?? U.Sha(P2pCode)));   // 잠근 값은 같은 내용도 매번 달라지므로 내용으로 견줌
                if (key != _wasSec) { Store.Write(PSec, Json.Write(new Obj("devices", Devices.Select(d => d.ToObj(true)).ToList(), "accounts", Accounts.Select(a => a.ToObj(true)).ToList(), "p2p", P2pCode.Length > 0 ? Vault.Seal(P2pCode) : _p2pSealed ?? ""), true)); _wasSec = key; }
                SaveError = null; _again?.Dispose(); _again = null;
            }
            catch (Exception ex) { SaveError = U.Clean(ex.Message, 200); Fails++; Log.Write("save: " + ex.Message); _again ??= new Timer(_ => Save(), null, 20000, 20000); }
        try { Changed?.Invoke(); } catch { }
    }
}
