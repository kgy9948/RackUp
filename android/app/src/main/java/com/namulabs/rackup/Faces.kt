// 앱 밖의 얼굴: 홈 화면 위젯(PC 마다 하나) · 빠른 설정 타일(고른 PC 하나)
package com.namulabs.rackup

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.*
import android.graphics.drawable.Icon
import android.os.Build
import android.os.Bundle
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import android.view.View
import android.widget.RemoteViews
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.layout.*
import androidx.compose.material3.Surface
import androidx.compose.ui.Modifier
import com.namulabs.rackup.core.*
import com.namulabs.theme.*
import kotlinx.coroutines.*
import org.json.JSONObject

object Faces {
    private fun sp(c: Context) = c.getSharedPreferences("widgets", Context.MODE_PRIVATE)
    private fun ids(c: Context) = AppWidgetManager.getInstance(c)?.getAppWidgetIds(ComponentName(c, PcWidget::class.java)) ?: IntArray(0)
    fun used(c: Context) = runCatching { ids(c).isNotEmpty() }.getOrDefault(false)
    fun bind(c: Context, id: Int, pc: String) { sp(c).edit().putString("w$id", pc).apply(); now(c); CheckJob.plan(c) }
    /** 앱 안에서 놓을 때는 Android 가 고르는 화면을 건너뛰므로, 어느 PC 인지 함께 넘김 */
    fun pin(c: Context, p: Pc) { val back = PendingIntent.getBroadcast(c, p.id.hashCode(), Intent(c, PcWidget::class.java).setAction("pinned").putExtra("pc", p.id), PendingIntent.FLAG_UPDATE_CURRENT or if (Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0); runCatching { AppWidgetManager.getInstance(c).requestPinAppWidget(ComponentName(c, PcWidget::class.java), null, back) } }
    fun drop(c: Context, l: IntArray) { sp(c).edit().apply { l.forEach { remove("w$it") } }.apply(); CheckJob.plan(c) }
    /** PC 마다 마지막으로 본 수 (CPU · 메모리) */
    private val last = HashMap<String, Triple<Int, Int, Long>>(); @Volatile private var drawn = 0L
    fun stats(c: Context, p: Pc, d: JSONObject) { synchronized(last) { last[p.id] = Triple(Math.round(d.optJSONObject("cpu")?.dbl("pct") ?: 0.0).toInt(), Math.round(d.optJSONObject("mem")?.dbl("pct") ?: 0.0).toInt(), Hub.now) }; if (Hub.now - drawn > 60) refresh(c) }
    private var pend: Job? = null
    /** 잇달아 바뀌어도 한 번만 그림 */
    fun refresh(c: Context) { if (pend?.isActive == true) return; pend = Hub.io.launch { delay(700); now(c) } }
    fun now(c: Context) { drawn = Hub.now; runCatching { val m = AppWidgetManager.getInstance(c) ?: return; ids(c).forEach { m.updateAppWidget(it, view(c, it)) }; TileService.requestListeningState(c, ComponentName(c, PcTile::class.java)) } }
    private fun view(c: Context, id: Int): RemoteViews {
        val v = RemoteViews(c.packageName, R.layout.widget); val p = Hub.get(sp(c).getString("w$id", null)) ?: Hub.pcs.toList().singleOrNull()
        val open = Intent(c, MainActivity::class.java).setAction("w$id").putExtra("pc", p?.id).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK); v.setOnClickPendingIntent(android.R.id.background, PendingIntent.getActivity(c, id, open, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT))
        if (p == null) { v.setOnClickPendingIntent(android.R.id.background, PendingIntent.getActivity(c, id, Intent(c, WidgetSetup::class.java).setAction("w$id").putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, id).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)); v.setTextViewText(R.id.name, "RackUp"); v.setTextViewText(R.id.state, t("눌러서 PC 를 고르세요", "Tap to pick a PC")); v.setTextViewText(R.id.more, ""); v.setViewVisibility(R.id.wake, View.GONE); return v }
        val s = p.seen; v.setTextViewText(R.id.name, p.name); v.setTextViewText(R.id.state, stateText(p)); v.setInt(R.id.dot, "setColorFilter", when (s.st) { St.ON -> 0xFF35A85F.toInt(); St.CERT -> 0xFFD94A4A.toInt(); St.OFF, St.SILENT, St.SLEEP -> 0xFF8A90A0.toInt(); else -> 0xFFD39A1E.toInt() })
        val x = synchronized(last) { last[p.id] }; val at = maxOf(s.last, x?.third ?: 0)
        v.setTextViewText(R.id.more, (if (s.st == St.ON && x != null) "CPU ${x.first}% · RAM ${x.second}% · " else "") + if (at > 0) t("${Fmt.clock(at)} 확인", "seen ${Fmt.clock(at)}") else t("아직 확인 전", "not checked yet"))
        val can = canWake(p); v.setViewVisibility(R.id.wake, if (can) View.VISIBLE else View.GONE); v.setTextViewText(R.id.wake, t("깨우기", "Wake"))
        if (can) v.setOnClickPendingIntent(R.id.wake, PendingIntent.getBroadcast(c, id, Intent(c, PcWidget::class.java).setAction("wake").putExtra("pc", p.id), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT))
        return v
    }
}
fun canWake(p: Pc) = p.macs.isNotEmpty() && p.seen.st in setOf(St.OFF, St.SILENT, St.SLEEP)

