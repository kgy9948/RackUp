// 색 계산 (NowKit/Themes 의 Clr 와 같은 계산). 화면 코드 없음
package com.namulabs.theme

import kotlin.math.*

/** 색 계산 (색은 0xRRGGBB 정수) */
object Clr {
    fun hex(c: Int) = "#%06X".format(java.util.Locale.ROOT, c and 0xFFFFFF)
    fun parse(s: String): Int? = s.trim().removePrefix("#").takeIf { it.length == 6 && it.all { x -> x in '0'..'9' || x in 'a'..'f' || x in 'A'..'F' } }?.toInt(16)
    private fun lin(v: Int): Double { val c = v / 255.0; return if (c <= 0.04045) c / 12.92 else ((c + 0.055) / 1.055).pow(2.4) }
    private fun gam(c: Double) = if (c <= 0.0031308) 12.92 * c else 1.055 * c.pow(1 / 2.4) - 0.055
    private fun cb(x: Double) = if (x < 0) -(-x).pow(1.0 / 3) else x.pow(1.0 / 3)
    fun lab(rgb: Int): DoubleArray {
        val r = lin(rgb shr 16 and 255); val g = lin(rgb shr 8 and 255); val b = lin(rgb and 255)
        val l = cb(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b); val m = cb(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b); val s = cb(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
        return doubleArrayOf(0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s)
    }
    /** OKLCH: 밝기(0~1) · 채도 · 색상(0~360) */
    fun lch(rgb: Int): DoubleArray { val q = lab(rgb); val c = sqrt(q[1] * q[1] + q[2] * q[2]); var h = if (c < 0.0005) 0.0 else atan2(q[2], q[1]) * 180 / PI; if (h < 0) h += 360; return doubleArrayOf(q[0], c, h) }
    private fun byte(v: Double) = floor(gam(v.coerceIn(0.0, 1.0)) * 255 + 0.5).toInt()
    private fun labRgb(L: Double, a: Double, b: Double): Pair<Boolean, Int> {
        var l = L + 0.3963377774 * a + 0.2158037573 * b; var m = L - 0.1055613458 * a - 0.0638541728 * b; var s = L - 0.0894841775 * a - 1.2914855480 * b; l = l * l * l; m = m * m * m; s = s * s * s
        val r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s; val g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s; val bl = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s; val e = 0.0005
        return (r >= -e && g >= -e && bl >= -e && r <= 1 + e && g <= 1 + e && bl <= 1 + e) to (byte(r) shl 16 or (byte(g) shl 8) or byte(bl))
    }
    /** 화면에 없는 색이면 채도만 줄임 */
    fun fromLch(l0: Double, c: Double, h: Double): Int {
        val l = l0.coerceIn(0.0, 1.0); val x = cos(h * PI / 180); val y = sin(h * PI / 180); labRgb(l, c * x, c * y).let { if (it.first) return it.second }
        var lo = 0.0; var hi = c; repeat(16) { val mid = (lo + hi) / 2; if (labRgb(l, mid * x, mid * y).first) lo = mid else hi = mid }; return labRgb(l, lo * x, lo * y).second
    }
    fun mix(a: Int, b: Int, t: Double): Int { fun m(sh: Int): Int { val p = a shr sh and 255; val q = b shr sh and 255; return floor(p + (q - p) * t + 0.5).toInt() }; return m(16) shl 16 or (m(8) shl 8) or m(0) }
    private fun lum(c: Int) = 0.2126 * lin(c shr 16 and 255) + 0.7152 * lin(c shr 8 and 255) + 0.0722 * lin(c and 255)
    fun contrast(a: Int, b: Int): Double { val x = lum(a); val y = lum(b); return (max(x, y) + 0.05) / (min(x, y) + 0.05) }
    fun minContrast(fg: Int, vararg bgs: Int) = bgs.minOf { contrast(fg, it) }
    fun push(fg: Int, need: Double, dir: Int, vararg bgs: Int): Int {
        if (minContrast(fg, *bgs) >= need) return fg; val q = lch(fg)
        for (i in 1..100) { val l = q[0] + dir * 0.01 * i; if (l <= 0 || l >= 1) break; val v = fromLch(l, q[1], q[2]); if (minContrast(v, *bgs) >= need) return v }
        return if (dir > 0) 0xFFFFFF else 0
    }
    fun isLight(bg: Int) = contrast(0, bg) >= contrast(0xFFFFFF, bg)
    /** 색상(0~360) · 채도 · 밝기 (0~1) → 색 */
    fun hsv(h: Double, s: Double, v: Double): Int { fun f(n: Int): Int { val k = (n + h / 60) % 6; return floor((v - v * s * min(k, 4 - k).coerceIn(0.0, 1.0)) * 255 + 0.5).toInt() }; return f(5) shl 16 or (f(3) shl 8) or f(1) }
    fun toHsv(c: Int): DoubleArray { val r = (c shr 16 and 255) / 255.0; val g = (c shr 8 and 255) / 255.0; val b = (c and 255) / 255.0; val mx = maxOf(r, g, b); val d = mx - minOf(r, g, b); val h = if (d == 0.0) 0.0 else if (mx == r) (g - b) / d + 6 else if (mx == g) (b - r) / d + 2 else (r - g) / d + 4; return doubleArrayOf(h * 60 % 360, if (mx == 0.0) 0.0 else d / mx, mx) }
}
