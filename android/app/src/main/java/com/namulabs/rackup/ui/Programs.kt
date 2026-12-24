// PC 의 프로그램(0.9.3 부터): 앱마다 묶은 목록 · 닫기/끝내기/멈춤/상한 · 되돌리기 · 늘 지킬 것 · 지켜볼 것 · 쓴 양
package com.namulabs.rackup.ui

import android.graphics.BitmapFactory
import android.util.Base64
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.*
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*
import org.json.JSONObject
import java.util.Locale

private fun f1(v: Double) = "%.1f%%".format(Locale.ROOT, v)
fun level(s: String) = when (s) { "idle" -> t("아주 낮음", "Lowest"); "below" -> t("낮음", "Low"); "normal" -> t("보통", "Normal"); "above" -> t("높음", "High"); "high" -> t("아주 높음", "Highest"); else -> s }
val LEVELS = listOf("idle", "below", "normal", "above", "high")

/** 그 PC 에서 받은 프로그램 그림. 한 번 받으면 바뀌지 않음 */
private object Pics { val map = mutableStateMapOf<String, ImageBitmap>(); private val asked = HashSet<String>()
    suspend fun want(p: Pc, ids: List<String>) { val l = synchronized(asked) { ids.filter { asked.add(p.id + it) } }; for (x in l.chunked(80)) try { val o = Hub.askObj(p, "prog.icons", obj("ids" to x)); val got = withContext(Dispatchers.Default) { x.mapNotNull { id -> val s = o.str(id).substringAfter("base64,", ""); if (s.isEmpty() || s.length > 200_000) null else runCatching { val b = Base64.decode(s, 0); BitmapFactory.decodeByteArray(b, 0, b.size).asImageBitmap() }.getOrNull()?.let { (p.id + id) to it } } }; map.putAll(got) } catch (e: Throwable) { synchronized(asked) { x.forEach { asked.remove(p.id + it) } }; if (e is CancellationException) throw e } } }
@Composable private fun Pic(p: Pc, id: String) { val b = Pics.map[p.id + id]; if (b != null) Image(b, null, Modifier.size(32.dp)) else Box(Modifier.size(32.dp), Alignment.Center) { Icon(Icons.Outlined.Window, null, tint = LocalLook.current.sub) } }

/** 숫자 하나 묻기 */
@Composable
fun NumDialog(title: String, unit: String, first: Int, range: IntRange, close: () -> Unit, done: (Int) -> Unit) { var v by remember { mutableStateOf("$first") }; val n = v.toIntOrNull(); val ok = n != null && n in range
    AlertDialog(close, { NowBtn(t("확인", "OK"), kind = Kind.FILL, enabled = ok) { close(); done(n!!) } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) }, title = { Text(title, fontSize = androidx.compose.ui.unit.TextUnit(20f, androidx.compose.ui.unit.TextUnitType.Sp)) }, text = { Column(verticalArrangement = Arrangement.spacedBy(6.dp)) { NowField(v, { x -> v = x.filter { it.isDigit() }.take(7) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(unit) }, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number)); Sub("${range.first} ~ ${range.last}") } }, containerColor = LocalLook.current.surface) }

@Composable
fun Programs(p: Pc, back: (() -> Unit)?) {
    var tab by rememberSaveable { mutableStateOf("now") }; val s = rememberLoad(p, tick = p.progTurn, every = 2000) { Hub.askObj(p, "prog.list") }; var last by remember(p) { mutableStateOf<JSONObject?>(null) }; s.value?.let { last = it }; val o = last
    val n = o?.objs("apps")?.size
    NowPage(t("프로그램", "Programs"), if (n == null) p.name else t("${n}개 실행 중", "$n running"), back, full = true) {
        Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(8.dp)) { Row(Modifier.horizontalScroll(rememberScrollState())) { NowChips(listOf("now" to t("지금", "Now"), "always" to t("늘 지킬 것", "Always"), "watch" to t("지켜볼 것", "Watch list"), "use" to t("쓴 양", "Use")), tab) { tab = it } } }
        if (o == null) { Loaded(s) { }; return@NowPage }
        when (tab) { "now" -> NowTab(p, o) { s.again() }; "always" -> AlwaysTab(p, o) { s.again() }; "watch" -> WatchTab(p, o) { s.again() }; else -> UseTab(p, o) }
    }
}
/** 이 휴대폰에 프로그램 다루기 권한이 없을 때 */
@Composable fun NoRight(what: String) = Sub(t("여기서는 보기만 됩니다. $what 권한은 그 PC 앞에서 RackUp 의 '기기와 접속'을 열어 켤 수 있습니다.", "You can only look here. The “$what” permission is given at that PC, in RackUp under “Devices and sessions”."))
private fun right() = t("프로그램 다루기", "Manage programs")

