// 이 기기(휴대폰 · 태블릿): 한눈에 · 앱 · 실행 중 · 메모리 · 쓴 양 · 시작할 때. Android 가 막은 것은 그렇다고 적음
package com.namulabs.rackup.ui

import android.content.*
import android.net.Uri
import android.os.*
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.*
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*

private fun defs() = listOf(PageDef("apps", Icons.Outlined.Apps, t("앱", "Apps")), PageDef("run", Icons.Outlined.PlayCircle, t("실행 중", "Running")), PageDef("mem", Icons.Outlined.Memory, t("메모리", "Memory")), PageDef("use", Icons.Outlined.BatteryChargingFull, t("쓴 양", "Use")), PageDef("boot", Icons.Outlined.RocketLaunch, t("시작할 때", "At startup")))

@Composable
fun PhoneScreen() {
    val c = LocalContext.current; val sc = rememberCoroutineScope(); fun again() { Sh.look(c); sc.launch { runCatching { Phone.load(c) }.onFailure { Log.add("phone: ${it.message}") }; Phone.turn++ } }
    LifecycleEventEffect(Lifecycle.Event.ON_RESUME) { again() }; LaunchedEffect(Sh.st) { if (Sh.ready) again() }
    BackHandler(Ui.sub.isNotEmpty()) { Ui.sub = "" }; val back = { Ui.sub = "" }
    if (wide() != Wide.EXPANDED) { if (Ui.sub.isEmpty()) PhoneHome(false) else PhonePage(Ui.sub, back) }
    else Row(Modifier.fillMaxSize()) {
        Column(Modifier.width(250.dp).fillMaxHeight().verticalScroll(rememberScrollState()).padding(horizontal = 10.dp, vertical = 12.dp), Arrangement.spacedBy(2.dp)) { Text(t("이 기기", "This device"), Modifier.padding(start = 14.dp), color = LocalLook.current.text, fontSize = 18.sp, fontWeight = androidx.compose.ui.text.font.FontWeight.Bold); Sub(Build.MODEL, Modifier.padding(start = 14.dp, bottom = 8.dp), 1); (listOf(PageDef("", Icons.Outlined.Speed, t("한눈에", "Overview"))) + defs()).forEach { d -> RailRow(d, Ui.sub == d.id) { Ui.sub = d.id } } }
        VerticalDivider(color = LocalLook.current.line); Box(Modifier.weight(1f).fillMaxHeight()) { if (Ui.sub.isEmpty()) PhoneHome(true) else PhonePage(Ui.sub, null) }
    }
}
@Composable private fun PhonePage(id: String, back: (() -> Unit)?) = when (id) { "apps" -> AppsPage(back); "run" -> RunPage(back); "mem" -> MemPage(back); "use" -> UsePage(back); else -> BootPage(back) }

@Composable
fun AppPic(pkg: String?, size: Dp = 36.dp) { val c = LocalContext.current; val b by produceState<ImageBitmap?>(null, pkg) { value = pkg?.let { Phone.icon(c, it) } }; val x = b; if (x != null) Image(x, null, Modifier.size(size)) else Box(Modifier.size(size), Alignment.Center) { Icon(Icons.Outlined.Android, null, tint = LocalLook.current.sub) } }

