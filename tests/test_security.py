"""보안 시험: 인증 · 잠금 · 출처/이름 바꿔치기 · CSRF · 역할 · 경로 탈출 · 문(인터넷/보통) 구분. 예시 호스트만 씀."""
from mn import *
P = 47710
def grant(h, **k): d = dict(role="admin", trust="once"); d.update(k); return h.op("pin.new", d)["pin"]

with Host(P, {"remote": True, "wan": True}) as h:
    c = Client(P)
    # ── 페이지와 머리글 ──
    s, b = c.req("GET", "/"); check("index", s == 200 and b"<" in b); H = {k.lower(): v for k, v in c.last.getheaders()}
    check("csp", "default-src 'none'" in H.get("content-security-policy", "") and "unsafe" not in H["content-security-policy"], H.get("content-security-policy"))
    check("nosniff/frame", H.get("x-content-type-options") == "nosniff" and H.get("x-frame-options") == "DENY"); check("no server header", "server" not in H)
    s, b = c.req("GET", "/api/hello"); check("hello", s == 200 and b["app"] == "RackUp" and "me" not in b)
    s, b = Client(P + 1).req("GET", "/api/hello"); check("wan hides name/version", b["net"] == "wan" and b["name"] == "RackUp" and b["version"] == "", b)
    # ── 로그인 없이는 아무것도 ──
    for p in ("/api/op/proc.list", "/api/op/sys.info", "/api/op/host.state"): s, b = c.req("POST", p, {}); check("401 " + p, s == 401, (s, b))
    s, b = c.req("GET", "/api/file/down?path=/x"); check("401 down", s == 401); s, k = c.ws("/ws/live"); check("401 ws", s == 401, s); s, k = c.ws("/ws/term"); check("401 term", s == 401, s)
    # ── 이름 바꿔치기(DNS rebinding) · 다른 사이트 ──
    for host in ("evil.example", "evil.example:%d" % P, "127.0.0.1.evil.example"): s, b = c.req("GET", "/api/hello", host=host); check("host refused " + host, s in (400, 421), s)
    s, b = c.req("GET", "/api/hello", host="localhost:%d" % P); check("localhost ok", s == 200)
    pin = grant(h); s, b = c.req("POST", "/api/auth/pin", {"pin": pin}, origin="https://evil.example"); check("cross origin login", s == 403 and b["code"] == "origin", (s, b))
    s, b = c.req("POST", "/api/auth/pin", {"pin": pin}, headers={"Sec-Fetch-Site": "cross-site"}); check("sec-fetch-site", s == 403, s); s, b = c.req("POST", "/api/auth/pin", {"pin": pin}, origin=None); check("no origin, no app header", s == 403, s)
    s, b = c.auth("pin", pin=pin, name="PC browser"); check("pin login", s == 200 and b["me"]["role"] == "admin", (s, b)); sc = [v for k, v in c.last.getheaders() if k.lower() == "set-cookie"]
    check("cookie flags", len(sc) == 1 and all(x in sc[0].lower() for x in ("secure", "httponly", "samesite=strict", "path=/")) and sc[0].startswith("__Host-mn_s="), sc); check("no token in body", "session" not in b)
    s, b = Client(P).auth("pin", pin=pin); check("pin works once", s == 401, s); s, b = c.op("sys.info"); check("op", s == 200 and b["data"]["host"] == "NAMU-PC", (s, b))
    # ── CSRF ──
    csrf, c.csrf = c.csrf, None; s, b = c.op("sys.info"); check("csrf missing", s == 403 and b["code"] == "csrf", (s, b)); c.csrf = "x" + csrf[1:]; s, b = c.op("sys.info"); check("csrf wrong", s == 403); c.csrf = csrf
    s, b = c.req("POST", "/api/op/sys.info", raw=b"{}", headers={"Content-Type": "text/plain"}); check("content type", s == 400, s); s, b = c.req("GET", "/api/op/sys.info"); check("GET op", s == 404, s)
    s, k = c.ws("/ws/live", origin="https://evil.example"); check("ws other origin", s == 403, s); s, k = c.ws("/ws/live", origin=None); check("ws no origin", s == 403, s)
    s, k = c.ws("/ws/live"); check("ws ok", s == 101, s); ws_send(k, '{"sub":["stats","procs"]}'); got = set()
    for _ in range(12):
        t, d = ws_recv(k); got.add(json.loads(d)["ev"]) 
        if {"stats", "procs"} <= got: break
    check("ws data", {"stats", "procs"} <= got, got)
    # ── 다른 문으로 옮긴 세션 ──
    w = Client(P + 1); w.ck = dict(c.ck); w.csrf = c.csrf; s, b = w.op("sys.info"); check("session does not move to the internet door", s == 401, s)
    # ── 위험한 일은 confirm 필요 · 보호 ──
    s, b = c.op("proc.kill", pid=12804); check("needs confirm", s == 400 and b["code"] == "confirm", b); s, b = c.op("proc.kill", pid=1040, confirm=True); check("protected process", b.get("code") == "protected", b); s, b = c.op("proc.kill", pid=12804, confirm=True); check("kill demo", s == 200 and b["data"]["killed"] == 1, b)
    s, b = c.op("svc.act", name="RpcSs", act="stop", confirm=True); check("protected service", b.get("code") == "protected", b); s, b = c.op("nope.run"); check("unknown op", b.get("code") == "no_op")
    # ── PC 앞에서만 ──
    for a in ({"openNets": ["lan"]}, {"upnp": True}, {"p2p": True}, {"roots": [{"path": "C:\\", "write": True}]}, {"confirmFar": "click"}): s, b = c.op("host.set", **a); check("local only %s" % list(a)[0], s == 403 and b["code"] == "local_only", b)
    s, b = c.op("host.module", id="terminal", on=True); check("terminal local only", b.get("code") == "local_only"); s, b = c.op("host.ticket"); check("ticket local only", b.get("code") == "local_only"); s, b = c.op("svc.install"); check("svc.install local only", b.get("code") == "local_only")
    s, b = c.op("pin.new", role="admin", trust="always", term=True, confirm=True); check("remote admin may add a device", s == 200); n = Client(P, app=True); s, b2 = n.auth("pin", pin=b["data"]["pin"], name="phone"); check("…but never with terminal", s == 200 and b2["me"]["term"] is False, b2); check("app gets tokens, no cookies", b2.get("session") and b2.get("device") and not n.ck)
    # ── 역할 ──
    for role, can, cannot in (("view", ["proc.list", "svc.list", "disk.volumes"], ["proc.kill", "svc.act", "evt.read", "user.list", "job.list", "host.set", "log.audit", "dev.list", "power.do", "file.mkdir"]), ("operate", ["evt.read", "job.list"], ["svc.type", "user.add", "fw.add", "share.add", "app.uninstall", "log.audit", "pin.new", "acc.list", "clean.run", "proc.start"])):
        v = Client(P); s, b = v.auth("pin", pin=grant(h, role=role), name=role); check(role + " login", s == 200 and b["me"]["role"] == role, b)
        for o in can: s, b = v.op(o, channel="System"); check(f"{role} can {o}", s == 200, b)
        for o in cannot: s, b = v.op(o, confirm=True, pid=8844, name="x"); check(f"{role} cannot {o}", s == 403 and b["code"] == "forbidden", (o, b))
        s, b = v.op("proc.detail", pid=6120); check(role + " command line", ("cmd" in b["data"]) == (role != "view"), b)
        s, k = v.ws("/ws/term"); check(role + " no terminal", s == 403, s)
        s, b = v.op("task.act", path="\\Backup photos", act="delete", confirm=True); check(role + " no task delete", s == 403 or role == "operate", b)
    # ── 기억한 기기 ──
    s, b = Client(P, app=True).auth("device", device="A" * 43); check("unknown device", s == 401); d = Client(P, app=True); s, b = d.auth("device", device=n.device); check("remembered device", s == 200 and b["me"]["via"] == "device", b)
    m = Client(P, app=True); s, b = m.auth("pin", pin=grant(h, trust="multi", uses=2), name="twice"); tok = b["device"]; s, b = Client(P, app=True).auth("device", device=tok); check("multi 2nd use", s == 200, b); time.sleep(9); s, b = Client(P, app=True).auth("device", device=tok); check("multi 3rd use refused", s == 401, b)
    devs = h.op("dev.list")["devices"]; ph = [x for x in devs if x["name"] == "phone"][0]; check("hash not shown", "hash" not in ph); h.op("dev.set", {"id": ph["id"], "nets": ["lan"]}); s, b = d.op("sys.info"); check("changed device is signed out", s == 401, s); s, b = Client(P, app=True).auth("device", device=n.device); check("device network limit", s == 403 and b["code"] == "net", b)
    h.op("dev.del", {"id": ph["id"]}); s, b = Client(P, app=True).auth("device", device=n.device); check("removed device", s == 401)
    # ── 연결 요청 → 허용 → PIN ──
    r = Client(P); s, b = r.auth("ask", name="<b>Kim</b>\n phone"); check("ask", s == 200, b); q = h.op("pair.list"); check("request listed", len(q) == 1 and "\n" not in q[0]["name"], q); s, x = r.auth("pin", pin="000000", id=b["id"], secret=b["secret"]); check("pin before approval", s == 400 and x["code"] == "wait", x)
    pin = h.op("pair.allow", {"id": b["id"], "role": "view", "trust": "once"})["pin"]; s, x = Client(P).auth("pin", pin=pin, id=b["id"], secret="nope"); check("pin is bound to the asker", s == 404, x); s, x = Client(P).auth("pin", pin=pin); check("request pin is not a general pin", s == 401, x); s, x = r.auth("pin", pin=pin, id=b["id"], secret=b["secret"]); check("approved", s == 200 and x["me"]["role"] == "view", x)
    r = Client(P); s, b = r.auth("ask", name="no"); h.op("pair.deny", {"id": b["id"]}); s, x = r.auth("ask", name="again"); check("denied waits", s == 401, x)
    # ── 계정 ──
    x = h.op("acc.set", {"name": "root", "password": "short"}); check("weak password", x.get("ok") is False, x); x = h.op("acc.set", {"name": "root", "password": "correct horse battery", "role": "admin"}); check("account", x.get("role") == "admin" and "hash" not in x, x)
    a = Client(P + 1); s, b = a.auth("password", account="root", password="correct horse battery"); check("password over internet door", s == 200 and b["me"]["net"] == "wan" and b["me"]["confirm"] == "secret", b)
    t = h.op("acc.totp", {"name": "root"}); import hmac, hashlib
    def totp(seed, step): d = hmac.new(base64.b32decode(seed), struct.pack(">Q", step), hashlib.sha1).digest(); o = d[-1] & 15; return "%06d" % ((struct.unpack(">I", d[o:o + 4])[0] & 0x7FFFFFFF) % 1000000)
    st = int(time.time()) // 30; h.op("acc.totp", {"name": "root", "seed": t["seed"], "code": totp(t["seed"], st)}); a = Client(P + 1); s, b = a.auth("password", account="root", password="correct horse battery"); check("asks for code", b.get("code") == "need_totp", b); code = totp(t["seed"], int(time.time()) // 30); s, b = a.auth("password", account="root", password="correct horse battery", code=code); check("with code", s == 200, b); s, b = Client(P + 1).auth("password", account="root", password="correct horse battery", code=code); check("code only once", s == 401, b)
    # ── 모두 끊기 ──
    k2 = h.op("host.kick", {}); check("kick", k2.get("ended", 0) >= 3, k2); s, b = c.op("sys.info"); check("kicked session", s == 401)
    try:
        while True:
            t, d = ws_recv(k2 and k if False else c.ws("/ws/live")[1]); break
    except Exception: pass
    a = h.op("log.audit", {"max": 500}); acts = {x["act"] for x in a["items"]}; check("audit", {"login.pin", "login.password", "proc.kill", "blocked.origin", "pair.allow", "pair.deny", "host.kick"} <= acts and a["broken"] == 0, (acts, a["broken"])); txt = json.dumps(a); check("no secrets in audit", "correct horse" not in txt and "short" not in txt and pin not in txt)

