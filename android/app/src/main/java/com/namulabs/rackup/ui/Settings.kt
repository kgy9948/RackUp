// 설정: 모양 · 알림 · 위젯과 타일 · 보안 · 정보
package com.namulabs.rackup.ui

import android.Manifest
import android.app.StatusBarManager
import android.appwidget.AppWidgetManager
import android.content.*
import android.graphics.drawable.Icon as AIcon
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.FileProvider
import com.namulabs.rackup.*
import com.namulabs.rackup.R
import com.namulabs.theme.*
import java.io.File
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

@Composable fun ThemeSettings() = NowChips(listOf("auto" to t("자동", "Auto"), "light" to t("밝게", "Light"), "dark" to t("어둡게", "Dark")), NowThemes.id) { NowThemes.choose(it) }
@Composable fun LangChips() { val c = LocalContext.current; NowChips(listOf("auto" to t("기기 언어", "Device language"), "ko" to "한국어", "en" to "English"), Prefs.lang) { Prefs.saveLang(it); Bell.channels(c); Faces.refresh(c) } }

/** 앱을 닫아 둔 동안의 알림: 켤 때 Android 권한을 물음 */
@Composable
fun BellRows() {
    val c = LocalContext.current; val ask = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> if (ok) Prefs.saveBell(c, true) else Ui.say = t("알림이 허용되지 않아 켜지 못했습니다. Android 설정 › 앱 › RackUp › 알림에서 허용할 수 있습니다.", "Notifications are not allowed, so this stays off. You can allow them in Android settings › Apps › RackUp › Notifications.") }
    NowToggle(t("PC 의 알림 받기", "Alerts from my PCs"), t("꺼짐 · 켜짐 · 다시 시작, 멈춘 서비스, 디스크 문제", "Off, on, restarted, stopped services, disk trouble"), Prefs.bell) { v -> if (v && Build.VERSION.SDK_INT >= 33 && !Bell.allowed(c)) ask.launch(Manifest.permission.POST_NOTIFICATIONS) else Prefs.saveBell(c, v) }
    if (Prefs.bell) { Body(t("확인하는 간격", "Check every")); NowChips(listOf("15" to t("15분", "15 min"), "30" to t("30분", "30 min"), "60" to t("1시간", "1 hour")), "${Prefs.every}") { Prefs.saveEvery(c, it.toInt()) } }
    Sub(t("배터리를 아끼려고 늘 연결해 두지 않습니다. 그래서 바로 오지 않고, Android 가 확인을 더 미룰 수도 있습니다. 휴대폰을 오래 두면 몇 시간 늦을 수 있습니다. 앱을 열면 바로 확인합니다.", "To save battery the app does not stay connected. Alerts are not instant, and Android may delay the checks further: hours, if the phone lies unused. Opening the app checks right away.") + if (Prefs.lastCheck > 0) t(" 마지막 확인: ${Fmt.at(Prefs.lastCheck / 1000)}", " Last check: ${Fmt.at(Prefs.lastCheck / 1000)}") else "")
}
@Composable
fun SettingsScreen() {
    val ctx = LocalContext.current; var lic by remember { mutableStateOf(false) }
    val panes = listOf(
        Pane(t("모양", "Look")) { Body(t("테마", "Theme")); ThemeSettings(); Spacer(Modifier.height(4.dp)); Body(t("언어", "Language")); LangChips(); var boot by remember { mutableStateOf(NowBoot.wanted(ctx)) }; NowToggle(t("앱을 켤 때 부팅 애니메이션 보기", "Play the startup animation"), t("화면을 누르면 건너뜁니다", "Tap to skip it"), boot) { boot = it; NowBoot.setWanted(ctx, it) } },
        Pane(t("알림", "Alerts")) {
            BellRows(); if (Prefs.bell) { NowToggle(t("가벼운 소식도 알리기", "Lighter news too"), t("새 기기가 연결함 같은 것", "Such as a new device connecting"), Prefs.minor) { Prefs.saveMinor(it) }
                if (Hub.pcs.size > 1) { Body(t("알림을 받을 PC", "PCs to hear from")); Hub.pcs.forEach { p -> NowToggle(p.name, null, p.tell) { p.tell = it; Hub.save() } } }
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { NowBtn(t("소리와 종류", "Sounds and categories")) { runCatching { ctx.startActivity(Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, ctx.packageName)) } }; NowBtn(t("배터리 제한 풀기", "Lift the battery limit")) { runCatching { ctx.startActivity(Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)) }.onFailure { Ui.say = t("이 기기에는 그 설정 화면이 없습니다.", "This device has no such settings page.") } } }; Sub(t("배터리 제한을 풀면 확인이 덜 밀립니다. 그래도 바로 오는 것은 아닙니다.", "Without the battery limit the checks are delayed less, but they still are not instant.")) } },
        Pane(t("홈 화면과 빠른 설정", "Home screen and quick settings")) {
            Body(t("위젯은 PC 마다 하나씩 놓을 수 있습니다. 켜져 있는지 보여 주고, 꺼져 있으면 '깨우기'가 나옵니다.", "Put one widget per PC. It shows whether the PC is on, and offers “Wake” when it is off."))
            val m = AppWidgetManager.getInstance(ctx); if (m?.isRequestPinAppWidgetSupported == true && Hub.pcs.isNotEmpty()) FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) { Hub.pcs.forEach { p -> NowBtn(t("${p.name} 위젯 놓기", "Add a widget for ${p.name}")) { Faces.pin(ctx, p) } } } else Sub(t("홈 화면을 길게 눌러 위젯 목록에서 RackUp 을 고르세요.", "Touch and hold the home screen and pick RackUp from the widget list."))
            Body(t("빠른 설정 타일은 하나이고, 아래에서 고른 PC 를 맡습니다. Android 가 앱에 타일을 PC 수만큼 만들게 해 주지 않기 때문입니다.", "There is one quick settings tile, for the PC chosen below. Android does not let an app add as many tiles as you have PCs.")); if (Hub.pcs.isNotEmpty()) NowChips(Hub.pcs.map { it.id to it.name }, Hub.get(Prefs.tile)?.id ?: Hub.pcs.first().id) { Prefs.saveTile(it); Faces.refresh(ctx) }
            if (Build.VERSION.SDK_INT >= 33) NowBtn(t("타일 놓기", "Add the tile")) { runCatching { ctx.getSystemService(StatusBarManager::class.java).requestAddTileService(ComponentName(ctx, PcTile::class.java), "RackUp", AIcon.createWithResource(ctx, R.drawable.ic_stat), ctx.mainExecutor) {} } } else Sub(t("빠른 설정의 편집 화면에서 RackUp 을 끌어다 놓으세요.", "Drag RackUp in from the edit view of quick settings.")) },
        Pane(t("보안", "Security")) { NowToggle(t("앱을 열 때 화면 잠금 확인", "Ask for the screen lock when opening"), t("휴대폰을 빌려줘도 PC 는 다루지 못하게 합니다. 알림과 위젯은 그대로 보입니다", "Keeps others from managing your PCs on this phone. Notifications and widgets stay visible"), Prefs.lock) { v -> if (v && !ctx.getSystemService(android.app.KeyguardManager::class.java).isDeviceSecure) Ui.say = t("먼저 Android 설정에서 화면 잠금(PIN · 지문)을 만드세요.", "First set a screen lock (PIN or fingerprint) in Android settings.") else Prefs.saveLock(v) }
            Sub(t("PC 마다의 연결 표는 이 휴대폰의 키 저장소로 잠가 두고 백업에 넣지 않습니다. 휴대폰을 잃어버리면 PC 의 '기기와 접속'에서 이 휴대폰을 지우세요.", "The sign-in token of each PC is locked with this phone's key store and left out of backups. If you lose the phone, remove it under “Devices and sessions” on the PC.")) },
        Pane(t("새 버전", "New versions")) { NowToggle(t("새 버전이 나오면 알려 주기", "Tell me about new versions"), t("앱을 열 때 하루 한 번까지 확인하고, 받기 전에 묻습니다", "Looked up at most once a day when you open the app; asks before downloading"), Updater.auto) { Updater.saveAuto(it) }; run { val cx = androidx.compose.ui.platform.LocalContext.current; val re = androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf(com.namulabs.rackup.AfterUpdate.on(cx)) }; NowToggle(t("업데이트한 뒤 다시 켜기", "Reopen after updating"), t("RackUp 이 바로 열리지 않으면 알림을 누르세요", "If RackUp does not open by itself, tap the notification"), re.value) { re.value = it; com.namulabs.rackup.AfterUpdate.setOn(cx, it) } }; NowBtn(t("확인하기", "Check")) { val s = Updater.state; if (s is Updater.State.Found || s is Updater.State.Getting || s is Updater.State.Ready) Updater.open = true else Updater.check() } },
        Pane(t("정보", "About")) {
            Body("$APP ${BuildConfig.VERSION_NAME}", bold = true); Sub("NAMU.LABS · MIT License"); Sub(t("스스로 접속하는 곳은 연결한 PC 와, 새 버전을 확인하는 kgy9948.github.io · GitHub 뿐입니다.", "Connects by itself only to your PCs and, for new versions, to kgy9948.github.io and GitHub."))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                NowBtn(t("버그 신고", "Report a bug")) { Ui.ask = Ask(t("버그 신고", "Report a bug"), t("앱의 기록을 ZIP 으로 묶어 메일 앱을 엽니다. 주소 · PC 이름 · 토큰은 넣지 않거나 가렸고, 보내기 전에 직접 살펴볼 수 있습니다.", "Packs the app's log into a ZIP and opens your mail app. Addresses, PC names and tokens are left out or masked, and you can review everything before sending."), t("메일 쓰기", "Write mail")) { report(ctx) } }
                NowBtn(t("메일", "E-mail")) { open(ctx, "mailto:kgy9948@naver.com?subject=" + Uri.encode("[$APP Android ${BuildConfig.VERSION_NAME}]")) }; NowBtn("X") { open(ctx, "https://x.com/daenamu_Labs") }; NowBtn(t("후원", "Support us")) { open(ctx, DONATE) }; NowBtn(t("처음 설정 다시", "First-time setup again")) { Prefs.firstRun = true }; NowBtn(t("오픈소스 고지", "Open-source notices")) { lic = true }; NowBtn(t("'Android 개발자 확인' 안내 다시 보기", "Show the Android developer verification notice again")) { com.namulabs.rackup.FreeDroidWarn.again(ctx) { com.namulabs.rackup.warnLook(ctx) } }
            } })
    NowPage(t("설정", "Settings"), t("바꾸면 바로 저장됩니다.", "Changes are saved right away."), full = true) { Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 8.dp)) { NowPanes(panes); Spacer(Modifier.height(24.dp)) } }
    if (lic) AlertDialog({ lic = false }, { NowBtn(t("닫기", "Close"), kind = Kind.QUIET) { lic = false } }, title = { Text(t("오픈소스 고지", "Open-source notices"), fontSize = 20.sp) }, containerColor = LocalLook.current.surface, text = { val txt = remember { ctx.assets.open("apache-2.0.txt").use { String(it.readBytes()) } }; Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(10.dp)) { Body("OkHttp · Okio — Square\nZXing — ZXing authors\nAndroidX · CameraX · Jetpack Compose — Google\nKotlin — JetBrains\nFreeDroidWarn — woheller69"); Sub(t("위의 것은 모두 Apache License 2.0 입니다.", "All of the above are under the Apache License 2.0.")); Sub(txt); Body("Shizuku API — RikkaApps · MIT License"); Sub(remember { ctx.assets.open("shizuku-mit.txt").use { String(it.readBytes()) } }) } })
}
private fun report(c: Context) {
    val f = File(File(c.cacheDir, "share").apply { mkdirs() }, "$APP-report.zip"); ZipOutputStream(f.outputStream()).use { z ->
        z.putNextEntry(ZipEntry("info.txt")); z.write(("$APP Android ${BuildConfig.VERSION_NAME}\n${Build.MANUFACTURER} ${Build.MODEL} · Android ${Build.VERSION.RELEASE} (SDK ${Build.VERSION.SDK_INT}) · ${Build.SUPPORTED_ABIS.joinToString()}\nalerts=${Prefs.bell}/${Prefs.every} lastCheck=${Fmt.at(Prefs.lastCheck / 1000)}\n" + Hub.pcs.mapIndexed { i, p -> "pc${i + 1}: ${p.seen.st} role=${p.role} trust=${p.trust} lost=${p.lost} addrs=${p.addrs.size} wake=${p.macs.size}" }.joinToString("\n")).toByteArray()); z.closeEntry()
        var log = Log.read(); Hub.pcs.forEach { if (it.name.length > 1) log = log.replace(it.name, "<pc>") }; z.putNextEntry(ZipEntry("log.txt")); z.write(log.toByteArray()); z.closeEntry() }
    val u = FileProvider.getUriForFile(c, c.packageName + ".files", f)
    val i = Intent(Intent.ACTION_SEND).setType("application/zip").putExtra(Intent.EXTRA_EMAIL, arrayOf("kgy9948@naver.com")).putExtra(Intent.EXTRA_SUBJECT, "[$APP Android ${BuildConfig.VERSION_NAME}] ").putExtra(Intent.EXTRA_TEXT, t("무엇을 하다가 어떤 일이 있었는지 적어 주세요:\n\n", "What were you doing and what happened?\n\n")).putExtra(Intent.EXTRA_STREAM, u).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION).apply { clipData = ClipData.newRawUri("", u); selector = Intent(Intent.ACTION_SENDTO, Uri.parse("mailto:")) }
    runCatching { c.startActivity(i) }.recoverCatching { i.selector = null; c.startActivity(Intent.createChooser(i, null)) }.onFailure { Ui.say = t("메일 앱이 없습니다. kgy9948@naver.com 으로 알려 주세요.", "No mail app found. Please write to kgy9948@naver.com.") }
}
