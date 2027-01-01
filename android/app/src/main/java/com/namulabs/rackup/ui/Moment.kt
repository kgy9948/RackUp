// 그때 보기 (PC 0.11.0 부터): 눈에 띄는 때 · 고른 때의 앞뒤에 있었던 일 · 메모 · 블랙박스. 그리고 지금 꺼도 되는지 · 조용해지면 끄기 · 알림 잠시 멈춤
package com.namulabs.rackup.ui

import android.app.DatePickerDialog
import android.app.TimePickerDialog
import android.content.Context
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
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import org.json.JSONObject
import java.util.Calendar

@Composable private fun tone(s: String) = LocalLook.current.let { when (s) { "bad" -> it.danger; "warn" -> it.warn; "good" -> it.good; else -> it.sub } }
private fun sign(k: String): ImageVector = when (k) { "power" -> Icons.Outlined.PowerSettingsNew; "alert" -> Icons.Outlined.NotificationsNone; "note" -> Icons.Outlined.EditNote; "install" -> Icons.Outlined.InstallDesktop; "start" -> Icons.Outlined.PlayArrow; "end" -> Icons.Outlined.Stop; "peer" -> Icons.Outlined.Devices; "spot" -> Icons.Outlined.TravelExplore; "door" -> Icons.Outlined.MeetingRoom; "app" -> Icons.Outlined.Apps; "auto" -> Icons.Outlined.AutoAwesome; "act" -> Icons.Outlined.Check; "snap" -> Icons.Outlined.PhotoCamera; "who" -> Icons.Outlined.Person; else -> Icons.AutoMirrored.Outlined.ListAlt }
/** 날과 시각을 차례로 고름 (지난 1년 안) */
private fun pick(c: Context, from: Long, done: (Long) -> Unit) {
    val k = Calendar.getInstance().apply { timeInMillis = (if (from > 0) from else Hub.now) * 1000 }; val dark = if ((c.resources.configuration.uiMode and android.content.res.Configuration.UI_MODE_NIGHT_MASK) == android.content.res.Configuration.UI_MODE_NIGHT_YES) android.R.style.Theme_DeviceDefault_Dialog_Alert else android.R.style.Theme_DeviceDefault_Light_Dialog_Alert
    DatePickerDialog(c, dark, { _, y, m, d -> TimePickerDialog(c, dark, { _, h, n -> k.set(y, m, d, h, n, 0); done(minOf(k.timeInMillis / 1000, Hub.now)) }, k.get(Calendar.HOUR_OF_DAY), k.get(Calendar.MINUTE), android.text.format.DateFormat.is24HourFormat(c)).show() }, k.get(Calendar.YEAR), k.get(Calendar.MONTH), k.get(Calendar.DATE)).apply { datePicker.maxDate = System.currentTimeMillis(); datePicker.minDate = System.currentTimeMillis() - 365L * 86400_000 }.show()
}

@Composable
fun Moments(p: Pc) {
    var at by rememberSaveable { mutableLongStateOf(0L) }; LaunchedEffect(Ui.moment) { if (Ui.moment > 0) { at = Ui.moment; Ui.moment = 0 } }
    if (at > 0) { androidx.activity.compose.BackHandler { at = 0 }; One(p, at, { at = it }) { at = 0 } } else All(p) { at = it }
}

