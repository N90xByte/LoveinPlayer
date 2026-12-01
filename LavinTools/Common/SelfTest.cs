// Run:  LavinEncrypter.exe --selftest <folder with vectors.json>   (the folder is shipped in tests\vectors)
// Proves that THIS C# build reads files produced by the Python reference implementation (and vice-versa the format math).
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using LavinCrypt;

namespace LavinTools
{
    public static class SelfTest
    {
        private static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }

        public static string Run(string dir)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                JsonElement v = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "vectors.json"))).RootElement;
                string key = v.GetProperty("masterKey").GetString();
                string legacy = v.GetProperty("legacyKey").GetString();
                string want = v.GetProperty("plainSha256").GetString();
                byte[] salt = new byte[16];
                string sh = v.GetProperty("saltHex").GetString();
                for (int i = 0; i < 16; i++) salt[i] = Convert.ToByte(sh.Substring(i * 2, 2), 16);

                byte[] ek, mk;
                LavinEnc.DeriveKeys(key, salt, out ek, out mk);
                Check(sb, "KDF encKey", Hex(ek) == v.GetProperty("encKeyHex").GetString());
                Check(sb, "KDF macKey", Hex(mk) == v.GetProperty("macKeyHex").GetString());

                string f2 = Path.Combine(dir, v.GetProperty("v2File").GetString());
                Check(sb, "detect v2", LavinEnc.Detect(f2) == EncKind.V2);
                LavinEncReader r = LavinEncReader.Open(f2, key);
                Check(sb, "v2 sha256 equals Python's", Sha(r.ChunkCount, i => r.ReadChunk(i)) == want);
                Check(sb, "v2 original name", r.Header.OriginalName == v.GetProperty("originalName").GetString());
                bool wrong = false;
                try { LavinEncReader.Open(f2, key + "x"); } catch (LavinKeyException) { wrong = true; }
                Check(sb, "v2 wrong key rejected", wrong);

                string fl = Path.Combine(dir, v.GetProperty("legacyFile").GetString());
                Check(sb, "detect legacy", LavinEnc.Detect(fl) == EncKind.Legacy);
                LegacyEnc lg = LegacyEnc.Open(fl, legacy);
                Check(sb, "legacy sha256 equals Python's", Sha(lg.ChunkCount, i => lg.ReadChunk((int)i)) == want);

                // C# -> C# round trip with the real writer
                byte[] data = new byte[300001];
                new Random(5).NextBytes(data);
                string tmp = Path.Combine(Path.GetTempPath(), "lavin_selftest_" + Guid.NewGuid().ToString("N") + ".enc");
                try
                {
                    using (MemoryStream ms = new MemoryStream(data))
                    using (FileStream fo = File.Create(tmp))
                        LavinEnc.Encrypt(ms, fo, key, "x.mp4", "100", LavinEnc.DefaultChunkSize / 16, null, CancellationToken.None);
                    LavinEncReader r2 = LavinEncReader.Open(tmp, key);
                    Check(sb, "C# encrypt -> C# decrypt", Sha(r2.ChunkCount, i => r2.ReadChunk(i)) == Hex(SHA256.HashData(data)));
                    Check(sb, "stored size matches format math", new FileInfo(tmp).Length == r2.Header.TotalFileLength);
                }
                finally { try { File.Delete(tmp); } catch { } }
            }
            catch (Exception ex) { sb.AppendLine("ERROR: " + ex.Message); }
            return sb.ToString();
        }

        private static string Sha(long chunks, Func<long, byte[]> read)
        {
            using (IncrementalHash h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                for (long i = 0; i < chunks; i++) h.AppendData(read(i));
                return Hex(h.GetHashAndReset());
            }
        }

        private static void Check(StringBuilder sb, string name, bool ok) { sb.AppendLine((ok ? "PASS  " : "FAIL  ") + name); }
    }
}
