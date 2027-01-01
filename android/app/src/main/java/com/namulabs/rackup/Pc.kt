// 등록한 PC 한 대와 그 저장. 연결 표(토큰)는 Android 키 저장소의 키로 잠가 둠
package com.namulabs.rackup

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import androidx.compose.runtime.*
import com.namulabs.rackup.core.*
import kotlinx.coroutines.sync.Mutex
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

/** 프로세스 한 줄 */
data class Proc(val pid: Int, val start: Long, val name: String, val desc: String, val user: String, val sys: Boolean, val ppid: Int, val cpu: Double, val mem: Long, val io: Long, val threads: Int, val gpu: Double, val paused: Boolean, val eco: Boolean) {
    companion object { fun of(o: JSONObject) = Proc(o.int("pid"), o.long("start"), clean(o.str("name"), 120), clean(o.str("desc"), 160), clean(o.str("user"), 80), o.yes("sys"), o.int("ppid"), o.dbl("cpu"), o.long("mem"), o.long("io"), o.int("threads"), o.dbl("gpu"), o.yes("paused"), o.yes("eco")) }
}

@Stable
class Pc(val id: String) {
    var name by mutableStateOf(""); var addrs by mutableStateOf(listOf<String>()); var fp = ""; var macs by mutableStateOf(listOf<String>())
    /** 계속 쓰는 표(없으면 한 번짜리 접속) · 지금 접속 */
    @Volatile var device = ""
    /** 잠긴 채로의 표. 키 저장소가 잠깐 답하지 않아도(켜진 직후 등) 저장된 표를 빈칸으로 덮지 않게 들고 있음 */
    @Volatile var sealed = ""; @Volatile private var sealedOf = ""
    private fun lock(): String { if (device.isEmpty()) return sealed; if (sealed.isNotEmpty() && sealedOf == device) return sealed; val s = Vault.seal(device); if (s.isNotEmpty()) { sealed = s; sealedOf = device }; return s }
    /** 표를 버림: PC 가 이 휴대폰을 잊었을 때만 */
    fun forget() { device = ""; ses = ""; sealed = ""; sealedOf = "" }
    fun unlock() { if (device.isEmpty() && sealed.isNotEmpty()) { device = Vault.open(sealed); sealedOf = device } }
    @Volatile var ses = ""; @Volatile var addr = ""
    var role by mutableStateOf(""); var trust by mutableStateOf("once"); var term by mutableStateOf(false); var files by mutableStateOf(false); var apps by mutableStateOf(false); var off by mutableStateOf(setOf<String>()); var win by mutableStateOf(true)
    /** 그 PC 의 RackUp 판 (빈칸 = 아직 모름). 없는 기능의 쪽을 숨기는 데 씀 */
    var ver by mutableStateOf(""); fun since(v: String) = ver.isNotEmpty() && Droid.atLeast(ver, v)
    var tell by mutableStateOf(true)
    var seen by mutableStateOf(Seen())
    /** PC 가 이 휴대폰을 잊었거나 한 번짜리 접속이 끝남 → 다시 짝지어야 함 */
    var lost by mutableStateOf(false)
    /** 그 PC 의 시계로 어디까지 알렸는지 */
    @Volatile var alertAt = 0L
    // ── 켜 둔 동안만 ──
    val lock = Mutex(); var sesId = ""; var me: JSONObject? = null
    var stats by mutableStateOf<JSONObject?>(null); var statsAt = 0L; val cpu = mutableStateListOf<Float>(); val mem = mutableStateListOf<Float>()
    var procs by mutableStateOf<List<Proc>?>(null); internal val procMap = LinkedHashMap<Int, Proc>()
    /** 바뀌었다는 소식의 수: 화면이 다시 읽게 */
    var powerTurn by mutableIntStateOf(0); var nowTurn by mutableIntStateOf(0); var progTurn by mutableIntStateOf(0); var autoTurn by mutableIntStateOf(0); var memTurn by mutableIntStateOf(0); var careTurn by mutableIntStateOf(0); var spotTurn by mutableIntStateOf(0); var noteTurn by mutableIntStateOf(0)
    var live by mutableStateOf(false)

