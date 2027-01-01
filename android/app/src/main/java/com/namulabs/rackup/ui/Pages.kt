// 서비스 · 저장소 · 전원과 켜짐 기록 · 이벤트
package com.namulabs.rackup.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.lazy.*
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
import org.json.JSONObject
import java.util.Calendar

// ── 서비스 ──
private fun startName(s: String) = when (s) { "auto" -> t("자동", "Automatic"); "delayed" -> t("자동 (늦게)", "Automatic (delayed)"); "manual" -> t("필요할 때", "Manual"); "disabled" -> t("사용 안 함", "Disabled"); else -> s }
private fun svcState(s: String) = when (s) { "running" -> t("실행 중", "Running"); "stopped" -> t("멈춤", "Stopped"); "paused" -> t("일시 정지", "Paused"); else -> t("바뀌는 중", "Changing") }
/** 자동으로 켜져야 하는데 멈춘 것 */
private fun odd(o: JSONObject) = o.str("state") == "stopped" && o.str("start") == "auto"
@Composable
fun Services(p: Pc, back: (() -> Unit)?) {
    val s = rememberLoad(p) { Hub.askList(p, "svc.list") }; var find by rememberSaveable { mutableStateOf("") }; var f by rememberSaveable { mutableStateOf("all") }; var open by remember { mutableStateOf<String?>(null) }; val l = LocalLook.current; val v = s.value
    NowPage(t("서비스", "Services"), v?.let { x -> t("${x.count { it.str("state") == "running" }}개 실행 중", "${x.count { it.str("state") == "running" }} running") } ?: p.name, back, { IconBtn(Icons.Outlined.Refresh, t("새로 고침", "Refresh"), !s.busy) { s.again() } }, full = true) {
        Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(8.dp)) { Search(find, t("서비스 이름", "Service name")) { find = it }; NowChips(listOf("all" to t("전체", "All"), "run" to t("실행 중", "Running"), "stop" to t("멈춤", "Stopped"), "odd" to t("멈춘 자동 서비스", "Automatic but stopped")), f) { f = it } }
        Loaded(s) { list -> val x = list.filter { o -> (find.isBlank() || o.str("title").contains(find, true) || o.str("name").contains(find, true)) && when (f) { "run" -> o.str("state") == "running"; "stop" -> o.str("state") == "stopped"; "odd" -> odd(o); else -> true } }.sortedBy { it.str("title").lowercase() }
            if (x.isEmpty()) NowEmpty(t("해당하는 서비스가 없습니다.", "No matching services.")) else LazyColumn(Modifier.fillMaxSize().padding(top = 8.dp), contentPadding = PaddingValues(bottom = 24.dp)) { items(x, key = { it.str("name") }) { o -> Column(Modifier.nowColumn()) { Line({ open = o.str("name") }) { Dot(if (o.str("state") == "running") l.good else if (odd(o)) l.warn else l.ctl); Column(Modifier.weight(1f)) { Body(o.str("title"), max = 1, bold = true); Sub(svcState(o.str("state")) + " · " + startName(o.str("start")), max = 1) } }; HorizontalDivider(Modifier.padding(horizontal = 16.dp), color = l.line) } } } }
    }
    open?.let { n -> SvcSheet(p, n, { s.again() }) { open = null } }
}
@Composable
private fun SvcSheet(p: Pc, name: String, again: () -> Unit, close: () -> Unit) {
    val s = rememberLoad(name) { Hub.askObj(p, "svc.detail", obj("name" to name)) }; val o = s.value
    Sheet(o?.str("title") ?: name, close, true) {
        Loaded(s) { q -> Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            val run = q.str("state") == "running"; if (q.str("desc").isNotEmpty()) Body(q.str("desc")); KV(t("상태", "State"), svcState(q.str("state")) + if (q.int("pid") > 0) " · PID ${q.int("pid")}" else ""); KV(t("이름", "Name"), name); KV(t("실행 계정", "Account"), q.str("account")); KV(t("위치", "Location"), q.str("path")); KV(t("먼저 필요한 것", "Needs"), q.strs("needs").joinToString(", ")); KV(t("이것을 쓰는 것", "Used by"), q.strs("usedBy").joinToString(", "))
            val why = q.str("why"); if (why.isNotEmpty()) Sub(why); if (!p.operate) return@Column
            fun act(a: String, ti: String, b: String) = Act.sure(p, ti, if (a != "start" && q.strs("usedBy").isNotEmpty()) t("이것을 쓰는 서비스도 함께 멈춥니다: ", "Services that use it stop too: ") + q.strs("usedBy").joinToString(", ") else t("PC 에서 바로 적용됩니다.", "Applied on the PC right away."), b, "svc.act", obj("name" to name, "act" to a, "deps" to q.strs("usedBy").isNotEmpty())) { s.again(); again() }
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                if (!run) NowBtn(t("시작", "Start"), kind = Kind.FILL, enabled = q.str("start") != "disabled") { act("start", t("${q.str("title")} 을(를) 시작할까요?", "Start ${q.str("title")}?"), t("시작", "Start")) }
                if (run && why.isEmpty()) { NowBtn(t("다시 시작", "Restart")) { act("restart", t("${q.str("title")} 을(를) 다시 시작할까요?", "Restart ${q.str("title")}?"), t("다시 시작", "Restart")) }; NowBtn(t("멈추기", "Stop"), kind = Kind.DANGER) { act("stop", t("${q.str("title")} 을(를) 멈출까요?", "Stop ${q.str("title")}?"), t("멈추기", "Stop")) } }
            }
            if (p.admin && q.str("start") in listOf("auto", "delayed", "manual", "disabled")) { Body(t("시작 유형", "Start type"), Modifier.padding(top = 6.dp), bold = true); NowChips(listOf("auto", "delayed", "manual", "disabled").map { it to startName(it) }, q.str("start")) { v -> if (v != q.str("start")) Act.sure(p, t("시작 유형을 '${startName(v)}'(으)로 바꿀까요?", "Change the start type to “${startName(v)}”?"), q.str("title"), t("바꾸기", "Change"), "svc.type", obj("name" to name, "type" to v)) { s.again(); again() } } }
            if (o != null && p.me?.yes("helper") != true && p.win) Sub(t("관리 권한이 꺼져 있으면 PC 가 거절할 수 있습니다. 관리 권한은 PC 앞에서만 켤 수 있습니다.", "The PC may refuse while admin rights are off. They can only be turned on at the PC."))
        } }
    }
}