// ── 한눈에 ──
@Composable
private fun PhoneHome(wide: Boolean) {
    val c = LocalContext.current; val l = LocalLook.current; var n by remember { mutableIntStateOf(0) }; LaunchedEffect(Unit) { while (true) { delay(3000); n++ } }
    val m = remember(n) { Phone.mem(c) }; val b = remember(n) { c.registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED)) }; val st = remember(n) { StatFs(Environment.getDataDirectory().path) }
    val heat = remember(n) { if (Build.VERSION.SDK_INT >= 29) c.getSystemService(PowerManager::class.java).currentThermalStatus else -1 }; val pct = b?.let { it.getIntExtra("level", 0) * 100 / it.getIntExtra("scale", 100).coerceAtLeast(1) } ?: 0; val temp = (b?.getIntExtra("temperature", 0) ?: 0) / 10.0
    NowPage(if (wide) t("한눈에", "Overview") else t("이 기기", "This device"), Build.MODEL + " · Android " + Build.VERSION.RELEASE) {
        val list = listOf<@Composable (Modifier) -> Unit>(
            { x -> Tile(x, t("메모리", "Memory"), Fmt.pct(m.used * 100.0 / m.total), t("${Fmt.size(m.avail)} 쓸 수 있음", "${Fmt.size(m.avail)} available")) },
            { x -> Tile(x, t("배터리", "Battery"), "$pct%", (if ((b?.getIntExtra("plugged", 0) ?: 0) != 0) t("충전기 연결됨", "Plugged in") else t("쓰는 중", "On battery")) + if (temp > 0) " · %.0f°C".format(java.util.Locale.ROOT, temp) else "") },
            { x -> Tile(x, t("저장 공간", "Storage"), Fmt.pct((st.totalBytes - st.availableBytes) * 100.0 / st.totalBytes), t("${Fmt.size(st.availableBytes)} 남음", "${Fmt.size(st.availableBytes)} free")) },
            { x -> Tile(x, t("열", "Heat"), when (heat) { 0 -> t("정상", "Fine"); 1 -> t("미지근함", "Warm"); 2 -> t("따뜻함", "Hot"); in 3..9 -> t("뜨거움", "Too hot"); else -> "-" }, when (heat) { 0 -> t("느려지지 않음", "Full speed"); 1, 2 -> t("조금 느려질 수 있음", "May slow down a little"); in 3..9 -> t("식히느라 느려짐", "Slowed down to cool"); else -> t("이 기기는 알려 주지 않음", "Not reported here") }) })
        BoxWithConstraints { val k = if (maxWidth >= 560.dp) 4 else 2; Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { list.chunked(k).forEach { r -> Row(Modifier.height(IntrinsicSize.Min), Arrangement.spacedBy(10.dp)) { r.forEach { it(Modifier.weight(1f).fillMaxHeight()) } } } } }
        if (!wide) BoxWithConstraints { val k = if (maxWidth >= 560.dp) 3 else 2; Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { defs().chunked(k).forEach { r -> Row(Modifier.height(IntrinsicSize.Min), Arrangement.spacedBy(10.dp)) { r.forEach { d -> NowBox(Modifier.weight(1f).fillMaxHeight(), { Ui.sub = d.id }, 14.dp) { Row(Modifier.heightIn(min = 28.dp), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) { Icon(d.icon, null, tint = l.accent); Body(d.name, bold = true, max = 2) } } }; repeat(k - r.size) { Spacer(Modifier.weight(1f)) } } } } }
        Rights()
        Sub(t("켜진 지 ${Fmt.dur(SystemClock.elapsedRealtime() / 1000)}. 전체 CPU 사용률은 Android 가 앱에 알려 주지 않아 보여 주지 않습니다.", "Up for ${Fmt.dur(SystemClock.elapsedRealtime() / 1000)}. Android does not tell apps the total CPU load, so it is not shown."))
    }
}
/** 허락: 사용 정보 접근 · Shizuku. 무엇이 더 되는지 */
@Composable
private fun Rights() {
    val c = LocalContext.current; Phone.turn; val u = Phone.usage(c)
    NowSection(t("허락한 것", "Permissions")) {
        Body(t("사용 정보 접근", "Usage access") + " · " + if (u) t("허용함", "allowed") else t("아직", "not yet"), bold = true); Sub(t("앱마다 쓴 시간, 데이터, 크기를 보는 데 씁니다. 이 기기 밖으로 보내지 않습니다.", "Used to show time, data and size per app. It never leaves this device."))
        if (!u) NowBtn(t("허용하러 가기", "Open the setting")) { Phone.askUsage(c) }
        Spacer(Modifier.height(4.dp)); Body("Shizuku · " + when (Sh.st) { Sh.St.READY -> t("쓰는 중", "in use"); Sh.St.ASK -> t("켜짐, 허락 전", "running, not allowed yet"); Sh.St.STOPPED -> t("설치됨, 꺼져 있음", "installed, not running"); else -> t("없음", "not installed") }, bold = true)
        Sub(t("없어도 됩니다. Shizuku 라는 별도 앱이 있으면 앱을 바로 멈추고, 뒤에서 못 돌게 막고, 얼리고, 앱마다 쓰는 메모리 · CPU · 배터리를 봅니다. Android 가 보통 앱에는 막아 둔 일입니다.", "Optional. With the separate app Shizuku you can stop, restrict and freeze apps and see memory, CPU and battery per app. Android keeps these from ordinary apps."))
        when (Sh.st) { Sh.St.ASK -> NowBtn(t("Shizuku 허락하기", "Allow Shizuku"), kind = Kind.FILL) { Sh.ask() }; Sh.St.STOPPED -> NowBtn(t("Shizuku 열기", "Open Shizuku")) { c.packageManager.getLaunchIntentForPackage(Sh.PKG)?.let { Phone.go(c, it) } }; Sh.St.NONE -> NowBtn(t("Shizuku 알아보기", "About Shizuku")) { open(c, "https://shizuku.rikka.app/") }; else -> {} }
    }
}
@Composable private fun NeedUsage() { val c = LocalContext.current; NowBox { Body(t("사용 정보 접근이 필요합니다", "Usage access is needed"), bold = true); Sub(t("Android 설정에서 RackUp 을 켜 주면 앱마다 쓴 시간과 데이터가 나옵니다.", "Turn on RackUp in Android settings to see time and data per app.")); NowBtn(t("허용하러 가기", "Open the setting"), kind = Kind.FILL) { Phone.askUsage(c) } } }
@Composable private fun NeedSh(what: String) { val c = LocalContext.current; NowBox { Body(t("Shizuku 가 있어야 합니다", "This needs Shizuku"), bold = true); Sub(what); when (Sh.st) { Sh.St.ASK -> NowBtn(t("Shizuku 허락하기", "Allow Shizuku"), kind = Kind.FILL) { Sh.ask() }; Sh.St.STOPPED -> NowBtn(t("Shizuku 열기", "Open Shizuku")) { c.packageManager.getLaunchIntentForPackage(Sh.PKG)?.let { Phone.go(c, it) } }; else -> {} } } }

