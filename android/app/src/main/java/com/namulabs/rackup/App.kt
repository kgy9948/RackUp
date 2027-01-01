// 앱 전체: 설정 값 · 지금 보는 화면 · 기록(문의에 붙임)
package com.namulabs.rackup

import android.app.Application
import android.content.Context
import android.content.SharedPreferences
import androidx.compose.runtime.*
import com.namulabs.rackup.core.Fp
import com.namulabs.rackup.core.RackFail
import com.namulabs.theme.Look
import com.namulabs.theme.NowThemes
import java.io.File

const val APP = "RackUp"
const val DONATE = "https://kgy9948.github.io/#support"

class App : Application() {
    override fun onCreate() {
        super.onCreate(); ctx = this; Prefs.init(this); Updater.init(this)
        NowThemes.init(this, Look.simple(false, 0x2C7A2E), Look.simple(true, 0x3EAB40))
        Log.init(this); Bell.init(this); Hub.init(this); CheckJob.plan(this)
        File(cacheDir, "share").listFiles()?.forEach { it.delete() }
    }
    companion object { lateinit var ctx: App; private set }
}

object Prefs {
    lateinit var sp: SharedPreferences; private set
    /** 화면 언어 (auto · ko · en) */
    var lang by mutableStateOf("auto"); private set
    var firstRun by mutableStateOf(false)
    /** 앱을 열 때 화면 잠금 확인 */
    var lock by mutableStateOf(false); private set
    /** 앱을 닫아 둔 동안의 확인 · 몇 분마다 · info 까지 알리기 */
    var bell by mutableStateOf(false); private set
    var every by mutableIntStateOf(15); private set
    var minor by mutableStateOf(false); private set
    /** 빠른 설정 타일이 맡은 PC */
    var tile by mutableStateOf(""); private set
    var lastCheck by mutableLongStateOf(0L); private set

    fun init(c: Context) {
        sp = c.getSharedPreferences("app", Context.MODE_PRIVATE); lang = sp.getString("lang", "auto") ?: "auto"; Lang.pick = { lang }; firstRun = !sp.getBoolean("firstRunDone", false); lock = sp.getBoolean("lock", false)
        bell = sp.getBoolean("bell", false); every = sp.getInt("every", 15); minor = sp.getBoolean("minor", false); tile = sp.getString("tile", "") ?: ""; lastCheck = sp.getLong("lastCheck", 0)
    }
    fun saveLang(v: String) { lang = v; sp.edit().putString("lang", v).apply() }
    fun saveLock(v: Boolean) { lock = v; sp.edit().putBoolean("lock", v).apply() }
    fun saveBell(c: Context, v: Boolean) { bell = v; sp.edit().putBoolean("bell", v).apply(); CheckJob.plan(c, true) }
    fun saveEvery(c: Context, v: Int) { every = v; sp.edit().putInt("every", v).apply(); CheckJob.plan(c, true) }
    fun saveMinor(v: Boolean) { minor = v; sp.edit().putBoolean("minor", v).apply() }
    fun saveTile(v: String) { tile = v; sp.edit().putString("tile", v).apply() }
    fun checked() { lastCheck = System.currentTimeMillis(); sp.edit().putLong("lastCheck", lastCheck).apply() }
    /** 이미 짝지은 QR 링크(지문만): Android 가 앱을 되살리며 같은 링크를 다시 건네도 짝짓기 화면을 또 열지 않게 */
    fun linked(link: String) { if (link.isNotEmpty()) sp.edit().putString("links", (used() + Fp.of(link.toByteArray())).takeLast(20).joinToString(",")).apply() }
    fun wasLinked(link: String) = Fp.of(link.toByteArray()) in used()
    private fun used() = (sp.getString("links", "") ?: "").split(',').filter { it.isNotEmpty() }
    fun seen() { sp.edit().putBoolean("firstRunDone", true).apply() }
}

/** 지금 보고 있는 화면과, 어디서나 뜨는 말 */
object Ui {
    const val PCS = "pcs"; const val PHONE = "phone"; const val ALERTS = "alerts"; const val SETTINGS = "settings"
    var tab by mutableStateOf(PCS)
    /** 연 PC 와 그 안의 쪽 (빈칸 = 한눈에) */
    var pc by mutableStateOf<String?>(null); var page by mutableStateOf("")
    /** 다른 쪽에서 '그때 보기'로 넘어갈 때 (유닉스 초, 0 = 없음) */
    var moment by mutableLongStateOf(0L)
    /** 이 기기 안의 쪽 (빈칸 = 한눈에) */
    var sub by mutableStateOf("")
    /** 짝짓기 화면: null = 닫힘. from = QR 링크나 주소 */
    var pair by mutableStateOf<PairStart?>(null)
    var say by mutableStateOf<String?>(null)
    var ask by mutableStateOf<Ask?>(null)
    var proof by mutableStateOf<Proof?>(null)
    fun open(p: Pc, page: String = "") { tab = PCS; pc = p.id; this.page = page }
    fun fail(e: Throwable) { Log.add("error: ${e.javaClass.simpleName} ${(e as? RackFail)?.code ?: e.message}"); say = why(e) }
    fun why(e: Throwable) = if (e is RackFail) e.message ?: e.code else t("처리하지 못했습니다: ", "Could not do that: ") + (e.message ?: e.javaClass.simpleName)
}
class PairStart(val link: String = "", val again: String? = null)
/** 확인을 받을 일: 제목 · 설명 · 버튼 이름 · 할 일 */
class Ask(val title: String, val text: String, val ok: String, val danger: Boolean = false, val run: () -> Unit)
/** PC 가 암호를 다시 물음: 맞으면 하려던 일을 이어서 함 */
class Proof(val pc: Pc, val go: () -> Unit)

/** 이 폰 안에만 남기는 짧은 기록. 주소 · 메일 · 토큰은 가림 */
object Log {
    private var f: File? = null
    fun init(c: Context) { f = File(c.filesDir, "log.txt").also { if (it.length() > 300_000) it.writeText(it.readText().takeLast(100_000)) }; add("start " + BuildConfig.VERSION_NAME) }
    @Synchronized fun add(s: String) { val x = redact(s).take(400); if (BuildConfig.DEBUG) android.util.Log.i(APP, x); runCatching { f?.appendText(java.text.SimpleDateFormat("MM-dd HH:mm:ss", java.util.Locale.US).format(java.util.Date()) + " " + x + "\n") } }
    fun read() = runCatching { f?.readText() }.getOrNull() ?: ""
    fun redact(s: String) = s.replace(Regex("""\b\d{1,3}(\.\d{1,3}){3}\b"""), "<ip>").replace(Regex("""\[?[0-9a-fA-F]{1,4}(:[0-9a-fA-F]{0,4}){3,}]?"""), "<ip6>").replace(Regex("""[\w.+-]+@[\w.-]+\.\w+"""), "<mail>").replace(Regex("""\b\d{6}\b"""), "<code>").replace(Regex("""[A-Za-z0-9_\-+/=]{24,}"""), "<token>").replace(Regex("""\\\\?Users\\\\?[^\\\s]+""", RegexOption.IGNORE_CASE), "\\\\Users\\\\<user>")
}
