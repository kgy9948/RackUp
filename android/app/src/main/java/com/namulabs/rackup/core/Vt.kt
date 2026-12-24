// 터미널 화면(VT) 계산: 글자 · 색 · 커서 · 스크롤 구역 · 다른 화면. 그리기와 연결은 TermPage. Android 코드 없음
package com.namulabs.rackup.core

/** 색: -1 = 기본 · 0~255 = 팔레트 · 0x1000000 이상 = RGB */
class VLine(n: Int) { var ch = IntArray(n) { 32 }; var fg = IntArray(n) { -1 }; var bg = IntArray(n) { -1 }; var fl = IntArray(n)
    fun wipe(a: Int, b: Int, bgc: Int) { for (i in a.coerceAtLeast(0) until b.coerceAtMost(ch.size)) { ch[i] = 32; fg[i] = -1; bg[i] = bgc; fl[i] = 0 } }
    fun fit(n: Int) { if (n == ch.size) return; val o = ch.size; ch = ch.copyOf(n); fg = fg.copyOf(n); bg = bg.copyOf(n); fl = fl.copyOf(n); for (i in o until n) { ch[i] = 32; fg[i] = -1; bg[i] = -1 } }
    fun text() = StringBuilder().apply { ch.forEach { if (it != 0) appendCodePoint(it) } }.toString().trimEnd()
}
class Vt(var cols: Int, var rows: Int) {
    companion object { const val BOLD = 1; const val DIM = 2; const val ITALIC = 4; const val UNDER = 8; const val INVERSE = 16; const val KEEP = 2000
        fun wide(c: Int) = c in 0x1100..0x115F || c in 0x2E80..0xA4CF && c != 0x303F || c in 0xAC00..0xD7A3 || c in 0xF900..0xFAFF || c in 0xFE30..0xFE6F || c in 0xFF00..0xFF60 || c in 0xFFE0..0xFFE6 || c in 0x1F300..0x1F64F || c in 0x1F900..0x1F9FF || c in 0x20000..0x3FFFD
        fun zero(c: Int) = c in 0x0300..0x036F || c in 0x200B..0x200F || c in 0xFE00..0xFE0F || c == 0x20E3 || c == 0xFEFF }
    private var main = Array(rows) { VLine(cols) }; private var alt: Array<VLine>? = null; private var onAlt = false
    val back = ArrayDeque<VLine>(); var x = 0; private set; var y = 0; private set; var cursor = true; private set; var appKeys = false; private set; var paste = false; private set
    private var fg = -1; private var bg = -1; private var fl = 0; private var top = 0; private var bot = rows - 1; private var sx = 0; private var sy = 0; private var sfg = -1; private var sbg = -1; private var sfl = 0; private var wrap = false
    /** 화면이 물은 것에 대한 답 (커서 위치 등) */
    var reply: (String) -> Unit = {}
    val screen get() = if (onAlt) alt!! else main
    // UTF-8 이어 붙이기 + 상태 기계
    private var need = 0; private var acc = 0; private var st = 0; private val arg = StringBuilder(); private var pre = ' '
    @Synchronized fun feed(b: ByteArray) { for (q in b) { val v = q.toInt() and 255; if (need > 0) { if (v and 0xC0 == 0x80) { acc = acc shl 6 or (v and 63); if (--need == 0) put(acc); continue } else { need = 0; put(0xFFFD) } }; when { v < 0x80 -> put(v); v and 0xE0 == 0xC0 -> { need = 1; acc = v and 31 }; v and 0xF0 == 0xE0 -> { need = 2; acc = v and 15 }; v and 0xF8 == 0xF0 -> { need = 3; acc = v and 7 }; else -> put(0xFFFD) } } }
    private fun put(c: Int) {
        when (st) {
            0 -> when { c == 27 -> { st = 1; pre = ' ' }; c < 32 || c == 127 -> ctl(c); else -> glyph(c) }
            1 -> { st = 0; when (c.toChar()) { '[' -> { st = 2; arg.clear(); pre = ' ' }; ']', 'P', '_', '^', 'X' -> { st = 3; arg.clear() }; '(', ')', '*', '+', '#', '%', ' ' -> st = 5
                'M' -> if (y == top) down(1) else if (y > 0) y--; 'D' -> lf(); 'E' -> { x = 0; lf() }; '7' -> save(); '8' -> load(); 'c' -> reset(); '=', '>' -> {} else -> {} } }
            2 -> when { c == 27 -> st = 1; c < 32 -> ctl(c); c in 0x30..0x3F -> if (c >= 0x3C && arg.isEmpty()) pre = c.toChar() else if (arg.length < 200) arg.append(c.toChar()); c in 0x20..0x2F -> pre = c.toChar(); else -> { st = 0; csi(c.toChar()) } }
            3 -> if (c == 7) st = 0 else if (c == 27) st = 4 else if (c == 0x9C) st = 0          // OSC · DCS: 제목 같은 것은 쓰지 않음
            4 -> st = if (c == '\\'.code) 0 else 3
            5 -> st = 0
        }
    }
    private fun ctl(c: Int) { when (c) { 8 -> { if (x > 0) x--; wrap = false }; 9 -> { x = ((x / 8 + 1) * 8).coerceAtMost(cols - 1) }; 10, 11, 12 -> lf(); 13 -> { x = 0; wrap = false } } }
    private fun glyph(c: Int) {
        if (zero(c)) return; val w = if (wide(c)) 2 else 1; if (wrap || x + w > cols) { x = 0; wrap = false; lf() }; val l = screen[y]
        // 두 칸짜리의 반쪽을 덮으면 나머지 반쪽도 지움
        if (l.ch[x] == 0 && x > 0) l.ch[x - 1] = 32; val e = x + w; if (e < cols && l.ch[e] == 0) l.ch[e] = 32
        l.ch[x] = c; l.fg[x] = fg; l.bg[x] = bg; l.fl[x] = fl; if (w == 2) { l.ch[x + 1] = 0; l.fg[x + 1] = fg; l.bg[x + 1] = bg; l.fl[x + 1] = fl }; if (e >= cols) { x = cols - 1; wrap = true } else x = e
    }
    private fun lf() { wrap = false; if (y == bot) up(1) else if (y < rows - 1) y++ }
    private fun up(n: Int) { val s = screen; repeat(n.coerceAtMost(bot - top + 1)) { if (!onAlt && top == 0) { back.addLast(s[0]); if (back.size > KEEP) back.removeFirst() }; for (i in top until bot) s[i] = s[i + 1]; s[bot] = VLine(cols).also { it.wipe(0, cols, bg) } } }
    private fun down(n: Int) { val s = screen; repeat(n.coerceAtMost(bot - top + 1)) { for (i in bot downTo top + 1) s[i] = s[i - 1]; s[top] = VLine(cols).also { it.wipe(0, cols, bg) } } }
    private fun save() { sx = x; sy = y; sfg = fg; sbg = bg; sfl = fl }
    private fun load() { x = sx.coerceIn(0, cols - 1); y = sy.coerceIn(0, rows - 1); fg = sfg; bg = sbg; fl = sfl; wrap = false }
    private fun reset() { fg = -1; bg = -1; fl = 0; top = 0; bot = rows - 1; x = 0; y = 0; onAlt = false; cursor = true; wrap = false; main.forEach { it.wipe(0, cols, -1) } }
    private fun csi(f: Char) {
        val p = arg.split(';').map { it.substringBefore(':').toIntOrNull() ?: 0 }; fun n(i: Int = 0) = (p.getOrNull(i) ?: 0).coerceIn(1, 9999)
        val l = screen
        if (pre == '?') { if (f == 'h' || f == 'l') p.forEach { mode(it, f == 'h') }; return }; if (pre != ' ' ) return
        if (f != 'm') wrap = false
        when (f) {
            'A' -> y = (y - n()).coerceAtLeast(if (y >= top) top else 0); 'B', 'e' -> y = (y + n()).coerceAtMost(if (y <= bot) bot else rows - 1); 'C', 'a' -> x = (x + n()).coerceAtMost(cols - 1); 'D' -> x = (x - n()).coerceAtLeast(0)
            'E' -> { x = 0; y = (y + n()).coerceAtMost(rows - 1) }; 'F' -> { x = 0; y = (y - n()).coerceAtLeast(0) }; 'G', '`' -> x = (n() - 1).coerceAtMost(cols - 1); 'd' -> y = (n() - 1).coerceAtMost(rows - 1); 'H', 'f' -> { y = (n(0) - 1).coerceAtMost(rows - 1); x = (n(1) - 1).coerceAtMost(cols - 1) }
            'J' -> when (p[0]) { 0 -> { l[y].wipe(x, cols, bg); for (i in y + 1 until rows) l[i].wipe(0, cols, bg) }; 1 -> { for (i in 0 until y) l[i].wipe(0, cols, bg); l[y].wipe(0, x + 1, bg) }; 2 -> l.forEach { it.wipe(0, cols, bg) }; 3 -> back.clear() }
            'K' -> when (p[0]) { 0 -> l[y].wipe(x, cols, bg); 1 -> l[y].wipe(0, x + 1, bg); 2 -> l[y].wipe(0, cols, bg) }
            'X' -> l[y].wipe(x, x + n(), bg); 'P' -> move(l[y], x + n(), x); '@' -> move(l[y], x, x + n())
            'L' -> if (y in top..bot) { val t = top; top = y; down(n()); top = t; x = 0 }; 'M' -> if (y in top..bot) { val t = top; top = y; val a = onAlt; if (y == 0 && !a) { for (k in 0 until n().coerceAtMost(bot + 1)) { for (i in 0 until bot) l[i] = l[i + 1]; l[bot] = VLine(cols) } } else up(n()); top = t; x = 0 }
            'S' -> up(n()); 'T' -> down(n()); 'r' -> { val a = n(0) - 1; val b = if ((p.getOrNull(1) ?: 0) == 0) rows - 1 else (p[1] - 1).coerceAtMost(rows - 1); if (a < b) { top = a; bot = b } else { top = 0; bot = rows - 1 }; x = 0; y = 0 }
            's' -> save(); 'u' -> load(); 'm' -> sgr(p); 'n' -> if (p[0] == 6) reply("\u001b[${y + 1};${x + 1}R") else if (p[0] == 5) reply("\u001b[0n"); 'c' -> reply("\u001b[?1;2c")
        }
    }
    /** 줄 안에서 밀고 당기기 (글자 지우기 · 끼우기) */
    private fun move(l: VLine, from: Int, to: Int) { if (from > to) { for (i in to until cols) if (i + from - to < cols) cp(l, i + from - to, i) else l.wipe(i, i + 1, bg) } else { for (i in cols - 1 downTo to) cp(l, i - (to - from), i); l.wipe(from, to, bg) } }
    private fun cp(l: VLine, a: Int, b: Int) { l.ch[b] = l.ch[a]; l.fg[b] = l.fg[a]; l.bg[b] = l.bg[a]; l.fl[b] = l.fl[a] }
    private fun mode(m: Int, on: Boolean) { when (m) { 25 -> cursor = on; 1 -> appKeys = on; 2004 -> paste = on; 47, 1047, 1049 -> if (on != onAlt) { if (on) { if (m == 1049) save(); alt = Array(rows) { VLine(cols) }; onAlt = true } else { onAlt = false; alt = null; if (m == 1049) load() }; top = 0; bot = rows - 1 } } }
    private fun sgr(p: List<Int>) { var i = 0; while (i < p.size) { when (val v = p[i]) {
        0 -> { fg = -1; bg = -1; fl = 0 }; 1 -> fl = fl or BOLD; 2 -> fl = fl or DIM; 3 -> fl = fl or ITALIC; 4 -> fl = fl or UNDER; 7 -> fl = fl or INVERSE; 22 -> fl = fl and (BOLD or DIM).inv(); 23 -> fl = fl and ITALIC.inv(); 24 -> fl = fl and UNDER.inv(); 27 -> fl = fl and INVERSE.inv()
        in 30..37 -> fg = v - 30; 39 -> fg = -1; in 40..47 -> bg = v - 40; 49 -> bg = -1; in 90..97 -> fg = v - 82; in 100..107 -> bg = v - 92
        38, 48 -> { val c = if (p.getOrNull(i + 1) == 5) { i += 2; (p.getOrNull(i) ?: 0) and 255 } else if (p.getOrNull(i + 1) == 2) { i += 4; 0x1000000 or ((p.getOrNull(i - 2) ?: 0) and 255 shl 16) or ((p.getOrNull(i - 1) ?: 0) and 255 shl 8) or ((p.getOrNull(i) ?: 0) and 255) } else -1; if (v == 38) fg = c else bg = c }
    }; i++ } }
    @Synchronized fun resize(c: Int, r: Int) {
        if (c == cols && r == rows || c < 2 || r < 2) return
        fun fit(s: Array<VLine>, keep: Boolean): Array<VLine> { s.forEach { it.fit(c) }; var l = s.toList(); if (l.size > r) { val cut = if (keep) (y - r + 1).coerceIn(0, l.size - r) else 0; if (keep) { l.take(cut).forEach { back.addLast(it) }; while (back.size > KEEP) back.removeFirst(); y -= cut }; l = l.drop(cut).take(r) }; return (l + List(r - l.size) { VLine(c) }).toTypedArray() }
        main = fit(main, !onAlt); alt = alt?.let { fit(it, false) }; back.forEach { it.fit(c) }; cols = c; rows = r; top = 0; bot = r - 1; x = x.coerceIn(0, c - 1); y = y.coerceIn(0, r - 1); wrap = false
    }
    /** 팔레트 번호 → RGB */
    fun rgb(c: Int): Int = when { c >= 0x1000000 -> c and 0xFFFFFF; c < 16 -> intArrayOf(0x24262D, 0xE5646B, 0x4FBF7B, 0xE0B04A, 0x6C9BF0, 0xC583E8, 0x4DBDC9, 0xD6D8E0, 0x7A7F8E, 0xFF8A90, 0x7BE0A2, 0xFFD27A, 0x9BBCFF, 0xE0AAFF, 0x83E0EA, 0xFFFFFF)[c]; c < 232 -> { val k = c - 16; fun s(v: Int): Int { return if (v == 0) 0 else 55 + v * 40 }; s(k / 36) shl 16 or (s(k / 6 % 6) shl 8) or s(k % 6) }; else -> (8 + (c - 232) * 10).let { it shl 16 or (it shl 8) or it } }
}
