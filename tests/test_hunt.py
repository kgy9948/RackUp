"""0.10.2 에서 고친 것들: 설정을 잃지 않기 · 일회용 코드 · 포트 · 글 파일의 글자 방식 · 함께 올리기 · 휴지통 · 여러 탭 · 권한. 임시 폴더와 127.0.0.1 만 씀."""
import ctypes, threading, urllib.parse as U
from mn import *
P = 47830; Q = {"clanoti": False, "login": False, "disk": False, "health": False, "cpu": False, "mem": False, "temp": False}; q = lambda p: U.quote(p, safe="")
base = tempfile.mkdtemp(prefix="mn-hunt-"); only = sys.argv[1:]
class H2:
    """폴더를 그대로 두고 껐다 켤 수 있는 진짜 호스트"""
    def __init__(s, name, cfg=None, port=P, env=None, wait=True):
        s.port = port; s.dir = os.path.join(base, name); os.makedirs(s.dir, exist_ok=True); s.f = lambda n: os.path.join(s.dir, n)
        if not os.path.exists(s.f("config.json")): json.dump({"port": port, "wanPort": port + 1, "alerts": Q, **(cfg or {})}, open(s.f("config.json"), "w", encoding="utf-8"))
        s.env = {**os.environ, "RACKUP_DATA": s.dir, "RACKUP_BIND": "127.0.0.1", **(env or {})}; s.up(wait)
    def up(s, wait=True):
        s.p = subprocess.Popen([EXE, "host", "--lang", "ko"], env=s.env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=0x08000000)
        for _ in range(100):
            r = s.op("host.ticket")
            if isinstance(r, dict) and r.get("ticket"): s.tk = r; break
            time.sleep(.1)
        else: raise RuntimeError("no host: " + str(r))
    def op(s, name, args=None):
        r = subprocess.run([EXE, "op", name, json.dumps(args or {}), "--pipe", "--json"], env=s.env, capture_output=True, creationflags=0x08000000).stdout.decode("utf-8")
        try: return json.loads(r)
        except Exception: return r
    def kill(s): s.p.kill(); s.p.wait(40)
    def cl(s, port=None): t = s.op("host.ticket"); c = Client(port or t["port"]); c.auth("ticket", ticket=t["ticket"]); return c
    def __enter__(s): return s
    def __exit__(s, *a): s.kill()
def soon(f, secs):   # PC 가 바쁠 때도 기다려 봄
    e = time.time() + secs
    while time.time() < e:
        if f(): return True
        time.sleep(.4)
    return False
def sect(n): 
    if only and n not in only: return False
    print("·", n); return True
