// 인증 · 세션 · 잠금. 원격 관리라 여기가 가장 중요하다 (규칙은 THREATS.md).
//  들어오는 길: ① 연결 요청 → 이 PC 에서 허용하면 뜨는 PIN ② 미리 만든 PIN ③ 계정 암호(+일회용 코드) ④ 기억한 기기 ⑤ 허용한 네트워크의 인증 없는 접속 ⑥ 이 PC 의 앱이 주는 한 번짜리 표
//  얼마나: once 이번만 · multi 횟수나 날짜까지 · always 계속
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace RackUp;

public sealed class Session
{
    public string Id, Token, Csrf, Name, DeviceId, Account, Via, Trust, Kind = "web", Lang;
    public Net Net; public string Ip; public Role Role; public bool Term, Files = true, Apps, Auto, Progs;
    public long Created, Seen, Proof;
    public readonly CancellationTokenSource Gone = new();
    public int Sockets;
    public Obj ToObj() => new("id", Id, "name", Name, "account", Account, "device", DeviceId, "via", Via, "trust", Trust, "kind", Kind, "net", Net.Key(), "ip", Ip, "role", Role.Key(), "term", Term, "files", Files, "apps", Apps, "auto", Auto, "progs", Progs, "created", Created, "seen", Seen, "live", Sockets > 0);
}

public sealed class Grant
{
    public Role Role = Role.View; public string Trust = "once"; public int Uses; public int Days; public bool Term, Files = true, Apps, Auto, Progs;
    public static Grant From(Obj o) => new() { Role = Roles.Parse(o.Str("role"), Role.View), Trust = o.Str("trust") is "multi" or "always" ? o.Str("trust") : "once", Uses = Math.Clamp(o.Int("uses"), 0, 1000), Days = Math.Clamp(o.Int("days"), 0, 3650), Term = o.Bool("term"), Files = o.Bool("files", true), Apps = o.Bool("apps"), Auto = o.Bool("auto"), Progs = o.Bool("progs") };
}

public sealed class PairRequest
{
    public string Id, Secret, Name, Ip, Kind, State = "wait"; public Net Net; public long Created; public Grant Grant; public string Pin; public long PinUntil; public int Fails; public string Match, Bucket;
    public Obj ToObj() => new("id", Id, "name", Name, "ip", Ip, "net", Net.Key(), "kind", Kind, "state", State, "created", Created, "match", Match);
}

/// <summary>틀린 횟수에 따라 기다리는 시간이 늘어나는 잠금</summary>
public sealed class Lockout(Func<long> clock)
{
    readonly Dictionary<string, (int fails, long until, long last)> _d = new();
    public static int DelayFor(int fails) => fails < 3 ? 0 : (int)Math.Min(3600, 5L << Math.Min(20, fails - 3));
    /// <summary>남은 잠금 시간(초). 0 = 해도 됨</summary>
    public int Wait(string key) { lock (_d) return _d.TryGetValue(key, out var v) && v.until > clock() ? (int)(v.until - clock()) : 0; }
    public int Fail(string key)
    {
        lock (_d)
        {
            _d.TryGetValue(key, out var v); long now = clock();
            if (now - v.last > 86400) v.fails = 0;
            v.fails++; v.last = now; v.until = now + DelayFor(v.fails); _d[key] = v;
            if (_d.Count > 20000) foreach (var k in _d.Where(x => x.Value.until < now).OrderBy(x => x.Value.last).Take(10000).Select(x => x.Key).ToList()) _d.Remove(k);
            return (int)(v.until - now);
        }
    }
    public void Ok(string key) { lock (_d) _d.Remove(key); }
    public List<Obj> List() { lock (_d) return _d.Where(x => x.Value.fails > 0).OrderByDescending(x => x.Value.last).Take(200).Select(x => new Obj("key", x.Key, "fails", x.Value.fails, "until", x.Value.until, "last", x.Value.last)).ToList(); }
    public void Clear() { lock (_d) _d.Clear(); }
}