@Composable
private fun All(p: Pc, go: (Long) -> Unit) {
    val s = rememberLoad(p, tick = p.careTurn) { Hub.askObj(p, "moment.list") }; var write by remember { mutableStateOf(false) }; val c = LocalContext.current
    Sub(t("PC 가 꺼졌거나 느렸던 때를 고르면, 그 앞뒤에 있었던 일을 한곳에 모아 보여 줍니다.", "Pick a time when the PC went off or was slow, and see everything around it in one place."))
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { NowBtn(t("때 고르기", "Pick a time"), kind = Kind.FILL, icon = Icons.Outlined.Schedule) { pick(c, 0, go) }; if (p.operate) NowBtn(t("메모 남기기", "Leave a note"), icon = Icons.Outlined.EditNote) { write = true } }
    Loaded(s) { o -> Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
        NowSection(t("눈에 띄는 때", "Times that stand out"), t("지난 30일의 갑자기 꺼짐과 경고입니다.", "Unexpected power losses and warnings of the last 30 days.")) { val l = o.objs("items"); if (l.isEmpty()) Sub(t("없습니다.", "None.")); l.forEach { x -> Press({ go(x.long("t")) }) { Icon(Icons.Outlined.WarningAmber, null, tint = tone(x.str("level"))); Column(Modifier.weight(1f)) { Body(x.str("text")); Sub(Fmt.at(x.long("t")) + if (x.int("n") > 0) t(" · 그 무렵 ${x.int("n")}가지 더", " · ${x.int("n")} more around then") else "") }; Icon(Icons.AutoMirrored.Outlined.KeyboardArrowRight, null, tint = LocalLook.current.sub) } } }
        NowSection(t("메모", "Notes")) { val l = o.objs("notes"); if (l.isEmpty()) Sub(t("부품을 바꾸거나 무엇을 설치한 날을 적어 두면, 나중에 그때와 견주기 쉽습니다.", "Write down when you changed a part or installed something. It helps later.")); l.forEach { x -> Press({ go(x.long("t")) }) { Column(Modifier.weight(1f)) { Body(x.str("text")); Sub(Fmt.at(x.long("t"))) }; if (p.operate) IconBtn(Icons.Outlined.Close, t("메모 지우기", "Delete note")) { drop(p, x) } } } }
        NowSection(t("블랙박스", "Black box")) { val on = o.yes("box"); NowToggle(t("바쁜 프로그램 적어 두기", "Write down the busiest programs"), t("1분에 한 번 적어, PC 가 갑자기 꺼져도 마지막에 무엇이 바빴는지 남습니다. 7일치만, 그 PC 안에만 있습니다.", "Once a minute, so the last busy programs are known even if the PC dies. Kept for 7 days on that PC only."), on, if (on) o.yes("canOff") else o.yes("canOff") && o.yes("canBox")) { v -> if (v) Act.run(p, "care.box", obj("on" to true)) { s.again() } else Ui.ask = Ask(t("블랙박스를 끌까요?", "Turn off the black box?"), t("지금까지 적은 것도 지웁니다.", "What it has written is deleted too."), t("끄기", "Turn off"), true) { Act.run(p, "care.box", obj("on" to false)) { s.again() } } } }
    } }
    if (write) InputDialog(t("메모 남기기", "Leave a note"), "", t("적기", "Save"), t("예: 램을 바꿈", "e.g. Replaced the memory"), { write = false }) { x -> if (x.isNotBlank()) Act.run(p, "note.add", obj("text" to clean(x, 300))) { p.careTurn++ } }
}
private fun drop(p: Pc, x: JSONObject) { Ui.ask = Ask(t("메모를 지울까요?", "Delete this note?"), x.str("text"), t("지우기", "Delete"), true) { Act.run(p, "note.del", obj("id" to x.str("id"))) { p.careTurn++ } } }
@Composable private fun Press(f: () -> Unit, c: @Composable RowScope.() -> Unit) = Row(Modifier.fillMaxWidth().clip(LocalLook.current.btn).clickable(onClick = f).heightIn(min = 48.dp).padding(vertical = 4.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically, c)

@Composable
private fun One(p: Pc, at: Long, go: (Long) -> Unit, list: () -> Unit) {
    var mins by rememberSaveable { mutableStateOf("15") }; val m = mins.toInt(); val s = rememberLoad(p, at, mins, tick = p.careTurn) { Hub.askObj(p, "moment.get", obj("t" to at, "mins" to m)) }; var write by remember { mutableStateOf(false) }; val c = LocalContext.current; val l = LocalLook.current
    Row(verticalAlignment = Alignment.CenterVertically) { IconBtn(Icons.AutoMirrored.Outlined.KeyboardArrowLeft, t("앞으로", "Earlier")) { go(at - m * 60) }; TextButton({ pick(c, at, go) }, Modifier.weight(1f)) { Text(Fmt.at(at), color = l.text, fontSize = 16.sp, fontWeight = FontWeight.Bold) }; IconBtn(Icons.AutoMirrored.Outlined.KeyboardArrowRight, t("뒤로", "Later"), at + 60 < Hub.now) { go(minOf(Hub.now, at + m * 60)) } }
    NowChips(listOf("5" to t("앞뒤 5분", "±5 min"), "15" to t("15분", "±15 min"), "60" to t("1시간", "±1 hour"), "180" to t("3시간", "±3 hours")), mins) { mins = it }
    Loaded(s) { o -> Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
        NowBox { Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) { Icon(if (o.str("level") == "good") Icons.Outlined.Check else Icons.Outlined.WarningAmber, null, tint = tone(o.str("level"))); Text(o.str("head"), color = l.text, fontSize = 18.sp, lineHeight = 24.sp, fontWeight = FontWeight.Bold) }; if (o.str("before").isNotEmpty()) Body(o.str("before"), Modifier.padding(top = 6.dp)) }
        val pt = remember(o) { val a = o.optJSONArray("points"); if (a == null) emptyList() else (0 until a.length()).mapNotNull { a.optJSONArray(it).nums().takeIf { r -> r.size >= 6 && r[0] != null } } }; val from = o.long("from"); val step = if (o.yes("rough")) 900L else 60L
        if (pt.size > 1) { val n = ((o.long("to") - from) / step).toInt().coerceIn(1, 400) + 1; fun row(i: Int): List<Double?> { val r = arrayOfNulls<Double>(n); pt.forEach { q -> val k = ((q[0]!!.toLong() - from) / step).toInt(); if (k in 0 until n) r[k] = q[i] }; return r.toList() }
            NowSection { Column(verticalArrangement = Arrangement.spacedBy(14.dp)) { History("CPU", from, step, remember(o) { row(1) }); History(t("메모리", "Memory"), from, step, remember(o) { row(2) }); val hot = pt.mapNotNull { it[4] }.maxOrNull() ?: 0.0; val hg = pt.mapNotNull { it[5] }.maxOrNull() ?: 0.0; if (hot + hg > 0) Body(listOfNotNull(if (hot > 0) t("CPU 온도 최고 ${Math.round(hot)}°C", "CPU up to ${Math.round(hot)}°C") else null, if (hg > 0) t("그래픽 ${Math.round(hg)}°C", "graphics ${Math.round(hg)}°C") else null).joinToString(" · ")) } } }
        val b = o.objs("busy"); if (b.isNotEmpty()) NowSection(t("바쁘던 프로그램", "Busy programs")) { b.forEach { x -> KV(x.str("name"), "CPU ${Math.round(x.dbl("cpu"))}%" + if (x.long("mem") > 0) " · " + Fmt.size(x.long("mem")) else "") } }
        NowSection(t("있었던 일", "What happened"), if (o.int("more") > 0) t("많아서 ${o.int("more")}개는 뺐습니다. 앞뒤를 좁혀 보세요.", "${o.int("more")} left out. Narrow the range to see them.") else null) { val r = o.objs("lines"); if (r.isEmpty()) Sub(t("적힌 것이 없습니다.", "Nothing was written down.")); val split = r.indexOfFirst { it.long("t") >= at }
            r.forEachIndexed { i, x -> if (i == split) Row(Modifier.padding(vertical = 4.dp), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) { Sub(Fmt.clock(at), color = l.accent); HorizontalDivider(Modifier.weight(1f), 2.dp, l.accent) }
                Row(Modifier.padding(vertical = 5.dp), Arrangement.spacedBy(10.dp)) { Sub(Fmt.clock(x.long("t")), Modifier.width(42.dp).padding(top = 2.dp)); Icon(sign(x.str("kind")), null, Modifier.size(20.dp), tint = tone(x.str("level"))); Column(Modifier.weight(1f)) { Body(x.str("text")); if (x.str("sub").isNotEmpty()) Sub(x.str("sub")) }; if (x.str("kind") == "note" && p.operate) IconBtn(Icons.Outlined.Close, t("메모 지우기", "Delete note")) { drop(p, x) } } } }
        o.strs("missing").forEach { Sub(t("보지 못한 것: ", "Could not be read: ") + it) }; if (!o.yes("box")) Sub(t("어느 프로그램이 바빴는지는 적어 두지 않았습니다. 목록의 블랙박스를 켜면 다음부터 남습니다.", "Busy programs were not recorded. Turn on the black box in the list to keep them from now on."))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) { NowBtn(t("목록", "List"), icon = Icons.AutoMirrored.Outlined.ListAlt, onClick = list); if (p.operate) NowBtn(t("이때에 메모", "Note here"), icon = Icons.Outlined.EditNote) { write = true } }
    } }
    if (write) InputDialog(t("${Fmt.at(at)} 에 메모", "Note at ${Fmt.at(at)}"), "", t("적기", "Save"), t("예: 램을 바꿈", "e.g. Replaced the memory"), { write = false }) { x -> if (x.isNotBlank()) Act.run(p, "note.add", obj("text" to clean(x, 300), "t" to at)) { p.careTurn++ } }
}