# ── 잠금: 틀릴수록 오래 ──
with Host(P + 10) as h:
    c = Client(P + 10); codes = []; 
    for i in range(5): s, b = c.auth("pin", pin="111111"); codes.append((s, b.get("code"), (b.get("extra") or {}).get("wait")))
    check("lockout", codes[0][0] == 401 and codes[2][2] >= 4 and codes[3][0] == 429 and codes[3][1] == "locked", codes); s, b = c.auth("pin", pin=grant(h)); check("right pin is refused while locked", s == 429, b); h.op("lock.clear"); s, b = c.auth("pin", pin=grant(h)); check("unlock on the pc", s == 200, b)
    n = 0
    z = Client(P + 10)
    for i in range(60):
        s, b = z.req("GET", "/api/hello"); n += s == 429
    check("rate limit before sign-in", n > 10, n)
# ── 인증 없는 접속: 고른 네트워크만, 인터넷은 절대 ──
with Host(P + 20, {"remote": True, "wan": True, "openNets": ["loop", "wan", "p2p"], "openRole": "view"}) as h:
    c = Client(P + 20); s, b = c.auth("open"); check("open on chosen network", s == 200 and b["me"]["role"] == "view" and b["me"]["via"] == "open", b); s, b = c.op("proc.kill", pid=12804, confirm=True); check("open is view only", s == 403); s, b = Client(P + 21).auth("open"); check("never from the internet", s == 401, b); st = h.op("host.state"); check("wan/p2p are dropped from the list", st["config"]["openNets"] == ["loop"], st["config"]["openNets"])
