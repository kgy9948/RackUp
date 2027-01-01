// 네트워크 (PC 0.11.0 부터): 지켜볼 곳(주소가 살아 있는지) · 열린 문(PC 에서 연결을 기다리는 프로그램)
package com.namulabs.rackup.ui

import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import org.json.JSONObject

@Composable
fun NetPage(p: Pc, back: (() -> Unit)?) {
    var tab by rememberSaveable { mutableStateOf("spots") }
    NowPage(t("네트워크", "Network"), p.name, back) { NowChips(listOf("spots" to t("지켜볼 곳", "Watched"), "doors" to t("열린 문", "Open doors")), tab) { tab = it }; if (tab == "doors") Doors(p) else Spots(p) }
}

// ── 지켜볼 곳 ──
private fun stName(s: String) = when (s) { "up" -> t("답함", "Up"); "down" -> t("답이 없음", "Down"); "nonet" -> t("알 수 없음", "Unknown"); "off" -> t("쉼", "Paused"); else -> t("확인하는 중", "Checking") }
@Composable private fun stColor(s: String) = LocalLook.current.let { when (s) { "up" -> it.good; "down" -> it.danger; "nonet" -> it.warn; else -> it.ctl } }
private fun where(x: JSONObject) = when (x.str("kind")) { "web" -> x.str("url"); "tcp" -> x.str("host") + ":" + x.int("port"); else -> x.str("host") }
@Composable
private fun Days(x: JSONObject, m: Modifier = Modifier) { val l = LocalLook.current; val d = x.objs("days").map { it.dblOrNull("pct") }; val say = t("30일 동안 ${x.dbl("up")}% 답함", "Answered ${x.dbl("up")}% over 30 days")
    Canvas(m.fillMaxWidth().height(18.dp).semantics { contentDescription = say }) { val w = size.width / 30; val v = List<Double?>((30 - d.size).coerceAtLeast(0)) { null } + d.takeLast(30); v.forEachIndexed { i, q -> drawRoundRect(if (q == null) l.surface2 else if (q >= 99.5) l.good else if (q >= 90) l.warn else l.danger, Offset(i * w, 0f), Size(w - 2.dp.toPx(), size.height), CornerRadius(2.dp.toPx())) } } }