// ── 저장소 ──
@Composable
fun Disks(p: Pc, back: (() -> Unit)?) {
    val v = rememberLoad(p, every = 30_000) { Hub.askList(p, "disk.volumes") }; val d = rememberLoad(p) { Hub.askList(p, "disk.physical") }; val l = LocalLook.current
    NowPage(t("저장소", "Storage"), p.name, back, { IconBtn(Icons.Outlined.Refresh, t("새로 고침", "Refresh"), !v.busy) { v.again(); d.again() } }) {
        NowSection(t("드라이브", "Drives")) { Loaded(v) { x -> Column(verticalArrangement = Arrangement.spacedBy(16.dp)) { x.forEach { o -> val tot = o.long("total"); val used = tot - o.long("free"); val f = if (tot > 0) used.toFloat() / tot else 0f; Column(verticalArrangement = Arrangement.spacedBy(5.dp)) {
            Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween) { Body(o.str("id") + if (o.str("label").isNotEmpty()) " " + clean(o.str("label"), 40) else "", Modifier.weight(1f), bold = true, max = 1); if (o.yes("ready") && tot > 0) Body(Fmt.pct(f * 100.0)) }
            if (!o.yes("ready") || tot <= 0) Sub(t("비어 있거나 읽을 수 없음", "Empty or unreadable")) else { Meter(f); Sub(t("${Fmt.size(o.long("free"))} 남음 / ${Fmt.size(tot)}", "${Fmt.size(o.long("free"))} free of ${Fmt.size(tot)}") + (if (o.str("fs").isNotEmpty()) " · " + o.str("fs") else "") + when (o.str("kind")) { "usb", "removable" -> " · USB"; "net", "network" -> t(" · 네트워크", " · network"); else -> "" }) } } } } } }
        NowSection(t("디스크 건강", "Disk health")) { Loaded(d) { x -> Column(verticalArrangement = Arrangement.spacedBy(14.dp)) { x.forEach { o -> val h = o.str("health"); Column(verticalArrangement = Arrangement.spacedBy(3.dp)) {
            Body(o.str("model"), bold = true, max = 2); Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) { Dot(when (h) { "good" -> l.good; "warn" -> l.warn; "bad" -> l.danger; else -> l.ctl }); Body(when (h) { "good" -> t("좋음", "Good"); "warn" -> t("주의: 백업해 두세요", "Caution: back it up"); "bad" -> t("위험: 바로 백업하세요", "Bad: back it up now"); else -> t("건강 정보 없음", "No health data") }) }
            Sub(listOfNotNull(Fmt.size(o.long("size")), if (o.yes("usb")) "USB" else if (o.yes("ssd")) "SSD" else "HDD", o.dblOrNull("temp")?.takeIf { it > 0 }?.let { "${Math.round(it)}°C" }, if (o.isNull("wear")) null else t("수명 ${o.int("wear")}% 씀", "${o.int("wear")}% worn"), o.long("hours").takeIf { it > 0 }?.let { t("${it}시간 켜짐", "$it h powered on") }, o.int("realloc").takeIf { it > 0 }?.let { t("바꿔 쓴 섹터 ${it}개", "$it reallocated sectors") }).joinToString(" · ")) } }
            if (x.any { it.str("health").isEmpty() } && p.me?.yes("helper") != true) Sub(t("건강 정보는 PC 의 RackUp 이 관리 권한으로 켜져 있어야 모두 나옵니다.", "Full health data needs admin rights turned on in RackUp on the PC.")) } } }
    }
}

