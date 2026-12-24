"""켜짐 · 꺼짐 기록과 다른 PC 지켜보기. 모두 지어낸 기록과 이 PC 안의 시험 호스트로만 함 (진짜로 끄거나 재우지 않음)."""
import tempfile
from mn import *
T0 = 1_760_000_000; RS, OFF = "다시 시작", "전원 끄기"
def ev(t, i, **d): at = d.pop("at", None); o = {"t": T0 + t, "id": i, "data": d}; o.update({"at": T0 + at} if at is not None else {}); return o
def boot(t, typ="0"): return [ev(t, 12), ev(t + 1, 27, BootType=typ), ev(t + 9, 6005)]
def u32(t, typ, why="", who="PC\\namu", exe="C:\\Windows\\explorer.exe (PC)"): return ev(t, 1074, param1=exe, param2="PC", param3=why, param4="0x0", param5=typ, param6="", param7=who)
def line(events, spans=(), now=None, lang="en"):
    p = os.path.join(D, "e.json"); json.dump({"events": events, "spans": [dict(x, t=x["t"] + T0, boot=x["boot"] + T0) for x in spans], "now": T0 + (now if now is not None else 100000)}, open(p, "w", encoding="utf-8"))
    r = subprocess.run([EXE, "events", "power", "--from", p, "--days", "366", "--json", "--lang", lang], capture_output=True, creationflags=0x08000000); o = json.loads(r.stdout.decode()); o["entries"].reverse(); return o
def kinds(o): return [e["kind"] for e in o["entries"]]
D = tempfile.mkdtemp(prefix="mn-power-")
o = line(boot(0) + [u32(5000, RS, "Update"), ev(5005, 6006), ev(5010, 13)] + boot(5060)); e = o["entries"]; check("restart", kinds(o) == ["on", "off", "on"] and e[1]["act"] == "restart" and e[2]["after"] == "restart" and e[2]["down"] == 50, e); check("who and why", e[1]["who"] == "PC\\namu" and e[1]["by"] == "explorer.exe" and e[1]["why"] == "Update", e[1]); check("boot time", o["boot"] == T0 + 5060)
o = line(boot(0) + [u32(5000, OFF), ev(5005, 6006), ev(5010, 13)] + boot(40000)); e = o["entries"]; check("shutdown", e[1]["act"] == "shutdown" and e[2]["after"] == "shutdown", e)
o = line(boot(0) + [u32(5000, "power off"), ev(5005, 6006), ev(5011, 42, TargetState="5", Reason="6")] + [ev(9000, 27, BootType="1"), ev(9005, 6005), ev(9006, 107)]); e = o["entries"]; check("fast startup is a shutdown, not a sleep", kinds(o) == ["on", "off", "on"] and e[2].get("fast") is True, e)
o = line(boot(0) + [ev(3000, 42, TargetState="4", Reason="4"), ev(9000, 107), ev(9001, 1, WakeSourceText="Power Button")]); e = o["entries"]; check("sleep and wake once", kinds(o) == ["on", "sleep", "wake"] and e[2]["by"] == "Power Button" and e[2]["down"] == 6000, e); check("sleep is not a new boot", o["boot"] == T0)
o = line(boot(0) + [ev(3000, 42, TargetState="5"), ev(9000, 27, BootType="2"), ev(9001, 107)]); check("hibernate resumes", kinds(o) == ["on", "sleep", "wake"] and o["entries"][1]["hib"] is True, o["entries"])
o = line(boot(0) + boot(8000) + [ev(8010, 41, BugcheckCode="0", PowerButtonTimestamp="0"), ev(8011, 6008, at=7000)], [{"t": 7030, "boot": 0}]); e = o["entries"]; check("power cut", kinds(o) == ["on", "lost", "on"] and e[1]["why"] == "power" and e[1]["t"] == T0 + 7030 and e[1]["approx"] and e[2]["down"] == 970, e); check("counted", o["lost30"] == 1)
o = line(boot(0) + boot(8000) + [ev(8010, 41, BugcheckCode="209", PowerButtonTimestamp="0"), ev(8011, 1001, param1="0x000000d1 (0x0, 0x2)")]); e = o["entries"]; check("blue screen", e[1]["why"] == "crash" and e[1]["code"] == "0xD1", e[1]); check("time unknown is said", e[1]["known"] is False and e[2].get("down") is None, e)
o = line(boot(0) + boot(8000) + [ev(8010, 41, BugcheckCode="0", PowerButtonTimestamp="133000000")]); check("held power button", o["entries"][1]["why"] == "button", o["entries"][1])
o = line(boot(0) + [u32(500, RS), ev(20000, 6006)] + boot(20400)); check("cancelled shutdown is not blamed later", o["entries"][1]["act"] == "off" and not o["entries"][1].get("who"), o["entries"][1])
o = line(boot(0) + [u32(500, "로그오프")] + [ev(3000, 42, TargetState="4"), ev(4000, 107)]); check("sign-out is not a shutdown", kinds(o) == ["on", "sleep", "wake"], o["entries"])
o = line([], [{"t": 1000, "boot": 0, "end": "restart"}, {"t": 3000, "boot": 1100}, {"t": 9000, "boot": 5000}], 9000); check("without the system log", kinds(o) == ["on", "off", "on", "lost", "on"] and o["source"] == "file", o["entries"])
o = line(boot(0) + [u32(43200, OFF), ev(43200, 6006)] + boot(86400), now=172800); check("share of time on", o["up"] == 75.0, o["up"])
check("Korean text", "갑자기" in line(boot(0) + boot(8000) + [ev(8010, 41)], lang="ko")["entries"][1]["text"])

