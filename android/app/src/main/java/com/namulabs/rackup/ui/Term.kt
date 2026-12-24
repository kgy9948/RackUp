// 터미널: PC 의 셸 화면을 그대로 그림. 한 줄씩 적어 보내고(한글 자판 때문에), 화살표 · Tab · Ctrl 은 단추로
package com.namulabs.rackup.ui

import android.graphics.Paint
import android.graphics.Typeface
import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.Send
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.graphics.drawscope.drawIntoCanvas
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.*
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*
import okhttp3.*
import okio.ByteString
import okio.ByteString.Companion.toByteString

private class Session(val p: Pc, val shell: String) {
    val vt = Vt(80, 24); var turn by mutableIntStateOf(0); var end by mutableStateOf<String?>(null); var proof by mutableStateOf(false); @Volatile var ws: WebSocket? = null; private var job: Job? = null
    init { vt.reply = { send(it) } }
    fun open() { end = null; proof = false; job = Hub.io.launch { try {
        // 터미널을 열기 전에 PC 가 암호를 물을 수 있음
        Hub.ask(p, "host.proof", obj("confirm" to true)); val s = Hub.use(p) { it }
        ws = Rack.ws(p.addr, p.fp, "/ws/term?shell=$shell&c=${vt.cols}&r=${vt.rows}", s, object : WebSocketListener() {
            override fun onMessage(webSocket: WebSocket, bytes: ByteString) { vt.feed(bytes.toByteArray()); turn++ }
            override fun onClosing(webSocket: WebSocket, code: Int, reason: String) { webSocket.close(1000, null); end = t("터미널이 끝났습니다.", "The terminal has ended.") }
            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) { end = when (response?.code) { 403 -> t("PC 가 터미널을 허락하지 않았습니다. PC 에서 터미널 기능과 이 휴대폰의 권한을 확인하세요.", "The PC did not allow a terminal. Check the terminal feature and this phone's permission on the PC."); else -> response?.let { Rack.fail(it).message?.takeIf { m -> !m.startsWith("HTTP") } } ?: if (response != null) t("터미널을 열지 못했습니다 (${response.code}).", "Could not open a terminal (${response.code}).") else t("연결이 끊겼습니다.", "The connection was lost.") } }
        })
    } catch (e: CancellationException) { throw e } catch (e: RackFail) { if (e.code == "need_proof") withContext(Dispatchers.Main) { proof = true; Ui.proof = Proof(p) { open() } } else end = Ui.why(e) } } }
    fun send(s: String) { ws?.send(s.toByteArray().toByteString()) }
    fun size(c: Int, r: Int) { if (c == vt.cols && r == vt.rows) return; vt.resize(c, r); turn++; ws?.send("{\"c\":$c,\"r\":$r}") }
    fun close() { ws?.close(1000, null); ws = null; job?.cancel() }
}