// ── 전원 · 켜짐 기록 ──
fun actName(a: String) = when (a) { "shutdown" -> t("끄기", "Shut down"); "restart" -> t("다시 시작", "Restart"); "sleep" -> t("절전", "Sleep"); "hibernate" -> t("최대 절전", "Hibernate"); "lock" -> t("화면 잠금", "Lock"); "signout" -> t("로그아웃", "Sign out"); else -> a }
@Composable
fun PowerPage(p: Pc, back: (() -> Unit)?) {
    val st = rememberLoad(p, p.powerTurn) { Hub.askObj(p, "power.state") }; val lg = rememberLoad(p, p.seen.boot) { Hub.askObj(p, "power.log", obj("days" to 30)) }; var secs by rememberSaveable { mutableStateOf("0") }; var left by remember { mutableLongStateOf(0L) }
    val o = st.value; LaunchedEffect(o) { left = o?.long("left") ?: 0; while (left > 0) { kotlinx.coroutines.delay(1000); left-- } }
    NowPage(t("전원", "Power"), stateText(p), back) {
        if (o != null && o.str("act").isNotEmpty() && left > 0) NowBox { Body(t("${Fmt.dur(left)} 뒤 ${actName(o.str("act"))}", "${actName(o.str("act"))} in ${Fmt.dur(left)}"), bold = true); if (p.operate) NowBtn(t("취소", "Cancel it"), kind = Kind.FILL) { Act.run(p, "power.cancel") { st.again() } } }
        if (p.operate) NowSection(t("지금 하기", "Do it")) {
            NowChips(listOf("0" to t("바로", "Now"), "60" to t("1분 뒤", "In 1 min"), "600" to t("10분 뒤", "In 10 min"), "3600" to t("1시간 뒤", "In 1 hour")), secs) { secs = it }; Spacer(Modifier.height(2.dp))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { (o?.strs("acts") ?: emptyList()).forEach { a -> NowBtn(actName(a), icon = when (a) { "shutdown" -> Icons.Outlined.PowerSettingsNew; "restart" -> Icons.Outlined.RestartAlt; "sleep", "hibernate" -> Icons.Outlined.Bedtime; "lock" -> Icons.Outlined.Lock; else -> Icons.Outlined.PersonOff }) { val n = secs.toInt(); val w = if (n == 0) "" else t("${Fmt.dur(n.toLong())} 뒤 ", " in ${Fmt.dur(n.toLong())}")
                Act.sure(p, t("${p.name}: ${w}${actName(a)}", "${p.name}: ${actName(a)}$w"), when (a) { "lock" -> t("화면만 잠급니다. 프로그램은 그대로입니다.", "Only locks the screen. Programs keep running."); "sleep", "hibernate" -> if (p.macs.isEmpty()) t("휴대폰에서 다시 깨우지 못할 수 있습니다. 이 PC 의 깨우기 주소를 아직 모릅니다.", "You may not be able to wake it from the phone: its wake address is not known yet.") else t("다시 켜려면 '깨우기'를 쓰거나 PC 의 전원 단추를 누르세요.", "Use “Wake up” or the PC's power button to bring it back."); else -> t("저장하지 않은 내용이 있으면 Windows 가 멈추고 기다릴 수 있습니다.", "Windows may pause and wait if something is unsaved.") }, actName(a), "power.do", obj("act" to a, "secs" to n)) { st.again() } } } }
        }
        if (o != null && p.operate && p.since("0.11.0")) Quiet(p, o) { st.again() }
        Loaded(lg) { q -> val now = q.long("now"); val e = remember(q) { q.objs("entries").reversed() }; val sg = remember(q) { segments(e.map { it.long("t") to it.str("kind") }, now) }; val lost = e.filter { it.str("kind") == "lost" }.map { it.long("t") }; Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            NowSection(t("켜져 있던 시간", "Uptime")) {
                Body(listOfNotNull(q.dblOrNull("up")?.let { t("최근 7일 $it%", "$it% of the last 7 days") }, q.dblOrNull("up30")?.let { t("30일 $it%", "$it% of 30 days") }, q.int("lost30").takeIf { it > 0 }?.let { t("갑자기 꺼짐 ${it}번", "$it sudden loss" + if (it > 1) "es" else "") }).joinToString(" · ")); val l = LocalLook.current
                val days = (0 until 14).map { Calendar.getInstance().apply { set(Calendar.HOUR_OF_DAY, 0); set(Calendar.MINUTE, 0); set(Calendar.SECOND, 0); set(Calendar.MILLISECOND, 0); add(Calendar.DATE, -it) }.timeInMillis / 1000 }
                days.forEach { d0 -> val sum = sg.filter { it.kind == "on" }.sumOf { (minOf(it.b, d0 + 86400) - maxOf(it.a, d0)).coerceAtLeast(0) }; val known = q.long("first") < d0 + 86400; Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) { Sub(Fmt.day(d0), Modifier.width(96.dp), 1); DayBar(d0, sg, lost, Fmt.day(d0) + " " + Fmt.dur(sum), Modifier.weight(1f)); Sub(if (!known) "-" else Fmt.dur(sum), Modifier.width(84.dp), 1) } }
                FlowRow(Modifier.padding(top = 4.dp), Arrangement.spacedBy(14.dp)) { listOf(l.accent to t("켜짐", "On"), l.accent.copy(alpha = .3f) to t("절전", "Asleep"), l.danger to t("갑자기 꺼짐", "Lost suddenly")).forEach { (c, n) -> Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) { Dot(c); Sub(n) } } }
            }
            if (p.since("0.10.0")) PowerCal(p)
            NowSection(t("기록 (30일)", "Log (30 days)"), if (p.has("care") && p.since("0.11.0")) t("누르면 그때 있었던 일을 봅니다.", "Tap a line to see what happened around then.") else null) { if (e.isEmpty()) Sub(t("아직 기록이 없습니다.", "Nothing yet.")); val l = LocalLook.current; e.reversed().take(80).forEach { x -> Row((if (p.has("care") && p.since("0.11.0")) Modifier.fillMaxWidth().clickable { Ui.moment = x.long("t"); Ui.page = "care" } else Modifier).padding(vertical = 5.dp), Arrangement.spacedBy(12.dp)) { Box(Modifier.padding(top = 5.dp)) { Dot(when (x.str("kind")) { "on", "wake" -> l.good; "lost" -> l.danger; else -> l.ctl }) }; Column { Body(x.str("text")); Sub(Fmt.at(x.long("t"))) } } } }
        } }
    }
}