/// <summary>요청 수 제한 (양동이)</summary>
public sealed class Bucket(double perSec, double burst, Func<double> clock)
{
    readonly Dictionary<string, (double n, double at)> _d = new();
    public bool Take(string key, double cost = 1)
    {
        lock (_d)
        {
            double now = clock(); if (!_d.TryGetValue(key, out var v)) v = (burst, now);
            v.n = Math.Min(burst, v.n + (now - v.at) * perSec); v.at = now;
            bool ok = v.n >= cost; if (ok) v.n -= cost; _d[key] = v;
            if (_d.Count > 20000) foreach (var k in _d.Where(x => now - x.Value.at > 60).Select(x => x.Key).ToList()) _d.Remove(k);
            return ok;
        }
    }
}

public static class Pw
{
    public const int Iter = 600_000;
    public static int TestIter;   // 시험에서만 빠르게
    public static string Hash(string pw) { var s = U.Rand(16); int n = TestIter > 0 ? TestIter : Iter; return $"p2:{n}:{Convert.ToBase64String(s)}:{Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(pw, s, n, HashAlgorithmName.SHA256, 32))}"; }
    static readonly string Dummy = Hash("dummy");
    /// <summary>없는 계정이어도 같은 시간이 걸리게 가짜 해시로 계산</summary>
    public static bool Check(string pw, string hash)
    {
        var p = (hash ?? Dummy).Split(':'); if (p.Length != 4 || p[0] != "p2" || !int.TryParse(p[1], out int n) || n is < 1 or > 5_000_000) return false;
        var h = Rfc2898DeriveBytes.Pbkdf2(pw ?? "", Convert.FromBase64String(p[2]), n, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(h, Convert.FromBase64String(p[3])) && hash != null;
    }
    public static string Weak(string pw)
    {
        if (pw == null || pw.Length < 10) return L.S("암호는 10자 이상이어야 합니다.", "Use at least 10 characters.");
        if (pw.Length > 200) return L.S("암호가 너무 깁니다.", "The password is too long.");
        if (pw.Distinct().Count() < 5) return L.S("같은 글자가 너무 많습니다.", "Too many repeated characters.");
        return null;
    }
}

public static class Totp
{
    const string A = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    public static string NewSeed() => new(U.Rand(32).Select(b => A[b & 31]).ToArray());
    static byte[] Dec(string s) { var o = new List<byte>(); int buf = 0, bits = 0; foreach (var c in s) { int i = A.IndexOf(char.ToUpperInvariant(c)); if (i < 0) continue; buf = (buf << 5) | i; bits += 5; if (bits >= 8) { o.Add((byte)(buf >> (bits - 8))); bits -= 8; } } return o.ToArray(); }
    public static string At(string seed, long step)
    {
        var m = BitConverter.GetBytes(step); if (BitConverter.IsLittleEndian) Array.Reverse(m);
        var h = HMACSHA1.HashData(Dec(seed), m); int o = h[^1] & 15;
        return ((((h[o] & 127) << 24) | (h[o + 1] << 16) | (h[o + 2] << 8) | h[o + 3]) % 1_000_000).ToString("D6");
    }
    /// <summary>맞으면 그 시각 칸, 틀리면 0. 이미 쓴 칸(last 이하)은 다시 못 씀</summary>
    public static long Check(string seed, string code, long now, long last)
    {
        code = new string((code ?? "").Where(char.IsAsciiDigit).ToArray()); if (code.Length != 6) return 0;
        long s = now / 30, hit = 0;
        for (long i = s - 1; i <= s + 1; i++) if (U.Same(At(seed, i), code) && i > last) hit = i;
        return hit;
    }
}

public sealed class Auth
{
    readonly object _lk = new();
    readonly Config _cfg; readonly Audit _audit; readonly Func<long> _clock;
    public readonly Lockout Locks; public readonly Bucket Req, Pre, Asks;
    readonly Dictionary<string, Session> _s = new();          // 토큰 해시 → 세션
    readonly Dictionary<string, PairRequest> _pairs = new();
    readonly Dictionary<string, (long until, Grant g)> _tickets = new();
    readonly Dictionary<string, long> _denied = new();
    (string code, long until, Grant g, int fails, bool reuse) _pin;
    readonly SemaphoreSlim _pw = new(2);
    /// <summary>연결 요청 · 새 기기 · 세션 바뀜 (앱의 알림 창 · 웹의 실시간 목록)</summary>
    public event Action<string, Obj> Event;