@Composable
private fun NowTab(p: Pc, o: JSONObject, again: () -> Unit) {
    var find by rememberSaveable { mutableStateOf("") }; var kind by rememberSaveable { mutableStateOf("app") }; var sort by rememberSaveable { mutableStateOf("cpu") }; var open by rememberSaveable { mutableStateOf<String?>(null) }; var undos by remember { mutableStateOf(false) }
    val apps = o.objs("apps"); val can = o.yes("can"); LaunchedEffect(apps.size, p) { Pics.want(p, apps.map { it.str("id") }) }
    // 순서는 6초마다만 바꿈: 누르려는 줄이 도망가지 않게
    var order by remember { mutableStateOf<Map<String, Int>>(emptyMap()) }; val latest by rememberUpdatedState(apps); val state = rememberLazyListState()
    LaunchedEffect(sort) { while (true) { if (!state.isScrollInProgress && open == null) order = latest.sortedByDescending { when (sort) { "cpu" -> it.dbl("cpu") * 1e12 + it.long("mem"); "mem" -> it.dbl("mem"); else -> it.dbl("io") * 1e6 + it.dbl("mem") / 1e6 } }.mapIndexed { i, x -> x.str("id") to i }.toMap(); delay(6000) } }
    val l = apps.filter { a -> if (find.isNotBlank()) a.str("name").contains(find, true) || a.str("exe").contains(find, true) else a.str("kind") == kind }.sortedBy { order[it.str("id")] ?: 9999 }
    LazyColumn(Modifier.fillMaxSize().padding(top = 8.dp), state, PaddingValues(bottom = 24.dp)) {
        item { Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(8.dp)) { Search(find, t("프로그램 이름", "Program name")) { find = it }; if (find.isBlank()) NowChips(listOf("app" to t("창이 있는 것", "With a window"), "bg" to t("뒤에서 도는 것", "Background"), "win" to "Windows"), kind) { kind = it }; NowChips(listOf("cpu" to "CPU", "mem" to t("메모리", "Memory"), "io" to t("디스크", "Disk")), sort) { sort = it }
            if (!can) NoRight(right()); val u = o.objs("undo"); if (can && u.isNotEmpty()) NowBox(pad = 12.dp) { Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Sub(t("방금 바꾼 것", "Last change")); Body(u[0].str("text"), max = 2) }; NowBtn(t("되돌리기", "Undo")) { undo(p, u[0]) }; if (u.size > 1) NowBtn(t("${u.size}개", "All ${u.size}"), kind = Kind.QUIET) { undos = true } } } } }
        if (l.isEmpty()) item { NowEmpty(t("해당하는 프로그램이 없습니다.", "No matching programs.")) }
        items(l, key = { it.str("id") }) { a -> val c = a.dbl("cpu"); Column(Modifier.nowColumn()) { Line({ open = a.str("id") }) { Pic(p, a.str("id")); Column(Modifier.weight(1f)) { Body(a.str("name").ifEmpty { a.str("exe") } + if (a.int("n") > 1) " × ${a.int("n")}" else "", max = 1, bold = true)
            Sub((listOfNotNull(if (a.int("paused") > 0) t("멈춰 둠", "Suspended") else null, if (a.int("limit") > 0) "CPU ≤ ${a.int("limit")}%" else null, if (a.optJSONObject("rule") != null || a.has("ram") && !a.isNull("ram")) t("늘 지킬 것 있음", "Has a standing setting") else null) + a.str("exe")).joinToString(" · "), max = 1) }
            Column(horizontalAlignment = Alignment.End) { Body(f1(c), color = if (c >= 50) LocalLook.current.warn else LocalLook.current.text); Sub(if (sort == "io") Fmt.rate(a.long("io")) else Fmt.size(a.long("mem"))) } }; HorizontalDivider(Modifier.padding(horizontal = 16.dp), color = LocalLook.current.line) } }
    }
    val a = apps.firstOrNull { it.str("id") == open }; if (open != null && a == null) LaunchedEffect(open) { delay(1500); open = null }; if (a != null) ProgSheet(p, o, a, again) { open = null }
    if (undos) Sheet(t("되돌리기", "Undo"), { undos = false }) { Sub(t("바꾸기 전 값으로 돌립니다. 이미 꺼진 프로그램은 건너뜁니다.", "Puts back the earlier values. Programs that closed meanwhile are skipped.")); o.objs("undo").forEach { u -> Row(Modifier.padding(vertical = 4.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Body(u.str("text")); Sub(Fmt.at(u.long("t")) + " · " + u.str("who")) }; NowBtn(t("되돌리기", "Undo")) { undo(p, u) } } } }
}
private fun undo(p: Pc, u: JSONObject) = Act.run(p, "prog.undo", obj("id" to u.str("id"))) { r -> val o = r as? JSONObject; p.progTurn++; if (o != null && o.int("done") == 0) Ui.say = o.str("why").ifEmpty { t("그 프로그램이 이미 꺼져서 되돌릴 것이 없습니다.", "That program already closed, so there is nothing to undo.") } }
private fun told(p: Pc, r: Any?) { p.progTurn++; val o = r as? JSONObject ?: return; val w = o.str("why"); if (w.isNotEmpty()) Ui.say = w }

