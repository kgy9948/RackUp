// 돌보기 (PC 0.10.0 부터): 오늘의 PC · 바로 고침과 되돌리기 · 전후 비교 · 고장 예보(PC 의 LABS 에서 켰을 때). 약속과 달력, 여러 PC 한 번에도 여기
package com.namulabs.rackup.ui

import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.*
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.compositeOver
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*
import org.json.JSONArray
import org.json.JSONObject
import java.util.Calendar

@Composable private fun levelColor(s: String) = LocalLook.current.let { when (s) { "bad" -> it.danger; "warn" -> it.warn; "good" -> it.good; else -> it.ctl } }
/** 달력의 날은 PC 의 자정에서 시작함. 휴대폰의 시간대가 달라도 같은 날로 읽히게 한낮(+12시간)으로 셈 */
private const val NOON = 43200L
/** PC 의 웹 화면 이름 → 이 앱의 쪽. 없으면 빈칸 */
fun pageOf(web: String) = when (web.substringBefore('/')) { "storage" -> "disk"; "power" -> "power"; "process" -> "prog"; "now" -> "now"; "auto" -> "auto"; "memory" -> "mem"; "service" -> "svc"; "network" -> "net"; else -> "" }

@Composable
fun CarePage(p: Pc, back: (() -> Unit)?) {
    var tab by rememberSaveable { mutableStateOf("today") }; LaunchedEffect(Ui.moment) { if (Ui.moment > 0) tab = "moment" }; var labs by remember(p) { mutableStateOf(false) }
    NowPage(t("돌보기", "Care"), p.name, back) {
        NowChips(listOfNotNull("today" to t("오늘의 PC", "Today"), "fix" to t("바로 고침", "Quick fixes"), if (p.since("0.11.0")) "moment" to t("그때 보기", "Look back") else null, "snap" to t("전후 비교", "Before and after"), if (labs) "ahead" to t("고장 예보", "Early signs") else null), tab) { tab = it }
        when (tab) { "fix" -> Fixes(p); "moment" -> Moments(p); "snap" -> Snaps(p); "ahead" -> Ahead(p); else -> Today(p, { tab = "fix" }) { labs = it } }
    }
}

// ── 오늘의 PC ──
@Composable
private fun Today(p: Pc, fix: () -> Unit, labs: (Boolean) -> Unit) {
    var ago by rememberSaveable { mutableIntStateOf(0) }; val s = rememberLoad(p, ago, tick = p.careTurn) { Hub.askObj(p, "care.today", obj("back" to ago)) }
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) { IconBtn(Icons.AutoMirrored.Outlined.KeyboardArrowLeft, t("하루 전", "Day before"), ago < 6) { ago++ }; Body(s.value?.long("t")?.takeIf { it > 0 }?.let { Fmt.day(it - ago * 86400L) } ?: "", bold = true); IconBtn(Icons.AutoMirrored.Outlined.KeyboardArrowRight, t("하루 뒤", "Day after"), ago > 0) { ago-- } }
    Loaded(s) { o -> LaunchedEffect(o) { labs(o.yes("forecast")) }; NowSection {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) { Dot(levelColor(o.str("level"))); Text(o.str("head"), color = LocalLook.current.text, fontSize = 18.sp, lineHeight = 24.sp, fontWeight = FontWeight.Bold) }
        o.objs("lines").forEach { x -> val to = pageOf(x.str("page")); val f: (() -> Unit)? = if (x.str("page") == "care/fix") fix else if (x.str("page").startsWith("care/moment/") && p.since("0.11.0")) ({ Ui.moment = x.str("page").substringAfterLast('/').toLongOrNull() ?: 0 }) else if (to.isNotEmpty() && pages(p).any { it.id == to }) ({ Ui.page = to }) else null
            Row(Modifier.fillMaxWidth().clip(LocalLook.current.btn).then(if (f != null) Modifier.clickable(onClick = f) else Modifier).heightIn(min = 44.dp).padding(vertical = 6.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) { Dot(levelColor(x.str("level"))); Body(x.str("text"), Modifier.weight(1f)); if (f != null) Icon(Icons.AutoMirrored.Outlined.KeyboardArrowRight, null, tint = LocalLook.current.sub) } }
    } }
}

