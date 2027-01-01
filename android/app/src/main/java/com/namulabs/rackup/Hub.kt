// 모든 PC 와의 연결: 주소 고르기 · 접속(기억한 기기) · 켜짐 지켜보기 · 실시간 통로.
//   화면이 떠 있는 동안에는 PC 마다 /api/watch 하나를 걸어 두고, 켜져 있으면 /ws/live 를 이어 둠. 화면을 떠나면 모두 닫음 (백그라운드 확인은 CheckJob)
package com.namulabs.rackup

import android.annotation.SuppressLint
import android.content.Context
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import androidx.compose.runtime.*
import com.namulabs.rackup.core.*
import kotlinx.coroutines.*
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.sync.withLock
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import org.json.JSONArray
import org.json.JSONObject
import java.net.InetAddress

@SuppressLint("StaticFieldLeak")
object Hub {
    val io = CoroutineScope(SupervisorJob() + Dispatchers.IO + CoroutineExceptionHandler { _, e -> Log.add("hub: ${e.javaClass.simpleName} ${e.message}") })
    val pcs = mutableStateListOf<Pc>(); private lateinit var ctx: Context; private lateinit var keep: Keep
    /** 화면이 떠 있음 */
    @Volatile var fore = false; private set
    private val loops = HashMap<String, Job>(); private val pokes = HashMap<String, Channel<Unit>>(); private val lives = HashMap<String, Live>()

    fun init(c: Context) { ctx = c.applicationContext; keep = Keep(ctx, "pcs.json"); if (pcs.isEmpty()) keep.read().objs().forEach { runCatching { pcs += Pc.of(it) } } }
    fun save() { val a = JSONArray(); synchronized(this) { pcs.toList().forEach { a.put(it.json()) } }; keep.write(a) }
    fun get(id: String?) = pcs.toList().firstOrNull { it.id == id }
    val now get() = System.currentTimeMillis() / 1000

    // ── 더하기 · 지우기 ──
    fun add(p: Pc) { pcs.removeAll { it.id == p.id }; pcs += p; save(); if (fore) follow(p); CheckJob.plan(ctx); Faces.refresh(ctx) }
    fun remove(p: Pc, tellPc: Boolean = true) {
        unfollow(p); val a = p.addr; val s = p.ses; val dev = p.device; pcs.remove(p); save(); Bell.forget(p.id); CheckJob.plan(ctx); Faces.refresh(ctx)
        // PC 의 기기 목록에서도 지움 (꺼져 있으면 PC 에서 지워야 함)
        if (tellPc && p.on && dev.isNotEmpty()) io.launch { runCatching { val x = s.ifEmpty { Rack.post(a, p.fp, "/api/auth/device", obj("device" to dev)).str("session") }; Rack.post(a, p.fp, "/api/auth/logout", obj("forget" to true), x) } }
    }

    // ── 화면이 떠 있는 동안 ──
    fun start() { if (fore) return; fore = true; pcs.toList().forEach { follow(it) } }
    fun stop() { if (!fore) return; fore = false; pcs.toList().forEach { unfollow(it) }; save(); Faces.refresh(ctx) }
    fun poke(p: Pc) { synchronized(loops) { pokes[p.id] }?.trySend(Unit); if (!fore) io.launch { check(p) } }
    private fun follow(p: Pc) = synchronized(loops) { if (loops[p.id]?.isActive == true) return@synchronized; val ch = Channel<Unit>(Channel.CONFLATED); pokes[p.id] = ch; loops[p.id] = io.launch { loop(p, ch) } }
    private fun unfollow(p: Pc) { synchronized(loops) { loops.remove(p.id)?.cancel(); pokes.remove(p.id) }; synchronized(lives) { lives.remove(p.id) }?.close() }
    private suspend fun nap(ch: Channel<Unit>, ms: Long) { withTimeoutOrNull(ms) { ch.receive() } }