@Composable
private fun ProgSheet(p: Pc, all: JSONObject, a: JSONObject, again: () -> Unit, close: () -> Unit) {
    val id = a.str("id"); val name = a.str("name").ifEmpty { a.str("exe") }; val s = rememberLoad(id, tick = p.progTurn, every = 4000) { Hub.askObj(p, "prog.detail", obj("id" to id)) }; var d by remember(id) { mutableStateOf<JSONObject?>(null) }; s.value?.let { d = it }; val ps = d?.objs("procs").orEmpty()
    var ask by remember { mutableStateOf("") }; var more by remember { mutableStateOf(false) }; val can = all.yes("can"); val cores = all.int("cores").coerceAtLeast(1)
    fun act(what: String, vararg kv: Pair<String, Any?>) = Act.run(p, "prog.act", obj("id" to id, "act" to what, *kv)) { told(p, it) }
    Sheet(name, close, true) {
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) { Pic(p, id); Column { Sub(a.str("exe") + if (a.int("n") > 1) t(" · 프로세스 ${a.int("n")}개", " · ${a.int("n")} processes") else ""); if (a.str("company").isNotEmpty()) Sub(a.str("company")) } }
        KV(t("지금", "Now"), "CPU ${f1(a.dbl("cpu"))} · " + t("메모리 ", "memory ") + Fmt.size(a.long("mem")) + t(" · 디스크 ", " · disk ") + Fmt.rate(a.long("io")) + if (a.dbl("gpu") > 0) " · GPU " + Fmt.pct(a.dbl("gpu")) else ""); if (a.int("conns") > 0) KV(t("열린 연결", "Connections"), t("${a.int("conns")}개", "${a.int("conns")}")); KV(t("켜진 때", "Started"), Fmt.at(a.long("since"))); KV(t("위치", "Location"), d?.str("path") ?: "")
        d?.objs("startup")?.forEach { x -> KV(t("로그인할 때", "At sign-in"), x.str("name") + if (x.yes("on")) t(" · 켜짐", " · on") else t(" · 꺼짐", " · off")) }
        val why = a.str("why"); if (why.isNotEmpty()) { Sub(why); return@Sheet }; if (!can) { NoRight(right()); return@Sheet }
        FlowRow(Modifier.padding(top = 6.dp), Arrangement.spacedBy(8.dp), Arrangement.spacedBy(8.dp)) {
            if (a.str("kind") == "app") NowBtn(t("닫기", "Close")) { Act.sure(p, t("$name 을(를) 닫을까요?", "Close $name?"), t("창의 X 를 누른 것과 같습니다. 저장할 것이 있으면 그 프로그램이 PC 화면에서 물어봅니다.", "Same as clicking the X of its window. If something is unsaved, it asks on the PC's screen."), t("닫기", "Close"), "prog.act", obj("id" to id, "act" to "close")) { told(p, it); close() } }
            NowBtn(t("끝내기", "End"), kind = Kind.DANGER) { Act.sure(p, t("$name 을(를) 끝낼까요?", "End $name?"), t("프로세스 ${a.int("n")}개를 모두 끝냅니다. 저장하지 않은 내용은 사라지고 되돌릴 수 없습니다.", "Ends all ${a.int("n")} processes. Unsaved work is lost and this cannot be undone."), t("끝내기", "End"), "prog.act", obj("id" to id, "act" to "end")) { told(p, it); close() } }
            val paused = a.int("paused") > 0; NowBtn(if (paused) t("다시 움직이기", "Resume") else t("잠시 멈추기", "Suspend")) { act(if (paused) "resume" else "suspend") }
        }
        val eco = ps.isNotEmpty() && ps.all { it.yes("eco") }; NowToggle(t("효율 모드", "Efficiency mode"), t("전기를 덜 쓰는 대신 느려집니다", "Uses less power but runs slower"), eco, ps.isNotEmpty()) { act(if (it) "eco.on" else "eco.off") }
        Body(t("우선순위", "Priority"), bold = true); NowChips(LEVELS.map { it to level(it) }, ps.map { it.str("priority") }.distinct().singleOrNull() ?: "") { act("priority", "level" to it) }
        Body(t("CPU 상한", "CPU limit"), bold = true); val lim = a.int("limit"); NowChips(listOf("0" to t("없음", "None"), "10" to "10%", "25" to "25%", "50" to "50%", "x" to if (lim !in setOf(0, 10, 25, 50)) "$lim%" else t("직접", "Other")), if (lim in setOf(0, 10, 25, 50)) "$lim" else "x") { if (it == "x") ask = "cpu" else act("cpu", "pct" to it.toInt()) }
        Body(t("메모리 상한 (프로세스마다)", "Memory limit (per process)"), bold = true); FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { listOf(512, 1024, 2048).forEach { NowBtn(Fmt.size(it.toLong() shl 20)) { act("mem", "mb" to it) } }; NowBtn(t("직접", "Other")) { ask = "mem" }; NowBtn(t("풀기", "Remove")) { act("mem", "mb" to 0) } }
        val full = ps.firstOrNull()?.str("all") ?: ""; if (full.length in 1..15 && cores > 1) { val now = ps.map { it.str("cores") }.distinct().singleOrNull()?.toLongOrNull(16)?.countOneBits() ?: 0; val all = full.toLong(16); val total = all.countOneBits(); Body(t("쓸 코어", "Cores"), bold = true); NowChips(listOf(total, total / 2, total / 4, 1).filter { it > 0 }.distinct().map { "$it" to if (it == total) t("모두 ($it)", "All ($it)") else t("${it}개", "$it") }, "$now") { v -> var left = v.toInt(); var m = 0L; for (i in 0 until 63) if (left > 0 && all shr i and 1L == 1L) { m = m or (1L shl i); left-- }; act("cores", "mask" to m.toString(16).uppercase()) } }
        if (all.yes("always")) FlowRow(Modifier.padding(top = 6.dp), Arrangement.spacedBy(8.dp), Arrangement.spacedBy(8.dp)) { NowBtn(t("늘 지킬 것", "Always")) { ask = "always" }; NowBtn(t("지켜보기", "Watch")) { ask = "watch" } }
        if (ps.size > 1) { NowBtn(if (more) t("프로세스 접기", "Hide processes") else t("프로세스 ${ps.size}개 보기", "Show ${ps.size} processes"), kind = Kind.QUIET) { more = !more }; if (more) ps.sortedByDescending { it.long("mem") }.forEach { x -> Row { Body("PID ${x.int("pid")}", Modifier.weight(1f)); Sub(f1(x.dbl("cpu")) + " · " + Fmt.size(x.long("mem"))) } } }
    }
    when (ask) { "cpu" -> NumDialog(t("CPU 상한", "CPU limit"), t("PC 전체의 몇 %", "% of the whole PC"), lim(a), 1..99, { ask = "" }) { act("cpu", "pct" to it) }; "mem" -> NumDialog(t("메모리 상한", "Memory limit"), "MB", 1024, 10..1_048_576, { ask = "" }) { act("mem", "mb" to it) }
        "always" -> AlwaysSheet(p, a.str("exe"), all.objs("rules").firstOrNull { it.str("exe").equals(a.str("exe"), true) }, again) { ask = "" }; "watch" -> WatchSheet(p, a.str("exe"), all.objs("watch").firstOrNull { it.str("exe").equals(a.str("exe"), true) }, again) { ask = "" } }
}
private fun lim(a: JSONObject) = a.int("limit").let { if (it > 0) it else 30 }

