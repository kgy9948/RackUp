// 그래프: 한 줄기 선 + 옅은 면, 손가락을 대면 그때의 값. 색은 테마의 앱 색 하나 (뜻이 있는 색은 상태에만)
package com.namulabs.rackup.ui

import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.horizontalDrag
import androidx.compose.foundation.layout.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.clipRect
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.semantics.*
import androidx.compose.ui.unit.dp
import com.namulabs.rackup.*
import com.namulabs.theme.LocalLook

/** 카드 속 작은 선 (0~100) */
@Composable
fun Spark(v: List<Float>, m: Modifier = Modifier) {
    val l = LocalLook.current; val pts = v.toList()
    Canvas(m.fillMaxWidth().height(34.dp).clearAndSetSemantics { }) {
        drawLine(l.line, Offset(0f, size.height), Offset(size.width, size.height), 1.dp.toPx()); if (pts.size < 2) return@Canvas; val n = 90; val step = size.width / (n - 1); val x0 = size.width - step * (pts.size - 1); fun y(f: Float) = size.height - 1 - (f.coerceIn(0f, 100f) / 100f) * (size.height - 3.dp.toPx())
        val p = Path(); pts.forEachIndexed { i, f -> if (i == 0) p.moveTo(x0, y(f)) else p.lineTo(x0 + i * step, y(f)) }
        val a = Path().apply { addPath(p); lineTo(size.width, size.height); lineTo(x0, size.height); close() }; drawPath(a, l.accent.copy(alpha = .13f)); drawPath(p, l.accent, style = Stroke(2.dp.toPx(), join = StrokeJoin.Round, cap = StrokeCap.Round))
    }
}
/** 지난 시간 그래프 (0~100 %). 빈 구간은 이어 그리지 않음 */
@Composable
fun History(name: String, t0: Long, step: Long, v: List<Double?>) {
    val l = LocalLook.current; var at by remember(v) { mutableStateOf<Int?>(null) }; val know = v.filterNotNull(); val cur = at?.let { i -> v.getOrNull(i) }
    Column(Modifier.fillMaxWidth(), Arrangement.spacedBy(4.dp)) {
        Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween) { Body(name, bold = true); Sub(if (at != null) Fmt.at(t0 + at!! * step) + " · " + (cur?.let { Fmt.pct(it) } ?: t("기록 없음", "no data")) else if (know.isEmpty()) t("기록 없음", "no data") else t("평균 ${Fmt.pct(know.average())} · 최고 ${Fmt.pct(know.max())}", "avg ${Fmt.pct(know.average())} · peak ${Fmt.pct(know.max())}")) }
        Canvas(Modifier.fillMaxWidth().height(110.dp).semantics { contentDescription = name + if (know.isEmpty()) "" else ", " + t("평균", "average") + " " + Fmt.pct(know.average()) }.pointerInput(v) {
            awaitEachGesture { val d = awaitFirstDown(); fun pick(x: Float) { at = (x / size.width * (v.size - 1)).toInt().coerceIn(0, (v.size - 1).coerceAtLeast(0)) }; pick(d.position.x); horizontalDrag(d.id) { pick(it.position.x); it.consume() }; at = null }
        }) {
            val h = size.height; for (q in listOf(0f, .5f, 1f)) drawLine(l.line, Offset(0f, h * q), Offset(size.width, h * q), 1.dp.toPx()); if (v.size < 2) return@Canvas; val sx = size.width / (v.size - 1); fun y(f: Double) = (h - 1 - (f.coerceIn(0.0, 100.0) / 100 * (h - 4))).toFloat()
            var i = 0; while (i < v.size) { if (v[i] == null) { i++; continue }; var j = i; val p = Path(); p.moveTo(i * sx, y(v[i]!!)); while (j + 1 < v.size && v[j + 1] != null) { j++; p.lineTo(j * sx, y(v[j]!!)) }; if (j == i) p.lineTo(i * sx + 2, y(v[i]!!))
                val a = Path().apply { addPath(p); lineTo(j * sx, h); lineTo(i * sx, h); close() }; drawPath(a, l.accent.copy(alpha = .13f)); drawPath(p, l.accent, style = Stroke(2.dp.toPx(), join = StrokeJoin.Round, cap = StrokeCap.Round)); i = j + 1 }
            at?.let { k -> drawLine(l.sub, Offset(k * sx, 0f), Offset(k * sx, h), 1.dp.toPx()); v.getOrNull(k)?.let { drawCircle(l.surface, 6.dp.toPx(), Offset(k * sx, y(it))); drawCircle(l.accent, 4.dp.toPx(), Offset(k * sx, y(it))) } }
        }
        Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween) { Sub(Fmt.at(t0)); Sub(Fmt.at(t0 + step * (v.size - 1).coerceAtLeast(0))) }
    }
}
/** 채워진 만큼의 막대. 80 · 90 % 를 넘으면 색이 바뀜 (값은 부르는 쪽이 글자로도 적음) */
@Composable
fun Meter(f: Float, m: Modifier = Modifier, status: Boolean = true) {
    val l = LocalLook.current; val c = if (status && f >= .9f) l.danger else if (status && f >= .8f) l.warn else l.accent
    Canvas(m.fillMaxWidth().height(8.dp).clearAndSetSemantics { }) { val r = CornerRadius(size.height / 2); drawRoundRect(l.surface2, cornerRadius = r); if (f > 0) drawRoundRect(c, size = Size((size.width * f.coerceIn(0f, 1f)).coerceAtLeast(size.height), size.height), cornerRadius = r) }
}
/** 하루 한 줄: 켜져 있던 때가 채워짐. seg = (시작, 끝, 상태 on·sleep·unknown) */
class Seg(val a: Long, val b: Long, val kind: String)
@Composable
fun DayBar(from: Long, segs: List<Seg>, lost: List<Long>, label: String, m: Modifier = Modifier) {
    val l = LocalLook.current; val end = from + 86400
    Canvas(m.height(18.dp).semantics { contentDescription = label }) {
        val r = CornerRadius(4.dp.toPx()); drawRoundRect(l.surface2, cornerRadius = r); fun x(s: Long) = ((s - from).toFloat() / 86400f).coerceIn(0f, 1f) * size.width
        clipRect { segs.filter { it.b > from && it.a < end }.forEach { s -> val a = x(s.a); val w = (x(s.b) - a).coerceAtLeast(1f); when (s.kind) { "on" -> drawRect(l.accent, Offset(a, 0f), Size(w, size.height)); "sleep" -> drawRect(l.accent.copy(alpha = .3f), Offset(a, size.height * .35f), Size(w, size.height * .3f)) } }
            lost.filter { it in from until end }.forEach { drawRect(l.danger, Offset((x(it) - 1.5.dp.toPx()).coerceAtLeast(0f), 0f), Size(3.dp.toPx(), size.height)) } }
    }
}
/** 켜짐 기록(오래된 것부터) → 켜져 있던 구간 */
fun segments(e: List<Pair<Long, String>>, now: Long): List<Seg> { val out = ArrayList<Seg>(); for (i in e.indices) { val (t0, k) = e[i]; val t1 = if (i + 1 < e.size) e[i + 1].first else now; if (k == "on" || k == "wake") out += Seg(t0, t1, "on") else if (k == "sleep") out += Seg(t0, t1, "sleep") }; return out }
