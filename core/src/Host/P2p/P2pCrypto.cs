// 연결 코드 터널 (P2P) — 암호 · 연결 코드 · STUN. 같은 만든이의 PlayNow (MIT) 에서 가져와 이름표만 바꿈
//  연결 코드: 임의의 15바이트 → base32 24글자. 코드 하나에서 방 이름과 키를 만든다 (HMAC-SHA256). 봉투: AES-256-GCM → base64url
//  Android 쪽 com.namulabs.rackup.p2p 와 같은 규칙 — 바꾸면 양쪽을 함께.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace RackUp.P2p
{
    public static class Code
    {
        const string Alpha = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

        public static string New() { var b = new byte[15]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return Format(b); }

        static string Format(byte[] b)
        {
            var sb = new StringBuilder(); int buf = 0, bits = 0;
            foreach (var x in b) { buf = (buf << 8) | x; bits += 8; while (bits >= 5) { sb.Append(Alpha[(buf >> (bits - 5)) & 31]); bits -= 5; } }
            if (bits > 0) sb.Append(Alpha[(buf << (5 - bits)) & 31]);
            var s = sb.ToString(); var o = new StringBuilder();
            for (int i = 0; i < s.Length; i++) { if (i > 0 && i % 4 == 0) o.Append('-'); o.Append(s[i]); }
            return o.ToString();
        }

        /// <summary>입력한 코드 → 15바이트 (틀리면 null). 공백 · 대시 무시, 0→O 1→I 8→B</summary>
        public static byte[] Parse(string code)
        {
            if (code == null) return null;
            var s = new StringBuilder();
            foreach (var ch in code.ToUpperInvariant())
            {
                char c = ch == '0' ? 'O' : ch == '1' ? 'I' : ch == '8' ? 'B' : ch;
                if (Alpha.IndexOf(c) >= 0) s.Append(c); else if (char.IsLetterOrDigit(c)) return null;
            }
            if (s.Length != 24) return null;
            var o = new List<byte>(); int buf = 0, bits = 0;
            foreach (var c in s.ToString()) { buf = (buf << 5) | Alpha.IndexOf(c); bits += 5; if (bits >= 8) { o.Add((byte)(buf >> (bits - 8))); bits -= 8; } }
            return o.Count == 15 ? o.ToArray() : null;
        }
        public static string Normalize(string code) { var b = Parse(code); return b == null ? null : Format(b); }

        public static byte[] Hmac(byte[] key, params byte[][] parts)
        {
            using (var h = new HMACSHA256(key))
            {
                foreach (var p in parts) h.TransformBlock(p, 0, p.Length, null, 0);
                h.TransformFinalBlock(new byte[0], 0, 0);
                return h.Hash;
            }
        }
        static byte[] U(string s) => Encoding.UTF8.GetBytes(s);
        /// <summary>신호 주제 "namu/mn/&lt;22글자&gt;"</summary>
        public static string Topic(byte[] secret) { var r = Hmac(secret, U("rackup-p2p room")); var t = new byte[16]; Array.Copy(r, t, 16); return "namu/mn/" + B64(t); }
        public static byte[] SealKey(byte[] secret) => Hmac(secret, U("rackup-p2p seal"));
        public static byte[] SessionKey(byte[] sealKey, byte[] offerNonce, byte[] answerNonce) => Hmac(sealKey, U("mn-tun"), offerNonce, answerNonce);

        public static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        public static byte[] UnB64(string s) { s = s.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4)); }
        public static byte[] Rand(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }

        public static string Seal(byte[] key, string text)
        {
            var nonce = Rand(12); var pt = U(text);
            using (var g = new Gcm(key))
            {
                var outp = new byte[12 + pt.Length + 16];
                Buffer.BlockCopy(nonce, 0, outp, 0, 12);
                g.Encrypt(nonce, pt, 0, pt.Length, null, 0, 0, outp, 12);
                return B64(outp);
            }
        }
        /// <summary>열기 (키가 다르거나 망가졌으면 null)</summary>
        public static string Open(byte[] key, string sealedText)
        {
            try
            {
                var b = UnB64(sealedText); if (b.Length < 28) return null;
                var nonce = new byte[12]; Buffer.BlockCopy(b, 0, nonce, 0, 12);
                var pt = new byte[b.Length - 28];
                using (var g = new Gcm(key)) return g.Decrypt(nonce, b, 12, b.Length - 12, null, 0, 0, pt, 0) ? Encoding.UTF8.GetString(pt) : null;
            }
            catch { return null; }
        }
    }

    /// <summary>AES-256-GCM. 한 객체를 여러 스레드가 쓰면 lock 으로 감쌀 것</summary>
    public sealed class Gcm : IDisposable
    {
        readonly AesGcm _g;
        public Gcm(byte[] key) { _g = new AesGcm(key, 16); }
        /// <summary>pt[ptOff..+len] → outp[outOff..] (암호문 len + tag 16)</summary>
        public void Encrypt(byte[] nonce, byte[] pt, int ptOff, int len, byte[] aad, int aadOff, int aadLen, byte[] outp, int outOff)
            => _g.Encrypt(nonce, pt.AsSpan(ptOff, len), outp.AsSpan(outOff, len), outp.AsSpan(outOff + len, 16), aadLen > 0 ? aad.AsSpan(aadOff, aadLen) : default);
        /// <summary>ct[ctOff..+ctLen] (암호문 + tag 16) → pt[ptOff..]. 인증 실패면 false</summary>
        public bool Decrypt(byte[] nonce, byte[] ct, int ctOff, int ctLen, byte[] aad, int aadOff, int aadLen, byte[] pt, int ptOff)
        {
            int len = ctLen - 16; if (len < 0) return false;
            try { _g.Decrypt(nonce, ct.AsSpan(ctOff, len), ct.AsSpan(ctOff + len, 16), pt.AsSpan(ptOff, len), aadLen > 0 ? aad.AsSpan(aadOff, aadLen) : default); return true; } catch (CryptographicException) { return false; }
        }
        public void Dispose() => _g.Dispose();
    }

    /// <summary>STUN 바인딩 요청 (RFC 5389) — 같은 UDP 소켓의 바깥 주소 알아내기</summary>
    public static class Stun
    {
        public static string[] Servers = P2pEnv.Loop ? new string[0] : new[] { "stun.l.google.com:19302", "stun.cloudflare.com:3478" };
        public static byte[] Request(out byte[] txid)
        {
            txid = Code.Rand(12);
            var b = new byte[20]; b[1] = 1; b[4] = 0x21; b[5] = 0x12; b[6] = 0xA4; b[7] = 0x42; Buffer.BlockCopy(txid, 0, b, 8, 12);
            return b;
        }
        public static bool IsStun(byte[] b, int n) => n >= 20 && b[0] < 2 && b[4] == 0x21 && b[5] == 0x12 && b[6] == 0xA4 && b[7] == 0x42;
        /// <summary>바인딩 응답 → (txid, 바깥 주소)</summary>
        public static bool Parse(byte[] b, int n, out byte[] txid, out IPEndPoint mapped)
        {
            txid = null; mapped = null;
            if (!IsStun(b, n) || b[0] != 1 || b[1] != 1) return false;
            txid = new byte[12]; Buffer.BlockCopy(b, 8, txid, 0, 12);
            int len = (b[2] << 8) | b[3], i = 20;
            while (i + 4 <= Math.Min(n, 20 + len))
            {
                int t = (b[i] << 8) | b[i + 1], l = (b[i + 2] << 8) | b[i + 3]; int v = i + 4;
                if ((t == 0x20 || t == 0x01) && l >= 8 && v + l <= n)
                {
                    bool x = t == 0x20; int fam = b[v + 1]; int port = (b[v + 2] << 8) | b[v + 3]; if (x) port ^= 0x2112;
                    if (fam == 1) { var a = new byte[4]; for (int k = 0; k < 4; k++) a[k] = (byte)(b[v + 4 + k] ^ (x ? b[4 + k] : 0)); mapped = new IPEndPoint(new IPAddress(a), port); }
                    else if (fam == 2 && l >= 20) { var a = new byte[16]; for (int k = 0; k < 16; k++) a[k] = (byte)(b[v + 4 + k] ^ (x ? b[4 + k] : 0)); mapped = new IPEndPoint(new IPAddress(a), port); }
                    if (mapped != null && x) return true;
                }
                i = v + ((l + 3) & ~3);
            }
            return mapped != null;
        }
        public static IPEndPoint Resolve(string hostPort)
        {
            try
            {
                int c = hostPort.LastIndexOf(':'); var host = hostPort.Substring(0, c); int port = int.Parse(hostPort.Substring(c + 1));
                foreach (var a in Dns.GetHostAddresses(host)) if (a.AddressFamily == AddressFamily.InterNetwork) return new IPEndPoint(a, port);
            }
            catch { }
            return null;
        }
    }
}
