// 앱 안에서 끝내는 업데이트: 확인 → 달라진 점 → 받기 → 파일 확인(크기 · SHA-256 · 패키지 · 서명) → 시스템 설치 창
//   확인 순서: 사이트의 releases.json (3시간 안에 만든 것) → GitHub API → 최신 릴리스 주소의 넘겨주기
package com.namulabs.rackup

import android.content.Context
import android.content.Intent
import android.content.SharedPreferences
import android.content.pm.PackageInfo
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.FileProvider
import org.json.JSONObject
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.SocketTimeoutException
import java.net.URL
import java.net.UnknownHostException
import java.security.MessageDigest
import kotlin.concurrent.thread

object Updater {
    sealed interface State {
        data object Idle : State
        data object Checking : State
        data object Latest : State
        data class Failed(val text: String, val again: Release? = null) : State
        data class Found(val r: Release) : State
        data class Getting(val r: Release, val done: Long, val total: Long) : State
        data class Ready(val r: Release, val file: File) : State
    }

    private lateinit var app: Context
    private lateinit var sp: SharedPreferences
    private val main = Handler(Looper.getMainLooper())
    var state by mutableStateOf<State>(State.Idle); private set
    /** 업데이트 창을 보여 줄지 */
    var open by mutableStateOf(false)
    var auto by mutableStateOf(true); private set
    /** 설치 허용 화면에서 돌아오면 이어서 설치 */
    var needPermission by mutableStateOf(false); private set
    @Volatile private var job = 0

    // 시험용 빌드(-PupdateBase=…)에서만 바뀜. 배포판은 늘 아래 주소
    private val base = BuildConfig.UPDATE_BASE
    private val site = base.ifEmpty { "https://kgy9948.github.io" }
    private val api = if (base.isEmpty()) "https://api.github.com" else "$base/api"
    private val web = if (base.isEmpty()) "https://github.com" else "$base/web"

    fun init(ctx: Context) {
        app = ctx.applicationContext
        sp = app.getSharedPreferences("update", Context.MODE_PRIVATE)
        auto = sp.getBoolean("auto", true)
        // 전에 받아 둔 새 버전 (설치 허용을 켜면 Android 가 앱을 껐다 켜기도 함). 지금 버전 이하면 지움
        val v = sp.getString("ready", "") ?: ""; val f = file(v)
        if (v.isNotEmpty() && UpdateCore.newer(v, BuildConfig.VERSION_NAME) && f.exists())
            state = State.Ready(Release(v, sp.getString("notes", "") ?: "", "", sp.getLong("size", 0), sp.getString("sha", "") ?: ""), f)
        else thread { dir().listFiles()?.forEach { it.delete() } }
    }
    fun saveAuto(v: Boolean) { auto = v; sp.edit().putBoolean("auto", v).apply() }
    private fun dir() = File(app.cacheDir, "update").apply { mkdirs() }
    private fun file(v: String) = File(dir(), UpdateCore.assetName(v.ifEmpty { "0" }))
    private fun ui(j: Int, a: () -> Unit) { main.post { if (j == job) a() } }

    /** 앱을 열 때: 하루에 한 번만, 새 버전이 있을 때만 알림. 안 되면 조용히 넘어감 */
    fun quiet() {
        if (!BuildConfig.SELF_UPDATE) return
        (state as? State.Ready)?.let { if (sp.getString("skip", "") != it.r.version) open = true; return }
        if (!auto || state != State.Idle) return
        val now = System.currentTimeMillis(); val last = sp.getLong("last", 0)
        if (now - last in 0 until 24 * 3600_000L) return
        check(true)
    }

    fun check(quiet: Boolean = false) {
        val s = state
        if (s is State.Checking || s is State.Getting) { if (!quiet) open = true; return }
        val j = ++job
        state = State.Checking; if (!quiet) open = true
        thread(name = "update-check") {
            sp.edit().putLong("last", System.currentTimeMillis()).apply()
            val r = runCatching { newest() }
            ui(j) {
                val v = r.getOrNull()
                when {
                    r.isFailure -> state = if (quiet) State.Idle else State.Failed(reason(r.exceptionOrNull()))
                    v == null || !UpdateCore.newer(v.version, BuildConfig.VERSION_NAME) -> state = if (quiet) State.Idle else State.Latest
                    quiet && sp.getString("skip", "") == v.version -> state = State.Idle
                    else -> { state = State.Found(v); open = true }
                }
            }
        }
    }

    /** 최신 릴리스. 이 앱의 APK 가 없는 릴리스면 null, 어디에도 닿지 못하면 예외 */
    private fun newest(): Release? {
        runCatching { UpdateCore.fromSite(text("$site/releases.json"), System.currentTimeMillis()) }.getOrNull()?.let { return it }
        val err: Throwable
        try { return latestFromApi() } catch (e: Throwable) { err = e }
        val c = connect("$web/kgy9948/RackUp/releases/latest").apply { instanceFollowRedirects = false }
        try {
            if (c.responseCode in 300..399) return UpdateCore.fromRedirect(c.getHeaderField("Location") ?: "", web)
            if (c.responseCode == 404) return null
            throw err
        } finally { c.disconnect() }
    }
    private fun latestFromApi() = UpdateCore.release(JSONObject(text("$api/repos/kgy9948/RackUp/releases/latest")))

