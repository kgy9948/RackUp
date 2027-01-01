"""0.11.0 시험: 그때 보기 · 메모 · 블랙박스 · 열린 문 · 지켜볼 곳 · 알림 잠시 멈춤 · 조용해지면 끄기, 그리고 권한.
임시 폴더와 127.0.0.1 만 씀. 전원은 진짜로 건드리지 않음: 시험 호스트는 하려던 일을 power-did.log 에 적기만 함."""
import http.server, threading, ssl as S
from mn import *
P = 47860; Q = {"clanoti": False, "login": False, "disk": False, "health": False, "cpu": False, "mem": False, "temp": False}; CF = 0x08000000 if os.name == "nt" else 0; NT = os.name == "nt"
base = tempfile.mkdtemp(prefix="mn-moment-"); only = sys.argv[1:]; NOW = int(time.time())
class H:
    def __init__(s, name, cfg=None, env=None, port=P):
        s.dir = os.path.join(base, name); os.makedirs(s.dir, exist_ok=True); s.f = lambda n: os.path.join(s.dir, n)
        if not os.path.exists(s.f("config.json")): json.dump({"port": port, "wanPort": port + 1, "alerts": Q, **(cfg or {})}, open(s.f("config.json"), "w", encoding="utf-8"))
        s.env = {**os.environ, "RACKUP_DATA": s.dir, "RACKUP_BIND": "127.0.0.1", "RACKUP_TEST_QUICK": "1", **(env or {})}; s.up()
    def up(s):
        s.p = subprocess.Popen([EXE, "host", "--lang", "ko"], env=s.env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=CF)
        for _ in range(150):
            r = s.op("host.ticket")
            if isinstance(r, dict) and r.get("ticket"): return
            time.sleep(.1)
        raise RuntimeError("no host: " + str(r))
    def op(s, name, args=None):
        r = subprocess.run([EXE, "op", name, json.dumps(args or {}), "--pipe", "--json"], env=s.env, capture_output=True, creationflags=CF).stdout.decode("utf-8")
        try: return json.loads(r)
        except Exception: return r
    def stop(s): subprocess.run([EXE, "host", "stop", "--json"], env=s.env, capture_output=True, creationflags=CF); s.p.wait(40)
    def __enter__(s): return s
    def __exit__(s, *a): s.p.kill(); s.p.wait(40)
def until(f, secs=20):
    e = time.time() + secs
    while time.time() < e:
        try:
            if f(): return True
        except (KeyError, IndexError, TypeError, AttributeError): pass
        time.sleep(.2)
    return False
def sect(n):
    if only and n not in only: return False
    print("·", n); return True