// ── 앱 ──
private fun marks(a: PhoneApp) = listOfNotNull(if (!a.enabled) t("얼림", "Frozen") else null, if (a.pkg in Phone.held) t("뒤에서 막음", "Restricted") else null) + a.why
@Composable
private fun AppLine(a: PhoneApp, sub: String, right: String, below: String = "", f: () -> Unit) = Column(Modifier.nowColumn()) { Line(f) { AppPic(a.pkg); Column(Modifier.weight(1f)) { Body(a.label, max = 1, bold = true); Sub(sub, max = 2) }; Column(horizontalAlignment = Alignment.End) { if (right.isNotEmpty()) Body(right, max = 1); if (below.isNotEmpty()) Sub(below, max = 1) } }; HorizontalDivider(Modifier.padding(horizontal = 16.dp), color = LocalLook.current.line) }
@Composable
private fun AppsPage(back: (() -> Unit)?) {
    var find by rememberSaveable { mutableStateOf("") }; var f by rememberSaveable { mutableStateOf("mine") }; var sort by rememberSaveable { mutableStateOf("name") }; var open by rememberSaveable { mutableStateOf<String?>(null) }; val c = LocalContext.current; val u = remember(Phone.turn) { Phone.usage(c) }
    val all = Phone.apps; val now = System.currentTimeMillis()
    val l = all?.filter { a -> (find.isBlank() || a.label.contains(find, true) || a.pkg.contains(find, true)) && when (f) { "mine" -> !a.system; "sys" -> a.system; "held" -> a.pkg in Phone.held; "ice" -> !a.enabled; else -> !a.system && a.last < now - 30L * 86_400_000 && a.installed < now - 30L * 86_400_000 } }?.let { x -> when (sort) { "size" -> x.sortedByDescending { it.size }; "last" -> x.sortedByDescending { it.last }; else -> x } }
    NowPage(t("앱", "Apps"), l?.let { t("${it.size}개", "${it.size}") }, back, full = true) {
        Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(8.dp)) { Search(find, t("앱 이름", "App name")) { find = it }
            Row(Modifier.horizontalScroll(rememberScrollState())) { NowChips(listOfNotNull("mine" to t("설치한 앱", "Installed"), "sys" to t("시스템", "System"), if (u) "old" to t("30일 넘게 안 씀", "Unused for 30 days") else null, if (Sh.ready) "held" to t("뒤에서 막음", "Restricted") else null, "ice" to t("얼림", "Frozen")), f) { f = it } }
            NowChips(listOfNotNull("name" to t("이름", "Name"), "size" to t("크기", "Size"), if (u) "last" to t("마지막 사용", "Last used") else null), sort) { sort = it } }
        if (l == null) Box(Modifier.fillMaxWidth().padding(48.dp), Alignment.Center) { NowDots() } else if (l.isEmpty()) NowEmpty(t("해당하는 앱이 없습니다.", "No matching apps.")) else LazyColumn(Modifier.fillMaxSize().padding(top = 8.dp), contentPadding = PaddingValues(bottom = 24.dp)) { items(l, key = { it.pkg }) { a -> AppLine(a, (listOfNotNull(if (a.last > 0) Fmt.at(a.last / 1000) else null) + marks(a)).joinToString(" · ").ifEmpty { a.pkg }, Fmt.size(a.size)) { open = a.pkg } } }
    }
    AppSheet(open) { open = null }
}