class PcWidget : AppWidgetProvider() {
    override fun onUpdate(c: Context, m: AppWidgetManager, ids: IntArray) { Faces.now(c); CheckJob.plan(c) }
    override fun onDeleted(c: Context, ids: IntArray) = Faces.drop(c, ids)
    override fun onReceive(c: Context, i: Intent) {
        super.onReceive(c, i); if (i.action == "pinned") { val id = i.getIntExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, 0); val pc = i.getStringExtra("pc"); if (id != 0 && pc != null) Faces.bind(c, id, pc); return }; if (i.action != "wake") return; val p = Hub.get(i.getStringExtra("pc")) ?: return; val r = goAsync()
        Hub.io.launch { val s = runCatching { Hub.wake(p); t("깨우는 신호를 보냈습니다", "Wake signal sent") }.getOrElse { Ui.why(it) }; withContext(Dispatchers.Main) { android.widget.Toast.makeText(c, s, android.widget.Toast.LENGTH_LONG).show() }; r.finish() }
    }
}

/** 위젯에 놓을 PC 고르기 */
class WidgetSetup : ComponentActivity() {
    override fun onCreate(b: Bundle?) {
        super.onCreate(b); val id = intent?.getIntExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, 0) ?: 0; setResult(RESULT_CANCELED); if (id == 0) { finish(); return }
        setContent { NowLook { Surface(Modifier.fillMaxSize(), color = LocalLook.current.window) { Box(Modifier.safeDrawingPadding()) {
            NowPage(t("위젯에 놓을 PC", "PC for this widget")) {
                if (Hub.pcs.isEmpty()) NowEmpty(t("먼저 PC 를 연결해 주세요.", "Connect a PC first."), t("앱 열기", "Open the app")) { startActivity(Intent(this@WidgetSetup, MainActivity::class.java)); finish() }
                Hub.pcs.forEach { p -> NowBox(onClick = { Faces.bind(this@WidgetSetup, id, p.id); setResult(RESULT_OK, Intent().putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, id)); finish() }) { Row(verticalAlignment = androidx.compose.ui.Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp2())) { Dot(stateColor(p)); Body(p.name, bold = true) } } }
                Sub(t("위젯은 앱을 열어 둔 동안 바로 바뀌고, 닫아 두면 약 ${Prefs.every}분마다 확인합니다. Android 가 더 늦출 수 있습니다.", "The widget updates at once while the app is open, otherwise about every ${Prefs.every} minutes. Android may delay it further."))
            }
        } } } }
    }
}
private fun Int.dp2() = androidx.compose.ui.unit.Dp(toFloat())

/** 빠른 설정 타일: 고른 PC 의 상태. 꺼져 있으면 깨우고, 켜져 있으면 앱에서 엶 */
class PcTile : TileService() {
    private val p get() = Hub.get(Prefs.tile) ?: Hub.pcs.toList().firstOrNull()
    override fun onStartListening() { draw(); p?.let { x -> if (!Hub.fore && Hub.now - x.seen.last > 60) Hub.io.launch { runCatching { Hub.check(x) }; withContext(Dispatchers.Main) { runCatching { draw() } } } } }
    private fun draw() {
        val q = qsTile ?: return; val x = p; q.icon = Icon.createWithResource(this, R.drawable.ic_stat); q.label = x?.name ?: "RackUp"; val s = x?.let { if (canWake(it)) t("눌러서 깨우기", "Tap to wake") else stateText(it) } ?: t("PC 를 연결하세요", "Connect a PC")
        if (Build.VERSION.SDK_INT >= 29) q.subtitle = s; q.contentDescription = (x?.name ?: "RackUp") + ", " + (x?.let { stateText(it) } ?: s); q.state = if (x?.on == true) Tile.STATE_ACTIVE else Tile.STATE_INACTIVE; q.updateTile()
    }
    override fun onClick() {
        val x = p; if (x != null && canWake(x)) unlockAndRun { Hub.io.launch { val s = runCatching { Hub.wake(x); t("${x.name}: 깨우는 신호를 보냈습니다", "${x.name}: wake signal sent") }.getOrElse { Ui.why(it) }; withContext(Dispatchers.Main) { android.widget.Toast.makeText(applicationContext, s, android.widget.Toast.LENGTH_LONG).show() } } }
        else { val i = Intent(this, MainActivity::class.java).setAction("tile").putExtra("pc", x?.id).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK); if (Build.VERSION.SDK_INT >= 34) startActivityAndCollapse(PendingIntent.getActivity(this, 9, i, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)) else @Suppress("DEPRECATION", "StartActivityAndCollapseDeprecated") startActivityAndCollapse(i) }
    }
}
