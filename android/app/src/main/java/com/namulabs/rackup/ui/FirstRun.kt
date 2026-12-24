// 첫 실행 설정 (4단계, 모두 건너뛸 수 있음): 모양 → 보안 → 알림 → 첫 PC
package com.namulabs.rackup.ui

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.layout.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Modifier
import com.namulabs.rackup.*
import com.namulabs.theme.*

@Composable
fun FirstRun() {
    var at by rememberSaveable { mutableIntStateOf(0) }; val last = 3; LaunchedEffect(Unit) { Prefs.seen() }
    val end = { Prefs.firstRun = false }; BackHandler { if (at > 0) at-- else end() }
    val title = listOf(t("$APP 을 시작합니다", "Welcome to $APP"), t("PC 에서 준비할 것", "On the PC first"), t("알림", "Alerts"), t("첫 PC 연결", "Connect your first PC"))[at]
    Box(Modifier.fillMaxSize().safeDrawingPadding()) {
        NowPage(title, t("${last + 1}단계 중 ${at + 1}단계", "Step ${at + 1} of ${last + 1}"), dock = { NowDock {
            if (at > 0) NowBtn(t("이전", "Back"), kind = Kind.QUIET) { at-- }
            if (at < last) { NowBtn(t("건너뛰기", "Skip"), kind = Kind.QUIET, onClick = end); NowBtn(t("다음", "Next"), kind = Kind.FILL) { at++ } } else NowBtn(t("나중에", "Later"), onClick = end)
        } }) { key(at) { Column(verticalArrangement = Arrangement.spacedBy(androidx.compose.ui.unit.Dp(12f))) { when (at) {
            0 -> { NowSection(null) { Body(t("내 PC 가 켜져 있는지, 무엇을 하고 있는지 휴대폰에서 보고 다룹니다. 끄고 켜기, 프로세스와 서비스, 저장소, 파일, 터미널까지 됩니다.", "See whether your PCs are on and what they are doing, and manage them from your phone: power, processes, services, storage, files and a terminal.")) }
                NowSection(t("언어", "Language")) { LangChips() }; NowSection(t("모양", "Look")) { ThemeSettings() } }
            1 -> { NowSection(t("PC 에 RackUp 이 있어야 합니다", "The PC needs RackUp")) { Body(t("1. PC 에서 RackUp 을 켭니다.\n2. '연결'에서 원격 접속을 켭니다. 처음에는 꺼져 있습니다.\n3. '기기와 접속'에서 PIN 을 만들면 QR 이 나옵니다.", "1. Open RackUp on the PC.\n2. Turn on remote access under “Connection”. It starts out off.\n3. Make a PIN under “Devices and sessions” to get a QR.")) }
                NowSection(t("안전하게 쓰기", "Stay safe")) { Body(t("PC 와 직접 연결하고 중간 서버를 거치지 않습니다. PC 의 인증서가 등록할 때와 달라지면 연결하지 않고 알려 드립니다. 무엇까지 할 수 있는지는 PC 에서 기기마다 정합니다.", "The phone talks to the PC directly, with no server in between. If the PC's certificate ever changes, the app does not connect and tells you. What this phone may do is decided on the PC.")) } }
            2 -> NowSection(null) { BellRows() }
            else -> NowSection(t("QR 을 비추거나 주소를 넣으세요", "Scan the QR or enter the address")) { Body(t("지금 하지 않아도 됩니다. 첫 화면의 'PC 연결하기'로 언제든 할 수 있습니다.", "You can also do this later with “Connect a PC” on the first page.")); NowBtn(t("PC 연결하기", "Connect a PC"), kind = Kind.FILL) { end(); Ui.pair = PairStart() } }
        } } } }
    }
}
