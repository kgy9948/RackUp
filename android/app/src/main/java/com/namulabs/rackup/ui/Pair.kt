// PC 연결하기: QR 또는 주소 → 지문 확인 → PIN. PIN 은 지문이 맞는 통로로만 보냄
package com.namulabs.rackup.ui

import android.Manifest
import android.content.pm.PackageManager
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.camera.core.CameraSelector
import androidx.camera.core.ImageAnalysis
import androidx.camera.core.Preview
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.lifecycle.LifecycleOwner
import androidx.lifecycle.compose.LocalLifecycleOwner
import com.google.zxing.*
import com.google.zxing.common.HybridBinarizer
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*
import org.json.JSONObject
import java.util.concurrent.ExecutorService
import java.util.concurrent.Executors

/** 찾은 PC: 이름 · 주소들 · 지문. sure = QR 에 적힌 지문과 맞음을 이미 확인함 */
private class Found(val name: String, val addrs: List<String>, val fp: String, val sure: Boolean, val pin: String, val ask: Boolean, val win: Boolean)

@Composable
fun PairScreen(start: PairStart) {
    val sc = rememberCoroutineScope(); val old = remember { Hub.get(start.again) }; val ctx = LocalContext.current
    var scan by remember { mutableStateOf(false) }; var addr by remember { mutableStateOf(old?.addrs?.firstOrNull() ?: "") }; var found by remember { mutableStateOf<Found?>(null) }; var bad by remember { mutableStateOf<String?>(null) }; var busy by remember { mutableStateOf(false) }
    val close = { Ui.pair = null }; BackHandler { if (found != null) found = null else close() }
    fun look(f: suspend () -> Found) { if (busy) return; busy = true; bad = null; sc.launch { try { found = withContext(Dispatchers.IO) { f() } } catch (e: CancellationException) { throw e } catch (e: Throwable) { Log.add("pair: ${(e as? RackFail)?.code}"); bad = Ui.why(e) }; busy = false } }
    fun link(s: String) { val k = PairLink.parse(s); if (k == null) { bad = t("RackUp 의 연결 QR 이 아닙니다.", "This is not a RackUp pairing QR."); return }; look { fromLink(k) } }
    LaunchedEffect(start) { if (start.link.isNotEmpty()) link(start.link) }
    val f = found
    if (f != null) { PairFound(f, old, { found = null }, close); return }
    NowPage(if (old != null) t("${old.name} 다시 연결", "Pair ${old.name} again") else t("PC 연결하기", "Connect a PC"), onBack = close) {
        bad?.let { NowBox { Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) { androidx.compose.material3.Icon(Icons.Outlined.ErrorOutline, null, tint = LocalLook.current.danger); Body(it) } } }
        if (busy) NowBox { Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) { NowDots(); Body(t("PC 를 찾는 중입니다", "Looking for the PC")) } }
        NowSection(t("QR 로 연결 (권장)", "Connect with a QR (recommended)")) {
            Body(t("PC 의 RackUp 에서 '기기와 접속' › 'PIN 만들기'를 누르면 QR 이 나옵니다. 주소와 인증서 지문이 함께 들어 있어 가장 안전합니다.", "In RackUp on the PC, choose “Devices and sessions” › “Make a PIN” to see a QR. It carries the address and the certificate fingerprint, which makes it the safest way."))
            NowBtn(t("QR 비추기", "Scan the QR"), kind = Kind.FILL, icon = Icons.Outlined.QrCodeScanner, enabled = !busy) { scan = true }
        }
        NowSection(t("주소로 연결", "Connect with an address")) {
            Body(t("PC 의 '연결' 화면에 있는 주소를 넣으세요. 먼저 PC 에서 원격 접속을 켜야 합니다.", "Enter the address shown on the PC's Connection page. Remote access must be on there first."))
            val go = { val a = Addr.parse(addr); if (a == null) bad = t("주소가 맞지 않습니다. 192.168.0.10:47600 처럼 넣으세요.", "That is not a valid address. Enter it like 192.168.0.10:47600.") else look { val (o, fp) = Rack.hello(a); Found(clean(o.str("name"), 40), listOf(a), fp, false, "", o.yes("ask"), o.optBoolean("win", true)) } }
            NowField(addr, { addr = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text(t("주소", "Address")) }, placeholder = { Text("192.168.0.10:47600") }, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, imeAction = ImeAction.Go, autoCorrectEnabled = false), keyboardActions = KeyboardActions { go() })
            NowBtn(t("찾기", "Find"), enabled = !busy && addr.isNotBlank(), onClick = go)
        }
        Sub(t("휴대폰이 PC 와 같은 Wi-Fi 에 있거나 Tailscale 같은 VPN 으로 이어져 있어야 합니다. PC 의 '연결 코드'(P2P)는 휴대폰 앱에서 아직 쓸 수 없습니다.", "The phone must be on the same Wi-Fi as the PC or joined through a VPN such as Tailscale. The PC's connection codes (P2P) do not work in the phone app yet."))
    }
    if (scan) QrDialog({ scan = false }) { scan = false; link(it) }
}
private suspend fun fromLink(k: PairLink): Found = coroutineScope {
    if (k.hosts.isEmpty()) throw RackFail("net", if (k.code.isNotEmpty()) t("이 QR 에는 연결 코드만 있습니다. 휴대폰 앱은 주소로만 연결합니다. PC 에서 원격 접속을 켠 뒤 QR 을 다시 만드세요.", "This QR only has a connection code. The phone app connects by address. Turn on remote access on the PC and make the QR again.") else t("이 QR 에 주소가 없습니다. PC 에서 원격 접속을 켠 뒤 QR 을 다시 만드세요.", "This QR has no address. Turn on remote access on the PC and make the QR again."))
    val r = k.hosts.map { a -> async(Dispatchers.IO) { a to runCatching { Rack.known(a, k.fp) } } }.awaitAll(); val ok = r.filter { it.second.isSuccess }
    if (ok.isEmpty()) { val e = r.map { Rack.map(it.second.exceptionOrNull()!!) }; throw e.firstOrNull { it.code == "cert" }?.let { RackFail("cert", t("그 주소의 PC 가 QR 에 적힌 PC 와 다릅니다 (인증서 지문이 다름). 연결하지 않았습니다. QR 을 다시 만들어 보고, 그래도 같으면 네트워크를 의심하세요.", "The PC at that address is not the one in the QR (different certificate fingerprint). Not connected. Make a new QR, and if it happens again, do not trust this network.")) } ?: e.first() }
    val o = ok.first().second.getOrThrow(); Found(clean(o.str("name"), 40).ifEmpty { k.name }, (ok.map { it.first } + k.hosts).distinct(), k.fp, true, k.pin, o.yes("ask"), o.optBoolean("win", true))
}

