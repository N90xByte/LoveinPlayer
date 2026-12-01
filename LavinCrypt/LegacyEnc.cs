// Read-only support for the OLD Lavin24 .enc layout (so old files can be converted back / re-encrypted).
// Layout (taken from the original Cache.cs):
//   [enc chunk 0][enc chunk 1]...[...anything, e.g. the "(@--@)" info line...]
//   [int32 srcLen * N][int32 encLen * N][int32 N]          <- last 8*N+4 bytes
// Each chunk: 3DES-CBC, PKCS7, key = UTF-16LE bytes of the activation code, fixed IV.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LavinCrypt
{
    public sealed class LegacyEnc
    {
        private static readonly byte[] IV = new byte[] { 61, 18, 233, 140, 234, 36, 97, 240 };
        private readonly string _path;
        private readonly byte[] _key;
        private readonly int[] _src;
        private readonly int[] _enc;
        private readonly long[] _pos;
        public long Length { get; private set; }
        public int ChunkCount { get { return _src.Length; } }

        private LegacyEnc(string path, byte[] key, int[] src, int[] enc, long[] pos)
        {
            _path = path; _key = key; _src = src; _enc = enc; _pos = pos;
            long t = 0; foreach (int x in src) t += x; Length = t;
        }

        private static bool ReadTables(Stream s, out int[] src, out int[] enc, out long[] pos)
        {
            src = null; enc = null; pos = null;
            long len = s.Length;
            if (len < 12) return false;
            byte[] b4 = new byte[4];
            s.Position = len - 4;
            if (LavinEnc.ReadFully(s, b4, 0, 4) != 4) return false;
            int count = BitConverter.ToInt32(b4, 0);
            if (count <= 0 || count > 20000000) return false;
            long table = 8L * count;
            if (table + 4 > len) return false;
            byte[] raw = new byte[table];
            s.Position = len - 4 - table;
            if (LavinEnc.ReadFully(s, raw, 0, raw.Length) != raw.Length) return false;
            src = new int[count]; enc = new int[count]; pos = new long[count];
            long sum = 0;
            for (int i = 0; i < count; i++)
            {
                src[i] = BitConverter.ToInt32(raw, i * 4);
                enc[i] = BitConverter.ToInt32(raw, count * 4 + i * 4);
                if (src[i] <= 0 || enc[i] < 8 || enc[i] % 8 != 0 || src[i] > enc[i] || enc[i] > 128 * 1024 * 1024) return false;
                pos[i] = sum;
                sum += enc[i];
            }
            return sum <= len - 4 - table;
        }

        public static bool LooksLegacy(Stream s)
        {
            int[] a, b; long[] c;
            try { return ReadTables(s, out a, out b, out c); } catch { return false; }
        }

        public static LegacyEnc Open(string path, string activationCode)
        {
            if (string.IsNullOrEmpty(activationCode)) throw new LavinKeyException("Old activation code (key) is empty.");
            byte[] key = Encoding.Unicode.GetBytes(activationCode);
            if (key.Length != 16 && key.Length != 24)
                throw new LavinKeyException("Old key must be 8 or 12 characters long (16/24 bytes as UTF-16).");
            int[] src, enc; long[] pos;
            using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                if (!ReadTables(s, out src, out enc, out pos)) throw new LavinFormatException("Not a legacy Lavin .enc file.");
            return new LegacyEnc(path, key, src, enc, pos);
        }

        public byte[] ReadChunk(int i)
        {
            byte[] raw = new byte[_enc[i]];
            using (FileStream s = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                s.Position = _pos[i];
                if (LavinEnc.ReadFully(s, raw, 0, raw.Length) != raw.Length) throw new LavinFormatException("Chunk " + i + " truncated.");
            }
            byte[] plain;
            try
            {
                using (TripleDES t = TripleDES.Create())
                {
                    t.Mode = CipherMode.CBC;
                    t.Padding = PaddingMode.PKCS7;
                    using (ICryptoTransform d = t.CreateDecryptor(_key, IV))
                        plain = d.TransformFinalBlock(raw, 0, raw.Length);
                }
            }
            catch (CryptographicException) { throw new LavinKeyException("Wrong key for the old format (padding check failed)."); }
            if (plain.Length != _src[i]) throw new LavinKeyException("Wrong key for the old format (length mismatch).");
            return plain;
        }
    }
}
