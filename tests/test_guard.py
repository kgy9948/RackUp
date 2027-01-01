"""0.11.0 에서 막은 길: RackUp 자신의 설정 폴더로 돌아 들어가기 · 통째로 베끼기, 로그인 전의 큰 요청, 쿠키와 가짜 Authorization, 큰 중계 글, 쉬지 않고 답하는 상대, 잠깐 읽지 못한 기록. 임시 폴더와 127.0.0.1 만 씀."""
import http.server, threading, urllib.parse as U
from mn import *; from broker import Broker
P = 47850; Q = {"clanoti": False, "login": False, "disk": False, "health": False, "cpu": False, "mem": False, "temp": False}; q = lambda p: U.quote(p, safe=""); NT = os.name == "nt"
base = tempfile.mkdtemp(prefix="mn-guard-"); CF = 0x08000000 if NT else 0
class H:
    def __init__(s, d, cfg=None, env=None, port=P):
        s.dir = d; s.port = port; os.makedirs(d, exist_ok=True); f = os.path.join(d, "config.json")
        if not os.path.exists(f): json.dump({"port": port, "wanPort": port + 1, "alerts": Q, **(cfg or {})}, open(f, "w", encoding="utf-8"))
        s.env = {**os.environ, "RACKUP_DATA": d, "RACKUP_BIND": "127.0.0.1", **(env or {})}; s.p = subprocess.Popen([EXE, "host", "--lang", "ko"], env=s.env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=CF)
        for _ in range(150):
            r = s.op("host.ticket")
            if isinstance(r, dict) and r.get("ticket"): break
            time.sleep(.1)
        else: raise RuntimeError("no host: " + str(r))
    def op(s, name, args=None):
        r = subprocess.run([EXE, "op", name, json.dumps(args or {}), "--pipe", "--json"], env=s.env, capture_output=True, creationflags=CF).stdout.decode("utf-8")
        try: return json.loads(r)
        except Exception: return r
    def cl(s): t = s.op("host.ticket"); c = Client(t["port"]); c.auth("ticket", ticket=t["ticket"]); return c
    def __enter__(s): return s
    def __exit__(s, *a): s.p.kill(); s.p.wait(40)