// ── 바로 고침 ──
private fun undo(p: Pc, id: String, what: String) { Ui.ask = Ask(t("되돌릴까요?", "Undo this?"), what, t("되돌리기", "Undo")) { Act.run(p, "fix.undo", obj("id" to id, "confirm" to true)) { r -> p.careTurn++; p.autoTurn++; val o = r as? JSONObject; Ui.say = if (o?.yes("ok") == true) t("되돌렸습니다.", "Undone.") else t("일부만 되돌렸습니다: ", "Only partly undone: ") + (o?.str("why") ?: "") } } }
@Composable
private fun Fixes(p: Pc) {
    val s = rememberLoad(p, tick = p.careTurn) { Hub.askObj(p, "fix.list") }; Sub(t("확실한 것만 보여 줍니다. 누르기 전에는 아무것도 하지 않고, 한 일은 되돌릴 수 있습니다.", "Only clear cases are shown. Nothing happens until you press, and what was done can be undone."))
    Loaded(s) { o -> Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
        val l = o.objs("items"); if (l.isEmpty()) NowEmpty(if (o.yes("reading")) t("살펴보는 중입니다.", "Still looking.") else t("고칠 것이 없습니다.", "Nothing needs fixing."))
        l.forEach { x -> val will = x.strs("will"); val to = pageOf(x.str("page")); NowBox {
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) { Box(Modifier.padding(top = 6.dp)) { Dot(levelColor(x.str("level"))) }; Column(verticalArrangement = Arrangement.spacedBy(4.dp)) { Body(x.str("title"), bold = true); Sub(x.str("why")); will.forEach { Body("→ $it") }; if (will.isNotEmpty()) Sub(t("되돌리기: ", "Undo: ") + x.str("undo")); if (x.yes("admin")) Sub(t("PC 에서 관리 권한을 켜 두어야 됩니다.", "Admin rights must be on at the PC."), color = LocalLook.current.warn) } }
            FlowRow(Modifier.padding(top = 8.dp), Arrangement.spacedBy(8.dp)) {
                if (will.isNotEmpty()) NowBtn(t("고치기", "Fix it"), kind = Kind.FILL, enabled = x.yes("can")) { Ui.ask = Ask(x.str("title"), t("이대로 합니다:\n", "This is what it does:\n") + will.joinToString("\n") { "· $it" } + t("\n\n되돌리기: ", "\n\nUndo: ") + x.str("undo"), t("고치기", "Fix it")) { Act.run(p, "fix.do", obj("id" to x.str("id"), "seen" to x.str("seen"), "confirm" to true)) { p.careTurn++ } } }
                else if (to.isNotEmpty() && pages(p).any { it.id == to }) NowBtn(t("살펴보기", "Take a look")) { Ui.page = to } else Sub(t("PC 에서 살펴보세요.", "Take a look at the PC."), Modifier.align(Alignment.CenterVertically))
                if (p.operate) NowBtn(t("괜찮음, 숨기기", "It is fine, hide"), kind = Kind.QUIET) { Act.run(p, "fix.hide", obj("id" to x.str("id"), "on" to true)) { p.careTurn++ } }
            } } }
        val g = o.objs("log"); if (g.isNotEmpty()) NowSection(t("한 일", "What was done"), t("한 시간에 ${o.int("perHour")}번까지만 합니다.", "At most ${o.int("perHour")} fixes an hour.")) { g.forEach { a -> val did = a.strs("did").joinToString(" · "); Row(Modifier.padding(vertical = 4.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Body(did); Sub(listOfNotNull(Fmt.at(a.long("t")), a.str("who"), if (a.long("undone") > 0) t("되돌림", "undone") else null).joinToString(" · ")) }; if (a.yes("undo") && p.operate) NowBtn(t("되돌리기", "Undo")) { undo(p, a.str("id"), did) } } } }
        if (o.objs("hidden").isNotEmpty()) NowBtn(t("숨긴 것 ${o.objs("hidden").size}개 다시 보이기", "Show ${o.objs("hidden").size} hidden again"), kind = Kind.QUIET) { o.objs("hidden").forEach { x -> Act.run(p, "fix.hide", obj("id" to x.str("id"), "on" to false)) { p.careTurn++ } } }
    } }
}

