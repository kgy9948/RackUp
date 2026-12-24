// PC 의 메모리(0.9.2 부터): 지금 · 비우기 · 자동 정리 · 새는 앱 · 기록
package com.namulabs.rackup.ui

import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import org.json.JSONObject

private fun what(s: String) = when (s) { "apps" -> t("쉬는 앱", "idle apps"); "ws" -> t("모든 앱", "all apps"); "modified" -> t("바뀐 캐시 쓰기", "modified pages written"); "cache" -> t("파일 캐시", "file cache"); "low" -> t("덜 쓰는 캐시", "least used cache"); "standby" -> t("캐시", "cache"); "combine" -> t("같은 내용 합치기", "same pages merged"); else -> s }
fun memLevel(s: String) = when (s) { "apps" -> t("쉬는 앱에서 돌려받기", "Take back from idle apps"); "light" -> t("가볍게 비우기", "Light clean-up"); "standby" -> t("캐시 비우기", "Clear the cache"); else -> t("모두 비우기", "Empty everything") }
private fun preset(s: String) = when (s) { "off" -> t("끔", "Off"); "optimal" -> t("최적", "Light"); "efficient" -> t("효율", "Balanced"); "extreme" -> t("극한", "Strong"); "custom" -> t("직접", "Custom"); else -> s }
private fun by(s: String) = when { s == "idle" -> t("자리를 비운 동안", "While away"); s == "full" -> t("게임 시작", "Game started"); s.startsWith("auto:") -> t("자동", "Automatic") + " · " + preset(s.drop(5)); else -> s }