@Composable
private fun PairFound(f: Found, old: Pc?, back: () -> Unit, close: () -> Unit) {
    val sc = rememberCoroutineScope(); val ctx = LocalContext.current; val l = LocalLook.current; val a = f.addrs.first()
    var pin by remember { mutableStateOf(f.pin) }; var bad by remember { mutableStateOf<String?>(null) }; var busy by remember { mutableStateOf(false) }; var checked by remember { mutableStateOf(f.sure) }; var req by remember { mutableStateOf<JSONObject?>(null) }; var state by remember { mutableStateOf("") }
    val me = remember { (Settings.Global.getString(ctx.contentResolver, "device_name") ?: "").ifBlank { Build.MODEL }.take(40) }
    val same = Hub.pcs.firstOrNull { it.fp == f.fp }; val target = old ?: same; val changed = target != null && target.fp != f.fp
    BackHandler(onBack = back)
    fun work(b: suspend () -> Unit) { if (busy) return; busy = true; bad = null; sc.launch { try { withContext(Dispatchers.IO) { b() } } catch (e: CancellationException) { throw e } catch (e: Throwable) { Log.add("pair: ${(e as? RackFail)?.code}"); bad = Ui.why(e) }; busy = false } }
    fun enter() = work {
        val o = Rack.post(a, f.fp, "/api/auth/pin", obj("pin" to pin, "name" to me).also { q -> req?.let { q.put("id", it.str("id")).put("secret", it.str("secret")) } })
        withContext(Dispatchers.Main) {
            val p = Pc(target?.id ?: java.util.UUID.randomUUID().toString()); p.name = target?.name ?: clean(o.str("name"), 40).ifEmpty { f.name }.ifEmpty { Addr.host(a) }; p.addrs = (f.addrs + (if (changed) emptyList() else target?.addrs ?: emptyList())).distinct().take(6); p.addr = a; p.fp = f.fp; p.macs = if (changed) emptyList() else target?.macs ?: emptyList(); p.tell = target?.tell ?: true; p.win = f.win
            p.device = o.str("device"); p.ses = o.str("session"); Hub.apply(p, o); p.seen = Seen(St.ON, Hub.now, o.long("boot"), null, Hub.now); if (target != null) Hub.remove(target, false); Hub.add(p); Prefs.linked(Ui.pair?.link ?: ""); close(); Ui.open(p)
            if (p.device.isEmpty()) Ui.say = t("한 번만 쓰는 PIN 이라 접속이 끝나면 다시 짝지어야 합니다. 계속 쓰려면 PC 에서 PIN 을 만들 때 '이 기기는 계속 묻지 않음'을 고르세요.", "That PIN was for one session, so you will have to pair again when it ends. To stay connected, choose “Never ask this device again” when you make the PIN on the PC.")
        }
    }
    // 연결 요청: PC 에서 허용할 때까지 1.5초마다 물음
    LaunchedEffect(req) { val r = req ?: return@LaunchedEffect; while (true) { delay(1500); val s = runCatching { withContext(Dispatchers.IO) { Rack.post(a, f.fp, "/api/auth/state", obj("id" to r.str("id"), "secret" to r.str("secret"))).str("state") } }.getOrNull() ?: continue; state = s; if (s != "wait") { if (s == "gone") { req = null; bad = t("PC 에서 거절했거나 시간이 지났습니다.", "The PC said no, or the time ran out.") }; break } } }
    NowPage(f.name.ifEmpty { t("찾은 PC", "Found a PC") }, a, back) {
        bad?.let { NowBox { Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) { androidx.compose.material3.Icon(Icons.Outlined.ErrorOutline, null, tint = l.danger); Body(it) } } }
        if (changed) NowBox { Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) { androidx.compose.material3.Icon(Icons.Outlined.GppMaybe, null, tint = l.danger); Column(verticalArrangement = Arrangement.spacedBy(4.dp)) { Body(t("전에 연결했던 PC 와 인증서가 다릅니다", "The certificate is not the one from before"), bold = true); Body(t("PC 에서 RackUp 을 새로 설치했거나 인증서를 새로 만들었다면 정상입니다. 그런 적이 없다면 누군가 중간에 끼어든 것일 수 있으니 연결하지 마세요.", "That is normal if you reinstalled RackUp or made a new certificate on the PC. If you did neither, someone may be in between: do not connect.")) } } }
        NowSection(t("인증서 지문", "Certificate fingerprint")) {
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) { if (f.sure) { androidx.compose.material3.Icon(Icons.Outlined.VerifiedUser, null, tint = l.good); Body(t("QR 에 적힌 PC 가 맞습니다.", "This is the PC from the QR."), bold = true) } else Body(t("PC 의 '연결' 화면에 있는 지문과 같은지 비교하세요.", "Compare it with the fingerprint on the PC's Connection page.")) }
            Column(Modifier.clip(l.btn).background(l.surface2).padding(12.dp)) { Fp.pretty(f.fp).chunked(24).forEach { Text(it.trimEnd(':'), color = l.text, fontFamily = FontFamily.Monospace, fontSize = 14.sp, lineHeight = 21.sp) } }
            if (!f.sure) NowToggle(t("PC 의 지문과 같습니다", "It matches the PC"), t("다르면 다른 기기가 PC 인 척하는 것일 수 있습니다", "If it differs, another device may be posing as your PC"), checked) { checked = it }
        }
        if (checked) NowSection(if (state == "pin") t("허용됐습니다. PC 에 나온 PIN 을 넣으세요", "Allowed. Enter the PIN shown on the PC") else "PIN") {
            val r = req
            if (r != null && state != "pin") { Body(t("PC 화면에서 이 요청을 허용해 주세요. 확인 번호가 같은지 보세요.", "Allow this request on the PC. Check that the number is the same.")); Text(r.str("match"), color = l.text, fontSize = 40.sp, fontWeight = FontWeight.Bold); Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) { NowDots(); Sub(t("기다리는 중", "Waiting")) } }
            else {
                if (r == null && f.pin.isEmpty()) Body(t("PC 에서 만든 6자리 PIN 을 넣으세요. PIN 이 없으면 연결을 요청할 수 있습니다.", "Enter the 6-digit PIN made on the PC. Without one you can send a request."))
                NowField(pin, { pin = it.filter { c -> c in '0'..'9' }.take(6) }, Modifier.fillMaxWidth(), singleLine = true, label = { Text("PIN") }, textStyle = androidx.compose.ui.text.TextStyle(fontSize = 24.sp, letterSpacing = 6.sp, fontWeight = FontWeight.SemiBold), keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword, imeAction = ImeAction.Done), keyboardActions = KeyboardActions { if (pin.length == 6) enter() })
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    NowBtn(if (busy) t("연결하는 중", "Connecting") else t("연결", "Connect"), kind = Kind.FILL, enabled = !busy && pin.length == 6) { enter() }
                    if (r == null && f.ask && f.pin.isEmpty()) NowBtn(t("PIN 없이 요청하기", "Ask without a PIN"), enabled = !busy) { work { val o = Rack.post(a, f.fp, "/api/auth/ask", obj("name" to me)); withContext(Dispatchers.Main) { state = "wait"; req = o } } }
                }
            }
            Sub(t("이 휴대폰은 PC 의 기기 목록에 '$me'(으)로 나옵니다. 무엇까지 할 수 있는지는 PC 에서 정합니다.", "This phone appears as “$me” in the PC's device list. What it may do is decided on the PC."))
        }
    }
}