// ── 이벤트 ──
private fun chan(c: String) = when (c) { "System" -> t("시스템", "System"); "Application" -> t("프로그램", "Application"); "Setup" -> t("설치", "Setup"); "Security" -> t("보안", "Security"); else -> c.removePrefix("Microsoft-Windows-").removeSuffix("/Operational") }
@Composable
fun Events(p: Pc, back: (() -> Unit)?) {
    val ch = rememberLoad(p) { (Hub.ask(p, "evt.channels") as? org.json.JSONArray).strs() }; var c by rememberSaveable { mutableStateOf("System") }; var lv by rememberSaveable { mutableStateOf("3") }; var h by rememberSaveable { mutableStateOf("24") }; var open by remember { mutableStateOf<JSONObject?>(null) }; val l = LocalLook.current
    val s = rememberLoad(p, c, lv, h) { Hub.askList(p, "evt.read", obj("channel" to c, "level" to lv.toInt(), "hours" to h.toInt(), "max" to 300)) }
    fun color(x: Int) = when (x) { 1, 2 -> l.danger; 3 -> l.warn; else -> l.ctl }
    fun name(x: Int) = when (x) { 1 -> t("심각", "Critical"); 2 -> t("오류", "Error"); 3 -> t("경고", "Warning"); else -> t("정보", "Information") }
    NowPage(t("이벤트", "Events"), s.value?.let { t("${it.size}개", "${it.size} entries") } ?: p.name, back, { IconBtn(Icons.Outlined.Refresh, t("새로 고침", "Refresh"), !s.busy) { s.again() } }, full = true) {
        LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = 24.dp)) {
            item { Column(Modifier.nowColumn().padding(horizontal = 16.dp, vertical = 4.dp), Arrangement.spacedBy(10.dp)) { Row(Modifier.horizontalScroll(rememberScrollState())) { val cs = ch.value ?: listOf("System", "Application"); cs.forEach { k -> Box(Modifier.padding(end = 8.dp)) { NowChips(listOf(k to chan(k)), c) { c = it } } } }; NowChips(listOf("2" to t("오류만", "Errors"), "3" to t("경고까지", "Warnings too"), "0" to t("모두", "All")), lv) { lv = it }; NowChips(listOf("24" to t("하루", "1 day"), "168" to t("7일", "7 days"), "720" to t("30일", "30 days")), h) { h = it } } }
            val v = s.value; if (v == null || s.busy && v.isEmpty()) item { if (s.error != null) NowEmpty(s.error!!, t("다시 하기", "Try again")) { s.again() } else Box(Modifier.fillMaxWidth().padding(48.dp), Alignment.Center) { NowDots() } } else if (v.isEmpty()) item { NowEmpty(t("이 기간에는 기록이 없습니다.", "Nothing in this period.")) }
            else items(v) { x -> Column(Modifier.nowColumn()) { Line({ open = x }) { Dot(color(x.int("level"))); Column(Modifier.weight(1f)) { Body(x.str("msg").ifEmpty { x.str("source") }, max = 2); Sub("${name(x.int("level"))} · ${x.str("source")} ${x.int("id")} · ${Fmt.at(x.long("t"))}", max = 1) } }; HorizontalDivider(Modifier.padding(horizontal = 16.dp), color = l.line) } }
        }
    }
    open?.let { x -> Sheet(x.str("source"), { open = null }) { KV(t("등급", "Level"), name(x.int("level"))); KV(t("번호", "Event ID"), x.str("id")); KV(t("때", "Time"), Fmt.date(x.long("t")) + " " + Fmt.clock(x.long("t"))); androidx.compose.foundation.text.selection.SelectionContainer { Body(x.str("msg")) } } }
}
