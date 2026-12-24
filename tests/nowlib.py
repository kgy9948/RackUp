"""가짜 Now 앱과, 보이지 않는 데스크톱에서 도는 진짜 호스트 (test_now · test_auto 가 함께 씀).  DESK = desk.py 가 있는 폴더"""
import os, sys, zipfile, io; sys.path.insert(0, os.environ["DESK"]); import desk
from mn import *
import atexit
base = tempfile.mkdtemp(prefix="mn-now-"); FAKE = os.path.join(base, "FakeApp.exe"); LIVE = []
r = subprocess.run([r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe", "/nologo", "/target:winexe", "/codepage:65001", "/out:" + FAKE, os.path.join(ROOT, "tests", "now", "FakeApp.cs")], capture_output=True); assert r.returncode == 0, r.stdout
def fakes(): return [p for p in subprocess.run(["powershell", "-NoProfile", "-Command", "Get-CimInstance Win32_Process | ? { $_.ExecutablePath -like '%s*' } | ForEach-Object ProcessId" % base], capture_output=True, text=True, creationflags=0x08000000).stdout.split()]
@atexit.register
def clean():   # 켠 것만 끔: 이 시험의 임시 폴더에서 돈 것
    for x in LIVE:
        if x.code() is None: x.kill()
    for p in fakes(): subprocess.run(["taskkill", "/F", "/PID", p], capture_output=True)
    shutil.rmtree(base, ignore_errors=True)
OLD = {"ZipNow", "AlarmNow", "ReNow", "RemoteNow", "MemNow", "GOptiNow"}   # 아직 옛 이름의 실행 파일로 설치된 앱 (나머지는 새 이름)
def named(id):
    f = next((p for p in (os.path.join(ROOT, "core", "now", d, id + ".json") for d in ("", "private")) if os.path.exists(p)), None); return id + ".exe" if f is None or id in OLD else json.load(open(f, encoding="utf-8"))["exe"]
class App:
    def __init__(s, root, id, ver, exe=None, **out):
        s.id, s.dir = id, os.path.join(root, "앱 폴더 " + id); s.f = os.path.join(s.dir, "fake"); os.makedirs(s.f); shutil.copy(FAKE, os.path.join(s.dir, exe or named(id))); s.ent = {"id": id, "dir": s.dir, "ver": ver}; [s.say(k, v) for k, v in out.items()]
    def say(s, k, v): open(os.path.join(s.f, k + ".out"), "w", encoding="utf-8", newline="").write(v if isinstance(v, str) else json.dumps(v, ensure_ascii=False))
    def flag(s, n, v=""): open(os.path.join(s.f, n), "w").write(v)
    def calls(s): p = os.path.join(s.dir, "calls.log"); return open(p, encoding="utf-8").read().split("\n")[:-1] if os.path.exists(p) else []
class Pc(Host):   # 보이지 않는 데스크톱에서 도는 진짜(예시 아님) 호스트
    def __init__(s, port, apps, cfg=None, env=None):
        s.port = port; s.lang = "ko"; s.dir = tempfile.mkdtemp(prefix="d", dir=base); s.apps = {a.id: a for a in apps}; s.root = os.path.dirname(apps[0].dir); json.dump([a.ent for a in apps], open(os.path.join(s.root, "apps.json"), "w", encoding="utf-8")); json.dump({"port": port, "wanPort": port + 1, "alerts": {"clanoti": False}, **(cfg or {})}, open(os.path.join(s.dir, "config.json"), "w"))
        x = {"RACKUP_DATA": s.dir, "RACKUP_BIND": "127.0.0.1", "RACKUP_TEST_NOW": s.root, **(env or {})}; s.env = {**os.environ, **x}; s.p = desk.Proc(f'"{EXE}" host --lang ko', env=x); LIVE.append(s.p); s.first = None
        for _ in range(200):
            t = s.cli("op", "host.ticket", "{}", "--pipe")
            if isinstance(t, dict) and "fp" in t: s.first = t; break
            time.sleep(.05)
    def close(s): s.cli("host", "stop"); [time.sleep(.2) for _ in range(50) if s.p.code() is None]; s.p.code() is None and s.p.kill()
    def ls(s, wait=True): return {a["id"]: a for a in s.op("now.list", {"wait": wait})["apps"]}
    def do(s, id, act): return s.op("now.act", {"id": id, "act": act})
def fld(a, id): return next((f for f in a["fields"] if f["id"] == id), {})
def until(f, secs=15):
    e = time.time() + secs
    while time.time() < e:
        if f(): return True
        time.sleep(.2)
    return False
