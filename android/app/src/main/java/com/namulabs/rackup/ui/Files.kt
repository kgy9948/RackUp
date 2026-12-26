// 파일: PC 에서 허용한 폴더만. 보기 · 받기 · 올리기 · 새 폴더 · 이름 바꾸기 · 옮기기 · 휴지통으로
package com.namulabs.rackup.ui

import android.net.Uri
import android.provider.OpenableColumns
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.InsertDriveFile
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*
import org.json.JSONObject

/** 고치던 글: 화면이 다시 만들어져도(어두운 모드로 바뀜 · 글자 크기) 남게 화면 밖에 둠 */
private object Draft { var pc = ""; var x by mutableStateOf<JSONObject?>(null); var v by mutableStateOf(""); fun open(p: Pc, o: JSONObject) { pc = p.id; v = o.str("text"); x = o } }
/** 주고받는 일 하나 (앱이 떠 있는 동안만 이어짐) */
private object Xfer { var name by mutableStateOf(""); var part by mutableStateOf<Float?>(null); var on by mutableStateOf(false); var note by mutableStateOf<String?>(null); var job: Job? = null
    fun run(title: String, f: suspend CoroutineScope.() -> String) { if (on) { Ui.say = t("하던 전송이 끝난 뒤에 하세요.", "Wait for the current transfer to finish."); return }; on = true; name = title; part = null; note = null
        job = Hub.io.launch { val r = try { f() } catch (e: CancellationException) { t("그만두었습니다.", "Cancelled.") } catch (e: Throwable) { Log.add("xfer: ${e.message}"); Ui.why(if (e is RackFail) e else Rack.map(e)) }; withContext(NonCancellable + Dispatchers.Main) { on = false; note = r } } } }

/** 열어 둔 폴더. 테마나 글자 크기가 바뀌면 화면이 새로 만들어지므로 화면 밖에 두고, 쪽을 떠나면 잊음 */
private object At { val path = HashMap<String, androidx.compose.runtime.MutableState<String>>(); private val nm = HashMap<String, androidx.compose.runtime.snapshots.SnapshotStateMap<String, String>>(); fun names(p: Pc) = nm.getOrPut(p.id) { mutableStateMapOf() }; fun of(p: Pc) = path.getOrPut(p.id) { mutableStateOf("/") } }