    public Auth(Config cfg, Audit audit, Func<long> clock = null)
    {
        _cfg = cfg; _audit = audit; _clock = clock ?? (() => U.Now); Locks = new(_clock);
        Func<double> f = clock == null ? () => Environment.TickCount64 / 1000.0 : () => _clock();
        Req = new(40, 240, f); Pre = new(4, 30, f); Asks = new(1 / 30.0, 4, f);
    }
    void Fire(string kind, Obj o) { try { Event?.Invoke(kind, o); } catch { } }
    static string NewPin() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    // ── 잠금 ──
    string[] Keys(Net net, string bucket) => net == Net.Wan ? new[] { "ip:" + bucket, "wan" } : new[] { "ip:" + bucket };
    void Gate(Net net, string bucket)
    {
        int w = Locks.Wait("ip:" + bucket);
        // 인터넷 전체 합계는 훨씬 느슨하게 (한 명이 모두를 막지 못하게, 그래도 흩어진 추측은 느려지게)
        if (net == Net.Wan) lock (_lk) w = Math.Max(w, _wanFails.Count(x => x > _clock() - 600) >= 30 ? 60 : 0);
        if (w > 0) throw new Fail("locked", L.S($"여러 번 틀려서 {U.Dur(w)} 동안 막혀 있습니다.", $"Too many wrong tries. Wait {U.Dur(w)}.")) { Extra = new Obj("wait", w) };
    }
    readonly List<long> _wanFails = new();
    Fail Bad(Net net, string bucket, string ip, string who, string act, string msg)
    {
        int w = Locks.Fail("ip:" + bucket);
        if (net == Net.Wan) lock (_lk) { _wanFails.Add(_clock()); if (_wanFails.Count > 200) _wanFails.RemoveRange(0, 100); }
        _audit?.Add(who, ip, net.Key(), act, "", false, msg);
        return new Fail("denied", msg + (w > 0 ? L.S($" {U.Dur(w)} 뒤에 다시 할 수 있습니다.", $" Try again in {U.Dur(w)}.") : "")) { Extra = new Obj("wait", w) };
    }