@Composable
fun PcMemory(p: Pc, back: (() -> Unit)?) {
    var tab by rememberSaveable { mutableStateOf("now") }; DisposableEffect(p) { Hub.want(p, "stats", true); onDispose { Hub.want(p, "stats", false) } }
    NowPage(t("메모리", "Memory"), p.name, back, full = true) {
        Row(Modifier.nowColumn().padding(horizontal = 16.dp).horizontalScroll(rememberScrollState())) { NowChips(listOf("now" to t("지금", "Now"), "auto" to t("자동 정리", "Automatic"), "leak" to t("새는 앱", "Leaks"), "log" to t("기록", "History")), tab) { tab = it } }
        Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).nowColumn().padding(16.dp), Arrangement.spacedBy(12.dp)) { when (tab) { "now" -> Now(p); "auto" -> Auto(p); "leak" -> Leaks(p); else -> Past(p) }; Spacer(Modifier.height(16.dp)) }
    }
}
@Composable
private fun Now(p: Pc) {
    val s = rememberLoad(p, tick = p.memTurn, every = 5000) { Hub.askObj(p, "mem.status") }; val m = p.stats?.optJSONObject("mem"); val o = s.value; var got by remember { mutableStateOf<JSONObject?>(null) }
    if (m == null) Box(Modifier.fillMaxWidth().padding(30.dp), Alignment.Center) { NowDots() } else NowSection(null) {
        Body(t("${Fmt.size(m.long("used"))} / ${Fmt.size(m.long("total"))} 쓰는 중", "${Fmt.size(m.long("used"))} of ${Fmt.size(m.long("total"))} in use") + " · " + Fmt.pct(m.dbl("pct")), bold = true); Meter((m.dbl("pct") / 100).toFloat()); Spacer(Modifier.height(4.dp)); Spark(p.mem)
        KV(t("쓸 수 있음", "Available"), Fmt.size(m.long("avail"))); if (o != null) { if (o.long("packed") > 0) KV(t("압축해 둔 것", "Compressed"), Fmt.size(o.long("packed"))); if (o.yes("detail")) { KV(t("캐시", "Cache"), Fmt.size(o.long("standby")) + t(" (바로 비울 수 있음)", " (reclaimable)")); KV(t("바뀐 캐시", "Modified"), Fmt.size(o.long("modified"))); KV(t("비어 있음", "Free"), Fmt.size(o.long("zero"))) } else Sub(t("캐시를 나눠 보려면 PC 에서 관리 권한을 켜야 합니다.", "Splitting up the cache needs admin rights turned on at the PC.")) }
        KV(t("약속한 양", "Committed"), "${Fmt.size(m.long("commit"))} / ${Fmt.size(m.long("commitMax"))}"); o?.objs("pages")?.forEach { x -> KV(t("페이지 파일", "Page file"), "${Fmt.size(x.long("used"))} / ${Fmt.size(x.long("size"))}") }
    }
    if (!p.operate) { Sub(t("이 휴대폰은 보기만 허락받아 비울 수 없습니다.", "This phone may only view, so it cannot free memory.")); return }
    NowSection(t("비우기", "Free memory"), t("쓰는 메모리가 많아도 '쓸 수 있음'이 넉넉하면 비울 필요가 없습니다.", "If plenty is available, there is no need to free any.")) {
        fun go(l: String) { got = null; Act.run(p, "mem.clean", obj("level" to l)) { got = it as? JSONObject; p.memTurn++ } }
        listOf("apps" to t("앱들이 잠시 조금 느려질 수 있습니다", "Programs may be a little slower for a moment"), "light" to t("덜 쓰는 캐시만 비웁니다", "Clears only the least used cache"), "standby" to t("자주 쓰던 파일을 다시 읽느라 잠시 느려질 수 있습니다", "Files need to be read again, so things may slow down briefly"), "all" to t("몇 분 동안 눈에 띄게 느려질 수 있습니다", "Things may be noticeably slower for a few minutes")).forEach { (l, w) -> Row(Modifier.padding(vertical = 4.dp), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) { Column(Modifier.weight(1f)) { Body(memLevel(l)); Sub(w) }; NowBtn(t("하기", "Do it"), enabled = Act.busy == 0) { if (l == "all") Ui.ask = Ask(t("모두 비울까요?", "Empty everything?"), t("모든 앱의 메모리와 캐시를 비웁니다. 몇 분 동안 눈에 띄게 느려질 수 있습니다.", "Empties every program and all caches. Things may be noticeably slower for a few minutes."), t("비우기", "Empty")) { go(l) } else go(l) } } }
        got?.let { r -> val f = r.long("freed"); Body(if (f > 20L shl 20) t("${Fmt.size(f)} 비웠습니다", "Freed ${Fmt.size(f)}") else t("거의 달라지지 않았습니다", "Hardly any change"), bold = true); Sub("${Fmt.size(r.long("before"))} → ${Fmt.size(r.long("after"))} · " + r.strs("done").joinToString { what(it) }) }
    }
}
@Composable
private fun Auto(p: Pc) {
    val s = rememberLoad(p, tick = p.memTurn) { Hub.askObj(p, "mem.auto") }; var num by remember { mutableStateOf("") }
    Loaded(s) { o -> val q = o.optJSONObject("set") ?: JSONObject(); val can = o.yes("can"); fun set(vararg kv: Pair<String, Any?>) = Act.run(p, "mem.set", obj(*kv)) { s.again() }
        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            if (!can) NoRight(t("저절로 하는 일", "Automatic work")); o.str("why").takeIf { it.isNotEmpty() }?.let { NowBox { Body(it) } }
            if (o.str("state") == "ask" || q.str("who").isNotEmpty() && o.optJSONObject("memnow")?.yes("run") == true) NowSection(t("누가 정리할까요", "Who does the cleaning"), t("그 PC 에 MemUp 도 있습니다. 둘이 함께 하면 서로 방해하니 하나만 맡깁니다.", "MemUp is on that PC too. They would get in each other's way, so only one does it.")) { NowChips(listOf("rackup" to "RackUp", "memnow" to "MemUp"), q.str("who")) { if (can) set("who" to it) } }
            NowSection(t("저절로 비우기", "Automatic clean-up")) { val v = q.str("preset"); NowChips(listOf("off", "optimal", "efficient", "extreme", "custom").map { it to preset(it) }, v) { if (can) set("preset" to it) }
                Sub(when (v) { "optimal" -> t("남은 메모리가 15% 아래로 떨어지면 덜 쓰는 캐시만 비웁니다. 느려지는 일이 거의 없습니다.", "Below 15% free, clears only the least used cache. Hardly ever slows anything down."); "efficient" -> t("25% 아래면 캐시를 비우고, 쉬는 앱의 메모리를 돌려받습니다. 10분에 한 번까지.", "Below 25% free, clears the cache and takes memory back from idle apps. At most every 10 minutes."); "extreme" -> t("40% 아래면 3분마다 모두 비웁니다. 앱이 잠깐씩 느려질 수 있습니다.", "Below 40% free, empties everything every 3 minutes. Apps may be briefly slow."); "custom" -> t("기준과 비울 것을 직접 정합니다.", "You choose the threshold and what to free."); else -> t("스스로 비우지 않습니다.", "Never cleans by itself.") })
                if (v == "custom") { FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { NowBtn(t("${q.int("pct")}% 를 넘으면", "Above ${q.int("pct")}%"), enabled = can) { num = "pct" }; NowBtn(t("${q.int("mins")}분에 한 번까지", "At most every ${q.int("mins")} min"), enabled = can) { num = "mins" } }; val w = q.strs("what"); listOf("apps", "low", "standby", "modified", "combine").forEach { k -> NowToggle(what(k).replaceFirstChar { it.uppercase() }, null, k in w, can) { on -> set("what" to if (on) w + k else w - k) } } } }
            NowSection(t("이럴 때는 이렇게", "Special moments")) {
                NowToggle(t("게임이나 전체 화면일 때", "Games and full screen"), t("시작할 때 캐시를 한 번 비우고, 하는 동안에는 건드리지 않습니다", "Clears the cache once at the start, then leaves things alone"), q.yes("full"), can) { set("full" to it) }; NowToggle(t("자리를 비웠을 때", "When you are away"), t("5분 넘게 쓰지 않으면 캐시를 한 번 비웁니다", "Clears the cache once after 5 minutes without input"), q.yes("idle"), can) { set("idle" to it) }
                NowToggle(t("오래 최소화해 둔 앱", "Apps minimised for long"), t("10분이 넘으면 메모리를 한 번 돌려받습니다", "Takes memory back once after 10 minutes"), q.yes("min"), can) { set("min" to it) }; NowToggle(t("계속 늘기만 하는 앱", "Apps that keep growing"), t("확실할 때만 돌려받고 알려 줍니다", "Only when it is clear: takes memory back and tells you"), q.yes("guard"), can) { set("guard" to it) } }
            NowSection(t("미리 알려 주기", "Warnings")) { NowToggle(t("곧 찰 것 같을 때", "About to fill up"), t("지금 추세로 20분 안에 차면", "If it would be full within 20 minutes"), q.yes("forecast"), can) { set("forecast" to it) }; NowToggle(t("한도에 가까울 때", "Close to the limit"), t("RAM 과 페이지 파일을 더한 한도의 90%", "Above 90% of RAM plus page file"), q.yes("paging"), can) { set("paging" to it) } }
            val skip = q.strs("skip"); if (skip.isNotEmpty()) NowSection(t("정리에서 뺀 프로그램", "Left out")) { skip.forEach { x -> Row(verticalAlignment = Alignment.CenterVertically) { Body(x, Modifier.weight(1f)); if (can) NowBtn(t("다시 넣기", "Put back"), kind = Kind.QUIET) { set("skip" to skip - x) } } } }
            val lims = q.objs("limits"); if (lims.isNotEmpty()) NowSection(t("늘 거는 메모리 상한", "Standing memory limits")) { lims.forEach { x -> KV(x.str("exe"), when (x.str("mode")) { "low" -> t("늘 먼저 밀려나기", "Always gives way"); "hard" -> t("강하게 ${Fmt.size(x.long("mb") shl 20)}", "Hard ${Fmt.size(x.long("mb") shl 20)}"); else -> Fmt.size(x.long("mb") shl 20) }) } }
            if (o.objs("tunes").isNotEmpty()) NowSection(t("Windows 설정", "Windows settings"), t("언제든 원래대로 돌릴 수 있습니다.", "Can be put back at any time.")) { o.objs("tunes").forEach { x -> val id = x.str("id"); val (n, d, more) = when (id) { "kernelram" -> Triple(t("Windows 핵심을 RAM 에 두기", "Keep the Windows core in RAM"), t("다시 시작한 뒤에 바뀝니다. RAM 16 GB 이상에서만 권합니다", "Takes effect after a restart. Only advised with 16 GB or more"), t("다른 앱이 쓸 RAM 이 수백 MB 줄어듭니다.", "Other apps lose a few hundred MB of RAM.")); "edgeboost" -> Triple(t("Edge 가 미리 켜져 있지 않게", "Stop Edge from starting early"), t("Edge 를 거의 쓰지 않을 때 메모리를 아낍니다", "Saves memory if you rarely use Edge"), t("Edge 를 닫으면 웹 알림도 멈추고, 설정에 '조직에서 관리'라고 나올 수 있습니다.", "Web notifications stop when Edge is closed, and Edge may say it is managed.")); "bgapps" -> Triple(t("Store 앱이 뒤에서 돌지 않게", "Stop Store apps in the background"), t("그 PC 의 지금 사용자만", "Only that PC's current user"), t("날씨나 메일 같은 앱의 알림이 늦어질 수 있습니다.", "Weather or mail notifications may be late.")); else -> Triple(id, "", "") }
                NowToggle(n, d, x.yes("on"), can) { on -> Act.sure(p, if (on) t("$n: 켤까요?", "Turn on “$n”?") else t("$n: 원래대로 돌릴까요?", "Turn off “$n”?"), more, if (on) t("켜기", "Turn on") else t("되돌리기", "Turn off"), "mem.tune", obj("id" to id, "on" to on)) { s.again() } } } }
        }
        if (num == "pct") NumDialog(t("기준", "Threshold"), "%", q.int("pct"), 1..99, { num = "" }) { set("pct" to it) }; if (num == "mins") NumDialog(t("간격", "Interval"), t("분", "minutes"), q.int("mins"), 1..1440, { num = "" }) { set("mins" to it) }
    }
}
@Composable
private fun Leaks(p: Pc) { val s = rememberLoad(p, every = 10_000) { Hub.askObj(p, "mem.leaks") }
    Loaded(s) { o -> val l = o.objs("items"); Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { Sub(t("메모리가 줄지 않고 늘기만 하는 프로그램입니다. 이 화면을 여는 동안 지켜보고, 알아내는 데 5분쯤 걸립니다. ${o.int("mins")}분째 보는 중입니다.", "Programs whose memory only grows. Watching goes on while this page is open and takes about 5 minutes. So far: ${o.int("mins")} min.")); if (l.isEmpty() && o.int("mins") >= 5) NowEmpty(t("새는 프로그램이 없습니다.", "No leaks found."))
        l.forEach { x -> NowBox(pad = 14.dp) { Row { Body(x.str("name"), Modifier.weight(1f), true); Body(t("1분에 ${x.dbl("rate")} MB", "${x.dbl("rate")} MB/min"), color = LocalLook.current.warn) }; Sub("PID ${x.int("pid")} · ${Fmt.size(x.long("from"))} → ${Fmt.size(x.long("now"))} · " + Fmt.dur(x.long("mins") * 60) + t(" · 확실한 정도 ", " · sure: ") + Fmt.pct(x.dbl("fit") * 100)) } } } } }
@Composable
private fun Past(p: Pc) { val s = rememberLoad(p, tick = p.memTurn) { Hub.askList(p, "mem.history", obj("max" to 60)) }
    Loaded(s) { l -> if (l.isEmpty()) NowEmpty(t("아직 비운 적이 없습니다.", "Nothing has been freed yet.")) else NowSection(null) { l.forEach { x -> Row(Modifier.padding(vertical = 5.dp), Arrangement.spacedBy(10.dp)) { Column(Modifier.weight(1f)) { Body(x.strs("done").joinToString { what(it) }.replaceFirstChar { it.uppercase() }); Sub(Fmt.at(x.long("t")) + " · " + by(x.str("by"))) }; Column(horizontalAlignment = Alignment.End) { Body(if (x.long("freed") > 0) "+" + Fmt.size(x.long("freed")) else t("그대로", "no gain")); Sub("${Fmt.size(x.long("before"))} → ${Fmt.size(x.long("after"))}") } } } } } }
