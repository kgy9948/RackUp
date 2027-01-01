"""돌보기 시험: 오늘의 PC · 바로 고침과 되돌리기 · 전후 비교 · 약속 · 달력 · 여러 PC · 고장 예보 · 연습, 그리고 권한.
가짜 층(RACKUP_TEST_CARE)과 예시 호스트만 씀: 이 PC 의 서비스 · 시작 프로그램 · 예약 작업 · 전원은 읽지도 바꾸지도 않고, 하려던 일은 did.log 에 적히기만 함. 127.0.0.1"""
from mn import *
import math, datetime
P = 47460; GB = 1 << 30; NOW = int(time.time()); DAY = 86400
def until(f, secs=20):
    e = time.time() + secs
    while time.time() < e:
        if f(): return True
        time.sleep(.2)
    return False
# ── 역할과 허락: 예시 호스트 ──
with Host(P, {"remote": True}) as h:
    def cl(role, **p): c = Client(P); c.auth("pin", pin=h.op("pin.new", {"role": role, "trust": "once", **p})["pin"], name=role); return c
    v, o, a, au = cl("view"), cl("operate"), cl("admin"), cl("admin", auto=True, apps=True); C = {"confirm": True}
    code = lambda c, n, **k: (lambda s, b: "ok" if s == 200 else b.get("code"))(*c.op(n, **{**C, **k}))
    READ = ["care.today", "care.log", "fix.list", "snap.list", "promise.list", "power.days", "fleet.list"]
    for n in READ: check("view may read " + n, code(v, n) == "ok")
    for n in ("fix.do", "fix.undo", "fix.hide", "snap.take", "snap.diff", "snap.del", "snap.daily", "promise.set", "promise.del", "promise.on", "auto.rehearse", "fleet.run"): check("view may not " + n, code(v, n, id="x") == "forbidden", n)
    for n in ("snap.daily", "promise.set", "promise.del", "promise.on", "auto.rehearse"): check("operate may not " + n, code(o, n, id="x") == "forbidden", n)
    check("several PCs need admin and the app permission", code(o, "fleet.run", do="space", pcs=[""]) == "forbidden" and code(a, "fleet.run", do="space", pcs=[""]) == "forbidden" and code(au, "fleet.run", do="space", pcs=[""]) == "ok")
    PR = {"kind": "disk", "vol": "C:", "gb": 20, "on": True, "steps": [{"do": "notify", "text": ""}]}
    check("promises need the automation permission", code(a, "promise.set", **PR) == "forbidden" and code(a, "snap.daily", on=True) == "forbidden" and code(au, "promise.set", **PR) == "ok"); check("turning one off is easy", code(a, "promise.on", id="cool", on=False) == "ok" and code(a, "promise.on", id="cool", on=True) == "forbidden")
    check("program steps need the program permission", code(au, "promise.set", **{**PR, "steps": [{"do": "prog", "name": "a.exe", "act": "eco.on"}]}) == "forbidden")
    for n, s in (("end a program", {"do": "prog", "name": "a.exe", "act": "end"}), ("suspend", {"do": "prog", "name": "a.exe", "act": "suspend"}), ("quit an app", {"do": "app", "app": "SNCNow", "act": "quit"}), ("a scene", {"do": "scene", "id": "night"}), ("stop a service", {"do": "svc", "name": "Spooler", "act": "stop"}), ("restart a service", {"do": "svc", "name": "Spooler", "act": "restart"}), ("run a command", {"do": "run", "file": "calc.exe"}), ("delete junk", {"do": "clean"})): check("a promise can never " + n, h.op("promise.set", {**PR, "steps": [s]}).get("code") == "args")
    s, b = o.op("fix.do", id="svc:Spooler"); check("a fix asks first", b.get("code") == "confirm", b)
    s, b = o.op("fix.do", id="svc:Spooler", seen="000000000000", confirm=True); check("only what was shown is done", b.get("code") == "changed", b)
    s, b = o.op("fix.do", id="svc:Spooler", confirm=True); check("fixed", s == 200 and next(x for x in h.op("svc.list") if x["name"] == "Spooler")["state"] == "running", b); check("card is gone", not any(x["id"] == "svc:Spooler" for x in h.op("fix.list")["items"]))
    s, b = o.op("fix.undo", id=b["data"]["act"]["id"], confirm=True); check("undone", s == 200 and next(x for x in h.op("svc.list") if x["name"] == "Spooler")["state"] == "stopped", b)
    check("both are in the audit log, with the step itself", [x["act"] for x in h.op("log.audit", {"max": 20})["items"]].count("svc.act") == 2 and {"fix.do", "fix.undo"} <= {x["act"] for x in h.op("log.audit", {"max": 20})["items"]})
    check("choices are not made for people", code(o, "fix.do", id="disk:D:") == "args"); h.op("fix.hide", {"id": "disk:D:"}); r = h.op("fix.list"); check("hidden", not any(x["id"] == "disk:D:" for x in r["items"]) and r["hidden"][0]["id"] == "disk:D:")
    n = 0
    while n < 20 and (r := h.op("fix.do", {"id": "startup:hkcu|OldTool"})).get("ok") is True: n += 1; h.op("fix.undo", {"id": r["act"]["id"]})
    check("at most 12 an hour", n == 11 and r["code"] == "busy", (n, r)); check("labs are off at first", v.op("care.forecast")[1]["code"] == "labs_off" and h.op("auto.rehearse", {"id": "full"})["code"] == "labs_off")
    # 꺼 둔 기능은 이 화면으로도 새지 않음
    [h.op("host.module", {"id": m, "on": False}) for m in ("service", "storage", "power", "app")]; r = v.op("fix.list")[1]["data"]["items"]; check("switched-off features give no cards", not any(x["id"].startswith(("svc:", "disk:")) for x in r), r); t = [x["id"] for x in v.op("care.today")[1]["data"]["lines"]]; check("nor lines", not any(x.startswith("space") or x in ("on", "lost") for x in t), t)
    r = o.op("snap.diff", a=h.op("snap.list")["items"][-1]["id"])[1]["data"]; check("nor differences", r["off"] == 2 and not r["vols"] and {g["id"] for g in r["groups"]} == {"startup", "drv"}, r); check("the PC itself still sees them", h.op("snap.diff", {"a": h.op("snap.list")["items"][-1]["id"]})["off"] == 0)
    check("nor a fix", code(o, "fix.do", id="svc:Spooler") == "gone"); r = h.op("host.state"); check("promises stay out of host.state", "care" not in r["config"] and r["config"]["labs"] == {})
    h.op("host.module", {"id": "power", "on": True})
    r = au.op("fleet.run", do="restart", pcs=["", "demo1", "demo2", "nope"])[1]; check("restarting asks first", r["code"] == "confirm", r); r = au.op("fleet.run", do="restart", pcs=["", "demo1", "demo2", "nope"], confirm=True)[1]["data"]; check("a table with one row per PC", [x["state"] for x in r["rows"]] == ["ok", "ok", "off", "bad"] and r["undo"] == "cancel", r); check("waits a minute", h.op("power.state")["act"] == "restart"); au.op("fleet.run", do="cancel", pcs=[""], confirm=True); check("cancelled", not h.op("power.state").get("act"))
    check("unknown action", code(au, "fleet.run", do="proc.kill", pcs=[""]) == "args")

