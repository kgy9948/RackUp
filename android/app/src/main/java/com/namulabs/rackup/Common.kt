// 여러 화면이 함께 쓰는 조각: 글 · 상태 점 · 읽는 중/오류 · 확인 창 · 암호 다시 묻기 · 일 시키기
package com.namulabs.rackup

import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*
import org.json.JSONObject

@Composable fun Sub(s: String, m: Modifier = Modifier, max: Int = Int.MAX_VALUE, color: Color = LocalLook.current.sub) = Text(s, m, color = color, fontSize = 13.sp, lineHeight = 18.sp, maxLines = max, overflow = TextOverflow.Ellipsis)
@Composable fun Body(s: String, m: Modifier = Modifier, bold: Boolean = false, max: Int = Int.MAX_VALUE, color: Color = LocalLook.current.text) = Text(s, m, color = color, fontSize = 15.sp, lineHeight = 21.sp, fontWeight = if (bold) FontWeight.SemiBold else null, maxLines = max, overflow = TextOverflow.Ellipsis)
@Composable fun Mono(s: String, m: Modifier = Modifier, max: Int = Int.MAX_VALUE) = Text(s, m, color = LocalLook.current.text, fontSize = 12.5.sp, lineHeight = 18.sp, fontFamily = FontFamily.Monospace, maxLines = max, overflow = TextOverflow.Ellipsis)
@Composable fun Dot(c: Color) = Box(Modifier.size(10.dp).background(c, CircleShape).clearAndSetSemantics { })
/** 이름 — 값 한 줄 */
@Composable fun KV(k: String, v: String) { if (v.isNotBlank()) Row(Modifier.fillMaxWidth().padding(vertical = 3.dp), Arrangement.spacedBy(12.dp)) { Sub(k, Modifier.width(104.dp)); androidx.compose.foundation.text.selection.SelectionContainer(Modifier.weight(1f)) { Text(v, color = LocalLook.current.text, fontSize = 14.sp, lineHeight = 19.sp) } } }
fun open(c: Context, url: String) { runCatching { c.startActivity(Intent(if (url.startsWith("mailto:")) Intent.ACTION_SENDTO else Intent.ACTION_VIEW, Uri.parse(url)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.onFailure { Ui.say = t("이 주소를 열 앱이 없습니다.", "No app can open this link.") + "\n" + url } }
@Composable fun IconBtn(i: ImageVector, name: String, on: Boolean = true, tint: Color = LocalLook.current.text, f: () -> Unit) = IconButton(f, enabled = on) { Icon(i, name, tint = if (on) tint else LocalLook.current.sub.copy(alpha = .5f)) }

@Composable fun stateColor(p: Pc) = LocalLook.current.let { if (p.lost && p.on) it.warn else when (p.seen.st) { St.ON -> it.good; St.CERT -> it.danger; St.OFF, St.SILENT, St.SLEEP, St.NEW -> it.ctl; else -> it.warn } }
fun stateText(p: Pc, long: Boolean = false): String { val s = p.seen; val n = Hub.now - s.since; val d = if (n < 60) t("방금", "a moment") else Fmt.dur(n)
    return when (s.st) {
        St.NEW -> t("확인 중", "Checking"); St.ON -> if (p.lost) t("켜짐 · 다시 짝지어야 함", "On · pair it again") else if (s.boot > 0) t("켜짐 · ${Fmt.dur(Hub.now - s.boot)}째", "On for ${Fmt.dur(Hub.now - s.boot)}") else t("켜짐", "On")
        St.STOPPING -> t("끄는 중", "Shutting down"); St.RESTARTING -> t("다시 시작하는 중", "Restarting"); St.SLEEP -> t("절전 · $d 전부터", "Asleep for $d"); St.OFF -> t("꺼짐 · $d 전부터", "Off for $d")
        St.SILENT -> if (long) t("대답 없음 · $d 전부터 (꺼졌거나 네트워크가 끊김)", "No answer for $d (off, or its network is down)") else t("대답 없음 · $d 전부터", "No answer for $d")
        St.APP -> if (long) t("PC 는 켜져 있고 RackUp 만 꺼져 있음", "The PC is on, RackUp is closed") else t("RackUp 이 꺼져 있음", "RackUp is closed")
        St.AWAY -> if (!Hub.online()) t("휴대폰이 인터넷에 연결되지 않음", "The phone is offline") else if (long) t("휴대폰이 이 PC 의 네트워크 밖에 있어 알 수 없음", "Unknown: the phone is not on this PC's network") else t("다른 네트워크라 알 수 없음", "Unknown from this network")
        St.CERT -> t("인증서가 바뀜 · 연결하지 않음", "Certificate changed · not connected")
    } }

/** 한 번 읽어 오는 값. 다시 읽기 · 오류. tick 이 바뀌면 보이던 것을 둔 채 다시 읽음 */
class Load<T> { var value by mutableStateOf<T?>(null); var error by mutableStateOf<String?>(null); var busy by mutableStateOf(false); var turn by mutableIntStateOf(0); fun again() { turn++ } }
@Composable
fun <T> rememberLoad(vararg keys: Any?, every: Long = 0, tick: Int = 0, f: suspend () -> T): Load<T> {
    val s = remember(*keys) { Load<T>() }
    LaunchedEffect(s, s.turn, tick) { var tried = false; while (true) { s.busy = true; try { s.value = f(); s.error = null; tried = false } catch (e: CancellationException) { throw e } catch (e: Throwable) { Log.add("load: ${(e as? RackFail)?.code ?: e.message}")
        // 와이파이와 데이터가 바뀌는 순간 끊긴 것: 읽기만 하는 일이라 한 번은 스스로 다시 (일 시키기는 다시 하지 않음)
        if (e is RackFail && e.code == "net" && !tried) { tried = true; delay(900); continue }; s.error = Ui.why(e) }; s.busy = false; if (every <= 0) break; delay(every) } }
    return s
}
@Composable
fun <T> Loaded(s: Load<T>, f: @Composable (T) -> Unit) {
    val v = s.value
    if (v == null && s.error != null) NowEmpty(s.error!!, t("다시 하기", "Try again")) { s.again() } else if (v == null) Box(Modifier.fillMaxWidth().padding(48.dp), Alignment.Center) { NowDots() } else f(v)
}

/** PC 에 일 시키기. 되돌리기 어려운 일은 sure 로: 한 번 묻고, PC 가 암호를 물으면 그것도 받아서 이어 함 */
object Act {
    var busy by mutableIntStateOf(0); private set
    fun run(p: Pc, op: String, args: JSONObject = JSONObject(), fail: ((Throwable) -> Unit)? = null, done: suspend (Any?) -> Unit = {}) {
        Hub.io.launch { withContext(Dispatchers.Main) { busy++ }
            try { val r = Hub.ask(p, op, args); withContext(Dispatchers.Main) { done(r) } } catch (e: CancellationException) { throw e } catch (e: Throwable) { withContext(Dispatchers.Main) { if (e is RackFail && e.code == "need_proof") Ui.proof = Proof(p) { run(p, op, args, fail, done) } else if (fail != null) fail(e) else Ui.fail(e) } } finally { withContext(NonCancellable + Dispatchers.Main) { busy-- } } }
    }
    fun sure(p: Pc, title: String, text: String, ok: String, op: String, args: JSONObject = JSONObject(), fail: ((Throwable) -> Unit)? = null, done: suspend (Any?) -> Unit = {}) { Ui.ask = Ask(title, text, ok, true) { run(p, op, args.put("confirm", true), fail, done) } }
}

@Composable
fun Asks() {
    val l = LocalLook.current
    Ui.ask?.let { a -> AlertDialog({ Ui.ask = null }, { NowBtn(a.ok, kind = if (a.danger) Kind.DANGER else Kind.FILL) { Ui.ask = null; a.run() } }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET) { Ui.ask = null } }, title = { Text(a.title, fontSize = 20.sp) }, text = { Text(a.text, Modifier.verticalScroll(rememberScrollState()), lineHeight = 21.sp) }, containerColor = l.surface) }
    Ui.proof?.let { ProofDialog(it) }
    Ui.say?.let { s -> AlertDialog({ Ui.say = null }, { NowBtn(t("확인", "OK"), kind = Kind.QUIET) { Ui.say = null } }, text = { Text(s, Modifier.verticalScroll(rememberScrollState()), lineHeight = 21.sp) }, containerColor = l.surface) }
}
/** 그 PC 의 관리 암호 (저장하지 않음 · 등록한 인증서의 통로로만 보냄) */
@Composable
private fun ProofDialog(q: Proof) {
    val l = LocalLook.current; var acc by remember(q) { mutableStateOf("") }; var pw by remember(q) { mutableStateOf("") }; var code by remember(q) { mutableStateOf("") }; var bad by remember(q) { mutableStateOf<String?>(null) }; var busy by remember(q) { mutableStateOf(false) }; val sc = rememberCoroutineScope()
    val go = { if (!busy) { busy = true; bad = null; sc.launch { try { withContext(Dispatchers.IO) { Hub.use(q.pc) { s -> Rack.post(q.pc.addr, q.pc.fp, "/api/auth/confirm", obj("account" to acc.trim(), "password" to pw, "code" to code), s) } }; Ui.proof = null; q.go() } catch (e: CancellationException) { throw e } catch (e: Throwable) { bad = Ui.why(e) }; busy = false } }; Unit }
    AlertDialog({ Ui.proof = null }, { NowBtn(t("확인", "Confirm"), kind = Kind.FILL, enabled = !busy && acc.isNotBlank() && pw.isNotEmpty(), onClick = go) }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET) { Ui.proof = null } }, title = { Text(t("${q.pc.name} 의 관리 암호", "Admin password of ${q.pc.name}"), fontSize = 20.sp) }, containerColor = l.surface, text = {
        Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(10.dp)) {
            Sub(t("이 PC 는 중요한 일을 하기 전에 RackUp 계정의 암호를 묻게 되어 있습니다. 휴대폰에 저장하지 않으며 5분 동안 다시 묻지 않습니다.", "This PC asks for a RackUp account password before important actions. It is not saved on the phone and is not asked again for 5 minutes."))
            NowField(acc, { acc = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("계정 이름", "Account name")) }, keyboardOptions = KeyboardOptions(imeAction = ImeAction.Next))
            NowField(pw, { pw = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("암호", "Password")) }, visualTransformation = PasswordVisualTransformation(), keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password, imeAction = ImeAction.Next))
            NowField(code, { code = it.filter { c -> c.isDigit() }.take(6) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("일회용 코드 (쓰는 경우만)", "One-time code (if used)")) }, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword, imeAction = ImeAction.Done), keyboardActions = KeyboardActions { go() })
            bad?.let { Text(it, color = l.danger, fontSize = 13.sp, lineHeight = 18.sp) }
        } })
}
@Composable
fun InputDialog(title: String, first: String, ok: String, hint: String = "", close: () -> Unit, done: (String) -> Unit) {
    var v by remember { mutableStateOf(first) }; val go = { close(); done(v.trim()) }
    AlertDialog(close, { NowBtn(ok, kind = Kind.FILL, enabled = v.isNotBlank(), onClick = go) }, dismissButton = { NowBtn(t("취소", "Cancel"), kind = Kind.QUIET, onClick = close) }, title = { Text(title, fontSize = 20.sp) }, text = { NowField(v, { v = it }, Modifier.fillMaxWidth(), singleLine = true, placeholder = { Text(hint) }, keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done), keyboardActions = KeyboardActions { if (v.isNotBlank()) go() }) }, containerColor = LocalLook.current.surface)
}
/** 아래에서 올라오는 자세히 창. tall = 나중에 읽어 온 내용으로 길어지는 창: 높이를 처음부터 정해 둠 (자라면 아래가 화면 밖으로 밀려 단추가 안 보임) */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun Sheet(title: String, close: () -> Unit, tall: Boolean = false, content: @Composable ColumnScope.() -> Unit) = ModalBottomSheet(close, sheetState = rememberModalBottomSheetState(true), containerColor = LocalLook.current.surface, contentColor = LocalLook.current.text) {
    Column((if (tall) Modifier.fillMaxWidth().fillMaxHeight(.86f) else Modifier.fillMaxWidth()).verticalScroll(rememberScrollState()).padding(start = 20.dp, end = 20.dp, bottom = 28.dp), Arrangement.spacedBy(8.dp)) { Text(title, fontSize = 20.sp, lineHeight = 26.sp, fontWeight = FontWeight.Bold); content() }
}
@Composable
fun Search(v: String, hint: String, set: (String) -> Unit) = NowField(v, set, Modifier.fillMaxWidth(), singleLine = true, placeholder = { Text(hint) }, leadingIcon = { Icon(Icons.Outlined.Search, null) }, trailingIcon = if (v.isEmpty()) null else ({ IconBtn(Icons.Outlined.Close, t("지우기", "Clear")) { set("") } }), keyboardOptions = KeyboardOptions(imeAction = ImeAction.Search))
/** 목록 한 줄 (48dp 이상) */
@Composable
fun Line(onClick: (() -> Unit)?, content: @Composable RowScope.() -> Unit) = Row(Modifier.fillMaxWidth().then(if (onClick != null) Modifier.clickable(onClick = onClick) else Modifier).heightIn(min = 56.dp).padding(horizontal = 16.dp, vertical = 8.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically, content)