    private suspend fun loop(p: Pc, ch: Channel<Unit>) {
        var n = -1; var miss = 0
        while (currentCoroutineContext().isActive) {
            if (p.addr.isEmpty() || miss > 0) {
                val bad = find(p)
                if (bad != null) {
                    miss++; if (miss < 3 && p.seen.st == St.ON && bad == Probe.Silent) { nap(ch, 1500); continue }
                    drop(p); turn(p, bad); nap(ch, if (miss < 40) 7000 else 20000); continue
                }
                miss = 0; n = -1
            }
            try {
                val o = Rack.wait(p.addr, p.fp, "/api/watch?n=$n", 40); n = o.int("n"); val going = o.strOrNull("going"); turn(p, Probe.Ok(o.long("boot"), going)); if (going == null) up(p) else nap(ch, 1200)
            } catch (e: RackFail) {
                when (e.code) {
                    // 지켜보기를 꺼 둔 PC: 대답하는지만 봄
                    "off", "login", "no_op", "net_off" -> { turn(p, Probe.Ok(0, null)); up(p); nap(ch, 20000); n = -1; if (runCatching { Rack.known(p.addr, p.fp) }.isFailure) miss = 1 }
                    "busy" -> nap(ch, 8000)
                    else -> { miss = 1; nap(ch, 300) }
                }
            }
        }
    }
    /** 답하는 주소를 고름. 찾으면 null, 못 찾으면 까닭 */
    private suspend fun find(p: Pc): Probe? = coroutineScope {
        if (!online()) return@coroutineScope Probe.Away
        val all = (listOf(p.addr) + p.addrs).filter { it.isNotEmpty() }.distinct(); val got = Channel<Pair<String, Any>>(all.size)
        val js = all.map { a -> launch(Dispatchers.IO) { got.send(a to (runCatching { Rack.known(a, p.fp) }.getOrElse { Rack.map(it) })) } }
        val bad = ArrayList<String>(); repeat(all.size) { val (a, r) = got.receive(); if (r is JSONObject) { js.forEach { it.cancel() }; if (p.addr != a) { p.addr = a; synchronized(lives) { lives.remove(p.id) }?.close() }; p.win = r.optBoolean("win", true); r.str("version").let { if (it.isNotEmpty()) p.ver = clean(it, 20) }; return@coroutineScope null }; bad += (r as RackFail).code }
        // 답은 왔는데 RackUp 이 거절한 것(너무 잦은 물음 등)도 켜져 있는 것
        if (bad.any { it == "busy" }) null else if ("refused" in bad) Probe.Refused else if ("cert" in bad) Probe.Cert else if (away(p)) Probe.Away else Probe.Silent
    }
    private fun turn(p: Pc, r: Probe) {
        val was = p.seen; val (v, w) = Judge.next(was, r, now); if (v != was) p.seen = v; if (w != null) Bell.turn(ctx, p, w, was)
        if (v.st != was.st || v.boot != was.boot) { Log.add("pc ${p.id.take(4)}: ${was.st} > ${v.st}"); save(); Faces.refresh(ctx) }
    }
    private fun drop(p: Pc) { synchronized(lives) { lives.remove(p.id) }?.close(); p.stats = null; p.procs = null }

    // ── 휴대폰의 네트워크 ──
    private val cm get() = ctx.getSystemService(ConnectivityManager::class.java)
    fun online() = cm.activeNetwork != null
    /** 그 PC 의 주소가 모두 이 휴대폰이 지금 있는 네트워크 밖인지 (밖이면 꺼진 것이 아니라 모르는 것) */
    private fun away(p: Pc): Boolean {
        @Suppress("DEPRECATION") val nets = cm.allNetworks.mapNotNull { n -> cm.getLinkProperties(n) to (cm.getNetworkCapabilities(n)?.hasTransport(NetworkCapabilities.TRANSPORT_VPN) == true) }
        return p.addrs.isNotEmpty() && p.addrs.all { a -> if (Addr.vpn(a)) nets.none { it.second } else if (!Addr.lan(a)) false else { val ip = runCatching { InetAddress.getByName(Addr.host(a)).address }.getOrNull(); ip != null && nets.none { (l, v) -> v || l?.linkAddresses?.any { same(it.address.address, ip, it.prefixLength) } == true } } }
    }
    private fun same(a: ByteArray, b: ByteArray, bits: Int): Boolean { if (a.size != b.size || bits <= 0) return false; for (i in 0 until bits) if ((a[i / 8].toInt() xor b[i / 8].toInt()) shr (7 - i % 8) and 1 != 0) return false; return true }