// ── 늘 지킬 것 ──
fun ruleText(r: JSONObject) = listOfNotNull(if (r.yes("block")) t("켜지지 못하게 막음", "Not allowed to run") else null, r.str("priority").takeIf { it.isNotEmpty() }?.let { t("우선순위 ", "Priority ") + level(it) }, if (r.yes("eco")) t("효율 모드", "Efficiency mode") else null, if (r.int("cpu") > 0) "CPU ≤ ${r.int("cpu")}%" else null, r.str("cores").toLongOrNull(16)?.let { t("코어 ${it.countOneBits()}개", "${it.countOneBits()} cores") }).joinToString(" · ")
@Composable
private fun AlwaysTab(p: Pc, o: JSONObject, again: () -> Unit) {
    var open by remember { mutableStateOf<String?>(null) }; var add by remember { mutableStateOf(false) }; val l = o.objs("rules"); val ok = o.yes("always")
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).nowColumn().padding(16.dp), Arrangement.spacedBy(10.dp)) {
        Sub(t("그 이름의 프로그램이 켜질 때마다 PC 가 저절로 겁니다. 빼면 원래대로 돌려놓습니다.", "The PC applies these each time a program with that name starts. Removing one puts things back.")); if (!ok) NoRight(t("저절로 하는 일", "Automatic work") + " + " + right())
        if (l.isEmpty()) NowEmpty(t("아직 없습니다.", "None yet.")); l.forEach { r -> NowBox(onClick = if (ok) ({ open = r.str("exe") }) else null, pad = 14.dp) { Body(r.str("exe"), bold = true); Sub(ruleText(r)); r.optJSONObject("last")?.let { x -> Sub(t("마지막으로 건 때 ${Fmt.at(x.long("t"))}", "Last applied ${Fmt.at(x.long("t"))}") + if (x.yes("ok")) "" else t(" · 일부 실패", " · partly failed")) } } }
        if (ok) NowBtn(t("더하기", "Add"), icon = Icons.Outlined.Add) { add = true }
    }
    if (add) InputDialog(t("프로그램 파일 이름", "Program file name"), "", t("다음", "Next"), "game.exe", { add = false }) { open = it }
    open?.let { e -> AlwaysSheet(p, e, l.firstOrNull { it.str("exe").equals(e, true) }, again) { open = null } }
}
@Composable
private fun AlwaysSheet(p: Pc, exe: String, r: JSONObject?, again: () -> Unit, close: () -> Unit) {
    var pri by remember { mutableStateOf(r?.str("priority") ?: "") }; var eco by remember { mutableStateOf(r?.yes("eco") == true) }; var cpu by remember { mutableIntStateOf(r?.int("cpu") ?: 0) }; var block by remember { mutableStateOf(r?.yes("block") == true) }; var num by remember { mutableStateOf(false) }
    Sheet(exe, close) {
        Sub(t("이 이름의 프로그램이 켜질 때마다", "Each time a program with this name starts"))
        if (!block) { Body(t("우선순위", "Priority"), bold = true); NowChips(listOf("" to t("그대로", "Leave")) + LEVELS.map { it to level(it) }, pri) { pri = it }; NowToggle(t("효율 모드", "Efficiency mode"), null, eco) { eco = it }; Body(t("CPU 상한", "CPU limit"), bold = true); NowChips(listOf("0" to t("없음", "None"), "10" to "10%", "25" to "25%", "50" to "50%", "x" to if (cpu in setOf(0, 10, 25, 50)) t("직접", "Other") else "$cpu%"), if (cpu in setOf(0, 10, 25, 50)) "$cpu" else "x") { if (it == "x") num = true else cpu = it.toInt() } }
        NowToggle(t("켜지지 못하게 막기", "Do not let it run"), t("켜지자마자 끝냅니다", "Ended as soon as it starts"), block) { block = it }
        FlowRow(Modifier.padding(top = 8.dp), Arrangement.spacedBy(8.dp), Arrangement.spacedBy(8.dp)) {
            NowBtn(t("저장", "Save"), kind = Kind.FILL, enabled = block || pri.isNotEmpty() || eco || cpu > 0) {
                // 뺀 항목까지 맞추려고 먼저 지우고 새로 적음. 다른 데서 정한 코어 값은 그대로 이어 줌
                val a = obj("exe" to exe).apply { if (block) put("block", true) else { if (pri.isNotEmpty()) put("priority", pri); if (eco) put("eco", true); if (cpu > 0) put("cpu", cpu); r?.str("cores")?.takeIf { it.isNotEmpty() }?.let { put("cores", it) } } }; val go = { if (r != null) Act.run(p, "prog.set", obj("exe" to exe, "clear" to true)) { Act.run(p, "prog.set", a) { close(); again() } } else Act.run(p, "prog.set", a) { close(); again() } }
                if (block) Ui.ask = Ask(t("$exe 을(를) 막을까요?", "Block $exe?"), t("지금 켜져 있으면 바로 끝내고, 앞으로도 켜지자마자 끝냅니다. 저장하지 않은 내용은 사라집니다.", "If it is running it ends right away, and from now on as soon as it starts. Unsaved work is lost."), t("막기", "Block"), true) { a.put("confirm", true); go() } else go()
            }
            if (r != null) NowBtn(t("빼기", "Remove"), kind = Kind.DANGER) { Act.run(p, "prog.set", obj("exe" to exe, "clear" to true)) { close(); again() } }
        }
    }
    if (num) NumDialog(t("CPU 상한", "CPU limit"), t("PC 전체의 몇 %", "% of the whole PC"), if (cpu > 0) cpu else 30, 1..99, { num = false }) { cpu = it }
}

