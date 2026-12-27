using System;
using System.IO;
using System.Threading;
using StbImageSharp;
using UnityEngine;

namespace OsuVR.Storyboard
{
    /// <summary>解码只处理普通字节。纹理创建、日志和释放都在主线程完成。</summary>
    internal static class SBTextureDecoder
    {
        // StbImageSharp 的失败原因和翻转设置是进程共享字段，背景和故事板共用这把锁。
        private static readonly object DecoderLock = new object();
        private const int PrefetchFileLimit = 32 * 1024 * 1024;
        internal const long SingleImageLimit = 64L * 1024 * 1024;

        internal readonly struct Pixels
        {
            internal readonly ImageResult Image;
            internal readonly string Error;
            internal readonly bool Opaque;

            internal Pixels(ImageResult image, string error, bool opaque = false)
            {
                Image = image;
                Error = error;
                Opaque = opaque;
            }
        }

        // 文件头只做有界检查，不能把截短的 JPEG 交给需要完整数据的解码器。
        internal static bool TryGetSize(string path, byte[] header, out Vector2Int size)
        {
            size = default;
            try
            {
                int n;
                using (var file = File.OpenRead(path))
                {
                    if (file.Length > PrefetchFileLimit)
                        return false;
                    n = file.Read(header, 0, header.Length);
                }
                return ReadHeader(header, n, out size);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool ReadHeader(
            byte[] bytes,
            int count,
            out Vector2Int size,
            bool complete = false
        )
        {
            size = default;
            int U16(int i) => (bytes[i] << 8) | bytes[i + 1];
            uint U32(int i) => ((uint)U16(i) << 16) | (uint)U16(i + 2);
            if (
                count >= 33
                && U32(0) == 0x89504e47
                && U32(4) == 0x0d0a1a0a
                && U32(8) == 13
                && U32(12) == 0x49484452
            )
            {
                size = new Vector2Int(
                    (int)Math.Min((uint)int.MaxValue, U32(16)),
                    (int)Math.Min((uint)int.MaxValue, U32(20))
                );
                return size.x > 0 && size.y > 0;
            }

            if (count < 4 || U16(0) != 0xffd8)
                return false;
            // 完整文件也要验证每段没有超出文件尾。截断的 APP1 可能让 STB 一直等待数据。
            int p = 2;
            bool scan = false;
            bool sawScan = false;
            while (p < count)
            {
                if (scan)
                    p = Array.IndexOf(bytes, (byte)0xff, p, count - p);
                if (p < 0 || bytes[p] != 0xff)
                    return false;
                while (p < count && bytes[p] == 0xff)
                    p++;
                if (p == count)
                    return false;
                byte marker = bytes[p++];
                if (marker == 0xd9)
                    return sawScan && size.x > 0 && size.y > 0;
                // 熵编码区间的转义字节与重启标记没有长度字段。
                if (scan && (marker == 0 || (marker >= 0xd0 && marker <= 0xd7)))
                    continue;
                if (count - p < 2)
                    return false;
                int length = U16(p);
                // APP1 中可能还嵌着缩略图。只跳整段，长 EXIF 回退到完整解码。
                if (length < 2 || length > count - p)
                    return false;
                if (marker == 0xc0 || marker == 0xc1 || marker == 0xc2)
                {
                    if (length < 8 || length != 8 + 3 * bytes[p + 7] || bytes[p + 2] != 8)
                        return false;
                    size = new Vector2Int(U16(p + 5), U16(p + 3));
                    if (!complete)
                        return size.x > 0 && size.y > 0;
                }
                scan = marker == 0xda;
                if (scan)
                {
                    if (length < 6 || length != 6 + 2 * bytes[p + 2])
                        return false;
                    sawScan = true;
                }
                p += length;
            }
            return false;
        }

        internal static Pixels Read(string path, int maxSize, CancellationToken token = default)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                byte[] bytes;
                using (var file = File.OpenRead(path))
                {
                    if (token.CanBeCanceled && file.Length > PrefetchFileLimit)
                        return default;
                    bytes = new byte[checked((int)file.Length)];
                    int offset = 0;
                    while (offset < bytes.Length)
                    {
                        token.ThrowIfCancellationRequested();
                        int count = file.Read(
                            bytes,
                            offset,
                            Math.Min(65536, bytes.Length - offset)
                        );
                        if (count == 0)
                            throw new EndOfStreamException();
                        offset += count;
                    }
                }

                bool known = ReadHeader(bytes, bytes.Length, out var size, true);
                if (!known && bytes.Length >= 2 && bytes[0] == 0xff && bytes[1] == 0xd8)
                    throw new InvalidDataException("JPEG 标记无效或文件被截断");
                if (
                    size.x > maxSize
                    || size.y > maxSize
                    || (long)size.x * size.y > int.MaxValue / 4
                )
                    throw new NotSupportedException("纹理超出设备尺寸上限");
                if (token.CanBeCanceled && (!known || 4L * size.x * size.y > SingleImageLimit))
                    return default;

                ImageResult image;
                lock (DecoderLock)
                {
                    token.ThrowIfCancellationRequested();
                    image = ImageResult.FromMemory(bytes, ColorComponents.RedGreenBlueAlpha);
                }
                if (image.Width > maxSize || image.Height > maxSize)
                    throw new NotSupportedException("纹理超出设备尺寸上限");

                // STB 按从上到下排列，Unity 原始纹理从底行开始。
                int stride = checked(image.Width * 4);
                var row = new byte[stride];
                for (int y = 0; y < image.Height / 2; y++)
                {
                    token.ThrowIfCancellationRequested();
                    int top = y * stride;
                    int bottom = (image.Height - 1 - y) * stride;
                    Buffer.BlockCopy(image.Data, top, row, 0, stride);
                    Buffer.BlockCopy(image.Data, bottom, image.Data, top, stride);
                    Buffer.BlockCopy(row, 0, image.Data, bottom, stride);
                }
                // STB 输出始终为 RGBA。任一像素带透明度就不能用作遮挡依据。
                for (int i = 3; i < image.Data.Length; i += 4)
                    if (image.Data[i] != 255)
                        return new Pixels(image, null);
                return new Pixels(image, null, true);
            }
            catch (OperationCanceledException)
            {
                return default;
            }
            catch (Exception e)
            {
                return new Pixels(null, e.Message);
            }
        }

        internal static Texture2D Upload(string path, Pixels pixels)
        {
            if (pixels.Image == null)
            {
                Debug.LogWarning($"[SBRenderer] 纹理加载异常: {path}, {pixels.Error}");
                return null;
            }

            Texture2D texture = null;
            try
            {
                var image = pixels.Image;
                // 解码结果完整覆盖基础级，Apply 生成全部 mip 后才交给渲染器。
                texture = new Texture2D(
                    image.Width,
                    image.Height,
                    TextureFormat.RGBA32,
                    true,
                    true,
                    createUninitialized: true
                );
                texture.SetPixelData(image.Data, 0);
                texture.Apply(true, true);
                texture.filterMode = FilterMode.Trilinear;
                texture.anisoLevel = 1;
                texture.wrapMode = TextureWrapMode.Clamp;
                return texture;
            }
            catch (Exception e)
            {
                Release(texture);
                Debug.LogWarning($"[SBRenderer] 纹理加载异常: {path}, {e.Message}");
                return null;
            }
        }

        internal static void Release(Texture2D texture)
        {
            if (texture == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(texture);
            else
                UnityEngine.Object.DestroyImmediate(texture);
        }
    }
}
