// Linux 구현 2: 디스크 · 네트워크 · 방화벽(ufw) · 사용자 · 공유(samba usershare) · 기록(journalctl) · 업데이트 · 프로그램 · 터미널
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace RackUp.Lin;

public static class LDisks
{
    static readonly HashSet<string> Fs = new() { "ext4", "ext3", "ext2", "xfs", "btrfs", "zfs", "f2fs", "vfat", "exfat", "ntfs", "ntfs3", "fuseblk", "bcachefs", "jfs" }, NetFs = new() { "nfs", "nfs4", "cifs", "fuse.sshfs", "9p" };
    public static List<Obj> Volumes()
    {
        var r = new List<Obj>(); var seen = new HashSet<string>();
        foreach (var l in File.ReadLines("/proc/mounts"))
        {
            var f = l.Split(' '); if (f.Length < 4) continue; var mp = Regex.Replace(f[1], @"\\(\d{3})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString()); bool net = NetFs.Contains(f[2]); if (!net && (!Fs.Contains(f[2]) || !seen.Add(f[0])) || mp.StartsWith("/snap/") || mp.StartsWith("/var/lib/docker/")) continue; if (net && mp.StartsWith("/usr/lib/wsl")) continue;
            var o = new Obj("id", mp, "path", mp, "kind", net ? "net" : f[0].StartsWith("/dev/sd") && S.Read("/sys/block/" + Regex.Replace(f[0][5..], @"\d+$", "") + "/removable") == "1" ? "usb" : "fixed", "ready", !net, "label", f[0], "fs", f[2], "readonly", f[3].Split(',').Contains("ro"), "system", mp == "/", "disk", Regex.Match(f[0], @"nvme\d+n\d+|mmcblk\d+|[shv]d[a-z]+").Value); if (!net) try { var d = new DriveInfo(mp); o["total"] = d.TotalSize; o["free"] = d.AvailableFreeSpace; } catch { o["ready"] = false; } r.Add(o);
        }
        return r;
    }
    public static List<Obj> Physical()
    {
        var r = new List<Obj>(); foreach (var d in LStats.Dirs("/sys/block", "*"))
        {
            var n = Path.GetFileName(d); if (Regex.IsMatch(n, @"^(loop|ram|zram|dm-|sr|md|fd)")) continue; var o = new Obj("id", n, "model", (S.Read(d + "/device/vendor") + " " + S.Read(d + "/device/model")).Trim(), "size", S.Num(d + "/size") * 512, "ssd", S.Read(d + "/queue/rotational") == "0", "bus", n.StartsWith("nvme") ? "NVMe" : S.Read(d + "/removable") == "1" ? "USB" : "SATA"); foreach (var h in LStats.Dirs(d + "/device", "hwmon*").Concat(LStats.Dirs(d + "/device/hwmon", "hwmon*"))) if (S.Num(h + "/temp1_input") is > 0 and var t) o["temp"] = t / 1000;
            if (S.Has("smartctl")) { if (!Win.N.IsAdmin) o["needAdmin"] = true; else { var j = Json.TryObj(S.Try("smartctl", "-a", "-j", "/dev/" + n)); if (j != null) { if (j.Sub("temperature") is { } te) o["temp"] = te.Long("current"); if (j.Sub("power_on_time") is { } po) o["hours"] = po.Long("hours"); o["cycles"] = j.Long("power_cycle_count"); bool ok = j.Sub("smart_status")?.Bool("passed", true) ?? true; var nv = j.Sub("nvme_smart_health_information_log"); if (nv != null) { o["wear"] = nv.Long("percentage_used"); o["spare"] = nv.Long("available_spare"); o["errors"] = nv.Long("media_errors"); o["writeBytes"] = nv.Num("data_units_written") * 512000; o["readBytes"] = nv.Num("data_units_read") * 512000; } long re = 0, pe = 0; foreach (var a in (j.Sub("ata_smart_attributes")?.List("table") ?? new()).OfType<Obj>()) { long raw = a.Sub("raw")?.Long("value") ?? 0; if (a.Int("id") == 5) o["realloc"] = re = raw; if (a.Int("id") == 197) o["pending"] = pe = raw; } o["health"] = !ok || pe > 0 ? "bad" : re > 0 || o.Long("wear") >= 90 ? "warn" : "good"; } } } else o["note"] = L.S("smartmontools 를 설치하면 건강 상태가 보입니다.", "Install smartmontools to see health."); r.Add(o);
        }
        return r;
    }
    public static Obj MemStatus() { var m = S.Kv(S.Read("/proc/meminfo"), ':'); long K(string k) => m.TryGetValue(k, out var v) && long.TryParse(v.Split(' ')[0], out var n) ? n * 1024 : 0; return new Obj("detail", true, "standby", K("Cached") + K("SReclaimable"), "modified", K("Dirty"), "zero", K("MemFree"), "linux", true); }
    public static object MemClean(List<string> w) { S.Root(); long A() => long.Parse(S.Kv(S.Read("/proc/meminfo"), ':')["MemAvailable"].Split(' ')[0]) * 1024; long b = A(); File.WriteAllText("/proc/sys/vm/drop_caches", "3"); Thread.Sleep(200); return new Obj("freed", Math.Max(0, A() - b), "done", w); }
}

public static class LNet
{
    public static HashSet<string> DefaultIfs() { var r = new HashSet<string>(); try { foreach (var l in File.ReadLines("/proc/net/route").Skip(1)) { var f = l.Split('\t'); if (f.Length > 2 && f[1] == "00000000") r.Add(f[0]); } } catch { } return r; }
    static readonly string[] St = { "", "established", "syn-sent", "syn-recv", "fin-wait-1", "fin-wait-2", "time-wait", "closed", "close-wait", "last-ack", "listen", "closing" };
    static (string, int) Ep(string s) { var p = s.Split(':'); var b = Convert.FromHexString(p[0]); for (int i = 0; i < b.Length; i += 4) Array.Reverse(b, i, 4); return (Addr.Plain(new IPAddress(b)).ToString(), Convert.ToInt32(p[1], 16)); }
    public static List<Obj> Conns(bool names)
    {
        var ino = new Dictionary<string, int>(); foreach (var d in Directory.EnumerateDirectories("/proc")) if (int.TryParse(d.AsSpan(6), out int pid)) try { foreach (var f in Directory.EnumerateFiles(d + "/fd")) { var t = new FileInfo(f).LinkTarget; if (t?.StartsWith("socket:[") == true) ino[t[8..^1]] = pid; } } catch { } var r = new List<Obj>();
        foreach (var p in new[] { "tcp", "tcp6", "udp", "udp6" }) try { foreach (var l in File.ReadLines("/proc/net/" + p).Skip(1)) { var f = l.Split(' ', StringSplitOptions.RemoveEmptyEntries); var (la, lp) = Ep(f[1]); var (ra, rp) = Ep(f[2]); int st = Convert.ToInt32(f[3], 16); int pid = ino.GetValueOrDefault(f[9]); bool ls = st == 10 || p.StartsWith("udp") && rp == 0; r.Add(new Obj("proto", p, "local", la, "lport", lp, "remote", ls ? "" : ra, "rport", ls ? 0 : rp, "state", p.StartsWith("udp") ? "" : st < St.Length ? St[st] : "", "pid", pid, "name", names && pid > 0 ? S.Read($"/proc/{pid}/comm") : "")); } } catch { } return r;
    }
    public static object FlushDns() { S.Run("resolvectl", "flush-caches"); return new Obj("ok", true); }
    static string If(string id) => Regex.IsMatch(id, @"^[A-Za-z0-9_.:@-]{1,30}$") ? id : throw new Fail("args", "id");
    public static object SetDns(string id, List<string> sv) { S.Root(); var c = S.Try("nmcli", "-g", "GENERAL.CONNECTION", "device", "show", If(id)).Trim(); if (c.Length == 0 || c == "--") throw new Fail("unsupported", L.S("NetworkManager 가 맡은 어댑터만 바꿀 수 있습니다.", "Only adapters managed by NetworkManager can be changed.")); foreach (var s in sv) if (!IPAddress.TryParse(s, out _)) throw new Fail("args", s); S.Run("nmcli", "connection", "modify", c, "ipv4.dns", string.Join(",", sv.Where(x => !x.Contains(':'))), "ipv6.dns", string.Join(",", sv.Where(x => x.Contains(':'))), "ipv4.ignore-auto-dns", sv.Count > 0 ? "yes" : "no"); S.Run("nmcli", "device", "reapply", id); return new Obj("ok", true); }
    public static object SetNic(string id, bool on, string via) { S.Root(); if (!on && via != null && NetTools.Ifaces().FirstOrDefault(x => x.Str("id") == id)?.List("ips")?.Any(x => ((string)x).StartsWith(via + "/")) == true) throw new Fail("protected", L.S("지금 이 접속이 쓰는 어댑터라 끌 수 없습니다.", "This connection uses that adapter, so it cannot be turned off.")); S.Run("ip", "link", "set", If(id), on ? "up" : "down"); return new Obj("ok", true); }
    public static Obj Wifi(bool scan) { if (!S.Has("nmcli")) return new Obj("has", false, "nets", new List<object>()); var l = new List<Obj>(); foreach (var x in S.Try("nmcli", "-t", "-e", "no", "-f", "IN-USE,SIGNAL,SECURITY,SSID", "device", "wifi", "list", "--rescan", scan ? "yes" : "no").Split('\n')) { var f = x.Split(':', 4); if (f.Length < 4 || f[3].Length == 0) continue; l.Add(new Obj("ssid", f[3], "signal", int.TryParse(f[1], out var s) ? s : 0, "secure", f[2].Length > 0, "now", f[0] == "*")); } var cur = l.FirstOrDefault(x => x.Bool("now")); return new Obj("has", l.Count > 0, "ssid", cur?.Str("ssid"), "signal", cur?.Int("signal") ?? 0, "nets", l.DistinctBy(x => x.Str("ssid")).ToList()); }
    /// <summary>방화벽은 보여 주기만 (ufw · firewalld · nftables). 켜져 있는지는 root 없이도 알 수 있고, ufw 의 규칙은 관리 권한이 있어야 보임</summary>
    public static Obj Firewall()
    {
        var pr = new Obj(); var r = new List<Obj>(); string note = null; bool ufw = S.Has("ufw"), fwd = S.Has("firewall-cmd"); void Rule(string name, bool allow, string dir, string proto, string port, string zone) => r.Add(new Obj("id", zone + "|" + name + "|" + dir + "|" + allow, "name", name, "on", true, "dir", dir, "allow", allow, "proto", proto, "port", port, "app", "", "profile", zone, "mine", false));
        if (ufw)
        {
            bool on = Regex.IsMatch(S.Read("/etc/ufw/ufw.conf"), @"^ENABLED=yes\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase); pr["ufw"] = on;
            if (on && !Win.N.IsAdmin) note = L.S("ufw 의 규칙을 보려면 관리 권한이 필요합니다.", "Admin rights are needed to see the rules of ufw."); else if (on) foreach (Match m in Regex.Matches(S.Run("ufw", "status"), @"^(.+?)\s{2,}(ALLOW|DENY|REJECT|LIMIT)(?: (IN|OUT))?\s+(.+?)(?:\s+# (.*))?$", RegexOptions.Multiline)) { var to = m.Groups[1].Value.Trim(); Rule(m.Groups[5].Success ? m.Groups[5].Value.Trim() : to, m.Groups[2].Value is "ALLOW" or "LIMIT", m.Groups[3].Value == "OUT" ? "out" : "in", to.Contains("/udp") ? "UDP" : to.Contains("/tcp") ? "TCP" : "*", Regex.Match(to, @"^[\d:,]+").Value, m.Groups[4].Value.Trim()); }
        }
        if (fwd)
        {
            bool on = S.Try("firewall-cmd", "--state").Contains("running") && !S.Try("firewall-cmd", "--state").Contains("not running"); pr["firewalld"] = on; if (on)
            {
                var t = S.Try("firewall-cmd", "--list-all"); string G(string k) => Regex.Match(t, @"^\s*" + k + @": (.*)$", RegexOptions.Multiline).Groups[1].Value.Trim(); var zone = t.Split('\n')[0].Split(' ')[0]; if (!t.Contains("services:")) note = L.S("firewalld 의 규칙을 보려면 관리 권한이 필요합니다.", "Admin rights are needed to see the rules of firewalld.");
                foreach (var s in G("services").Split(' ', StringSplitOptions.RemoveEmptyEntries)) Rule(s, true, "in", "*", "", zone); foreach (var s in G("ports").Split(' ', StringSplitOptions.RemoveEmptyEntries)) { var f = s.Split('/'); Rule(s, true, "in", f.Length > 1 ? f[1].ToUpperInvariant() : "*", f[0], zone); }
            }
        }
        if (!ufw && !fwd) note = S.Has("nft") || S.Has("iptables") ? L.S("ufw 나 firewalld 는 없습니다. nftables · iptables 에 직접 적은 규칙은 이 화면에 나오지 않습니다.", "Neither ufw nor firewalld is installed. Rules written straight into nftables or iptables are not shown here.") : L.S("아는 방화벽(ufw · firewalld)이 설치되어 있지 않습니다.", "No firewall RackUp knows (ufw, firewalld) is installed.");
        note = (note == null ? "" : note + " ") + L.S("리눅스에서는 방화벽을 보여 주기만 합니다. 바꾸는 것은 터미널에서 직접 하세요.", "On Linux the firewall is only shown. Change it yourself in a terminal."); return new Obj("profiles", pr, "rules", r, "note", note);
    }
    /// <summary>다른 기기가 들어오게 하려면 직접 칠 명령 (RackUp 은 실행하지 않음)</summary>
    public static string FwHow(int port) => Regex.IsMatch(S.Read("/etc/ufw/ufw.conf"), @"^ENABLED=yes\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase) ? $"sudo ufw allow {port}/tcp comment RackUp" : S.Has("firewall-cmd") && S.Try("firewall-cmd", "--state").Trim() == "running" && !S.Try("firewall-cmd", $"--query-port={port}/tcp").StartsWith("yes") ? $"sudo firewall-cmd --permanent --add-port={port}/tcp && sudo firewall-cmd --reload" : null;
}

public static class LUsers
{
    static string Nm(string n) => Regex.IsMatch(n ?? "", @"^[a-z_][a-z0-9_-]{0,31}$") ? n : throw new Fail("args", L.S("이름은 영어 소문자 · 숫자 · - _ 만 쓸 수 있습니다.", "Use lower-case letters, digits, - and _ only."));
    static List<string> Admins() => File.ReadLines("/etc/group").Select(l => l.Split(':')).Where(f => f.Length > 3 && f[0] is "sudo" or "wheel" && f.Length > 3).SelectMany(f => f[3].Split(',')).Where(x => x.Length > 0).ToList();
    public static List<Obj> Users() { var ad = Admins(); var lk = Win.N.IsAdmin ? File.ReadLines("/etc/shadow").Select(l => l.Split(':')).Where(f => f.Length > 1 && f[1].StartsWith('!')).Select(f => f[0]).ToHashSet() : new(); return File.ReadLines("/etc/passwd").Select(l => l.Split(':')).Where(f => f.Length > 6 && int.TryParse(f[2], out var u) && (u == 0 || u is >= 1000 and < 60000)).Select(f => new Obj("name", f[0], "full", f[4].Split(',')[0], "note", f[6], "on", !lk.Contains(f[0]), "last", 0, "admin", f[2] == "0" || ad.Contains(f[0]), "me", f[0] == Environment.UserName)).ToList(); }
    public static List<Obj> Groups() => File.ReadLines("/etc/group").Select(l => l.Split(':')).Where(f => f.Length > 3 && (f[3].Length > 0 || f[0] is "sudo" or "wheel" or "docker")).Select(f => new Obj("name", f[0], "note", "", "members", f[3].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => (object)x).ToList())).ToList();
    static void Safe(string n) { if (n == "root" || n == Environment.UserName || Admins() is { Count: 1 } a && a[0] == n) throw new Fail("protected", L.S("root 나 마지막 관리자는 끄거나 지울 수 없습니다.", "root and the last administrator cannot be disabled or removed.")); }
    static void Chpw(string n, string pw) { if (string.IsNullOrEmpty(pw) || pw.Any(char.IsControl)) throw new Fail("args", L.S("암호를 넣으세요.", "Enter a password.")); var (c, o) = U.Run(S.Which("chpasswd"), Array.Empty<string>(), 10000, n + ":" + pw + "\n"); if (c != 0) throw new Fail("run", U.Clean(o, 200)); }
    public static object Add(string n, string pw, string full) { S.Root(); Nm(n); S.Run("useradd", "-m", "-c", U.Clean(full, 60).Replace(":", " "), n); Chpw(n, pw); return new Obj("ok", true); }
    public static object Del(string n) { S.Root(); Safe(Nm(n)); S.Run("userdel", n); return new Obj("ok", true); }
    public static object Enable(string n, bool on) { S.Root(); Nm(n); if (!on) Safe(n); S.Run("usermod", on ? "-U" : "-L", n); return new Obj("ok", true); }
    public static object Password(string n, string pw) { S.Root(); Chpw(Nm(n), pw); return new Obj("ok", true); }
    public static object Group(string g, string u, bool on) { S.Root(); if (!on && g is "sudo" or "wheel" && !on) Safe(u); S.Run("gpasswd", on ? "-a" : "-d", Nm(u), Nm(g)); return new Obj("ok", true); }
    public static Obj Shares() { var r = new List<Obj>(); Obj cur = null; foreach (var l in S.Try("testparm", "-s", "--suppress-prompt").Split('\n')) { var m = Regex.Match(l.Trim(), @"^\[(.+)\]$"); if (m.Success) { cur = m.Groups[1].Value is "global" ? null : new Obj("name", m.Groups[1].Value, "note", "", "system", m.Groups[1].Value is "homes" or "printers" or "print$", "kind", "disk", "path", "", "users", 0); if (cur != null) r.Add(cur); } else if (cur != null) { int i = l.IndexOf('='); if (i > 0) { var k = l[..i].Trim(); if (k == "path") cur["path"] = l[(i + 1)..].Trim(); if (k == "comment") cur["note"] = l[(i + 1)..].Trim(); } } } foreach (var n in S.Try("net", "usershare", "info", "--long").Split("\n[").Select(x => x.TrimStart('['))) { int e = n.IndexOf(']'); if (e <= 0 || r.Any(x => x.Str("name") == n[..e])) continue; var d = S.Kv(n, '='); if (d.ContainsKey("path")) r.Add(new Obj("name", n[..e], "note", d.GetValueOrDefault("comment", ""), "system", false, "kind", "disk", "path", d["path"], "users", 0)); } return new Obj("shares", r, "sessions", new List<object>(), "note", S.Has("smbd") ? null : L.S("samba 를 설치하면 폴더를 공유할 수 있습니다.", "Install samba to share folders.")); }
    public static object ShareAdd(string n, string p, string note) { if (!Regex.IsMatch(n ?? "", @"^[^\\/:*?""<>|%\[\]=;,+\x00-\x1f]{1,60}$")) throw new Fail("args", L.S("이름에 쓸 수 없는 글자가 있습니다.", "The name has characters that are not allowed.")); p = Path.GetFullPath(p ?? ""); if (!Directory.Exists(p) || p is "/" or "/etc" or "/root" or "/boot") throw new Fail("args", L.S("공유할 수 없는 폴더입니다.", "That folder cannot be shared.")); S.Run("net", "usershare", "add", n, p, U.Clean(note, 80), "Everyone:R", "guest_ok=n"); return new Obj("ok", true); }
    public static object ShareDel(string n) { if (n.StartsWith('-')) throw new Fail("args", "name"); S.Run("net", "usershare", "delete", n); return new Obj("ok", true); }
}

public static class LEvents
{
    public static readonly string[] Channels = { "all", "kernel", "auth", "services" };
    /// <summary>두 때 사이의 경고 이상과, 꾸러미를 설치 · 제거한 기록(apt · dnf · pacman 이 남긴 글)</summary>
    public static List<Obj> Between(long from, long to)
    {
        var r = new List<Obj>(); if (S.Has("journalctl") && (Win.N.IsAdmin || LPower.CanJournal)) r.AddRange(Parse(S.Try("journalctl", "-o", "json", "-n", "150", "-p", "warning", "--no-pager", "--since=@" + from, "--until=@" + to, "--output-fields=MESSAGE,PRIORITY,SYSLOG_IDENTIFIER,_PID")));
        foreach (var (f, re) in new[] { ("/var/log/dpkg.log", @"^(\S+ \S+) (install|remove|purge|upgrade) (\S+)"), ("/var/log/dnf5.log", @"^(\S+) .*(Installed|Removed|Upgraded): (\S+)"), ("/var/log/pacman.log", @"^\[([^\]]+)\] \[ALPM\] (installed|removed|upgraded) (\S+)") }) try { if (File.Exists(f)) foreach (var l in File.ReadLines(f)) { var m = Regex.Match(l, re); if (m.Success && DateTime.TryParse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var d) && U.Unix(d) is var t && t >= from && t <= to) r.Add(new Obj("t", t, "level", 4, "source", Path.GetFileNameWithoutExtension(f), "id", 0, "msg", m.Groups[2].Value + " " + m.Groups[3].Value, "what", "install")); } } catch { }
        return r;
    }
    public static List<Obj> Read(string ch, int level, int hours, string source, int max)
    {
        var a = new List<string> { "-o", "json", "-n", Math.Clamp(max, 1, 500).ToString(), "-r", "--no-pager", "--output-fields=MESSAGE,PRIORITY,SYSLOG_IDENTIFIER,_PID" }; if (hours > 0) a.Add($"--since=-{hours}h"); if (level > 0) a.Add("-p" + level switch { 1 => "crit", 2 => "err", 3 => "warning", _ => "debug" }); switch (ch) { case "kernel": a.Add("-k"); break; case "auth": a.Add("--facility=auth,authpriv"); break; case "services": a.Add("-u"); a.Add("*.service"); break; case "all": break; default: throw new Fail("args", "channel"); } if (!string.IsNullOrEmpty(source)) { if (!Regex.IsMatch(source, @"^[\w@.:-]{1,100}$")) throw new Fail("args", "source"); a.Add("-t"); a.Add(source); }
        if (S.Has("journalctl") && !Win.N.IsAdmin && !LPower.CanJournal) throw new NeedAdmin(L.S("이 사용자는 시스템 기록을 읽을 수 없습니다. 관리 권한을 켜거나, 사용자를 systemd-journal 모임에 넣으세요.", "This user may not read the system journal. Turn on admin rights, or add the user to the systemd-journal group."));
        return Parse(S.Run("journalctl", a.ToArray()));
    }
    static List<Obj> Parse(string text)
    {
        var r = new List<Obj>(); foreach (var l in text.Split('\n')) { var o = Json.TryObj(l); if (o == null) continue; int p = int.TryParse(o.Str("PRIORITY"), out var v) ? v : 6; r.Add(new Obj("t", long.Parse(o.Str("__REALTIME_TIMESTAMP", "0")) / 1000000, "level", p <= 2 ? 1 : p == 3 ? 2 : p == 4 ? 3 : 4, "source", o.Str("SYSLOG_IDENTIFIER", ""), "id", 0, "msg", U.Cut(o.Str("MESSAGE") ?? "", 4000))); } return r;
    }
}

public static class LUpdate
{
    static (long at, Obj o) _c;
    public static Obj State(bool fresh)
    {
        if (!fresh && _c.o != null && U.Now - _c.at < 900) return _c.o; var p = new List<Obj>(); string err = "";
        if (S.Has("apt")) { if (fresh && Win.N.IsAdmin) S.Try("apt-get", "update", "-qq"); foreach (Match m in Regex.Matches(S.Try("apt", "list", "--upgradable"), @"^([^/\s]+)/\S+ (\S+) \S+ \[upgradable from: (\S+)\]", RegexOptions.Multiline)) p.Add(new Obj("title", $"{m.Groups[1].Value} {m.Groups[3].Value} → {m.Groups[2].Value}", "size", 0, "kb", "", "down", false, "reboot", m.Groups[1].Value.StartsWith("linux-image") ? 1 : 0)); }
        else if (S.Has("dnf")) foreach (Match m in Regex.Matches(fresh ? S.Try("dnf", "-q", "check-update") : S.Try("dnf", "-q", "-C", "check-update"), @"^(\S+)\.\S+\s+(\S+)\s+\S+$", RegexOptions.Multiline)) p.Add(new Obj("title", m.Groups[1].Value + " " + m.Groups[2].Value, "size", 0)); else if (S.Has("pacman")) foreach (var l in S.Try("pacman", "-Qu").Split('\n').Where(x => x.Length > 0)) p.Add(new Obj("title", l, "size", 0)); else if (S.Has("zypper")) foreach (Match m in Regex.Matches(S.Try("zypper", "--no-refresh", "--non-interactive", "list-updates"), @"^\S* *\|[^|]*\| *(\S+) *\| *(\S+) *\| *(\S+) *\|", RegexOptions.Multiline)) { if (m.Groups[1].Value != "Name") p.Add(new Obj("title", $"{m.Groups[1].Value} {m.Groups[2].Value} → {m.Groups[3].Value}", "size", 0)); } else err = L.S("apt · dnf · pacman · zypper 만 압니다.", "Only apt, dnf, pacman and zypper are known.");
        var h = new List<Obj>(); try { foreach (Match m in Regex.Matches(string.Join('\n', File.ReadLines("/var/log/dpkg.log").Where(l => l.Contains(" upgrade ") || l.Contains(" install ")).TakeLast(60).Reverse()), @"^(\S+ \S+) (upgrade|install) (\S+) (\S+) (\S+)$", RegexOptions.Multiline)) h.Add(new Obj("title", m.Groups[3].Value.Split(':')[0] + " " + m.Groups[5].Value, "t", DateTime.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var t) ? U.Unix(t) : 0, "result", 2, "op", 1)); } catch { }
        long ck = 0; try { ck = U.Unix(File.GetLastWriteTimeUtc("/var/lib/apt/periodic/update-success-stamp") is { Year: > 2000 } x ? x : Directory.GetLastWriteTimeUtc("/var/lib/apt/lists")); } catch { } if (!S.Has("apt")) { ck = 0; foreach (var d in S.Has("dnf") ? new[] { "/var/cache/libdnf5", "/var/cache/dnf" } : S.Has("pacman") ? new[] { "/var/lib/pacman/sync" } : ["/var/cache/zypp/solv", "/var/cache/zypp/raw"]) try { ck = Math.Max(ck, Directory.GetFileSystemEntries(d).Select(x => U.Unix(File.GetLastWriteTimeUtc(x))).DefaultIfEmpty(0).Max()); } catch { } } else if (ck < 0) ck = 0; var o = new Obj("pending", p, "history", h, "checked", ck, "installed", h.FirstOrDefault()?.Long("t") ?? 0, "reboot", File.Exists("/var/run/reboot-required"), "error", err); _c = (U.Now, o); return o;
    }
    /// <summary>꾸러미를 바꾸는 일은 하지 않음: 배포판의 업데이트 도구가 물어보고 정할 것이 많음. 칠 명령만 알려 줌</summary>
    public static object Install() => throw new Fail("unsupported", L.S("리눅스에서는 업데이트를 보여 주기만 합니다. 터미널에서 직접 설치하세요: ", "On Linux updates are only shown. Install them yourself in a terminal: ") + How);
    static string How => S.Has("apt") ? "sudo apt update && sudo apt upgrade" : S.Has("dnf") ? "sudo dnf upgrade" : S.Has("pacman") ? "sudo pacman -Syu" : S.Has("zypper") ? "sudo zypper update" : "";
}