    // ── ① 연결 요청 → 허용 → PIN ──
    public PairRequest Ask(Net net, string ip, string bucket, string name, string kind)
    {
        Gate(net, bucket);
        lock (_lk)
        {
            long now = _clock(); Sweep(now);
            if (!_cfg.AskNew || net == Net.Wan) throw new Fail("off", L.S("이 PC 는 새 연결 요청을 받지 않습니다. PC 에서 만든 PIN 이나 계정 암호로 들어오세요.", "This PC does not take new requests. Use a PIN made on the PC, or an account."));
            if (_denied.TryGetValue(bucket, out var d) && d > now) throw new Fail("denied", L.S("PC 에서 거절했습니다. 잠시 뒤에 다시 요청하세요.", "The PC said no. Try again later."));
            if (!Asks.Take(bucket)) throw new Fail("busy", L.S("연결 요청을 너무 자주 보냈습니다. 30초 뒤에 다시 하세요.", "Too many requests. Try again in 30 seconds.")); foreach (var old in _pairs.Values.Where(x => x.Ip == ip).ToList()) _pairs.Remove(old.Id);
            if (_pairs.Count >= 5) throw new Fail("busy", L.S("다른 연결 요청을 처리하고 있습니다.", "Other requests are waiting."));
            var r = new PairRequest { Id = U.B64(U.Rand(9)), Secret = U.B64(U.Rand(24)), Name = U.Clean(name, 40) is { Length: > 0 } n ? n : L.S("이름 없는 기기", "Unnamed device"), Ip = ip, Net = net, Bucket = bucket, Kind = kind == "app" ? "app" : "web", Created = now, Match = RandomNumberGenerator.GetInt32(10, 100).ToString() };
            _pairs[r.Id] = r; _audit?.Add(r.Name, ip, net.Key(), "pair.ask", "", true);
            Fire("pair", r.ToObj()); return r;
        }
    }
    void Sweep(long now)
    {
        foreach (var k in _pairs.Where(x => now - x.Value.Created > 180 && (x.Value.Pin == null || x.Value.PinUntil < now)).Select(x => x.Key).ToList()) _pairs.Remove(k);
        foreach (var k in _tickets.Where(x => x.Value.until < now).Select(x => x.Key).ToList()) _tickets.Remove(k);
        foreach (var k in _denied.Where(x => x.Value < now).Select(x => x.Key).ToList()) _denied.Remove(k);
    }
    public List<Obj> Pending() { lock (_lk) { Sweep(_clock()); return _pairs.Values.Where(p => p.State == "wait").Select(p => p.ToObj()).ToList(); } }
    /// <summary>이 PC 에서 허용 → 이 요청에만 통하는 PIN</summary>
    public string Approve(string id, Grant g)
    {
        lock (_lk)
        {
            Sweep(_clock()); if (!_pairs.TryGetValue(id ?? "", out var r)) throw new Fail("gone", L.S("요청이 끝났습니다. 다시 요청하게 하세요.", "The request has expired. Ask again."));
            r.Grant = g; r.Pin = NewPin(); r.PinUntil = _clock() + _cfg.PinMinutes * 60; r.State = "pin"; r.Fails = 0;
            _audit?.Add(L.S("이 PC", "This PC"), "", "loop", "pair.allow", r.Name + " · " + g.Role.Key() + " · " + g.Trust, true); Fire("pair", r.ToObj());
            return r.Pin;
        }
    }
    public void Deny(string id) { lock (_lk) { if (!_pairs.Remove(id ?? "", out var r)) return; r.State = "denied"; _denied[r.Bucket ?? r.Ip] = _clock() + 600; _audit?.Add(L.S("이 PC", "This PC"), "", "loop", "pair.deny", r.Name, true); Fire("pair", r.ToObj()); } }
    public string PairState(string id, string secret) { lock (_lk) { Sweep(_clock()); return _pairs.TryGetValue(id ?? "", out var r) && U.Same(r.Secret, secret) ? r.State : "gone"; } }

    // ── ② 미리 만든 PIN ──
    public (string code, long until) MakePin(Grant g, int minutes = 0, bool reuse = false) { lock (_lk) { _pin = (NewPin(), _clock() + (minutes > 0 ? Math.Min(minutes, 60) : _cfg.PinMinutes) * 60, g, 0, reuse); _audit?.Add(L.S("이 PC", "This PC"), "", "loop", "pin.new", g.Role.Key() + " · " + g.Trust, true); return (_pin.code, _pin.until); } }
    public Obj PinInfo() { lock (_lk) return _pin.code != null && _pin.until > _clock() ? new Obj("pin", _pin.code, "until", _pin.until, "role", _pin.g.Role.Key(), "trust", _pin.g.Trust) : new Obj("pin", null); }
    public void DropPin() { lock (_lk) _pin = default; }

