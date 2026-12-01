// LavinCrypt - .enc v2 container ("LV24ENC1")
// Source-shared (linked) by: Lavin24Player (net48), LavinEncrypter, LavinDecrypter (net8).
// Written in C# 7.3 style so every project can compile it unchanged.
//
// FILE LAYOUT (all integers little-endian)
//   0   8   magic "LV24ENC1"
//   8   4   headerLen  (total header size, incl. MAC)
//   12  4   chunkSize  (plaintext bytes per chunk, default 1 MiB)
//   16  8   plainLen   (original file size)
//   24  16  salt       (random, per file)
//   40  2+n originalName (UTF-8, file name only)
//       2+n productId    (UTF-8, optional)
//       2+n createdUtc   (UTF-8, ISO-8601)
//       32  headerMac = HMAC-SHA256(macKey, all header bytes before the MAC)
//   then chunk 0..N-1, each:  iv(16) | AES-256-CBC/PKCS7 ciphertext | tag(32)
//       tag = HMAC-SHA256(macKey, u64le(index) | iv | ciphertext)
//   Every chunk except the last has the same stored size => O(1) random access, no index table.
// KEYS:  PRK = HMAC(salt, UTF8(masterKey));  encKey = HMAC(PRK,"LV24-ENC"|0x01);  macKey = HMAC(PRK,"LV24-MAC"|0x01)
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace LavinCrypt
{
    public class LavinFormatException : Exception { public LavinFormatException(string m) : base(m) { } }
    public class LavinKeyException : Exception { public LavinKeyException(string m) : base(m) { } }

    public enum EncKind { Unknown = 0, Legacy = 1, V2 = 2 }

    public sealed class LavinEncHeader
    {
        public int ChunkSize;
        public long PlainLength;
        public byte[] Salt;
        public string OriginalName = "";
        public string ProductId = "";
        public string CreatedUtc = "";
        public int HeaderLength;
        public byte[] HeaderMac;   // 32 bytes
        public byte[] MacInput;    // bytes covered by the MAC

        public long ChunkCount
        {
            get { return PlainLength == 0 ? 0 : (PlainLength + ChunkSize - 1) / ChunkSize; }
        }

        public int PlainLengthOfChunk(long i)
        {
            long n = ChunkCount;
            if (i < 0 || i >= n) throw new ArgumentOutOfRangeException("i");
            if (i < n - 1) return ChunkSize;
            return (int)(PlainLength - (n - 1) * (long)ChunkSize);
        }

        public long OffsetOfChunk(long i)
        {
            return HeaderLength + i * LavinEnc.EncryptedLength(ChunkSize);
        }

        public long TotalFileLength
        {
            get
            {
                long n = ChunkCount;
                if (n == 0) return HeaderLength;
                return OffsetOfChunk(n - 1) + LavinEnc.EncryptedLength(PlainLengthOfChunk(n - 1));
            }
        }
    }

    public static class LavinEnc
    {
        public static readonly byte[] Magic = Encoding.ASCII.GetBytes("LV24ENC1");
        public const int DefaultChunkSize = 1048576;
        public const int MinChunkSize = 65536;
        public const int MaxChunkSize = 16 * 1048576;
        public const int FixedHeaderSize = 40;
        public const int MacSize = 32;
        public const int MinKeyLength = 16;

        /// <summary>Stored size of a chunk holding plainLen bytes: iv + padded ciphertext + tag.</summary>
        public static long EncryptedLength(int plainLen)
        {
            return 16L + ((plainLen / 16) + 1) * 16L + MacSize;
        }

        // ---------------------------------------------------------------- key handling
        public static void DeriveKeys(string masterKey, byte[] salt, out byte[] encKey, out byte[] macKey)
        {
            if (string.IsNullOrEmpty(masterKey)) throw new LavinKeyException("Key is empty.");
            byte[] ikm = Encoding.UTF8.GetBytes(masterKey);
            byte[] prk;
            using (HMACSHA256 h = new HMACSHA256(salt)) prk = h.ComputeHash(ikm);
            using (HMACSHA256 h2 = new HMACSHA256(prk))
            {
                encKey = h2.ComputeHash(Cat(Encoding.ASCII.GetBytes("LV24-ENC"), new byte[] { 1 }));
                macKey = h2.ComputeHash(Cat(Encoding.ASCII.GetBytes("LV24-MAC"), new byte[] { 1 }));
            }
        }

        /// <summary>Random 256-bit key as base64 (44 chars). Store it in the DarkKeyAuth panel as variable "video_key".</summary>
        public static string GenerateMasterKey()
        {
            byte[] b = new byte[32];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return Convert.ToBase64String(b);
        }

        // ---------------------------------------------------------------- helpers
        internal static byte[] Cat(byte[] a, byte[] b)
        {
            byte[] r = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, r, 0, a.Length);
            Buffer.BlockCopy(b, 0, r, a.Length, b.Length);
            return r;
        }

        internal static byte[] Hmac(byte[] key, params byte[][] parts)
        {
            using (HMACSHA256 h = new HMACSHA256(key))
            {
                int total = 0;
                foreach (byte[] p in parts) total += p.Length;
                byte[] all = new byte[total];
                int o = 0;
                foreach (byte[] p in parts) { Buffer.BlockCopy(p, 0, all, o, p.Length); o += p.Length; }
                return h.ComputeHash(all);
            }
        }

        internal static bool FixedEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int d = 0;
            for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i];
            return d == 0;
        }

        internal static byte[] U64(long v) { return BitConverter.IsLittleEndian ? BitConverter.GetBytes(v) : Reverse(BitConverter.GetBytes(v)); }
        private static byte[] Reverse(byte[] b) { Array.Reverse(b); return b; }

        public static int ReadFully(Stream s, byte[] buf, int off, int count)
        {
            int total = 0;
            while (total < count)
            {
                int n = s.Read(buf, off + total, count - total);
                if (n <= 0) break;
                total += n;
            }
            return total;
        }

        private static byte[] Str(string s, int maxChars)
        {
            s = s ?? "";
            if (s.Length > maxChars) s = s.Substring(0, maxChars);
            return Encoding.UTF8.GetBytes(s);
        }

        // ---------------------------------------------------------------- header I/O
        internal static byte[] BuildHeader(int chunkSize, long plainLen, byte[] salt, string name, string productId, string created, byte[] macKey)
        {
            byte[] n = Str(name, 255), p = Str(productId, 255), c = Str(created, 64);
            int len = FixedHeaderSize + 2 + n.Length + 2 + p.Length + 2 + c.Length + MacSize;
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                w.Write(Magic);
                w.Write((uint)len);
                w.Write((uint)chunkSize);
                w.Write((ulong)plainLen);
                w.Write(salt);
                w.Write((ushort)n.Length); w.Write(n);
                w.Write((ushort)p.Length); w.Write(p);
                w.Write((ushort)c.Length); w.Write(c);
                w.Flush();
                byte[] body = ms.ToArray();
                byte[] mac = Hmac(macKey, body);
                return Cat(body, mac);
            }
        }

        /// <summary>Parses the header at the start of the stream. Does not need the key.</summary>
        public static LavinEncHeader ReadHeader(Stream s)
        {
            s.Position = 0;
            byte[] fixedPart = new byte[FixedHeaderSize];
            if (ReadFully(s, fixedPart, 0, FixedHeaderSize) != FixedHeaderSize) throw new LavinFormatException("File too short.");
            for (int i = 0; i < 8; i++) if (fixedPart[i] != Magic[i]) throw new LavinFormatException("Not a Lavin .enc v2 file.");
            uint headerLen = BitConverter.ToUInt32(LeBytes(fixedPart, 8, 4), 0);
            uint chunkSize = BitConverter.ToUInt32(LeBytes(fixedPart, 12, 4), 0);
            ulong plainLen = BitConverter.ToUInt64(LeBytes(fixedPart, 16, 8), 0);
            if (headerLen < FixedHeaderSize + 6 + MacSize || headerLen > 8192) throw new LavinFormatException("Bad header length.");
            if (chunkSize < MinChunkSize || chunkSize > MaxChunkSize) throw new LavinFormatException("Bad chunk size.");
            if (plainLen > (ulong)long.MaxValue / 2) throw new LavinFormatException("Bad file size.");

            byte[] all = new byte[headerLen];
            Buffer.BlockCopy(fixedPart, 0, all, 0, FixedHeaderSize);
            if (ReadFully(s, all, FixedHeaderSize, (int)headerLen - FixedHeaderSize) != (int)headerLen - FixedHeaderSize)
                throw new LavinFormatException("Header truncated.");

            LavinEncHeader h = new LavinEncHeader();
            h.HeaderLength = (int)headerLen;
            h.ChunkSize = (int)chunkSize;
            h.PlainLength = (long)plainLen;
            h.Salt = new byte[16];
            Buffer.BlockCopy(all, 24, h.Salt, 0, 16);

            int pos = FixedHeaderSize;
            int end = (int)headerLen - MacSize;
            h.OriginalName = ReadStr(all, ref pos, end);
            h.ProductId = ReadStr(all, ref pos, end);
            h.CreatedUtc = ReadStr(all, ref pos, end);
            if (pos != end) throw new LavinFormatException("Header layout mismatch.");

            h.MacInput = new byte[end];
            Buffer.BlockCopy(all, 0, h.MacInput, 0, end);
            h.HeaderMac = new byte[MacSize];
            Buffer.BlockCopy(all, end, h.HeaderMac, 0, MacSize);
            return h;
        }

        private static byte[] LeBytes(byte[] src, int off, int n)
        {
            byte[] r = new byte[n];
            Buffer.BlockCopy(src, off, r, 0, n);
            if (!BitConverter.IsLittleEndian) Array.Reverse(r);
            return r;
        }

        private static string ReadStr(byte[] a, ref int pos, int end)
        {
            if (pos + 2 > end) throw new LavinFormatException("Header truncated.");
            int n = a[pos] | (a[pos + 1] << 8);
            pos += 2;
            if (pos + n > end) throw new LavinFormatException("Header truncated.");
            string s = Encoding.UTF8.GetString(a, pos, n);
            pos += n;
            return s;
        }

        // ---------------------------------------------------------------- detection
        public static EncKind Detect(string path)
        {
            using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] m = new byte[8];
                if (ReadFully(s, m, 0, 8) == 8)
                {
                    bool ok = true;
                    for (int i = 0; i < 8; i++) if (m[i] != Magic[i]) { ok = false; break; }
                    if (ok) return EncKind.V2;
                }
                return LegacyEnc.LooksLegacy(s) ? EncKind.Legacy : EncKind.Unknown;
            }
        }

        // ---------------------------------------------------------------- ENCRYPT
        /// <summary>Encrypts <paramref name="input"/> (must be seekable / have a Length) into <paramref name="output"/>.</summary>
        public static void Encrypt(Stream input, Stream output, string masterKey, string originalName, string productId,
                                   int chunkSize, Action<long, long> progress, CancellationToken ct)
        {
            if (chunkSize < MinChunkSize || chunkSize > MaxChunkSize) throw new ArgumentOutOfRangeException("chunkSize");
            if (string.IsNullOrEmpty(masterKey) || masterKey.Length < MinKeyLength)
                throw new LavinKeyException("Key must be at least " + MinKeyLength + " characters.");

            long total = input.Length;
            byte[] salt = new byte[16];
            byte[] encKey, macKey;
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(salt);
                DeriveKeys(masterKey, salt, out encKey, out macKey);

                string created = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
                byte[] header = BuildHeader(chunkSize, total, salt, Path.GetFileName(originalName ?? ""), productId, created, macKey);
                output.Write(header, 0, header.Length);

                long chunks = total == 0 ? 0 : (total + chunkSize - 1) / chunkSize;
                byte[] buf = new byte[chunkSize];
                byte[] iv = new byte[16];
                long done = 0;
                input.Position = 0;
                using (Aes aes = Aes.Create())
                {
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.KeySize = 256;
                    for (long i = 0; i < chunks; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        int want = (int)Math.Min((long)chunkSize, total - i * (long)chunkSize);
                        if (ReadFully(input, buf, 0, want) != want) throw new IOException("Input file changed while reading.");
                        rng.GetBytes(iv);
                        byte[] cipher;
                        using (ICryptoTransform enc = aes.CreateEncryptor(encKey, iv))
                            cipher = enc.TransformFinalBlock(buf, 0, want);
                        byte[] tag = Hmac(macKey, U64(i), iv, cipher);
                        output.Write(iv, 0, 16);
                        output.Write(cipher, 0, cipher.Length);
                        output.Write(tag, 0, tag.Length);
                        done += want;
                        if (progress != null) progress(done, total);
                    }
                }
            }
            output.Flush();
        }
    }

    /// <summary>Random-access reader for v2 files. Thread-safe: every ReadChunk opens its own stream.</summary>
    public sealed class LavinEncReader
    {
        private readonly Func<Stream> _open;
        private readonly byte[] _encKey;
        private readonly byte[] _macKey;
        public LavinEncHeader Header { get; private set; }

        public long Length { get { return Header.PlainLength; } }
        public int ChunkSize { get { return Header.ChunkSize; } }
        public long ChunkCount { get { return Header.ChunkCount; } }

        public static LavinEncReader Open(string path, string masterKey)
        {
            return new LavinEncReader(delegate { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }, masterKey);
        }

        public LavinEncReader(Func<Stream> open, string masterKey)
        {
            _open = open;
            using (Stream s = open())
            {
                Header = LavinEnc.ReadHeader(s);
                if (s.Length != Header.TotalFileLength) throw new LavinFormatException("File is truncated or has extra data.");
            }
            LavinEnc.DeriveKeys(masterKey, Header.Salt, out _encKey, out _macKey);
            byte[] expect = LavinEnc.Hmac(_macKey, Header.MacInput);
            if (!LavinEnc.FixedEquals(expect, Header.HeaderMac))
                throw new LavinKeyException("Wrong key (or damaged file).");
        }

        public byte[] ReadChunk(long index)
        {
            int plainLen = Header.PlainLengthOfChunk(index);
            int encLen = (int)LavinEnc.EncryptedLength(plainLen);
            byte[] raw = new byte[encLen];
            using (Stream s = _open())
            {
                s.Position = Header.OffsetOfChunk(index);
                if (LavinEnc.ReadFully(s, raw, 0, encLen) != encLen) throw new LavinFormatException("Chunk " + index + " truncated.");
            }
            byte[] iv = new byte[16];
            Buffer.BlockCopy(raw, 0, iv, 0, 16);
            int ctLen = encLen - 16 - LavinEnc.MacSize;
            byte[] cipher = new byte[ctLen];
            Buffer.BlockCopy(raw, 16, cipher, 0, ctLen);
            byte[] tag = new byte[LavinEnc.MacSize];
            Buffer.BlockCopy(raw, 16 + ctLen, tag, 0, LavinEnc.MacSize);

            byte[] expect = LavinEnc.Hmac(_macKey, LavinEnc.U64(index), iv, cipher);
            if (!LavinEnc.FixedEquals(expect, tag)) throw new LavinFormatException("Chunk " + index + " is corrupted (authentication failed).");

            byte[] plain;
            using (Aes aes = Aes.Create())
            {
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.KeySize = 256;
                using (ICryptoTransform dec = aes.CreateDecryptor(_encKey, iv))
                    plain = dec.TransformFinalBlock(cipher, 0, cipher.Length);
            }
            if (plain.Length != plainLen) throw new LavinFormatException("Chunk " + index + " has an unexpected length.");
            return plain;
        }
    }
}