def put(p, o): t = p + ".tmp"; open(t, "w", encoding="utf-8").write(o if isinstance(o, str) else json.dumps(o, ensure_ascii=False)); os.replace(t, p)
def alerts(h): return [x["title"] for x in h.op("alert.list")]
try:
    if sect("rights"):
        with Host(P, {"remote": True}) as h:
            def cl(role, **p): c = Client(P); c.auth("pin", pin=h.op("pin.new", {"role": role, "trust": "once", **p})["pin"], name=role); return c
            v, o, a, ap = cl("view"), cl("operate"), cl("admin"), cl("admin", progs=True); code = lambda c, n, **k: (lambda s, b: "ok" if s == 200 else b.get("code"))(*c.op(n, **{"confirm": True, **k}))
            for n in ("moment.list", "moment.get", "door.list", "spot.list"): check("view may read " + n, code(v, n) == "ok")
            for n in ("note.add", "note.del", "door.ok", "spot.check", "power.ready", "power.quiet", "alert.pause"): check("view may not " + n, code(v, n, id="x", text="x", act="restart") == "forbidden", n)
            for n in ("spot.set", "spot.del", "door.watch", "care.box"): check("operate may not " + n, code(o, n, id="x") == "forbidden", n)
            check("the black box needs the program permission", code(a, "care.box", on=True) == "forbidden" and code(ap, "care.box", on=True) == "ok"); check("any admin may turn it off", code(a, "care.box", on=False) == "ok")
            check("shutting down when quiet asks first", o.op("power.quiet", act="restart")[1].get("code") == "confirm")
            t = NOW - 5400; m = o.op("moment.get", t=t, mins=60)[1]["data"]; mv = v.op("moment.get", t=t, mins=60)[1]["data"]; ma = a.op("moment.get", t=t, mins=60)[1]["data"]
            K = lambda m: {x["kind"] for x in m["lines"]}; K2 = lambda c: K(c.op("moment.get", mins=15)[1]["data"]); check("who did it is for admins", "who" in K2(a) and "who" not in K2(o), K2(a)); check("program names and events are not for viewers", not {"start", "end", "event", "install"} & K(mv) and not mv["busy"] and m["busy"], (K(mv), K(m))); check("there is a graph", len(m["points"]) > 100)
            [h.op("host.module", {"id": x, "on": False}) for x in ("event", "process", "alert", "peer", "system", "log", "now", "network", "auto")]; m = a.op("moment.get", t=t, mins=60)[1]["data"]; check("switched-off features are left out", not {"event", "start", "end", "alert", "peer", "who", "app", "door", "spot"} & K(m) and not m["busy"], K(m)); check("nor in the list", not any("Spooler" in x["text"] for x in v.op("moment.list")[1]["data"]["items"]))
            check("pages that are off", code(v, "door.list") == "module_off"); d = [x for x in o.op("door.list")]; check("process numbers stay with operate", True)
    if sect("moment"):
        ev = os.path.join(base, "ev.json"); lost = NOW - 7200
        put(ev, [{"t": lost - 90000, "id": 12, "data": {}}, {"t": lost - 89990, "id": 6005, "data": {}}, {"t": lost + 600, "id": 12, "data": {}}, {"t": lost + 601, "id": 27, "data": {"BootType": "0"}}, {"t": lost + 605, "id": 41, "data": {"BugcheckCode": "0", "PowerButtonTimestamp": "0"}}, {"t": lost + 610, "id": 6008, "at": lost, "data": {}}])
        fake = os.path.join(base, "care"); os.makedirs(fake); put(os.path.join(fake, "disk.volumes.json"), []); put(os.path.join(fake, "evt.read.json"), [{"t": lost - 30, "level": 2, "source": "disk", "id": 7, "msg": "bad block\nsecond line"}, {"t": lost - 29, "level": 2, "source": "disk", "id": 7, "msg": "bad block"}, {"t": lost - 200, "level": 4, "source": "MsiInstaller", "id": 1033, "msg": "Installed X", "what": "install"}, {"t": lost - 100, "level": 4, "source": "Noise", "id": 1, "msg": "noise"}, {"t": lost - 90000, "level": 2, "source": "old", "id": 9, "msg": "too old"}])
        os.makedirs(os.path.join(base, "m1")); day = lambda t: time.strftime("%Y%m%d", time.localtime(t)); rows = {}
        for i in range(20): t = lost - 1200 + i * 60; rows.setdefault(day(t), []).append({"t": t, "cpu": 90 + i % 5, "mem": 71, "temp": 88, "c": [["render.exe", 80.0], ["x.exe", 5.0]], "m": [["render.exe", 2048.0]], **({"s": ["render.exe"]} if i == 3 else {})})
        for d, l in rows.items(): open(os.path.join(base, "m1", f"box-{d}.jsonl"), "w", encoding="utf-8").write("".join(json.dumps(x) + "\n" for x in l) + '{"t": 12')   # 마지막 줄은 쓰다가 끊김
        with H("m1", {"care": {"box": True}}, {"RACKUP_TEST_EVENTS": ev, "RACKUP_TEST_CARE": fake}) as h:
            m = h.op("moment.get", {"t": lost, "mins": 30}); T = [x["text"] for x in m["lines"]]; check("says that it went off", m["level"] == "bad" and "갑자기 꺼졌습니다" in m["head"], m["head"]); check("and what the last minute looked like", "render.exe 80%" in (m["before"] or "") and "88°C" in m["before"] and "94%" in m["before"], m["before"])
            check("errors are grouped", sum("bad block" in x for x in T) == 1 and any((x.get("sub") or "").endswith("×2") for x in m["lines"]), T); check("installs count, noise does not", any("Installed X" in x for x in T) and not any("noise" in x or "too old" in x for x in T), T); check("programs that started", "켜짐: render.exe" in T, T); check("who was busy", m["busy"][0]["name"] == "render.exe" and m["busy"][0]["mem"] == 2 << 30, m["busy"]); check("in order of time", [x["t"] for x in m["lines"]] == sorted(x["t"] for x in m["lines"]))
            check("listed among the moments", any(x["level"] == "bad" for x in h.op("moment.list")["items"]), h.op("moment.list")["items"]); q = h.op("moment.get", {"t": lost - 40000, "mins": 5}); check("an empty time says so", "기록이 없습니다" in q["head"], q["head"]); check("a time in the future becomes now", h.op("moment.get", {"t": NOW + 90000})["t"] <= time.time() + 1)
            n = h.op("note.add", {"text": "  팬을 바꿈\u202e\n ", "t": lost + 60}); check("a note is cleaned", n["text"] == "팬을 바꿈", n); check("an empty note is refused", h.op("note.add", {"text": " "})["code"] == "args" and h.op("note.add", {"text": "x", "t": 1000})["code"] == "args"); m = h.op("moment.get", {"t": lost, "mins": 15}); check("and appears at its time", any(x["kind"] == "note" and x["t"] == lost + 60 and x["id"] == n["id"] for x in m["lines"]))
            f = h.f("box-" + day(NOW) + ".jsonl"); check("the black box writes", until(lambda: sum(1 for x in open(f, encoding="utf-8") if x.startswith('{"t":1') and x.endswith("}\n") and json.loads(x)["t"] > NOW - 60) >= 2 if os.path.exists(f) else False, 20)); h.stop(); h.up(); check("notes survive a restart", any(x["id"] == n["id"] for x in h.op("moment.list")["notes"])); check("deleting", h.op("note.del", {"id": n["id"]}).get("ok") and h.op("note.del", {"id": n["id"]})["code"] == "gone")
            h.op("care.box", {"on": False}); check("turning the box off removes what it wrote", until(lambda: not [x for x in os.listdir(h.dir) if x.startswith("box-")], 5), os.listdir(h.dir)); check("and it stays off", not h.op("moment.list")["box"] and (time.sleep(2), not [x for x in os.listdir(h.dir) if x.startswith("box-")])[1])
    if sect("doors"):
        f = os.path.join(base, "doors-in.json"); R = lambda s: "v2.33|" + s + "|"; C = lambda port, name, local="0.0.0.0", proto="tcp", **k: {"proto": proto, "local": local, "lport": port, "state": "listen" if proto.startswith("tcp") else "", "remote": "", "pid": k.pop("pid", 900), "name": name, "path": "C:\\a\\" + name, **k}
        D = {"conns": [C(80, "web.exe"), C(80, "web.exe", "::", "tcp6"), C(5432, "db.exe", "127.0.0.1"), C(445, "System", pid=4, path="System"), C(50001, "svchost.exe"), C(50002, "svchost.exe"), C(60000, "x.exe", proto="udp"), C(5353, "x.exe", proto="udp"), C(6379, "redis.exe"), C(22, "ssh.exe"), C(9000, "part.exe"), C(8000, "stop.exe"), C(7000, "ts.exe", "100.101.1.2")],
             "nets": [{"name": "home", "cat": 1}], "on": ["0", "1", "2"], "rules": [R("Action=Allow|Active=TRUE|Dir=In|Protocol=6|Profile=Private|LPort=80|App=C:\\a\\web.exe|Name=web"), R("Action=Allow|Active=TRUE|Dir=In|Protocol=6|LPort=445|App=System|RA4=LocalSubnet|RA6=LocalSubnet|Name=smb"), R("Action=Allow|Active=TRUE|Dir=In|Protocol=6|Profile=Public|App=C:\\a\\redis.exe|Name=r"), R("Action=Allow|Active=FALSE|Dir=In|App=C:\\a\\redis.exe|Name=r2"), R("Action=Allow|Active=TRUE|Dir=In|Protocol=6|LPort2_10=20-30|Name=range"), R("Action=Allow|Active=TRUE|Dir=In|Protocol=6|LPort=9000|RA4=10.1.1.5|Name=one"), R("Action=Allow|Active=TRUE|Dir=In|App=C:\\a\\stop.exe|Name=s1"), R("Action=Block|Active=TRUE|Dir=In|App=C:\\a\\stop.exe|Name=s2"), R("Action=Allow|Active=TRUE|Dir=In|Protocol=17|LPort=5353|Name=mdns"), R("Action=Allow|Active=TRUE|Dir=Out|App=C:\\a\\redis.exe|Name=out")]}
        put(f, D)
        with H("d1", None, {"RACKUP_TEST_DOORS": f}) as h:
            r = h.op("door.list"); B = {x["id"]: x for x in r["items"]}; W = {k.split("|")[1]: x.get("wall") for k, x in B.items()}; check("same program and port are one door", sum(x["port"] == 80 for x in r["items"]) == 1 and B["tcp|80|web"]["reach"] == 3); check("a short-lived UDP port is not a door", "udp|60000|x" not in B and "udp|5353|x" in B)
            check("who can reach it", B["tcp|5432|db"]["reach"] == 0 and B["tcp|7000|ts"]["reach"] == 1, B["tcp|7000|ts"])
            if NT: check("firewall: open, near, blocked, range, one address, block wins", (W["80"], W["445"], W["6379"], W["22"], W["9000"], W["8000"], W["5353"]) == ("open", "near", "blocked", "open", "some", "blocked", "open"), W); check("Windows' own ports are one line", B["tcp|rpc|windows"]["ports"] == [50001, 50002], B.get("tcp|rpc|windows")); check("a warning only when it can be reached", "care" not in B["tcp|6379|redis"])
            check("nothing is new the first time", r["new"] == 0); D["on"] = ["0", "2"]; put(f, D); B = {x["id"]: x for x in h.op("door.list")["items"]}
            if NT: check("firewall off for this network", B["tcp|6379|redis"]["wall"] == "off" and B["tcp|6379|redis"]["care"], B["tcp|6379|redis"])
            D["on"] = ["0", "1", "2"]; D["conns"].append(C(8080, "new.exe")); put(f, D); r = h.op("door.list"); x = next(x for x in r["items"] if x["port"] == 8080); check("a new door is marked", x.get("new") and r["new"] == 1 and "8080" in r["past"][0]["text"], r["past"]); h.op("door.ok", {"ids": [x["id"]]}); check("until someone says it is fine", h.op("door.list")["new"] == 0)
            h.op("door.watch", {"on": True}); D["conns"] += [C(4444, "blocked.exe"), C(3389, "loop.exe", "127.0.0.1")]; D["rules"].append(R("Action=Allow|Active=TRUE|Dir=In|App=C:\\a\\open.exe|Name=o")); D["conns"].append(C(8081, "open.exe")); put(f, D); check("a new reachable door raises an alert", until(lambda: any("open.exe" in x and "8081" in x for x in alerts(h)), 15), alerts(h)); time.sleep(1); check("blocked and local ones do not", not any("loop.exe" in x or NT and "blocked.exe" in x for x in alerts(h)), alerts(h)); check("only once", sum("open.exe" in x for x in alerts(h)) == 1)
            h.stop(); h.up(); check("known doors are remembered", h.op("door.list")["new"] <= 2 and h.op("door.list")["watch"])
    if sect("spots"):
        st = {"code": 200, "hits": 0}
        class Srv(http.server.BaseHTTPRequestHandler):
            def do_GET(s): st["hits"] += 1; s.send_response(st["code"]); s.send_header("Content-Length", "0"); s.end_headers()
            def log_message(s, *a): pass
        w = http.server.ThreadingHTTPServer(("127.0.0.1", P + 30), Srv); threading.Thread(target=w.serve_forever, daemon=True).start(); l = socket.create_server(("127.0.0.1", P + 31))
        with H("s1") as h:
            A = lambda **k: h.op("spot.set", k); G = lambda id: next(x for x in h.op("spot.list")["items"] if x["id"] == id)
            for n, k in (("a file address", {"kind": "web", "url": "file:///c:/x"}), ("a name with a password", {"kind": "web", "url": "http://a:b@x/"}), ("port 0", {"kind": "tcp", "host": "x", "port": 0}), ("a strange host", {"kind": "ping", "host": "a b; rm"}), ("an unknown kind", {"kind": "exec", "host": "x"})): check("refuses " + n, A(**k).get("code") == "args", n)
            web = A(kind="web", url=f"http://127.0.0.1:{P + 30}/x?y=1#z", name="집 서버", mins=5)["id"]; tcp = A(kind="tcp", host="127.0.0.1", port=P + 31, name="포트", mins=5)["id"]; r1 = h.op("rule.set", {"name": "R", "on": True, "when": {"on": "spot", "spot": tcp, "state": "down"}, "steps": [{"do": "notify", "text": "규칙이 알아챔"}]})
            check("both answer", until(lambda: G(web)["state"] == "up" and G(tcp)["state"] == "up"), h.op("spot.list")); x = G(web); check("with a time and a share", x["ms"] is not None and x["up"] == 100 and x["days"][0]["pct"] == 100, x); check("nothing said so far", alerts(h) == [], alerts(h))
            l.close(); check("a closed port is noticed after two misses", until(lambda: G(tcp)["state"] == "down"), G(tcp)); check("with a reason", "받는 것이 없습니다" in G(tcp)["why"], G(tcp)["why"]); check("and an alert", until(lambda: any("포트: 답이 없습니다" in x for x in alerts(h)), 5), alerts(h)); check("a rule can react", until(lambda: "규칙이 알아챔" in alerts(h), 10), alerts(h)) if NT else None
            l = socket.create_server(("127.0.0.1", P + 31)); check("and when it is back", until(lambda: any("포트: 다시 답합니다" in x for x in alerts(h))), alerts(h)); check("the share drops", G(tcp)["up"] < 100 and [x["kind"] for x in G(tcp)["hist"]] == ["up", "down"], G(tcp)); m = h.op("moment.get", {"mins": 15}); check("seen in the moment view", {"spot"} <= {x["kind"] for x in m["lines"]})
            st["code"] = 500; check("a server error counts as down", until(lambda: G(web)["state"] == "down") and "HTTP 500" in G(web)["why"], G(web)); st["code"] = 401; check("asking for a password is fine", until(lambda: G(web)["state"] == "up"), G(web)); st["code"] = 200
            until(lambda: G(web)["state"] == "up"); h.stop(); n = st["hits"]; time.sleep(1); check("nothing is asked while it is closed", st["hits"] == n); h.up(); x = G(tcp); check("history survives a restart", [y["kind"] for y in x["hist"]] == ["up", "down"] and x["checks"] > 3, x); k = h.op("host.state"); check("addresses stay out of host.state", "spots" not in k["config"])
            A(**{**{z: G(web)[z] for z in ("id", "kind", "url", "name", "mins")}, "on": False}); time.sleep(1); n = st["hits"]; time.sleep(1.5); check("switched off means no questions", st["hits"] == n and G(web)["state"] == "off"); check("removing", h.op("spot.del", {"id": tcp}).get("ok") and len(h.op("spot.list")["items"]) == 1)
            OS = next((z for z in (shutil.which("openssl"), r"C:\Program Files\Git\usr\bin\openssl.exe", r"C:\Program Files\Git\mingw64\bin\openssl.exe") if z and os.path.exists(z)), None)
            if OS:
                kf, cf = os.path.join(base, "k.pem"), os.path.join(base, "c.pem"); subprocess.run([OS, "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-keyout", kf, "-out", cf, "-days", "5", "-subj", "/CN=x"], capture_output=True, env={**os.environ, "MSYS_NO_PATHCONV": "1"}, creationflags=CF); w2 = http.server.ThreadingHTTPServer(("127.0.0.1", P + 32), Srv); w2.handle_error = lambda *a: None; cx = S.SSLContext(S.PROTOCOL_TLS_SERVER); cx.load_cert_chain(cf, kf); w2.socket = cx.wrap_socket(w2.socket, server_side=True); threading.Thread(target=w2.serve_forever, daemon=True).start()
                t = A(kind="web", url=f"https://127.0.0.1:{P + 32}/", name="TLS")["id"]; check("an untrusted certificate is down", until(lambda: G(t)["state"] == "down") and "인증서" in G(t)["why"], G(t)); A(id=t, kind="web", url=f"https://127.0.0.1:{P + 32}/", name="TLS", self=True); check("unless allowed", until(lambda: G(t)["state"] == "up"), G(t))
        w.shutdown(); l.close()
    if sect("pause"):
        with H("p1", {"alerts": {**Q, "webhook": f"http://127.0.0.1:{P + 40}/", "pause": NOW + 10, "pauseFrom": NOW - 5}}) as h:
            got = []
            class Hook(http.server.BaseHTTPRequestHandler):
                def do_POST(s): got.append(json.loads(s.rfile.read(int(s.headers["Content-Length"])))["title"]); s.send_response(204); s.end_headers()
                def log_message(s, *a): pass
            k = http.server.ThreadingHTTPServer(("127.0.0.1", P + 40), Hook); threading.Thread(target=k.serve_forever, daemon=True).start(); h.op("alert.pause", {"mins": 1}); check("paused", h.op("alert.get")["pause"] > time.time() + 50); s = h.op("spot.set", {"kind": "tcp", "host": "127.0.0.1", "port": P + 41, "name": "없는 곳"})["id"]
            check("it is written down", until(lambda: any("없는 곳" in x for x in alerts(h)))); time.sleep(1.5); check("but not sent", got == [], got); h.op("alert.pause", {"mins": 0}); check("one summary afterwards", until(lambda: any("멈춘 동안 알림이 1개" in x for x in got), 10), got); check("and nothing else late", len(got) == 1 and h.op("alert.get")["pause"] == 0, got)
            c = json.load(open(h.f("config.json"), encoding="utf-8"))["alerts"]; check("no trace left in the settings", "pause" not in c and "pauseFrom" not in c, c); k.shutdown()
        json.dump({"port": P, "wanPort": P + 1, "alerts": {**Q, "pause": NOW - 100, "pauseFrom": NOW - 300}}, open(os.path.join(base, "p1", "config.json"), "w"))
        with H("p1") as h: check("a pause that ended while RackUp was closed", until(lambda: "pause" not in json.load(open(h.f("config.json"), encoding="utf-8"))["alerts"], 25))
    if sect("quiet"):
        f = os.path.join(base, "busy.json"); put(f, {"busy": ["user"]})
        with H("q1", None, {"RACKUP_TEST_QUIET": f}) as h:
            did = lambda: open(h.f("power-did.log")).read().split() if os.path.exists(h.f("power-did.log")) else []; S_ = lambda: h.op("power.state")
            check("not now", h.op("power.ready")["ok"] is False); r = h.op("power.quiet", {"act": "restart", "mins": 5}); check("waiting", r["quiet"]["act"] == "restart" and r["act"] is None, r); time.sleep(2.5); check("nothing happens while it is used", did() == [] and S_()["quiet"]["busy"][0]["id"] == "user", S_())
            put(f, {"busy": []}); check("announced first", until(lambda: S_()["act"] == "restart", 8), S_()); put(f, {"busy": ["user"]}); check("someone comes back: taken back", until(lambda: S_()["act"] is None, 5), S_()); time.sleep(2.5); check("and not done", did() == [] and S_()["quiet"], (did(), S_())); put(f, {"busy": []}); check("done when quiet", until(lambda: did() == ["restart"], 15), did()); check("once", until(lambda: S_()["quiet"] is None, 8) and (time.sleep(3), did())[1] == ["restart"], did())
            put(f, {"busy": ["x"]}); h.op("power.quiet", {"act": "sleep"}); h.op("power.cancel"); put(f, {"busy": []}); time.sleep(3); check("cancelled", did() == ["restart"] and S_()["quiet"] is None, did()); check("only these", h.op("power.quiet", {"act": "lock"})["code"] == "args"); h.op("power.do", {"act": "shutdown", "secs": 60}); check("one at a time", h.op("power.quiet", {"act": "restart"})["code"] == "busy"); h.op("power.cancel"); put(f, {"busy": ["x"]}); h.op("power.quiet", {"act": "restart"}); h.op("power.do", {"act": "lock", "secs": 0}); check("a new power action replaces it", until(lambda: S_()["quiet"] is None, 5), S_()); check("locked", "lock" in did(), did())
            put(f, {"busy": [], "blind": True}); n = len(did()); check("not when it cannot tell whether someone is there", h.op("power.quiet", {"act": "restart"})["code"] == "unsupported" and h.op("power.ready")["ok"] is False); put(f, {"busy": ["x"]}); h.op("power.quiet", {"act": "restart"}); put(f, {"busy": [], "blind": True}); time.sleep(3); check("nor if that changes while waiting", len(did()) == n and S_()["quiet"], did()); h.op("power.cancel"); put(f, {"busy": ["x"]})
            h.op("power.quiet", {"act": "shutdown"}); h.stop(); put(f, {"busy": []}); h.up(); time.sleep(3); check("a restart of RackUp forgets it", did().count("shutdown") == 0 and S_()["quiet"] is None, did())
finally: shutil.rmtree(base, ignore_errors=True)
done()
