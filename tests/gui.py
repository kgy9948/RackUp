"""앱 창 시험: 보이지 않는 데스크톱에서 예시 화면으로 RackUp.exe 를 켜고, 안의 페이지까지 확인하고 찍음.
  python tests/gui.py <앱 폴더> <그림 폴더>   (DESK = desk.py 가 있는 폴더)"""
import os, sys; sys.path.insert(0, os.environ["DESK"]); app, out = sys.argv[1], sys.argv[2]; os.makedirs(out, exist_ok=True)
import desk; from mn import *; from cdp import Chrome
EXE_ = os.path.join(os.path.abspath(app), "RackUp.exe"); PORT = 47830
LIVE = []
import atexit
@atexit.register
def _clean():   # 시험이 중간에 멈춰도 켠 것을 남기지 않음
    for x in LIVE:
        if x.code() is None: x.kill()
    try: B.p.kill()
    except NameError: pass
def start(d, dbg, *a, **env):
    e = {"RACKUP_DATA": d, "RACKUP_BIND": "127.0.0.1", "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS": f"--remote-debugging-port={dbg} --remote-allow-origins=*"}; e.update(env); LIVE.append(desk.Proc(f'"{EXE_}" ' + " ".join(a), env=e)); return LIVE[-1]
def req(d, what): open(os.path.join(d, "open.req"), "w", encoding="utf-8").write(what)
def win(p, i=0, secs=20):
    for _ in range(secs * 5):
        t = p.tops()
        if len(t) > i: return t[i]
        time.sleep(.2)
def gone(p, secs=15):
    for _ in range(secs * 5):
        if p.code() is not None: return True
        time.sleep(.2)
    return False
def procs(name):   # 이 시험의 폴더에서 돈 것만 셈 (사용자가 쓰는 RackUp 은 세지 않음)
    r = subprocess.run(["powershell", "-NoProfile", "-Command", "@(Get-CimInstance Win32_Process -Filter \"Name='%s'\" | ? { $_.ExecutablePath -like '%s\\*' }).Count" % (name, os.path.abspath(app))], capture_output=True, text=True, creationflags=0x08000000).stdout.strip(); return int(r or 0)
base = tempfile.mkdtemp(prefix="mn-gui-"); had = procs("rackup-core.exe")
for n, (th, lang) in enumerate((("light", "ko"), ("dark", "en"))):
    d = os.path.join(base, th); os.makedirs(d); port, dbg = PORT + n * 10, 9391 + n
    json.dump({"port": port, "wanPort": port + 1, "remote": False}, open(os.path.join(d, "config.json"), "w")); json.dump({"theme": th, "lang": lang, "firstrun.done": True, "boot.anim": False}, open(os.path.join(d, "settings.json"), "w", encoding="utf-8"))
    p = start(d, dbg, "--demo", "--quiet-ui"); h = win(p); check(f"window {th}", h); open_dbg = [time.sleep(1) for _ in range(6)]
    try:
        c = Chrome(dbg, attach=True); check("page signed in by itself", c.until("!!document.querySelector('.widgets .chart path')", 25), c.log); check("theme and language follow the app", c.js("document.documentElement.dataset.dark") == ("1" if th == "dark" else "0") and c.js("document.documentElement.lang") == lang)
        check("app entry in the menu", c.js("!!document.querySelector('.appset')")); check("no address left in the bar", "t=" not in c.js("location.href")); time.sleep(1.2); desk.shot(h, os.path.join(out, f"app-home-{th}.png"))
        for pg in ("peers", "power/log"): c.js(f"location.hash='#{pg}'"); time.sleep(1); desk.shot(h, os.path.join(out, f"app-{pg.replace('/', '-')}-{th}.png"))
        c.cmd("Network.clearBrowserCookies"); c.go(c.js("location.origin") + "/?x#t=AAAAAAAAAAAA/home"); time.sleep(1); check("an expired ticket is renewed by the app, no PIN asked", c.until("!!document.querySelector('.widgets .chart path')", 25), c.js("document.body.innerText")[:200]); time.sleep(.5)
        req(d, "devices"); check("opened at a page", c.until("location.hash=='#devices'", 6), c.js("location.hash"))
        c.js("location.hash='#memory/log'"); c.until("document.querySelectorAll('.tabbody>ul>li').length>0", 8); n0 = c.js("document.querySelectorAll('.tabbody>ul>li').length"); desk.u.PostMessageW(desk.W.HWND(h), 0x312, 0x4D31, 0); check("shortcut frees memory", c.until(f"document.querySelectorAll('.tabbody>ul>li').length=={n0 + 1}", 10), n0)
        c.js("document.querySelector('.appset').click()"); time.sleep(1.5); desk.shot(h, os.path.join(out, f"app-settings-{th}.png"))
        c.js("fetch('https://example.com').then(()=>window._x='open').catch(()=>window._x='blocked')"); check("page cannot reach outside", c.until("window._x=='blocked'", 5)); c.k.close()
    except Exception as e: check("page", False, repr(e)[:200])
    finally:
        lg = os.path.join(d, "log.txt"); check("nothing wrong in the app log", not os.path.exists(lg), os.path.exists(lg) and open(lg, encoding="utf-8").read()[-600:])
        req(d, "exit"); ok = gone(p); check("quits", ok)
        if not ok: p.kill()