    /// <summary>PIN 으로 들어오기. 요청 번호가 있으면 그 요청의 PIN, 없으면 미리 만든 PIN</summary>
    public (Session s, string deviceToken) WithPin(Net net, string ip, string bucket, string pin, string reqId, string secret, string name, string kind)
    {
        Gate(net, bucket);
        pin = new string((pin ?? "").Where(char.IsAsciiDigit).ToArray());
        lock (_lk)
        {
            long now = _clock(); Sweep(now); Grant g = null; string who = U.Clean(name, 40);
            if (!string.IsNullOrEmpty(reqId))
            {
                if (!_pairs.TryGetValue(reqId, out var r) || !U.Same(r.Secret, secret)) throw new Fail("gone", L.S("연결 요청이 끝났습니다. 다시 요청하세요.", "The request has expired. Ask again."));
                who = r.Name; kind = r.Kind;
                if (r.State != "pin" || r.PinUntil < now) throw new Fail("wait", L.S("아직 PC 에서 허용하지 않았습니다.", "Not allowed on the PC yet."));
                if (!U.Same(r.Pin, pin)) { if (++r.Fails >= 5) { _pairs.Remove(reqId); } throw Bad(net, bucket, ip, who, "login.pin", L.S("PIN 이 맞지 않습니다.", "Wrong PIN.")); }
                g = r.Grant; _pairs.Remove(reqId);
            }
            else
            {
                if (_pin.code == null || _pin.until < now || !U.Same(_pin.code, pin)) { if (_pin.code != null && ++_pin.fails >= 5) _pin = default; throw Bad(net, bucket, ip, who, "login.pin", L.S("PIN 이 맞지 않거나 시간이 지났습니다.", "Wrong or expired PIN.")); }
                g = _pin.g; if (!_pin.reuse) _pin = default;
            }
            Locks.Ok("ip:" + bucket);
            string tok = null; Device dev = null;
            if (g.Trust != "once")
            {
                tok = U.B64(U.Rand(32));
                dev = new Device { Id = U.B64(U.Rand(9)), Name = who.Length > 0 ? who : L.S("이름 없는 기기", "Unnamed device"), Hash = U.Sha(tok), Trust = g.Trust, Role = g.Role, Term = g.Term, Files = g.Files, Apps = g.Apps, Auto = g.Auto, Progs = g.Progs, Kind = kind == "app" ? "app" : "web", Created = now, LastSeen = now, LastIp = ip };
                // multi: 이번 접속도 한 번으로 셈
                if (g.Trust == "multi") { dev.Left = g.Uses > 0 ? g.Uses - 1 : g.Days > 0 ? -1 : 0; dev.Until = g.Days > 0 ? now + g.Days * 86400L : 0; }
                _cfg.Devices.Add(dev); _cfg.Save();
            }
            var s = Open(net, ip, who, g.Role, "pin", g.Trust, dev, kind, g.Term, g.Files, g.Apps, g.Auto, g.Progs);
            _audit?.Add(s.Name, ip, net.Key(), "login.pin", g.Role.Key() + " · " + g.Trust, true); Fire("login", s.ToObj());
            return (s, tok);
        }
    }

