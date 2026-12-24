// 프로세스: 이름으로 묶은 목록(실시간) + 누르면 자세히 · 끝내기 · 우선순위
package com.namulabs.rackup.ui

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.*
import androidx.compose.material3.HorizontalDivider
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.delay

private class Group(val key: String, val l: List<Proc>) { val cpu = l.sumOf { it.cpu }; val mem = l.sumOf { it.mem }; val name = l[0].name; val desc = l.firstOrNull { it.desc.isNotEmpty() }?.desc ?: "" }

@Composable
fun Procs(p: Pc, back: (() -> Unit)?) {
    DisposableEffect(p) { Hub.want(p, "procs", true); onDispose { Hub.want(p, "procs", false) } }
    var sort by rememberSaveable { mutableStateOf("cpu") }; var find by rememberSaveable { mutableStateOf("") }; var open by remember { mutableStateOf<String?>(null) }
    val all = p.procs; val groups = remember(all) { all?.groupBy { it.name.lowercase() }?.map { Group(it.key, it.value) } }
    // 순서는 4초마다만 바꿈: 손가락이 누르려는 순간 줄이 도망가지 않게 (값은 계속 바뀜)
    var order by remember { mutableStateOf<Map<String, Int>>(emptyMap()) }; val state = rememberLazyListState(); val latest by rememberUpdatedState(groups)
    LaunchedEffect(sort, all != null) { while (true) { if (!state.isScrollInProgress && open == null) latest?.let { g -> order = (when (sort) { "cpu" -> g.sortedByDescending { it.cpu * 1e12 + it.mem }; "mem" -> g.sortedByDescending { it.mem }; else -> g.sortedBy { it.key } }).mapIndexed { i, x -> x.key to i }.toMap() }; delay(4000) } }
    val shown = groups?.filter { g -> find.isBlank() || g.name.contains(find, true) || g.desc.contains(find, true) || g.l.any { it.pid.toString() == find } }?.sortedBy { order[it.key] ?: Int.MAX_VALUE }
    NowPage(t("프로세스", "Processes"), if (all == null) p.name else t("${all.size}개 실행 중", "${all.size} running"), back, full = true) {
        Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(8.dp)) { Search(find, t("이름이나 PID", "Name or PID")) { find = it }; NowChips(listOf("cpu" to "CPU", "mem" to t("메모리", "Memory"), "name" to t("이름", "Name")), sort) { sort = it } }
        if (shown == null) Box(Modifier.fillMaxWidth().padding(48.dp), Alignment.Center) { NowDots() } else if (shown.isEmpty()) NowEmpty(t("찾는 프로세스가 없습니다.", "Nothing matches.")) else LazyColumn(Modifier.fillMaxSize().padding(top = 8.dp), state, PaddingValues(bottom = 24.dp)) { items(shown, key = { it.key }) { g -> Column(Modifier.nowColumn()) { Line({ open = g.key }) {
            Column(Modifier.weight(1f)) { Body(g.desc.ifEmpty { g.name } + if (g.l.size > 1) " × ${g.l.size}" else "", max = 1, bold = true); Sub(g.name + if (g.l.any { it.paused }) t(" · 멈춰 둠", " · suspended") else "", max = 1) }
            Column(horizontalAlignment = Alignment.End) { Body("%.1f%%".format(java.util.Locale.ROOT, g.cpu), color = if (g.cpu >= 50) LocalLook.current.warn else LocalLook.current.text); Sub(Fmt.size(g.mem)) } }; HorizontalDivider(Modifier.padding(horizontal = 16.dp), color = LocalLook.current.line) } } }
    }
    val g = groups?.firstOrNull { it.key == open }; if (open != null && all != null && g == null) LaunchedEffect(open) { open = null }
    if (g != null) ProcSheet(p, g) { open = null }
}
@Composable
private fun ProcSheet(p: Pc, g: Group, close: () -> Unit) {
    var pid by remember { mutableIntStateOf(if (g.l.size == 1) g.l[0].pid else 0) }; val q = g.l.firstOrNull { it.pid == pid }
    Sheet(g.desc.ifEmpty { g.name }, close, true) {
        if (q == null) { Sub(t("${g.name} · ${g.l.size}개 · 합계 CPU ${"%.1f".format(g.cpu)}% · 메모리 ${Fmt.size(g.mem)}", "${g.name} · ${g.l.size} processes · CPU ${"%.1f".format(g.cpu)}% · memory ${Fmt.size(g.mem)}")); g.l.sortedByDescending { it.mem }.forEach { x -> NowBox(onClick = { pid = x.pid }, pad = 12.dp) { Row { Body("PID ${x.pid}", Modifier.weight(1f)); Sub("%.1f%% · ".format(java.util.Locale.ROOT, x.cpu) + Fmt.size(x.mem)) } } }; return@Sheet }
        if (g.l.size > 1) NowBtn(t("${g.name} 전체 보기", "All ${g.name}"), kind = Kind.QUIET) { pid = 0 }
        val s = rememberLoad(pid) { Hub.askObj(p, "proc.detail", obj("pid" to pid)) }; val o = s.value; val why = o?.str("why") ?: ""
        KV(t("이름", "Name"), "${q.name} · PID ${q.pid}"); KV(t("지금", "Now"), "CPU %.1f%%".format(java.util.Locale.ROOT, q.cpu) + t(" · 메모리 ", " · memory ") + Fmt.size(q.mem) + if (q.gpu > 0) " · GPU " + Fmt.pct(q.gpu) else ""); KV(t("켜진 때", "Started"), Fmt.at(q.start)); KV(t("사용자", "User"), q.user)
        if (o != null) { KV(t("만든 곳", "Publisher"), o.str("company")); KV(t("버전", "Version"), o.str("version")); KV(t("위치", "Location"), o.str("path")); KV(t("명령줄", "Command line"), o.str("cmd")); KV(t("서비스", "Services"), o.strs("services").joinToString(", ")); KV(t("열린 포트", "Open ports"), o.objs("ports").filter { it.str("state") == "listen" }.joinToString(", ") { it.str("lport") }) } else if (s.error != null) Sub(s.error!!) else NowDots()
        if (!p.operate) return@Sheet
        if (why.isNotEmpty() || q.sys && o == null) { if (why.isNotEmpty()) Sub(why); return@Sheet }
        fun a() = obj("pid" to q.pid, "start" to q.start)
        Body(t("우선순위", "Priority"), Modifier.padding(top = 8.dp), bold = true); NowChips(listOf("idle" to t("아주 낮음", "Lowest"), "below" to t("낮음", "Low"), "normal" to t("보통", "Normal"), "above" to t("높음", "High"), "high" to t("아주 높음", "Highest")), o?.str("priority") ?: "") { v -> Act.run(p, "proc.priority", a().put("level", v)) { s.again() } }
        if (p.win) NowToggle(t("효율 모드", "Efficiency mode"), t("전기를 덜 쓰는 대신 느려집니다", "Uses less power but runs slower"), o?.yes("eco") == true, o != null) { v -> Act.run(p, "proc.eco", a().put("on", v)) { s.again() } }
        FlowRow(Modifier.padding(top = 8.dp), Arrangement.spacedBy(8.dp), Arrangement.spacedBy(8.dp)) {
            NowBtn(if (q.paused) t("다시 움직이기", "Resume") else t("잠시 멈추기", "Suspend")) { Act.run(p, "proc.suspend", a().put("on", !q.paused)) }
            NowBtn(t("끝내기", "End"), kind = Kind.DANGER) { Act.sure(p, t("${q.name} 을(를) 끝낼까요?", "End ${q.name}?"), t("저장하지 않은 내용은 사라집니다.", "Unsaved work in it will be lost."), t("끝내기", "End"), "proc.kill", a()) { if (g.l.size <= 1) close() else pid = 0 } }
            NowBtn(t("딸린 것까지 끝내기", "End with children")) { Act.sure(p, t("${q.name} 과(와) 딸린 프로세스를 끝낼까요?", "End ${q.name} and its children?"), t("이 프로그램이 켠 다른 프로그램도 함께 끝납니다. 저장하지 않은 내용은 사라집니다.", "Programs it started are ended too. Unsaved work will be lost."), t("모두 끝내기", "End all"), "proc.kill", a().put("tree", true)) { close() } }
        }
    }
}
