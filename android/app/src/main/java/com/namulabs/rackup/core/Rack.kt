// PC 의 RackUp 과 말하기: HTTPS 만, 등록한 인증서 지문(SHA-256)과 다르면 한 글자도 보내지 않음.
//   지문을 모를 때(처음 연결) 쓰는 통로는 /api/hello 하나만 부르고, PIN 은 지문을 확인한 뒤의 통로로만 보냄
package com.namulabs.rackup.core

import com.namulabs.rackup.t
import okhttp3.*
import okhttp3.HttpUrl.Companion.toHttpUrl
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.RequestBody.Companion.toRequestBody
import okio.BufferedSink
import org.json.JSONObject
import java.io.IOException
import java.io.InputStream
import java.net.ConnectException
import java.net.Proxy
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLContext
import javax.net.ssl.X509TrustManager

/** PC 가 돌려준 거절이나 연결 문제. code: login · denied · locked · confirm · need_proof · forbidden · module_off · cert · net · old … */
class RackFail(val code: String, msg: String, val wait: Int = 0) : IOException(msg)
class PinMismatch : CertificateException("fingerprint")

object Rack {
    val JSON = "application/json; charset=utf-8".toMediaType()
    private val base by lazy {
        OkHttpClient.Builder().proxy(Proxy.NO_PROXY).followRedirects(false).followSslRedirects(false).cookieJar(CookieJar.NO_COOKIES).retryOnConnectionFailure(false)
            .connectionPool(ConnectionPool(6, 55, TimeUnit.SECONDS)).connectionSpecs(listOf(ConnectionSpec.MODERN_TLS)).connectTimeout(5, TimeUnit.SECONDS).readTimeout(75, TimeUnit.SECONDS).writeTimeout(60, TimeUnit.SECONDS).pingInterval(15, TimeUnit.SECONDS)
            .dispatcher(Dispatcher().apply { maxRequests = 64; maxRequestsPerHost = 24 }).build()
    }
    private val clients = HashMap<String, OkHttpClient>()
    /** 그 지문만 믿는 통로. 이어 쓰는 TLS 세션도 지문마다 따로 */
    fun client(fp: String): OkHttpClient { require(Fp.ok(fp)); return synchronized(clients) { clients.getOrPut(fp) { make(fp) {} } } }
    private fun make(fp: String?, saw: (String) -> Unit): OkHttpClient {
        val tm = object : X509TrustManager {
            override fun checkClientTrusted(c: Array<out X509Certificate>?, a: String?) = throw CertificateException()
            override fun checkServerTrusted(c: Array<out X509Certificate>?, a: String?) { val got = Fp.of(c?.firstOrNull()?.encoded ?: throw CertificateException()); saw(got); if (fp != null && got != fp) throw PinMismatch() }
            override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
        }
        val ctx = SSLContext.getInstance("TLS").apply { init(null, arrayOf(tm), SecureRandom()) }
        // 이름 대신 지문을 한 번 더 확인 (PC 가 스스로 만든 인증서라 이름은 뜻이 없음)
        return base.newBuilder().sslSocketFactory(ctx.socketFactory, tm).hostnameVerifier { _, s -> fp == null || runCatching { Fp.of(s.peerCertificates[0].encoded) == fp }.getOrDefault(false) }.build()
    }

    /** 처음 보는 주소: 이름과 지문만 물어봄 */
    fun hello(addr: String): Pair<JSONObject, String> {
        var got = ""; val c = make(null) { got = it }.newBuilder().connectionPool(ConnectionPool(0, 1, TimeUnit.SECONDS)).callTimeout(9, TimeUnit.SECONDS).build()
        val o = send(c, Request.Builder().url("https://$addr/api/hello").build()); if (o.str("app") != "RackUp" || !Fp.ok(got)) throw RackFail("net", t("그 주소에 있는 것은 RackUp 이 아닙니다.", "What answers at that address is not RackUp.")); return o to got
    }
    /** 등록한 PC 가 그 주소에 있는지 (지문이 다르면 cert) */
    fun known(addr: String, fp: String, ms: Long = 6000): JSONObject = send(client(fp).newBuilder().connectTimeout(ms.coerceAtMost(5000), TimeUnit.MILLISECONDS).callTimeout(ms, TimeUnit.MILLISECONDS).build(), Request.Builder().url("https://$addr/api/hello").build())

    fun req(addr: String, path: String, ses: String?, body: JSONObject? = null): Request = Request.Builder().url("https://$addr$path").header("X-MN-App", "1").header("X-Lang", t("ko", "en")).apply { if (!ses.isNullOrEmpty()) header("Authorization", "Bearer $ses"); if (body != null) post(body.toString().toRequestBody(JSON)) }.build()
    fun post(addr: String, fp: String, path: String, body: JSONObject, ses: String? = null): JSONObject = send(client(fp), req(addr, path, ses, body))

