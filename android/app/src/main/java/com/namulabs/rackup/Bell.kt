// 알림: PC 가 보낸 것(alert.list · 실시간)과 휴대폰이 본 켜짐 · 꺼짐. 목록에 남기고 Android 알림으로 띄움
package com.namulabs.rackup

import android.Manifest
import android.app.*
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.drawable.Icon
import android.os.Build
import androidx.compose.runtime.*
import com.namulabs.rackup.core.*
import org.json.JSONArray
import org.json.JSONObject

/** level: bad · warn · info · power (켜짐 · 꺼짐) */
class Note(val pc: String, val from: String, val at: Long, val level: String, val title: String, val body: String) {
    fun json() = obj("pc" to pc, "from" to from, "at" to at, "level" to level, "title" to title, "body" to body)
    companion object { fun of(o: JSONObject) = Note(o.str("pc"), o.str("from"), o.long("at"), o.str("level"), o.str("title"), o.str("body")) }
}

object Bell {
    val list = mutableStateListOf<Note>(); var fresh by mutableIntStateOf(0); private lateinit var keep: Keep
    fun init(c: Context) { keep = Keep(c, "alerts.json"); keep.read().objs().forEach { list += Note.of(it) }; channels(c) }
    fun channels(c: Context) {
        val m = c.getSystemService(NotificationManager::class.java)
        fun ch(id: String, name: String, imp: Int, d: String) = m.createNotificationChannel(NotificationChannel(id, name, imp).apply { description = d })
        ch("bad", t("문제", "Problems"), NotificationManager.IMPORTANCE_HIGH, t("서비스가 멈춤 · 디스크 이상 · 인증서가 바뀜", "Stopped services, disk trouble, changed certificates"))
        ch("warn", t("주의", "Warnings"), NotificationManager.IMPORTANCE_DEFAULT, t("디스크가 거의 참 · 온도가 높음", "Nearly full disks, high temperatures"))
        ch("power", t("켜짐 · 꺼짐", "On and off"), NotificationManager.IMPORTANCE_DEFAULT, t("PC 가 꺼지거나 켜지거나 다시 시작함", "A PC went off, came on or restarted"))
        ch("info", t("소식", "News"), NotificationManager.IMPORTANCE_LOW, t("새 기기가 연결함 같은 가벼운 소식", "Lighter news such as a new device"))
    }
    fun allowed(c: Context) = c.getSystemService(NotificationManager::class.java).areNotificationsEnabled() && (Build.VERSION.SDK_INT < 33 || c.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED)

