using System; using System.Collections.Generic; using System.Linq; using RackUp;
namespace RackUpApp
{
    /// <summary>그림 찍기용 꾸민 자료 (실제 컴퓨터가 아님)</summary>
    static class Demo
    {
        public static void Start() { HostLink.Fake = (op, a) => Get(op); } static List<object> Li(params object[] x) => x.ToList();
        static object Get(string op)
        {
            long n = U.Now, boot = n - 86400 * 3 - 5400; string S(string ko, string en) => RackUp.L.S(ko, en); var r = new Random(4); object Wave(double b, double w) => Enumerable.Range(0, 60).Select(i => (object)Math.Round(b + Math.Sin(i / 6.0) * w + r.NextDouble() * w, 1)).ToList();
            switch (op)
            {
                case "sys.info": return new Obj("name", S("서재 노트북", "Study laptop"), "os", "Fedora Linux 43", "boot", boot, "cpu", "AMD Ryzen 7 7840U");
                case "sys.stats": return new Obj("cpu", new Obj("pct", 14.0, "mhz", 3300L, "temp", 52.0, "cores", Enumerable.Range(0, 16).Select(i => (object)(6.0 + i * 37 % 41)).ToList()), "mem", new Obj("pct", 46.0, "total", 32e9, "used", 14.7e9, "swap", 0.0, "swapMax", 8e9), "disk", new Obj("read", 1.2e6, "write", 380e3), "net", new Obj("rx", 640e3, "tx", 92e3), "procs", 312, "gpu", Li(new Obj("name", "AMD GPU", "pct", 6.0, "memUsed", 9e8, "memTotal", 4e9, "temp", 47.0)), "battery", new Obj("pct", 83, "ac", true), "temps", Li(new Obj("name", "k10temp · Tctl", "c", 52.0), new Obj("name", "amdgpu · edge", "c", 47.0), new Obj("name", "nvme · Composite", "c", 39.0)));
                case "sys.history": return new Obj("series", new Obj("cpu", Wave(14, 9), "mem", Wave(44, 2)));
                case "disk.volumes": return Li(new Obj("id", "/", "ready", true, "total", 510L << 30, "free", 301L << 30), new Obj("id", "/home/data", "ready", true, "total", 930L << 30, "free", 74L << 30));
                case "proc.list": return Li(new Obj("name", "firefox", "cpu", 4.1, "mem", 1.9e9), new Obj("name", "gnome-shell", "cpu", 1.7, "mem", 4.1e8), new Obj("name", "code", "cpu", 1.2, "mem", 1.1e9), new Obj("name", "postgres", "cpu", 0.4, "mem", 2.2e8), new Obj("name", "rackup", "cpu", 0.1, "mem", 7.4e7));
                case "care.today": return new Obj("head", S("조용한 하루입니다. 볼 것이 하나 있습니다.", "A quiet day. There is one thing to look at."), "lines", Li(new Obj("level", "good", "text", S("9시간 12분 켜져 있습니다, 절전 1시간 40분.", "On for 9h 12m, asleep for 1h 40m.")), new Obj("level", "info", "text", S("가장 바빴던 때는 14:20, CPU 91%.", "Busiest at 14:20, CPU 91%.")), new Obj("level", "warn", "text", S("실패한 서비스가 하나 있습니다: backup.service", "One service has failed: backup.service"))));
                case "fix.list": return new Obj("items", Li(new Obj("id", "a", "title", S("늘 켜져 있어야 할 서비스가 멈춰 있습니다: Nightly backup", "A service that should always run has stopped: Nightly backup"), "why", S("시작 유형이 '자동'인데 지금 꺼져 있고, 스스로 정상으로 끝난 것이 아닙니다.", "Its startup type is Automatic, it is not running, and it did not end normally."), "will", Li(S("서비스 Nightly backup 시작", "Start the service Nightly backup")), "undo", S("다시 멈춥니다.", "Stops it again."))), "log", Li());
                case "power.log": { object E(long t, string k, string ko, string en) => new Obj("t", t, "kind", k, "text", S(ko, en)); return new Obj("boot", boot, "now", n, "up", 71.4, "up30", 64.0, "lost30", 1, "source", "log", "entries", Li(E(n - 30000, "wake", "절전에서 깨어남 · 7시간 10분 만에", "Woke up · after 7h 10m"), E(n - 55800, "sleep", "절전", "Went to sleep"), E(boot, "on", "다시 켜짐 · 1분 5초 만에", "Started again · after 1m 5s"), E(boot - 65, "off", "다시 시작", "Restarted"), E(boot - 400000, "on", "켜짐 · 8시간 2분 만에", "Turned on · after 8h 2m"), E(boot - 429000, "lost", "갑자기 꺼짐 (이유는 기록에 없음)", "Went off without a shutdown (reason not recorded)"))); }
                case "svc.list": { object V(string a, string b, string st, string ty) => new Obj("name", a, "title", b, "state", st, "start", ty); return Li(V("backup", "Nightly backup", "failed", "auto"), V("NetworkManager", "Network Manager", "running", "auto"), V("bluetooth", "Bluetooth service", "running", "auto"), V("cups", "CUPS Scheduler", "running", "auto"), V("sshd", "OpenSSH server daemon", "stopped", "manual"), V("user:syncd", S("파일 맞추기 (내 서비스)", "File sync (my service)"), "running", "auto")); }
                case "host.state": return new Obj("config", new Obj("remote", true), "urls", Li("https://192.168.0.20:47600/"), "web", new Obj("fp", "3A:91:…:C4:07"), "helper", false); case "pair.list": return Li();
                case "dev.list": return new Obj("devices", Li(new Obj("id", "1", "name", S("내 폰", "My phone"), "role", "admin", "lastSeen", n - 700, "lastIp", "192.168.0.31")), "sessions", Li(new Obj("via", "device"))); default: return new Obj("ok", true);
            }
        }
    }
}
