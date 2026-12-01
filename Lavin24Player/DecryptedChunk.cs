\xef\xbb\xbfusing System.Threading.Tasks;
using LavinCrypt;

namespace player
{
    /// <summary>One chunk decrypted on a pool thread. Reading <see cref="Data"/> waits for it (and re-throws any error).</summary>
    internal class DecryptedChunk
    {
        private readonly Task<byte[]> _task;

        public DecryptedChunk(LavinEncReader reader, long chunkIndex)
        {
            _task = Task.Run(() => reader.ReadChunk(chunkIndex));
        }

        public byte[] Data
        {
            get { return _task.GetAwaiter().GetResult(); }
        }
    }
}
