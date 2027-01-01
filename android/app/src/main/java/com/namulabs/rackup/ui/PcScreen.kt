// PC 한 대: 한눈에 + 쪽 목록. 넓은 화면은 왼쪽에 쪽 목록 · 오른쪽에 내용, 좁으면 한 번에 하나
package com.namulabs.rackup.ui

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.*
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import org.json.JSONObject

class PageDef(val id: String, val icon: ImageVector, val name: String, val can: Boolean = true)
fun pages(p: Pc) = listOf(
    PageDef("care", Icons.Outlined.MonitorHeart, t("돌보기", "Care"), p.has("care") && p.since("0.10.0")),
    PageDef("prog", Icons.Outlined.Widgets, t("프로그램", "Programs"), p.has("process") && p.since("0.9.3")), PageDef("proc", Icons.Outlined.Layers, t("프로세스", "Processes"), p.has("process")), PageDef("mem", Icons.Outlined.Memory, t("메모리", "Memory"), p.has("memory") && p.win && p.since("0.9.2")),
    PageDef("auto", Icons.Outlined.AutoAwesome, t("장면과 규칙", "Scenes and rules"), p.has("auto") && p.since("0.9.2")), PageDef("svc", Icons.Outlined.Tune, t("서비스", "Services"), p.has("service")), PageDef("disk", Icons.Outlined.Storage, t("저장소", "Storage"), p.has("storage")), PageDef("net", Icons.Outlined.Lan, t("네트워크", "Network"), p.has("network") && p.since("0.11.0")),
    PageDef("power", Icons.Outlined.PowerSettingsNew, t("전원", "Power"), p.has("power")), PageDef("evt", Icons.AutoMirrored.Outlined.ListAlt, t("이벤트", "Events"), p.has("event") && p.operate), PageDef("now", Icons.Outlined.Apps, t("Now 앱", "Now apps"), p.has("now") && p.win),
    PageDef("file", Icons.Outlined.Folder, t("파일", "Files"), p.has("file") && p.files), PageDef("term", Icons.Outlined.Terminal, t("터미널", "Terminal"), p.has("terminal") && p.admin && p.term)).filter { it.can }

