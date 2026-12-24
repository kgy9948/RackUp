// 깨우는 신호(매직 패킷) 만들기 · 보내기
package com.namulabs.rackup.core

import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress

object Wol {
    fun mac(s: String): ByteArray? { val h = s.filter { it.isDigit() || it in 'a'..'f' || it in 'A'..'F' }; return if (h.length == 12) ByteArray(6) { h.substring(it * 2, it * 2 + 2).toInt(16).toByte() } else null }
    fun packet(m: ByteArray) = ByteArray(6) { -1 } + ByteArray(96) { m[it % 6] }
    /** 그 네트워크 전체 주소 (IPv4 만) */
    fun broadcast(ip: ByteArray, bits: Int): InetAddress? { if (ip.size != 4 || bits !in 1..30 || ip[0].toInt() == 127) return null; val b = ip.copyOf(); for (i in bits until 32) b[i / 8] = (b[i / 8].toInt() or (1 shl (7 - i % 8))).toByte(); return InetAddress.getByAddress(b) }
    fun send(m: String, nets: List<InetAddress>): Boolean {
        val d = packet(mac(m) ?: return false); var ok = false
        DatagramSocket().use { s -> s.broadcast = true; for (a in nets + InetAddress.getByName("255.255.255.255")) for (port in intArrayOf(9, 7)) repeat(2) { if (runCatching { s.send(DatagramPacket(d, d.size, a, port)) }.isSuccess) ok = true } }
        return ok
    }
}
