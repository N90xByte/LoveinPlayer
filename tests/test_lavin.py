import hashlib, json, os, random, sys
sys.path.insert(0, os.path.dirname(__file__))
import lavin_enc as L

KEY = "Zk3pQ9vT1xW7yB5nC2mH8dR4sF6gJ0aL+/EuIoPqTyU="
ok = 0
def check(name, cond):
    global ok
    assert cond, name
    ok += 1
    print("  ok  -", name)

rnd = random.Random(7)
def blob(n): return bytes(rnd.getrandbits(8) for _ in range(n))

CS = 65536
for size in (0, 1, 15, 16, 17, CS - 1, CS, CS + 1, 3 * CS, 3 * CS + 123):
    d = blob(size)
    e = L.encrypt_v2(d, KEY, "a.mp4", "100", CS)
    p, meta = L.decrypt_v2(e, KEY)
    check("roundtrip size=%d" % size, p == d and meta[0] == "a.mp4" and meta[1] == "100")

d = blob(2 * CS + 5)
e = L.encrypt_v2(d, KEY, chunk_size=CS)
try: L.decrypt_v2(e, KEY + "x"); check("wrong key rejected", False)
except L.KeyError_: check("wrong key rejected", True)
t = bytearray(e); t[len(t) // 2] ^= 1
try: L.decrypt_v2(bytes(t), KEY); check("tamper detected", False)
except L.FormatError: check("tamper detected", True)
try: L.decrypt_v2(e[:-1], KEY); check("truncation detected", False)
except L.FormatError: check("truncation detected", True)
t = bytearray(e); t[10] ^= 1
try: L.decrypt_v2(bytes(t), KEY); check("header tamper detected", False)
except (L.FormatError, L.KeyError_): check("header tamper detected", True)
check("same plaintext -> different ciphertext", L.encrypt_v2(d, KEY, chunk_size=CS) != L.encrypt_v2(d, KEY, chunk_size=CS))

for size in (1, 5000, 70000, 3 * 1048576 + 7):
    d = blob(size)
    e = L.legacy_encrypt(d, "rtkxoczd")
    check("legacy roundtrip size=%d" % size, L.legacy_decrypt(e, "rtkxoczd") == d)

# ---- fixed vectors for cross-checking the C# implementation (--selftest) ----
d = bytes((i * 31 + 7) & 0xFF for i in range(150000))
salt = bytes(range(16))
ivs = [bytes([0xA0 + i] * 16) for i in range(3)]
e = L.encrypt_v2(d, KEY, "sample.mp4", "100", CS, salt=salt, ivs=ivs, created="2026-01-01T00:00:00Z")
ek, mk = L.derive(KEY, salt)
leg = L.legacy_encrypt(d, "rtkxoczd", chunk=CS)
out = os.path.join(os.path.dirname(__file__), "vectors")
os.makedirs(out, exist_ok=True)
open(os.path.join(out, "sample_v2.enc"), "wb").write(e)
open(os.path.join(out, "sample_legacy.enc"), "wb").write(leg)
json.dump({
    "masterKey": KEY, "legacyKey": "rtkxoczd", "saltHex": salt.hex(), "encKeyHex": ek.hex(), "macKeyHex": mk.hex(),
    "plainSha256": hashlib.sha256(d).hexdigest(), "plainLength": len(d), "chunkSize": CS,
    "v2File": "sample_v2.enc", "legacyFile": "sample_legacy.enc", "originalName": "sample.mp4", "productId": "100",
}, open(os.path.join(out, "vectors.json"), "w"), indent=2)
print("\nALL %d CHECKS PASSED  (v2 sample = %d bytes, legacy sample = %d bytes)" % (ok, len(e), len(leg)))