    val linked get() = device.isNotEmpty() || sealed.isNotEmpty() || ses.isNotEmpty()
    val on get() = seen.st == St.ON
    val operate get() = role == "operate" || role == "admin"; val admin get() = role == "admin"
    fun has(module: String) = module !in off

    fun json() = obj("id" to id, "name" to name, "addrs" to addrs, "fp" to fp, "macs" to macs, "device" to lock(), "ses" to Vault.seal(ses), "addr" to addr, "role" to role, "trust" to trust, "term" to term, "files" to files, "apps" to apps, "off" to off.toList(), "win" to win, "ver" to ver, "tell" to tell, "alertAt" to alertAt, "lost" to lost,
        "st" to seen.st.name, "since" to seen.since, "boot" to seen.boot, "said" to seen.said, "last" to seen.last)
    companion object {
        fun of(o: JSONObject) = Pc(o.str("id")).apply {
            name = o.str("name"); addrs = o.strs("addrs"); fp = o.str("fp"); macs = o.strs("macs"); sealed = o.str("device"); unlock(); ses = Vault.open(o.str("ses")); addr = o.str("addr"); role = o.str("role"); trust = o.str("trust"); term = o.yes("term"); files = o.yes("files"); apps = o.yes("apps"); off = o.strs("off").toSet(); win = o.optBoolean("win", true); ver = o.str("ver"); tell = o.optBoolean("tell", true); alertAt = o.long("alertAt"); lost = o.yes("lost") || !linked
            seen = Seen(runCatching { St.valueOf(o.str("st")) }.getOrDefault(St.NEW), o.long("since"), o.long("boot"), o.strOrNull("said"), o.long("last"))
        }
    }
}

object Vault {
    private const val A = "rackup.tokens"
    private fun key(): SecretKey { val ks = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }; (ks.getKey(A, null) as? SecretKey)?.let { return it }
        return KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore").apply { init(KeyGenParameterSpec.Builder(A, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT).setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).setKeySize(256).build()) }.generateKey() }
    @Synchronized fun seal(s: String): String { if (s.isEmpty()) return ""; return runCatching { val c = Cipher.getInstance("AES/GCM/NoPadding").apply { init(Cipher.ENCRYPT_MODE, key()) }; Base64.encodeToString(c.iv + c.doFinal(s.toByteArray()), Base64.NO_WRAP) }.getOrElse { Log.add("vault: ${it.javaClass.simpleName}"); "" } }
    /** 못 열면(키가 사라짐) 빈 값 → 다시 짝짓기 */
    @Synchronized fun open(s: String): String { if (s.isEmpty()) return ""; return runCatching { val b = Base64.decode(s, Base64.NO_WRAP); Cipher.getInstance("AES/GCM/NoPadding").apply { init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, b, 0, 12)) }.doFinal(b, 12, b.size - 12).toString(Charsets.UTF_8) }.getOrElse { Log.add("vault: ${it.javaClass.simpleName}"); "" } }
}

/** 파일 하나를 통째로 (쓰다 끊겨도 옛것이 남게) */
class Keep(c: Context, name: String) {
    private val f = File(c.filesDir, name); private val tmp = File(c.filesDir, "$name.new")
    private val bak = File(c.filesDir, "$name.bak")
    /** 깨졌으면 바로 앞의 것으로 */
    @Synchronized fun read(): JSONArray = runCatching { JSONArray(f.readText()) }.getOrElse { if (f.exists()) Log.add("broken ${f.name}"); runCatching { JSONArray(bak.readText()) }.getOrElse { JSONArray() } }
    @Synchronized fun write(a: JSONArray) { runCatching { tmp.outputStream().use { it.write(a.toString().toByteArray()); it.fd.sync() }; if (f.exists()) runCatching { JSONArray(f.readText()); f.copyTo(bak, true) }; if (!tmp.renameTo(f)) { f.delete(); tmp.renameTo(f) } }.onFailure { Log.add("save: ${it.message}") } }
}
