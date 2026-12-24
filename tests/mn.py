"""시험 도우미: 예시(demo) 호스트를 이 PC 안(127.0.0.1)에서만 켜고 HTTPS 로 말하기. 진짜 PC 의 프로세스 · 서비스는 건드리지 않음."""
import http.client, json, os, ssl, subprocess, tempfile, time, shutil, socket, base64, struct, sys
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
EXE = os.environ.get("MN_EXE") or os.path.join(ROOT, "core", "bin", "Debug", "net10.0", "rackup.exe" if os.name == "nt" else "rackup")
CTX = ssl.create_default_context(); CTX.check_hostname = False; CTX.verify_mode = ssl.CERT_NONE

class Host:
    def __init__(s, port=47710, cfg=None, demo=True, env=None, lang="ko"):
        s.port = port; s.dir = tempfile.mkdtemp(prefix="mn-test-"); s.lang = lang
        c = {"port": port, "wanPort": port + 1}; c.update(cfg or {})
        json.dump(c, open(os.path.join(s.dir, "config.json"), "w", encoding="utf-8"))
        e = {**os.environ, "RACKUP_DATA": s.dir, "RACKUP_BIND": "127.0.0.1", **(env or {})}; s.env = e
        s.p = subprocess.Popen([EXE, "host", "--lang", lang] + (["--demo"] if demo else []), env=e, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, creationflags=0x08000000 if os.name == "nt" else 0)
        for _ in range(100):
            try: socket.create_connection(("127.0.0.1", port), 1).close(); break
            except OSError: time.sleep(0.1)
        else: raise RuntimeError("host did not start")
    def cli(s, *a):
        r = subprocess.run([EXE, *a, "--json"], env=s.env, capture_output=True, creationflags=0x08000000 if os.name == "nt" else 0)
        t = r.stdout.decode("utf-8"); 
        try: return json.loads(t)
        except Exception: return t + r.stderr.decode("utf-8", "replace")
    def op(s, name, args=None): return s.cli("op", name, json.dumps(args or {}), "--pipe")
    def close(s):
        s.p.terminate(); s.p.wait(10); shutil.rmtree(s.dir, ignore_errors=True)
    def __enter__(s): return s
    def __exit__(s, *a): s.close()

class Client:
    def __init__(s, port, app=False, ip="127.0.0.1"): s.ip = ip; s.port = port; s.ck = {}; s.csrf = None; s.app = app; s.tok = None; s.device = None
    def req(s, m, path, body=None, headers=None, host=None, origin=True, raw=None):
        c = http.client.HTTPSConnection(s.ip, s.port, context=CTX, timeout=20); h = {"Host": host or f"{s.ip}:{s.port}"}
        if s.app: h["X-MN-App"] = "1"
        elif origin: h["Origin"] = f"https://{s.ip}:{s.port}" if origin is True else origin
        if s.tok: h["Authorization"] = "Bearer " + s.tok
        elif s.ck: h["Cookie"] = "; ".join(f"{k}={v}" for k, v in s.ck.items())
        if s.csrf and not s.tok: h["X-CSRF"] = s.csrf
        d = raw
        if body is not None: d = json.dumps(body).encode(); h["Content-Type"] = "application/json"
        h.update(headers or {}); h = {k: v for k, v in h.items() if v is not None}
        c.putrequest(m, path, skip_host=True, skip_accept_encoding=True)
        for k, v in h.items(): c.putheader(k, v)
        c.putheader("Content-Length", str(len(d or b""))); c.endheaders(); 
        if d: c.send(d)
        r = c.getresponse(); b = r.read(); s.last = r
        for k, v in r.getheaders():
            if k.lower() == "set-cookie":
                n, x = v.split(";")[0].split("=", 1)
                if x: s.ck[n] = x
                else: s.ck.pop(n, None)
        c.close()
        try: return r.status, json.loads(b)
        except Exception: return r.status, b
    def _in(s, r):
        if r[0] == 200: s.csrf = r[1]["me"]["csrf"]; s.tok = r[1].get("session"); s.device = r[1].get("device") or s.device
        return r
    def auth(s, act, **a): return s._in(s.req("POST", "/api/auth/" + act, a)) if act not in ("ask", "state", "logout", "confirm") else s.req("POST", "/api/auth/" + act, a)
    def op(s, op_, **a): return s.req("POST", "/api/op/" + op_, a)
    def ws(s, path, origin=True):
        k = socket.create_connection((s.ip, s.port), 10); k = CTX.wrap_socket(k); key = base64.b64encode(os.urandom(16)).decode()
        h = f"GET {path} HTTP/1.1\r\nHost: {s.ip}:{s.port}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: {key}\r\nSec-WebSocket-Version: 13\r\n"
        if s.tok: h += f"Authorization: Bearer {s.tok}\r\n"
        elif s.ck: h += "Cookie: " + "; ".join(f"{a}={b}" for a, b in s.ck.items()) + "\r\n"
        if origin: h += f"Origin: {origin if origin is not True else f'https://{s.ip}:{s.port}'}\r\n"
        k.sendall((h + "\r\n").encode()); r = b""
        while b"\r\n\r\n" not in r:
            d = k.recv(1)
            if not d: break
            r += d
        return int(r.split()[1]), k
def ws_send(k, data, text=True):
    b = data.encode() if isinstance(data, str) else data; m = os.urandom(4); n = len(b)
    k.sendall(bytes([0x81 if text else 0x82]) + (bytes([0x80 | n]) if n < 126 else bytes([0xFE]) + struct.pack(">H", n)) + m + bytes(x ^ m[i % 4] for i, x in enumerate(b)))
def ws_recv(k):
    def rd(n):
        o = b""
        while len(o) < n:
            d = k.recv(n - len(o))
            if not d: raise EOFError
            o += d
        return o
    h = rd(2); n = h[1] & 127
    if n == 126: n = struct.unpack(">H", rd(2))[0]
    elif n == 127: n = struct.unpack(">Q", rd(8))[0]
    return h[0] & 15, rd(n)

_ok = _bad = 0
def check(name, cond, info=""):
    global _ok, _bad
    if cond: _ok += 1
    else: _bad += 1; print("  FAIL", name, info)
def done(): print(f"{_ok} ok, {_bad} failed"); sys.exit(1 if _bad else 0)