// ── 지켜볼 것 ──
@Composable
private fun WatchTab(p: Pc, o: JSONObject, again: () -> Unit) {
    var open by remember { mutableStateOf<String?>(null) }; var add by remember { mutableStateOf(false) }; val l = o.objs("watch"); val ok = o.yes("always"); val g = rememberLoad(p, tick = p.progTurn) { Hub.askList(p, "prog.log", obj("max" to 30)) }; val c = LocalLook.current
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).nowColumn().padding(16.dp), Arrangement.spacedBy(10.dp)) {
        Sub(t("켜지거나 꺼지거나 많이 쓰면 PC 가 알림을 보냅니다. 휴대폰 알림을 켜 두었다면 여기로도 옵니다.", "The PC sends an alert when one starts, closes or uses a lot. With alerts turned on, this phone gets it too.")); if (!ok) NoRight(t("저절로 하는 일", "Automatic work") + " + " + right())
        if (l.isEmpty()) NowEmpty(t("아직 없습니다.", "None yet.")); l.forEach { w -> NowBox(onClick = if (ok) ({ open = w.str("exe") }) else null, pad = 14.dp) { Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) { Dot(if (w.yes("run")) c.good else c.ctl); Body(w.str("exe"), Modifier.weight(1f), true, 1); if (w.yes("run")) Sub(f1(w.dbl("nowCpu")) + " · " + Fmt.size(w.long("nowMem"))) else Sub(t("꺼져 있음", "Not running")) }
            Sub(listOfNotNull(if (w.yes("down")) t("꺼지면", "closes") else null, if (w.yes("up")) t("켜지면", "starts") else null, if (w.int("cpu") > 0) t("CPU ${w.int("cpu")}% 넘게 ${w.int("mins")}분", "CPU above ${w.int("cpu")}% for ${w.int("mins")} min") else null, if (w.int("mem") > 0) t("메모리 ${Fmt.size(w.long("mem") shl 20)} 넘게 ${w.int("mins")}분", "memory above ${Fmt.size(w.long("mem") shl 20)} for ${w.int("mins")} min") else null).joinToString(" · ")) } }
        if (ok) NowBtn(t("더하기", "Add"), icon = Icons.Outlined.Add) { add = true }
        val h = g.value.orEmpty(); if (h.isNotEmpty()) NowSection(t("있었던 일", "What happened")) { h.forEach { x -> Row(Modifier.padding(vertical = 3.dp), Arrangement.spacedBy(8.dp)) { Body(x.str("exe") + " · " + when (x.str("kind")) { "up" -> t("켜짐", "started"); "down" -> t("꺼짐", "closed"); "cpu" -> t("CPU 를 많이 씀", "high CPU"); "mem" -> t("메모리를 많이 씀", "high memory"); "blocked" -> t("막음", "blocked"); else -> x.str("kind") }, Modifier.weight(1f)); Sub(Fmt.at(x.long("t"))) } } }
    }
    if (add) InputDialog(t("프로그램 파일 이름", "Program file name"), "", t("다음", "Next"), "server.exe", { add = false }) { open = it }
    open?.let { e -> WatchSheet(p, e, l.firstOrNull { it.str("exe").equals(e, true) }, again) { open = null } }
}
@Composable
private fun WatchSheet(p: Pc, exe: String, w: JSONObject?, again: () -> Unit, close: () -> Unit) {
    var up by remember { mutableStateOf(w?.yes("up") == true) }; var down by remember { mutableStateOf(w?.yes("down") ?: true) }; var cpu by remember { mutableIntStateOf(w?.int("cpu") ?: 0) }; var mem by remember { mutableIntStateOf(w?.int("mem") ?: 0) }; var mins by remember { mutableIntStateOf(w?.int("mins")?.takeIf { it > 0 } ?: 5) }; var ask by remember { mutableStateOf("") }
    Sheet(exe, close) {
        NowToggle(t("꺼지면 알리기", "Tell me when it closes"), null, down) { down = it }; NowToggle(t("켜지면 알리기", "Tell me when it starts"), null, up) { up = it }
        Body(t("CPU 를 이만큼 넘으면", "CPU above"), bold = true); NowChips(listOf("0" to t("안 봄", "Off"), "50" to "50%", "80" to "80%", "x" to if (cpu in setOf(0, 50, 80)) t("직접", "Other") else "$cpu%"), if (cpu in setOf(0, 50, 80)) "$cpu" else "x") { if (it == "x") ask = "cpu" else cpu = it.toInt() }
        Body(t("메모리를 이만큼 넘으면", "Memory above"), bold = true); NowChips(listOf("0" to t("안 봄", "Off"), "2048" to "2 GB", "4096" to "4 GB", "x" to if (mem in setOf(0, 2048, 4096)) t("직접", "Other") else Fmt.size(mem.toLong() shl 20)), if (mem in setOf(0, 2048, 4096)) "$mem" else "x") { if (it == "x") ask = "mem" else mem = it.toInt() }
        if (cpu > 0 || mem > 0) { Body(t("얼마나 이어지면", "For how long"), bold = true); NowChips(listOf(1, 5, 10, 30).map { "$it" to t("${it}분", "$it min") }, "$mins") { mins = it.toInt() } }
        FlowRow(Modifier.padding(top = 8.dp), Arrangement.spacedBy(8.dp), Arrangement.spacedBy(8.dp)) { NowBtn(t("저장", "Save"), kind = Kind.FILL, enabled = up || down || cpu > 0 || mem > 0) { Act.run(p, "prog.watch", obj("exe" to exe, "up" to up, "down" to down, "cpu" to cpu, "mem" to mem, "mins" to mins)) { close(); again() } }; if (w != null) NowBtn(t("그만 지켜보기", "Stop watching"), kind = Kind.DANGER) { Act.run(p, "prog.watch", obj("exe" to exe, "off" to true)) { close(); again() } } }
    }
    if (ask == "cpu") NumDialog("CPU", "%", 60, 1..100, { ask = "" }) { cpu = it }; if (ask == "mem") NumDialog(t("메모리", "Memory"), "MB", 1024, 10..1_048_576, { ask = "" }) { mem = it }
}