    /** 켜져 있을 때 밀린 알림을 가져옴. 처음 연결한 PC 는 지난 것을 알리지 않음 */
    suspend fun pull(c: Context, p: Pc) { if (!p.has("alert")) return; val l = Hub.askList(p, "alert.list"); if (p.alertAt == 0L) { p.alertAt = maxOf(l.maxOfOrNull { it.long("t") } ?: 0, 1); Hub.save() } else got(c, p, l) }
    fun got(c: Context, p: Pc, l: List<JSONObject>) {
        val new = synchronized(p) { val n = l.filter { it.long("t") > p.alertAt }.sortedBy { it.long("t") }; if (n.isEmpty()) return; p.alertAt = n.last().long("t"); n }; Hub.save()
        val mine = Hub.pcs.toList().filter { it !== p }.map { it.name + ":" }
        // 이 휴대폰 자신의 접속 소식, 이 휴대폰도 지켜보는 PC 의 켜짐 · 꺼짐은 빼고
        val show = new.filter { x -> val k = x.str("key"); !(k.startsWith("login:") && k.endsWith(p.sesId) && p.sesId.isNotEmpty()) && !(k.startsWith("peer:") && mine.any { x.str("title").startsWith(it) }) }
        show.forEach { add(c, p, it.str("level").let { v -> if (v == "bad" || v == "warn") v else "info" }, clean(it.str("title"), 200), clean(it.str("body"), 600), it.long("t")) }
    }
    fun turn(c: Context, p: Pc, w: Turn, was: Seen) {
        val n = p.name; val gone = Hub.now - was.since; val d = Fmt.dur(gone)
        val (title, body) = when (w) {
            Turn.OFF -> t("$n: 꺼졌습니다", "$n was turned off") to t("끄기 전에 알려 왔습니다.", "It said so before going down.")
            Turn.SILENT -> t("$n: 대답이 없습니다", "$n does not answer") to t("꺼졌거나 그 PC 의 네트워크가 끊겼습니다. 휴대폰에서는 둘을 구별할 수 없습니다.", "It is off or its network is down. The two cannot be told apart from the phone.")
            Turn.RESTART -> t("$n: 다시 시작됐습니다", "$n restarted") to ""
            Turn.ON -> t("$n: 켜졌습니다", "$n is on") to if (gone in 60..2_592_000) t("$d 만입니다.", "After $d.") else ""
            Turn.SLEEP -> t("$n: 절전에 들어갔습니다", "$n went to sleep") to ""
            Turn.WAKE -> t("$n: 절전에서 깨어났습니다", "$n woke up") to ""
            Turn.BACK -> t("$n: 다시 연결됐습니다", "$n is reachable again") to if (was.st == St.SILENT) t("꺼지지 않았고 연결만 끊겼던 것입니다.", "It was on all along. Only the connection was lost.") else ""
            Turn.APP -> t("$n: RackUp 이 꺼져 있습니다", "$n: RackUp is closed") to t("PC 는 켜져 있습니다.", "The PC itself is on.")
            Turn.CERT -> t("$n: 인증서가 바뀌었습니다", "$n: the certificate changed") to t("다른 PC 이거나 누군가 끼어든 것일 수 있어 연결하지 않았습니다.", "It may be another PC or someone in between. Not connected.")
        }
        add(c, p, if (w == Turn.CERT) "bad" else "power", title, body, Hub.now)
    }
    private fun add(c: Context, p: Pc, level: String, title: String, body: String, at: Long) {
        synchronized(this) { list.add(0, Note(p.id, p.name, at, level, title, body)); while (list.size > 200) list.removeAt(list.size - 1); fresh++; save() }
        if (p.tell && Prefs.bell && (level != "info" || Prefs.minor)) show(c, p, level, title, body)
    }
    private fun show(c: Context, p: Pc, level: String, title: String, body: String) {
        if (!allowed(c)) return; val i = Intent(c, MainActivity::class.java).putExtra("pc", p.id).putExtra("alerts", true).setAction("n" + title.hashCode()).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        val text = body.ifEmpty { p.name }
        val n = Notification.Builder(c, level).setSmallIcon(Icon.createWithResource(c, R.drawable.ic_stat)).setContentTitle(title).setContentText(text).setStyle(Notification.BigTextStyle().bigText(text)).setSubText(if (title.startsWith(p.name)) null else p.name).setAutoCancel(true).setShowWhen(true).setGroup(p.id)
            // 잠금 화면에는 PC 이름과 내용을 감춤 (Android 의 '민감한 내용 숨기기'를 따름)
            .setVisibility(Notification.VISIBILITY_PRIVATE).setPublicVersion(Notification.Builder(c, level).setSmallIcon(R.drawable.ic_stat).setContentTitle(t("PC 소식이 있습니다", "News from a PC")).build())
            .setContentIntent(PendingIntent.getActivity(c, title.hashCode(), i, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)).build()
        // 같은 일(같은 제목)은 하나로 바뀜
        runCatching { c.getSystemService(NotificationManager::class.java).notify(p.id + title.replace(Regex("\\d+"), ""), 1, n) }
    }
    private fun save() { val a = JSONArray(); list.toList().forEach { a.put(it.json()) }; keep.write(a) }
    fun clear() { synchronized(this) { list.clear(); save() } }
    fun forget(pc: String) { synchronized(this) { list.removeAll { it.pc == pc }; save() } }
}
