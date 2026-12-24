// 주소 · 인증서 지문 · PC 의 QR(rackup://pair) 읽기. 화면 · Android 코드 없음
package com.namulabs.rackup.core

import java.net.URI
import java.net.URLDecoder
import java.security.MessageDigest

/** 인증서 지문 (SHA-256). 안에서는 큰 글자 64자, 화면에서는 두 자씩 콜론 */
object Fp {
    fun norm(s: String?) = (s ?: "").filter { it in '0'..'9' || it in 'a'..'f' || it in 'A'..'F' }.uppercase()
    fun ok(s: String) = s.length == 64
    fun pretty(s: String) = s.chunked(2).joinToString(":")
    fun of(der: ByteArray) = MessageDigest.getInstance("SHA-256").digest(der).joinToString("") { "%02X".format(it) }
}

object Addr {
    const val PORT = 47600
    /** 사람이 넣은 주소 → "호스트:포트" (IPv6 은 대괄호). 이상하면 null */
    fun parse(text: String?): String? {
        var s = (text ?: "").trim(); if (s.startsWith("https://", true)) s = s.substring(8); s = s.split('/', '?', '#')[0]
        if (s.isEmpty() || s.length > 260 || '@' in s || s.any { it.isWhitespace() || it == '%' || it == '\\' }) return null
        if (s.count { it == ':' } > 1 && '[' !in s) s = "[$s]"
        val u = runCatching { URI("https://$s") }.getOrNull() ?: return null; val h = u.host ?: return null
        if (h.all { it.isDigit() || it == '.' } && !v4(h)) return null
        val p = if (u.port == -1) { if (s.endsWith(":")) return null; PORT } else u.port; if (p !in 1..65535) return null
        return "$h:$p"
    }
    private fun v4(h: String) = h.split('.').let { l -> l.size == 4 && l.all { it.length in 1..3 && it.toInt() < 256 } }
    fun host(a: String) = a.substringBeforeLast(':').trim('[', ']')
    fun port(a: String) = a.substringAfterLast(':').toIntOrNull() ?: PORT
    private fun quad(h: String) = if (v4(h) && h.all { it.isDigit() || it == '.' }) h.split('.').map { it.toInt() } else null
    /** 집 · 사무실 안에서만 통하는 주소 */
    fun lan(a: String): Boolean { val q = quad(host(a)) ?: return host(a).let { it.startsWith("fe80", true) || it.startsWith("fd", true) && ':' in it || it.endsWith(".local", true) }; return q[0] == 10 || q[0] == 192 && q[1] == 168 || q[0] == 172 && q[1] in 16..31 || q[0] == 169 && q[1] == 254 }
    /** Tailscale 같은 VPN 이 쓰는 100.64.0.0/10 */
    fun vpn(a: String): Boolean { val q = quad(host(a)) ?: return false; return q[0] == 100 && q[1] in 64..127 }
}

/** PC 가 QR 에 적은 것: 주소들 · 지문 · PIN · 이름 · (있으면) 연결 코드 */
class PairLink(val hosts: List<String>, val fp: String, val pin: String, val name: String, val code: String) {
    companion object {
        fun isOurs(s: String) = s.trim().startsWith("rackup://pair", true)
        fun parse(text: String): PairLink? {
            if (!isOurs(text) || text.length > 2000) return null
            val q = HashMap<String, String>(); text.trim().substringAfter('?', "").split('&').forEach { kv -> val i = kv.indexOf('='); if (i > 0) q[kv.substring(0, i)] = runCatching { URLDecoder.decode(kv.substring(i + 1).replace("+", "%2B"), "UTF-8") }.getOrDefault("") }
            val fp = Fp.norm(q["fp"]); if (!Fp.ok(fp)) return null
            return PairLink((q["h"] ?: "").split(',').mapNotNull { Addr.parse(it) }.distinct().take(6), fp, (q["pin"] ?: "").filter { it in '0'..'9' }.take(12), clean(q["n"], 40), (q["c"] ?: "").take(80))
        }
    }
}
/** 다른 곳에서 온 이름: 줄바꿈 · 방향 바꾸는 글자를 빼고 자름 */
fun clean(s: String?, max: Int) = (s ?: "").filter { !it.isISOControl() && it !in '\u202A'..'\u202E' && it !in '\u2066'..'\u2069' && it != '\u200E' && it != '\u200F' }.trim().take(max)
