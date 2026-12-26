package com.namulabs.rackup

import android.app.KeyguardManager
import android.content.Intent
import android.os.Bundle
import android.os.SystemClock
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.Surface
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.unit.dp
import com.namulabs.rackup.core.PairLink
import com.namulabs.rackup.ui.*
import com.namulabs.theme.*

/** 켤 때 나오는 'Android 개발자 확인' 안내의 색 (설정 '안내 다시 보기'도 같이 씀) */
internal fun warnLook(c: android.content.Context) = NowThemes.look(NowBoot.systemDark(c)).let { FreeDroidWarn.Look(it.surface.toArgb(), it.text.toArgb(), it.sub.toArgb(), it.line.toArgb(), it.accent.toArgb(), it.cardRadius.value) }

class MainActivity : ComponentActivity() {
    private var locked by mutableStateOf(false); private var asking = false
    private val unlock = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { asking = false; if (it.resultCode == RESULT_OK) { locked = false; left = 0; Hub.start() } }
    override fun onCreate(b: Bundle?) {
        super.onCreate(b); AfterUpdate.korean = { Lang.ko }; AfterUpdate.seen(this); enableEdgeToEdge(); locked = Prefs.lock; if (b == null) take(intent)
        setContent { NowLook { Surface(Modifier.fillMaxSize(), color = LocalLook.current.window) { if (locked) Locked(::askLock) else if (Prefs.firstRun) FirstRun() else Root() }; if (!locked) { Asks(); LaunchedEffect(Unit) { kotlinx.coroutines.delay(3000); Updater.quiet() }; UpdateDialog() } } }
        NowBoot.play(this, b, NowThemes.isDark(this))
        FreeDroidWarn.korean = { Lang.ko }; FreeDroidWarn.attach(this, b, { warnLook(this) }, ready = { !locked && !Prefs.firstRun && Ui.pair == null && !NowBoot.showing })
    }
    override fun onNewIntent(i: Intent) { super.onNewIntent(i); FreeDroidWarn.newIntent(this, i); setIntent(i); take(i) }
    private fun take(i: Intent?) {
        i ?: return; val link = i.dataString
        if (link != null && PairLink.isOurs(link) && Prefs.wasLinked(link)) { i.data = null; return }
        if (link != null && PairLink.isOurs(link)) { Ui.pair = PairStart(link); i.data = null; return }
        if (i.action == "android.service.quicksettings.action.QS_TILE_PREFERENCES") { Ui.tab = Ui.SETTINGS; return }
        val p = Hub.get(i.getStringExtra("pc")); if (p != null) Ui.open(p); if (i.getBooleanExtra("alerts", false) && p == null) Ui.tab = Ui.ALERTS
    }
    override fun onStart() { super.onStart(); if (Prefs.lock && left > 0 && SystemClock.elapsedRealtime() - left > 60_000) locked = true; if (locked) askLock() else Hub.start() }
    override fun onResume() { super.onResume(); Updater.resumed(this) }
    override fun onStop() { super.onStop(); if (!isChangingConfigurations) { if (!locked) left = SystemClock.elapsedRealtime(); Hub.stop() } }
    /** 휴대폰의 화면 잠금(지문 · PIN · 패턴)을 그대로 씀. 잠금이 없는 폰이면 통과 */
    private fun askLock() {
        if (asking) return
        @Suppress("DEPRECATION") val i = getSystemService(KeyguardManager::class.java).createConfirmDeviceCredentialIntent("RackUp", t("PC 를 다루려면 잠금을 풀어 주세요.", "Unlock to manage your PCs.")); if (i == null) { locked = false; Hub.start() } else { asking = true; unlock.launch(i) }
    }
    companion object { private var left = 0L }
}
@Composable
private fun Locked(ask: () -> Unit) = Column(Modifier.fillMaxSize().safeDrawingPadding().padding(24.dp), Arrangement.spacedBy(16.dp, Alignment.CenterVertically), Alignment.CenterHorizontally) { Body(t("RackUp 이 잠겨 있습니다", "RackUp is locked"), bold = true); NowBtn(t("잠금 풀기", "Unlock"), kind = Kind.FILL, onClick = ask) }

@Composable
private fun Root() {
    if (Ui.pair != null) { Box(Modifier.fillMaxSize().safeDrawingPadding()) { key(Ui.pair) { PairScreen(Ui.pair!!) } }; return }
    BackHandler(Ui.tab != Ui.PCS) { Ui.tab = Ui.PCS }
    val items = listOf(NavItem(Ui.PCS, Icons.Outlined.Dns, "PC"), NavItem(Ui.PHONE, Icons.Outlined.Smartphone, t("이 기기", "This device")), NavItem(Ui.ALERTS, Icons.Outlined.Notifications, t("알림", "Alerts"), if (Bell.fresh > 0 && Ui.tab != Ui.ALERTS) "${Bell.fresh.coerceAtMost(99)}" else null), NavItem(Ui.SETTINGS, Icons.Outlined.Settings, t("설정", "Settings")))
    val ime = WindowInsets.isImeVisible; val p = Hub.get(Ui.pc); val inner = Ui.tab == Ui.PCS && p != null && Ui.page == "term"
    NowScaffold(items, Ui.tab, { if (it == Ui.tab && it == Ui.PCS) { if (Ui.page.isNotEmpty()) Ui.page = "" else Ui.pc = null } else if (it == Ui.tab && it == Ui.PHONE) Ui.sub = ""; Ui.tab = it }, Modifier.imePadding(), hide = ime && wide() == Wide.COMPACT || inner && wide() == Wide.COMPACT) {
        when (Ui.tab) { Ui.PCS -> if (p == null) PcList() else key(p.id) { PcScreen(p) }; Ui.PHONE -> PhoneScreen(); Ui.ALERTS -> AlertsScreen(); else -> SettingsScreen() }
    }
}