# ── 이 PC 의 진짜 기록 (읽기만) ──
r = json.loads(subprocess.run([EXE, "events", "power", "--json"], capture_output=True, env=dict(os.environ, RACKUP_DATA=D), creationflags=0x08000000).stdout.decode()); check("real log", r["source"] == "log" and len(r["entries"]) > 0 and abs(r["now"] - time.time()) < 30, r.get("source"))

# ── 두 호스트: A(보는 쪽) · B(지켜볼 쪽) ──
net = os.path.join(D, "net"); open(net, "w").write("alive"); evf = os.path.join(D, "b.json")
def bev(t): json.dump([{"t": int(t), "id": 12, "data": {}}], open(evf, "w"))
now = time.time(); bev(now - 5000); QUIET = {"alerts": {"clanoti": False}, "off": ["terminal"]}
with Host(47760, QUIET, demo=False, env={"RACKUP_TEST_NET": net}) as a:
    b = Host(47770, {"remote": True, **QUIET}, demo=False, env={"RACKUP_TEST_EVENTS": evf}); B2 = b.dir
    def state(want, secs=12):
        end = time.time() + secs
        while time.time() < end:
            p = a.op("peer.list")[0]
            if p["state"] == want: return p
            time.sleep(.2)
        return p
    try:
        c = Client(47770, app=True); s, w = c.req("GET", "/api/watch"); check("watch tells little", s == 200 and set(w) == {"app", "boot", "going", "n"}, w); check("boot from the log", w["boot"] == int(now - 5000), w)
        k = a.op("peer.look", {"text": "127.0.0.1:47770"}); check("look", len(k["fp"]) == 95 and k["addr"] == "127.0.0.1:47770", k); r = a.op("peer.set", dict(k, name="B", fp="")); check("fingerprint needed", r.get("code") == "args", r)
        r = a.op("peer.set", dict(k, name="B", mac="00-11-22-33-44-55")); check("added", r.get("mac") == "00:11:22:33:44:55", r); check("on", state("on")["sure"])
        # 말없이 사라짐 + 아무 대답 없음 → '꺼졌거나 끊김'
        open(net, "w").write("dead"); b.p.kill(); b.p.wait(); p = state("off"); check("silent: not sure", p["state"] == "off" and p["sure"] is False, p)
        bev(time.time() - 3); b.p = subprocess.Popen([EXE, "host", "--lang", "ko"], env=b.env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=0x08000000); p = state("on", 20); check("restart seen by boot time", p["state"] == "on" and p["hist"][-1]["kind"] == "restart", p["hist"])
        # 끊겼다 돌아왔는데 켜진 때가 같음 → 꺼진 적 없음
        time.sleep(1); b.p.kill(); b.p.wait(); state("off"); b.p = subprocess.Popen([EXE, "host", "--lang", "ko"], env=b.env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=0x08000000); p = state("on", 20); check("same boot: only the connection was lost", p["hist"][-1]["kind"] == "back" and p["hist"][-1]["sure"], p["hist"])
        time.sleep(1); open(net, "w").write("self"); b.p.kill(); b.p.wait(); p = state("nonet"); check("own network down: unknown, no alarm", p["state"] == "nonet" and p["hist"][-1]["kind"] == "back", p)
        open(net, "w").write("alive"); b.p = subprocess.Popen([EXE, "host", "--lang", "ko"], env=b.env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=0x08000000); state("on", 20); time.sleep(1)
        b.op("quit") if False else b.cli("host", "stop"); p = state("app"); check("RackUp closed but PC on", p["state"] == "app", p); b.p.wait(10)
        al = [x["title"] for x in a.op("alert.list")]; check("alerts", any("응답이 없습니다" in x for x in al) and any("다시 시작" in x for x in al) and any("다시 연결" in x for x in al), al)
        # 끄기 전에 말해 줌 (호스트에 Windows 가 꺼진다고 알리는 것까지만 흉내)
        b.p = subprocess.Popen([EXE, "host", "--lang", "ko"], env=b.env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=0x08000000); state("on", 20); time.sleep(1); cl = Client(47770); t = b.op("host.ticket")["ticket"]; s, x = cl.auth("ticket", ticket=t); s, k2 = cl.ws("/ws/live"); check("ws", s == 101)
        b.op("host.ending", {}); got = None
        for _ in range(20):
            m = json.loads(ws_recv(k2)[1])
            if m["ev"] == "going": got = m["data"]["act"]; break
        check("page is told first", got == "off", got); p = state("stopping", 5); check("peer is told first", p["state"] == "stopping", p); open(net, "w").write("dead"); b.p.kill(); b.p.wait(); p = state("off"); check("off for sure", p["state"] == "off" and p["sure"], p)
        s, x = cl.req("GET", "/api/hello") if False else (0, 0)
        # 다른 인증서로 바뀐 PC 에는 말을 걸지 않음
        for f in ("cert.bin",): 
            try: os.remove(os.path.join(B2, f))
            except OSError: check("cert file", False, os.listdir(B2))
        b.p = subprocess.Popen([EXE, "host", "--lang", "ko"], env=b.env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=0x08000000); p = state("cert", 20); check("other certificate refused", p["state"] == "cert", p)
        r = a.op("peer.wake", {"id": p["id"]}) if False else None
        c = Client(47760); pin = a.op("pin.new", {"role": "operate", "trust": "once"})["pin"]; c.auth("pin", pin=pin); s, x = c.op("peer.list"); check("operator sees state, not addresses", s == 200 and "addr" not in x["data"][0] and "fp" not in x["data"][0], x); s, x = c.op("peer.set", name="x"); check("operator cannot add", s == 403, x); s, x = c.op("peer.look", text="127.0.0.1:47770"); check("operator cannot probe addresses", s == 403, x); s, x = c.op("host.ending"); check("web cannot say it is ending", s == 403, x)
        pin = a.op("pin.new", {"role": "admin", "trust": "once"})["pin"]; c = Client(47760); c.auth("pin", pin=pin); s, x = c.op("peer.look", text="127.0.0.1:47770"); check("remote admin cannot probe addresses", s == 403 and x["code"] == "local_only", x)
        a.op("peer.del", {"id": p["id"]}); check("removed", a.op("peer.list") == [])
    finally:
        b.close()
with Host(47780, {"remote": True, "wan": True, "watch": False}, demo=True) as h:
    s, x = Client(47780, app=True).req("GET", "/api/watch"); check("watch can be turned off", s == 400 and x["code"] == "off", x)
with Host(47780, {"remote": True, "wan": True}, demo=True) as h: s, x = Client(47781, app=True).req("GET", "/api/watch"); check("never through the internet door", s == 400, x); s, x = Client(47781, app=True).req("POST", "/api/auth/ask", {"name": "x"}); check("no pop-up requests from the internet", s != 200, x)
shutil.rmtree(D, ignore_errors=True); done()
