// 장면(차례대로 할 일)과 규칙(언제 → 무엇을), 0.9.2 부터: 실행 · 되돌리기 · 켜고 끄기 · 간단히 만들고 고치기 · 기록
package com.namulabs.rackup.ui

import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import org.json.JSONArray
import org.json.JSONObject

private fun copy(o: JSONObject) = JSONObject(o.toString())
private fun stepState(s: String) = when (s) { "ok" -> t("됨", "done"); "same" -> t("이미 그랬음", "already so"); "bad" -> t("안 됨", "failed"); "skip" -> t("건너뜀", "skipped"); "run" -> t("하는 중", "running"); "wait" -> t("기다리는 중", "waiting"); else -> s }
private class Edit(val rule: Boolean, val o: JSONObject)

@Composable
fun AutoPage(p: Pc, back: (() -> Unit)?) {
    var tab by rememberSaveable { mutableStateOf("scene") }; var running by remember { mutableStateOf(false) }; val s = rememberLoad(p, tick = p.autoTurn, every = if (running) 1500 else 0) { Hub.askObj(p, "auto.list") }; var edit by remember { mutableStateOf<Edit?>(null) }; val e = edit
    if (e != null) { Editor(p, e, s.value?.objs("scenes").orEmpty()) { edit = null; s.again() }; return }
    NowPage(t("장면과 규칙", "Scenes and rules"), p.name, back, full = true) {
        Row(Modifier.nowColumn().padding(horizontal = 16.dp)) { NowChips(listOfNotNull("scene" to t("장면", "Scenes"), "rule" to t("규칙", "Rules"), if (p.since("0.10.0")) "keep" to t("약속", "Promises") else null, "log" to t("기록", "History")), tab) { tab = it } }
        if (tab == "log") { Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).nowColumn().padding(16.dp)) { Logs(p) }; return@NowPage }
        if (tab == "keep") { Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).nowColumn().padding(16.dp), Arrangement.spacedBy(12.dp)) { Keeps(p) }; return@NowPage }
        Loaded(s) { o -> val can = o.yes("can"); running = o.objs("scenes").any { x -> x.optJSONObject("last")?.let { it.long("end") == 0L && it.long("t") > 0 } == true }
            Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).nowColumn().padding(16.dp), Arrangement.spacedBy(12.dp)) {
                if (tab == "scene") { val l = o.objs("scenes"); Sub(t("여러 일을 한 번에 차례대로 합니다.", "Does several things in a row with one tap.")); if (!o.yes("run")) NoRight(t("Now 앱", "Now apps")); if (l.isEmpty()) NowEmpty(t("아직 장면이 없습니다.", "No scenes yet.")); l.forEach { SceneCard(p, it, o.yes("run"), can) { edit = Edit(false, copy(it)) } }; if (can) NowBtn(t("장면 만들기", "New scene"), icon = Icons.Outlined.Add) { edit = Edit(false, obj("name" to "", "pin" to true, "stop" to false, "steps" to emptyList<Any>())) } }
                else { val l = o.objs("rules"); Sub(t("어떤 일이 생기면 PC 가 스스로 합니다. 휴대폰이 꺼져 있어도 됩니다.", "When something happens, the PC acts by itself, even if this phone is off.")); if (!can) NoRight(t("저절로 하는 일", "Automatic work")); if (l.isEmpty()) NowEmpty(t("아직 규칙이 없습니다.", "No rules yet.")); l.forEach { RuleCard(p, it, can) { edit = Edit(true, copy(it)) } }; if (can) NowBtn(t("규칙 만들기", "New rule"), icon = Icons.Outlined.Add) { edit = Edit(true, obj("name" to "", "on" to true, "tries" to 2, "max" to 3, "when" to obj("on" to "disk", "vol" to "", "pct" to 90), "steps" to emptyList<Any>())) } }
                Spacer(Modifier.height(16.dp))
            } }
    }
}
@Composable
private fun SceneCard(p: Pc, x: JSONObject, run: Boolean, can: Boolean, edit: () -> Unit) = NowBox {
    val steps = x.objs("steps"); val last = x.optJSONObject("last"); val busy = last != null && last.long("t") > 0 && last.long("end") == 0L; val id = x.str("id"); val l = LocalLook.current
    Body(x.str("name"), bold = true); Sub(steps.joinToString(" → ") { it.str("say") })
    if (last != null) { val bad = last.objs("steps").filter { it.str("state") == "bad" }; if (busy) Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) { NowDots(); Sub(if (last.yes("undoing")) t("되돌리는 중", "Undoing") else t("하는 중", "Running")) } else Sub(t("마지막 실행 ${Fmt.at(last.long("t"))}", "Last run ${Fmt.at(last.long("t"))}") + if (bad.isEmpty()) "" else t(" · 안 된 것: ", " · failed: ") + bad.joinToString { it.str("say") + it.str("note").let { n -> if (n.isEmpty()) "" else " ($n)" } }, color = if (bad.isEmpty()) l.sub else l.danger) }
    if (run || can) FlowRow(Modifier.padding(top = 6.dp), Arrangement.spacedBy(8.dp), Arrangement.spacedBy(8.dp)) {
        if (run) NowBtn(t("실행", "Run"), kind = Kind.FILL, icon = Icons.Outlined.PlayArrow, enabled = !busy) { val d = steps.filter { it.yes("danger") }; val go = { Act.run(p, "scene.run", obj("id" to id, "confirm" to true)) { p.autoTurn++ } }; if (d.isEmpty()) go() else Ui.ask = Ask(t("'${x.str("name")}' 을(를) 할까요?", "Run “${x.str("name")}”?"), t("이 장면에는 조심할 일이 있습니다:\n", "This scene includes:\n") + d.joinToString("\n") { "· " + it.str("say") }, t("실행", "Run"), true) { go() } }
        if (run && !busy && (last?.int("undo") ?: 0) > 0) NowBtn(t("되돌리기", "Undo")) { Ui.ask = Ask(t("'${x.str("name")}' 을(를) 되돌릴까요?", "Undo “${x.str("name")}”?"), t("이 장면이 켠 것은 끄고, 끈 것은 다시 켭니다. 비운 메모리처럼 되돌릴 수 없는 일은 그대로입니다.", "Closes what it started and starts what it closed. Things that cannot be undone, like freed memory, stay."), t("되돌리기", "Undo")) { Act.run(p, "scene.undo", obj("id" to id, "confirm" to true)) { p.autoTurn++ } } }
        if (can) NowBtn(t("고치기", "Edit"), kind = Kind.QUIET, onClick = edit)
    }
}
@Composable
private fun RuleCard(p: Pc, x: JSONObject, can: Boolean, edit: () -> Unit) = NowBox { val id = x.str("id"); val last = x.optJSONObject("last"); val rest = x.long("rest")
    NowToggle(x.str("name"), x.str("say"), x.yes("on"), if (x.yes("on")) p.admin else can) { v -> val go = { Act.run(p, "rule.on", obj("id" to id, "on" to v, "confirm" to true)) { p.autoTurn++ } }; if (v) Ui.ask = Ask(t("이 규칙을 켤까요?", "Turn on this rule?"), t("이제부터 PC 가 묻지 않고 합니다:\n", "From now on the PC does this without asking:\n") + x.objs("steps").joinToString("\n") { "· " + it.str("say") }, t("켜기", "Turn on")) { go() } else go() }
    Sub("→ " + x.objs("steps").joinToString(" → ") { it.str("say") }); if (rest > Hub.now) Sub(t("너무 자주 일어나 ${Fmt.at(rest)} 까지 쉽니다", "Paused until ${Fmt.at(rest)}: it fired too often"), color = LocalLook.current.warn); if (last != null && last.long("t") > 0) Sub(t("마지막 ${Fmt.at(last.long("t"))}", "Last ${Fmt.at(last.long("t"))}") + if (last.yes("ok")) t(" · 됨", " · done") else t(" · 안 됨", " · failed"))
    if (can) FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) { NowBtn(t("고치기", "Edit"), kind = Kind.QUIET, onClick = edit); NowBtn(t("한 번 해 보기", "Try it once"), kind = Kind.QUIET) { Ui.ask = Ask(t("지금 한 번 해 볼까요?", "Try it now?"), t("정말로 합니다:\n", "This really does it:\n") + x.objs("steps").joinToString("\n") { "· " + it.str("say") }, t("하기", "Do it"), true) { Act.run(p, "rule.test", obj("id" to id, "wait" to true)) { r -> p.autoTurn++; val st = ((r as? JSONObject)?.optJSONObject("last") ?: r as? JSONObject)?.objs("steps").orEmpty(); Ui.say = if (st.isEmpty()) t("해 보았습니다. 결과는 '기록'에 있습니다.", "Done. See “History” for the result.") else st.joinToString("\n") { it.str("say") + " · " + stepState(it.str("state")) } } } } }
}
@Composable
private fun Logs(p: Pc) { val s = rememberLoad(p, tick = p.autoTurn) { Hub.askList(p, "auto.log", obj("max" to 50)) }
    Loaded(s) { l -> if (l.isEmpty()) NowEmpty(t("아직 한 일이 없습니다.", "Nothing has run yet.")) else Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { l.forEach { x -> NowBox(pad = 14.dp) { Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) { Dot(if (x.yes("ok")) LocalLook.current.good else LocalLook.current.danger); Body(x.str("name"), Modifier.weight(1f), true); Sub(Fmt.at(x.long("t"))) }
        Sub(when (x.str("kind")) { "scene" -> t("장면", "Scene"); "undo" -> t("되돌리기", "Undo"); "rest" -> t("너무 잦아 쉼", "Paused: too often"); "promise" -> t("약속", "Promise"); else -> t("규칙", "Rule") } + " · " + x.str("why")); x.objs("steps").forEach { q -> Sub("· " + q.str("say") + " · " + stepState(q.str("state")) + (if (q.int("try") > 1) t(" (${q.int("try")}번째에)", " (try ${q.int("try")})") else "") + q.str("note").let { if (it.isEmpty()) "" else " · $it" }) } } } } } }

