\xef\xbb\xbfusing System;
using System.Collections.Generic;
using LavinCrypt;

namespace player
{
    /// <summary>
    /// Decrypted-chunk cache in front of a LavinEncReader (.enc v2).
    /// LRU with read-ahead. The chunk currently being read is never evicted, failed chunks are not cached.
    /// </summary>
    internal class Cache
    {
        private const int MaxChunks = 16;          // 16 MiB with the default 1 MiB chunks
        private const int ReadAhead = 4;
        private readonly LavinEncReader _reader;
        private readonly Dictionary<long, DecryptedChunk> _chunks = new Dictionary<long, DecryptedChunk>();
        private readonly LinkedList<long> _lru = new LinkedList<long>();   // first = least recently used
        private readonly object _lock = new object();
        private long _lastProtectionCheck;

        /// <exception cref="LavinKeyException">wrong key</exception>
        /// <exception cref="LavinFormatException">not a v2 file / damaged</exception>
        public Cache(string encryptedVideoFilePath, string masterKey)
        {
            _reader = LavinEncReader.Open(encryptedVideoFilePath, masterKey);
        }

        public long Length { get { return _reader.Length; } }
        public int ChunkSize { get { return _reader.ChunkSize; } }
        public long ChunkCount { get { return _reader.ChunkCount; } }
        public string ProductId { get { return _reader.Header.ProductId; } }

        public long GetSourceChunkLength(long chunkIndex)
        {
            return _reader.Header.PlainLengthOfChunk(chunkIndex);
        }

        private DecryptedChunk GetOrAdd(long index)
        {
            DecryptedChunk c;
            if (_chunks.TryGetValue(index, out c))
            {
                _lru.Remove(index); _lru.AddLast(index);      // touch
                return c;
            }
            c = new DecryptedChunk(_reader, index);
            _chunks[index] = c;
            _lru.AddLast(index);
            while (_chunks.Count > MaxChunks && _lru.First != null && _lru.First.Value != index)
            {
                _chunks.Remove(_lru.First.Value);
                _lru.RemoveFirst();
            }
            return c;
        }

        public byte[] GetDecryptedChunk(long chunkIndex)
        {
            DecryptedChunk current;
            lock (_lock)
            {
                current = GetOrAdd(chunkIndex);
                for (long i = chunkIndex + 1; i <= chunkIndex + ReadAhead && i < ChunkCount; i++)
                    if (!_chunks.ContainsKey(i)) GetOrAdd(i);
                GetOrAdd(chunkIndex);                           // keep the requested chunk most-recent after read-ahead
            }

            CheckEnvironmentThrottled();

            try { return current.Data; }
            catch
            {
                lock (_lock)
                {
                    DecryptedChunk c;
                    if (_chunks.TryGetValue(chunkIndex, out c) && ReferenceEquals(c, current)) { _chunks.Remove(chunkIndex); _lru.Remove(chunkIndex); }
                }
                throw;
            }
        }

        /// <summary>The old code enumerated ALL processes on EVERY 1 MiB chunk. Now at most once per 2 seconds.</summary>
        private void CheckEnvironmentThrottled()
        {
            long now = Environment.TickCount;
            if (now - _lastProtectionCheck < 2000 && _lastProtectionCheck != 0) return;
            _lastProtectionCheck = now;
            int code = Program.check_software();
            if (code != 0) Program.ReportProtectionViolation(code);
        }
    }
}