    private fun connect(u: String): HttpURLConnection {
        if (base.isEmpty() && !u.startsWith("https://")) throw IOException("https only")
        return (URL(u).openConnection() as HttpURLConnection).apply {
            connectTimeout = 10_000; readTimeout = 20_000
            setRequestProperty("User-Agent", "RackUp-Android/" + BuildConfig.VERSION_NAME)
            setRequestProperty("Accept", "application/json, */*")
        }
    }
    private fun text(u: String): String {
        val c = connect(u)
        try { if (c.responseCode != 200) throw IOException("HTTP ${c.responseCode}"); val o = java.io.ByteArrayOutputStream(); c.inputStream.use { i -> val b = ByteArray(1 shl 16); while (true) { val n = i.read(b); if (n < 0) break; o.write(b, 0, n); if (o.size() > 16 shl 20) throw IOException("too big") } }; return o.toString("UTF-8") } finally { c.disconnect() }
    }

    fun download(r0: Release) {
        val j = ++job
        needPermission = false
        state = State.Getting(r0, 0, r0.size)
        thread(name = "update-get") {
            var r = r0
            val out = file(r.version); val part = File(out.path + ".part")
            try {
                // 확인 값(SHA-256)이 빠져 있으면 GitHub → 사이트 차례로 다시 물음. 어디에도 없으면 받지 않음
                for (ask in listOf<() -> Release?>({ latestFromApi() }, { UpdateCore.fromSite(text("$site/releases.json"), System.currentTimeMillis()) })) if (r.sha256.isEmpty()) runCatching { ask() }.getOrNull()?.let { if (it.version == r.version) r = r.copy(sha256 = it.sha256, size = if (r.size > 0) r.size else it.size) }
                if (r.sha256.isEmpty()) throw Problem(say(UpdateCore.Bad.NO_HASH)); if (!UpdateCore.ours(r.url, r.version, web)) throw Problem(say(UpdateCore.Bad.WHERE))
                dir().listFiles()?.forEach { it.delete() }
                if (r.size > 0 && dir().usableSpace < r.size + (20L shl 20)) throw Problem(t("저장 공간이 부족해 받지 못했습니다. 공간을 비우고 다시 해 주세요.", "Not enough storage to download. Free some space and try again."))
                val c = connect(r.url)
                try {
                    if (c.responseCode != 200) throw IOException("HTTP ${c.responseCode}")
                    if (base.isEmpty() && c.url.protocol != "https") throw IOException("https only")
                    val total = if (r.size > 0) r.size else c.contentLengthLong
                    var done = 0L; var shown = 0L
                    c.inputStream.use { i -> part.outputStream().use { o ->
                        val b = ByteArray(1 shl 16)
                        while (true) {
                            if (j != job) return@thread
                            val n = i.read(b); if (n < 0) break
                            o.write(b, 0, n); done += n
                            if (total > 0 && done > total) throw Problem(say(UpdateCore.Bad.SIZE))
                            val now = System.currentTimeMillis()
                            if (now - shown > 120) { shown = now; val d = done; ui(j) { state = State.Getting(r, d, total) } }
                        }
                    } }
                    if (total > 0 && done != total) throw IOException("short")
                } finally { c.disconnect() }
                UpdateCore.checkFile(part, r)?.let { throw Problem(say(it)) }
                checkApk(part)?.let { throw Problem(say(it)) }
                if (!part.renameTo(out)) throw IOException("rename")
                sp.edit().putString("ready", r.version).putString("notes", r.notes).putString("sha", r.sha256.ifEmpty { UpdateCore.sha256(out) }).putLong("size", out.length()).apply()
                val ok = r
                ui(j) { state = State.Ready(ok, out) }
            } catch (e: Throwable) {
                ui(j) { state = State.Failed(if (e is Problem) e.message!! else reason(e), r0) }
            } finally { if (j == job || !out.exists()) part.delete() }
        }
    }
    fun cancel() { val s = state; job++; state = if (s is State.Getting) State.Found(s.r) else State.Idle }
    fun skip(r: Release) { sp.edit().putString("skip", r.version).apply(); forget(); open = false }
    private fun forget() { job++; state = State.Idle; needPermission = false; sp.edit().remove("ready").apply(); thread { dir().listFiles()?.forEach { it.delete() } } }

