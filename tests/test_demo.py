"""예시(--demo) 답에 이 PC 의 진짜 정보가 하나도 없는지: 사용자 · PC 이름, 사용자 폴더, 주소, MAC. 읽기만 하는 일과 되돌릴 것이 없는 일을 모두 불러 봄"""
from mn import *
import re, getpass, uuid
o = json.load(open(os.path.join(ROOT, "tests", "api_text.json"), encoding="utf-8")); src = "".join(open(os.path.join(ROOT, "core", "src", f), encoding="utf-8").read() for f in ("Ops/All.cs", "Host/Host.cs")); ops = sorted(set(re.findall(r'\b[Aa]dd\("([a-zA-Z0-9.]+)", "', src)))
ARG = {**o["_ask"], "sys.history": {"range": "1h"}, "proc.kill": {"pid": 12804}, "net.trace": {"host": "example"}, "net.lookup": {"host": "example"}, "disk.map": {"volume": "C:"}, "clean.large": {"volume": "C:"}, "clean.dup": {"volume": "C:"}, "now.log": {"id": "SNCNow"}, "now.report": {"id": "SNCNow"}, "auto.choices": {}, "scene.run": {"id": "game", "wait": True}, "scene.undo": {"id": "game", "wait": True}, "rule.test": {"id": "keep", "wait": True}, "mem.set": {"preset": "optimal"}, "peer.open": {"id": "demo1"}, "now.far": {"pc": "demo1", "id": "SNCNow", "act": "open"}}
NOT = {"host.service", "svc.install", "svc.remove", "host.kick", "host.ending", "host.elevate", "host.unelevate", "cert.new", "cert.set", "cfg.import", "p2p.code", "p2p.open", "alert.test", "peer.look", "host.set", "power.do"}   # 시험 호스트 자신을 끊거나 밖에 말을 거는 것
user, pc = getpass.getuser(), os.environ.get("COMPUTERNAME", socket.gethostname()); home = os.path.expanduser("~")
mac = "%012X" % uuid.getnode(); ips = {x[4][0] for x in socket.getaddrinfo(socket.gethostname(), None)} - {"127.0.0.1", "::1"}
real = {"user name": user, "PC name": pc, "home folder": home, "MAC": ":".join(re.findall("..", mac)), **{f"address {i}": a for i, a in enumerate(ips)}}
def leaks(t): t = t.replace("\\\\", "\\").lower(); return [k for k, v in real.items() if len(v) > 2 and re.search(r"(?<![\w])" + re.escape(v.lower()) + r"(?![\w])", t)]
check("the sweep notices real details", {"user name", "home folder"} <= set(leaks(json.dumps({"path": home + "\\Downloads"}))) and leaks(json.dumps({"n": pc})))
with Host(47794, {"remote": True}) as h:
    c = Client(47794, app=True); c.auth("pin", pin=h.op("pin.new", {"role": "admin", "trust": "once", "apps": True, "auto": True, "term": True})["pin"], name="phone"); n = 0; WHY = {}
    check("hello", not leaks(json.dumps(c.req("GET", "/api/hello")[1], ensure_ascii=False)), "leak")
    for x in ops:
        if x in NOT: continue
        s, r = c.op(x, **{**ARG.get(x, {}), "confirm": True}); t = json.dumps(r, ensure_ascii=False); n += s == 200; WHY.setdefault(r.get("code") if s != 200 else "ok", []).append(x); bad = leaks(t)
        if x == "disk.map" and s == 200:
            j = r["data"]["id"]
            for _ in range(60):
                r = c.op("job.get", id=j)[1]
                if r["data"]["done"]: break
                time.sleep(.1)
            bad += leaks(json.dumps(r, ensure_ascii=False))
        check("nothing real in " + x, not bad, (bad, [m.group(0) for m in re.finditer(r".{0,40}(?:users\\\\|" + re.escape(user) + r").{0,30}", t, re.I)][:2] if bad else ""))
    for x, a in (("dev.del", {}), ("acc.del", {})): c.op(x, confirm=True, **a)
    check("a missing id never ends other sessions", c.op("host.state")[0] == 200)
    check("most actions answered", n > 80, {k: v for k, v in WHY.items() if k != "ok"}); check("demo folder is invented", h.op("host.state")["config"]["roots"][0]["path"] == "D:\\Data", h.op("host.state")["config"]["roots"])
done()
