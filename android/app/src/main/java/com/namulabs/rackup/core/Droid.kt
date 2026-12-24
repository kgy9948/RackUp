// 이 기기의 dumpsys 읽기 (Android 의존 없음 → JVM 시험). TaskNow 의 Task.kt · Deep.kt 를 줄여 옮김 (kgy9948/TaskNow)
package com.namulabs.rackup.core

class DProc(val pid: Int, val name: String, val uid: Int, val adj: String, val state: String, val kb: Long = 0, val cpu: Double = 0.0)
/** 앱별로 묶은 것. cat: 0 화면에 보임 · 1 뒤에서 도는 중 · 2 쉬는 중(캐시) · 3 시스템 */
class DGroup(val uid: Int, val cat: Int, val procs: List<DProc>) { val kb = procs.sumOf { it.kb }; val cpu = procs.sumOf { it.cpu } }
/** 마지막 충전 뒤 앱마다 쓴 배터리 (mAh, Android 의 어림값) */
class DPower(val onBattery: Long, val capacity: Double, val mah: Map<Int, Double>)

object Droid {
    private val lruRx = Regex("^\\s+#\\s*\\d+: ([a-z]+)(?:\\+\\s*\\d+)?\\s+([A-Z]+)\\s+\\S+\\s+(\\d+):(\\S+?)/(\\S+)")
    private val cpuRx = Regex("^\\s*([\\d.]+)% (\\d+)/([^:]+):"); private val memRx = Regex("^\\s*([\\d,]+)K: (\\S+) \\(pid (\\d+)")
    private val uidRx = Regex("^\\s+(?:UID|Uid) (\\S+): ([\\d.]+)"); private val durRx = Regex("(\\d+)(ms|d|h|m|s)")

    /** u0a445 · u0a445i46(그 앱이 띄운 격리 프로세스) · u0s1000 · 1000 → uid */
    fun uid(s: String): Int { Regex("^u(\\d+)a(\\d+)").find(s)?.let { return it.groupValues[1].toInt() * 100000 + 10000 + it.groupValues[2].toInt() }; Regex("^u(\\d+)s(\\d+)").find(s)?.let { return it.groupValues[1].toInt() * 100000 + it.groupValues[2].toInt() }; return s.toIntOrNull() ?: -1 }
    fun dur(s: String): Long = durRx.findAll(s).sumOf { m -> m.groupValues[1].toLong() * when (m.groupValues[2]) { "d" -> 86_400_000L; "h" -> 3_600_000L; "m" -> 60_000L; "s" -> 1000L; else -> 1L } }

    /** dumpsys activity lru */
    fun lru(s: String) = s.lineSequence().mapNotNull { l -> lruRx.find(l)?.groupValues?.let { DProc(it[3].toInt(), it[4], uid(it[5]), it[1], it[2]) } }.toList()
    /** dumpsys cpuinfo: pid → % (코어 하나를 다 쓰면 100) */
    fun cpu(s: String): Map<Int, Double> = s.lineSequence().mapNotNull { l -> cpuRx.find(l)?.groupValues?.let { it[2].toInt() to it[1].toDouble() } }.toMap()
    /** dumpsys meminfo: pid → (이름, KB). PSS 가 없으면 RSS */
    fun mem(s: String): Map<Int, Pair<String, Long>> { val out = LinkedHashMap<Int, Pair<String, Long>>(); var on = false
        for (l in s.lineSequence()) { if (l.startsWith("Total PSS by process") || l.startsWith("Total RSS by process") && out.isEmpty()) { on = true; if (l.startsWith("Total PSS")) out.clear(); continue }; if (!on) continue; val m = memRx.find(l)?.groupValues; if (m != null) out[m[3].toInt()] = m[2] to m[1].replace(",", "").toLong() else if (out.isNotEmpty()) on = false }
        return out }
    /** dumpsys batterystats */
    fun power(s: String): DPower? { var on = false; var est = false; var t = 0L; var cap = 0.0; val m = HashMap<Int, Double>()
        for (l in s.lineSequence()) {
            if (l.startsWith("Statistics since last charge")) { on = true; continue }; if (!on) continue; if (l.isNotEmpty() && !l[0].isWhitespace()) break; val x = l.trim()
            if (x.startsWith("Time on battery:")) t = dur(x.substringAfter(':').substringBefore('(')) else if (x.startsWith("Estimated battery capacity:")) cap = x.substringAfter(':').trim().substringBefore(' ').toDoubleOrNull() ?: 0.0
            else if (x.startsWith("Estimated power use")) est = true else if (x.startsWith("All kernel wake locks") || x.startsWith("All partial wake locks")) est = false
            if (est) uidRx.find(l)?.groupValues?.let { g -> val u = uid(g[1]); if (u >= 0) m[u] = (m[u] ?: 0.0) + (g[2].toDoubleOrNull() ?: 0.0) }
        }
        return if (t == 0L && m.isEmpty()) null else DPower(t, cap, m) }