# ── 관리자라도 '명령 실행' 허락 없이는 아무 프로그램이나 못 켬 · 꺼 둔 기능은 PC 앞에서만 다시 켬 ──
with Host(P + 30, {"off": ["terminal", "clean"]}) as h:
    c = Client(P + 30); c.auth("pin", pin=grant(h))
    for o, a in (("proc.start", {"file": "x.exe"}), ("task.new", {"name": "x", "cmd": "x", "when": "logon"})): s, b = c.op(o, confirm=True, **a); check("admin without command permission: " + o, s == 403 and b["code"] == "forbidden", b)
    s, b = c.op("host.module", id="clean", on=True); check("switched-off feature stays off", s == 403 and b["code"] == "local_only", b); s, b = c.op("host.module", id="alert", on=False); check("turning off is fine", s == 200, b); s, b = c.op("host.module", id="alert", on=True); check("and only the PC turns it on", s == 403, b)
    c = Client(P + 30); c.auth("pin", pin=grant(h, term=True)); s, b = c.op("proc.start", file="x.exe", confirm=True); check("with the permission", s == 200, b)
    r = [Client(P + 30).auth("ask", name="spam")[0] for _ in range(8)]; check("request flood", r[0] == 200 and r.count(429) >= 3, r)
    # 우리 프로그램이 아니면 앱 · 명령줄 통로를 쓰지 못함
    import hashlib; pn = "RackUp." + hashlib.sha256(h.dir.lower().encode()).hexdigest()[:16]; got = b""
    try:
        with open("\\\\.\\pipe\\" + pn, "r+b", buffering=0) as f: f.write(b'{"id":1,"op":"host.ticket","args":{}}\n'); got = f.read(100)
    except OSError as e: got = b"" if e.errno in (22, 32, 13) or e.winerror else str(e).encode()
    check("other programs are refused at the pipe", got == b"", got)
# ── 처음 켰을 때: 이 PC 안에서만, 공유기 · 방화벽 · 연결 코드는 건드리지 않음 (주소를 묶는 시험용 설정 없이) ──
with Host(P + 40, env={"RACKUP_BIND": ""}) as h:
    st = h.op("host.state"); cf = st["config"]; check("everything remote is off at first", not any(cf[k] for k in ("remote", "wan", "upnp", "p2p")) and cf["openNets"] == [] and not next(m for m in st["modules"] if m["id"] == "terminal")["on"], cf)
    ns = subprocess.run(["netstat", "-ano", "-p", "TCP"], capture_output=True).stdout.decode("cp949", "replace") + subprocess.run(["netstat", "-ano", "-p", "TCPv6"], capture_output=True).stdout.decode("cp949", "replace"); li = [l.split()[1] for l in ns.splitlines() if l.split() and l.split()[-1] == str(h.p.pid) and "0.0.0.0:0" in l or l.split() and l.split()[-1] == str(h.p.pid) and "[::]:0" in l]; check("listens on this PC only", li and all(x.startswith(("127.0.0.1:", "[::1]:")) for x in li), li)
done()