// ── 전후 비교 ──
@Composable
private fun Snaps(p: Pc) {
    val s = rememberLoad(p, tick = p.careTurn) { Hub.askObj(p, "snap.list") }; var ask by remember { mutableStateOf(false) }; var diff by remember { mutableStateOf<JSONObject?>(null) }; var busy by remember { mutableStateOf(false) }
    Sub(t("무엇을 설치하거나 바꾸기 전에 찍어 두면, 나중에 무엇이 달라졌는지 보입니다. 파일 내용은 적지 않습니다.", "Take a snapshot before you install or change something, then see what is different. File contents are not recorded."))
    if (p.operate) NowBtn(t("지금 모습 찍기", "Take a snapshot"), kind = Kind.FILL, icon = Icons.Outlined.Add, enabled = !busy) { ask = true }; if (busy) Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) { NowDots(); Sub(t("몇 초 걸립니다", "This takes a few seconds")) }
    Loaded(s) { o -> val l = o.objs("items"); if (l.isEmpty()) NowEmpty(t("아직 찍어 둔 것이 없습니다.", "No snapshots yet.")) else NowSection(t("찍어 둔 것", "Snapshots")) { l.forEach { x -> Row(Modifier.padding(vertical = 4.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Body(x.str("name")); Sub(Fmt.at(x.long("t")) + if (x.yes("auto")) t(" · 저절로", " · automatic") else "") }
        if (p.operate) { NowBtn(t("지금과 견주기", "Compare with now"), enabled = !busy) { busy = true; Act.run(p, "snap.diff", obj("a" to x.str("id")), { busy = false; Ui.fail(it) }) { r -> busy = false; diff = r as? JSONObject } }; IconBtn(Icons.Outlined.Close, t("지우기", "Delete")) { Act.sure(p, t("'${x.str("name")}' 지우기", "Delete “${x.str("name")}”"), t("이 기록만 지웁니다. PC 는 바뀌지 않습니다.", "Only this record is deleted. The PC does not change."), t("지우기", "Delete"), "snap.del", obj("id" to x.str("id"))) { p.careTurn++ } } } } } } }
    if (ask) InputDialog(t("무엇을 하기 전인가요?", "Before what?"), "", t("찍기", "Take it"), t("예: 드라이버 바꾸기 전", "e.g. Before the driver update"), { ask = false }) { n -> busy = true; Act.run(p, "snap.take", obj("name" to clean(n, 60)), { busy = false; Ui.fail(it) }) { busy = false; p.careTurn++ } }
    diff?.let { d -> val k = LocalLook.current; Sheet(if (d.int("count") == 0) t("달라진 것이 없습니다", "Nothing is different") else t("${d.int("count")}가지가 달라졌습니다", "${d.int("count")} differences"), { diff = null }, true) {
        Sub("${d.optJSONObject("a")?.str("name")} (${Fmt.at(d.optJSONObject("a")?.long("t") ?: 0)}) → ${t("지금", "now")}"); d.objs("vols").forEach { v -> val x = v.long("to") - v.long("from"); if (Math.abs(x) > 1 shl 20) Body(t("${v.str("id")} 남은 공간 ", "Free on ${v.str("id")} ") + (if (x > 0) "+" else "−") + Fmt.size(Math.abs(x))) }
        d.objs("groups").forEach { g -> Body(g.str("name"), Modifier.padding(top = 10.dp), true); @Composable fun R(sign: String, c: Color, n: String, v: String) = Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) { Text(sign, Modifier.width(14.dp), color = c, fontWeight = FontWeight.Bold); Column { Body(n); if (v.isNotEmpty()) Sub(v) } }
            g.objs("added").forEach { R("+", k.good, it.str("name"), it.str("v")) }; g.objs("removed").forEach { R("−", k.danger, it.str("name"), it.str("v")) }; g.objs("changed").forEach { R("~", k.warn, it.str("name"), it.str("from") + " → " + it.str("to")) } }
        if (d.int("off") > 0) Sub(t("PC 에서 꺼 둔 기능의 내용은 빠져 있습니다.", "Features turned off on the PC are left out."))
    } }
}