@Composable
private fun Spots(p: Pc) {
    val s = rememberLoad(p, every = 20000, tick = p.spotTurn) { Hub.askObj(p, "spot.list") }; var open by remember { mutableStateOf<String?>(null) }; var edit by remember { mutableStateOf<JSONObject?>(null) }
    Sub(t("웹 사이트, 서버, 공유기 같은 주소가 살아 있는지 그 PC 가 확인하고, 끊기면 알립니다.", "That PC checks whether a website, server or router answers, and tells you when it stops.")); if (p.admin) NowBtn(t("지켜볼 곳 더하기", "Add an address"), kind = Kind.FILL, icon = Icons.Outlined.Add) { edit = JSONObject() }
    Loaded(s) { o -> val l = o.objs("items"); Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { if (l.isEmpty()) NowEmpty(if (p.admin) t("집의 서버나 공유기, 내 홈페이지를 더해 두면 끊겼을 때 바로 압니다.", "Add your home server, router or website to know right away when it stops.") else t("아직 없습니다. 관리자 접속으로 더할 수 있습니다.", "None yet. An admin connection can add them."))
        l.sortedByDescending { it.str("state") == "down" }.forEach { x -> NowBox(onClick = { open = x.str("id") }, pad = 14.dp) { Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) { Dot(stColor(x.str("state"))); Body(x.str("name"), Modifier.weight(1f), true); Sub(stName(x.str("state"))) }; Sub(where(x), max = 1); if (x.str("why").isNotEmpty()) Sub(x.str("why"), color = LocalLook.current.warn); Days(x, Modifier.padding(top = 6.dp)); Sub(listOfNotNull(x.dblOrNull("up")?.let { "$it%" }, if (x.str("state") == "up") x.dblOrNull("ms")?.let { "${Math.round(it)} ms" } else null, if (x.str("state") == "down") t("${Fmt.at(x.long("since"))} 부터", "since ${Fmt.at(x.long("since"))}") else null).joinToString(" · ")) } }
        l.firstOrNull { it.str("id") == open }?.let { x -> Sheet(x.str("name"), { open = null }, true) {
            KV(t("주소", "Address"), where(x)); KV(t("상태", "State"), stName(x.str("state")) + if (x.str("why").isNotEmpty()) "\n" + x.str("why") else ""); KV(t("간격", "Every"), t("${x.int("mins")}분", "${x.int("mins")} min")); KV(t("마지막 확인", "Last check"), Fmt.at(x.long("at"))); KV(t("30일 동안", "Over 30 days"), x.dblOrNull("up")?.let { t("$it% 답함", "$it% answered") } ?: ""); if (x.long("cert") > 0) KV(t("인증서 기한", "Certificate until"), Fmt.date(x.long("cert"))); Days(x)
            Body(t("끊긴 기록", "Outages"), Modifier.padding(top = 10.dp), true); val h = x.objs("hist"); if (h.isEmpty()) Sub(t("아직 없습니다.", "Nothing yet.")); h.forEach { y -> KV(Fmt.at(y.long("t")), if (y.str("kind") == "down") t("답이 없음", "Stopped answering") + if (y.str("why").isNotEmpty()) "\n" + y.str("why") else "" else t("다시 답함", "Answers again") + if (y.long("down") > 0) " · " + Fmt.dur(y.long("down")) else "") }
            FlowRow(Modifier.padding(top = 10.dp), Arrangement.spacedBy(8.dp)) { if (p.operate) NowBtn(t("지금 확인", "Check now"), kind = Kind.FILL) { Act.run(p, "spot.check", obj("id" to x.str("id"))) { s.again() } }; if (p.admin) { NowBtn(t("바꾸기", "Edit")) { open = null; edit = x }; NowBtn(t("지우기", "Remove"), kind = Kind.QUIET) { open = null; Act.sure(p, t("그만 지켜볼까요?", "Stop watching?"), t("${x.str("name")} 과(와) 그 기록을 지웁니다.", "Removes ${x.str("name")} and its history."), t("지우기", "Remove"), "spot.del", obj("id" to x.str("id"))) { s.again() } } } }
        } } } }
    edit?.let { e -> SpotForm(p, e, { edit = null }) { edit = null; s.again() } }
}
@Composable
private fun SpotForm(p: Pc, x: JSONObject, close: () -> Unit, done: () -> Unit) {
    var kind by rememberSaveable { mutableStateOf(x.str("kind").ifEmpty { "web" }) }; var url by rememberSaveable { mutableStateOf(x.str("url")) }; var host by rememberSaveable { mutableStateOf(x.str("host")) }; var port by rememberSaveable { mutableStateOf(x.int("port").takeIf { it > 0 }?.toString() ?: "") }; var name by rememberSaveable { mutableStateOf(x.str("name")) }; var mins by rememberSaveable { mutableStateOf(x.int("mins").takeIf { it > 0 }?.toString() ?: "5") }; var tell by rememberSaveable { mutableStateOf(x.length() == 0 || x.yes("tell")) }; var on by rememberSaveable { mutableStateOf(x.length() == 0 || x.yes("on")) }; var self by rememberSaveable { mutableStateOf(x.yes("self")) }; var bad by remember { mutableStateOf("") }
    Sheet(if (x.length() == 0) t("지켜볼 곳 더하기", "Add an address") else t("지켜볼 곳 바꾸기", "Edit"), close, true) { Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        NowChips(listOf("web" to t("웹 페이지", "Web page"), "tcp" to t("포트", "Port"), "ping" to t("핑", "Ping")), kind) { kind = it }; val one = KeyboardOptions(keyboardType = KeyboardType.Uri, autoCorrectEnabled = false)
        if (kind == "web") { NowField(url, { url = it.trim() }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("주소", "Address")) }, placeholder = { Text("https://example.com/") }, keyboardOptions = one); NowToggle(t("직접 만든 인증서도 괜찮음", "Accept a self-made certificate"), t("NAS 나 공유기의 관리 화면처럼 브라우저가 경고하는 곳일 때만.", "Only for places browsers warn about, such as a NAS or router page."), self) { self = it } }
        else { NowField(host, { host = it.trim() }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("주소나 이름", "Address or name")) }, placeholder = { Text("192.168.0.1") }, keyboardOptions = one); if (kind == "tcp") NowField(port, { port = it.filter { c -> c in '0'..'9' }.take(5) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("포트", "Port")) }, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number)) }
        NowField(name, { name = it.take(40) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("이름 (선택)", "Name (optional)")) }); Sub(t("얼마나 자주", "How often")); NowChips(listOf("1" to t("1분", "1 min"), "5" to t("5분", "5 min"), "15" to t("15분", "15 min"), "60" to t("1시간", "1 hour")), mins) { mins = it }
        NowToggle(t("끊기거나 이어지면 알리기", "Tell me when it stops or returns"), null, tell) { tell = it }; if (x.length() > 0) NowToggle(t("지켜보기", "Watching"), null, on) { on = it }; if (bad.isNotEmpty()) Body(bad, color = LocalLook.current.danger)
        NowBtn(if (x.length() == 0) t("더하기", "Add") else t("저장", "Save"), kind = Kind.FILL) { bad = ""; Act.run(p, "spot.set", obj("id" to x.str("id"), "name" to clean(name, 40), "kind" to kind, "url" to url, "host" to host, "port" to (port.toIntOrNull() ?: 0), "mins" to mins.toInt(), "on" to on, "tell" to tell, "self" to self), { bad = Ui.why(it) }) { done() } }
    } }
}

