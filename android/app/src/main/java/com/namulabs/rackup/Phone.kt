// 이 기기: 앱 목록 · 쓴 양 · 실행 중 · 메모리 · 멈추기/제한/얼리기. TaskNow 의 Usage.kt · Mem.kt · Task.kt 를 줄여 옮김 (kgy9948/TaskNow)
package com.namulabs.rackup

import android.Manifest
import android.app.*
import android.app.admin.DevicePolicyManager
import android.app.usage.*
import android.content.*
import android.content.pm.*
import android.net.ConnectivityManager
import android.net.Uri
import android.os.*
import android.provider.Settings
import android.util.LruCache
import androidx.compose.runtime.*
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.core.app.NotificationManagerCompat
import androidx.core.graphics.drawable.toBitmap
import com.namulabs.rackup.core.*
import kotlinx.coroutines.*
import java.io.File

class PhoneApp(val pkg: String, val label: String, val uid: Int, val system: Boolean, val enabled: Boolean, val icon: Boolean, val boot: Boolean, val target: Int, val version: String, val installed: Long) {
    /** 뒤에서 오래 살아 있을 수 있는 까닭 */
    var why: List<String> = emptyList(); var free = false; var size = 0L; var last = 0L
}
class Mem(val total: Long, val avail: Long, val low: Long, val short: Boolean, val info: Map<String, Long>) { val used get() = total - avail; fun b(k: String) = (info[k] ?: 0L) * 1024 }

@Suppress("DEPRECATION")
object Phone {
    val user = Process.myUid() / 100000
    var apps by mutableStateOf<List<PhoneApp>?>(null); private set
    /** 뒤에서 도는 것을 막아 둔 앱 (Shizuku 로만 읽힘) */
    var held by mutableStateOf<Set<String>>(emptySet()); private set
    var turn by mutableIntStateOf(0)
    fun app(pkg: String?) = apps?.firstOrNull { it.pkg == pkg }