public static class LApps
{
    static readonly string[] Keep = { "bash", "coreutils", "systemd", "apt", "dpkg", "libc6", "sudo", "util-linux", "init", "linux-base", "openssh-server", "network-manager", "rackup" };
    public static List<Obj> List() => S.Has("dpkg-query") ? S.Run("dpkg-query", "-W", "-f", "${Package}\t${Version}\t${Installed-Size}\t${Maintainer}\t${binary:Summary}\t${Essential}\n").Split('\n').Select(l => l.Split('\t')).Where(f => f.Length > 5).Select(f => new Obj("id", f[0], "name", f[0], "version", f[1], "size", long.TryParse(f[2], out var s) ? s * 1024 : 0, "company", Regex.Replace(f[3], " <.*", ""), "date", "", "note", f[4], "can", false)).ToList() : !S.Has("rpm") && S.Has("pacman") ? S.Run("pacman", "-Q").Split('\n').Select(l => l.Split(' ')).Where(x => x.Length == 2).Select(x => new Obj("id", x[0], "name", x[0], "version", x[1], "size", 0, "company", "", "can", false)).ToList() : S.Run("rpm", "-qa", "--qf", "%{NAME}\t%{VERSION}\t%{SIZE}\t%{VENDOR}\n").Split('\n').Select(l => l.Split('\t')).Where(f => f.Length > 3).Select(f => new Obj("id", f[0], "name", f[0], "version", f[1], "size", long.TryParse(f[2], out var s) ? s : 0, "company", f[3], "can", false)).OrderBy(x => x.Str("name")).ToList();
    public static object Uninstall(string id) => throw new Fail("unsupported", L.S("리눅스에서는 설치한 꾸러미를 보여 주기만 합니다. 배포판의 꾸러미 도구로 지우세요.", "On Linux installed packages are only shown. Remove them with your distribution's package tool."));
}