@Composable
fun Files(p: Pc, back: (() -> Unit)?) {
    val ctx = androidx.compose.ui.platform.LocalContext.current; var path by At.of(p); androidx.compose.runtime.DisposableEffect(p.id) { onDispose { if ((ctx as? android.app.Activity)?.isChangingConfigurations != true) At.path.remove(p.id) } }; val s = rememberLoad(p, path) { Hub.askObj(p, "file.list", obj("path" to path)) }; val l = LocalLook.current; var pick by remember { mutableStateOf<JSONObject?>(null) }; var mk by remember { mutableStateOf(false) }; var ren by remember { mutableStateOf<JSONObject?>(null) }; var clip by remember { mutableStateOf<Pair<JSONObject, Boolean>?>(null) }
    val o = s.value; val write = o?.yes("write") == true && p.operate && path != "/"; val names = At.names(p); val upTo = { val q = path.trimEnd('/').substringBeforeLast('/', ""); path = q.ifEmpty { "/" } }
    BackHandler(path != "/") { upTo() }
    var saving by remember { mutableStateOf<JSONObject?>(null) }
    val save = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/octet-stream")) { u -> val f = saving; saving = null; if (u != null && f != null) Xfer.run(f.str("name")) { val out = ctx.contentResolver.openOutputStream(u, "w") ?: throw RackFail("io", t("저장할 곳을 열지 못했습니다.", "Could not open the destination.")); try { out.use { w -> Hub.use(p) { ses -> Rack.down(p.addr, p.fp, ses, f.str("path")) { i, n -> copy(i, w, n) } } }; t("${f.str("name")} 을(를) 받았습니다.", "Saved ${f.str("name")}.") } catch (e: Throwable) { runCatching { android.provider.DocumentsContract.deleteDocument(ctx.contentResolver, u) }; throw e } } }
    val load = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { us -> val dir = path; if (us.isNotEmpty()) Xfer.run(t("올리기", "Upload")) { us.forEach { u -> send(ctx, p, dir, u) }; withContext(Dispatchers.Main) { if (path == dir) s.again() }; t("${us.size}개를 올렸습니다.", "Uploaded ${us.size}.") } }
    fun trail() = if (path == "/") t("PC 에서 허용한 폴더", "Folders allowed on the PC") else path.trim('/').split('/').let { q -> (listOf(names[q[0]] ?: q[0]) + q.drop(1)).joinToString(" › ") }
    // 창(Dialog)이 아니라 이 자리에: 창은 키보드만큼 줄지 않아 쓰고 있는 줄이 키보드 밑에 숨었음
    Draft.x?.takeIf { Draft.pc == p.id }?.let { x -> TextSheet(p, x, { Draft.x = null }) { s.again() }; return }
    NowPage(t("파일", "Files"), trail(), if (path != "/") upTo else back, { if (write) { IconBtn(Icons.Outlined.CreateNewFolder, t("새 폴더", "New folder")) { mk = true }; IconBtn(Icons.Outlined.Upload, t("올리기", "Upload")) { load.launch(arrayOf("*/*")) } }; IconBtn(Icons.Outlined.Refresh, t("새로 고침", "Refresh"), !s.busy) { s.again() } }, full = true) {
        if (Xfer.on || Xfer.note != null) Box(Modifier.nowColumn().padding(horizontal = 16.dp, vertical = 4.dp)) { NowBox(pad = 12.dp) { Row(verticalAlignment = Alignment.CenterVertically) { Column(Modifier.weight(1f), Arrangement.spacedBy(6.dp)) { Body(Xfer.note ?: Xfer.name, max = 3); if (Xfer.on) NowProgress(Xfer.part) }; IconBtn(Icons.Outlined.Close, if (Xfer.on) t("그만두기", "Cancel") else t("닫기", "Close")) { if (Xfer.on) Xfer.job?.cancel() else Xfer.note = null } } } }
        clip?.let { (f, mv) -> Box(Modifier.nowColumn().padding(horizontal = 16.dp, vertical = 4.dp)) { NowBox(pad = 12.dp) { Body(if (mv) t("${f.str("name")} 옮기기: 넣을 폴더를 여세요", "Move ${f.str("name")}: open the target folder") else t("${f.str("name")} 복사: 넣을 폴더를 여세요", "Copy ${f.str("name")}: open the target folder")); Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { NowBtn(t("여기에 넣기", "Put it here"), kind = Kind.FILL, enabled = write) { Act.run(p, "file.paste", obj("from" to listOf(f.str("path")), "to" to path, "move" to mv)) { clip = null; s.again() } }; NowBtn(t("취소", "Cancel"), kind = Kind.QUIET) { clip = null } } } } }
        Loaded(s) { v -> val items = v.objs("items"); if (path == "/") LaunchedEffect(v) { items.forEach { names[it.str("path").trim('/')] = it.str("name") } }
            if (items.isEmpty()) NowEmpty(if (path == "/") t("PC 에서 허용한 폴더가 없습니다. PC 의 설정에서 폴더를 더하세요.", "No folder is allowed. Add one in the settings on the PC.") else t("빈 폴더입니다.", "This folder is empty.")) else LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = 24.dp)) {
                items(items, key = { it.str("path") }) { f -> val dir = f.yes("dir"); Column(Modifier.nowColumn()) { Line({ if (dir) path = f.str("path") else pick = f }) { Icon(if (dir) Icons.Outlined.Folder else Icons.AutoMirrored.Outlined.InsertDriveFile, null, tint = if (dir) l.accent else l.sub); Column(Modifier.weight(1f)) { Body(f.str("name"), max = 2); Sub(if (path == "/") f.str("hint") + if (!f.yes("write")) t(" · 읽기만", " · read only") else "" else (if (dir) "" else Fmt.size(f.long("size")) + " · ") + Fmt.at(f.long("time")), max = 1) }; if (path != "/") IconBtn(Icons.Outlined.MoreVert, t("${f.str("name")} 더 보기", "More for ${f.str("name")}"), tint = l.sub) { pick = f } }; HorizontalDivider(Modifier.padding(horizontal = 16.dp), color = l.line) } }
                if (v.int("more") > 0) item { Sub(t("${v.int("more")}개는 너무 많아 보이지 않습니다.", "${v.int("more")} more are not shown."), Modifier.padding(16.dp)) } } }
    }
    pick?.let { f -> Sheet(f.str("name"), { pick = null }) { if (!f.yes("dir")) Sub(Fmt.size(f.long("size")) + " · " + Fmt.date(f.long("time")) + " " + Fmt.clock(f.long("time")))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            if (!f.yes("dir")) { NowBtn(t("휴대폰에 저장", "Save to phone"), kind = Kind.FILL, icon = Icons.Outlined.Download) { pick = null; saving = f; save.launch(f.str("name")) }; if (f.long("size") <= 1 shl 20) NowBtn(t("글로 보기", "View as text")) { pick = null; Act.run(p, "file.text", obj("path" to f.str("path"))) { r -> Draft.open(p, (r as JSONObject).put("path", f.str("path")).put("name", f.str("name"))) } } }
            if (write) { NowBtn(t("이름 바꾸기", "Rename")) { pick = null; ren = f }; NowBtn(t("복사", "Copy")) { pick = null; clip = f to false }; NowBtn(t("옮기기", "Move")) { pick = null; clip = f to true }; NowBtn(t("휴지통으로", "Move to recycle bin"), kind = Kind.DANGER) { pick = null; Act.sure(p, t("${f.str("name")} 을(를) 휴지통으로 보낼까요?", "Move ${f.str("name")} to the recycle bin?"), t("PC 의 휴지통에서 되돌릴 수 있습니다.", "You can restore it from the PC's recycle bin."), t("휴지통으로", "Move"), "file.delete", obj("paths" to listOf(f.str("path"))), { e ->
                // 휴지통에 들어가지 않는 것(너무 크거나 휴지통이 없는 드라이브)은 PC 가 지우지 않고 알려 줌
                if (e is RackFail && e.code == "nobin") Act.sure(p, t("완전히 지울까요?", "Delete it for good?"), t("${f.str("name")} 은(는) 휴지통에 들어가지 않아 지우지 않았습니다. 완전히 지우면 되살릴 수 없습니다.", "${f.str("name")} does not fit in the recycle bin, so it was kept. Deleting it for good cannot be undone."), t("완전히 지우기", "Delete for good"), "file.delete", obj("paths" to listOf(f.str("path")), "forever" to true)) { s.again() } else Ui.fail(e) }) { s.again() } } }
        } } }
    if (mk) InputDialog(t("새 폴더", "New folder"), "", t("만들기", "Create"), t("이름", "Name"), { mk = false }) { n -> Act.run(p, "file.mkdir", obj("path" to path, "name" to n)) { s.again() } }
    ren?.let { f -> InputDialog(t("이름 바꾸기", "Rename"), f.str("name"), t("바꾸기", "Rename"), "", { ren = null }) { n -> Act.run(p, "file.rename", obj("path" to f.str("path"), "name" to n)) { s.again() } } }
}
@Composable
private fun TextSheet(p: Pc, x: JSONObject, close: () -> Unit, saved: () -> Unit) {
    val v = Draft.v; val can = x.yes("write") && p.operate; val dirty = v != x.str("text");
    fun save(utf8: Boolean) { Act.run(p, "file.save", obj("path" to x.str("path"), "text" to v, "time" to x.long("time"), "utf8" to utf8).apply { x.strOrNull("ver")?.let { put("ver", it) } }, { e -> if (e is RackFail && e.code == "enc") Ui.ask = Ask(t("UTF-8 로 바꿔 저장할까요?", "Save as UTF-8?"), (e.message ?: "") + " " + t("UTF-8 로 저장하면 모두 적을 수 있지만, 옛 프로그램에서는 글자가 깨져 보일 수 있습니다.", "UTF-8 can hold all of them, but old programs may show broken letters."), t("바꿔 저장", "Save as UTF-8"), false) { save(true) } else Ui.fail(e) }) { close(); saved() } }
    val quit = { if (dirty) Ui.ask = Ask(t("바꾼 내용을 버릴까요?", "Discard your changes?"), x.str("name"), t("버리기", "Discard"), true, close) else close() }
    BackHandler(onBack = quit)
    NowPage(x.str("name"), if (can) x.str("enc").takeIf { it.isNotEmpty() && it != "UTF-8" } else x.strOrNull("why") ?: t("읽기만 됩니다", "Read only"), quit, { if (can) NowBtn(t("저장", "Save"), kind = Kind.FILL, enabled = dirty) { save(false) } }, full = true) {
        OutlinedTextField(v, { Draft.v = it }, Modifier.fillMaxSize().padding(12.dp), readOnly = !can, textStyle = TextStyle(fontFamily = FontFamily.Monospace, fontSize = 13.sp, lineHeight = 19.sp)) }
}
private fun CoroutineScope.copy(i: java.io.InputStream, o: java.io.OutputStream, n: Long) { val b = ByteArray(1 shl 16); var d = 0L; while (true) { ensureActive(); val k = i.read(b); if (k < 0) break; o.write(b, 0, k); d += k; if (n > 0) Xfer.part = d.toFloat() / n }; if (n >= 0 && d != n) throw RackFail("net", t("다 받기 전에 끊겼습니다.", "The connection dropped before it finished.")) }
/** 4 MB 씩 나눠 올림 */
private suspend fun CoroutineScope.send(c: android.content.Context, p: Pc, dir: String, u: Uri) {
    var name = "file"; var len = -1L; c.contentResolver.query(u, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { q -> if (q.moveToFirst()) { name = q.getString(0) ?: name; if (!q.isNull(1)) len = q.getLong(1) } }; name = name.replace(Regex("[\\\\/:*?\"<>|\\p{Cntrl}]"), "_").trim().trimEnd('.').ifEmpty { "file" }; Xfer.name = name; Xfer.part = null
    (c.contentResolver.openInputStream(u) ?: throw RackFail("io", t("파일을 열지 못했습니다.", "Could not open the file."))).use { i -> val id = java.util.UUID.randomUUID().toString().replace("-", ""); val b = ByteArray(4 shl 20); val nx = ByteArray(1); var off = 0L; var ahead = i.read(nx)
        do { ensureActive(); var n = 0; if (ahead > 0) { b[0] = nx[0]; n = 1; while (n < b.size) { val k = i.read(b, n, b.size - n); if (k < 0) break; n += k } }; ahead = if (n == b.size) i.read(nx) else -1; val end = ahead <= 0; var miss = 0; while (true) try { Hub.use(p) { s -> Rack.up(p.addr, p.fp, s, dir, name, off, end, b, n, id, if (end) off + n else len) }; break } catch (e: RackFail) { if (e.code != "net" && e.code != "refused" && e.code != "busy" || ++miss > 6) throw RackFail(e.code, "$name: ${e.message}"); delay(1500L * miss) }; off += n; if (len > 0) Xfer.part = (off.toFloat() / len).coerceAtMost(1f) } while (!end) }
}