    // ── 허락 ──
    fun usage(c: Context): Boolean { val o = c.getSystemService(AppOpsManager::class.java); val m = if (Build.VERSION.SDK_INT >= 29) o.unsafeCheckOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), c.packageName) else o.checkOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), c.packageName); return if (m == AppOpsManager.MODE_DEFAULT) c.checkSelfPermission(Manifest.permission.PACKAGE_USAGE_STATS) == PackageManager.PERMISSION_GRANTED else m == AppOpsManager.MODE_ALLOWED }
    fun go(c: Context, vararg l: Intent) { for (i in l) if (runCatching { c.startActivity(i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.isSuccess) return; Ui.say = t("이 기기에는 그 설정 화면이 없습니다.", "This device has no such settings page.") }
    fun askUsage(c: Context) = go(c, Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS, Uri.parse("package:" + c.packageName)), Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS))
    fun info(c: Context, pkg: String) = go(c, Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$pkg")))

    // ── 메모리 ──
    fun mem(c: Context): Mem { val mi = ActivityManager.MemoryInfo(); c.getSystemService(ActivityManager::class.java).getMemoryInfo(mi); val m = HashMap<String, Long>(); runCatching { File("/proc/meminfo").forEachLine { l -> l.substringAfter(':').trim().substringBefore(' ').toLongOrNull()?.let { m[l.substringBefore(':')] = it } } }; return Mem(mi.totalMem, mi.availMem, mi.threshold, mi.lowMemory, m) }
    /** Android 14 부터는 다른 앱의 뒤쪽 프로세스를 앱이 끝낼 수 없음 → 그때는 Shizuku 로만 */
    val canClean get() = Sh.ready || Build.VERSION.SDK_INT < 34
    /** 쉬고 있는 앱 프로세스를 끝냄. 앞뒤의 '쓸 수 있는 메모리' */
    suspend fun clean(c: Context): Pair<Long, Long> = withContext(Dispatchers.IO) { val a = mem(c).avail
        if (Sh.ready) Sh.must("am", "kill-all") else { val am = c.getSystemService(ActivityManager::class.java); val k = core(c); c.packageManager.getInstalledApplications(0).filter { it.flags and ApplicationInfo.FLAG_SYSTEM == 0 && it.packageName !in k }.forEach { runCatching { am.killBackgroundProcesses(it.packageName) } } }
        delay(1500); a to mem(c).avail }

    // ── 앱 ──
    private fun ours(c: Context, key: String) = runCatching { Settings.Secure.getString(c.contentResolver, key) }.getOrNull() ?: ""
    /** 손대면 기기를 못 쓰게 될 수 있는 것: 홈 · 키보드 · 시스템 · 전화 · Shizuku · 이 앱 */
    fun core(c: Context): Set<String> = HashSet<String>().apply { add(c.packageName); add(Sh.PKG); add("android"); add("com.android.systemui"); add("com.android.phone"); add("com.android.settings"); add("com.android.shell"); add("com.google.android.gms"); c.packageManager.resolveActivity(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME), PackageManager.MATCH_DEFAULT_ONLY)?.activityInfo?.packageName?.let(::add); ours(c, Settings.Secure.DEFAULT_INPUT_METHOD).substringBefore('/').takeIf { it.isNotEmpty() }?.let(::add) }
    suspend fun load(c: Context) = withContext(Dispatchers.IO) {
        val pm = c.packageManager; val pw = c.getSystemService(PowerManager::class.java); val icons = pm.queryIntentActivities(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), PackageManager.MATCH_DISABLED_COMPONENTS).map { it.activityInfo.packageName }.toSet()
        val boot = listOf(Intent.ACTION_BOOT_COMPLETED, Intent.ACTION_LOCKED_BOOT_COMPLETED).flatMap { pm.queryBroadcastReceivers(Intent(it), PackageManager.MATCH_DIRECT_BOOT_AWARE or PackageManager.MATCH_DIRECT_BOOT_UNAWARE) }.map { it.activityInfo.packageName }.toSet()
        val a11y = ours(c, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES).split(':').map { it.substringBefore('/') }.filter { it.isNotEmpty() }.toSet(); val lis = runCatching { NotificationManagerCompat.getEnabledListenerPackages(c) }.getOrDefault(emptySet()); val adm = runCatching { c.getSystemService(DevicePolicyManager::class.java).activeAdmins?.map { it.packageName }?.toSet() }.getOrNull() ?: emptySet()
        val u = usage(c); val sm = c.getSystemService(StorageStatsManager::class.java); val last = if (u) runCatching { val n = System.currentTimeMillis(); c.getSystemService(UsageStatsManager::class.java).queryAndAggregateUsageStats(n - 365L * 86_400_000, n) }.getOrNull() else null
        val l = pm.getInstalledApplications(PackageManager.MATCH_DISABLED_COMPONENTS).map { ai -> val p = ai.packageName; val pi = runCatching { pm.getPackageInfo(p, 0) }.getOrNull()
            PhoneApp(p, clean(ai.loadLabel(pm).toString(), 80).ifEmpty { p }, ai.uid, ai.flags and ApplicationInfo.FLAG_SYSTEM != 0, ai.enabled, p in icons, p in boot, ai.targetSdkVersion, pi?.versionName ?: "", pi?.firstInstallTime ?: 0).apply {
                free = runCatching { pw.isIgnoringBatteryOptimizations(p) }.getOrDefault(false); this.last = last?.get(p)?.lastTimeUsed?.takeIf { it > 86_400_000 } ?: 0
                why = listOfNotNull(if (free) t("배터리 제한 없음", "No battery limit") else null, if (p in a11y) t("접근성 서비스", "Accessibility service") else null, if (p in lis) t("알림 읽기", "Reads notifications") else null, if (p in adm) t("기기 관리자", "Device admin") else null, if (pm.checkPermission("android.permission.ACCESS_BACKGROUND_LOCATION", p) == PackageManager.PERMISSION_GRANTED) t("늘 위치 허용", "Location always allowed") else null)
                size = if (u) runCatching { sm.queryStatsForPackage(android.os.storage.StorageManager.UUID_DEFAULT, p, Process.myUserHandle()).let { it.appBytes + it.dataBytes } }.getOrDefault(0) else runCatching { File(ai.sourceDir).length() }.getOrDefault(0)
            } }.sortedBy { it.label.lowercase() }
        val h = if (Sh.ready) Droid.names(Sh.out("cmd", "appops", "query-op", "--user", "$user", "RUN_ANY_IN_BACKGROUND", "ignore")) else emptySet()
        withContext(Dispatchers.Main) { apps = l; held = h }
    }
    fun label(c: Context, uid: Int): Pair<String, String?> {
        // 여러 시스템 앱이 함께 쓰는 번호: 그 가운데 한 앱의 이름을 대면 잘못 알게 됨
        when (uid % 100000) { 0 -> return t("커널", "Kernel") to null; 1000 -> return t("Android 시스템", "Android system") to null; 1001 -> return t("전화 서비스", "Phone service") to null; 1002 -> return t("블루투스", "Bluetooth") to null; 1041 -> return t("소리", "Audio") to null }
        val l = runCatching { c.packageManager.getPackagesForUid(uid) }.getOrNull().orEmpty(); val a = apps?.filter { it.pkg in l }.orEmpty(); val x = a.firstOrNull { it.icon } ?: a.firstOrNull(); return (x?.label ?: "UID $uid") to x?.pkg }
    private val pics = LruCache<String, ImageBitmap>(300)
    suspend fun icon(c: Context, pkg: String): ImageBitmap? = pics.get(pkg) ?: withContext(Dispatchers.IO) { runCatching { c.packageManager.getApplicationIcon(pkg).toBitmap(96, 96).asImageBitmap().also { pics.put(pkg, it) } }.getOrNull() }

    // ── 쓴 양 ──
    suspend fun uses(c: Context, ms: Long): Map<String, DUse> = withContext(Dispatchers.IO) {
        val to = System.currentTimeMillis(); val from = to - ms; val q = c.getSystemService(UsageStatsManager::class.java).queryEvents(from, to); val l = ArrayList<DEvent>(); val e = UsageEvents.Event(); while (q != null && q.hasNextEvent()) { q.getNextEvent(e); if (e.eventType in TYPES) l += DEvent(e.eventType, e.packageName ?: "android", e.className ?: "", e.timeStamp) }
        val m = HashMap(Uses.of(l, from, to, c.getSystemService(PowerManager::class.java).isInteractive)); val names = HashMap<Int, String?>(); val nm = c.getSystemService(NetworkStatsManager::class.java)
        for (k in intArrayOf(ConnectivityManager.TYPE_WIFI, ConnectivityManager.TYPE_MOBILE)) runCatching { val s = nm.querySummary(k, null, from, to); val b = NetworkStats.Bucket(); while (s.hasNextBucket()) { s.getNextBucket(b); if (b.uid < 0 || b.uid / 100000 != user) continue; val p = names.getOrPut(b.uid) { if (b.uid == 1000) "android" else label(c, b.uid).second } ?: continue; val u = m.getOrPut(p) { DUse(p) }; val n = b.rxBytes + b.txBytes; if (k == ConnectivityManager.TYPE_WIFI) u.wifi += n else u.mobile += n; if (b.state != NetworkStats.Bucket.STATE_FOREGROUND) u.backData += n }; s.close() }.onFailure { Log.add("net use: ${it.javaClass.simpleName}") }
        m }
    private val TYPES = setOf(1, 2, 15, 16, 19, 20, 26)

    // ── 실행 중 (Shizuku) ──
    private var memAt = 0L; private var memOld: Map<Int, Pair<String, Long>> = emptyMap()
    suspend fun running(): List<DGroup> = withContext(Dispatchers.IO) { val now = SystemClock.elapsedRealtime()
        // 메모리는 읽는 데 몇 초 걸려서 20초에 한 번만
        if (now - memAt > 20_000 || memOld.isEmpty()) { memOld = Droid.mem(Sh.exec("dumpsys", "meminfo").second); memAt = now }
        val l = Droid.lru(Sh.exec("dumpsys", "activity", "lru").second); if (l.isEmpty()) throw RackFail("sh", t("실행 중인 앱을 읽지 못했습니다. Shizuku 가 켜져 있는지 확인해 주세요.", "Could not read the running apps. Check that Shizuku is running.")); Droid.groups(l, Droid.cpu(Sh.exec("dumpsys", "cpuinfo").second), memOld) }
    suspend fun power(): DPower? = withContext(Dispatchers.IO) { Droid.power(Sh.exec("dumpsys", "batterystats", secs = 40).second) }

    // ── 다루기 (Shizuku) ──
    private fun act(done: String?, f: suspend () -> Unit) { Hub.io.launch { val r = runCatching { f() }; withContext(Dispatchers.Main) { turn++; r.onSuccess { if (done != null) Ui.say = done }.onFailure { Ui.fail(it) } } } }
    fun stop(pkg: String) = act(null) { Sh.must("am", "force-stop", "--user", "$user", pkg) }
    /** 뒤에서 못 돌게. 배터리 제한 없음이던 앱은 그것도 거두고, 풀 때 돌려놓음 */
    fun hold(c: Context, a: PhoneApp, on: Boolean) = act(null) {
        val sp = Prefs.sp; if (on) { Sh.must("cmd", "appops", "set", "--user", "$user", a.pkg, "RUN_ANY_IN_BACKGROUND", "ignore"); if (a.free) { sp.edit().putBoolean("free." + a.pkg, true).apply(); Sh.must("cmd", "deviceidle", "whitelist", "-" + a.pkg) } }
        else { Sh.must("cmd", "appops", "set", "--user", "$user", a.pkg, "RUN_ANY_IN_BACKGROUND", "allow"); if (sp.getBoolean("free." + a.pkg, false)) { Sh.must("cmd", "deviceidle", "whitelist", "+" + a.pkg); sp.edit().remove("free." + a.pkg).apply() } }; load(c) }
    fun freeze(c: Context, a: PhoneApp, on: Boolean) = act(null) { if (on) Sh.must("pm", "disable-user", "--user", "$user", a.pkg) else Sh.must("pm", "enable", "--user", "$user", a.pkg); load(c) }
}
