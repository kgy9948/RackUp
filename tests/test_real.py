"""진짜 호스트(예시 아님)로 하는 시험. 임시 폴더 · 직접 켠 가짜 프로세스 · 이 PC 안의 중계만 씀.
경로 탈출 · 올리기/받기 · 터미널 · 프로세스 다루기 · 연결 코드(P2P)."""
import tempfile, urllib.parse as U
from mn import *; from broker import Broker
P = 47780; QUIET = {"clanoti": False, "login": False, "disk": False, "health": False, "cpu": False, "mem": False, "temp": False}
base = tempfile.mkdtemp(prefix="mn-files-"); inn = os.path.join(base, "in"); ro = os.path.join(base, "ro"); sec = os.path.join(base, "secret")
for d in (inn, ro, sec, inn + "2", os.path.join(inn, "sub")): os.makedirs(d)
open(os.path.join(sec, "s.txt"), "w").write("TOPSECRET"); open(inn + "2/s.txt", "w").write("TOPSECRET"); open(os.path.join(inn, "a.txt"), "w").write("hello"); open(os.path.join(ro, "r.txt"), "w").write("read"); open(os.path.join(inn, "big.bin"), "wb").write(os.urandom(3 << 20))
if os.name == "nt": subprocess.run(["cmd", "/c", "mklink", "/J", os.path.join(inn, "jump"), sec], capture_output=True, creationflags=0x08000000)
else: os.symlink(sec, os.path.join(inn, "jump"))
br = Broker(P + 9); procs = []
env = {"RACKUP_BROKER": br.url, "RACKUP_P2P_LOOPBACK": "1"}
try:
  with Host(P, {"off": [], "p2p": True, "alerts": QUIET, "roots": [{"path": inn, "write": True}, {"path": ro, "write": False}]}, demo=False, env=env) as h:
    c = Client(P); s, b = c.auth("ticket", ticket=h.op("host.ticket")["ticket"]); check("ticket login", s == 200 and b["me"]["term"], (s, b)); s, b = c.op("file.list"); check("tests never see the real apps", h.op("now.list", {"wait": True})["apps"] == []); R = {x["name"]: x["path"] for x in b["data"]["items"]}; I, O = R["in"], R["ro"]; check("only the allowed folders", set(R) == {"in", "ro"}, R)
    q = lambda p: U.quote(p, safe="")
    # ── 밖으로 나가기 ──
    bad = [I + x for x in ("/..", "/../secret/s.txt", "/sub/../../secret/s.txt", "/..\\secret\\s.txt", "/jump", "/jump/s.txt", "/a.txt::$DATA", "/a.txt:x", "/a.txt.", "/a.txt ", "/. /a.txt", "/.../a.txt", "/CON", "/nul.txt", "/C:", "/%2e%2e/secret/s.txt", "2/s.txt", "/\0", "/sub/\\\\127.0.0.1\\c$")] + ["/", "", "..", "/..", "C:\\Windows\\win.ini", "/C:/Windows/win.ini", "\\\\?\\C:\\Windows\\win.ini", "/00000000/s.txt", "//" + I.strip("/") + "/../s.txt", inn + "\\a.txt", "file:///C:/Windows/win.ini"]
    for p in bad:
        s, b = c.req("GET", "/api/file/down?path=" + q(p)); check("download refused " + repr(p), s != 200 and b"SECRET" not in (b if isinstance(b, bytes) else json.dumps(b).encode()), (s, b)); s, b = c.op("file.text", path=p); check("text refused " + repr(p), s != 200, (s, b))
        if p.strip("/"): s, b = c.op("file.list", path=p); check("list refused " + repr(p), s != 200, (s, b))
        s, b = c.op("file.delete", paths=[p], confirm=True); check("delete refused " + repr(p), s != 200, (s, b)); s, b = c.op("file.paste", **{"from": [I + "/a.txt"]}, to=p or "x"); check("paste target refused " + repr(p), s != 200, (s, b))
    for n in ("..", ".", "../x", "..\\x", "a/b", "a\\b", "a:b", "x.", "x ", "CON", "com1.txt", "", "a\0b", "a\nb", "a*"):
        s, b = c.op("file.mkdir", path=I, name=n); check("mkdir name refused " + repr(n), s != 200, (s, b)); s, b = c.op("file.rename", path=I + "/a.txt", name=n); check("rename refused " + repr(n), s != 200, (s, b)); s, b = c.req("PUT", f"/api/file/up?dir={q(I)}&name={q(n)}&off=0&end=1", raw=b"x"); check("upload name refused " + repr(n), s != 200, (s, b))
    s, b = c.req("PUT", f"/api/file/up?dir={q(I + '/jump')}&name=x.txt&off=0&end=1", raw=b"x"); check("upload through a link", s != 200 and os.listdir(sec) == ["s.txt"], (s, b)); s, b = c.op("file.delete", paths=[I], confirm=True); check("root cannot be deleted", s != 200)
    # 파일 하나짜리 링크
    s, b = c.op("file.save", path=I + "/jump/s.txt", text="x"); check("save through a link", s != 200 and open(os.path.join(sec, "s.txt")).read() == "TOPSECRET")
    # ── 읽기만 ──
    s, b = c.op("file.text", path=O + "/r.txt"); check("read-only readable", s == 200 and b["data"]["text"] == "read" and not b["data"]["write"], b)
    for op_, a in (("file.save", {"path": O + "/r.txt", "text": "x"}), ("file.mkdir", {"path": O, "name": "x"}), ("file.rename", {"path": O + "/r.txt", "name": "x"}), ("file.delete", {"paths": [O + "/r.txt"], "confirm": True}), ("file.paste", {"from": [I + "/a.txt"], "to": O}), ("file.paste", {"from": [O + "/r.txt"], "to": I, "move": True})): s, b = c.op(op_, **a); check("read-only refuses " + op_, s != 200, b)
    s, b = c.req("PUT", f"/api/file/up?dir={q(O)}&name=x&off=0&end=1", raw=b"x"); check("read-only refuses upload", s != 200 and os.listdir(ro) == ["r.txt"])
    # ── 되는 것 ──
    d = open(os.path.join(inn, "big.bin"), "rb").read(); s, b = c.req("GET", "/api/file/down?path=" + q(I + "/big.bin")); check("download", s == 200 and b == d); s, b = c.req("GET", "/api/file/down?path=" + q(I + "/big.bin"), headers={"Range": "bytes=1000-1999"}); check("range", s == 206 and b == d[1000:2000], s)
    s, b = c.req("PUT", f"/api/file/up?dir={q(I + '/sub')}&name={q('올린 것.bin')}&off=0&end=0", raw=d[:1 << 20]); s2, b2 = c.req("PUT", f"/api/file/up?dir={q(I + '/sub')}&name={q('올린 것.bin')}&off={1 << 20}&end=1", raw=d[1 << 20:]); check("upload in parts", s == s2 == 200 and open(os.path.join(inn, "sub", "올린 것.bin"), "rb").read() == d, (b, b2)); check("no leftovers", os.listdir(os.path.join(inn, "sub")) == ["올린 것.bin"], os.listdir(os.path.join(inn, "sub")))
    s, b = c.op("file.mkdir", path=I, name="새 폴더"); check("mkdir", s == 200 and os.path.isdir(os.path.join(inn, "새 폴더")), b); s, b = c.op("file.paste", **{"from": [I + "/a.txt"]}, to=I + "/새 폴더"); check("copy", os.path.exists(os.path.join(inn, "새 폴더", "a.txt")), b); s, b = c.op("file.rename", path=I + "/새 폴더/a.txt", name="b.txt"); check("rename", os.path.exists(os.path.join(inn, "새 폴더", "b.txt")), b)
    t = c.op("file.text", path=I + "/a.txt")[1]["data"]["time"]; s, b = c.op("file.save", path=I + "/a.txt", text="안녕", time=t); check("save", s == 200 and open(os.path.join(inn, "a.txt"), encoding="utf-8").read() == "안녕", b); s, b = c.op("file.save", path=I + "/a.txt", text="x", time=5); check("save conflict", s != 200 and b["code"] == "changed", b)
    # 파일 권한이 없는 기기
    v = Client(P); v.auth("pin", pin=h.op("pin.new", {"role": "admin", "trust": "once", "files": False})["pin"]); s, b = v.op("file.list"); check("device without file right", s == 403); s, b = v.req("GET", "/api/file/down?path=" + q(I + "/a.txt")); check("…download too", s == 403); s, k = v.ws("/ws/term"); check("…and no terminal unless given", s == 403, s)
    # ── 내가 켠 가짜 프로세스 다루기 ──
    z = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(120)"], creationflags=0x08000000 if os.name == "nt" else 0); procs.append(z); time.sleep(.6); L = c.op("proc.list")[1]["data"]; me = [x for x in L if x["pid"] == z.pid]; check("process listed", len(me) == 1 and len(L) > 20, len(L)); a = dict(pid=z.pid, start=me[0]["start"], confirm=True)
    s, b = c.op("proc.priority", level="below", **a); check("priority", s == 200, b); s, b = c.op("proc.detail", pid=z.pid); check("priority read back", b["data"].get("priority") == "below" and "sleep" in b["data"].get("cmd", ""), b["data"].get("priority")); s, b = c.op("proc.affinity", mask="1", **a); check("affinity", s == 200 and c.op("proc.detail", pid=z.pid)[1]["data"]["affinity"].lstrip("0") == "1", b)
    s, b = c.op("proc.suspend", on=True, **a); check("suspend", s == 200, b); s, b = c.op("proc.suspend", on=False, **a); check("resume", s == 200 and z.poll() is None, b); s, b = c.op("proc.kill", pid=z.pid, start=a["start"] + 77, confirm=True); check("a reused pid is not killed", s != 200 and z.poll() is None, b); s, b = c.op("proc.kill", **a); z.wait(5); check("kill", s == 200 and z.poll() is not None, b)
    s, b = c.op("proc.kill", pid=h.p.pid, confirm=True); check("does not end itself", s != 200 and h.p.poll() is None, b)
    # ── 터미널 ──
    def until(k, text, secs=25):
        o = b""; k.settimeout(secs); e = time.time() + secs
        while text not in o and time.time() < e:
            try: t, d = ws_recv(k)
            except Exception: break
            if t == 8: break
            o += d
        return o
    s, k = c.ws("/ws/term?shell=cmd&c=100&r=30"); check("terminal opens", s == 101, s); ws_send(k, b"echo mark-%RANDOM:~0,0%77\r" if os.name == "nt" else b"echo mark-$((70+7))\r", text=False); o = until(k, b"mark-77"); check("terminal answers", b"mark-77" in o, o[-300:]); ws_send(k, '{"c":70,"r":20}'); ws_send(k, b"mode con\r" if os.name == "nt" else b"stty size\r", text=False); o = until(k, b" 70"); check("resize", b"70" in o, o[-300:])
    s, k2 = c.ws("/ws/term", origin="https://evil.example"); check("terminal from another site", s == 403, s); s, k2 = Client(P).ws("/ws/term"); check("terminal without sign-in", s == 401, s)
    sid = b = c.req("GET", "/api/hello")[1]["me"]["id"]; h.op("ses.end", {"id": sid}); o = until(k, b"never", 6)
    try: ws_send(k, b"echo alive-%RANDOM:~0,0%1\r", text=False); o = until(k, b"alive-1", 3)
    except OSError: o = b""
    check("terminal closes with the session", b"alive-1" not in o, o[-100:]); acts = {x["act"] for x in h.op("log.audit", {"max": 500})["items"]}; check("terminal is logged", {"term.open", "term.close"} <= acts, acts)
    h.op("host.module", {"id": "terminal", "on": False}); c = Client(P); c.auth("ticket", ticket=h.op("host.ticket")["ticket"]); s, k = c.ws("/ws/term"); check("terminal off", s == 403, s)
    # ── 연결 코드 (P2P) ──
    code = h.op("p2p.code")["code"]; e = dict(h.env); e["RACKUP_DATA"] = os.path.join(base, "client"); os.makedirs(e["RACKUP_DATA"]); r = subprocess.Popen([EXE, "connect", code], env=e, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, stdin=subprocess.PIPE, creationflags=0x08000000 if os.name == "nt" else 0); procs.append(r); import threading, re; got = []; threading.Thread(target=lambda: [got.append(x.decode("utf-8", "replace")) for x in r.stdout], daemon=True).start()
    for _ in range(300):
        if re.search(r"https://(127\.[\d.]+):(\d+)", "".join(got)) or r.poll() is not None: break
        time.sleep(.1)
    m = re.search(r"https://(127\.[\d.]+):(\d+)", "".join(got)); check("p2p link", m, "".join(got)[-400:])
    if m:
        w = Client(int(m[2]), ip=m[1]); s, b = w.req("GET", "/api/hello"); check("p2p counts as p2p, not this PC", s == 200 and b["net"] == "p2p" and b["open"] == "none", b); check("same certificate through the tunnel", b["fp"] == h.op("host.state")["web"]["fp"]); s, b = w.op("proc.list"); check("p2p still needs sign-in", s == 401, s); w = Client(int(m[2]), ip=m[1]); s, b = w.auth("open"); check("no open access over p2p", s != 200, s)
        w = Client(int(m[2]), ip=m[1]); s, b = w.auth("pin", pin=h.op("pin.new", {"role": "view", "trust": "once"})["pin"]); check("sign in over p2p", s == 200 and b["me"]["net"] == "p2p", b); s, b = w.op("proc.list"); check("use over p2p", s == 200 and len(b["data"]) > 20, s); s, b = w.req("GET", "/api/speed/down?mb=16"); check("16 MB over p2p", s == 200 and len(b) == 16 << 20, s); x = Client(P); x.tok = w.tok; x.ck = dict(w.ck); x.csrf = w.csrf; s, b = x.op("proc.list"); check("p2p session does not move to another door", s == 401, s)
    check("relay sees no plain text", br.seen and not any(b"127.0.0.1" in x or b"candidate" in x for x in br.seen), len(br.seen)); r.terminate()
    r = subprocess.run([EXE, "connect", code[:-4] + ("ABCD" if code[-4:] != "ABCD" else "ABCE")], env=e, capture_output=True, stdin=subprocess.DEVNULL, timeout=60, creationflags=0x08000000 if os.name == "nt" else 0); check("wrong code", r.returncode != 0 and b"https://" not in r.stdout, r.stdout[-200:])
finally:
    for p in procs:
        if p.poll() is None: p.terminate()
    br.close(); time.sleep(.3)
    if os.name == "nt": subprocess.run(["cmd", "/c", "rmdir", os.path.join(inn, "jump")], capture_output=True, creationflags=0x08000000)
    shutil.rmtree(base, ignore_errors=True)
done()
