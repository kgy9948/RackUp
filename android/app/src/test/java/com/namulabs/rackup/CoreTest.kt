package com.namulabs.rackup

import com.namulabs.rackup.core.*
import org.junit.Assert.*
import org.junit.Test

class CoreTest {
    @Test fun address() {
        assertEquals("192.168.0.10:47600", Addr.parse(" https://192.168.0.10/ ")); assertEquals("192.168.0.10:5000", Addr.parse("192.168.0.10:5000")); assertEquals("my-pc.local:47600", Addr.parse("my-pc.local")); assertEquals("[fe80::1]:47600", Addr.parse("fe80::1")); assertEquals("[fe80::1]:5", Addr.parse("[fe80::1]:5"))
        for (b in listOf("", " ", "a b", "x@y", "1.2.3", "1.2.3.999", "300.1.1.1", "h:0", "h:70000", "h:", "h:x", null)) assertNull("$b", Addr.parse(b))
        assertTrue(Addr.lan("10.0.2.2:1")); assertTrue(Addr.lan("172.31.0.1:1")); assertFalse(Addr.lan("172.32.0.1:1")); assertFalse(Addr.lan("100.64.0.1:1")); assertTrue(Addr.vpn("100.101.102.103:47600")); assertFalse(Addr.vpn("100.128.0.1:1")); assertEquals("fe80::1", Addr.host("[fe80::1]:5"))
    }
    @Test fun link() {
        val fp = "ab".repeat(32); val l = PairLink.parse("rackup://pair?h=192.168.0.24%3A47600%2C100.101.102.103%3A47600,bad@x&fp=$fp&pin=012345&n=%EB%82%98%EB%AC%B4%20PC%0A&c=XYZ")!!
        assertEquals(listOf("192.168.0.24:47600", "100.101.102.103:47600"), l.hosts); assertEquals(fp.uppercase(), l.fp); assertEquals("012345", l.pin); assertEquals("나무 PC", l.name); assertEquals("XYZ", l.code)
        assertNull(PairLink.parse("rackup://pair?h=1.2.3.4&fp=abcd")); assertNull(PairLink.parse("https://pair?fp=$fp")); assertNotNull(PairLink.parse("rackup://pair?h=&fp=$fp&pin=&n=")); assertFalse(clean("a\u202Eb\nc", 9).contains('\u202E')); assertEquals("abc", clean("a\u202Eb\nc", 9))
    }
    @Test fun fingerprint() { assertEquals("E3B0C442", Fp.of(ByteArray(0)).take(8)); assertEquals(64, Fp.norm(Fp.pretty("ab".repeat(32))).length) }
    @Test fun wake() {
        val m = Wol.mac("02:00:5E:10:20:30")!!; val p = Wol.packet(m); assertEquals(102, p.size); assertTrue((0..5).all { p[it] == (-1).toByte() }); assertTrue((0 until 16).all { i -> (0..5).all { p[6 + i * 6 + it] == m[it] } }); assertNull(Wol.mac("02:00")); 
        assertEquals("192.168.0.255", Wol.broadcast(byteArrayOf(192.toByte(), 168.toByte(), 0, 24), 24)!!.hostAddress); assertEquals("10.0.3.255", Wol.broadcast(byteArrayOf(10, 0, 2, 15), 23)!!.hostAddress); assertNull(Wol.broadcast(byteArrayOf(127, 0, 0, 1), 8)); assertNull(Wol.broadcast(ByteArray(16), 64))
    }
    private var v = Seen(); private var now = 1000L
    private fun go(p: Probe, dt: Long = 10): Turn? { now += dt; val (n, t) = Judge.next(v, p, now); v = n; return t }
    @Test fun offTold() { assertNull(go(Probe.Ok(500, null))); assertEquals(St.ON, v.st); assertNull(go(Probe.Ok(500, "shutdown"))); assertEquals(St.STOPPING, v.st); val s = v.since; assertEquals(Turn.OFF, go(Probe.Silent)); assertEquals(St.OFF, v.st); assertEquals(s, v.since); assertNull(go(Probe.Silent)); assertEquals(Turn.ON, go(Probe.Ok(9000, null), 8000)); assertNull(v.said) }
    @Test fun restart() { go(Probe.Ok(500, null)); go(Probe.Ok(500, "restart")); assertNull(go(Probe.Silent)); assertEquals(St.RESTARTING, v.st); assertEquals(Turn.RESTART, go(Probe.Ok(1100, null))); go(Probe.Ok(1100, "restart")); assertEquals(Turn.SILENT, go(Probe.Silent, 1000)); assertEquals(St.SILENT, v.st) }
    @Test fun sleep() { go(Probe.Ok(500, null)); assertEquals(Turn.SLEEP, go(Probe.Ok(500, "sleep"))); assertNull(go(Probe.Silent)); assertEquals(St.SLEEP, v.st); assertEquals(Turn.WAKE, go(Probe.Ok(500, null))) }
    @Test fun silentAndBack() { go(Probe.Ok(500, null)); assertEquals(Turn.SILENT, go(Probe.Silent)); assertNull(go(Probe.Silent)); assertEquals(Turn.BACK, go(Probe.Ok(500, null))); assertEquals(Turn.SILENT, go(Probe.Silent)); assertEquals(Turn.RESTART, go(Probe.Ok(1050, null))) }
    @Test fun away() { go(Probe.Ok(500, null)); assertNull(go(Probe.Away)); assertEquals(St.AWAY, v.st); assertNull(go(Probe.Ok(500, null))); assertNull(go(Probe.Away)); assertEquals(Turn.RESTART, go(Probe.Ok(1400, null), 900)) }
    @Test fun firstLookIsNoNews() { assertNull(go(Probe.Silent)); assertEquals(St.SILENT, v.st); v = Seen(); assertNull(go(Probe.Refused)); assertEquals(St.APP, v.st); v = Seen(); assertNull(go(Probe.Ok(1, "sleep"))) }
    @Test fun appAndCert() { go(Probe.Ok(500, null)); assertEquals(Turn.APP, go(Probe.Refused)); assertNull(go(Probe.Refused)); assertNull(go(Probe.Ok(500, null))); assertEquals(Turn.APP, go(Probe.Ok(500, "app"))); assertNull(go(Probe.Refused)); go(Probe.Ok(500, null)); assertEquals(Turn.CERT, go(Probe.Cert)); assertNull(go(Probe.Cert)); assertNull(go(Probe.Ok(500, null))) }
    @Test fun json() { val o = org.json.JSONObject("""{"a":null,"b":"x","n":[1,null,2.5],"s":["p",null]}"""); assertEquals("", o.str("a")); assertNull(o.strOrNull("a")); assertEquals(listOf(1.0, null, 2.5), o.optJSONArray("n").nums()); assertEquals(listOf("p"), o.strs("s")); assertFalse(o.yes("zz")); assertNull(o.dblOrNull("a")) }
    @Test fun masks() { val s = Log.redact("to 192.168.0.24 a@b.co tok e_od_jp-0VUam3qud9ygEQbeQ2dn0lyTVSUkt16D08I pin 123456 C:\\Users\\someone\\x"); for (x in listOf("192.168", "a@b", "0VUam", "123456", "someone")) assertFalse(x, x in s) }
    @Test fun sizes() { assertEquals("999 B", Fmt.size(999)); assertEquals("1 KB", Fmt.size(1024)); assertEquals("1.5 MB", Fmt.size(1572864)); assertEquals("214 GB", Fmt.size(214L shl 30)) }
    @Test fun days() { val s = com.namulabs.rackup.ui.segments(listOf(10L to "on", 50L to "sleep", 70L to "wake", 90L to "lost", 95L to "on"), 100); assertEquals(listOf("on 10 50", "sleep 50 70", "on 70 90", "on 95 100"), s.map { "${it.kind} ${it.a} ${it.b}" }) }