    // ── 접속 · 묻기 ──
    /** 화면에 보여 줄 접속 하나를 등록 정보에 반영 */
    fun apply(p: Pc, o: JSONObject) {
        val me = o.optJSONObject("me") ?: return; p.me = me; p.sesId = me.str("id"); p.role = me.str("role"); p.trust = me.str("trust").ifEmpty { "once" }; p.term = me.yes("term"); p.files = me.yes("files"); p.apps = me.yes("apps"); p.off = me.objs("modules").filter { !it.yes("on") }.map { it.str("id") }.toSet(); p.lost = false
    }
    private suspend fun session(p: Pc, stale: String? = null): String = p.lock.withLock {
        if (p.ses.isNotEmpty() && p.ses != stale) return@withLock p.ses
        p.unlock(); if (p.device.isEmpty()) { if (p.sealed.isNotEmpty()) throw RackFail("net", t("휴대폰의 키 저장소가 아직 열리지 않았습니다. 잠시 뒤에 다시 하세요.", "The phone's key store is not ready yet. Try again in a moment.")); p.ses = ""; p.lost = true; save(); throw gone() }
        val o = try { Rack.post(p.addr, p.fp, "/api/auth/device", obj("device" to p.device)) } catch (e: RackFail) { if (e.code == "login") { p.forget(); p.lost = true; save(); throw gone() }; throw e }
        p.ses = o.str("session"); apply(p, o); save(); io.launch { runCatching { learn(p) } }; p.ses
    }
    private fun gone() = RackFail("unlinked", t("이 휴대폰의 연결이 끝났습니다. PC 와 다시 짝지어 주세요.", "This phone is no longer linked. Pair it with the PC again."))
    /** PC 에 일 하나를 물음. 접속이 끝났으면 한 번만 다시 들어감 (그때는 아직 아무 일도 하지 않은 것) */
    suspend fun ask(p: Pc, op: String, args: JSONObject = JSONObject()): Any? = withContext(Dispatchers.IO) { with(p) { use(p) { s -> Rack.post(addr, fp, "/api/op/$op", args, s).opt("data").takeIf { it != JSONObject.NULL } } } }
    suspend fun askObj(p: Pc, op: String, args: JSONObject = JSONObject()) = ask(p, op, args) as? JSONObject ?: JSONObject()
    suspend fun askList(p: Pc, op: String, args: JSONObject = JSONObject()) = (ask(p, op, args) as? JSONArray).objs()
    suspend fun <T> use(p: Pc, f: (String) -> T): T = withContext(Dispatchers.IO) {
        if (p.addr.isEmpty()) find(p)?.let { throw RackFail("net", t("PC 에 닿지 않습니다.", "The PC cannot be reached.")) }
        val s = session(p); try { f(s) } catch (e: RackFail) {
            when (e.code) { "login" -> f(session(p, s)); "no_op" -> throw RackFail("old", t("그 PC 의 RackUp 이 오래된 버전입니다. PC 를 먼저 업데이트하세요.", "RackUp on that PC is older. Update the PC first.")); "net", "refused" -> { poke(p); throw e }; else -> throw e }
        }
    }
    /** 깨우기에 쓸 랜카드 주소를 켜져 있을 때 알아 둠 */
    private suspend fun learn(p: Pc) {
        val l = askList(p, "net.ifaces").filter { it.yes("up") && it.str("mac").length >= 12 && it.str("type") != "vpn" }; val h = p.addrs.map { Addr.host(it) }
        val m = l.sortedByDescending { x -> (if (x.strs("ips").any { it.substringBefore('/') in h }) 2 else 0) + (if (x.strs("gw").isNotEmpty()) 1 else 0) }.filter { x -> x.strs("gw").isNotEmpty() || x.strs("ips").any { it.substringBefore('/') in h } }.map { it.str("mac") }.distinct().take(3)
        if (m.isNotEmpty() && m != p.macs) { p.macs = m; save() }
    }

    // ── 실시간 ──
    private fun up(p: Pc) { if (!fore || !p.linked || p.lost) return; synchronized(lives) { if (lives[p.id]?.alive != true) lives[p.id] = Live(p).also { it.open() } } }
    /** 보고 있는 화면이 바라는 것 (stats · procs) */
    private val wants = HashMap<String, HashMap<String, Int>>()
    fun want(p: Pc, what: String, on: Boolean) { synchronized(wants) { val m = wants.getOrPut(p.id) { HashMap() }; m[what] = ((m[what] ?: 0) + if (on) 1 else -1).coerceAtLeast(0) }; synchronized(lives) { lives[p.id] }?.sub() }
    private fun wanted(p: Pc) = synchronized(wants) { wants[p.id]?.filter { it.value > 0 }?.keys?.toList() ?: emptyList() }

