// 앱을 닫아 둔 동안의 가벼운 확인. 상주 서비스 없이 Android 의 예약(JobScheduler)만 씀 → 배터리는 거의 안 들지만 때는 Android 가 정함
package com.namulabs.rackup

import android.app.job.*
import android.content.ComponentName
import android.content.Context
import kotlinx.coroutines.*

class CheckJob : JobService() {
    private var job: Job? = null
    override fun onStartJob(params: JobParameters): Boolean {
        job = Hub.io.launch { try { withTimeoutOrNull(60_000) { if (!Hub.fore) Hub.pcs.toList().map { p -> launch { runCatching { Hub.check(p) } } }.joinAll() }; Prefs.checked(); Hub.save(); Faces.now(this@CheckJob) } finally { jobFinished(params, false) } }
        return true
    }
    override fun onStopJob(params: JobParameters): Boolean { job?.cancel(); return false }
    companion object {
        /** 켜 두었고 지켜볼 PC 가 있을 때만 예약 (위젯을 두었을 때도) */
        fun plan(c: Context, again: Boolean = false) {
            val js = c.getSystemService(JobScheduler::class.java); val need = Hub.pcs.isNotEmpty() && (Prefs.bell || Faces.used(c))
            if (!need) { js.cancel(1); return }; if (!again && js.getPendingJob(1) != null) return
            val ms = Prefs.every * 60_000L; runCatching { js.schedule(JobInfo.Builder(1, ComponentName(c, CheckJob::class.java)).setRequiredNetworkType(JobInfo.NETWORK_TYPE_ANY).setPeriodic(ms, ms / 3).setPersisted(true).build()) }.onFailure { Log.add("job: ${it.message}") }
        }
    }
}
