"""Reference implementation of the Lavin .enc v2 format (+ legacy reader/writer used for tests).
Independent of the C# code: used to generate test vectors and to prove the format is self-consistent."""
import hashlib, hmac, os, struct, datetime
from cryptography.hazmat.primitives import padding
from cryptography.hazmat.primitives.ciphers import Cipher, modes
from cryptography.hazmat.primitives.ciphers.algorithms import AES
from cryptography.hazmat.decrepit.ciphers.algorithms import TripleDES

MAGIC = b"LV24ENC1"
MAC = 32
LEGACY_IV = bytes([61, 18, 233, 140, 234, 36, 97, 240])


def enc_len(plain_len):
    return 16 + (plain_len // 16 + 1) * 16 + MAC


def derive(master_key: str, salt: bytes):
    prk = hmac.new(salt, master_key.encode("utf-8"), hashlib.sha256).digest()
    enc = hmac.new(prk, b"LV24-ENC" + b"\x01", hashlib.sha256).digest()
    mac = hmac.new(prk, b"LV24-MAC" + b"\x01", hashlib.sha256).digest()
    return enc, mac


def build_header(chunk_size, plain_len, salt, name, product, created, mac_key):
    n, p, c = name.encode()[:255], product.encode()[:255], created.encode()[:64]
    length = 40 + 2 + len(n) + 2 + len(p) + 2 + len(c) + MAC
    body = (MAGIC + struct.pack("<IIQ", length, chunk_size, plain_len) + salt
            + struct.pack("<H", len(n)) + n + struct.pack("<H", len(p)) + p + struct.pack("<H", len(c)) + c)
    return body + hmac.new(mac_key, body, hashlib.sha256).digest()


def encrypt_v2(data: bytes, key: str, name="video.mp4", product="", chunk_size=1048576,
               salt=None, ivs=None, created=None):
    salt = salt or os.urandom(16)
    created = created or datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    ek, mk = derive(key, salt)
    out = bytearray(build_header(chunk_size, len(data), salt, name, product, created, mk))
    n = 0 if not data else (len(data) + chunk_size - 1) // chunk_size
    for i in range(n):
        part = data[i * chunk_size:(i + 1) * chunk_size]
        iv = ivs[i] if ivs else os.urandom(16)
        pad = padding.PKCS7(128).padder()
        ct = Cipher(AES(ek), modes.CBC(iv)).encryptor()
        c = ct.update(pad.update(part) + pad.finalize()) + ct.finalize()
        tag = hmac.new(mk, struct.pack("<Q", i) + iv + c, hashlib.sha256).digest()
        out += iv + c + tag
        assert len(iv + c + tag) == enc_len(len(part))
    return bytes(out)


class FormatError(Exception): pass
class KeyError_(Exception): pass


def decrypt_v2(blob: bytes, key: str):
    if blob[:8] != MAGIC: raise FormatError("magic")
    hl, cs, pl = struct.unpack("<IIQ", blob[8:24])
    if not (46 + MAC <= hl <= 8192) or not (65536 <= cs <= 16 * 1048576): raise FormatError("hdr")
    salt = blob[24:40]
    pos, end = 40, hl - MAC
    strs = []
    for _ in range(3):
        (n,) = struct.unpack("<H", blob[pos:pos + 2]); pos += 2
        strs.append(blob[pos:pos + n].decode()); pos += n
    if pos != end: raise FormatError("layout")
    ek, mk = derive(key, salt)
    if not hmac.compare_digest(hmac.new(mk, blob[:end], hashlib.sha256).digest(), blob[end:hl]):
        raise KeyError_("wrong key")
    n = 0 if pl == 0 else (pl + cs - 1) // cs
    total = hl + (0 if n == 0 else (n - 1) * enc_len(cs) + enc_len(pl - (n - 1) * cs))
    if len(blob) != total: raise FormatError("length")
    out, off = bytearray(), hl
    for i in range(n):
        plen = cs if i < n - 1 else pl - (n - 1) * cs
        el = enc_len(plen)
        raw = blob[off:off + el]; off += el
        iv, c, tag = raw[:16], raw[16:-MAC], raw[-MAC:]
        if not hmac.compare_digest(hmac.new(mk, struct.pack("<Q", i) + iv + c, hashlib.sha256).digest(), tag):
            raise FormatError("chunk %d auth" % i)
        d = Cipher(AES(ek), modes.CBC(iv)).decryptor()
        un = padding.PKCS7(128).unpadder()
        p = un.update(d.update(c) + d.finalize()) + un.finalize()
        assert len(p) == plen
        out += p
    return bytes(out), strs


# ---------------- legacy (from the original Cache.cs / Program.Encrypt) ----------------
def legacy_encrypt(data: bytes, code: str, chunk=1048576, info=b"\nIN(@--@)x(@--@)y(@--@)"):
    key = code.encode("utf-16-le")
    src, enc, body = [], [], bytearray()
    for i in range(0, len(data), chunk):
        part = data[i:i + chunk]
        pad = padding.PKCS7(64).padder()
        c = Cipher(TripleDES(key), modes.CBC(LEGACY_IV)).encryptor()
        ct = c.update(pad.update(part) + pad.finalize()) + c.finalize()
        src.append(len(part)); enc.append(len(ct)); body += ct
    body += info
    body += b"".join(struct.pack("<i", x) for x in src) + b"".join(struct.pack("<i", x) for x in enc)
    body += struct.pack("<i", len(src))
    return bytes(body)


def legacy_decrypt(blob: bytes, code: str):
    key = code.encode("utf-16-le")
    (n,) = struct.unpack("<i", blob[-4:])
    t = blob[-4 - 8 * n:-4]
    src = struct.unpack("<%di" % n, t[:4 * n]); enc = struct.unpack("<%di" % n, t[4 * n:])
    out, pos = bytearray(), 0
    for s, e in zip(src, enc):
        raw = blob[pos:pos + e]; pos += e
        d = Cipher(TripleDES(key), modes.CBC(LEGACY_IV)).decryptor()
        un = padding.PKCS7(64).unpadder()
        p = un.update(d.update(raw) + d.finalize()) + un.finalize()
        assert len(p) == s
        out += p
    return bytes(out)