/** 앱 하나 자세히 + 다루기 */
@Composable
fun AppSheet(pkg: String?, close: () -> Unit) {
    val a = Phone.app(pkg) ?: return; val c = LocalContext.current; val u = Phone.usage(c); val core = remember(a.pkg) { a.pkg in Phone.core(c) }; val held = a.pkg in Phone.held
    val use = if (u) rememberLoad(a.pkg) { Phone.uses(c, 7L * 86_400_000)[a.pkg] ?: DUse(a.pkg) } else null; val run = if (Sh.ready) rememberLoad(a.pkg, tick = Phone.turn) { Phone.running().firstOrNull { it.uid == a.uid } ?: DGroup(a.uid, -1, emptyList()) } else null
    Sheet(a.label, close, true) {
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) { AppPic(a.pkg, 44.dp); Column { Sub(a.pkg); Sub(listOf(a.version, Fmt.size(a.size)).filter { it.isNotEmpty() }.joinToString(" · ")) } }
        if (marks(a).isNotEmpty()) Body(marks(a).joinToString(" · "))
        if (run != null) { val g = run.value; KV(t("지금", "Now"), if (g == null) (run.error ?: "…") else if (g.procs.isEmpty()) t("실행 중이 아님", "Not running") else cat(g.cat) + " · " + Fmt.size(g.kb * 1024) + " · CPU %.1f%%".format(java.util.Locale.ROOT, g.cpu)) }
        use?.value?.let { x -> KV(t("7일 동안", "Last 7 days"), t("화면 ${Fmt.dur(x.fg / 1000)} · 연 횟수 ${x.starts}", "Screen ${Fmt.dur(x.fg / 1000)} · opened ${x.starts}×")); KV(t("뒤에서 켜 둠", "Kept in background"), if (x.back < 1000) t("없음", "None") else Fmt.dur(x.back / 1000) + if (x.backOff > 60_000) t(" (화면 꺼진 동안 ${Fmt.dur(x.backOff / 1000)})", " (${Fmt.dur(x.backOff / 1000)} with the screen off)") else ""); KV(t("데이터", "Data"), "Wi-Fi ${Fmt.size(x.wifi)} · " + t("모바일 ", "mobile ") + Fmt.size(x.mobile)) }
        KV(t("기기를 켤 때", "At startup"), if (a.boot) t("스스로 켜질 수 있음", "May start by itself") else t("스스로 켜지지 않음", "Does not start by itself"))
        if (core) Sub(t("기기가 움직이는 데 필요한 앱이라 멈추거나 얼리지 않습니다.", "The device needs this app, so it cannot be stopped or frozen here."))
        if (Sh.ready && !core) {
            NowToggle(t("뒤에서 못 돌게 막기", "Do not run in the background"), t("직접 연 동안에만 움직입니다. 알림이 늦거나 오지 않을 수 있습니다", "It runs only while open. Its notifications may be late or missing"), held) { v -> Phone.hold(c, a, v) }
            if (!a.system || a.icon) NowToggle(t("얼리기", "Freeze"), t("쓰지 않는 앱을 통째로 꺼 둡니다. 자료는 그대로이고 언제든 풀 수 있습니다", "Turns the app off completely. Its data stays and you can undo this any time"), !a.enabled) { v -> if (v) Ui.ask = Ask(t("${a.label} 을(를) 얼릴까요?", "Freeze ${a.label}?"), t("홈 화면에서 아이콘이 사라지고 알림도 오지 않습니다. RackUp 을 지우기 전에 먼저 풀어 주세요.", "Its icon disappears and it sends no notifications. Unfreeze it before you uninstall RackUp."), t("얼리기", "Freeze"), true) { Phone.freeze(c, a, true) } else Phone.freeze(c, a, false) }
        } else if (!core) Sub(if (Build.VERSION.SDK_INT >= 34) t("Android 14 부터는 앱이 다른 앱을 끝낼 수 없습니다. '앱 정보'를 열어 '강제 종료'나 '배터리'의 제한을 직접 눌러 주세요.", "Since Android 14 an app cannot end another app. Open “App info” and use “Force stop” or the battery limit there.") else t("완전히 멈추기와 제한은 '앱 정보'에서 직접 눌러 주세요. Shizuku 가 있으면 여기서 바로 됩니다.", "Use “App info” to force stop or restrict it. With Shizuku it works right here."))
        FlowRow(Modifier.padding(top = 8.dp), Arrangement.spacedBy(8.dp), Arrangement.spacedBy(8.dp)) {
            if (a.icon && a.enabled && a.pkg != c.packageName) NowBtn(t("열기", "Open")) { c.packageManager.getLaunchIntentForPackage(a.pkg)?.let { Phone.go(c, it) } }
            NowBtn(t("앱 정보", "App info")) { Phone.info(c, a.pkg) }
            if (Sh.ready && !core && a.enabled) NowBtn(t("지금 멈추기", "Stop now"), kind = Kind.DANGER) { Ui.ask = Ask(t("${a.label} 을(를) 멈출까요?", "Stop ${a.label}?"), t("저장하지 않은 내용은 사라집니다. 다시 열 때까지 알림이 오지 않을 수 있습니다.", "Unsaved work is lost. Notifications may stop until you open it again.") + if (t("접근성 서비스", "Accessibility service") in a.why) t(" 접근성 서비스도 꺼집니다.", " Its accessibility service is switched off too.") else "", t("멈추기", "Stop"), true) { Phone.stop(a.pkg) } }
            if (!a.system && a.pkg != c.packageName) NowBtn(t("지우기", "Uninstall")) { @Suppress("DEPRECATION") Phone.go(c, Intent(Intent.ACTION_UNINSTALL_PACKAGE, Uri.parse("package:${a.pkg}")), Intent(Intent.ACTION_DELETE, Uri.parse("package:${a.pkg}"))) }
        }
    }
}