def link(a, b): subprocess.run(["cmd", "/c", "mklink", "/J", a, b], capture_output=True, creationflags=CF) if NT else os.symlink(b, a)
try:
    # ── RackUp 자신의 폴더 ──
    own = os.path.join(base, "top", "data"); os.makedirs(own); link(os.path.join(base, "side"), own); os.makedirs(os.path.join(base, "out")); link(os.path.join(base, "in"), os.path.join(base, "top")); open(os.path.join(base, "note.txt"), "w").write("hi")
    with H(own, {"roots": [{"path": base, "write": True}]}) as h:
        c = h.cl(); r = c.op("file.list", path="/")[1]["data"]["items"][0]["path"]; code = lambda n, **k: (lambda s, b: "ok" if s == 200 else b.get("code"))(*c.op(n, **{"confirm": True, **k}))
        check("an ordinary file opens", code("file.text", path=r + "/note.txt") == "ok")
        for w, p in (("straight", "/top/data"), ("through a link to it", "/side"), ("through a link above it", "/in/data")):
            s, b = c.req("GET", "/api/file/down?path=" + q(r + p + "/secrets.json")); check("own secrets are not read " + w, s != 200, (s, str(b)[:60]))
            check("own settings are not listed " + w, code("file.list", path=r + p) == "path", p); check("own settings are not written " + w, code("file.save", path=r + p + "/config.json", text="{}") == "path", p)
            s, b = c.req("PUT", "/api/file/up?dir=" + q(r + p) + "&name=x.json&off=0&end=1", raw=b"{}"); check("nothing is put in " + w, s != 200, (s, b))
        check("the folder above is not copied", code("file.paste", **{"from": [r + "/top"], "to": r + "/out", "move": False}) == "path"); check("nor moved", code("file.paste", **{"from": [r + "/top"], "to": r + "/out", "move": True}) == "path"); check("nor renamed", code("file.rename", path=r + "/top", name="gone") == "path"); check("nor deleted", code("file.delete", paths=[r + "/top"], forever=True) == "path")
        check("nor through a link", code("file.paste", **{"from": [r + "/in"], "to": r + "/out", "move": False}) == "path"); check("everything is still there", os.path.exists(os.path.join(own, "config.json")) and not os.listdir(os.path.join(base, "out")))
        check("other folders still copy", code("file.mkdir", path=r, name="a") == "ok" and code("file.paste", **{"from": [r + "/a"], "to": r + "/out", "move": False}) == "ok")
        # ── 로그인 앞과 CSRF ──
        x = Client(P); s, b = x.req("POST", "/api/auth/pin", {"pin": "1" * 300000}); check("a big request before sign-in is refused", s == 400, (s, b)); s, b = x.req("POST", "/api/auth/state", raw=b"[" * 200000, headers={"Content-Type": "application/json"}); check("nesting does not hurt", s == 400, (s, b)); s, b = x.req("POST", "/api/auth/state", raw=b"[" * 9000, headers={"Content-Type": "application/json"}); check("nor a small one", s == 400, (s, b))
        cs = c.csrf; c.csrf = None; s, b = c.req("POST", "/api/op/host.state", {}, {"Authorization": "x"}); check("a made-up Authorization does not replace the CSRF value", s == 403, (s, b)); c.csrf = cs; check("still alive", code("host.state") == "ok")
    # ── 잠깐 읽지 못한 기록을 빈 것으로 덮지 않음 ──
    d = os.path.join(base, "two"); os.makedirs(d); day = {"v": 1, "days": [{"d": "2026-01-02", "t": 1767312000, "free": {"Q:": 5}, "all": {"Q:": 9}}], "acts": [], "hide": ["svc:Mine"], "keep": []}; f = os.path.join(d, "care.json"); json.dump(day, open(f, "w")); pw = os.path.join(d, "power.json"); json.dump({"entries": [{"t": 1000000, "kind": "on", "after": ""}], "spans": []}, open(pw, "w"))
    if NT:
        import ctypes; k = ctypes.WinDLL("kernel32"); k.CreateFileW.restype = ctypes.c_void_p; hs = [k.CreateFileW(z, 0x80000000, 4, None, 3, 0, None) for z in (f, pw)]   # 다른 프로그램이 읽지 못하게 잡고 있음
        with H(d) as h: [k.CloseHandle(ctypes.c_void_p(z)) for z in hs]; h.op("fix.hide", {"id": "svc:Other", "on": True}); time.sleep(1)
        check("records that could not be read are kept", json.load(open(f))["days"][0] == day["days"][0], open(f).read()[:200]); check("so is the old on/off history", json.load(open(pw))["entries"][0]["t"] == 1000000)
    with H(d) as h: h.op("fix.hide", {"id": "svc:Other", "on": True}); time.sleep(.5)
    o = json.load(open(f)); check("and are used next time", o["days"][0]["d"] == "2026-01-02" and set(o["hide"]) == {"svc:Mine", "svc:Other"}, o); open(f, "w").write('{"v":1,"days":[{"d":'); 
    with H(d) as h: h.op("fix.hide", {"id": "svc:Third", "on": True}); time.sleep(.5)
    o = json.load(open(f)); check("a half-written record comes back from the copy", o["days"][0]["d"] == "2026-01-02" and "svc:Third" in o["hide"], o)
    # ── 중계가 보내는 큰 글 ──
    br = Broker(P + 9)
    with H(os.path.join(base, "three"), {"p2p": True}, {"RACKUP_BROKER": br.url, "RACKUP_P2P_LOOPBACK": "1"}) as h:
        h.op("p2p.code", {"new": True}); [time.sleep(.1) for _ in range(100) if not br.subs]; check("waiting at the relay", br.subs); k, t = br.subs[-1]; n = len(br.subs)
        gone = False
        try:
            k.sendall(bytes([0x82, 126]) + struct.pack(">H", 6) + bytes([0x30, 0x80, 0x80, 0x80, 0x40, 0])); k.settimeout(8)   # 128 MB 짜리라고 말함
            for _ in range(200): k.sendall(bytes([0x82, 127]) + struct.pack(">Q", 65536) + bytes(65536)); time.sleep(.01)
        except OSError: gone = True
        check("a huge message from the relay ends the connection", gone); check("the host goes on", h.op("host.state").get("version"))
    br.close()
    # ── 곧바로 답하는 상대 ──
    hits = []; import ssl as S
    class Srv(http.server.BaseHTTPRequestHandler):
        protocol_version = "HTTP/1.1"
        def do_GET(s): hits.append(s.path); b = json.dumps({"app": "RackUp", "boot": 1700000000, "going": None, "n": len(hits), "name": "x"}).encode(); s.send_response(200); s.send_header("Content-Length", str(len(b))); s.end_headers(); s.wfile.write(b)
        def log_message(s, *a): pass
    OS = next((z for z in (shutil.which("openssl"), r"C:\Program Files\Git\usr\bin\openssl.exe", r"C:\Program Files\Git\mingw64\bin\openssl.exe") if z and os.path.exists(z)), None)
    if OS:
        kf, cf = os.path.join(base, "k.pem"), os.path.join(base, "c.pem"); subprocess.run([OS, "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-keyout", kf, "-out", cf, "-days", "2", "-subj", "/CN=x"], capture_output=True, env={**os.environ, "MSYS_NO_PATHCONV": "1"}, creationflags=CF)
        w = http.server.ThreadingHTTPServer(("127.0.0.1", P + 11), Srv); w.handle_error = lambda *a: None; cx = S.SSLContext(S.PROTOCOL_TLS_SERVER); cx.load_cert_chain(cf, kf); w.socket = cx.wrap_socket(w.socket, server_side=True); threading.Thread(target=w.serve_forever, daemon=True).start(); import hashlib; fp = hashlib.sha256(S.PEM_cert_to_DER_cert(open(cf).read())).hexdigest().upper()
        with H(os.path.join(base, "four")) as h: r = h.op("peer.set", {"addr": f"127.0.0.1:{P + 11}", "fp": fp, "name": "x"}); time.sleep(6); n = len(hits); check("the other PC was asked", n > 2, r); check("but not without a pause", n < 15, n)
        w.shutdown()
finally: shutil.rmtree(base, ignore_errors=True)
done()
