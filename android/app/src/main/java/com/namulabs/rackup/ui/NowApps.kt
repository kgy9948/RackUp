// 그 PC 의 Now 앱: 상태 · 켜기 · 끄기 · 앱마다의 일 · 업데이트(그 PC 의 LauncherNow 가 맡음)
package com.namulabs.rackup.ui

import android.graphics.BitmapFactory
import android.util.Base64
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.grid.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.unit.dp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*
import org.json.JSONObject

private object Icons64 { val m = mutableStateMapOf<String, ImageBitmap>(); private var from = ""
    suspend fun get(p: Pc) { if (from == p.id && m.isNotEmpty()) return; runCatching { val o = Hub.askObj(p, "now.icons"); val r = withContext(Dispatchers.Default) { o.keys().asSequence().toList().mapNotNull { k -> runCatching { val b = Base64.decode(o.str(k).substringAfter("base64,"), Base64.DEFAULT); BitmapFactory.decodeByteArray(b, 0, b.size)?.asImageBitmap()?.let { k to it } }.getOrNull() } }; m.putAll(r); from = p.id } } }

@Composable
fun NowApps(p: Pc, back: (() -> Unit)?) {
    val s = rememberLoad(p, every = 5000) { Hub.askObj(p, "now.list") }; LaunchedEffect(p.nowTurn) { if (p.nowTurn > 0) { delay(400); s.again() } }; LaunchedEffect(p) { Icons64.get(p) }
    var open by remember { mutableStateOf<String?>(null) }; var job by remember { mutableStateOf<String?>(null) }; val o = s.value; val apps = o?.objs("apps") ?: emptyList(); val sc = rememberCoroutineScope()
    /** 그 PC 의 LauncherNow 가 하는 일을 끝날 때까지 지켜봄 */
    suspend fun watch(r: Any?): JSONObject? { var j = r as? JSONObject ?: return null; while (!j.yes("done") && j.str("id").isNotEmpty()) { delay(900); j = Hub.askObj(p, "job.get", obj("id" to j.str("id"))) }; if (j.str("error").isNotEmpty()) throw RackFail("job", clean(j.str("error"), 300)); return j }
    fun long(op: String, title: String, a: JSONObject, done: (JSONObject) -> Unit) { if (job != null) return; job = title; Act.run(p, op, a, { job = null; if ((it as? RackFail)?.code != "need_proof") Ui.fail(it) }) { r -> sc.launch { try { watch(r)?.let(done) } catch (e: CancellationException) { throw e } catch (e: Throwable) { Ui.fail(e) }; job = null; s.again() } } }
    NowPage(t("Now 앱", "Now apps"), o?.let { t("${apps.size}개 가운데 ${apps.count { a -> a.yes("run") }}개 켜짐", "${apps.count { a -> a.yes("run") }} of ${apps.size} running") } ?: p.name, back, { if (o != null && o.yes("launcher") && o.yes("can")) NowBtn(t("새 버전 확인", "Check for updates"), enabled = job == null) { long("now.check", t("새 버전 확인", "Checking for updates"), JSONObject()) { j -> val n = j.optJSONObject("result")?.objs("apps")?.count { it.yes("update") } ?: 0; Act.run(p, "now.checked", obj("job" to j.str("id"))) { s.again() }; Ui.say = if (n > 0) t("새 버전이 나온 앱이 ${n}개 있습니다.", "Updates available: $n.") else t("모두 최신입니다.", "Everything is up to date.") } } }, full = true) {
        job?.let { Box(Modifier.nowColumn().padding(horizontal = 16.dp, vertical = 4.dp)) { NowBox(pad = 12.dp) { Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) { NowDots(); Body(it) } } } }
        Loaded(s) { v -> if (apps.isEmpty()) NowEmpty(v.str("why").ifEmpty { t("설치한 Now 앱을 찾지 못했습니다.", "No Now apps found on that PC.") }) else LazyVerticalGrid(GridCells.Adaptive(320.dp), Modifier.fillMaxSize(), contentPadding = PaddingValues(16.dp, 6.dp, 16.dp, 24.dp), horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            if (!v.yes("can")) item(span = { GridItemSpan(maxLineSpan) }) { Sub(t("보기만 됩니다. 앱을 다루려면 PC 의 '기기와 접속'에서 이 휴대폰에 '앱' 권한을 주세요.", "View only. To control apps, give this phone the “Apps” permission under “Devices and sessions” on the PC.")) }
            items(apps, key = { it.str("id") }) { a -> NowBox(onClick = { open = a.str("id") }, pad = 14.dp) { Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) { AppIcon(a); Column(Modifier.weight(1f)) { Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) { Body(a.str("name"), bold = true, max = 1); if (a.yes("update")) Text(t("새 버전", "Update"), color = LocalLook.current.accent, fontSize = androidx.compose.ui.unit.TextUnit(12f, androidx.compose.ui.unit.TextUnitType.Sp)) }; Sub(line(a), max = 2) }; Dot(if (a.yes("run")) LocalLook.current.good else LocalLook.current.ctl) } } }
        } }
    }
    apps.firstOrNull { it.str("id") == open }?.let { a -> AppSheet(p, a, o ?: JSONObject(), { s.again() }, { op, ti, x -> long(op, ti, x) { Ui.say = t("$ti: 끝났습니다.", "$ti: done.") } }) { open = null } }
}
private fun line(a: JSONObject) = a.str("line").ifEmpty { if (a.yes("run")) t("켜짐 · ", "Running · ") + Fmt.size(a.long("mem")) else a.str("sub") }
@Composable
private fun AppIcon(a: JSONObject) { val i = Icons64.m[a.str("id")]; if (i != null) Image(i, null, Modifier.size(40.dp)) else { val c = remember(a.str("color")) { Clr.parse(a.str("color")) ?: 0x7D90B0 }; Box(Modifier.size(40.dp).clip(RoundedCornerShape(10.dp)).background(Color(0xFF000000.toInt() or c)), Alignment.Center) { Text(a.str("name").take(1), color = Color.White) } } }