/// <summary>Linux 터미널: posix_openpt + posix_spawn(SETSID). root 서비스면 'login' 을 띄워 그 PC 의 사용자 이름 · 암호를 물음</summary>
public sealed unsafe class LPty : Win.IPty
{
    [DllImport("libc", SetLastError = true)] static extern int posix_openpt(int f); [DllImport("libc")] static extern int grantpt(int fd); [DllImport("libc")] static extern int unlockpt(int fd); [DllImport("libc")] static extern int ptsname_r(int fd, byte* b, nint n); [DllImport("libc")] static extern int ioctl(int fd, nuint r, ushort* ws); [DllImport("libc")] static extern int waitpid(int pid, int* st, int o); [DllImport("libc")] static extern int fcntl(int fd, int c, int a);
    [DllImport("libc")] static extern int posix_spawn_file_actions_init(void* a); [DllImport("libc")] static extern int posix_spawn_file_actions_addopen(void* a, int fd, byte* p, int fl, uint m); [DllImport("libc")] static extern int posix_spawn_file_actions_adddup2(void* a, int f, int t); [DllImport("libc")] static extern int posix_spawnattr_init(void* a); [DllImport("libc")] static extern int posix_spawnattr_setflags(void* a, short f); [DllImport("libc")] static extern int posix_spawnattr_setsigdefault(void* a, void* s); [DllImport("libc")] static extern int posix_spawnattr_setsigmask(void* a, void* s); [DllImport("libc")] static extern int posix_spawn(int* pid, byte* path, void* fa, void* at, byte** argv, byte** env);
    int _fd; public Stream Out { get; private set; } public Stream In { get; private set; } public int Pid { get; private set; }
    public static LPty Open(string shell, string dir, int cols, int rows)
    {
        int fd = posix_openpt(2 | 0x100); if (fd < 0 || grantpt(fd) != 0 || unlockpt(fd) != 0) throw new Fail("os", "pty"); fcntl(fd, 2, 1); var nb = stackalloc byte[128]; ptsname_r(fd, nb, 128); var t = new LPty { _fd = fd }; t.Resize(cols, rows); bool root = Win.N.IsAdmin; var sh = root ? S.Which("login") : Environment.GetEnvironmentVariable("SHELL") is { Length: > 0 } s && File.Exists(s) ? s : "/bin/bash";
        var fa = stackalloc byte[256]; var at = stackalloc byte[512]; var full = stackalloc byte[128]; new Span<byte>(full, 128).Fill(0xFF); var none = stackalloc byte[128]; new Span<byte>(none, 128).Clear(); posix_spawn_file_actions_init(fa); posix_spawn_file_actions_addopen(fa, 0, nb, 2, 0); posix_spawn_file_actions_adddup2(fa, 0, 1); posix_spawn_file_actions_adddup2(fa, 0, 2); posix_spawnattr_init(at); posix_spawnattr_setsigdefault(at, full); posix_spawnattr_setsigmask(at, none); posix_spawnattr_setflags(at, 0x80 | 0x04 | 0x08);
        var argv = root ? new[] { sh } : new[] { "/bin/sh", "-c", "cd \"$HOME\" && exec \"$0\" -l", sh }; var path = root ? sh : "/bin/sh"; var env = new List<string> { "TERM=xterm-256color", "COLORTERM=truecolor" }; foreach (var k in new[] { "HOME", "USER", "LOGNAME", "PATH", "LANG", "SHELL", "XDG_RUNTIME_DIR" }) if (Environment.GetEnvironmentVariable(k) is { } v) env.Add(k + "=" + v);
        var mem = new List<IntPtr>(); byte* C(string x) { var p = Marshal.StringToCoTaskMemUTF8(x); mem.Add(p); return (byte*)p; } var av = stackalloc byte*[argv.Length + 1]; for (int i = 0; i < argv.Length; i++) av[i] = C(argv[i]); av[argv.Length] = null; var ev = stackalloc byte*[env.Count + 1]; for (int i = 0; i < env.Count; i++) ev[i] = C(env[i]); ev[env.Count] = null; int pid0; int e = posix_spawn(&pid0, C(path), fa, at, av, ev); foreach (var m in mem) Marshal.FreeCoTaskMem(m); if (e != 0) throw new Fail("os", "spawn " + e);
        int pid = pid0; t.Pid = pid; t.Out = new Fd(fd); t.In = t.Out; new Thread(() => { int st; waitpid(pid, &st, 0); }) { IsBackground = true }.Start(); return t;
    }
    sealed class Fd(int fd) : Stream { [DllImport("libc", SetLastError = true)] static extern nint read(int fd, byte* b, nint n); [DllImport("libc", SetLastError = true)] static extern nint write(int fd, byte* b, nint n); public override int Read(byte[] b, int o, int c) { fixed (byte* p = b) { while (true) { var n = read(fd, p + o, c); if (n >= 0) return (int)n; if (Marshal.GetLastWin32Error() != 4) return 0; } } } public override void Write(ReadOnlySpan<byte> s) { fixed (byte* p = s) { int o = 0; while (o < s.Length) { var n = write(fd, p + o, s.Length - o); if (n <= 0) { if (Marshal.GetLastWin32Error() == 4) continue; return; } o += (int)n; } } } public override void Write(byte[] b, int o, int c) => Write(b.AsSpan(o, c)); public override void Flush() { } public override bool CanRead => true; public override bool CanWrite => true; public override bool CanSeek => false; public override long Length => 0; public override long Position { get => 0; set { } } public override long Seek(long o, SeekOrigin w) => 0; public override void SetLength(long v) { } }
    public void Resize(int c, int r) { var w = stackalloc ushort[4]; w[0] = (ushort)Math.Clamp(r, 3, 300); w[1] = (ushort)Math.Clamp(c, 10, 500); w[2] = 0; w[3] = 0; ioctl(_fd, 0x5414, w); }
    [DllImport("libc")] static extern int close(int fd);
    public void Dispose() { if (_fd <= 0) return; int f = _fd; _fd = 0; S.kill(-Pid, 1); close(f); }
}
