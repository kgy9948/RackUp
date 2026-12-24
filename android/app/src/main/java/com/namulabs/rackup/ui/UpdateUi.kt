// 업데이트 창
package com.namulabs.rackup.ui

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.namulabs.rackup.*
import com.namulabs.rackup.Updater.State
import com.namulabs.theme.*

private fun mb(n: Long) = "%.1f MB".format(java.util.Locale.US, n / 1048576f)

@Composable
fun UpdateDialog() {
    if (!Updater.open) return
    val s = Updater.state
    val l = LocalLook.current
    val ctx = LocalContext.current
    val close = { Updater.open = false }
    val title = when {
        Updater.needPermission -> t("설치를 허용해 주세요", "Allow installing")
        s is State.Found || s is State.Getting || s is State.Ready -> t("RackUp 새 버전", "New RackUp version")
        else -> t("업데이트", "Updates")
    }
    @Composable fun Notes(r: Release) {
        Text("${BuildConfig.VERSION_NAME} → ${r.version}" + (if (r.size > 0) " · " + mb(r.size) else ""), color = l.accent, fontSize = 15.sp)
        val n = UpdateCore.notes(r.notes, Lang.ko)
        Text(n.ifEmpty { t("이번에는 변경 내역을 불러오지 못했습니다.", "The change notes couldn't be loaded this time.") }, fontSize = 14.sp, color = l.text)
    }
    AlertDialog(
        onDismissRequest = close,
        title = { Text(title, fontSize = 20.sp) },
        text = {
            Column(Modifier.heightIn(max = 420.dp).verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                when (s) {
                    State.Idle, State.Checking -> { Text(t("새 버전을 알아보는 중입니다", "Checking for a new version")); LinearProgressIndicator(Modifier.fillMaxWidth()) }
                    State.Latest -> Text(t("${BuildConfig.VERSION_NAME}, 가장 새 버전입니다.", "${BuildConfig.VERSION_NAME} is the newest version."))
                    is State.Failed -> Text(s.text)
                    is State.Found -> Notes(s.r)
                    is State.Getting -> {
                        val part = if (s.total > 0) (s.done.toFloat() / s.total).coerceIn(0f, 1f) else null
                        Text(t("${s.r.version} 을 받고 있습니다", "Downloading ${s.r.version}"))
                        if (part != null) LinearProgressIndicator({ part }, Modifier.fillMaxWidth()) else LinearProgressIndicator(Modifier.fillMaxWidth())
                        Sub(mb(s.done) + (if (s.total > 0) " / " + mb(s.total) + " · ${(part!! * 100).toInt()}%" else ""))
                        Sub(t("닫아도 앱이 켜져 있는 동안은 계속 받습니다.", "Closing this is fine; the download goes on while the app is open."))
                    }
                    is State.Ready -> if (Updater.needPermission) {
                        Text(t("Android 는 앱이 다른 앱을 설치하려면 먼저 허용하게 합니다. 다음 화면에서 RackUp 의 '이 출처 허용' 을 켜고 돌아오세요. 앱이 다시 시작되면 받아 둔 업데이트를 이어서 설치할 수 있습니다.",
                            "Android asks you to allow installs first. On the next screen turn on 'Allow from this source' for RackUp and come back. If the app restarts, the downloaded update is still here."))
                        Sub(t("RackUp 는 이 권한을 자기 업데이트에만 씁니다.", "RackUp uses this only for its own updates."))
                    } else {
                        Text(t("파일이 진짜인지 확인했습니다. 설치하는 동안 PC 지켜보기가 잠깐 멈추고, 연결한 PC 와 위젯은 그대로 남습니다.", "The file is genuine. Watching your PCs stops briefly during the install; linked PCs and widgets stay."))
                        HorizontalDivider(color = l.line)
                        Notes(s.r)
                    }
                }
            }
        },
        confirmButton = {
            when (s) {
                is State.Found -> NowBtn(t("받기", "Download"), kind = Kind.FILL) { com.namulabs.rackup.AfterUpdate.ask(ctx); Updater.download(s.r) }
                is State.Getting -> NowBtn(t("멈추기", "Stop")) { Updater.cancel() }
                is State.Ready -> if (Updater.needPermission) NowBtn(t("허용 화면 열기", "Open settings"), kind = Kind.FILL) { Updater.askPermission(ctx) }
                    else NowBtn(t("설치", "Install"), kind = Kind.FILL, enabled = true) { Updater.install(ctx) }
                is State.Failed -> NowBtn(t("다시", "Try again"), kind = Kind.FILL) { s.again?.let { Updater.download(it) } ?: Updater.check() }
                else -> NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close)
            }
        },
        dismissButton = {
            when (s) {
                is State.Found -> Row { NowBtn(t("이 버전 건너뛰기", "Skip this version"), kind = Kind.QUIET) { Updater.skip(s.r) }; NowBtn(t("나중에", "Later"), kind = Kind.QUIET, onClick = close) }
                is State.Getting, is State.Ready, is State.Failed -> NowBtn(t("닫기", "Close"), kind = Kind.QUIET, onClick = close)
                else -> {}
            }
        })
}