    /** 시스템 설치 창으로 넘김. 'RackUp 의 앱 설치 허용' 이 꺼져 있으면 먼저 안내 */
    fun install(ctx: Context) {
        val s = state as? State.Ready ?: return
        if (!app.packageManager.canRequestPackageInstalls()) { needPermission = true; return }
        needPermission = false
        thread {
            // 받아 둔 뒤에 바뀌지 않았는지 다시 확인
            val sha = sp.getString("sha", "") ?: ""
            val bad = if (!s.file.exists()) UpdateCore.Bad.SIZE else UpdateCore.checkFile(s.file, s.r.copy(sha256 = sha)) ?: checkApk(s.file)
            main.post {
                if (bad != null) { forget(); state = State.Failed(say(bad)); return@post }
                val u = FileProvider.getUriForFile(app, app.packageName + ".files", s.file)
                val i = Intent(Intent.ACTION_VIEW).setDataAndType(u, "application/vnd.android.package-archive").addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                AfterUpdate.mark(ctx); runCatching { ctx.startActivity(i) }.onFailure { state = State.Failed(t("설치 창을 열지 못했습니다.", "Couldn't open the installer.")) }
            }
        }
    }
    fun askPermission(ctx: Context) {
        val u = Uri.parse("package:" + app.packageName)
        runCatching { ctx.startActivity(Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, u)) }
            .onFailure { runCatching { ctx.startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, u)) } }
    }
    /** 설치 허용 화면에서 돌아왔을 때 */
    fun resumed(ctx: Context) { if (needPermission && app.packageManager.canRequestPackageInstalls()) install(ctx) }

    private class Problem(m: String) : Exception(m)

    private fun checkApk(f: File): UpdateCore.Bad? {
        val pm = app.packageManager
        val i = info { pm.getPackageArchiveInfo(f.path, it) }
        val me = info { pm.getPackageInfo(app.packageName, it) } ?: return UpdateCore.Bad.SIGNER
        return UpdateCore.checkApk(i?.packageName, i?.let(::code) ?: 0, signers(i), app.packageName, code(me), signers(me))
    }
    private fun info(get: (Int) -> PackageInfo?): PackageInfo? {
        if (Build.VERSION.SDK_INT >= 28) runCatching { get(PackageManager.GET_SIGNING_CERTIFICATES) }.getOrNull()?.let { if (signers(it).isNotEmpty()) return it }
        @Suppress("DEPRECATION") return runCatching { get(PackageManager.GET_SIGNATURES) }.getOrNull()
    }
    private fun code(p: PackageInfo) = @Suppress("DEPRECATION") if (Build.VERSION.SDK_INT >= 28) p.longVersionCode else p.versionCode.toLong()
    private fun signers(p: PackageInfo?): Set<String> {
        @Suppress("DEPRECATION") val s = (if (Build.VERSION.SDK_INT >= 28) p?.signingInfo?.apkContentsSigners else null) ?: p?.signatures ?: return emptySet()
        return s.map { x -> MessageDigest.getInstance("SHA-256").digest(x.toByteArray()).joinToString("") { "%02x".format(it) } }.toSet()
    }

    private fun reason(e: Throwable?): String = when (e) {
        is UnknownHostException, is java.net.ConnectException, is java.net.NoRouteToHostException -> t("이 기기가 인터넷에 닿지 않습니다. PC 연결과는 따로입니다.", "This device can't reach the internet. Your PC connections are separate.")
        is SocketTimeoutException -> t("시간 안에 답이 오지 않았습니다. 나중에 다시 확인하세요.", "No answer in time. Try later.")
        else -> t("버전 정보를 읽지 못했습니다. 나중에 다시 확인하세요.", "The version information couldn't be read. Try later.") + (e?.message?.takeIf { it.startsWith("HTTP") }?.let { " ($it)" } ?: "")
    }
    private fun say(b: UpdateCore.Bad): String = when (b) {
        UpdateCore.Bad.SIZE, UpdateCore.Bad.HASH -> t("파일의 확인 값이 맞지 않아 지웠습니다. 다시 받으세요.", "The checksum didn't match, so the file was deleted. Download it again.")
        UpdateCore.Bad.NO_HASH -> t("이 릴리스에는 파일이 진짜인지 확인할 값이 없어 받지 않았습니다. 잠시 뒤 다시 해 보세요.", "This release has no checksum to verify the file, so it was not downloaded. Try again later.")
        UpdateCore.Bad.WHERE -> t("RackUp 의 릴리스 주소가 아니라 받지 않았습니다.", "That is not a RackUp release address, so nothing was downloaded.")
        UpdateCore.Bad.NOT_APK -> t("받은 파일이 앱 설치 파일이 아니라 지웠습니다.", "The downloaded file isn't an app package and was deleted.")
        UpdateCore.Bad.PACKAGE, UpdateCore.Bad.SIGNER -> t("받은 파일이 RackUp 를 만든 곳의 것이 아니라 지웠습니다. 설치하지 않았습니다.", "The downloaded file doesn't come from the makers of RackUp. It was deleted and not installed.")
        UpdateCore.Bad.OLD -> t("받은 파일이 지금 버전보다 새것이 아니라 지웠습니다.", "The downloaded file isn't newer than this version and was deleted.")
    }
}