    // ── ③ 계정 암호 + 일회용 코드 ──
    public async Task<Session> WithPassword(Net net, string ip, string bucket, string account, string pw, string code, string name, string kind)
    {
        Gate(net, bucket);
        Account a; lock (_lk) a = _cfg.Accounts.FirstOrDefault(x => x.Name.Equals(account ?? "", StringComparison.OrdinalIgnoreCase));
        if (!await _pw.WaitAsync(3000)) throw new Fail("busy", L.S("잠시 뒤에 다시 해 보세요.", "Try again in a moment."));
        bool ok; try { Gate(net, bucket); ok = await Task.Run(() => Pw.Check(pw, a?.Hash)); } finally { _pw.Release(); }   // 한꺼번에 밀어 넣은 추측도 줄을 서는 동안 잠기면 거절
        lock (_lk)
        {
            var wrong = L.S("이름이나 암호 또는 일회용 코드가 맞지 않습니다.", "Wrong name, password or one-time code.");
            if (!ok) throw Bad(net, bucket, ip, account, "login.password", wrong);
            Lost(a); if (a.Totp.Length > 0)
            {
                if (string.IsNullOrEmpty(code)) throw new Fail("need_totp", L.S("인증 앱의 6자리 코드를 넣으세요.", "Enter the 6-digit code from your authenticator."));
                long st = Totp.Check(a.Totp, code, _clock(), a.TotpStep); if (st == 0) throw Bad(net, bucket, ip, account, "login.totp", wrong);
                a.TotpStep = st; _cfg.Save();
            }
            Locks.Ok("ip:" + bucket);
            var s = Open(net, ip, a.Name + (string.IsNullOrEmpty(name) ? "" : " · " + U.Clean(name, 40)), a.Role, "password", "once", null, kind, a.Term, a.Files, a.Apps, a.Auto, a.Progs); s.Account = a.Name; s.Proof = _clock();
            _audit?.Add(s.Name, ip, net.Key(), "login.password", a.Role.Key(), true); Fire("login", s.ToObj()); return s;
        }
    }

    /// <summary>일회용 코드가 켜진 계정인데 그 열쇠를 읽을 수 없으면(다른 PC 로 옮긴 설정, Windows 암호 초기화) 암호만으로 들이지 않음</summary>
    static void Lost(Account a) { if (a.Sealed != null) throw new Fail("totp_lost", L.S("이 계정의 일회용 코드 열쇠를 이 PC 에서 읽을 수 없습니다. PC 앞의 RackUp 에서 일회용 코드를 껐다가 다시 켜세요.", "The one-time code key of this account cannot be read on this PC. Turn one-time codes off and on again in RackUp at the PC.")); }

    // ── ④ 기억한 기기 ──
    public Session WithDevice(Net net, string ip, string bucket, string token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 100) return null;
        var h = U.Sha(token);
        lock (_lk)
        {
            long now = _clock(); var d = _cfg.Devices.FirstOrDefault(x => U.Same(x.Hash, h)); if (d == null) return null;
            if (!d.Nets.Contains(net.Key())) throw new Fail("net", L.S("이 기기는 이 네트워크에서 접속할 수 없게 되어 있습니다.", "This device may not connect from this network."));
            // 브라우저를 켜면 탭마다 한 번씩 들어옴: 방금 만든 접속을 함께 씀 (횟수를 탭 수만큼 쓰고, 마지막 탭의 쿠키 때문에 앞의 탭이 모두 막히던 것)
            if (_s.Values.FirstOrDefault(x => x.DeviceId == d.Id && x.Via == "device" && x.Kind == (d.Kind == "app" ? "app" : "web") && x.Net == net && x.Ip == ip && now - x.Created <= 8 && !Dead(x, now)) is { } same) { same.Seen = now; return same; }
            if (d.Trust == "multi")
            {
                if (d.Until > 0 && d.Until < now || d.Left == 0) { _cfg.Devices.Remove(d); _cfg.Save(); _audit?.Add(d.Name, ip, net.Key(), "login.device", "", false, "expired"); return null; }
                if (d.Left > 0) d.Left--;
            }
            d.LastSeen = now; d.LastIp = ip; _cfg.Save();
            var s = Open(net, ip, d.Name, d.Role, "device", d.Trust, d, d.Kind, d.Term, d.Files, d.Apps, d.Auto, d.Progs);
            _audit?.Add(d.Name, ip, net.Key(), "login.device", d.Role.Key(), true); Fire("login", s.ToObj()); return s;
        }
    }