// ── 쓴 양 ──
@Composable
private fun UseTab(p: Pc, o: JSONObject) {
    if (!p.operate) { NowEmpty(t("이 휴대폰은 보기만 허락받아 쓴 양을 볼 수 없습니다.", "This phone may only view, so use per program is not shown.")); return }
    var days by rememberSaveable { mutableStateOf("7") }; var k by rememberSaveable { mutableStateOf("cpu") }; val s = rememberLoad(p, days, tick = p.progTurn) { Hub.askObj(p, "prog.usage", obj("days" to days.toInt())) }
    Column(Modifier.nowColumn().padding(horizontal = 16.dp, vertical = 8.dp), Arrangement.spacedBy(8.dp)) { NowChips(listOf("1" to t("오늘", "Today"), "7" to t("7일", "7 days"), "30" to t("30일", "30 days")), days) { days = it }; NowChips(listOf("cpu" to "CPU", "io" to t("디스크", "Disk"), "mins" to t("켜 둔 시간", "Running"), "mem" to t("메모리 최고", "Peak memory")), k) { k = it } }
    Loaded(s) { r -> val on = r.yes("on"); val l = r.objs("items").sortedByDescending { it.dbl(k) }; val top = l.firstOrNull()?.dbl(k)?.coerceAtLeast(1.0) ?: 1.0
        LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = 24.dp)) {
            item { Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(6.dp)) { if (!on || o.yes("always")) NowToggle(t("프로그램마다 쓴 양 적어 두기", "Record use per program"), t("30일 동안, 그 PC 안에만 적습니다", "For 30 days, only on that PC"), on, o.yes("always")) { v -> Act.run(p, "prog.keep", obj("on" to v)) { s.again() } } } }
            if (l.isEmpty()) item { NowEmpty(if (on) t("아직 적힌 것이 없습니다.", "Nothing recorded yet.") else t("적기를 켜면 여기에 나옵니다.", "Turn on recording to see it here.")) }
            items(l, key = { it.str("exe") }) { x -> Column(Modifier.nowColumn().padding(horizontal = 16.dp, vertical = 8.dp), Arrangement.spacedBy(5.dp)) { Row { Body(x.str("name").ifEmpty { x.str("exe") }, Modifier.weight(1f), max = 1); Sub(when (k) { "cpu" -> Fmt.dur(x.long("cpu")); "io" -> Fmt.size(x.long("io")); "mins" -> Fmt.dur(x.long("mins") * 60); else -> Fmt.size(x.long("mem")) }) }; Meter((x.dbl(k) / top).toFloat(), status = false) } }
        } }
}
