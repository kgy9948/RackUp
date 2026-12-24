"""시험용 아주 작은 MQTT 중계 (WebSocket, 이 PC 안에서만)."""
import base64, hashlib, socket, struct, threading
from mn import ws_recv
class Broker:
    def __init__(s, port):
        s.url = f"ws://127.0.0.1:{port}/mqtt"; s.subs = []; s.lk = threading.Lock(); s.seen = []; s.l = socket.create_server(("127.0.0.1", port)); threading.Thread(target=s.run, daemon=True).start()
    def run(s):
        while True:
            try: k, _ = s.l.accept()
            except OSError: return
            threading.Thread(target=s.one, args=(k,), daemon=True).start()
    @staticmethod
    def out(k, b): k.sendall(bytes([0x82]) + (bytes([len(b)]) if len(b) < 126 else bytes([126]) + struct.pack(">H", len(b))) + b)
    @staticmethod
    def pk(h, b):
        n = len(b); l = b""
        while True:
            d = n % 128; n //= 128; l += bytes([d | (128 if n else 0)])
            if not n: return bytes([h]) + l + b
    def one(s, k):
        r = b""
        while b"\r\n\r\n" not in r: r += k.recv(1)
        key = [x.split(b":", 1)[1].strip() for x in r.split(b"\r\n") if x.lower().startswith(b"sec-websocket-key")][0]
        k.sendall(b"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Protocol: mqtt\r\nSec-WebSocket-Accept: " + base64.b64encode(hashlib.sha1(key + b"258EAFA5-E914-47DA-95CA-C5AB0DC85B11").digest()) + b"\r\n\r\n")
        try:
            while True:
                b = s.frame(k)
                if b is None: break
                i, n, m = 1, 0, 1
                while True:
                    d = b[i]; i += 1; n += (d & 127) * m; m *= 128
                    if not d & 128: break
                h, b = b[0], b[i:i + n]
                if h >> 4 == 1: s.out(k, bytes([0x20, 2, 0, 0]))
                elif h >> 4 == 8:
                    l = b[2] << 8 | b[3]; t = b[4:4 + l]
                    with s.lk: s.subs.append((k, t))
                    s.out(k, bytes([0x90, 3]) + b[:2] + b"\0")
                elif h >> 4 == 12: s.out(k, bytes([0xD0, 0]))
                elif h >> 4 == 3:
                    l = b[0] << 8 | b[1]; t = b[2:2 + l]; s.seen.append(b[2 + l:])
                    with s.lk: to = [c for c, x in s.subs if x == t]
                    for c in to:
                        try: s.out(c, s.pk(0x30, b))
                        except OSError: pass
        except (OSError, EOFError): pass
        with s.lk: s.subs = [x for x in s.subs if x[0] is not k]
    @staticmethod
    def frame(k):   # 가린(mask) 프레임 읽기
        def rd(n):
            o = b""
            while len(o) < n:
                d = k.recv(n - len(o))
                if not d: raise EOFError
                o += d
            return o
        h = rd(2); n = h[1] & 127
        if n == 126: n = struct.unpack(">H", rd(2))[0]
        elif n == 127: n = struct.unpack(">Q", rd(8))[0]
        m = rd(4); d = rd(n); return None if h[0] & 15 == 8 else bytes(x ^ m[i % 4] for i, x in enumerate(d))
    def close(s): s.l.close()
