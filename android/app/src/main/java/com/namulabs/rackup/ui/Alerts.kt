// 알림 목록: 모든 PC 의 것을 때 순서로
package com.namulabs.rackup.ui

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.namulabs.rackup.*
import com.namulabs.theme.*

@Composable
fun NoteRow(n: Note, who: Boolean = true) {
    val l = LocalLook.current
    Row(Modifier.fillMaxWidth().padding(vertical = 6.dp), Arrangement.spacedBy(12.dp)) {
        Icon(when (n.level) { "bad" -> Icons.Outlined.ErrorOutline; "warn" -> Icons.Outlined.WarningAmber; "power" -> Icons.Outlined.PowerSettingsNew; else -> Icons.Outlined.Info }, when (n.level) { "bad" -> t("문제", "Problem"); "warn" -> t("주의", "Warning"); else -> null }, Modifier.size(22.dp), tint = when (n.level) { "bad" -> l.danger; "warn" -> l.warn; else -> l.sub })
        Column(Modifier.weight(1f)) { Body(n.title, bold = true); if (n.body.isNotEmpty()) Body(n.body); Sub((if (who && !n.title.startsWith(n.from)) n.from + " · " else "") + Fmt.at(n.at)) }
    }
}
@Composable
fun AlertsScreen() {
    val l = Bell.list.toList(); DisposableEffect(l.size) { Bell.fresh = 0; onDispose { Bell.fresh = 0 } }
    NowPage(t("알림", "Alerts"), if (Prefs.bell) t("앱을 닫아 두면 약 ${Prefs.every}분마다 확인합니다", "Checked about every ${Prefs.every} min while the app is closed") else t("앱을 열어 둔 동안에만 확인합니다", "Only checked while the app is open"), actions = { if (l.isNotEmpty()) NowBtn(t("모두 지우기", "Clear all"), kind = Kind.QUIET) { Bell.clear() } }, full = true) {
        LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = 24.dp)) {
            if (!Prefs.bell && Hub.pcs.isNotEmpty()) item { Box(Modifier.nowColumn().padding(16.dp, 4.dp)) { NowBox { Body(t("앱을 닫아 두어도 알려 드릴까요?", "Get alerts while the app is closed?"), bold = true); BellRows() } } }
            if (l.isEmpty()) item { NowEmpty(t("아직 알림이 없습니다. PC 가 꺼지거나 문제가 생기면 여기에 남습니다.", "Nothing yet. When a PC goes off or something is wrong, it shows up here.")) }
            else l.groupBy { Fmt.day(it.at) }.forEach { (d, x) -> item { Sub(d, Modifier.nowColumn().padding(start = 16.dp, top = 14.dp, bottom = 2.dp)) }; items(x) { n -> Column(Modifier.nowColumn()) { Line(Hub.get(n.pc)?.let { p -> { Ui.open(p) } }) { NoteRow(n) }; HorizontalDivider(Modifier.padding(horizontal = 16.dp), color = LocalLook.current.line) } } }
        }
    }
}