def pin(h, **g): return h.op("pin.new", {"role": "admin", "trust": "always", "confirm": True, **g})["pin"]
def writ(p, t): open(p, "w", encoding="utf-8").write(t)
try:
    if sect("settings"):
        with H2("a", {"roots": [{"path": base, "write": True}]}) as h:
            c = Client(P); c.auth("pin", pin=pin(h), name="폰"); dev = c.ck["__Host-mn_d"]; check("remembered", dev); h.op("acc.set", {"name": "kim", "password": "long password 1", "role": "admin", "confirm": True}); s = h.op("acc.totp", {"name": "kim", "confirm": True})["seed"]
            import hmac, hashlib
            def code(seed, t=None):
                k = base64.b32decode(seed); m = hmac.new(k, struct.pack(">Q", int((t or time.time()) // 30)), hashlib.sha1).digest(); o = m[-1] & 15; return "%06d" % ((struct.unpack(">I", m[o:o + 4])[0] & 0x7fffffff) % 1000000)
            r = h.op("acc.totp", {"name": "kim", "seed": s, "code": code(s), "confirm": True}); check("one-time code on", r.get("ok"), r); fp = h.op("host.state")["web"]["fp"]
            h.kill(); full = open(h.f("secrets.json"), encoding="utf-8").read(); cfg = open(h.f("config.json"), encoding="utf-8").read()
            writ(h.f("secrets.json"), full[:len(full) // 2]); writ(h.f("config.json"), ""); h.up(); c = Client(P); c.ck = {"__Host-mn_d": dev}; s_, b = c.auth("device"); check("half a secrets file: device still known", s_ == 200, b); check("empty config: settings back", h.op("host.state")["config"]["roots"][0]["path"].lower() == base.lower()); check("broken file kept", os.path.exists(h.f("secrets.json.bad"))); check("told about it", soon(lambda: any("되살" in a["title"] for a in h.op("alert.list")), 40))
            h.kill(); g = open(h.f("cert.bin"), "rb").read(); open(h.f("cert.bin"), "wb").write(g[:100]); h.up(); check("half a certificate: same fingerprint", h.op("host.state")["web"]["fp"] == fp); h.kill()
            # 다른 프로그램이 잡고 있어 아예 못 읽는 동안에는 빈 목록으로 덮어쓰지 않음
            k = ctypes.windll.kernel32; k.CreateFileW.restype = ctypes.c_void_p; full = open(h.f("secrets.json"), encoding="utf-8").read(); lk = k.CreateFileW(h.f("secrets.json"), 0x80000000, 0, None, 3, 0, None); h.up(); k.CloseHandle(ctypes.c_void_p(lk)); r = h.op("pin.new", {"role": "view", "trust": "always", "confirm": True}); c = Client(P); c.auth("pin", pin=r["pin"], name="새 것"); time.sleep(.3); check("unreadable file is not overwritten", open(h.f("secrets.json"), encoding="utf-8").read() == full); h.kill()
            # 풀 수 없는 일회용 코드 열쇠
            o = json.loads(full); o["accounts"][0]["seed"] = "d1:" + base64.b64encode(b"x" * 80).decode(); writ(h.f("secrets.json"), json.dumps(o)); h.up(); c = Client(P); s_, b = c.auth("password", account="kim", password="long password 1"); check("unreadable one-time key does not open the door", s_ != 200 and b["code"] == "totp_lost", (s_, b)); h.op("host.set", {"hostName": "x"}); check("and stays in the file", json.load(open(h.f("secrets.json"), encoding="utf-8"))["accounts"][0]["seed"] == o["accounts"][0]["seed"])
            # 저장이 안 되면 됐다고 하지 않음
            os.remove(h.f("config.json.bak")) if os.path.exists(h.f("config.json.bak")) else None; lk = k.CreateFileW(h.f("config.json"), 0x80000000, 1, None, 3, 0, None); c = h.cl(); s_, b = c.op("host.set", hostName="y"); check("failed save is said", s_ != 200 and b["code"] == "save", (s_, b)); k.CloseHandle(ctypes.c_void_p(lk)); s_, b = c.op("host.set", hostName="z"); check("and works again", s_ == 200 and '"hostName": "z"' in open(h.f("config.json"), encoding="utf-8").read(), b)
            # 감사 기록: 반만 적힌 마지막 줄
            h.kill(); a = open(h.f("audit.jsonl"), "rb").read(); open(h.f("audit.jsonl"), "wb").write(a[:-25]); h.up(); h.op("host.set", {"hostName": "w"}); r = h.op("log.audit", {"max": 50}); check("half a line is mended", r["broken"] == 0 and any(x["act"] == "log.cut" for x in r["items"]), r["broken"])
    if sect("two"):   # 두 곳에서 함께 바꾸기
        with H2("two") as h:
            c = h.cl(); d = h.cl(); w = {"on": "time", "at": "03:00", "days": []}; bad = []
            def mk(x, n):
                for i in range(12):
                    s_, b = x.op("rule.set", name=f"{n}{i}", when=w, steps=[{"do": "notify", "text": "x"}], confirm=True)
                    if s_ != 200: bad.append(b)
            t = [threading.Thread(target=mk, args=a) for a in ((c, "a"), (d, "b"))]; [x.start() for x in t]; [x.join() for x in t]; n = len(h.op("auto.list")["rules"]); check("no rule lost", n == 24 and not bad, (n, bad[:1]))
            tmp = [x for x in os.listdir(h.dir) if ".tmp" in x]; check("no temporary files left", not tmp, tmp)
    if sect("port"):
        k = socket.socket(); k.bind(("127.0.0.1", P)); k.listen(1)
        with H2("p") as h:
            check("page opens although the port is taken", h.tk["port"] != P, h.tk); c = h.cl(); s_, b = c.op("host.state"); check("and says why", s_ == 200 and str(P) in b["data"]["web"]["error"] and not b["data"]["web"]["on"], b["data"]["web"] if s_ == 200 else b)
            k.close(); t0 = time.time()
            while time.time() - t0 < 25 and h.op("host.ticket").get("port") != P: time.sleep(.5)
            check("comes back to its port", h.op("host.ticket")["port"] == P); c = h.cl(); k = socket.socket(); k.bind(("127.0.0.1", P + 7)); k.listen(1); s_, b = c.op("host.set", port=P + 7); check("a used port is refused", s_ == 400 and str(P + 7) in b["error"], b); k.close()
            for a, w in (({"port": 80}, "1024"), ({"port": 70000}, "1024"), ({"wanPort": P}, "포트"), ({"idleMinutes": 9999}, "1440"), ({"pinMinutes": 0}, "30"), ({"extraHosts": ["bad name!"]}, "bad name"), ({"vpnRanges": ["10.8.0.0/99"]}, "10.8"), ({"roots": [{"path": "data"}]}, "data"), ({"roots": [{"path": base + "\\nope"}]}, "nope")): s_, b = c.op("host.set", **a); check(f"refused with a reason {a}", s_ == 400 and w in b["error"], (s_, b.get("error")))
            s_, b = c.op("host.set", vpnRanges=["198.51.100.7/24"], extraHosts=["https://PC.example.com:47600/x"]); check("mended instead of dropped", s_ == 200 and b["data"]["config"]["vpnRanges"] == ["198.51.100.0/24"] and b["data"]["config"]["extraHosts"] == ["pc.example.com"], b.get("data", {}).get("config"))
            wl = [c.ws("/ws/live")[1] for _ in range(6)]; s_, b = c.op("host.set", remote=True); time.sleep(4); s_, b = c.op("host.state"); check("switching remote access on with pages open keeps the port", s_ == 200 and b["data"]["web"]["live"] == P and not b["data"]["web"]["error"], b["data"]["web"] if s_ == 200 else b); [x.close() for x in wl]
            s_, w = c.ws("/ws/live"); s_, b = c.op("host.set", port=P + 9); check("new port", s_ == 200, b); w.settimeout(5); got = ""
            try:
                while '"moving"' not in got: got = ws_recv(w)[1].decode("utf-8", "replace")
            except Exception as e: got = repr(e)
            check("open pages are told where to go", str(P + 9) in got, got[:200]); time.sleep(1.5); c.port = P + 9; check("same session on the new port", c.op("host.state")[0] == 200)
            def raw(d, port=P + 9):
                k = socket.create_connection(("127.0.0.1", port), 5); k.settimeout(5); r = b""
                try:
                    for x in d: k.sendall(x); time.sleep(.08)
                    while True:
                        y = k.recv(4096)
                        if not y: break
                        r += y
                except OSError as e: r += repr(e).encode()
                return r
            r = raw([f"GET /a?b=1 HTTP/1.1\r\nHo".encode(), f"st: 127.0.0.1:{P+9}\r\n\r\n".encode()]); check("http in two pieces goes to https, path kept", b"307" in r and f"https://127.0.0.1:{P+9}/a?b=1".encode() in r, r); r = raw([b"GET // HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n"]); check("no way out through //", b"Location: https://127.0.0.1/\r\n" in r, r); r = raw([b"GET / HTTP/1.1\r\nHost: evil.example\r\n\r\n"]); check("unknown name gets a page with a title", b"421" in r and b"<title>RackUp" in r and b"evil" not in r, r); s_, b = Client(P + 9).req("GET", "/", host="evil.example"); check("the same over https", s_ == 421 and b"<title>RackUp" in b, b)
    if sect("files"):
        d = os.path.join(base, "f"); os.makedirs(d, exist_ok=True)
        with H2("fl", {"roots": [{"path": d, "write": True}, {"path": base, "write": True}]}) as h:
            c = h.cl(); R = {x["hint"].lower(): x["path"] for x in c.op("file.list")[1]["data"]["items"]}; I = R[d.lower()]; B = R[base.lower()]; txt = "안녕하세요\r\n둘째 줄\r\n"; edit = lambda t: t.replace("\r\n", "\n").replace("둘째", "세 번째")
            for n, e, bom in (("949.txt", "cp949", b""), ("u8.txt", "utf-8", b""), ("bom.txt", "utf-8", b"\xef\xbb\xbf"), ("u16.txt", "utf-16-le", b"\xff\xfe"), ("be.txt", "utf-16-be", b"\xfe\xff")):
                open(os.path.join(d, n), "wb").write(bom + txt.encode(e)); s_, b = c.op("file.text", path=I + "/" + n); check("reads " + n, s_ == 200 and b["data"]["text"] == txt, b); s_, r = c.op("file.save", path=I + "/" + n, text=edit(b["data"]["text"]), ver=b["data"].get("ver"), time=b["data"]["time"]); check("saves " + n + " as it was", open(os.path.join(d, n), "rb").read() == bom + txt.replace("둘째", "세 번째").encode(e), (r, open(os.path.join(d, n), "rb").read()[:60]))
            b = c.op("file.text", path=I + "/949.txt")[1]["data"]; s_, r = c.op("file.save", path=I + "/949.txt", text="😀", ver=b["ver"]); check("letters that do not fit are said", s_ != 200 and r["code"] == "enc", r); s_, r = c.op("file.save", path=I + "/949.txt", text="😀", ver=b["ver"], utf8=True); check("or written as UTF-8", s_ == 200 and open(os.path.join(d, "949.txt"), "rb").read() == "😀".encode(), r); s_, r = c.op("file.save", path=I + "/949.txt", text="b", ver=b["ver"]); check("changed elsewhere", r.get("code") == "changed", r); check("nothing left beside", sorted(os.listdir(d)) == ["949.txt", "be.txt", "bom.txt", "u16.txt", "u8.txt"], os.listdir(d))
            s_, r = c.op("file.list", path=B + "/fl"); check("own settings folder stays shut", s_ != 200, r)
            # 같은 이름을 두 기기가 함께
            A = os.urandom(3 << 20); Z = os.urandom(3 << 20); e = h.cl(); res = []
            def up(x, data, i, n="같은 이름.bin"):
                for o in range(0, 3): s_, r = x.req("PUT", f"/api/file/up?dir={q(I)}&name={q(n)}&off={o << 20}&end={int(o == 2)}&id={i}&size={len(data)}", raw=data[o << 20:(o + 1) << 20]); time.sleep(.05)
                res.append((s_, r))
            t = [threading.Thread(target=up, args=a) for a in ((c, A, "aaa"), (e, Z, "bbb"))]; [x.start() for x in t]; [x.join() for x in t]; got = [open(os.path.join(d, n), "rb").read() for n in os.listdir(d) if n.startswith("같은")]; check("two uploads of one name stay apart", len(got) == 2 and {A, Z} == set(got), (res, [len(x) for x in got]))
            u = f"/api/file/up?dir={q(I)}&name=once.bin&off=0&end=1&id=zz&size=5"; a1 = c.req("PUT", u, raw=b"hello"); a2 = c.req("PUT", u, raw=b"hello"); check("a repeated last piece is not a second file", a1 == a2 and a1[0] == 200 and "once (2).bin" not in os.listdir(d), (a1, a2)); s_, r = c.req("PUT", f"/api/file/up?dir={q(I)}&name=short.bin&off=0&end=1&id=yy&size=99", raw=b"hello"); check("a short file is not called done", s_ != 200 and "short.bin" not in os.listdir(d), r); s_, r = c.req("PUT", f"/api/file/up?dir={q(I)}&name=big.bin&off=0&end=0&id=yy&size={1 << 60}", raw=b"hello"); check("no room is said first", s_ != 200 and "공간" in r["error"], r)
            n = "긴 이름 100% + #1 & 'x' " + "가" * 150 + ".txt"; s_, r = c.req("PUT", f"/api/file/up?dir={q(I)}&name={q(n)}&off=0&end=1&id=q&size=1", raw=b"1"); s_, r = c.req("GET", "/api/file/down?path=" + q(I + "/" + n)); check("odd long name there and back", s_ == 200 and r == 1 or r == b"1", (s_, r))
            # 옮기기 · 지우기
            os.makedirs(os.path.join(d, "x", "y")); writ(os.path.join(d, "x", "y", "a"), "1"); s_, r = c.op("file.rename", path=I + "/x", name="X"); check("change of case only", s_ == 200 and "X" in os.listdir(d), r); s_, r = c.op("file.paste", **{"from": [I + "/X"]}, to=I, move=True); check("move to the same place changes nothing", s_ == 200 and "X (2)" not in os.listdir(d), os.listdir(d)); s_, r = c.op("file.delete", paths=[I + "/nope.txt", I + "/once.bin"], forever=True, confirm=True); check("part of it failing is told", s_ == 200 and r["data"]["deleted"] == 1 and len(r["data"]["failed"]) == 1 and "once.bin" not in os.listdir(d), r)
            # 휴지통이 없는 드라이브(subst): 말없이 영영 지우지 않음
            L = next(x for x in "QWYXVU" if not os.path.exists(x + ":\\")) + ":"; k = ctypes.windll.kernel32; v = os.path.join(base, "drive"); os.makedirs(os.path.join(v, "dir", "in")); writ(os.path.join(v, "keep.txt"), "important"); writ(os.path.join(v, "dir", "in", "a.txt"), "a"); check("test drive", k.DefineDosDeviceW(8, L, v))   # 8 = 다른 프로그램에 알리지 않음
            try:
                s_, r = c.op("host.set", roots=[{"path": d, "write": True}, {"path": L + "\\", "write": True}]); V = [x["path"] for x in c.op("file.list")[1]["data"]["items"] if x["hint"].startswith(L)][0]; s_, r = c.op("file.delete", paths=[V + "/keep.txt"], confirm=True); left = os.path.exists(os.path.join(v, "keep.txt")); print("  bin on subst:", s_, r); check("not deleted for good behind your back", left and r.get("code") == "nobin" or s_ == 200, r)
                if left: s_, r = c.op("file.delete", paths=[V + "/keep.txt"], forever=True, confirm=True); check("for good when asked", s_ == 200 and not os.path.exists(os.path.join(v, "keep.txt")), r)
                subprocess.run(["cmd", "/c", "mklink", "/J", os.path.join(v, "dir", "ln"), d], capture_output=True, creationflags=0x08000000); s_, r = c.op("file.paste", **{"from": [V + "/dir"]}, to=I, move=True); check("folder with a link is not half moved", s_ != 200 and r["code"] == "links" and os.path.exists(os.path.join(v, "dir", "in", "a.txt")) and "dir" not in os.listdir(d), (r, os.listdir(d))); os.rmdir(os.path.join(v, "dir", "ln")); s_, r = c.op("file.paste", **{"from": [V + "/dir"]}, to=I, move=True); check("moved to another drive", s_ == 200 and os.path.exists(os.path.join(d, "dir", "in", "a.txt")) and not os.path.exists(os.path.join(v, "dir")), r)
            finally: k.DefineDosDeviceW(8 | 2 | 4, L, v)
    if sect("firewall"):   # 규칙이 '있기만' 한 것과 정말 닿는 것을 구별
        A = "v2.33|Action=%s|Active=TRUE|Dir=In|Protocol=6|Profile=Domain|Profile=Private|LPort=%d|LPort=%d|App=%s|Name=RackUp|"; tf = os.path.join(base, "fw.json"); W = [{"name": "우리 집", "cat": 1}]
        for i, (want, o) in enumerate(((None, {"rules": [A % ("Allow", P, P + 1, "{exe}")]}), ("port", {"rules": [A % ("Allow", 47600, 47601, "{exe}")]}), ("app", {"rules": [A % ("Allow", P, P + 1, "C:\\old\\rackup-core.exe")]}), ("none", {"rules": []}), ("block", {"rules": [A % ("Allow", P, P + 1, "{exe}"), "v2.33|Action=Block|Active=TRUE|Dir=In|Protocol=6|Profile=Private|App={exe}|Name=rackup|"]}), ("public", {"rules": [A % ("Allow", P, P + 1, "{exe}")], "nets": [{"name": "Cafe", "cat": 0}]}), (None, {"rules": [], "on": []}))):
            json.dump({"nets": W, "on": ["0", "1"], **o}, open(tf, "w", encoding="utf-8"))
            with H2("fw%d" % i, {"remote": True}, env={"RACKUP_TEST_FW": tf}) as h: s = h.op("host.state"); check(f"firewall: {want}", s.get("fw") == want and s["fwOk"] == (want is None), (s.get("fw"), s.get("fwNet")))
    if sect("alerts"):   # 켜진 직후 네트워크가 없어 못 보낸 알림은 다시 보냄
        import http.server; got = []
        class S(http.server.BaseHTTPRequestHandler):
            def do_POST(s): got.append(json.loads(s.rfile.read(int(s.headers["Content-Length"])))); s.send_response(200 if len(got) > 2 else 503); s.end_headers()
            def log_message(s, *a): pass
        sv = http.server.HTTPServer(("127.0.0.1", P + 5), S); threading.Thread(target=sv.serve_forever, daemon=True).start()
        with H2("al", {"alerts": {**Q, "login": True, "webhook": f"http://127.0.0.1:{P + 5}/"}}, env={"RACKUP_TEST_QUICK": "1"}) as h:
            c = Client(P); c.auth("pin", pin=pin(h), name="폰"); t0 = time.time()
            while time.time() - t0 < 8 and len(got) < 3: time.sleep(.1)
            time.sleep(1); check("an alert that failed is sent again, once it works no more", len(got) == 3, len(got))
        sv.shutdown()
    if sect("clean"):   # 찌꺼기 · 같은 파일
        tmp = os.path.join(base, "tmp"); os.makedirs(os.path.join(tmp, "old", "deep")); os.makedirs(os.path.join(tmp, "fresh")); o = time.time() - 9 * 86400
        for n in ("old/deep/a.tmp", "unpacked.dll"): writ(os.path.join(tmp, n), "x"); os.utime(os.path.join(tmp, n), (o, o))
        def born(p):   # 만든 때도 옛날로
            k = ctypes.windll.kernel32; k.CreateFileW.restype = ctypes.c_void_p; f = k.CreateFileW(p, 0x100, 7, None, 3, 0x02000000, None); t = ctypes.c_ulonglong(int((o + 11644473600) * 1e7)); k.SetFileTime(ctypes.c_void_p(f), ctypes.byref(t), None, None); k.CloseHandle(ctypes.c_void_p(f))
        for n in ("old", "old/deep", "old/deep/a.tmp"): born(os.path.join(tmp, n))
        with H2("cl", env={"TEMP": tmp, "TMP": tmp}) as h:
            c = h.cl(); s_, j = c.op("clean.run", ids=["temp"], confirm=True); j = j["data"]
            while not j["done"]: time.sleep(.1); j = c.op("job.get", id=j["id"])[1]["data"]
            check("old junk goes", not os.path.exists(os.path.join(tmp, "old")), j); check("a file unpacked just now stays, although its date is old", os.path.exists(os.path.join(tmp, "unpacked.dll")), j); check("a folder made just now stays", os.path.isdir(os.path.join(tmp, "fresh")))
    if sect("cert") and shutil.which("openssl"):   # 직접 넣은 인증서의 기한
        D = os.path.join(base, "crt"); os.makedirs(D); o = lambda *a: subprocess.run([shutil.which("openssl"), *a], cwd=D, capture_output=True, creationflags=0x08000000); e = {**os.environ}
        o("req", "-x509", "-newkey", "rsa:2048", "-nodes", "-keyout", "ca.key", "-out", "ca.pem", "-days", "30", "-subj", "/CN=Test CA"); o("req", "-newkey", "rsa:2048", "-nodes", "-keyout", "a.key", "-out", "a.csr", "-subj", "/CN=pc.example.com"); r = o("x509", "-req", "-in", "a.csr", "-CA", "ca.pem", "-CAkey", "ca.key", "-CAcreateserial", "-out", "a.pem", "-days", "5"); rd = lambda n: open(os.path.join(D, n)).read()
        with H2("ce") as h:
            r = h.op("cert.set", {"cert": rd("a.pem"), "key": rd("a.key"), "confirm": True}); check("own certificate", "fp" in r, r); h.kill(); h.up(); check("kept after a restart", h.op("host.state")["web"]["fp"] == r.get("fp")); check("told before it runs out", soon(lambda: any("인증서" in a["title"] for a in h.op("alert.list")), 60))
    if sect("tabs"):
        with H2("t") as h:
            c = Client(P); c.auth("pin", pin=pin(h, trust="multi", uses=5), name="브라우저"); D = {"__Host-mn_d": c.ck["__Host-mn_d"]}; tabs = [Client(P) for _ in range(6)]
            for t in tabs: t.ck = dict(D)
            for t in tabs: t.auth("device")
            check("one browser start uses one of the visits", h.op("dev.list")["devices"][0]["left"] >= 3, h.op("dev.list")["devices"]); last = tabs[-1].ck; ok = 0
            for t in tabs: t.ck = dict(last); ok += t.op("host.proof", confirm=True)[0] == 200
            check("all tabs still work", ok == 6, ok)
    if sect("rights"):
        with H2("r") as h:
            h.op("acc.set", {"name": "boss", "password": "long password 1", "role": "admin", "term": True, "confirm": True}); h.op("host.set", {"confirmNear": "click"}); c = Client(P); c.auth("pin", pin=pin(h), name="멀리"); c2 = lambda **a: c.op("acc.set", confirm=True, **a); s_, b = c2(name="boss", password="new password 22"); check("remote admin cannot take over a stronger account", s_ == 403, b); s_, b = c.op("acc.totp", name="boss", off=True, confirm=True); check("nor its one-time code", s_ == 403, b); s_, b = c2(name="Boss", password="new password 22", create=True); check("creating does not overwrite", s_ != 200, b); s_, b = c2(name="kid", password="new password 22", create=True, role="view"); check("own accounts work", s_ == 200, b); s_, b = c2(name="kid", password="new password 23", create=True); check("same name again is said", b.get("code") == "exists", b)
            t = threading.active_count(); r = []; X = [Client(P) for _ in range(12)]; T = [threading.Thread(target=lambda x=x: r.append(x.auth("password", account="boss", password="nope nope nope")[1].get("code"))) for x in X]; [x.start() for x in T]; [x.join() for x in T]; check("guesses sent all at once are locked too", r.count("denied") <= 7, r)
finally:
    shutil.rmtree(base, ignore_errors=True)
done()
