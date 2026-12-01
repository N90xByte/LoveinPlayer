// UI-free work: encrypt one file / decrypt one file. Output is written to "<name>.tmp" first and renamed on success,
// so a crash or cancel never leaves a half-written .enc/.mp4 behind.
using System;
using System.IO;
using System.Threading;
using LavinCrypt;

namespace LavinTools
{
    public static class Jobs
    {
        public static string Unique(string path)
        {
            if (!File.Exists(path)) return path;
            string d = Path.GetDirectoryName(path), n = Path.GetFileNameWithoutExtension(path), e = Path.GetExtension(path);
            for (int i = 1; ; i++)
            {
                string p = Path.Combine(d, n + " (" + i + ")" + e);
                if (!File.Exists(p)) return p;
            }
        }

        public static string SafeName(string name)
        {
            name = Path.GetFileName(name ?? "");              // strips any directory part => no path traversal
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim().TrimEnd('.');
        }

        /// <returns>full path of the created .enc file</returns>
        public static string EncryptFile(string src, string outDir, string key, string productId, bool verify, bool overwrite,
                                         Action<long, long> progress, CancellationToken ct)
        {
            if (LavinEnc.Detect(src) != EncKind.Unknown) throw new InvalidOperationException("این فایل از قبل رمز شده است.");
            string dir = string.IsNullOrWhiteSpace(outDir) ? Path.GetDirectoryName(Path.GetFullPath(src)) : outDir;
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, Path.GetFileNameWithoutExtension(src) + ".enc");
            if (!overwrite) target = Unique(target);
            string tmp = target + ".tmp";
            try
            {
                using (FileStream fi = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
                using (FileStream fo = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                    LavinEnc.Encrypt(fi, fo, key, Path.GetFileName(src), productId, LavinEnc.DefaultChunkSize, progress, ct);

                if (verify) Verify(src, tmp, key, ct);
                if (File.Exists(target)) File.Delete(target);   // only reachable when overwrite == true
                File.Move(tmp, target);
                return target;
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        /// <summary>Re-opens the new file with the key and compares every chunk with the original.</summary>
        private static void Verify(string src, string enc, string key, CancellationToken ct)
        {
            LavinEncReader rd = LavinEncReader.Open(enc, key);
            using (FileStream fi = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
            {
                byte[] buf = new byte[rd.ChunkSize];
                for (long i = 0; i < rd.ChunkCount; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    byte[] plain = rd.ReadChunk(i);
                    if (LavinEnc.ReadFully(fi, buf, 0, plain.Length) != plain.Length) throw new IOException("تأیید ناموفق: فایل اصلی تغییر کرده است.");
                    for (int k = 0; k < plain.Length; k++)
                        if (plain[k] != buf[k]) throw new IOException("تأیید ناموفق: داده‌ی رمزگشایی‌شده با فایل اصلی یکسان نیست (chunk " + i + ").");
                }
            }
        }

        /// <returns>full path of the restored video</returns>
        public static string DecryptFile(string src, string outDir, string key, string legacyKey, bool overwrite,
                                         Action<long, long> progress, CancellationToken ct, out string formatName)
        {
            EncKind kind = LavinEnc.Detect(src);
            string dir = string.IsNullOrWhiteSpace(outDir) ? Path.GetDirectoryName(Path.GetFullPath(src)) : outDir;
            Directory.CreateDirectory(dir);

            if (kind == EncKind.V2)
            {
                formatName = "v2";
                LavinEncReader rd = LavinEncReader.Open(src, key);
                string name = SafeName(rd.Header.OriginalName);
                if (name.Length == 0) name = Path.GetFileNameWithoutExtension(src) + ".mp4";
                return WriteOut(dir, name, overwrite, rd.Length, rd.ChunkCount, i => rd.ReadChunk(i), progress, ct);
            }
            if (kind == EncKind.Legacy)
            {
                formatName = "legacy";
                LegacyEnc lg = LegacyEnc.Open(src, legacyKey);
                string ext = FileSniffer.GuessExtension(lg.ReadChunk(0));
                string name = Path.GetFileNameWithoutExtension(src) + ext;
                return WriteOut(dir, name, overwrite, lg.Length, lg.ChunkCount, i => lg.ReadChunk((int)i), progress, ct);
            }
            throw new InvalidDataException("فرمت فایل شناخته نشد (نه v2 است و نه فرمت قدیمی).");
        }

        private static string WriteOut(string dir, string name, bool overwrite, long total, long chunks,
                                       Func<long, byte[]> read, Action<long, long> progress, CancellationToken ct)
        {
            string target = Path.Combine(dir, name);
            if (!overwrite) target = Unique(target);
            string tmp = target + ".tmp";
            try
            {
                long done = 0;
                using (FileStream fo = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    for (long i = 0; i < chunks; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        byte[] p = read(i);
                        fo.Write(p, 0, p.Length);
                        done += p.Length;
                        if (progress != null) progress(done, total);
                    }
                }
                if (File.Exists(target)) File.Delete(target);
                File.Move(tmp, target);
                return target;
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }
    }
}
