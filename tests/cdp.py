"""보이지 않는 Chrome(headless)을 조종하는 작은 도구 (외부 패키지 없음)."""
import base64, json, os, shutil, socket, struct, subprocess, tempfile, time, urllib.request
from mn import ws_recv
CH = next(p for p in (os.environ.get("CHROME", ""), r"C:\Program Files\Google\Chrome\Application\chrome.exe", r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", "/usr/bin/chromium", "/usr/bin/google-chrome") if p and os.path.exists(p))
class Chrome:
    def __init__(s, port=9377, attach=False):
        if attach:
            s.dir = s.p = None
            for i in range(5):   # 창이 막 뜨는 중이면 붙은 페이지가 바뀔 수 있음
                try: s._open(port); return
                except (OSError, EOFError, UnboundLocalError):
                    if i == 4: raise
                    time.sleep(2)   # 이미 떠 있는 WebView2 에 붙기
        s.dir = tempfile.mkdtemp(prefix="mn-chrome-"); s.p = subprocess.Popen([CH, "--headless=new", f"--remote-debugging-port={port}", "--remote-allow-origins=*", f"--user-data-dir={s.dir}", "--ignore-certificate-errors", "--no-first-run", "--mute-audio", "--hide-scrollbars", "--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE 127.0.0.1", "about:blank"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=0x08000000 if os.name == "nt" else 0); s._open(port)
    def _open(s, port):
        for _ in range(80):
            try: l = json.load(urllib.request.urlopen(f"http://127.0.0.1:{port}/json", timeout=2)); t = [x for x in l if x["type"] == "page"][0]; break
            except Exception: time.sleep(0.15)
        path = t["webSocketDebuggerUrl"].split(str(port), 1)[1]; k = s.k = socket.create_connection(("127.0.0.1", port), 30 if s.p else 12); k.sendall((f"GET {path} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: {base64.b64encode(os.urandom(16)).decode()}\r\nSec-WebSocket-Version: 13\r\n\r\n").encode()); r = b""
        while b"\r\n\r\n" not in r: r += k.recv(1)
        s.n = 0; s.log = []; [s.cmd(x + ".enable") for x in ("Page", "Runtime", "Log", "Network")]
    def cmd(s, m, **p):
        s.n += 1; b = json.dumps({"id": s.n, "method": m, "params": p}).encode(); mk = os.urandom(4); n = len(b); h = bytes([0x81]) + (bytes([0x80 | n]) if n < 126 else bytes([0xFE]) + struct.pack(">H", n) if n < 65536 else bytes([0xFF]) + struct.pack(">Q", n)); s.k.sendall(h + mk + bytes(x ^ mk[i % 4] for i, x in enumerate(b)))
        buf = b""
        while True:
            t, d = ws_recv(s.k); buf += d
            try: o = json.loads(buf); buf = b""
            except ValueError: continue
            if o.get("id") == s.n:
                if "error" in o: raise RuntimeError(f"{m}: {o['error']}")
                return o["result"]
            e = o.get("method"); q = o.get("params", {})
            if e == "Runtime.exceptionThrown": x = q["exceptionDetails"]; s.log.append("EXC " + (x.get("exception", {}).get("description") or x["text"])[:400])
            elif e == "Log.entryAdded" and q["entry"]["level"] in ("error", "warning"): s.log.append(q["entry"]["level"] + " " + q["entry"]["text"][:300] + " " + q["entry"].get("url", ""))
            elif e == "Runtime.consoleAPICalled" and q["type"] in ("error", "assert"): s.log.append("console " + " ".join(str(a.get("value") or a.get("description")) for a in q["args"])[:300])
    def js(s, x, wait=True):
        r = s.cmd("Runtime.evaluate", expression=x, awaitPromise=wait, returnByValue=True)
        if "exceptionDetails" in r: raise RuntimeError(r["exceptionDetails"].get("exception", {}).get("description", "js")[:500])
        return r["result"].get("value")
    def until(s, x, secs=8):
        e = time.time() + secs
        while time.time() < e:
            try:
                if s.js(x): return True
            except RuntimeError: pass
            time.sleep(0.1)
        return False
    def size(s, w, h, scale=1, mobile=False): s.cmd("Emulation.setDeviceMetricsOverride", width=w, height=h, deviceScaleFactor=scale, mobile=mobile)
    def scheme(s, dark): s.cmd("Emulation.setEmulatedMedia", features=[{"name": "prefers-color-scheme", "value": "dark" if dark else "light"}, {"name": "prefers-reduced-motion", "value": "reduce"}])
    def go(s, url): s.cmd("Page.navigate", url=url)
    def shot(s, path, full=False): open(path, "wb").write(base64.b64decode(s.cmd("Page.captureScreenshot", format="png", captureBeyondViewport=full)["data"]))
    def close(s):
        if not s.p: s.k.close(); return
        try: s.cmd("Browser.close")
        except Exception: pass
        try: s.p.wait(8)
        except Exception: s.p.terminate()
        shutil.rmtree(s.dir, ignore_errors=True)
    def __enter__(s): return s
    def __exit__(s, *a): s.close()