// ── 실행 중 ──
private fun cat(n: Int) = when (n) { 0 -> t("화면에 보임", "On screen"); 1 -> t("뒤에서 도는 중", "In the background"); 2 -> t("쉬는 중", "Resting"); else -> t("시스템", "System") }
@Composable
private fun RunPage(back: (() -> Unit)?) {
    val c = LocalContext.current; var open by rememberSaveable { mutableStateOf<String?>(null) }; var f by rememberSaveable { mutableStateOf("1") }; var sort by rememberSaveable { mutableStateOf("mem") }
    if (Sh.ready) {
        val s = rememberLoad(tick = Phone.turn, every = 5000) { Phone.running() }; val g = s.value
        NowPage(t("실행 중", "Running"), g?.let { t("앱 ${it.count { x -> x.cat < 3 }}개", "${it.count { x -> x.cat < 3 }} apps") }, back, full = true) {
            Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(8.dp)) { NowChips(listOf("0" to cat(0), "1" to cat(1), "2" to cat(2), "3" to cat(3)), f) { f = it }; NowChips(listOf("mem" to t("메모리", "Memory"), "cpu" to "CPU"), sort) { sort = it }; if (f == "2") Sub(t("쉬는 앱은 다시 빨리 열리도록 남아 있을 뿐 배터리를 거의 쓰지 않습니다. 모자라면 Android 가 알아서 치웁니다.", "Resting apps only stay so they reopen fast. They use almost no battery, and Android removes them when memory runs short.")) }
            Loaded(s) { all -> val l = all.filter { "${it.cat}" == f }.sortedByDescending { if (sort == "cpu") it.cpu * 1e9 + it.kb else it.kb.toDouble() }
                if (l.isEmpty()) NowEmpty(t("지금은 없습니다.", "Nothing right now.")) else LazyColumn(Modifier.fillMaxSize().padding(top = 8.dp), contentPadding = PaddingValues(bottom = 24.dp)) { items(l, key = { it.uid }) { x -> val (n, p) = Phone.label(c, x.uid); Column(Modifier.nowColumn()) { Line(if (p != null) ({ open = p }) else null) { AppPic(p); Column(Modifier.weight(1f)) { Body(n, max = 1, bold = true); Sub(t("프로세스 ${x.procs.size}개", "${x.procs.size} processes") + if (p != null && p in Phone.held) t(" · 뒤에서 막음", " · restricted") else "", max = 1) }; Column(horizontalAlignment = Alignment.End) { Body(Fmt.size(x.kb * 1024)); Sub("CPU %.1f%%".format(java.util.Locale.ROOT, x.cpu)) } }; HorizontalDivider(Modifier.padding(horizontal = 16.dp), color = LocalLook.current.line) } } } }
        }
    } else NowPage(t("실행 중", "Running"), null, back, full = true) { val u = remember(Phone.turn) { Phone.usage(c) }
        Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(10.dp)) { NeedSh(t("Android 는 다른 앱의 프로세스, 메모리, CPU 를 보통 앱에 보여 주지 않습니다. 아래에는 알 수 있는 것만 적었습니다: 지금 알림을 띄우고 뒤에서 도는 앱과, 한 시간 안에 연 앱입니다.", "Android hides other apps' processes, memory and CPU from ordinary apps. Below is only what can be known: apps now running in the background with a notification, and apps opened within the last hour.")); if (!u) NeedUsage() }
        if (u) { val s = rememberLoad(tick = Phone.turn, every = 15_000) { Phone.uses(c, 86_400_000) }; Loaded(s) { m -> val h = System.currentTimeMillis() - 3_600_000; val l = m.values.filter { (it.now || it.last > h) && it.pkg != c.packageName }.sortedWith(compareBy({ !it.now }, { -it.last })).mapNotNull { x -> Phone.app(x.pkg)?.let { it to x } }
            if (l.isEmpty()) NowEmpty(t("지금은 없습니다.", "Nothing right now.")) else LazyColumn(Modifier.fillMaxSize().padding(top = 8.dp), contentPadding = PaddingValues(bottom = 24.dp)) { items(l, key = { it.first.pkg }) { (a, x) -> AppLine(a, if (x.now) t("뒤에서 도는 중", "In the background") else t("${Fmt.dur((System.currentTimeMillis() - x.last) / 1000)} 전에 닫음", "Closed ${Fmt.dur((System.currentTimeMillis() - x.last) / 1000)} ago"), "") { open = a.pkg } } } } }
    }
    AppSheet(open) { open = null }
}