@Composable
fun PcScreen(p: Pc) {
    val wide = wide() == Wide.EXPANDED; BackHandler { if (Ui.page.isNotEmpty()) Ui.page = "" else Ui.pc = null }
    if (!wide) { if (Ui.page.isEmpty()) Home(p, false) else PageBody(p, Ui.page) { Ui.page = "" }; return }
    val l = LocalLook.current
    Row(Modifier.fillMaxSize()) {
        Column(Modifier.width(250.dp).fillMaxHeight().verticalScroll(rememberScrollState()).padding(horizontal = 10.dp, vertical = 8.dp), Arrangement.spacedBy(2.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) { IconBtn(Icons.AutoMirrored.Filled.ArrowBack, t("PC 목록", "PC list")) { Ui.pc = null; Ui.page = "" }; Column(Modifier.weight(1f)) { Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) { Dot(stateColor(p)); Text(p.name, color = l.text, fontSize = 18.sp, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis) }; minute(); Sub(stateText(p), max = 2) } }
            Spacer(Modifier.height(8.dp)); (listOf(PageDef("", Icons.Outlined.Speed, t("한눈에", "Overview"))) + pages(p)).forEach { d -> val on = Ui.page == d.id
                RailRow(d, on) { Ui.page = d.id } }
        }
        VerticalDivider(color = l.line); Box(Modifier.weight(1f).fillMaxHeight()) { if (Ui.page.isEmpty()) Home(p, true) else PageBody(p, Ui.page, null) }
    }
}
/** 넓은 화면 왼쪽 쪽 목록의 한 줄 */
@Composable
fun RailRow(d: PageDef, on: Boolean, f: () -> Unit) { val l = LocalLook.current; Row(Modifier.fillMaxWidth().clip(l.btn).marked(on).clickable(onClick = f).heightIn(min = 48.dp).padding(horizontal = 14.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) { Icon(d.icon, null, tint = if (on) l.accent else l.sub); Text(d.name, color = l.text, fontSize = 15.sp, fontWeight = if (on) FontWeight.SemiBold else null) } }
@Composable
private fun PageBody(p: Pc, id: String, back: (() -> Unit)?) {
    val d = pages(p).firstOrNull { it.id == id }
    if (d == null) { NowPage(p.name, onBack = back) { NowEmpty(t("이 PC 에서 허락하지 않은 화면입니다.", "This page is not allowed on that PC.")) }; return }
    // 꺼져 있으면 낡은 값을 보여 주지 않음
    if (!p.on) { minute(); NowPage(d.name, p.name, back) { NowEmpty(stateText(p, true)); if (canWake(p)) NowBtn(t("깨우기", "Wake up"), Modifier.align(Alignment.CenterHorizontally), icon = Icons.Outlined.PowerSettingsNew) { wake(p) } }; return }
    when (id) { "care" -> CarePage(p, back); "prog" -> Programs(p, back); "mem" -> PcMemory(p, back); "auto" -> AutoPage(p, back); "proc" -> Procs(p, back); "svc" -> Services(p, back); "disk" -> Disks(p, back); "net" -> NetPage(p, back); "power" -> PowerPage(p, back); "evt" -> Events(p, back); "now" -> NowApps(p, back); "file" -> Files(p, back); else -> TermPage(p, back) }
}

@Composable
private fun Home(p: Pc, wide: Boolean) {
    minute(); DisposableEffect(p) { Hub.want(p, "stats", true); onDispose { Hub.want(p, "stats", false) } }; var menu by remember { mutableStateOf(false) }; var ren by remember { mutableStateOf(false) }
    val l = LocalLook.current
    NowPage(if (wide) t("한눈에", "Overview") else p.name, if (wide) null else stateText(p, true), if (wide) null else ({ Ui.pc = null }), actions = {
        IconBtn(Icons.Outlined.MoreVert, t("더 보기", "More")) { menu = true }
        DropdownMenu(menu, { menu = false }, containerColor = l.surface) {
            DropdownMenuItem({ Text(t("이름 바꾸기", "Rename")) }, { menu = false; ren = true }); DropdownMenuItem({ Text(t("다시 짝짓기", "Pair again")) }, { menu = false; Ui.pair = PairStart(again = p.id) })
            DropdownMenuItem({ Text(t("목록에서 지우기", "Remove"), color = l.danger) }, { menu = false; Ui.ask = Ask(t("${p.name} 을(를) 지울까요?", "Remove ${p.name}?"), if (p.on) t("이 휴대폰에서 지우고, PC 의 기기 목록에서도 이 휴대폰을 지웁니다.", "Removes it from this phone, and this phone from the PC's device list.") else t("이 휴대폰에서 지웁니다. PC 가 꺼져 있어 PC 의 기기 목록에는 남습니다. 나중에 PC 에서 지워 주세요.", "Removes it from this phone. The PC is off, so this phone stays in its device list. Remove it there later."), t("지우기", "Remove"), true) { Ui.pc = null; Ui.page = ""; Hub.remove(p) } })
        }
    }) {
        if (p.seen.st == St.CERT) NowBox { Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) { Icon(Icons.Outlined.GppMaybe, null, tint = l.danger); Column(verticalArrangement = Arrangement.spacedBy(6.dp)) { Body(t("PC 의 인증서가 바뀌었습니다", "The PC's certificate changed"), bold = true); Body(t("등록할 때와 다른 인증서라 아무것도 보내지 않았습니다. PC 에서 RackUp 을 새로 설치했거나 인증서를 새로 만들었다면 다시 짝지으세요. 그런 적이 없다면 연결하지 마세요. 다른 기기가 PC 인 척하는 것일 수 있습니다.", "It is not the certificate you registered, so nothing was sent. If you reinstalled RackUp or made a new certificate, pair again. If you did not, do not connect: another device may be posing as your PC.")); NowBtn(t("다시 짝짓기", "Pair again")) { Ui.pair = PairStart(again = p.id) } } } }
        else if (p.lost) NowBox { Body(t("이 휴대폰의 연결이 끝났습니다", "This phone is no longer linked"), bold = true); Body(t("한 번만 쓰는 접속이 끝났거나 PC 에서 이 휴대폰을 지웠습니다. 켜짐과 꺼짐만 볼 수 있습니다.", "The one-time session ended, or the PC removed this phone. Only on and off can be seen.")); NowBtn(t("다시 짝짓기", "Pair again"), kind = Kind.FILL) { Ui.pair = PairStart(again = p.id) } }
        if (!p.on) { if (p.seen.st != St.CERT) NowBox { Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) { Dot(stateColor(p)); Body(stateText(p, true), bold = true) }; if (p.seen.last > 0) Sub(t("마지막으로 본 때: ${Fmt.at(p.seen.last)}", "Last seen: ${Fmt.at(p.seen.last)}"))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) { if (canWake(p)) NowBtn(t("깨우기", "Wake up"), kind = Kind.FILL, icon = Icons.Outlined.PowerSettingsNew) { wake(p) }; NowBtn(t("지금 확인", "Check now"), icon = Icons.Outlined.Refresh) { Hub.poke(p) } } }; Mine(p); return@NowPage }
        if (p.lost) return@NowPage
        val s = p.stats; if (s == null) Box(Modifier.fillMaxWidth().padding(40.dp), Alignment.Center) { NowDots() } else Tiles(p, s)
        if (!wide) { val ps = pages(p); BoxWithConstraints { val n = if (maxWidth >= 560.dp) 4 else 2; Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { ps.chunked(n).forEach { r -> Row(Modifier.height(IntrinsicSize.Min), Arrangement.spacedBy(10.dp)) { r.forEach { d -> NowBox(Modifier.weight(1f).fillMaxHeight(), { Ui.page = d.id }, 14.dp) { Row(Modifier.heightIn(min = 28.dp), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) { Icon(d.icon, null, tint = l.accent); Body(d.name, bold = true, max = 2) } } }; repeat(n - r.size) { Spacer(Modifier.weight(1f)) } } } } } }
        if (p.role == "view") Sub(t("이 휴대폰은 보기만 허락받았습니다. 바꾸려면 PC 의 '기기와 접속'에서 권한을 올리세요.", "This phone may only view. To change things, raise its role under “Devices and sessions” on the PC."))
        HistoryCard(p); Mine(p); if (p.operate && p.has("alert") && p.since("0.11.0")) AlertPause(p); Info(p)
    }
    if (ren) InputDialog(t("이 휴대폰에서 부를 이름", "Name on this phone"), p.name, t("저장", "Save"), close = { ren = false }) { p.name = clean(it, 40).ifEmpty { p.name }; Hub.save(); Faces.refresh(App.ctx) }
}
@Composable
private fun Tiles(p: Pc, s: JSONObject) {
    val cpu = s.optJSONObject("cpu") ?: JSONObject(); val mem = s.optJSONObject("mem") ?: JSONObject(); val net = s.optJSONObject("net") ?: JSONObject(); val disk = s.optJSONObject("disk") ?: JSONObject()
    val list = ArrayList<@Composable (Modifier) -> Unit>()
    list += { m -> Tile(m, "CPU", Fmt.pct(cpu.dbl("pct")), listOfNotNull(cpu.dblOrNull("temp")?.takeIf { it > 0 }?.let { "${Math.round(it)}°C" }, cpu.int("mhz").takeIf { it > 0 }?.let { "%.1f GHz".format(java.util.Locale.ROOT, it / 1000.0) }).joinToString(" · "), p.cpu) }
    list += { m -> Tile(m, t("메모리", "Memory"), Fmt.pct(mem.dbl("pct")), t("${Fmt.size(mem.long("avail"))} 남음", "${Fmt.size(mem.long("avail"))} free"), p.mem) }
    s.objs("gpu").forEach { g -> list += { m -> Tile(m, if (s.objs("gpu").size > 1) clean(g.str("name"), 30) else "GPU", g.dblOrNull("pct")?.let { Fmt.pct(it) } ?: "-", listOfNotNull(g.dblOrNull("temp")?.takeIf { it > 0 }?.let { "${Math.round(it)}°C" }, if (g.long("memTotal") > 0) "${Fmt.size(g.long("memUsed"))} / ${Fmt.size(g.long("memTotal"))}" else null).joinToString(" · ")) } }
    list += { m -> Tile(m, t("네트워크", "Network"), "↓ " + Fmt.rate(net.long("rx")), "↑ " + Fmt.rate(net.long("tx"))) }
    list += { m -> Tile(m, t("디스크", "Disk"), t("읽기 ", "Read ") + Fmt.rate(disk.long("read")), t("쓰기 ", "Write ") + Fmt.rate(disk.long("write"))) }
    BoxWithConstraints { val n = if (maxWidth >= 560.dp) 3 else 2; Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { list.chunked(n).forEach { r -> Row(Modifier.height(IntrinsicSize.Min), Arrangement.spacedBy(10.dp)) { r.forEach { it(Modifier.weight(1f).fillMaxHeight()) }; if (r.size < n && n == 3) repeat(n - r.size) { Spacer(Modifier.weight(1f)) } } } } }
}
@Composable
fun Tile(m: Modifier, name: String, value: String, sub: String, line: List<Float>? = null) = NowBox(m, pad = 14.dp) { val l = LocalLook.current
    Sub(name, max = 1); Text(value, color = l.text, fontSize = if (line != null || value.length < 6) 26.sp else 17.sp, lineHeight = if (line != null || value.length < 6) 32.sp else 24.sp, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis); Sub(sub, max = 2); if (line != null) Spark(line, Modifier.padding(top = 6.dp)) }