    fun send(c: OkHttpClient, r: Request): JSONObject = call(c, r) { read(it) }
    private fun read(p: Response): JSONObject {
        val b = p.body ?: throw silent(); if (b.contentLength() > MAX) throw RackFail("big", t("PC 의 답이 너무 큽니다.", "The answer from the PC is too large."))
        b.source().request(MAX + 1); if (b.source().buffer.size > MAX) throw RackFail("big", t("PC 의 답이 너무 큽니다.", "The answer from the PC is too large.")); val s = b.source().buffer.readUtf8()
        val o = runCatching { JSONObject(s) }.getOrNull() ?: throw RackFail("net", t("PC 의 답을 알아볼 수 없습니다 (${p.code}).", "Could not read the PC's answer (${p.code})."))
        if (!p.isSuccessful || !o.isNull("ok") && !o.optBoolean("ok")) throw RackFail(o.str("code").ifEmpty { "error" }, clean(o.str("error"), 400).ifEmpty { "HTTP ${p.code}" }, o.optJSONObject("extra")?.int("wait") ?: 0); return o
    }
    private const val MAX = 12L shl 20
    /** 걸어 두고 기다리는 물음 (그만두면 바로 끊김) */
    suspend fun wait(addr: String, fp: String, path: String, secs: Long): JSONObject = kotlinx.coroutines.suspendCancellableCoroutine { k ->
        val c = client(fp).newBuilder().readTimeout(secs, TimeUnit.SECONDS).build().newCall(req(addr, path, null)); k.invokeOnCancellation { c.cancel() }
        c.enqueue(object : Callback {
            override fun onFailure(call: Call, e: IOException) { if (k.isActive) k.resumeWith(Result.failure(map(e))) }
            override fun onResponse(call: Call, response: Response) { val r = runCatching { response.use { read(it) } }; if (k.isActive) k.resumeWith(r.recoverCatching { throw map(it) }) }
        })
    }
    fun <T> call(c: OkHttpClient, r: Request, f: (Response) -> T): T = try { c.newCall(r).execute().use(f) } catch (e: RackFail) { throw e } catch (e: IOException) { throw map(e) }
    fun map(e: Throwable): RackFail = when {
        e is RackFail -> e
        generateSequence(e) { it.cause }.take(6).any { it is PinMismatch } || e is javax.net.ssl.SSLPeerUnverifiedException -> RackFail("cert", t("인증서가 등록할 때와 다릅니다. 연결하지 않았습니다.", "The certificate is not the one you registered. Not connected."))
        refused(e) -> RackFail("refused", t("PC 는 켜져 있지만 RackUp 이 답하지 않습니다. PC 에서 RackUp 과 원격 접속을 확인하세요.", "The PC is on but RackUp does not answer. Check RackUp and remote access on the PC."))
        else -> silent()
    }
    fun refused(e: Throwable) = generateSequence(e) { it.cause }.take(6).any { it is ConnectException && (it.message ?: "").let { m -> "ECONNREFUSED" in m || "refused" in m } }
    private fun silent() = RackFail("net", t("PC 가 답하지 않습니다. 꺼졌거나 네트워크가 끊겼을 수 있습니다.", "The PC does not answer. It may be off, or the network may be down."))

    // ── 실시간 · 터미널 ──
    fun ws(addr: String, fp: String, path: String, ses: String, l: WebSocketListener): WebSocket {
        return client(fp).newBuilder().readTimeout(0, TimeUnit.SECONDS).pingInterval(20, TimeUnit.SECONDS).build().newWebSocket(req(addr, path, ses), l)
    }

    // ── 파일 ──
    fun down(addr: String, fp: String, ses: String, path: String, f: (InputStream, Long) -> Unit) {
        val u = "https://$addr/api/file/down".toHttpUrl().newBuilder().addQueryParameter("path", path).build()
        call(client(fp), req(addr, "/", ses).newBuilder().url(u).build()) { p -> if (!p.isSuccessful) throw fail(p); val b = p.body!!; f(b.byteStream(), b.contentLength()) }
    }
    fun up(addr: String, fp: String, ses: String, dir: String, name: String, off: Long, end: Boolean, buf: ByteArray, n: Int, id: String, size: Long) {
        val u = "https://$addr/api/file/up".toHttpUrl().newBuilder().addQueryParameter("dir", dir).addQueryParameter("name", name).addQueryParameter("off", "$off").addQueryParameter("end", if (end) "1" else "0").addQueryParameter("id", id).apply { if (size >= 0) addQueryParameter("size", "$size") }.build()
        val body = object : RequestBody() { override fun contentType() = "application/octet-stream".toMediaType(); override fun contentLength() = n.toLong(); override fun writeTo(sink: BufferedSink) { sink.write(buf, 0, n) } }
        send(client(fp), req(addr, "/", ses).newBuilder().url(u).put(body).build())
    }
    fun fail(p: Response): RackFail { val o = runCatching { JSONObject(p.peekBody(65536).string()) }.getOrNull(); return RackFail(o?.str("code")?.ifEmpty { null } ?: "error", clean(o?.str("error"), 400).ifEmpty { "HTTP ${p.code}" }) }
}