// ── 메모리 ──
@Composable
private fun MemPage(back: (() -> Unit)?) {
    val c = LocalContext.current; var m by remember { mutableStateOf(Phone.mem(c)) }; val h = remember { mutableStateListOf<Float>() }; LaunchedEffect(Unit) { while (true) { m = Phone.mem(c); h += (m.used * 100f / m.total); if (h.size > 90) h.removeAt(0); delay(1500) } }
    var busy by remember { mutableStateOf(false) }; var got by remember { mutableStateOf<Pair<Long, Long>?>(null) }; val sc = rememberCoroutineScope()
    NowPage(t("메모리", "Memory"), t("${Fmt.size(m.used)} / ${Fmt.size(m.total)} 쓰는 중", "${Fmt.size(m.used)} of ${Fmt.size(m.total)} in use"), back) {
        NowSection(null) { Text(Fmt.pct(m.used * 100.0 / m.total), color = LocalLook.current.text, fontSize = 32.sp, fontWeight = androidx.compose.ui.text.font.FontWeight.Bold); Meter(m.used.toFloat() / m.total); Spacer(Modifier.height(6.dp)); Spark(h.toList()); if (m.short) Body(t("지금 메모리가 모자랍니다.", "Memory is short right now."), color = LocalLook.current.danger)
            KV(t("쓸 수 있음", "Available"), Fmt.size(m.avail)); if (m.info.isNotEmpty()) { KV(t("비어 있음", "Free"), Fmt.size(m.b("MemFree"))); KV(t("캐시", "Cache"), Fmt.size(m.b("Cached") + m.b("Buffers")) + t(" (필요하면 바로 비워짐)", " (given back when needed)")); val sw = m.b("SwapTotal"); if (sw > 0) KV(t("압축 · 스왑", "Compressed, swap"), "${Fmt.size(sw - m.b("SwapFree"))} / ${Fmt.size(sw)}") }; KV(t("모자람 기준", "Counts as short"), Fmt.size(m.low))
            Sub(t("Android 는 남는 메모리에 앱을 남겨 두어 빨리 다시 엽니다. 사용률이 높아도 '쓸 수 있음'이 넉넉하면 정상입니다.", "Android fills spare memory with apps so they reopen fast. A high percentage is normal while enough is available.")) }
        NowSection(t("쉬는 앱 치우기", "Clear resting apps")) {
            if (Phone.canClean) { Body(t("뒤에서 쉬고 있는 앱을 끝냅니다. 음악이나 길 안내처럼 일하는 앱은 남습니다.", "Ends apps that rest in the background. Apps at work, such as music or navigation, stay.")); Sub(t("버벅일 때만 쓰세요. 자주 하면 앱을 다시 켜느라 배터리를 더 씁니다.", "Use it only when things stutter. Doing it often costs battery, because apps have to start again."))
                NowBtn(if (busy) t("치우는 중", "Clearing") else t("지금 치우기", "Clear now"), kind = Kind.FILL, enabled = !busy) { busy = true; got = null; sc.launch { runCatching { Phone.clean(c) }.onSuccess { got = it }.onFailure { Ui.fail(it) }; busy = false; Phone.turn++ } }
                got?.let { (a, b) -> Body(if (b - a > 20L shl 20) t("${Fmt.size(b - a)} 늘었습니다 (${Fmt.size(a)} → ${Fmt.size(b)})", "${Fmt.size(b - a)} more available (${Fmt.size(a)} → ${Fmt.size(b)})") else t("거의 달라지지 않았습니다 (${Fmt.size(a)} → ${Fmt.size(b)}). 치울 것이 별로 없었습니다.", "Hardly any change (${Fmt.size(a)} → ${Fmt.size(b)}). There was little to clear.")) } }
            else { Body(t("이 기기에서는 RackUp 혼자 할 수 없습니다.", "RackUp cannot do this by itself here.")); Sub(t("Android 14 부터는 앱이 다른 앱을 끝내지 못하게 막혀 있습니다. '메모리 청소' 앱도 마찬가지입니다. Shizuku 가 있으면 됩니다.", "Since Android 14 apps can no longer end other apps, and that goes for every “memory cleaner”. With Shizuku it works.")) } }
        if (Sh.ready) { val s = rememberLoad(tick = Phone.turn) { Phone.running() }; NowSection(t("많이 쓰는 앱", "Biggest users")) { Loaded(s) { l -> Column { val x = l.sortedByDescending { it.kb }.take(8); val top = x.firstOrNull()?.kb?.coerceAtLeast(1) ?: 1; x.forEach { g -> val (n, p) = Phone.label(c, g.uid); Row(Modifier.padding(vertical = 6.dp), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) { AppPic(p, 28.dp); Column(Modifier.weight(1f), Arrangement.spacedBy(4.dp)) { Row { Body(n, Modifier.weight(1f), max = 1); Sub(Fmt.size(g.kb * 1024)) }; Meter(g.kb.toFloat() / top, status = false) } } } } }; NowBtn(t("실행 중인 앱 모두", "All running apps")) { Ui.sub = "run" } } }
    }
}

