// 켜짐 · 꺼짐 판단: PC 가 한 말과 두드려 본 결과로 아는 만큼만 말함. 화면 · Android 코드 없음
package com.namulabs.rackup.core

import kotlin.math.abs

enum class St {
    /** 아직 확인 전 */ NEW, /** 켜짐 */ ON, /** 끄는 중 */ STOPPING, /** 다시 시작하는 중 */ RESTARTING, /** 절전 */ SLEEP,
    /** 꺼짐 (끄기 전에 PC 가 말해 줌) */ OFF, /** 대답 없음: 꺼졌는지 네트워크가 끊겼는지 모름 */ SILENT, /** PC 는 켜져 있고 RackUp 만 꺼짐 */ APP,
    /** 휴대폰이 그 네트워크에 없어 알 수 없음 */ AWAY, /** 인증서가 등록할 때와 다름 */ CERT
}
/** 두드려 본 결과 */
sealed class Probe {
    class Ok(val boot: Long, val going: String?) : Probe()
    data object Refused : Probe(); data object Silent : Probe(); data object Away : Probe(); data object Cert : Probe()
}
data class Seen(val st: St = St.NEW, val since: Long = 0, val boot: Long = 0, val said: String? = null, val last: Long = 0)
enum class Turn { ON, OFF, SILENT, RESTART, SLEEP, WAKE, BACK, APP, CERT }

object Judge {
    /** 이전 상태 + 결과 → 새 상태와, 바뀌었으면 무슨 일인지. now = 초 */
    fun next(v: Seen, p: Probe, now: Long): Pair<Seen, Turn?> = when (p) {
        is Probe.Ok -> {
            val st = when (p.going) { null -> St.ON; "restart" -> St.RESTARTING; "sleep" -> St.SLEEP; "app" -> St.APP; else -> St.STOPPING }
            val reboot = v.boot > 0 && p.boot > 0 && abs(p.boot - v.boot) > 60
            val turn = if (st != St.ON) (if (v.st == St.NEW || v.st == st) null else if (st == St.SLEEP) Turn.SLEEP else if (st == St.APP) Turn.APP else null) else when {
                v.st == St.NEW || v.st == St.CERT -> null
                reboot -> if (v.said == "shutdown" || v.st == St.OFF) Turn.ON else Turn.RESTART
                v.st == St.SLEEP -> Turn.WAKE
                v.st == St.OFF || v.st == St.SILENT || v.st == St.STOPPING || v.st == St.RESTARTING -> Turn.BACK
                else -> null
            }
            val fresh = v.st != st || reboot
            Seen(st, if (fresh) now else v.since, if (p.boot > 0) p.boot else v.boot, if (st == St.ON) null else p.going, now) to turn
        }
        Probe.Cert -> if (v.st == St.CERT) v to null else v.copy(st = St.CERT, since = now) to Turn.CERT
        // 모르는 것은 바뀐 것이 아님: 마지막으로 안 상태를 지우지 않되 화면에는 '알 수 없음'
        Probe.Away -> if (v.st == St.AWAY) v to null else v.copy(st = St.AWAY, since = now) to null
        Probe.Refused -> down(v, St.APP, Turn.APP, now)
        Probe.Silent -> when (v.said) {
            "shutdown", "off" -> down(v, St.OFF, Turn.OFF, now)
            "sleep" -> down(v, St.SLEEP, Turn.SLEEP, now)
            "restart" -> if (now - v.since <= 900) down(v, St.RESTARTING, null, now) else down(v, St.SILENT, Turn.SILENT, now)
            else -> down(v, St.SILENT, Turn.SILENT, now)
        }
    }
    /** 끄는 중이라고 말한 뒤의 꺼짐은 말한 때부터 센다. 처음 본 것 · 밖에 있다 온 것은 '바뀐 일'이 아님 */
    private fun down(v: Seen, st: St, turn: Turn?, now: Long): Pair<Seen, Turn?> {
        if (v.st == st) return v to null
        val quiet = v.st == St.NEW || v.st == St.CERT || v.st == St.AWAY
        val since = if (v.st == St.STOPPING && st == St.OFF) v.since else now
        return v.copy(st = st, since = since) to if (quiet) null else turn
    }
}