// ── 고장 예보 ──
@Composable
private fun Ahead(p: Pc) {
    val s = rememberLoad(p) { Hub.askObj(p, "care.forecast") }; Sub(t("날마다 적은 숫자의 흐름으로 어림한 것입니다. 맞지 않을 수 있습니다.", "Rough estimates from daily readings. They can be wrong."))
    Loaded(s) { o -> val l = o.objs("items"); Column(verticalArrangement = Arrangement.spacedBy(12.dp)) { if (l.isEmpty()) NowEmpty(t("아직 ${o.int("have")}일치만 있습니다. ${o.int("need")}일이 모이면 보여 드립니다.", "Only ${o.int("have")} days of readings so far. It starts at ${o.int("need")} days."))
        l.forEach { x -> NowBox { Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) { Body(x.str("title"), Modifier.weight(1f), true); Sub(t("추정", "Estimate"), color = LocalLook.current.warn) }; Body(x.str("text")); val v = remember(x) { (x.optJSONArray("points") ?: JSONArray()).let { a -> (0 until a.length()).mapNotNull { i -> a.optJSONArray(i)?.optDouble(1)?.toFloat() } } }; if (v.size > 1) { val top = v.max().coerceAtLeast(.001f); Spark(List(90) { v[it * (v.size - 1) / 89] / top * 100 }, Modifier.padding(vertical = 6.dp)) }; Sub(t("근거: ", "Based on: ") + x.str("basis")) } } } }
}

// ── 약속 (자동화 쪽의 탭): 보기 · 켜고 끄기 · 되돌리기. 만들기는 넓은 화면(PC · 웹)에서 ──
@Composable
fun Keeps(p: Pc) {
    val s = rememberLoad(p, tick = p.autoTurn, every = 30000) { Hub.askObj(p, "promise.list") }; Sub(t("늘 지키고 싶은 상태입니다. 깨지면 정한 일을 합니다. 파일을 지우거나 프로그램을 끝내지는 않습니다. 만들고 고치는 것은 PC 의 RackUp 에서 합니다.", "Things that should always be true. When one is broken, the PC does what was chosen. It never deletes files or ends programs. Make and edit them in RackUp on the PC."))
    Loaded(s) { o -> Column(verticalArrangement = Arrangement.spacedBy(12.dp)) { val l = o.objs("items"); if (l.isEmpty()) NowEmpty(t("아직 약속이 없습니다.", "No promises yet.")); l.forEach { x -> val on = x.yes("on"); val known = on && x.has("ok") && !x.isNull("ok"); val k = LocalLook.current; NowBox {
        NowToggle(x.str("name"), x.str("say"), on, if (on) p.admin else o.yes("can")) { v -> val go = { Act.run(p, "promise.on", obj("id" to x.str("id"), "on" to v, "confirm" to true)) { p.autoTurn++ } }; if (v) Ui.ask = Ask(t("이 약속을 켤까요?", "Turn on this promise?"), t("깨지면 묻지 않고 합니다:\n", "When it is broken, this is done without asking:\n") + x.objs("steps").joinToString("\n") { "· " + it.str("say") }, t("켜기", "Turn on")) { go() } else go() }
        if (on) Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) { Dot(if (!known) k.ctl else if (x.yes("ok")) k.good else k.warn); Body((if (!known) t("재는 중", "Measuring") else if (x.yes("ok")) t("지켜지는 중", "Kept") else t("깨짐", "Broken")) + " · " + x.str("now")) }
        Sub("→ " + x.objs("steps").joinToString(" · ") { it.str("say") }); if (x.int("broke30") > 0) Sub(t("30일 동안 ${x.int("broke30")}번 깨짐", "Broken ${x.int("broke30")}× in 30 days")); val last = x.optJSONObject("last"); if (last?.yes("undo") == true && p.operate) NowBtn(t("마지막에 한 일 되돌리기", "Undo the last action"), Modifier.padding(top = 6.dp)) { undo(p, last.str("id"), last.strs("did").joinToString(" · ")) }
    } } } }
}