// ── 열린 문 ──
@Composable
private fun Doors(p: Pc) {
    val s = rememberLoad(p, tick = p.careTurn) { Hub.askObj(p, "door.list") }; Sub(t("다른 프로그램이나 기기가 들어올 수 있게 기다리고 있는 프로그램들입니다.", "Programs on that PC that are waiting for others to connect."))
    Loaded(s) { o -> val l = o.objs("items"); val open = { x: JSONObject -> x.int("reach") > 0 && x.str("wall") != "blocked" }; val nw = l.filter { it.yes("new") }; val out = l.filter { !it.yes("new") && open(it) }; val inn = l.filter { !it.yes("new") && !open(it) }; var all by rememberSaveable { mutableStateOf(false) }
        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            if (l.any { it.str("wall") in listOf("off", "none") }) NowBox { Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) { Icon(Icons.Outlined.GppMaybe, null, tint = LocalLook.current.warn); Body(t("지금 이어진 네트워크에서 방화벽이 꺼져 있습니다. 같은 네트워크의 기기가 아래의 문에 모두 닿을 수 있습니다.", "The firewall is off for the network that PC is on. Every device there can reach the doors below.")) } }
            if (nw.isNotEmpty()) NowSection(t("전에 없던 문 ${nw.size}개", "${nw.size} new door${if (nw.size == 1) "" else "s"}"), t("직접 켠 프로그램이 맞으면 ‘괜찮음’을 누르세요.", "If you started these programs yourself, press “It is fine”.")) { nw.forEach { x -> Door(x); if (p.operate) NowBtn(t("괜찮음", "It is fine")) { Act.run(p, "door.ok", obj("ids" to listOf(x.str("id")))) { s.again() } } } }
            NowSection(t("다른 기기가 닿을 수 있는 문", "Doors other devices can reach"), t("PC 의 방화벽 규칙으로 어림한 것입니다.", "Estimated from the firewall rules of that PC.")) { if (out.isEmpty()) Sub(t("없습니다.", "None.")); out.forEach { Door(it) } }
            if (inn.isNotEmpty()) { NowBtn(if (all) t("접기", "Hide") else t("그 PC 안에서만 쓰거나 막힌 문 ${inn.size}개", "${inn.size} used on that PC only, or blocked"), kind = Kind.QUIET) { all = !all }; if (all) NowSection { inn.forEach { Door(it) } } }
            if (p.admin) NowSection { NowToggle(t("새 문이 열리면 알리기", "Tell me when a new door opens"), t("그 PC 가 2분마다 봅니다.", "That PC looks every 2 minutes."), o.yes("watch")) { v -> Act.run(p, "door.watch", obj("on" to v)) { s.again() } } }
        } }
}
@Composable
private fun Door(x: JSONObject) = Column(Modifier.fillMaxWidth().padding(vertical = 6.dp)) { val n = x.optJSONArray("ports"); Body(x.str("name") + "  ·  " + (if (n != null && n.length() > 1) "${n.optInt(0)} … ${n.optInt(n.length() - 1)}" else x.int("port").toString()) + " " + x.str("proto").uppercase(), bold = true); Sub(listOf(x.str("what"), x.str("svc"), x.str("say")).filter { it.isNotEmpty() }.joinToString(" · ")); if (x.str("care").isNotEmpty()) Sub(x.str("care"), color = LocalLook.current.warn) }
