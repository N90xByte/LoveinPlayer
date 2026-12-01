using System;

namespace LavinCrypt
{
    /// <summary>Guesses the extension of a decrypted video from its first bytes (used for legacy files that store no name).</summary>
    public static class FileSniffer
    {
        public static string GuessExtension(byte[] head)
        {
            if (head == null || head.Length < 12) return ".mp4";
            if (head[4] == 'f' && head[5] == 't' && head[6] == 'y' && head[7] == 'p')
                return (head[8] == 'q' && head[9] == 't') ? ".mov" : ".mp4";
            if (head[0] == 0x1A && head[1] == 0x45 && head[2] == 0xDF && head[3] == 0xA3) return ".mkv";
            if (head[0] == 'R' && head[1] == 'I' && head[2] == 'F' && head[3] == 'F' && head[8] == 'A' && head[9] == 'V' && head[10] == 'I') return ".avi";
            if (head[0] == 0x00 && head[1] == 0x00 && head[2] == 0x01 && (head[3] == 0xBA || head[3] == 0xB3)) return ".mpg";
            if (head[0] == 0x30 && head[1] == 0x26 && head[2] == 0xB2 && head[3] == 0x75) return ".wmv";
            if (head[0] == 'F' && head[1] == 'L' && head[2] == 'V') return ".flv";
            if (head[0] == 'O' && head[1] == 'g' && head[2] == 'g' && head[3] == 'S') return ".ogv";
            return ".mp4";
        }
    }
}
