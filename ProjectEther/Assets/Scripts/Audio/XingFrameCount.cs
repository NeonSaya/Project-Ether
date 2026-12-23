using System;
using System.IO;
using System.Threading;

namespace OsuVR
{
    /// <summary>仅处理声明零帧且实际有完整音频帧的 MP3。只读原文件，复制后只补四个计数字节。</summary>
    internal sealed class XingFrameCount : IDisposable
    {
        internal string FilePath { get; private set; }

        private XingFrameCount(string path) => FilePath = path;

        private static readonly int[] V1 =
        {
            0,
            32,
            40,
            48,
            56,
            64,
            80,
            96,
            112,
            128,
            160,
            192,
            224,
            256,
            320,
            0,
        };
        private static readonly int[] V2 =
        {
            0,
            8,
            16,
            24,
            32,
            40,
            48,
            56,
            64,
            80,
            96,
            112,
            128,
            144,
            160,
            0,
        };
        private static readonly int[] Hz = { 44100, 48000, 32000 };

        // 在工作线程顺序扫描。跳过 ID3v2 元数据，不在封面、歌词或者压缩数据里搜索魔数。
        internal static XingFrameCount CreateCopy(
            string source,
            string cache,
            CancellationToken token
        )
        {
            using var file = new FileStream(
                source,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                65536,
                FileOptions.SequentialScan
            );
            var data = new byte[2048];
            if (!Read(file, data, 10))
                return null;
            int start = 0;
            if (data[0] == 'I' && data[1] == 'D' && data[2] == '3')
            {
                if (data[3] < 2 || data[3] > 4)
                    return null;
                for (int i = 6; i <= 9; i++)
                {
                    if (data[i] >= 128)
                        return null;
                    start = (start << 7) | data[i];
                }
                start += data[3] == 4 && (data[5] & 16) != 0 ? 20 : 10;
            }
            file.Position = start;
            if (!Read(file, data, 4) || !Header(data, out int size, out int format))
                return null;
            bool mono = (data[3] & 0xc0) == 0xc0;
            bool mpeg1 = (data[1] & 24) == 24;
            int sideBytes = mpeg1 ? (mono ? 17 : 32) : (mono ? 9 : 17);
            if (size < 4 + sideBytes + 12 || !Read(file, data, size - 4))
                return null;
            int tag = sideBytes;
            bool xing =
                data[tag] == 'X'
                && data[tag + 1] == 'i'
                && data[tag + 2] == 'n'
                && data[tag + 3] == 'g';
            bool info =
                data[tag] == 'I'
                && data[tag + 1] == 'n'
                && data[tag + 2] == 'f'
                && data[tag + 3] == 'o';
            if (
                (!xing && !info)
                || (data[tag + 7] & 1) == 0
                || (data[tag + 8] | data[tag + 9] | data[tag + 10] | data[tag + 11]) != 0
            )
                return null;

            int count = 0;
            while (file.Position < file.Length)
            {
                token.ThrowIfCancellationRequested();
                if (!Read(file, data, 4))
                    return null;
                // 末尾的 ID3v1 不算作音频，截断帧或未知尾部不猜长度。
                if (
                    file.Length - file.Position == 124
                    && data[0] == 'T'
                    && data[1] == 'A'
                    && data[2] == 'G'
                )
                    break;
                if (
                    !Header(data, out int n, out int found)
                    || found != format
                    || !Read(file, data, n - 4)
                )
                    return null;
                if (++count > int.MaxValue / (mpeg1 ? 1152 : 576))
                    return null;
            }
            if (count == 0)
                return null;

            token.ThrowIfCancellationRequested();
            string path = Path.Combine(
                cache,
                "Ether-Xing-" + Guid.NewGuid().ToString("N") + ".mp3"
            );
            XingFrameCount owned = null;
            try
            {
                using var copy = new FileStream(
                    path,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None
                );
                owned = new XingFrameCount(path);
                file.Position = 0;
                var block = new byte[65536];
                int length;
                while ((length = file.Read(block, 0, block.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    copy.Write(block, 0, length);
                }
                copy.Position = start + 4 + sideBytes + 8;
                for (int shift = 24; shift >= 0; shift -= 8)
                    copy.WriteByte((byte)(count >> shift));
                return owned;
            }
            catch
            {
                owned?.Dispose();
                throw;
            }
        }

        private static bool Header(byte[] b, out int size, out int format)
        {
            size = 0;
            int version = (b[1] >> 3) & 3;
            int rate = (b[2] >> 2) & 3;
            format = version * 4 + rate;
            // 同步字、MPEG 版本、Layer III 与采样率必须有效。自由码率没有可靠的帧边界。
            if (b[0] != 255 || (b[1] & 0xe6) != 0xe2 || version == 1 || rate == 3)
                return false;
            int bitrate = (version == 3 ? V1 : V2)[b[2] >> 4];
            if (bitrate == 0)
                return false;
            int hz =
                Hz[rate]
                >> (
                    version == 3 ? 0
                    : version == 2 ? 1
                    : 2
                );
            size = (version == 3 ? 144000 : 72000) * bitrate / hz + ((b[2] >> 1) & 1);
            return size >= 24 && size <= b.Length;
        }

        private static bool Read(Stream source, byte[] data, int size)
        {
            int offset = 0;
            while (offset < size)
            {
                int n = source.Read(data, offset, size - offset);
                if (n == 0)
                    return false;
                offset += n;
            }
            return true;
        }

        // 缓存路径来自本类的 CreateNew，外部不能传入待清理路径。
        public void Dispose()
        {
            if (FilePath == null)
                return;
            try
            {
                File.Delete(FilePath);
                FilePath = null;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