# ── 가짜 층 위의 진짜 호스트 ──
F = tempfile.mkdtemp(prefix="mn-care-")
def put(n, x): t = os.path.join(F, n + ".tmp"); json.dump(x, open(t, "w", encoding="utf-8"), ensure_ascii=False); os.replace(t, os.path.join(F, n + ".json"))
def did(): p = os.path.join(F, "did.log"); return open(p, encoding="utf-8").read().splitlines() if os.path.exists(p) else []
def vols(c, d=900): put("disk.volumes", [{"id": "C:", "kind": "fixed", "ready": True, "total": 500 * GB, "free": int(c * GB), "system": True}, {"id": "D:", "kind": "fixed", "ready": True, "total": 2000 * GB, "free": int(d * GB)}])
def svc(state, exit=1067): put("svc.list", [{"name": "Good", "title": "Good", "state": "running", "start": "auto"}, {"name": "Broken", "title": "Broken thing", "state": state, "start": "auto", **({"exit": exit} if state == "stopped" else {})}, {"name": "Ended", "title": "Ended by itself", "state": "stopped", "start": "auto", "exit": 0}, {"name": "Trig", "title": "Starts when needed", "state": "stopped", "start": "auto", "exit": 1077, "trig": True}, {"name": "edgeupdate", "title": "Updater", "state": "stopped", "start": "delayed", "exit": 5}, {"name": "Manual", "title": "Manual", "state": "stopped", "start": "manual", "exit": 1077}])
APPS = [{"id": "lm64|A", "name": "Alpha 1.0", "version": "1.0"}, {"id": "lm64|{1}", "name": "Beta 2.1 (64-bit)", "version": "2.1"}, {"id": "cu|C", "name": "Gamma", "version": "5"}]
vols(60); svc("stopped"); put("app.list", APPS); put("startup.list", [{"id": "hkcu|Gone", "name": "Gone", "cmd": "C:\\x\\gone.exe", "on": True, "missing": True, "admin": False}, {"id": "hkcu|Fine", "name": "Fine", "cmd": "C:\\x\\fine.exe", "on": True, "missing": False}])
put("task.list", [{"path": "\\Mine", "name": "Mine", "cmd": "x.exe", "on": True, "result": "-2147024894"}, {"path": "\\Fails", "name": "Fails", "cmd": "y.exe", "on": True, "result": "1"}, {"path": "\\Microsoft\\Win", "name": "Win", "cmd": "z.exe", "on": True, "result": "-2147024894"}]); put("fw.list", {"rules": [{"name": "Web", "dir": "in", "proto": "TCP", "port": "80", "app": "", "on": True, "allow": True}]})
put("hw.devices", [{"name": "Card", "class": "Net", "driver": "1.0", "problem": 0}, {"name": "Off by user", "class": "Net", "driver": "1.0", "problem": 22}, {"name": "Bad stick", "class": "USB", "driver": "3.0", "problem": 10}]); put("disk.physical", [{"id": 0, "model": "Fake SSD", "wear": 9, "errors": 0}, {"id": 1, "model": "Fake HDD", "realloc": 12}]); put("proc.list", [{"name": "server.exe"}]); put("stats", {"cpu": {"temp": 50}, "gpu": [{"temp": 40}]})
D = tempfile.mkdtemp(prefix="mn-care-d-")
def day(i): return datetime.datetime.combine(datetime.date.today() - datetime.timedelta(i), datetime.time(12)).timestamp()
days = [{"d": datetime.date.fromtimestamp(day(i)).isoformat(), "t": int(day(i)) + (43140 if i == 40 else 0), "free": {"C:": int((60 + 2 * i + (40 if i == 20 else 0)) * GB), "D:": 900 * GB}, "all": {"C:": 500 * GB, "D:": 2000 * GB}, "disks": [{"id": "Fake SSD#0", "model": "Fake SSD", "wear": 8 if i > 20 else 9, "errors": 0}, {"id": "Fake HDD#1", "model": "Fake HDD", "realloc": 4 if i > 15 else 12}]} for i in range(40, 0, -1)]
json.dump({"days": days}, open(os.path.join(D, "care.json"), "w"))
# history.bin: 1분마다 7일 + 15분마다 366일. 어제 10:00 ~ 10:20 은 메모리 95%, 12:00 에 1분만 99%, 온도는 석 달 전 50도 → 요즘 60도
MIN, QTR, REC = 7 * 1440, 366 * 96, 44; buf = bytearray(16 + (MIN + QTR) * REC); buf[0:4] = struct.pack("<i", 0x484E4D31); nan = math.nan; y = datetime.datetime.combine(datetime.date.today() - datetime.timedelta(1), datetime.time(0)).timestamp()
def rec(at, n, slot, cpu, mem, temp): struct.pack_into("<I10f", buf, 16 + (at + slot % n) * REC, slot, cpu, mem, nan, nan, 0, 0, 0, 0, temp, nan)
for s_ in range(NOW // 60 - 3 * 1440, NOW // 60): m = (s_ * 60 - y) / 60; rec(0, MIN, s_, 20, 95 if 600 <= m < 620 or 640 <= m < 660 else 99 if m == 720 else 50, 88 if 600 <= m < 610 else 60)
for q in range(NOW // 900 - 90 * 96, NOW // 900): rec(MIN, QTR, q, 25, 50, 50 if q < NOW // 900 - 45 * 96 else 60)
open(os.path.join(D, "history.bin"), "wb").write(buf); EV = os.path.join(D, "ev.json"); json.dump([{"t": int(y - 5 * DAY + 36000), "id": 12, "data": {}}, {"t": int(y - DAY + 80000), "id": 6006, "data": {}}, {"t": int(y + 30000), "id": 12, "data": {}}], open(EV, "w"))
class Real(Host):
    def __init__(s, port, d, **cfg):
        real = tempfile.mkdtemp; tempfile.mkdtemp = lambda **k: d
        try: super().__init__(port, {"alerts": {"clanoti": False, "health": False, "disk": False}, "off": ["terminal"], **cfg}, demo=False, env={"RACKUP_TEST_CARE": F, "RACKUP_TEST_EVENTS": EV})
        finally: tempfile.mkdtemp = real
    def close(s): s.cli("host", "stop"); s.p.wait(15)
h = Real(P + 10, D, labs={"forecast": True, "rehearse": True})
try:
    # ── 오늘과 어제 ──
    r = h.op("care.today", {"back": 1}); L = {x["id"]: x["text"] for x in r["lines"]}; check("yesterday: numbers from the records", "95" not in L["load"] and "99%" in L["load"] and "88°C" in L["heat"] and "10:0" in L["heat"], L); check("yesterday: hours on", "15시간 40분" in L["on"] and "한 번" not in L["on"] or "15시간" in L["on"], L.get("on")); check("yesterday: what the disk lost", "2.0 GB 줄었음" in L["space:C:"] and "space:D:" not in L, L); check("warns only when there is a reason", r["level"] == "warn" and "1가지" in r["head"], r["head"])
    # ── 달력 ──
    r = h.op("power.days", {"days": 7}); x = {z["d"]: z for z in r["days"]}; k = datetime.date.fromtimestamp(y).isoformat(); k2 = datetime.date.fromtimestamp(y - DAY + 3600).isoformat(); check("calendar adds up", all(z["on"] + z["sleep"] + z["off"] + z["none"] == z["len"] for z in r["days"]) and x[k]["on"] == 56400 and x[k]["off"] == 30000 and x[k]["boots"] == 1 and x[k2]["on"] == 80000, (x[k], x[k2])); check("before the records it says unknown", r["days"][0]["none"] == r["days"][0]["len"] and r["known"] == 6 - 0 or r["days"][0]["none"] > 0, r["days"][0])
    # ── 바로 고침 ──
    ids = [x["id"] for x in h.op("fix.list")["items"]]; check("only clear cases", ids == ["startup:hkcu|Gone", "task:\\Mine", "dev:Bad stick"] or ids == ["svc:Broken", "startup:hkcu|Gone", "task:\\Mine", "dev:Bad stick"], ids); check("a stopped service is a case, a trigger-start, a manual or a normally ended one is not", "svc:Broken" in ids, ids)
    r = h.op("fix.do", {"id": "task:\\Mine"}); check("does exactly that", json.loads(did()[-1].split(" ", 1)[1]) == {"path": "\\Mine", "act": "disable", "confirm": True}, did()[-1]); r = h.op("fix.undo", {"id": r["act"]["id"]}); check("and back", json.loads(did()[-1].split(" ", 1)[1])["act"] == "enable" and h.op("care.log")[0].get("undone"), did()[-1]); check("only once", h.op("fix.undo", {"id": h.op("care.log")[0]["id"]})["code"] == "args")
    open(os.path.join(F, "startup.set.fail"), "w"); r = h.op("fix.do", {"id": "startup:hkcu|Gone"}); check("a failure says so and is not logged as done", r.get("code") == "run" and len(h.op("care.log")) == 1, r); os.remove(os.path.join(F, "startup.set.fail"))
    # ── 전후 비교 ──
    s1 = h.op("snap.take", {"name": "전"})["id"]; put("app.list", [APPS[0], {"id": "lm64|{2}", "name": "Beta 2.2 (64-bit)", "version": "2.2"}, {"id": "cu|N", "name": "New thing", "version": "1"}]); put("startup.list", [{"id": "hkcu|Fine", "name": "Fine", "cmd": "C:\\x\\fine.exe", "on": False}]); vols(55); time.sleep(1.1); r = h.op("snap.diff", {"a": s1}); G = {g["id"]: g for g in r["groups"]}
    check("a new version is a change, not a swap", [(c["from"], c["to"]) for c in G["app"]["changed"]] == [("2.1", "2.2")] and [c["name"] for c in G["app"]["added"]] == ["New thing"] and [c["name"] for c in G["app"]["removed"]] == ["Gamma"], G["app"]); check("startup turned off and one gone", G["startup"]["changed"][0]["to"] == "꺼짐" and G["startup"]["removed"][0]["name"] == "Gone"); check("space", r["vols"][0]["from"] - r["vols"][0]["to"] == 5 * GB and r["count"] == 5, r["count"]); s2 = h.op("snap.take", {"name": "후"})["id"]; r = h.op("snap.diff", {"a": s2, "b": s1}); check("order does not matter", r["a"]["name"] == "전" and r["count"] == 5); check("same thing: nothing", h.op("snap.diff", {"a": s2})["count"] == 0)
    [h.op("snap.take", {"name": str(i)}) for i in range(21)]; check("keeps twenty", len(h.op("snap.list")["items"]) == 20); check("bad id", h.op("snap.del", {"id": "../care"})["code"] == "gone")
    # ── 고장 예보 ──
    h.op("care.today"); r = h.op("care.forecast"); I = {x["id"]: x for x in r["items"]}; check("days are dates: from late in the evening to now is still 41", r["have"] == 41, r["have"]); check("a jump does not fool the trend", "2.0 GB" in I["vol:C:"]["text"] and "4주쯤" in I["vol:C:"]["text"], I["vol:C:"]["text"]); check("a steady drive gets no date", "눈에 띄게" in I["vol:D:"]["text"]); check("sectors that grow", "4개에서 12개" in I["realloc:Fake HDD#1"]["text"] and I["realloc:Fake HDD#1"]["note"]); check("no word on what did not change", "errors:Fake SSD#0" not in I); check("heat at the same load", "50°C" in I["heat"]["text"] and "60°C" in I["heat"]["text"], I.get("heat")); check("always with its basis", all(x["basis"] and x["sure"] in ("low", "mid", "high") for x in r["items"])); check("calm words", not any(w in json.dumps(r, ensure_ascii=False) for w in ("위험", "즉시", "경고", "당장")))
    # ── 연습 ──
    mk = lambda w, **k: h.op("rule.set", {"name": "r", "on": False, "when": w, "steps": [{"do": "notify", "text": ""}], **k})["id"]; before = len(did())
    r = h.op("auto.rehearse", {"id": mk({"on": "mem", "pct": 90, "mins": 5}, max=1)}); check("two spells of memory, the short spike is not one", r["act"] == 1 and r["rest"] == 1 and [z["body"] for z in r["hits"]] == ["95%", "95%"], r); check("at the right time", datetime.datetime.fromtimestamp(r["hits"][-1]["t"]).strftime("%H:%M") == "10:05", r["hits"])
    r = h.op("auto.rehearse", {"id": mk({"on": "disk", "vol": "C:", "pct": 80})}); check("drive rule on daily records", r["act"] == 1, r); hm = lambda t: datetime.datetime.fromtimestamp(t).strftime("%H:%M"); r = h.op("auto.rehearse", {"id": mk({"on": "time", "at": hm(y + 7200), "days": []})}); check("not while the PC was off", not any(datetime.date.fromtimestamp(z["t"]).isoformat() == k for z in r["hits"]) and "1번" in r["basis"], r)
    r = h.op("auto.rehearse", {"id": mk({"on": "proc.stop", "name": "a.exe"})}); check("says when it cannot", r["can"] is False and r["act"] == 0, r); check("a rehearsal does nothing", len(did()) == before and h.op("auto.log") == [])
    # ── 약속 ──
    w = Client(P + 10); w.auth("ticket", ticket=h.op("host.ticket")["ticket"]); st_, ws = w.ws("/ws/live"); ws_send(ws, '{"sub":["stats"]}')   # 보는 사람이 있으면 1초마다 돎
    vols(60); svc("running"); K = lambda i: next(x for x in h.op("promise.list")["items"] if x["id"] == i); mkp = lambda **k: h.op("promise.set", {"on": True, "max": 2, "steps": [{"do": "notify", "text": ""}], **k})["id"]
    room = mkp(kind="disk", vol="C:", gb=50, steps=[{"do": "scan"}, {"do": "notify", "text": ""}]); prn = mkp(kind="svc", svc="Broken", steps=[{"do": "svc", "name": "Broken"}]); hot = mkp(kind="temp", c=80, mins=2, steps=[{"do": "prog", "name": "game.exe", "act": "eco.on"}]); gone = mkp(kind="disk", vol="Z:", gb=1)
    check("kept", until(lambda: all(K(i).get("ok") for i in (room, prn, hot))), [K(i) for i in (room, prn, hot)]); check("cannot be measured is not broken", K(gone).get("ok") is None and "재지" in K(gone)["now"], K(gone)); n0 = len(did())
    vols(49); check("broken", until(lambda: K(room)["ok"] is False), K(room)); until(lambda: any("clean.junk" in x for x in did()[n0:])); al = lambda: [x for x in h.op("alert.list") if x["key"].startswith("promise:")]; check("tells once, with what could be cleared", until(lambda: len(al()) == 1) and "6.0 GB" in al()[0]["body"], al()); check("only measured, nothing deleted", [x.split(" ")[0] for x in did()[n0:]] == ["clean.junk"], did()[n0:])
    vols(51); time.sleep(2.5); check("a little room is not enough to flip back", K(room)["ok"] is False); vols(60); check("kept again", until(lambda: K(room)["ok"] is True)); check("in the log", {"약속이 깨졌습니다", "kept"} and [x["kind"] for x in h.op("auto.log") if x["id"] == room][:2] == ["promise", "promise"], h.op("auto.log")[:2])
    n0 = len(did()); svc("stopped"); check("service promise acts", until(lambda: any("svc.act" in x for x in did()[n0:]))); time.sleep(9); r = [x for x in did()[n0:] if "svc.act" in x]; check("at most twice an hour, then rests", len(r) == 2 and K(prn).get("rest", 0) > time.time(), (r, K(prn))); check("undo is there", K(prn)["last"]["undo"] is True); svc("running"); until(lambda: K(prn)["ok"]); r = h.op("fix.undo", {"id": K(prn)["last"]["id"]}); check("undo stops it again", json.loads(did()[-1].split(" ", 1)[1])["act"] == "stop", (r, did()[-1]))
    n0 = len(did()); put("stats", {"cpu": {"temp": 91}}); time.sleep(1.2); put("stats", {"cpu": {"temp": 50}}); time.sleep(3); check("a short peak is not a break", K(hot)["ok"] is True and len(did()) == n0); put("stats", {"cpu": {"temp": 50}, "gpu": [{"temp": 90}]}); check("graphics count too", until(lambda: any(x.startswith("step") for x in did()[n0:])), K(hot)); until(lambda: K(hot).get("last")); r = h.op("fix.undo", {"id": K(hot)["last"]["id"]}); check("program step undone", "eco.off" in did()[-1], did()[-1])
    r = h.op("auto.rehearse", {"promise": room}); check("promise rehearsed", r["can"] and r["act"] == 0, r); r = h.op("auto.rehearse", {"promise": hot}); check("temperature rehearsed", r["act"] == 1, r); check("off means off", h.op("promise.on", {"id": room, "on": False})["ok"]); n0 = len(did()); vols(10); time.sleep(3); check("nothing while off", not any("clean.junk" in x for x in did()[n0:])); vols(60); ws.close()
    # ── 다시 켜도 그대로 ──
    b4 = {x["id"]: (x["name"], x["kind"], x["on"]) for x in h.op("promise.list")["items"]}; nl = len(h.op("care.log")); h.close(); cfg = json.load(open(os.path.join(D, "config.json"), encoding="utf-8")); h = Real(P + 10, D, **{k: v for k, v in cfg.items() if k not in ("port", "wanPort", "alerts", "off")}); check("promises, history and days survive a restart", {x["id"]: (x["name"], x["kind"], x["on"]) for x in h.op("promise.list")["items"]} == b4 and len(h.op("care.log")) == nl and h.op("care.forecast")["have"] == 41, (h.op("care.forecast")["have"], len(h.op("care.log")), nl, [b4, h.op("promise.list")["items"]]))
    h.op("snap.daily", {"on": True}); check("daily snapshot", until(lambda: any(x["auto"] for x in h.op("snap.list")["items"]), 40)); lg = open(os.path.join(D, "rackup.log"), encoding="utf-8").read(); check("clean log", "care:" not in lg and "Exception" not in lg, lg[-500:])
finally: h.close(); shutil.rmtree(F, ignore_errors=True); shutil.rmtree(D, ignore_errors=True)
done()