// ── 만들고 고치기 ──
private class Opt(val v: String, val name: String)
@Composable
private fun Pick(label: String, opts: List<Opt>, v: String, set: (String) -> Unit) { var open by remember { mutableStateOf(false) }; Column(verticalArrangement = Arrangement.spacedBy(4.dp)) { Sub(label); Box { NowBtn(opts.firstOrNull { it.v == v }?.name ?: v.ifEmpty { t("고르기", "Choose") }, icon = Icons.Outlined.ArrowDropDown) { open = true }; DropdownMenu(open, { open = false }, containerColor = LocalLook.current.surface) { opts.forEach { o -> DropdownMenuItem({ Text(o.name) }, { open = false; set(o.v) }) } } } } }
@Composable
private fun Num(label: String, unit: String, v: Int, range: IntRange, set: (Int) -> Unit) { var open by remember { mutableStateOf(false) }; Column(verticalArrangement = Arrangement.spacedBy(4.dp)) { Sub(label); NowBtn("$v $unit") { open = true } }; if (open) NumDialog(label, unit, v, range, { open = false }, set) }
private fun acts() = listOf(Opt("end", t("끝내기", "End")), Opt("suspend", t("잠시 멈추기", "Suspend")), Opt("resume", t("다시 움직이기", "Resume")), Opt("eco.on", t("효율 모드 켜기", "Efficiency mode on")), Opt("eco.off", t("효율 모드 끄기", "Efficiency mode off")), Opt("priority", t("우선순위", "Priority")), Opt("cpu", t("CPU 상한", "CPU limit")))