@Composable
fun TermPage(p: Pc, back: (() -> Unit)?) {
    var shell by remember { mutableStateOf(if (p.win) "powershell" else "") }; val s = remember(p, shell) { Session(p, shell) }; DisposableEffect(s) { s.open(); onDispose { s.close() } }
    val l = LocalLook.current; var size by remember { mutableFloatStateOf(12f) }; var line by remember { mutableStateOf("") }; var ctrl by remember { mutableStateOf(false) }; var up by remember { mutableIntStateOf(0) }; val den = LocalDensity.current
    val bgc = 0x14161B; val fgc = 0xDDE0E8
    NowPage(t("터미널", "Terminal"), p.name, back, { NowBtn("A−", kind = Kind.QUIET) { size = (size - 1).coerceAtLeast(8f) }; NowBtn("A+", kind = Kind.QUIET) { size = (size + 1).coerceAtMost(22f) } }, full = true) {
        if (p.win) Box(Modifier.padding(start = 16.dp, end = 16.dp, bottom = 8.dp)) { NowChips(listOf("powershell" to "PowerShell", "cmd" to t("명령 프롬프트", "Command Prompt")), shell) { shell = it } }
        val paint = remember(size, den) { Paint(Paint.ANTI_ALIAS_FLAG or Paint.SUBPIXEL_TEXT_FLAG).apply { typeface = Typeface.MONOSPACE; textSize = with(den) { size.sp.toPx() } } }; val cw = paint.measureText("M"); val fm = paint.fontMetrics; val ch = (fm.descent - fm.ascent) * 1.05f
        BoxWithConstraints(Modifier.weight(1f).fillMaxWidth().background(Color(0xFF000000.toInt() or bgc))) {
            val cols = ((constraints.maxWidth - cw) / cw).toInt().coerceAtLeast(10); val rows = (constraints.maxHeight / ch).toInt().coerceAtLeast(4); LaunchedEffect(s, cols, rows) { delay(120); s.size(cols, rows) }
            val turn = s.turn; LaunchedEffect(turn) { if (up > s.vt.back.size) up = s.vt.back.size }
            Canvas(Modifier.fillMaxSize().semantics { contentDescription = t("터미널 화면", "Terminal screen"); val _k = turn; text = androidx.compose.ui.text.AnnotatedString(synchronized(s.vt) { s.vt.screen.joinToString("\n") { it.text() }.trim() }) }.pointerInput(s) { var acc = 0f; detectVerticalDragGestures { c, d -> c.consume(); acc += d; val n = (acc / ch).toInt(); if (n != 0) { acc -= n * ch; up = (up + n).coerceIn(0, s.vt.back.size) } } }) {
                val _t = s.turn; drawIntoCanvas { cv -> val nc = cv.nativeCanvas; synchronized(s.vt) { val vt = s.vt; val all = vt.back.size; val u = up.coerceIn(0, all); val x0 = cw / 2; val sb = StringBuilder()
                    for (r in 0 until vt.rows) { val i = all - u + r; val ln = (if (i < all) vt.back[i] else vt.screen.getOrNull(i - all)) ?: continue; val y = r * ch; var a = 0; val n = ln.ch.size
                        while (a < n) { val f = ln.fg[a]; val b = ln.bg[a]; val g = ln.fl[a]; sb.clear(); var e = a; val wide = Vt.wide(ln.ch[a]); if (wide) { sb.appendCodePoint(ln.ch[a]); e = (a + 2).coerceAtMost(n) } else while (e < n && ln.fg[e] == f && ln.bg[e] == b && ln.fl[e] == g && !Vt.wide(ln.ch[e])) { if (ln.ch[e] != 0) sb.appendCodePoint(ln.ch[e]) else sb.append(' '); e++ }
                            var fc = if (f < 0) fgc else vt.rgb(if (g and Vt.BOLD != 0 && f < 8) f + 8 else f); var bc = if (b < 0) bgc else vt.rgb(b); if (g and Vt.INVERSE != 0) { val q = fc; fc = bc; bc = q }
                            if (bc != bgc) { paint.color = 0xFF000000.toInt() or bc; nc.drawRect(x0 + a * cw, y, x0 + e * cw, y + ch, paint) }
                            if (sb.isNotBlank()) { paint.color = (if (g and Vt.DIM != 0) 0x99000000.toInt() else 0xFF000000.toInt()) or fc; paint.isFakeBoldText = g and Vt.BOLD != 0; paint.isUnderlineText = g and Vt.UNDER != 0; nc.drawText(sb.toString(), x0 + a * cw, y - fm.ascent, paint); paint.isFakeBoldText = false; paint.isUnderlineText = false }; a = e } }
                    if (vt.cursor && u == 0) { paint.color = 0xAA3EAB40.toInt(); nc.drawRect(x0 + vt.x * cw, vt.y * ch, x0 + (vt.x + 1) * cw, (vt.y + 1) * ch, paint) } } }
            }
            s.end?.let { e -> NowBox(Modifier.align(Alignment.Center).padding(24.dp).widthIn(max = 420.dp)) { Body(e); NowBtn(t("다시 열기", "Open again"), kind = Kind.FILL) { s.close(); s.open() } } }
            if (s.proof && s.end == null && Ui.proof == null) NowBox(Modifier.align(Alignment.Center).padding(24.dp).widthIn(max = 420.dp)) { Body(t("암호를 확인해야 터미널을 열 수 있습니다.", "Confirm the password to open the terminal.")); NowBtn(t("암호 넣기", "Enter password"), kind = Kind.FILL) { s.open() } }
        }
        Row(Modifier.fillMaxWidth().background(l.surface).horizontalScroll(rememberScrollState()).padding(horizontal = 8.dp, vertical = 4.dp), Arrangement.spacedBy(6.dp)) {
            fun ar(c: Char) = if (s.vt.appKeys) "\u001bO$c" else "\u001b[$c"
            NowBtn("Ctrl+C") { up = 0; s.send("\u0003") }; NowBtn("Tab") { s.send(line + "\t"); line = "" }; NowBtn("↑") { s.send(ar('A')) }; NowBtn("↓") { s.send(ar('B')) }; NowBtn("←") { s.send(ar('D')) }; NowBtn("→") { s.send(ar('C')) }; NowBtn("Esc") { s.send("\u001b") }; NowBtn("⌫") { s.send("\u007f") }; NowBtn("Ctrl", kind = if (ctrl) Kind.FILL else Kind.LINE) { ctrl = !ctrl }
        }
        Row(Modifier.fillMaxWidth().background(l.surface).padding(8.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
            val go = { up = 0; s.send(line.replace("\n", "\r") + "\r"); line = "" }
            NowField(line, { v -> if (ctrl && v.length == line.length + 1) { val c = v.last().lowercaseChar(); if (c in 'a'..'z') s.send((c.code - 96).toChar().toString()); ctrl = false } else line = v }, Modifier.weight(1f), singleLine = true, textStyle = TextStyle(fontFamily = FontFamily.Monospace, fontSize = 15.sp), placeholder = { Text(if (ctrl) t("Ctrl 과 함께 누를 글자", "Letter to press with Ctrl") else t("명령 (비워 두면 Enter)", "Command (empty = Enter)")) }, keyboardOptions = KeyboardOptions(imeAction = ImeAction.Send, autoCorrectEnabled = false, capitalization = androidx.compose.ui.text.input.KeyboardCapitalization.None), keyboardActions = KeyboardActions { go() })
            IconBtn(Icons.AutoMirrored.Outlined.Send, t("보내기", "Send"), tint = l.accent) { go() }
        }
    }
}