@Composable
private fun HistoryCard(p: Pc) {
    var r by remember { mutableStateOf("24h") }; val s = rememberLoad(p, r) { Hub.askObj(p, "sys.history", obj("range" to r, "keys" to listOf("cpu", "mem"))) }
    NowSection(t("지난 기록", "History")) {
        NowChips(listOf("1h" to t("1시간", "1 hour"), "24h" to t("24시간", "24 hours"), "7d" to t("7일", "7 days"), "30d" to t("30일", "30 days")), r) { r = it }
        Loaded(s) { o -> val q = o.optJSONObject("series") ?: JSONObject(); Column(verticalArrangement = Arrangement.spacedBy(14.dp)) { Spacer(Modifier.height(2.dp)); History("CPU", o.long("t0"), o.long("step"), remember(o) { q.optJSONArray("cpu").nums() }); History(t("메모리", "Memory"), o.long("t0"), o.long("step"), remember(o) { q.optJSONArray("mem").nums() }) } }
    }
}
/** 이 PC 의 최근 알림 */
@Composable private fun Mine(p: Pc) { val l = Bell.list.filter { it.pc == p.id }.take(4); if (l.isNotEmpty()) NowSection(t("최근 알림", "Recent alerts")) { l.forEach { NoteRow(it, false) } } }
@Composable
private fun Info(p: Pc) {
    val s = rememberLoad(p) { Hub.askObj(p, "sys.info") }; val o = s.value ?: return
    NowSection(t("이 PC", "This PC")) {
        KV(t("운영 체제", "System"), listOf(o.str("os"), o.str("ver")).filter { it.isNotEmpty() }.joinToString(" ")); KV("CPU", o.str("cpu") + if (o.int("cores") > 0) t(" · ${o.int("cores")}코어 ${o.int("threads")}스레드", " · ${o.int("cores")} cores, ${o.int("threads")} threads") else ""); KV(t("그래픽", "Graphics"), o.objs("gpus").joinToString("\n") { it.str("name") })
        KV(t("메모리", "Memory"), o.objs("modules").let { m -> if (m.isEmpty()) "" else Fmt.size(m.sumOf { it.long("size") }) + " " + m[0].str("type") + if (m[0].int("mhz") > 0) " ${m[0].int("mhz")} MHz" else "" }); KV(t("메인보드", "Board"), o.str("board")); KV(t("주소", "Address"), p.addr); KV(t("깨우기 주소", "Wake address"), p.macs.joinToString("\n")); KV(t("허락받은 것", "Permission"), listOfNotNull(when (p.role) { "admin" -> t("관리자", "Admin"); "operate" -> t("운영", "Operate"); else -> t("보기", "View") }, if (p.files) t("파일", "files") else null, if (p.apps) t("Now 앱", "Now apps") else null, if (p.term) t("명령 실행", "run commands") else null).joinToString(" · "))
    }
}