/** 화면에서 바로 바뀌게, 고친 값은 새 JSON 으로 갈아 끼움 */
@Composable
private fun Editor(p: Pc, e: Edit, scenes: List<JSONObject>, close: () -> Unit) {
    var name by remember { mutableStateOf(e.o.str("name")) }; var stop by remember { mutableStateOf(e.o.yes("stop")) }; var whenDo by remember { mutableStateOf(e.o.optJSONObject("when") ?: JSONObject()) }; var tries by remember { mutableIntStateOf(e.o.int("tries").coerceAtLeast(1)) }; var max by remember { mutableIntStateOf(e.o.int("max").coerceAtLeast(1)) }; val steps = remember { mutableStateListOf<JSONObject>().apply { addAll(e.o.objs("steps").map { copy(it) }) } }; var add by remember { mutableStateOf(false) }
    val ch = rememberLoad(p) { Hub.askObj(p, "auto.choices") }; val svcs = rememberLoad(p) { Hub.askList(p, "svc.list").map { Opt(it.str("name"), it.str("title").ifEmpty { it.str("name") }) }.sortedBy { it.name.lowercase() } }; val id = e.o.str("id"); androidx.activity.compose.BackHandler { close() }
    val c = ch.value; val pcs = c?.objs("pcs").orEmpty().filter { it.yes("can") || it.str("pc").isEmpty() }; val mine = pcs.firstOrNull { it.str("pc").isEmpty() }?.objs("apps").orEmpty(); val peers = c?.objs("peers").orEmpty()
    fun ready(x: JSONObject) = when (x.str("do")) { "app" -> x.str("app").isNotEmpty() && x.str("act").isNotEmpty(); "prog", "svc" -> x.str("name").isNotBlank() && x.str("act").isNotEmpty(); "scene" -> x.str("id").isNotEmpty(); "wake" -> x.str("pc").isNotEmpty(); else -> true }
    val okWhen = !e.rule || when (whenDo.str("on")) { "app.stop", "app.start" -> whenDo.str("app").isNotEmpty(); "proc.stop", "proc.start", "prog.cpu", "prog.mem", "svc.stop" -> whenDo.str("name").isNotBlank(); "time" -> whenDo.optJSONArray("days")?.length() != 0; else -> true }
    NowPage(if (id.isEmpty()) (if (e.rule) t("새 규칙", "New rule") else t("새 장면", "New scene")) else e.o.str("name"), p.name, close, dock = { NowDock {
        if (id.isNotEmpty()) NowBtn(t("지우기", "Delete"), kind = Kind.DANGER) { Ui.ask = Ask(t("'${e.o.str("name")}' 을(를) 지울까요?", "Delete “${e.o.str("name")}”?"), t("되돌릴 수 없습니다.", "This cannot be undone."), t("지우기", "Delete"), true) { Act.run(p, if (e.rule) "rule.del" else "scene.del", obj("id" to id)) { close() } } }
        NowBtn(t("저장", "Save"), kind = Kind.FILL, enabled = name.isNotBlank() && steps.isNotEmpty() && steps.all { ready(it) } && okWhen) {
            val a = obj("name" to name.trim(), "steps" to JSONArray(steps.map { s -> copy(s).apply { remove("say"); remove("danger") } })).apply { if (id.isNotEmpty()) put("id", id); if (e.rule) { put("when", whenDo); put("tries", tries); put("max", max); put("on", e.o.optBoolean("on", true)) } else { put("pin", e.o.yes("pin")); put("stop", stop) } }
            if (e.rule) Ui.ask = Ask(t("규칙을 저장할까요?", "Save this rule?"), t("켜 둔 규칙은 PC 가 묻지 않고 합니다.", "While it is on, the PC does this without asking."), t("저장", "Save")) { Act.run(p, "rule.set", a.put("confirm", true)) { close() } } else Act.run(p, "scene.set", a.put("confirm", true)) { close() }
        } } }) {
        NowField(name, { name = it.take(40) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("이름", "Name")) }); ch.error?.let { Sub(it, color = LocalLook.current.danger) }
        if (e.rule) NowSection(t("언제", "When")) { When(whenDo, mine, svcs.value.orEmpty(), peers) { whenDo = it } }
        NowSection(t("할 일", "Do this")) {
            if (steps.isEmpty()) Sub(t("아직 없습니다. 아래에서 더하세요.", "Nothing yet. Add a step below."))
            steps.forEachIndexed { i, x -> key(i, steps.size) { NowBox(pad = 12.dp) {
                Row(verticalAlignment = Alignment.CenterVertically) { Body("${i + 1}. " + kindName(x.str("do")), Modifier.weight(1f), true); IconBtn(Icons.Outlined.KeyboardArrowUp, t("위로", "Move up"), i > 0) { steps.add(i - 1, steps.removeAt(i)) }; IconBtn(Icons.Outlined.KeyboardArrowDown, t("아래로", "Move down"), i < steps.size - 1) { steps.add(i + 1, steps.removeAt(i)) }; IconBtn(Icons.Outlined.Close, t("빼기", "Remove")) { steps.removeAt(i) } }
                Step(x, pcs, svcs.value.orEmpty(), peers, scenes) { steps[i] = it }
            } } }
            Box { NowBtn(t("할 일 더하기", "Add a step"), icon = Icons.Outlined.Add) { add = true }; DropdownMenu(add, { add = false }, containerColor = LocalLook.current.surface) { listOfNotNull(if (p.apps && mine.isNotEmpty()) "app" else null, if (p.since("0.9.3")) "prog" else null, "mem", "svc", if (peers.any { it.yes("wake") }) "wake" else null, "wait", "notify", if (e.rule && scenes.isNotEmpty()) "scene" else null).forEach { k -> DropdownMenuItem({ Text(kindName(k)) }, { add = false; steps += fresh(k) }) } } }
        }
        if (e.rule) NowSection(t("한계", "Limits")) { FlowRow(horizontalArrangement = Arrangement.spacedBy(16.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { Num(t("안 되면 다시", "Tries"), t("번까지", "times"), tries, 1..5) { tries = it }; Num(t("한 시간에", "Per hour"), t("번까지", "times"), max, 1..60) { max = it } } }
        else NowToggle(t("하나라도 안 되면 멈추기", "Stop if a step fails"), null, stop) { stop = it }
    }
}
private fun kindName(k: String) = when (k) { "app" -> t("Now 앱에 시키기", "Now app"); "prog" -> t("프로그램 다루기", "Program"); "mem" -> t("메모리 비우기", "Free memory"); "svc" -> t("서비스 켜기", "Start a service"); "wake" -> t("PC 깨우기", "Wake a PC"); "wait" -> t("기다리기", "Wait"); "notify" -> t("알리기", "Notify"); "scene" -> t("장면 하기", "Run a scene"); else -> k }
private fun fresh(k: String) = when (k) { "prog" -> obj("do" to k, "name" to "", "act" to "eco.on"); "mem" -> obj("do" to k, "level" to "light"); "svc" -> obj("do" to k, "name" to "", "act" to "start"); "wait" -> obj("do" to k, "secs" to 5); "notify" -> obj("do" to k, "text" to ""); "app" -> obj("do" to k, "pc" to "", "app" to "", "act" to ""); else -> obj("do" to k) }

@Composable
private fun Step(x: JSONObject, pcs: List<JSONObject>, svcs: List<Opt>, peers: List<JSONObject>, scenes: List<JSONObject>, set: (JSONObject) -> Unit) {
    fun with(vararg kv: Pair<String, Any?>) = set(copy(x).apply { kv.forEach { (k, v) -> if (v == null) remove(k) else put(k, v) } })
    FlowRow(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { when (x.str("do")) {
        "app" -> { if (pcs.size > 1) Pick("PC", pcs.map { Opt(it.str("pc"), it.str("name")) }, x.str("pc")) { with("pc" to it, "app" to "", "act" to "") }; val apps = pcs.firstOrNull { it.str("pc") == x.str("pc") }?.objs("apps").orEmpty(); Pick(t("앱", "App"), apps.map { Opt(it.str("id"), it.str("name")) }, x.str("app")) { with("app" to it, "act" to "") }; val a = apps.firstOrNull { it.str("id") == x.str("app") }; if (a != null) Pick(t("무엇을", "Action"), a.objs("acts").map { Opt(it.str("id"), it.str("label")) }, x.str("act")) { with("act" to it) } }
        "prog" -> { NowField(x.str("name"), { with("name" to it.trim()) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("프로그램 파일 이름", "Program file name")) }, placeholder = { Text("game.exe") }); Pick(t("무엇을", "Action"), acts(), x.str("act")) { a -> with("act" to a, "level" to if (a == "priority") "below" else null, "pct" to if (a == "cpu") 30 else null) }; if (x.str("act") == "priority") Pick(t("우선순위", "Priority"), LEVELS.map { Opt(it, level(it)) }, x.str("level")) { with("level" to it) }; if (x.str("act") == "cpu") Num(t("CPU 상한", "CPU limit"), "%", x.int("pct"), 0..99) { with("pct" to it) } }
        "mem" -> Pick(t("얼마나", "How much"), listOf("apps", "light", "standby", "all").map { Opt(it, memLevel(it)) }, x.str("level")) { with("level" to it) }
        "svc" -> { Pick(t("서비스", "Service"), svcs, x.str("name")) { with("name" to it) }; Pick(t("무엇을", "Action"), listOf(Opt("start", t("켜기", "Start")), Opt("restart", t("다시 켜기", "Restart"))), x.str("act")) { with("act" to it) } }
        "wake" -> Pick("PC", peers.filter { it.yes("wake") }.map { Opt(it.str("id"), it.str("name")) }, x.str("pc")) { with("pc" to it) }
        "wait" -> Num(t("얼마나", "How long"), t("초", "s"), x.int("secs"), 1..3600) { with("secs" to it) }
        "notify" -> NowField(x.str("text"), { with("text" to it.take(200)) }, Modifier.fillMaxWidth(), label = { Text(t("알릴 말 (비워도 됨)", "Text (may be empty)")) })
        "scene" -> Pick(t("장면", "Scene"), scenes.map { Opt(it.str("id"), it.str("name")) }, x.str("id")) { with("id" to it) }
        else -> Sub(x.str("say"))
    } }
}
@Composable
private fun When(w: JSONObject, mine: List<JSONObject>, svcs: List<Opt>, peers: List<JSONObject>, set: (JSONObject) -> Unit) {
    fun with(vararg kv: Pair<String, Any?>) = set(copy(w).apply { kv.forEach { (k, v) -> if (v == null) remove(k) else put(k, v) } })
    val on = w.str("on")
    val kinds = listOfNotNull(if (mine.isNotEmpty()) Opt("app.stop", t("Now 앱이 꺼지면", "A Now app closes")) else null, if (mine.isNotEmpty()) Opt("app.start", t("Now 앱이 켜지면", "A Now app starts")) else null, Opt("proc.stop", t("다른 프로그램이 꺼지면", "Another program closes")), Opt("proc.start", t("다른 프로그램이 켜지면", "Another program starts")), Opt("prog.cpu", t("프로그램이 CPU 를 많이 쓰면", "A program uses a lot of CPU")), Opt("prog.mem", t("프로그램이 메모리를 많이 쓰면", "A program uses a lot of memory")), Opt("svc.stop", t("서비스가 멈추면", "A service stops")), Opt("disk", t("드라이브가 차면", "A drive fills up")), Opt("mem", t("메모리가 계속 많으면", "Memory stays high")), Opt("cpu", t("CPU 가 계속 바쁘면", "The CPU stays busy")), if (peers.isNotEmpty()) Opt("peer", t("다른 PC 의 상태가 바뀌면", "Another PC changes state")) else null, Opt("pc", t("이 PC 가 켜지면", "This PC comes up")), Opt("time", t("정한 시각에", "At a set time")))
    if (on == "app.field") { Sub(t("앱이 알려 주는 상태를 보는 규칙입니다. 이 조건은 PC 에서만 고칠 수 있고, 여기서 저장해도 그대로 남습니다.", "This rule watches a value an app reports. Its condition can only be edited on the PC and stays as it is when you save here.")); return }
    FlowRow(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Pick(t("무슨 일이 생기면", "What happens"), kinds, on) { k -> set(when (k) { "app.stop" -> obj("on" to k, "app" to "", "crash" to true); "app.start" -> obj("on" to k, "app" to ""); "proc.stop", "proc.start", "svc.stop" -> obj("on" to k, "name" to ""); "prog.cpu" -> obj("on" to k, "name" to "", "pct" to 30, "mins" to 5); "prog.mem" -> obj("on" to k, "name" to "", "mb" to 2048, "mins" to 5); "disk" -> obj("on" to k, "vol" to "", "pct" to 90); "cpu", "mem" -> obj("on" to k, "pct" to 90, "mins" to 5); "peer" -> obj("on" to k, "pc" to "", "state" to "off"); "pc" -> obj("on" to k, "state" to "any"); else -> obj("on" to k, "at" to "23:00", "days" to (0..6).toList()) }) }
        if (on.startsWith("app.")) Pick(t("앱", "App"), mine.map { Opt(it.str("id"), it.str("name")) }, w.str("app")) { with("app" to it) }
        if (on == "app.stop") NowToggle(t("갑자기 꺼졌을 때만", "Only when it crashes"), t("직접 끈 것은 빼고", "Not when it is closed normally"), w.yes("crash")) { with("crash" to it) }
        if (on.startsWith("proc.") || on.startsWith("prog.")) NowField(w.str("name"), { with("name" to it.trim()) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("프로그램 파일 이름", "Program file name")) }, placeholder = { Text("notepad.exe") })
        if (on == "svc.stop") Pick(t("서비스", "Service"), svcs, w.str("name")) { with("name" to it) }
        if (on == "disk") NowField(w.str("vol"), { with("vol" to it.trim().uppercase().take(2)) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("드라이브 (비우면 아무 드라이브)", "Drive (empty = any)")) }, placeholder = { Text("D:") })
        if (on in setOf("disk", "cpu", "mem", "prog.cpu")) Num(t("이만큼 넘으면", "Above"), "%", w.int("pct"), 1..100) { with("pct" to it) }; if (on == "prog.mem") Num(t("이만큼 넘으면", "Above"), "MB", w.int("mb"), 10..1_048_576) { with("mb" to it) }; if (on in setOf("cpu", "mem", "prog.cpu", "prog.mem")) Num(t("얼마나 이어지면", "For"), t("분", "min"), w.int("mins"), 0..1440) { with("mins" to it) }
        if (on == "peer") { Pick("PC", listOf(Opt("", t("아무 PC", "Any PC"))) + peers.map { Opt(it.str("id"), it.str("name")) }, w.str("pc")) { with("pc" to it) }; Pick(t("상태", "State"), listOf(Opt("off", t("꺼지거나 응답이 없으면", "goes off or silent")), Opt("on", t("켜지면", "comes on")), Opt("restart", t("다시 시작하면", "restarts")), Opt("sleep", t("절전에 들어가면", "sleeps")), Opt("app", t("RackUp 만 꺼지면", "closes RackUp"))), w.str("state")) { with("state" to it) } }
        if (on == "pc") Pick(t("어떻게", "How"), listOf(Opt("any", t("언제든", "Any time")), Opt("on", t("꺼져 있다가", "After being off")), Opt("restart", t("다시 시작한 뒤", "After a restart")), Opt("lost", t("갑자기 꺼진 뒤", "After a sudden power loss"))), w.str("state")) { with("state" to it) }
        if (on == "time") { val (h, m) = w.str("at").split(':').let { (it.getOrNull(0)?.toIntOrNull() ?: 23) to (it.getOrNull(1)?.toIntOrNull() ?: 0) }; fun at(a: Int, b: Int) { with("at" to "%02d:%02d".format(java.util.Locale.ROOT, a, b)) }; Num(t("시", "Hour"), t("시", "h"), h, 0..23) { at(it, m) }; Num(t("분", "Minute"), t("분", "min"), m, 0..59) { at(h, it) }
            val days = w.optJSONArray("days").nums().mapNotNull { it?.toInt() }; Column { Sub(t("요일", "Days")); FlowRow(horizontalArrangement = Arrangement.spacedBy(4.dp)) { listOf(t("일", "Sun"), t("월", "Mon"), t("화", "Tue"), t("수", "Wed"), t("목", "Thu"), t("금", "Fri"), t("토", "Sat")).forEachIndexed { i, n -> Row(verticalAlignment = Alignment.CenterVertically) { NowCheck(i in days, { v -> with("days" to JSONArray((if (v) days + i else days - i).sorted())) }); Text(n, color = LocalLook.current.text) } } } } }
    }
}