/** 카메라로 rackup://pair QR 읽기. 사진은 저장하지 않음 */
@Composable
private fun QrDialog(close: () -> Unit, found: (String) -> Unit) {
    val ctx = LocalContext.current; val own = LocalLifecycleOwner.current; var ok by remember { mutableStateOf(ctx.checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) }; var asked by remember { mutableStateOf(false) }; var bad by remember { mutableStateOf(false) }
    val ask = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok = it; asked = true }; LaunchedEffect(Unit) { if (!ok) ask.launch(Manifest.permission.CAMERA) }
    Dialog(close) {
        val l = LocalLook.current
        Column(Modifier.widthIn(max = 460.dp).clip(l.card).background(l.surface).padding(18.dp), Arrangement.spacedBy(12.dp)) {
            Text(t("PC 의 QR 을 비추세요", "Point at the PC's QR"), color = l.text, fontSize = 20.sp, fontWeight = FontWeight.Bold)
            if (ok) {
                val ex = remember { Executors.newSingleThreadExecutor() }; val prov = remember { arrayOfNulls<ProcessCameraProvider>(1) }; DisposableEffect(Unit) { onDispose { prov[0]?.unbindAll(); ex.shutdown() } }
                AndroidView({ c -> PreviewView(c).also { v -> v.implementationMode = PreviewView.ImplementationMode.COMPATIBLE; camera(v, own, ex, { prov[0] = it }, found, { bad = true }) { Ui.say = t("카메라를 열지 못했습니다. 주소로 연결해 주세요.", "Could not open the camera. Connect with the address instead."); close() } } }, Modifier.fillMaxWidth().aspectRatio(1f).clip(l.btn))
                Sub(if (bad) t("RackUp 의 연결 QR 이 아닙니다.", "That is not a RackUp pairing QR.") else t("PC 의 '기기와 접속'에서 PIN 을 만들면 나옵니다.", "It appears when you make a PIN under “Devices and sessions” on the PC."))
            } else if (asked) Body(t("카메라가 허용되지 않았습니다. 주소로 연결하거나 Android 설정에서 카메라를 허용해 주세요.", "The camera is not allowed. Connect with the address, or allow the camera in Android settings."))
            NowBtn(t("닫기", "Close"), Modifier.align(Alignment.End), Kind.QUIET, onClick = close)
        }
    }
}
private fun camera(v: PreviewView, own: LifecycleOwner, ex: ExecutorService, keep: (ProcessCameraProvider) -> Unit, found: (String) -> Unit, bad: () -> Unit, fail: () -> Unit) {
    val f = ProcessCameraProvider.getInstance(v.context)
    f.addListener({ runCatching {
        val p = f.get(); keep(p); val pv = Preview.Builder().build().also { it.surfaceProvider = v.surfaceProvider }; val rd = MultiFormatReader().apply { setHints(mapOf(DecodeHintType.POSSIBLE_FORMATS to listOf(BarcodeFormat.QR_CODE), DecodeHintType.TRY_HARDER to true)) }; var done = false
        @Suppress("DEPRECATION") val an = ImageAnalysis.Builder().setTargetResolution(android.util.Size(1280, 720)).build()
        an.setAnalyzer(ex) { im -> im.use { if (!done) {
            val pl = it.planes[0]; val b = ByteArray(pl.buffer.remaining()); pl.buffer.get(b); val s = runCatching { rd.decodeWithState(BinaryBitmap(HybridBinarizer(PlanarYUVLuminanceSource(b, pl.rowStride, b.size / pl.rowStride, 0, 0, it.width, minOf(it.height, b.size / pl.rowStride), false)))).text }.getOrNull(); rd.reset()
            if (s != null) { if (PairLink.isOurs(s)) { done = true; v.post { found(s) } } else v.post(bad) }
        } } }
        p.unbindAll(); p.bindToLifecycle(own, if (p.hasCamera(CameraSelector.DEFAULT_BACK_CAMERA)) CameraSelector.DEFAULT_BACK_CAMERA else CameraSelector.DEFAULT_FRONT_CAMERA, pv, an)
    }.onFailure { Log.add("camera: ${it.message}"); fail() } }, v.context.mainExecutor)
}