    // ── ⑤ 인증 없는 접속 (고른 네트워크만. 인터넷 · 연결 코드는 절대 안 됨) ──
    public Role OpenRole(Net net, System.Net.IPAddress ip, bool gateway)
    {
        if (net is Net.Wan or Net.P2p || gateway) return Role.None;
        if (!_cfg.OpenNets.Contains(net.Key())) return Role.None;
        if (net != Net.Loop && _cfg.OpenCidrs.Count > 0 && !_cfg.OpenCidrs.Any(c => Addr.InCidr(ip, c))) return Role.None;
        return _cfg.OpenRole;
    }
    public Session WithOpen(Net net, System.Net.IPAddress ip, bool gateway, string name)
    {
        var r = OpenRole(net, ip, gateway); if (r == Role.None) return null;
        lock (_lk) { var s = Open(net, ip.ToString(), U.Clean(name, 40) is { Length: > 0 } n ? n : L.S("인증 없는 접속", "Open access"), r, "open", "once", null, "web", false, r >= Role.Operate); _audit?.Add(s.Name, s.Ip, net.Key(), "login.open", r.Key(), true); Fire("login", s.ToObj()); return s; }
    }

    // ── ⑥ 이 PC 의 앱이 주는 표 (30초 · 한 번) ──
    public string Ticket(Grant g) { lock (_lk) { Sweep(_clock()); var t = U.B64(U.Rand(24)); _tickets[U.Sha(t)] = (_clock() + 30, g); return t; } }
    public Session WithTicket(Net net, string ip, string ticket, string name, string kind)
    {
        lock (_lk)
        {
            if (net != Net.Loop || !_tickets.Remove(U.Sha(ticket ?? ""), out var t) || t.until < _clock()) throw new Fail("denied", L.S("시간이 지났습니다. 앱에서 다시 여세요.", "Expired. Open it from the app again."));
            var s = Open(net, ip, U.Clean(name, 40) is { Length: > 0 } n ? n : L.S("이 PC 의 앱", "App on this PC"), t.g.Role, "ticket", "once", null, kind, t.g.Term, t.g.Files, t.g.Apps, t.g.Auto, t.g.Progs); s.Proof = _clock();
            _audit?.Add(s.Name, ip, net.Key(), "login.ticket", t.g.Role.Key(), true); return s;
        }
    }