    private class Live(val p: Pc) {
        private var job: Job? = null; @Volatile private var ws: WebSocket? = null; val alive get() = job?.isActive == true
        fun open() {
            job = io.launch {
                var wait = 1000L; var stale: String? = null; launch { runCatching { fresh() }; runCatching { Bell.pull(ctx, p) }; runCatching { seed() }; if (p.macs.isEmpty()) runCatching { learn(p) } }
                while (isActive && p.on && !p.lost) {
                    val s = try { session(p, stale) } catch (e: RackFail) { if (e.code == "unlinked" || e.code == "net") break; delay(wait); wait = (wait * 2).coerceAtMost(30000); continue }
                    val end = CompletableDeferred<Int>(); val at = now
                    ws = Rack.ws(p.addr, p.fp, "/ws/live", s, object : WebSocketListener() {
                        override fun onOpen(webSocket: WebSocket, response: Response) { p.live = true; webSocket.send(obj("sub" to wanted(p)).toString()) }
                        override fun onMessage(webSocket: WebSocket, text: String) { runCatching { JSONObject(text) }.getOrNull()?.let { runCatching { take(it) }.onFailure { e -> Log.add("live: ${e.message}") } } }
                        override fun onClosing(webSocket: WebSocket, code: Int, reason: String) { webSocket.close(1000, null); end.complete(code) }
                        override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) { end.complete(response?.code ?: 0) }
                    })
                    val c = try { end.await() } finally { ws?.cancel(); p.live = false; p.stats = null; p.procs = null; synchronized(p.procMap) { p.procMap.clear() } }
                    stale = if (c == 401 || c == 4401) s else null; if (now - at > 20) wait = 1000; delay(wait); wait = (wait * 2).coerceAtMost(30000)
                }
            }
        }
        /** 연 순간 그래프가 비어 있지 않게 지난 10분을 먼저 채움 */
        private suspend fun seed() { val q = askObj(p, "sys.history", obj("range" to "10m", "keys" to listOf("cpu", "mem"))).optJSONObject("series") ?: return; withContext(Dispatchers.Main) { for ((k, l) in listOf("cpu" to p.cpu, "mem" to p.mem)) if (l.size < 30) { val old = q.optJSONArray(k).nums().filterNotNull().takeLast(90 - l.size).map { it.toFloat() }; l.addAll(0, old) } } }
        fun sub() { ws?.send(obj("sub" to wanted(p)).toString()) }
        fun close() { ws?.close(1000, null); job?.cancel() }
        private fun take(o: JSONObject) {
            val d = o.optJSONObject("data")
            when (o.str("ev")) {
                "stats" -> if (d != null) { p.stats = d; p.statsAt = now; fun push(l: MutableList<Float>, v: Double) { l += v.toFloat(); while (l.size > 90) l.removeAt(0) }; push(p.cpu, d.optJSONObject("cpu")?.dbl("pct") ?: 0.0); push(p.mem, d.optJSONObject("mem")?.dbl("pct") ?: 0.0); Faces.stats(ctx, p, d) }
                "procs" -> synchronized(p.procMap) {
                    if (p.procs == null) p.procMap.clear()
                    o.optJSONArray("gone")?.let { g -> for (i in 0 until g.length()) p.procMap.remove(g.optInt(i)) }; o.objs("add").forEach { val x = Proc.of(it); p.procMap[x.pid] = x }
                    o.optJSONArray("dyn")?.let { a -> for (i in 0 until a.length()) { val r = a.optJSONArray(i) ?: continue; val x = p.procMap[r.optInt(0)] ?: continue; p.procMap[x.pid] = x.copy(cpu = r.optDouble(1, 0.0), mem = r.optLong(2), io = r.optLong(3), threads = r.optInt(4), gpu = r.optDouble(6, 0.0)) } }
                    p.procs = p.procMap.values.toList()
                }
                "alert" -> if (d != null) Bell.got(ctx, p, listOf(d))
                "power" -> p.powerTurn++
                // PC 에서 포트를 바꿈: 등록한 주소도 함께 바꾸지 않으면 다시는 닿지 못함
                "moving" -> d?.int("port")?.takeIf { it in 1024..65535 }?.let { moved(it) }
                "now" -> p.nowTurn++
                "prog" -> p.progTurn++
                "auto" -> p.autoTurn++
                "care" -> p.careTurn++
                "spot" -> p.spotTurn++
                "alerts" -> p.noteTurn++
                "mem" -> p.memTurn++
                "host" -> io.launch { runCatching { fresh() } }
            }
        }
        private fun moved(n: Int) {
            val was = p.addr; if (was.isEmpty()) return; val old = was.substringAfterLast(':'); fun to(a: String) = a.substringBeforeLast(':') + ":" + n
            p.addrs = p.addrs.map { if (it.substringAfterLast(':') == old) to(it) else it }.distinct(); p.addr = to(was); Log.add("pc ${p.id.take(4)}: port $n"); save()
        }
        /** 판과 허락받은 것을 다시 읽음 (앱을 닫아 둔 사이 PC 가 업데이트됐거나 권한이 바뀌었을 수 있음) */
        private suspend fun fresh() { val h = send(p); val v = clean(h.str("version"), 20); val old = p.ver; if (v.isNotEmpty()) p.ver = v; if (h.has("me")) apply(p, h); if (h.has("me") || old != v) save() }
        private suspend fun send(p: Pc) = use(p) { s -> Rack.send(Rack.client(p.fp), Rack.req(p.addr, "/api/hello", s)) }
    }

    // ── 백그라운드에서 한 번 확인 ──
    suspend fun check(p: Pc) {
        var bad = find(p); if (bad == Probe.Silent && p.seen.st == St.ON) { delay(2500); bad = find(p) }
        if (bad != null) { turn(p, bad); return }
        try { val o = Rack.wait(p.addr, p.fp, "/api/watch?n=-1", 12); turn(p, Probe.Ok(o.long("boot"), o.strOrNull("going"))) } catch (e: RackFail) { if (e.code == "off" || e.code == "login" || e.code == "busy") turn(p, Probe.Ok(0, null)) else { turn(p, if (e.code == "cert") Probe.Cert else Probe.Silent); return } }
        // 횟수를 정해 둔 연결은 확인하느라 횟수를 쓰지 않게, 열려 있는 접속으로만
        if (p.linked && !p.lost && (p.trust == "always" || p.ses.isNotEmpty() && p.trust != "multi")) runCatching { Bell.pull(ctx, p); Faces.stats(ctx, p, askObj(p, "sys.stats")) }.onFailure { Log.add("check: ${it.message}") }
    }

    // ── 깨우기 ──
    /** 휴대폰에서 직접 + 켜져 있는 다른 PC 를 거쳐. 보낸 곳의 수 */
    suspend fun wake(p: Pc): Int = withContext(Dispatchers.IO) {
        if (p.macs.isEmpty()) throw RackFail("mac", t("이 PC 의 랜카드 주소를 아직 모릅니다. PC 가 켜져 있을 때 한 번 연결하면 저절로 알게 됩니다.", "This PC's network card address is not known yet. It is learned the next time you connect while the PC is on."))
        var n = 0; val nets = cm.activeNetwork?.let { cm.getLinkProperties(it) }?.linkAddresses.orEmpty().mapNotNull { a -> Wol.broadcast(a.address.address, a.prefixLength) }
        for (m in p.macs) if (runCatching { Wol.send(m, nets) }.getOrDefault(false)) n++
        val by = pcs.toList().filter { it !== p && it.on && it.operate && !it.lost && it.has("network") }
        val sent = by.map { o -> async { p.macs.count { m -> runCatching { ask(o, "net.wol", obj("mac" to m)) }.isSuccess } > 0 } }.awaitAll().count { it }
        Log.add("wake: direct=$n via=$sent"); poke(p); if (n > 0) n = 1; if (n + sent == 0) throw RackFail("wake", t("깨우는 신호를 보내지 못했습니다. PC 와 같은 Wi-Fi 에 연결하거나, 같은 곳의 다른 PC 를 켜 두세요.", "The wake signal could not be sent. Join the PC's Wi-Fi, or keep another PC at the same place on.")); n + sent
    }
}