// ── 켜짐 달력 (전원 쪽) ──
@Composable
fun PowerCal(p: Pc) {
    val s = rememberLoad(p, p.seen.boot) { val c = Calendar.getInstance(); Hub.askObj(p, "power.days", obj("days" to c.get(Calendar.DAY_OF_MONTH) + c.apply { add(Calendar.MONTH, -1) }.getActualMaximum(Calendar.DAY_OF_MONTH))) }; val o = s.value ?: return; val l = LocalLook.current; var pick by remember(o) { mutableStateOf(o.objs("days").lastOrNull()) }
    fun words(x: JSONObject) = if (x.long("none") * 2 > x.long("len")) t("기록 없음", "no record") else listOfNotNull(t("켜짐 ", "on ") + Fmt.dur(x.long("on")), x.long("sleep").takeIf { it > 600 }?.let { t("절전 ", "asleep ") + Fmt.dur(it) }, x.long("off").takeIf { it > 600 }?.let { t("꺼짐 ", "off ") + Fmt.dur(it) }, x.int("lost").takeIf { it > 0 }?.let { t("갑자기 꺼짐 ${it}번", "$it unexpected") }).joinToString(" · ")
    NowSection(t("켜짐 달력", "Calendar"), if (o.str("usualOn").isNotEmpty() && o.str("usualOff").isNotEmpty()) t("보통 ${o.str("usualOn")} 무렵 켜고 ${o.str("usualOff")} 무렵 끕니다.", "Usually on around ${o.str("usualOn")} and off around ${o.str("usualOff")}.") else null) {
        val wide = Modifier.widthIn(max = 420.dp).fillMaxWidth(); o.objs("days").groupBy { it.str("d").take(7) }.toList().reversed().forEach { (_, ds) -> val first = Calendar.getInstance().apply { timeInMillis = (ds[0].long("t") + NOON) * 1000 }
            Body(java.text.SimpleDateFormat(t("yyyy년 M월", "MMMM yyyy"), if (Lang.ko) java.util.Locale.KOREAN else java.util.Locale.ENGLISH).format(first.time), Modifier.padding(top = 8.dp), true); val cells: List<JSONObject?> = List(first.get(Calendar.DAY_OF_WEEK) - 1) { null } + ds
            cells.chunked(7).forEach { w -> Row(wide.padding(vertical = 2.dp), Arrangement.spacedBy(4.dp)) { w.forEach { x -> if (x == null) Spacer(Modifier.weight(1f)) else { val none = x.long("none") * 2 > x.long("len"); val f = x.long("on").toFloat() / x.long("len").coerceAtLeast(1); val d = x.str("d").takeLast(2).toInt(); Box(Modifier.weight(1f).height(40.dp).clip(l.btn).background(if (none) Color.Transparent else l.good.copy(alpha = .08f + f * .42f).compositeOver(l.surface)).then(if (pick?.str("d") == x.str("d")) Modifier.border(2.dp, l.text, l.btn) else if (none) Modifier.border(1.dp, l.line, l.btn) else Modifier).clickable { pick = x }.semantics { contentDescription = Fmt.day(x.long("t") + NOON) + ", " + words(x) }, Alignment.Center) { Text("$d", color = if (none) l.sub else l.text, fontSize = 13.sp, textAlign = TextAlign.Center); if (x.int("lost") > 0) Box(Modifier.align(Alignment.TopEnd).padding(4.dp)) { Dot(l.danger) } } } }; repeat(7 - w.size) { Spacer(Modifier.weight(1f)) } } } }
        pick?.let { Body(Fmt.day(it.long("t") + NOON), Modifier.padding(top = 6.dp), true); Sub(words(it)) }
    }
}