@Composable
private fun AppSheet(p: Pc, a: JSONObject, list: JSONObject, again: () -> Unit, long: (String, String, JSONObject) -> Unit, close: () -> Unit) {
    val id = a.str("id"); val name = a.str("name"); val ctl = a.optJSONObject("ctl") ?: JSONObject(); val can = list.yes("can") && p.operate; var say by remember(id) { mutableStateOf<String?>(null) }; var undo by remember(id) { mutableStateOf<JSONObject?>(null) }
    Sheet(name, close, true) {
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) { AppIcon(a); Column { Body(if (a.yes("run")) t("켜짐", "Running") + if (a.long("since") > 0) " · " + t("${Fmt.at(a.long("since"))} 부터", "since ${Fmt.at(a.long("since"))}") else "" else t("꺼짐", "Not running")); Sub(a.str("sub")) } }
        KV(t("버전", "Version"), a.str("ver") + if (a.yes("update")) " → " + a.str("latest") else ""); if (a.yes("run")) KV(t("쓰는 양", "Usage"), "CPU ${a.dbl("cpu")}% · " + Fmt.size(a.long("mem")) + if (a.int("conns") > 0) t(" · 연결 ${a.int("conns")}개", " · ${a.int("conns")} connections") else ""); a.objs("fields").forEach { KV(it.str("label"), it.str("text")) }
        a.optJSONObject("err")?.let { Text(clean(it.str("text"), 300), color = LocalLook.current.danger, fontSize = androidx.compose.ui.unit.TextUnit(13f, androidx.compose.ui.unit.TextUnitType.Sp)) }; if (ctl.str("why").isNotEmpty()) Sub(ctl.str("why"))
        say?.let { NowBox(pad = 12.dp) { Row(verticalAlignment = Alignment.CenterVertically) { Body(it, Modifier.weight(1f)); undo?.let { u -> NowBtn(t("되돌리기", "Undo")) { val q = u; undo = null; Act.run(p, "now.act", obj("id" to id, "act" to q.str("act"), "confirm" to true)) { say = t("되돌렸습니다.", "Undone."); again() } } } } } }
        if (!can) return@Sheet
        fun go(act: String, title: String, ask: String?, danger: Boolean) {
            val args = obj("id" to id, "act" to act); val done: suspend (Any?) -> Unit = { r -> val x = r as? JSONObject; val j = x?.optJSONObject("job"); undo = x?.optJSONObject("undo"); if (j != null && !j.yes("done") && j.str("id").isNotEmpty()) { say = t("$title: 하는 중입니다", "$title: working"); var k: JSONObject = j; while (!k.yes("done")) { delay(900); k = runCatching { Hub.askObj(p, "job.get", obj("id" to j.str("id"))) }.getOrNull() ?: break }; say = k.str("error").ifEmpty { t("$title: 끝났습니다", "$title: done") } } else say = x?.str("text")?.ifEmpty { null } ?: x?.str("note")?.ifEmpty { null } ?: t("$title: 했습니다", "$title: done"); again() }
            if (danger || ask != null) Act.sure(p, "$name: $title", ask ?: t("PC 에서 바로 적용됩니다.", "Applied on the PC right away."), title, "now.act", args, done = done) else Act.run(p, "now.act", args, null, done)
        }
        FlowRow(Modifier.padding(top = 6.dp), Arrangement.spacedBy(8.dp), Arrangement.spacedBy(8.dp)) {
            if (ctl.yes("start")) NowBtn(t("켜기", "Start"), kind = Kind.FILL) { go("start", t("켜기", "Start"), null, false) }
            if (ctl.yes("quit")) { NowBtn(t("저장하고 끄기", "Save and quit")) { go("quit", t("끄기", "Quit"), ctl.strOrNull("ask")?.ifEmpty { null } ?: t("보통 방법으로 끄고, 저장할 것은 앱이 저장합니다.", "Closes it the normal way. The app saves what it needs to."), true) }; NowBtn(t("다시 켜기", "Restart")) { go("restart", t("다시 켜기", "Restart"), ctl.strOrNull("ask")?.ifEmpty { null } ?: t("저장하고 끈 뒤 다시 켭니다.", "Saves, quits and starts it again."), true) } }
            if (ctl.yes("kill")) NowBtn(t("강제로 끄기", "Force close"), kind = Kind.DANGER) { go("kill", t("강제로 끄기", "Force close"), t("저장하지 않은 내용은 사라집니다.", "Unsaved work will be lost."), true) }
            if (a.yes("update") && p.admin) NowBtn(t("업데이트", "Update"), kind = Kind.FILL) { Ui.ask = Ask(t("$name 을(를) 업데이트할까요?", "Update $name?"), t("그 PC 의 NowDock 이 ${a.str("latest")} 을(를) 받아 설치합니다. 앱이 켜져 있으면 잠시 꺼집니다.", "NowDock on that PC downloads and installs ${a.str("latest")}. The app closes for a moment if it is running."), t("업데이트", "Update")) { close(); long("now.update", t("$name 업데이트", "Updating $name"), obj("id" to id, "confirm" to true)) } }
        }
        val au = a.optJSONObject("auto"); if (au?.yes("can") == true) NowToggle(t("로그인할 때 켜기", "Start at sign-in"), null, au.yes("on")) { v -> go(if (v) "auto.on" else "auto.off", t("로그인할 때 켜기", "Start at sign-in"), null, false) }
        val acts = a.objs("acts"); if (acts.isNotEmpty()) { Body(t("이 앱의 일", "App actions"), Modifier.padding(top = 6.dp), bold = true); FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { acts.forEach { q -> NowBtn(q.str("label"), kind = Kind.LINE) { go(q.str("id"), q.str("label"), q.strOrNull("ask")?.ifEmpty { null }, q.yes("danger")) } } } }
    }
}