// ── 쓴 양 ──
@Composable
private fun UsePage(back: (() -> Unit)?) {
    val c = LocalContext.current; val u = remember(Phone.turn) { Phone.usage(c) }; var r by rememberSaveable { mutableStateOf("1") }; var k by rememberSaveable { mutableStateOf("back") }; var open by rememberSaveable { mutableStateOf<String?>(null) }
    if (!u && !Sh.ready) { NowPage(t("쓴 양", "Use"), null, back) { NeedUsage() }; return }
    val kinds = listOfNotNull(if (u) "back" to t("뒤에서 켜 둔 시간", "Background time") else null, if (u) "fg" to t("화면에 띄운 시간", "Screen time") else null, if (u) "data" to t("데이터", "Data") else null, if (Sh.ready) "bat" to t("배터리", "Battery") else null); if (kinds.none { it.first == k }) k = kinds[0].first
    NowPage(t("쓴 양", "Use"), null, back, full = true) {
        Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(8.dp)) { NowChips(kinds, k) { k = it }; if (k != "bat") NowChips(listOf("1" to t("24시간", "24 hours"), "7" to t("7일", "7 days")), r) { r = it }
            Sub(when (k) { "back" -> t("음악, 길 안내, 동기화처럼 알림을 띄우고 뒤에서 돈 시간입니다. 화면이 꺼진 동안 길면 배터리를 많이 쓴 앱입니다.", "Time spent working in the background with a notification, like music, navigation or syncing. Long times with the screen off cost battery."); "bat" -> t("마지막으로 충전한 뒤 Android 가 어림한 값입니다.", "Android's own estimate since the last charge."); "data" -> t("Wi-Fi 와 모바일을 더한 값입니다.", "Wi-Fi and mobile together."); else -> t("앱을 화면에 띄워 둔 시간입니다.", "Time the app was on screen.") } + if (!Sh.ready) t(" 앱마다 쓴 배터리는 Shizuku 가 있어야 읽습니다.", " Battery per app needs Shizuku.") else "") }
        if (k == "bat") { val s = rememberLoad(tick = Phone.turn) { Phone.power() ?: throw RackFail("sh", t("아직 쌓인 배터리 기록이 없습니다.", "No battery record yet.")) }; Loaded(s) { p -> val l = p.mah.entries.filter { it.value >= .1 }.sortedByDescending { it.value }.take(60); val top = l.firstOrNull()?.value ?: 1.0
            if (l.isEmpty()) NowEmpty(t("충전기를 뺀 뒤로 눈에 띄게(0.1 mAh 넘게) 쓴 앱이 아직 없습니다.", "Since unplugging, no app has used a noticeable amount (0.1 mAh) yet.")) else LazyColumn(Modifier.fillMaxSize().padding(top = 8.dp), contentPadding = PaddingValues(bottom = 24.dp)) { item { Column(Modifier.nowColumn().padding(horizontal = 16.dp)) { Sub(t("배터리로 쓴 시간 ${Fmt.dur(p.onBattery / 1000)}", "On battery for ${Fmt.dur(p.onBattery / 1000)}")) } }; items(l, key = { it.key }) { (id, v) -> val (n, pk) = Phone.label(c, id); Bar(n, pk, (v / top).toFloat(), "%.1f mAh".format(java.util.Locale.ROOT, v), if (p.capacity > 0) "%.1f%%".format(java.util.Locale.ROOT, v / p.capacity * 100) else "") { open = pk } } } } }
        else { val s = rememberLoad(r, tick = Phone.turn) { Phone.uses(c, r.toLong() * 86_400_000) }; Loaded(s) { m -> fun v(x: DUse): Long { return when (k) { "back" -> x.back; "fg" -> x.fg; else -> x.data } }; val l = m.values.filter { v(it) > if (k == "data") 100_000 else 30_000 }.sortedByDescending { v(it) }.take(80); val top = l.firstOrNull()?.let { v(it) }?.coerceAtLeast(1) ?: 1
            if (l.isEmpty()) NowEmpty(t("이 동안에는 없습니다.", "Nothing in this period.")) else LazyColumn(Modifier.fillMaxSize().padding(top = 8.dp), contentPadding = PaddingValues(bottom = 24.dp)) { items(l, key = { it.pkg }) { x -> val a = Phone.app(x.pkg); Bar(a?.label ?: x.pkg, x.pkg, v(x).toFloat() / top, if (k == "data") Fmt.size(x.data) else Fmt.dur(v(x) / 1000), when (k) { "back" -> if (x.backOff > 60_000) t("화면 꺼짐 ${Fmt.dur(x.backOff / 1000)}", "Screen off ${Fmt.dur(x.backOff / 1000)}") else ""; "data" -> t("모바일 ${Fmt.size(x.mobile)}", "Mobile ${Fmt.size(x.mobile)}"); else -> t("${x.starts}번 엶", "Opened ${x.starts}×") }) { if (a != null) open = a.pkg } } } } }
    }
    AppSheet(open) { open = null }
}
@Composable private fun Bar(n: String, pkg: String?, f: Float, right: String, below: String, go: () -> Unit) = Column(Modifier.nowColumn()) { Line(if (pkg != null) go else null) { AppPic(pkg); Column(Modifier.weight(1f), Arrangement.spacedBy(6.dp)) { Body(n, max = 1, bold = true); Meter(f, status = false) }; Column(Modifier.widthIn(min = 84.dp), horizontalAlignment = Alignment.End) { Body(right, max = 1); if (below.isNotEmpty()) Sub(below, max = 1) } } }