// ── 여러 PC 한 번에: 이 휴대폰과 짝지은 PC 들에 직접. 그 PC 가 이 휴대폰에 준 권한만큼만 됨 ──
private class Many(val id: String, val name: String, val op: String, val args: JSONObject, val since: String, val sure: Boolean, val say: (Any?) -> String)
private fun many() = listOf(
    Many("today", t("오늘 어땠는지 보기", "See how today went"), "care.today", obj(), "0.10.0", false) { r -> (r as? JSONObject)?.let { o -> o.str("head") + o.objs("lines").filter { it.str("level") == "warn" || it.str("level") == "bad" }.joinToString("") { "\n· " + it.str("text") } } ?: "" },
    Many("space", t("남은 공간 보기", "See free space"), "disk.volumes", obj(), "0.9.0", false) { r -> (r as? JSONArray).objs().filter { it.str("kind") == "fixed" }.joinToString(" · ") { t("${it.str("id")} ${Fmt.size(it.long("free"))} 남음", "${it.str("id")} ${Fmt.size(it.long("free"))} free") } },
    Many("snap", t("지금 모습 찍어 두기", "Take a snapshot"), "snap.take", obj("name" to t("휴대폰에서 한 번에", "From the phone")), "0.10.0", false) { r -> t("찍음 (${(r as? JSONObject)?.int("count") ?: 0}가지)", "Taken (${(r as? JSONObject)?.int("count") ?: 0} items)") },
    Many("trim", t("쉬는 앱의 메모리 돌려받기", "Take back memory from idle apps"), "mem.trim", obj(), "0.9.0", true) { r -> t("${Fmt.size((r as? JSONObject)?.long("freed") ?: 0)} 비움", "${Fmt.size((r as? JSONObject)?.long("freed") ?: 0)} freed") },
    Many("wake", t("꺼진 PC 깨우기", "Wake PCs that are off"), "", obj(), "", true) { t("깨우는 신호를 보냄", "Wake signal sent") })
@Composable
fun FleetSheet(close: () -> Unit) {
    val acts = remember { many() }; var a by remember { mutableStateOf(acts[0]) }; val pick = remember { mutableStateListOf<String>().apply { addAll(Hub.pcs.filter { it.on && !it.lost }.map { it.id }) } }; val res = remember { mutableStateMapOf<String, Pair<Boolean?, String>>() }; val sc = rememberCoroutineScope(); val l = LocalLook.current
    fun can(p: Pc) = !p.lost && if (a.id == "wake") canWake(p) else p.on
    Sheet(t("여러 PC 한 번에", "Several PCs at once"), close, true) {
        NowChips(acts.map { it.id to it.name }, a.id) { k -> a = acts.first { it.id == k }; res.clear(); if (k == "wake") { pick.clear(); pick.addAll(Hub.pcs.filter { canWake(it) }.map { it.id }) } else if (pick.none { i -> Hub.get(i)?.let { can(it) } == true }) pick.addAll(Hub.pcs.filter { it.on && !it.lost }.map { it.id }) }
        Hub.pcs.sortedBy { it.name.lowercase() }.forEach { p -> val ok = can(p); val r = res[p.id]; Row(Modifier.fillMaxWidth().clip(l.btn).clickable(enabled = ok) { if (!pick.remove(p.id)) pick.add(p.id) }.heightIn(min = 52.dp).padding(vertical = 4.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) { NowCheck(ok && p.id in pick, null, enabled = ok); Column(Modifier.weight(1f)) { Body(p.name, bold = true); if (r == null) Sub(stateText(p)) else if (r.first == null) NowDots() else Sub(r.second, color = if (r.first == true) l.text else l.danger) } } }
        val go = pick.mapNotNull { Hub.get(it) }.filter { can(it) }; val busy = res.values.any { it.first == null }
        val run = { res.clear(); val act = a; go.forEach { p -> res[p.id] = null to ""; sc.launch { res[p.id] = try { if (act.op.isEmpty()) withContext(Dispatchers.IO) { Hub.wake(p) } else if (!p.since(act.since)) throw RackFail("old", t("그 PC 의 RackUp 이 오래된 버전입니다. 업데이트하면 됩니다.", "RackUp on that PC is older. Update it to use this.")); true to act.say(if (act.op.isEmpty()) null else withContext(Dispatchers.IO) { Hub.ask(p, act.op, JSONObject(act.args.toString())) }) } catch (e: CancellationException) { throw e } catch (e: Throwable) { false to Ui.why(e) } } } }
        NowBtn(if (a.sure) t("${go.size}대에 하기", "Do it on ${go.size}") else t("${go.size}대 보기", "Look at ${go.size}"), kind = Kind.FILL, enabled = go.isNotEmpty() && !busy) { if (a.sure) Ui.ask = Ask(a.name, go.joinToString("\n") { "· " + it.name }, t("하기", "Do it")) { run() } else run() }
        Sub(t("PC 마다 이 휴대폰에 준 권한만큼만 됩니다.", "On each PC it can only do what this phone is allowed to do."))
    }
}