// ── 전원 쪽: 지금 꺼도 되나 · 조용해지면 ──
@Composable
fun Quiet(p: Pc, st: JSONObject, again: () -> Unit) {
    val q = st.optJSONObject("quiet"); var act by rememberSaveable { mutableStateOf("shutdown") }; var mins by rememberSaveable { mutableStateOf("10") }; val s = rememberLoad(p, tick = p.powerTurn) { Hub.askObj(p, "power.ready") }
    if (q != null && st.str("act").isEmpty()) NowBox { Body(t("조용해지면 ${actName(q.str("act"))}", "${actName(q.str("act"))} when quiet"), bold = true); val b = q.objs("busy"); Sub(if (b.isEmpty()) t("쓰는 낌새가 없어졌습니다. 조금 더 지켜보고 합니다.", "Nothing is in use now. Waiting a little longer.") else t("아직 기다리는 까닭: ", "Still waiting: ") + b.joinToString(" ") { it.str("text") }); Sub(t("${Fmt.at(q.long("until"))} 까지 조용해지지 않으면 하지 않습니다.", "Given up if it is not quiet by ${Fmt.at(q.long("until"))}.")); NowBtn(t("취소", "Cancel it"), Modifier.padding(top = 6.dp), kind = Kind.FILL) { Act.run(p, "power.cancel") { again() } } }
    NowSection(t("지금 꺼도 될까요?", "Is it fine to turn off now?")) {
        Loaded(s) { o -> Column(verticalArrangement = Arrangement.spacedBy(4.dp)) { Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) { Dot(LocalLook.current.let { if (o.yes("ok")) it.good else it.warn }); Body(if (o.yes("ok")) t("쓰는 낌새가 없습니다. 꺼도 될 것 같습니다.", "Nothing seems to be in use. It looks fine.") else if (o.objs("busy").isNotEmpty()) t("아직 쓰고 있습니다.", "It is still in use.") else t("꺼도 되는지 알 수 없습니다.", "It cannot be told whether it is fine."), Modifier.weight(1f), true); IconBtn(Icons.Outlined.Refresh, t("다시 살피기", "Look again"), !s.busy) { s.again() } }; o.objs("busy").forEach { Body("· " + it.str("text")) }; if (o.strs("unknown").isNotEmpty()) Sub(t("알 수 없는 것: ", "Not known: ") + o.strs("unknown").joinToString(" · ")) } }
        if (q == null && st.str("act").isEmpty()) Column(Modifier.padding(top = 10.dp), Arrangement.spacedBy(8.dp)) { Body(t("쓰지 않게 되면 저절로 하기", "Do it once nobody uses the PC"), bold = true); Sub(t("1분 전에 PC 화면에 알리고, 그사이 누가 쓰기 시작하면 다시 기다립니다.", "Announced on the PC one minute before. If someone returns, it waits again.")); val acts = listOf("shutdown", "restart", "sleep").filter { it in st.strs("acts") }; NowChips(acts.map { it to actName(it) }, act) { act = it }; NowChips(listOf("5" to t("5분 안 쓰면", "5 min unused"), "10" to t("10분", "10 min"), "30" to t("30분", "30 min"), "60" to t("1시간", "1 hour")), mins) { mins = it }
            NowBtn(t("조용해지면 ${actName(act)}", "${actName(act)} when quiet"), icon = Icons.Outlined.HourglassEmpty) { Act.sure(p, t("${p.name}: 조용해지면 ${actName(act)}", "${p.name}: ${actName(act)} when quiet"), t("${Fmt.dur(mins.toLong() * 60)} 동안 아무도 쓰지 않으면 합니다. 12시간 안에 그런 때가 없으면 하지 않습니다.", "Done once nobody has used it for ${Fmt.dur(mins.toLong() * 60)}. Given up if that does not happen within 12 hours."), t("기다리기", "Wait for it"), "power.quiet", obj("act" to act, "mins" to mins.toInt(), "hours" to 12)) { again() } } }
    }
}

/** 그 PC 가 보내는 알림을 잠시 멈춤 */
@Composable
fun AlertPause(p: Pc) {
    val s = rememberLoad(p, tick = p.noteTurn) { Hub.askObj(p, "alert.get") }; val o = s.value ?: return; val till = o.long("pause"); val go: (Int) -> Unit = { m -> Act.run(p, "alert.pause", obj("mins" to m)) { s.again() } }
    NowSection(t("이 PC 의 알림", "Alerts of this PC")) { if (till > Hub.now) { Body(t("${Fmt.at(till)} 까지 보내지 않습니다. 기록은 남기고, 끝나면 한 번에 알려 줍니다.", "Not sent until ${Fmt.at(till)}. They are recorded and summed up afterwards.")); NowBtn(t("다시 받기", "Resume"), kind = Kind.FILL) { go(0) } } else FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { Sub(t("잠시 멈추기", "Pause"), Modifier.align(Alignment.CenterVertically)); listOf(30 to t("30분", "30 min"), 60 to t("1시간", "1 hour"), 480 to t("8시간", "8 hours")).forEach { (m, n) -> NowBtn(n, kind = Kind.QUIET) { go(m) } } } }
}