# ── 다른 PC 의 창: 지문이 맞을 때만 ──
B = Host(47850, {"remote": True, "hostName": "B-HOST"}, demo=True); d = os.path.join(base, "peer"); os.makedirs(d)
json.dump({"port": 47860, "wanPort": 47861, "alerts": {"clanoti": False}}, open(os.path.join(d, "config.json"), "w")); json.dump({"theme": "light", "lang": "ko", "firstrun.done": True, "boot.anim": False}, open(os.path.join(d, "settings.json"), "w", encoding="utf-8"))
COM = os.path.join(os.path.abspath(app), "rackup-core.exe"); cli = lambda *a: json.loads(subprocess.run([COM, *a, "--json"], capture_output=True, env=dict(os.environ, RACKUP_DATA=d, RACKUP_BIND="127.0.0.1"), creationflags=0x08000000).stdout.decode() or "null")
import urllib.request
def pages(): return [x["url"] for x in json.load(urllib.request.urlopen("http://127.0.0.1:9395/json")) if x["type"] == "page"]
p = start(d, 9395, "--quiet-ui"); h = win(p); time.sleep(5)
try:
    pin = B.op("pin.new", {"role": "admin", "trust": "once"}); k = cli("op", "peer.look", json.dumps({"text": pin["link"].replace("h=", "h=127.0.0.1%3A47850,", 1)}), "--pipe"); check("link gives fingerprint and PIN", k.get("sure") and k.get("pin") == pin["pin"], k)
    r = cli("op", "peer.set", json.dumps(dict(k, name="B")), "--pipe"); c = Chrome(9395, attach=True); check("own page", c.until("!!document.querySelector('.widgets')", 20)); c.js("location.hash='#peers'"); check("peer listed", c.until("!!document.querySelector('.peer .primary')", 15), c.js("document.body.innerText")[-300:]); c.js("document.querySelector('.peer .primary').click()")
    h2 = win(p, 1, 15); check("own window for the other PC", h2); c.k.close()
    for _ in range(100):
        u = pages()
        if any("127.0.0.1:47850" in x and "p=" not in x for x in u): break
        time.sleep(.25)
    time.sleep(1); check("other PC opened", any("127.0.0.1:47850" in x for x in u), u); check("no PIN left in the address", not any("p=" in x for x in u), u); [desk.shot(x, os.path.join(out, f"app-peer-{i}.png")) for i, x in enumerate(p.tops())]
    r = cli("op", "peer.set", json.dumps({"id": r["id"], "addr": "127.0.0.1:47860", "fp": k["fp"]}), "--pipe"); req(d, "")
finally:
    req(d, "exit"); ok = gone(p); check("quits with a second window open", ok)
    if not ok: p.kill()
# 저장한 지문과 다른 PC → 열지 않음
j = json.load(open(os.path.join(d, "peers.json"), encoding="utf-8")); j[0]["addr"] = "127.0.0.1:47850"; j[0]["fp"] = "AB" * 32; json.dump(j, open(os.path.join(d, "peers.json"), "w", encoding="utf-8")); p = start(d, 9395, "--quiet-ui"); win(p); time.sleep(6)
try:
    c = Chrome(9395, attach=True); c.until("!!document.querySelector('.widgets')", 20); c.js("chrome.webview.postMessage({t:'peer',id:'%s'})" % j[0]["id"]); time.sleep(5); c.k.close(); u = pages(); check("other certificate is not opened", not any(x.startswith("https://127.0.0.1:47850") for x in u), u); [desk.shot(x, os.path.join(out, f"app-cert-{i}.png")) for i, x in enumerate(p.tops())]
finally:
    req(d, "exit"); ok = gone(p); check("quits", ok)
    if not ok: p.kill()
B.close(); time.sleep(1); check("host quits with the app", procs("rackup-core.exe") == had, procs("rackup-core.exe"))
shutil.rmtree(base, ignore_errors=True); done()