    /** dumpsys 의 adj 종류 → 중요도 (작을수록 중요) */
    fun rank(a: String) = when (a) { "fg", "top", "pers", "sys" -> 0; "vis", "home" -> 1; "prcp", "prcl", "prcm", "percp" -> 2; "svc", "svcb", "svcrst", "bkup", "hvy", "prev", "srv" -> 4; else -> 6 }
    fun groups(l: List<DProc>, cpu: Map<Int, Double>, mem: Map<Int, Pair<String, Long>>): List<DGroup> = l.map { DProc(it.pid, it.name, it.uid, it.adj, it.state, mem[it.pid]?.second ?: 0, cpu[it.pid] ?: 0.0) }.groupBy { it.uid }.map { (u, x) ->
        val best = x.minOf { rank(it.adj) }; DGroup(u, if (u % 100000 < 10000) 3 else if (x.any { it.state == "TOP" || it.adj == "fg" || it.adj == "top" }) 0 else if (best <= 4) 1 else 2, x.sortedByDescending { it.kb }) }
    /** cmd appops query-op … → 패키지 이름들 */
    fun names(s: String): Set<String> = s.lineSequence().map { it.trim() }.filter { Regex("[A-Za-z][\\w]*(\\.[\\w]+)+").matches(it) }.toSet()
    /** 0.9.3 처럼 적힌 판을 견줌 */
    fun atLeast(v: String, min: String): Boolean { val a = v.split('.', '-').map { it.toIntOrNull() ?: 0 }; val b = min.split('.').map { it.toInt() }; for (i in b.indices) { val x = a.getOrElse(i) { 0 }; if (x != b[i]) return x > b[i] }; return true }
}

/** 앱 하나가 정한 동안 쓴 것 (ms · 바이트) */
class DUse(val pkg: String) { var fg = 0L; var back = 0L; var backOff = 0L; var starts = 0; var last = 0L; var wifi = 0L; var mobile = 0L; var backData = 0L; var now = false; internal val iv = ArrayList<LongArray>(); internal var end = Long.MIN_VALUE / 2; val data get() = wifi + mobile }
class DEvent(val type: Int, val pkg: String, val cls: String, val t: Long)
object Uses {
    /** UsageEvents 를 시간으로 바꿈 (TaskNow Usage.collect). 1·2 화면, 19·20 뒤에서 도는 서비스, 15·16 화면 켜짐·꺼짐, 26 전원 꺼짐 */
    fun of(ev: Iterable<DEvent>, from: Long, to: Long, screenOnNow: Boolean): Map<String, DUse> {
        val m = HashMap<String, DUse>(); fun u(p: String): DUse { return m.getOrPut(p) { DUse(p) } }; val open = HashMap<String, Int>(); val at = HashMap<String, Long>(); val seen = HashSet<String>(); val sv = HashMap<String, Long>(); val svSeen = HashSet<String>()
        val scr = ArrayList<LongArray>(); var s0: Long? = null; var sSeen = false
        for (e in ev) { val p = e.pkg; val t = e.t; when (e.type) {
            1 -> { val n = open[p] ?: 0; if (n == 0) { at[p] = t; val a = u(p); if (t - a.end > 5000) a.starts++ }; open[p] = n + 1; seen += p }
            2 -> { val n = open[p] ?: 0; val a = u(p); if (n > 0) { if (n == 1) { a.fg += t - (at[p] ?: t); a.end = t; a.last = t }; open[p] = n - 1 } else if (p !in seen) { a.fg += t - from; a.end = t; a.last = t; seen += p } }
            19 -> { val k = p + "/" + e.cls; sv.putIfAbsent(k, t); svSeen += k }
            20 -> { val k = p + "/" + e.cls; val s = sv.remove(k) ?: if (k !in svSeen) from else null; if (s != null) u(p).iv += longArrayOf(s, t); svSeen += k }
            15 -> { if (s0 == null) s0 = t; sSeen = true }
            16 -> { val s = s0 ?: if (!sSeen) from else null; if (s != null) scr += longArrayOf(s, t); s0 = null; sSeen = true }
            26 -> { for ((k, s) in sv) u(k.substringBefore('/')).iv += longArrayOf(s, t); sv.clear(); for ((k, n) in open) if (n > 0) u(k).fg += t - (at[k] ?: t); open.clear(); s0?.let { scr += longArrayOf(it, t) }; s0 = null }
        } }
        for ((k, s) in sv) u(k.substringBefore('/')).let { it.iv += longArrayOf(s, to); it.now = true }; for ((k, n) in open) if (n > 0) u(k).let { it.fg += to - (at[k] ?: to); it.last = to }
        s0?.let { scr += longArrayOf(it, to) }; if (!sSeen && screenOnNow) scr += longArrayOf(from, to)
        for (a in m.values) { val iv = merge(a.iv); a.back = iv.sumOf { it[1] - it[0] }; a.backOff = (a.back - iv.sumOf { x -> scr.sumOf { s -> (minOf(x[1], s[1]) - maxOf(x[0], s[0])).coerceAtLeast(0) } }).coerceAtLeast(0) }
        return m
    }
    private fun merge(iv: List<LongArray>): List<LongArray> { val out = ArrayList<LongArray>(); for (x in iv.sortedBy { it[0] }) { val c = out.lastOrNull(); if (c != null && x[0] <= c[1]) c[1] = maxOf(c[1], x[1]) else out += x.copyOf() }; return out }
}
