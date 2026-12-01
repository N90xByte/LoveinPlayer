#!/usr/bin/env python3
"""Lavin .enc v2 - command line Encrypter/Decrypter (same format as LavinEncrypter.exe / the player).
Needs:  pip install cryptography        (Python 3.8+)

  python lavin_cli.py genkey
  python lavin_cli.py encrypt --key "KEY" [--product 100] [--out DIR] file1.mp4 folder ...
  python lavin_cli.py decrypt --key "KEY" [--out DIR] file1.enc ...
  python lavin_cli.py decrypt --legacy-key rtkxoczd old.enc        (old-format files)
  KEY may also be given as  --key-file key.txt  or env LAVIN_KEY.
"""
import argparse, base64, datetime, hashlib, hmac, os, struct, sys, warnings
warnings.filterwarnings("ignore")
from cryptography.hazmat.primitives import padding
from cryptography.hazmat.primitives.ciphers import Cipher, modes
from cryptography.hazmat.primitives.ciphers.algorithms import AES

MAGIC, MAC, CS_DEFAULT = b"LV24ENC1", 32, 1048576
VIDEO = {".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".mpg", ".mpeg", ".3gp", ".m4v", ".webm", ".ts", ".ivf", ".wmd", ".ogv"}
LEGACY_IV = bytes([61, 18, 233, 140, 234, 36, 97, 240])

def enc_len(n): return 16 + (n // 16 + 1) * 16 + MAC
def derive(key, salt):
    prk = hmac.new(salt, key.encode(), hashlib.sha256).digest()
    return (hmac.new(prk, b"LV24-ENC\x01", hashlib.sha256).digest(), hmac.new(prk, b"LV24-MAC\x01", hashlib.sha256).digest())
def unique(p):
    if not os.path.exists(p): return p
    b, e = os.path.splitext(p); i = 1
    while os.path.exists("%s (%d)%s" % (b, i, e)): i += 1
    return "%s (%d)%s" % (b, i, e)
def safe(name):
    name = os.path.basename(name.replace("\\", "/"))
    return "".join("_" if c in '<>:"/\\|?*' or ord(c) < 32 else c for c in name).strip().rstrip(".")
def kind(path):
    with open(path, "rb") as f:
        if f.read(8) == MAGIC: return "v2"
        size = os.path.getsize(path)
        if size < 12: return "plain"
        f.seek(size - 4); n = struct.unpack("<i", f.read(4))[0]
        if 0 < n < 20000000 and 8 * n + 4 <= size:
            f.seek(size - 4 - 8 * n); t = f.read(8 * n)
            src, enc = struct.unpack("<%di" % n, t[:4 * n]), struct.unpack("<%di" % n, t[4 * n:])
            if all(0 < s <= e and e % 8 == 0 and e >= 8 for s, e in zip(src, enc)) and sum(enc) <= size - 4 - 8 * n: return "legacy"
    return "plain"

def encrypt_file(src, key, product, outdir):
    if kind(src) != "plain": raise SystemExit("already encrypted: " + src)
    total, salt = os.path.getsize(src), os.urandom(16)
    ek, mk = derive(key, salt)
    n, p, c = safe(os.path.basename(src)).encode()[:255], product.encode()[:255], datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ").encode()
    hl = 40 + 6 + len(n) + len(p) + len(c) + MAC
    body = MAGIC + struct.pack("<IIQ", hl, CS_DEFAULT, total) + salt + struct.pack("<H", len(n)) + n + struct.pack("<H", len(p)) + p + struct.pack("<H", len(c)) + c
    dst = unique(os.path.join(outdir or os.path.dirname(os.path.abspath(src)), os.path.splitext(os.path.basename(src))[0] + ".enc"))
    tmp = dst + ".tmp"
    try:
        with open(src, "rb") as fi, open(tmp, "wb") as fo:
            fo.write(body + hmac.new(mk, body, hashlib.sha256).digest())
            i = 0
            while True:
                part = fi.read(CS_DEFAULT)
                if not part: break
                iv = os.urandom(16); pd = padding.PKCS7(128).padder(); e = Cipher(AES(ek), modes.CBC(iv)).encryptor()
                ct = e.update(pd.update(part) + pd.finalize()) + e.finalize()
                fo.write(iv + ct + hmac.new(mk, struct.pack("<Q", i) + iv + ct, hashlib.sha256).digest()); i += 1
        os.replace(tmp, dst)
    finally:
        if os.path.exists(tmp): os.remove(tmp)
    return dst

def decrypt_v2(src, key, outdir):
    with open(src, "rb") as f:
        h = f.read(40)
        if h[:8] != MAGIC: raise ValueError("not v2")
        hl, cs, pl = struct.unpack("<IIQ", h[8:24])
        if not (52 <= hl <= 8192 and 65536 <= cs <= 16 << 20): raise ValueError("bad header")
        h += f.read(hl - 40); salt = h[24:40]; pos, end, s = 40, hl - MAC, []
        for _ in range(3):
            (k,) = struct.unpack("<H", h[pos:pos + 2]); pos += 2; s.append(h[pos:pos + k].decode()); pos += k
        ek, mk = derive(key, salt)
        if pos != end or not hmac.compare_digest(hmac.new(mk, h[:end], hashlib.sha256).digest(), h[end:]): raise ValueError("wrong key or damaged header")
        n = (pl + cs - 1) // cs
        if os.path.getsize(src) != hl + (0 if n == 0 else (n - 1) * enc_len(cs) + enc_len(pl - (n - 1) * cs)): raise ValueError("file truncated")
        dst = unique(os.path.join(outdir or os.path.dirname(os.path.abspath(src)), safe(s[0]) or os.path.splitext(os.path.basename(src))[0] + ".mp4"))
        tmp = dst + ".tmp"
        try:
            with open(tmp, "wb") as fo:
                for i in range(n):
                    el = enc_len(cs if i < n - 1 else pl - (n - 1) * cs); raw = f.read(el)
                    iv, ct, tag = raw[:16], raw[16:-MAC], raw[-MAC:]
                    if not hmac.compare_digest(hmac.new(mk, struct.pack("<Q", i) + iv + ct, hashlib.sha256).digest(), tag): raise ValueError("chunk %d corrupted" % i)
                    d = Cipher(AES(ek), modes.CBC(iv)).decryptor(); u = padding.PKCS7(128).unpadder()
                    fo.write(u.update(d.update(ct) + d.finalize()) + u.finalize())
            os.replace(tmp, dst)
        finally:
            if os.path.exists(tmp): os.remove(tmp)
    return dst

def decrypt_legacy(src, code, outdir):
    from cryptography.hazmat.decrepit.ciphers.algorithms import TripleDES
    key = code.encode("utf-16-le")
    if len(key) not in (16, 24): raise ValueError("old key must be 8 or 12 chars")
    size = os.path.getsize(src)
    with open(src, "rb") as f:
        f.seek(size - 4); n = struct.unpack("<i", f.read(4))[0]; f.seek(size - 4 - 8 * n); t = f.read(8 * n)
        srcl, encl = struct.unpack("<%di" % n, t[:4 * n]), struct.unpack("<%di" % n, t[4 * n:])
        f.seek(0); out = bytearray()
        for s, e in zip(srcl, encl):
            d = Cipher(TripleDES(key), modes.CBC(LEGACY_IV)).decryptor(); u = padding.PKCS7(64).unpadder()
            try: p = u.update(d.update(f.read(e)) + d.finalize()) + u.finalize()
            except ValueError: raise ValueError("wrong legacy key")
            if len(p) != s: raise ValueError("wrong legacy key")
            out += p
    ext = ".mp4"; h = bytes(out[:12])
    if h[4:8] == b"ftyp": ext = ".mov" if h[8:10] == b"qt" else ".mp4"
    elif h[:4] == b"\x1aE\xdf\xa3": ext = ".mkv"
    elif h[:4] == b"RIFF" and h[8:11] == b"AVI": ext = ".avi"
    dst = unique(os.path.join(outdir or os.path.dirname(os.path.abspath(src)), os.path.splitext(os.path.basename(src))[0] + ext))
    open(dst, "wb").write(out); return dst

def expand(paths, enc):
    for p in paths:
        if os.path.isdir(p):
            for r, _, fs in os.walk(p):
                for f in fs:
                    e = os.path.splitext(f)[1].lower()
                    if (e == ".enc") == (not enc) and (not enc or e in VIDEO): yield os.path.join(r, f)
        else: yield p

def main():
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    a.add_argument("cmd", choices=["genkey", "encrypt", "decrypt"]); a.add_argument("files", nargs="*")
    a.add_argument("--key"); a.add_argument("--key-file"); a.add_argument("--legacy-key"); a.add_argument("--product", default=""); a.add_argument("--out")
    o = a.parse_intermixed_args()
    if o.cmd == "genkey": print(base64.b64encode(os.urandom(32)).decode()); return
    key = o.key or (open(o.key_file, encoding="utf-8").read().strip() if o.key_file else os.environ.get("LAVIN_KEY", ""))
    if o.out: os.makedirs(o.out, exist_ok=True)
    if o.cmd == "encrypt" and len(key) < 16: sys.exit("key must be >= 16 chars (use genkey)")
    ok = bad = 0
    for f in expand(o.files, o.cmd == "encrypt"):
        try:
            if o.cmd == "encrypt": r = encrypt_file(f, key, o.product, o.out)
            else:
                k = kind(f)
                r = decrypt_v2(f, key, o.out) if k == "v2" else decrypt_legacy(f, o.legacy_key or "", o.out) if k == "legacy" else (_ for _ in ()).throw(ValueError("not an .enc file"))
            print("OK  ", f, "->", r); ok += 1
        except Exception as e: print("FAIL", f, "-", e); bad += 1
    print("done: %d ok, %d failed" % (ok, bad)); sys.exit(1 if bad else 0)

if __name__ == "__main__": main()
