// 사람이 읽는 수와 때
package com.namulabs.rackup

import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale

object Fmt {
    fun size(b: Long): String { if (b < 1024) return "$b B"; var v = b.toDouble(); var i = -1; while (v >= 999.5 && i < 4) { v /= 1024; i++ }; return (if (v < 9.95) "%.1f" else "%.0f").format(Locale.ROOT, v).removeSuffix(".0") + " " + "KMGTP"[i] + "B" }
    fun rate(b: Long) = size(b) + "/s"
    fun pct(v: Double) = "${Math.round(v)}%"
    fun dur(s: Long): String { val d = s / 86400; val h = s % 86400 / 3600; val m = s % 3600 / 60
        return when { s < 60 -> t("${s.coerceAtLeast(0)}초", "${s.coerceAtLeast(0)} s"); d > 0 -> t("${d}일" + if (h > 0) " ${h}시간" else "", "$d d" + if (h > 0) " $h h" else ""); h > 0 -> t("${h}시간" + if (m > 0) " ${m}분" else "", "$h h" + if (m > 0) " $m min" else ""); else -> t("${m}분", "$m min") } }
    private fun f(p: String, s: Long) = SimpleDateFormat(p, if (Lang.ko) Locale.KOREAN else Locale.ENGLISH).format(Date(s * 1000))
    fun clock(s: Long) = f("HH:mm", s)
    private fun day0(add: Int = 0) = Calendar.getInstance().apply { set(Calendar.HOUR_OF_DAY, 0); set(Calendar.MINUTE, 0); set(Calendar.SECOND, 0); set(Calendar.MILLISECOND, 0); add(Calendar.DATE, add) }.timeInMillis / 1000
    fun day(s: Long) = when { s >= day0() && s < day0(1) -> t("오늘", "Today"); s >= day0(-1) && s < day0() -> t("어제", "Yesterday"); else -> f(t("M월 d일 (E)", "EEE, MMM d"), s) }
    fun at(s: Long) = if (s <= 0) "-" else if (s >= day0() && s < day0(1)) clock(s) else day(s) + " " + clock(s)
    fun date(s: Long) = f(t("yyyy년 M월 d일", "MMM d, yyyy"), s)
}
