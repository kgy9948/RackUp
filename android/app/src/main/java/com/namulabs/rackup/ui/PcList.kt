// 첫 화면: 내 PC 들의 켜짐 · 꺼짐과 지금 상태
package com.namulabs.rackup.ui

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.grid.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.material3.Text
import com.namulabs.rackup.*
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*

/** 1분마다 '몇 분째' 글자가 다시 그려지게 */
@Composable fun minute(): Long { var n by remember { mutableLongStateOf(0L) }; LaunchedEffect(Unit) { while (true) { delay(30_000); n++ } }; return n }

@Composable
fun PcList() {
    var fleet by remember { mutableStateOf(false) }; if (fleet) FleetSheet { fleet = false }
    val l = Hub.pcs.sortedWith(compareBy({ it.seen.st != St.ON }, { it.name.lowercase() })); val on = l.count { it.on }
    NowPage(t("내 PC", "My PCs"), if (l.isEmpty()) null else t("${l.size}대 가운데 ${on}대 켜짐", "$on of ${l.size} on"), actions = { if (l.size > 1) IconBtn(Icons.Outlined.Checklist, t("여러 PC 한 번에", "Several PCs at once")) { fleet = true }; if (l.isNotEmpty()) NowBtn(t("PC 더하기", "Add a PC"), icon = Icons.Outlined.Add) { Ui.pair = PairStart() } }, full = true) {
        if (l.isEmpty()) Column(Modifier.nowColumn().padding(16.dp), Arrangement.spacedBy(12.dp)) { NowBox { Body(t("아직 연결한 PC 가 없습니다", "No PC yet"), bold = true); Body(t("PC 의 RackUp 에서 '기기와 접속'을 열고 PIN 을 만들면 QR 이 나옵니다. 그 QR 을 비추면 바로 연결됩니다.", "In RackUp on the PC, open “Devices and sessions” and make a PIN. Scan the QR it shows to connect.")); Spacer(Modifier.height(6.dp)); NowBtn(t("PC 연결하기", "Connect a PC"), kind = Kind.FILL, icon = Icons.Outlined.Add) { Ui.pair = PairStart() } } }
        else LazyVerticalGrid(GridCells.Adaptive(320.dp), Modifier.fillMaxSize(), contentPadding = PaddingValues(16.dp, 6.dp, 16.dp, 24.dp), horizontalArrangement = Arrangement.spacedBy(12.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) { items(l, key = { it.id }) { PcCard(it) } }
    }
}
@Composable
private fun PcCard(p: Pc) {
    minute(); DisposableEffect(p) { Hub.want(p, "stats", true); onDispose { Hub.want(p, "stats", false) } }
    NowBox(onClick = { Ui.open(p) }) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) { Dot(stateColor(p)); Text(p.name, Modifier.weight(1f), color = LocalLook.current.text, fontSize = 18.sp, fontWeight = FontWeight.Bold, maxLines = 1) }
        Sub(stateText(p, true)); val s = p.stats
        if (s != null) { val c = s.optJSONObject("cpu")?.dbl("pct") ?: 0.0; val m = s.optJSONObject("mem")?.dbl("pct") ?: 0.0; val g = s.objs("gpu").firstOrNull()?.dblOrNull("pct")
            Row(Modifier.padding(top = 6.dp), Arrangement.spacedBy(14.dp)) { Mini("CPU", c); Mini(t("메모리", "Memory"), m); if (g != null) Mini("GPU", g) } }
        if (canWake(p)) NowBtn(t("깨우기", "Wake up"), Modifier.padding(top = 6.dp), icon = Icons.Outlined.PowerSettingsNew) { wake(p) }
        if (p.lost || p.seen.st == St.CERT) NowBtn(t("다시 짝짓기", "Pair again"), Modifier.padding(top = 6.dp)) { Ui.pair = PairStart(again = p.id) }
    }
}
@Composable private fun RowScope.Mini(n: String, v: Double) = Column(Modifier.weight(1f), Arrangement.spacedBy(4.dp)) { Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween) { Sub(n, max = 1); Sub(Fmt.pct(v), max = 1, color = LocalLook.current.text) }; Meter((v / 100).toFloat()) }

fun wake(p: Pc) { Hub.io.launch { val r = runCatching { Hub.wake(p) }; withContext(Dispatchers.Main) { r.onSuccess { Ui.say = t("깨우는 신호를 보냈습니다. 켜지면 여기 상태가 바뀝니다.\n\n1~2분이 지나도 그대로면 그 PC 의 BIOS 와 랜카드 설정에서 Wake on LAN 이 켜져 있는지 확인하세요. 신호가 닿았는지는 휴대폰에서 알 수 없습니다.", "The wake signal was sent. The state here changes once the PC is on.\n\nIf nothing happens within a minute or two, check that Wake on LAN is enabled in the PC's BIOS and network card settings. The phone cannot tell whether the signal arrived.") }.onFailure { Ui.fail(it) } } } }