// ── 시작할 때 ──
@Composable
private fun BootPage(back: (() -> Unit)?) {
    var f by rememberSaveable { mutableStateOf("mine") }; var open by rememberSaveable { mutableStateOf<String?>(null) }; val c = LocalContext.current; val all = Phone.apps?.filter { it.boot && it.pkg != c.packageName }; val l = all?.filter { it.system == (f == "sys") && it.enabled }
    NowPage(t("시작할 때", "At startup"), all?.let { t("스스로 켜질 수 있는 앱 ${it.size}개", "${it.size} apps may start by themselves") }, back, full = true) {
        Column(Modifier.nowColumn().padding(horizontal = 16.dp), Arrangement.spacedBy(8.dp)) { NowChips(listOf("mine" to t("설치한 앱", "Installed"), "sys" to t("시스템", "System")), f) { f = it }
            Sub(t("기기를 켜면 신호를 받아 깨어나는 앱입니다. Android 에는 이것만 따로 끄는 스위치가 없습니다. 대신 '뒤에서 못 돌게 막기'를 하면 Android 13 부터는 그 앱이 직접 열기 전까지 시작 신호를 받지 않습니다 (Android 13 에 맞춘 앱만).", "These apps wake up when the device starts. Android has no switch for just that. But with “Do not run in the background”, on Android 13 and later the app gets no start signal until you open it (only apps made for Android 13 or later).") + if (!Sh.ready) t(" 막는 일은 앱의 '앱 정보 › 배터리'에서 하거나, Shizuku 가 있으면 여기서 합니다.", " Restrict it under App info › Battery, or right here with Shizuku.") else "") }
        if (l == null) Box(Modifier.fillMaxWidth().padding(48.dp), Alignment.Center) { NowDots() } else if (l.isEmpty()) NowEmpty(t("해당하는 앱이 없습니다.", "No matching apps.")) else LazyColumn(Modifier.fillMaxSize().padding(top = 8.dp), contentPadding = PaddingValues(bottom = 24.dp)) { items(l, key = { it.pkg }) { a -> val held = a.pkg in Phone.held; AppLine(a, if (held) (if (Build.VERSION.SDK_INT >= 33 && a.target >= 33) t("막음 · 열기 전까지 켜지지 않음", "Restricted · stays off until opened") else t("뒤에서 막음 · 시작 신호는 받음", "Restricted · still gets the start signal")) else (listOf(t("스스로 켜질 수 있음", "May start by itself")) + a.why).joinToString(" · "), "") { open = a.pkg } } }
    }
    AppSheet(open) { open = null }
}