    // ── 터미널 ──
    private fun vt(s: String, c: Int = 10, r: Int = 4) = Vt(c, r).also { it.feed(s.toByteArray()) }
    private fun Vt.all() = screen.joinToString("|") { it.text() }
    @Test fun vtText() { assertEquals("ab|cd||", vt("ab\r\ncd").all()); assertEquals("abcdefghij|kl||", vt("abcdefghijkl").all()); assertEquals("한글|||", vt("한글").all()); assertEquals(4, vt("한글").x); assertEquals("123456789|한||", vt("123456789한").all()); assertEquals("Xb|||", vt("ab\rX").all()) }
    @Test fun vtSplitUtf8() { val v = Vt(10, 2); "가나".toByteArray().forEach { v.feed(byteArrayOf(it)) }; assertEquals("가나|", v.all()) }
    @Test fun vtMoves() { assertEquals("|  x||", vt("\u001b[2;3Hx").all()); assertEquals("a|||", vt("abc\u001b[1;2H\u001b[K").all()); assertEquals("|||", vt("abc\u001b[2J").all()); assertEquals("ac|||", vt("abc\u001b[2G\u001b[P").all()); assertEquals("a bc|||", vt("abc\u001b[2G\u001b[@").all()); assertEquals("b|c||", vt("a\r\nb\r\nc\u001b[1;1H\u001b[M").all()); assertEquals("|a|b|", vt("a\r\nb\u001b[1;1H\u001b[L").all()) }
    @Test fun vtScroll() { val v = vt("1\r\n2\r\n3\r\n4\r\n5"); assertEquals("2|3|4|5", v.all()); assertEquals("1", v.back.single().text()); val w = vt("1\r\n2\r\n3\r\n4\u001b[2;3r\u001b[3;1H\n"); assertEquals("1|3||4", w.all()); assertEquals(0, w.back.size) }
    @Test fun vtAltAndColour() { val v = vt("hi\u001b[?1049h\u001b[Hvim"); assertEquals("vim|||", v.all()); v.feed("\u001b[?1049l".toByteArray()); assertEquals("hi|||", v.all()); assertEquals(2, v.x); val c = vt("\u001b[1;31;48;5;200mA\u001b[38;2;1;2;3mB\u001b[0mC"); val l = c.screen[0]; assertEquals(1, l.fg[0]); assertEquals(200, l.bg[0]); assertEquals(Vt.BOLD, l.fl[0]); assertEquals(0x1010203, l.fg[1]); assertEquals(-1, l.fg[2]) }
    @Test fun vtTitleReplyResize() { val v = Vt(10, 4); var r = ""; v.reply = { r += it }; v.feed("\u001b]0;title\u0007ab\u001b]2;x\u001b\\c\u001b[6n".toByteArray()); assertEquals("abc|||", v.all()); assertEquals("\u001b[1;4R", r); v.feed("\r\n2\r\n3\r\n4".toByteArray()); v.resize(6, 2); assertEquals("3|4", v.all()); assertEquals(2, v.back.size); v.resize(20, 5); assertEquals(5, v.screen.size); v.feed(ByteArray(5000) { (it * 7 % 256).toByte() }) }
    @Test fun vtNoise() { val r = java.util.Random(4); val v = Vt(20, 6); repeat(300) { val b = ByteArray(200); for (i in b.indices) b[i] = if (r.nextInt(4) == 0) "\u001b[;0123456789HJKLMPX@rABCDmhl?"[r.nextInt(30)].code.toByte() else r.nextInt(256).toByte(); v.feed(b); if (it % 20 == 0) v.resize(5 + r.nextInt(40), 2 + r.nextInt(20)); assertTrue(v.x in 0 until v.cols && v.y in 0 until v.rows) } }
}
