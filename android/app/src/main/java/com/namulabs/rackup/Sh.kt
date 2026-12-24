// 셸 권한(uid 2000)으로 시키기: Shizuku 가 있을 때만. 없으면 이 앱이 할 수 있는 데까지만 함
package com.namulabs.rackup

import android.content.Context
import android.content.pm.PackageManager
import androidx.compose.runtime.*
import kotlinx.coroutines.*
import rikka.shizuku.Shizuku
import java.util.concurrent.TimeUnit
import kotlin.concurrent.thread

object Sh {
    const val PKG = "moe.shizuku.privileged.api"
    enum class St { NONE, STOPPED, ASK, READY }
    var st by mutableStateOf(St.NONE); private set
    /** 시험용 디버그 빌드만 채움 */
    @Volatile var stand: ((Array<out String>) -> Pair<Int, String>)? = null
    val ready get() = st == St.READY
    private var hooked = false

    fun look(c: Context) {
        if (!hooked) { hooked = true; runCatching { Shizuku.addRequestPermissionResultListener { _, _ -> look(c.applicationContext) }; Shizuku.addBinderReceivedListener { look(c.applicationContext) }; Shizuku.addBinderDeadListener { look(c.applicationContext) } } }
        st = when {
            stand != null -> St.READY
            !runCatching { Shizuku.pingBinder() }.getOrDefault(false) || runCatching { Shizuku.isPreV11() }.getOrDefault(true) -> if (runCatching { c.packageManager.getPackageInfo(PKG, 0) }.isSuccess) St.STOPPED else St.NONE
            runCatching { Shizuku.checkSelfPermission() == PackageManager.PERMISSION_GRANTED }.getOrDefault(false) -> St.READY
            else -> St.ASK
        }
    }
    fun ask() { runCatching { Shizuku.requestPermission(4711) }.onFailure { Ui.say = t("Shizuku 에 물어보지 못했습니다. Shizuku 앱에서 직접 RackUp 을 허용해 주세요.", "Could not ask Shizuku. Allow RackUp in the Shizuku app instead.") } }

    /** (끝난 값, 나온 글). 글자 배열 그대로 넘기므로 앱 이름이 명령으로 풀리지 않음 */
    fun exec(vararg cmd: String, secs: Long = 25): Pair<Int, String> {
        stand?.let { return it(cmd) }
        return try {
            // Shizuku API 13 은 newProcess 를 숨겨 두어 이름으로 부름 (proguard-rules.pro 에서 지키게 함)
            val m = Shizuku::class.java.getDeclaredMethod("newProcess", Array<String>::class.java, Array<String>::class.java, String::class.java); m.isAccessible = true; val p = m.invoke(null, arrayOf(*cmd), null, null) as Process
            var err = ""; val e = thread { err = runCatching { p.errorStream.bufferedReader().readText() }.getOrDefault("") }; val end = thread { if (runCatching { !p.waitFor(secs, TimeUnit.SECONDS) }.getOrDefault(false)) runCatching { p.destroy() } }
            val out = p.inputStream.bufferedReader().readText(); e.join(2000); end.join(3000); runCatching { p.exitValue() }.getOrDefault(0) to (out + err).trim()
        } catch (e: Throwable) { Log.add("shizuku: ${(e.cause ?: e).javaClass.simpleName}"); -1 to ((e.cause ?: e).message ?: e.javaClass.simpleName) }
    }
    suspend fun out(vararg cmd: String) = withContext(Dispatchers.IO) { exec(*cmd).second }
    /** 바꾸는 일: 안 되면 까닭을 던짐 */
    suspend fun must(vararg cmd: String) = withContext(Dispatchers.IO) { val (c, o) = exec(*cmd); Log.add("sh ${cmd.take(2).joinToString(" ")}: $c"); if (c != 0 || o.startsWith("Error") || "Exception" in o) error(o.lines().firstOrNull { it.isNotBlank() }?.take(200) ?: "code $c"); o }
}