    // ── 세션 ──
    Session Open(Net net, string ip, string name, Role role, string via, string trust, Device d, string kind, bool term, bool files, bool apps = false, bool auto = false, bool progs = false)
    {
        var s = new Session { Id = U.B64(U.Rand(9)), Token = U.B64(U.Rand(32)), Csrf = U.B64(U.Rand(18)), Name = name, Net = net, Ip = ip, Role = role, Via = via, Trust = trust, DeviceId = d?.Id, Kind = kind == "app" ? "app" : "web", Term = term, Files = files, Apps = apps, Auto = auto, Progs = progs, Created = _clock(), Seen = _clock() };
        if (_s.Count >= 200) { var old = _s.OrderBy(x => x.Value.Seen).First(); _s.Remove(old.Key); old.Value.Gone.Cancel(); }
        _s[U.Sha(s.Token)] = s; return s;
    }
    bool Dead(Session s, long now) => now - s.Created > _cfg.SessionHours * 3600L || s.Sockets == 0 && now - s.Seen > _cfg.IdleMinutes * 60L || s.Gone.IsCancellationRequested;
    /// <summary>토큰 → 살아 있는 세션. 다른 종류의 네트워크로 옮겨 온 토큰은 받지 않음</summary>
    public Session Find(string token, Net net)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 100) return null;
        var h = U.Sha(token);
        lock (_lk)
        {
            if (!_s.TryGetValue(h, out var s)) return null;
            if (Dead(s, _clock())) { _s.Remove(h); s.Gone.Cancel(); return null; }
            if (s.Net != net) return null;
            if (s.Via == "open" && !_cfg.OpenNets.Contains(net.Key())) { _s.Remove(h); s.Gone.Cancel(); return null; }
            s.Seen = _clock(); return s;
        }
    }
    public List<Session> Sessions() { lock (_lk) { long now = _clock(); foreach (var k in _s.Where(x => Dead(x.Value, now)).Select(x => x.Key).ToList()) { _s[k].Gone.Cancel(); _s.Remove(k); } return _s.Values.OrderByDescending(x => x.Seen).ToList(); } }
    public bool Revoke(string id) { lock (_lk) { var k = _s.Where(x => x.Value.Id == id).Select(x => x.Key).FirstOrDefault(); if (k == null) return false; _s.Remove(k, out var s); s.Gone.Cancel(); Fire("session", new Obj("id", id, "gone", true)); return true; } }
    public bool RemoveDevice(string id) { if (string.IsNullOrEmpty(id)) return false; lock (_lk) { int n = _cfg.Devices.RemoveAll(d => d.Id == id); foreach (var s in _s.Values.Where(x => x.DeviceId == id).ToList()) Revoke(s.Id); if (n > 0) _cfg.Save(); return n > 0; } }
    /// <summary>기기의 권한이 바뀌면 이미 열린 세션도 새로 로그인하게</summary>
    public void DropDeviceSessions(string id) { if (string.IsNullOrEmpty(id)) return; lock (_lk) foreach (var s in _s.Values.Where(x => x.DeviceId == id).ToList()) Revoke(s.Id); }
    public void DropAccountSessions(string name) { if (string.IsNullOrEmpty(name)) return; lock (_lk) foreach (var s in _s.Values.Where(x => string.Equals(x.Account, name, StringComparison.OrdinalIgnoreCase)).ToList()) Revoke(s.Id); }
    /// <summary>모두 끊기. forget = 기억한 기기도 지움</summary>
    public int KickAll(bool forget, string except = null)
    {
        lock (_lk)
        {
            int n = 0; foreach (var k in _s.Where(x => x.Value.Id != except).Select(x => x.Key).ToList()) { _s.Remove(k, out var s); s.Gone.Cancel(); n++; }
            _pairs.Clear(); _tickets.Clear(); _pin = default; if (forget) { _cfg.Devices.Clear(); _cfg.Save(); }
            Fire("session", new Obj("all", true)); return n;
        }
    }

    // ── 위험한 일 다시 확인 ──
    public string ConfirmMode(Session s)
    {
        if (s == null || s.Via is "ticket" or "local") return "click";
        var m = s.Net is Net.Loop or Net.Lan ? _cfg.ConfirmNear : _cfg.ConfirmFar;
        return m == "secret" && _cfg.Accounts.Any(a => a.Role >= s.Role) ? "secret" : "click";
    }
    public bool Proven(Session s) => ConfirmMode(s) == "click" || _clock() - s.Proof < 300;
    public async Task Prove(Session s, string bucket, string account, string pw, string code)
    {
        Gate(s.Net, bucket);
        Account a; lock (_lk) a = _cfg.Accounts.FirstOrDefault(x => x.Name.Equals(s.Account ?? account ?? "", StringComparison.OrdinalIgnoreCase));
        if (!await _pw.WaitAsync(3000)) throw new Fail("busy", L.S("잠시 뒤에 다시 해 보세요.", "Try again in a moment."));
        bool ok; try { Gate(s.Net, bucket); ok = await Task.Run(() => Pw.Check(pw, a?.Hash)); } finally { _pw.Release(); }
        lock (_lk)
        {
            var wrong = L.S("암호나 일회용 코드가 맞지 않습니다.", "Wrong password or one-time code.");
            if (!ok || a.Role < s.Role) throw Bad(s.Net, bucket, s.Ip, s.Name, "confirm", wrong);
            Lost(a); if (a.Totp.Length > 0) { long st = Totp.Check(a.Totp, code, _clock(), a.TotpStep); if (st == 0) throw Bad(s.Net, bucket, s.Ip, s.Name, "confirm", wrong); a.TotpStep = st; _cfg.Save(); }
            Locks.Ok("ip:" + bucket); s.Proof = _clock(); _audit?.Add(s.Name, s.Ip, s.Net.Key(), "confirm", "", true);
        }
    }
}
