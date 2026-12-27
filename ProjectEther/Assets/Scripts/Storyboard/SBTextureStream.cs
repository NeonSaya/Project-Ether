using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OsuVR.Storyboard.Engine;
using Unity.Collections;
using UnityEngine;

namespace OsuVR.Storyboard
{
    /// <summary>大谱固定纹理编号和尺寸，按谱面时间预取。小谱沿用一次性加载。</summary>
    internal sealed class SBTextureStream : IDisposable
    {
        // RGBA32 基础级 96 MiB，连同 mip 约 128 MiB。单图超出预取预算时保留同步路径。
        private const long StreamThreshold = 96L * 1024 * 1024;

        private sealed class Entry
        {
            internal int Id;
            internal string Path;
            internal string Key;
            internal Vector2Int Size;
            internal bool KeepLoaded;
            internal bool Verified,
                Failed,
                Opaque;
            internal double Open = double.PositiveInfinity;
            internal double Close = double.NegativeInfinity;
        }

        private readonly List<Entry> entries;
        private readonly List<Texture2D> textures;
        private readonly bool[] opaque;
        private readonly int maxSize;
        private readonly List<Entry> arrivals = new List<Entry>();
        private readonly List<Entry> departures = new List<Entry>();
        private int next,
            expired;
        private double clock = double.NegativeInfinity;
        private Entry loading;
        private Task<SBTextureDecoder.Pixels> pending;
        private CancellationTokenSource cancellation;
        private bool disposed;
        private bool suspended;
        internal int Revision { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 按本次加载累计，排除首次预热。等待表示请求时目标任务还没完成。
        internal int PendingWaitCount { get; private set; }
        internal int DemandReadCount { get; private set; }
        internal int PrefetchUploadCount { get; private set; }
        internal int ReadyOnDemandCount { get; private set; }
#endif

        private SBTextureStream(List<Entry> entries, List<Texture2D> textures, bool[] opaque)
        {
            this.entries = entries;
            this.textures = textures;
            this.opaque = opaque;
            maxSize = SystemInfo.maxTextureSize;
        }

        internal static Texture2D LoadTexture(string path) => LoadNow(path, out _);

        private static Texture2D LoadNow(string path, out bool opaque)
        {
            var pixels = SBTextureDecoder.Read(path, SystemInfo.maxTextureSize);
            var texture = SBTextureDecoder.Upload(path, pixels);
            opaque = texture != null && pixels.Opaque;
            return texture;
        }

        internal static SBTextureStream Load(
            List<string> paths,
            string beatmapFolder,
            List<Texture2D> storyboardTextures,
            Dictionary<string, int> textureIndexMap,
            out Vector2Int[] textureDimensions,
            out bool[] opaque,
            string backgroundPath = null,
            Texture2D background = null
        )
        {
            var candidates = new List<Entry>(paths.Count);
            var header = new byte[8192];
            long total = 0;
            int maximum = SystemInfo.maxTextureSize;
            var comparison =
                Path.DirectorySeparatorChar == '\\'
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal;
            // 第一遍只登记路径和尺寸。整批检查结束前不创建无主的 GPU 对象。
            foreach (string name in paths)
            {
                string path = BeatmapAssetPath.ResolveMediaFile(beatmapFolder, name);
                if (path == null)
                {
                    Debug.LogWarning($"[SBRenderer] SB 纹理缺失或无法解码: {name}");
                    continue;
                }
                var e = new Entry
                {
                    Key = name.Replace('\\', '/').Trim().Trim('"').ToLowerInvariant(),
                };
                if (background != null && string.Equals(path, backgroundPath, comparison))
                    e.Size = new Vector2Int(background.width, background.height);
                else if (
                    SBTextureDecoder.TryGetSize(path, header, out e.Size)
                    && e.Size.x <= maximum
                    && e.Size.y <= maximum
                    && 4L * e.Size.x * e.Size.y <= SBTextureDecoder.SingleImageLimit
                )
                {
                    e.Path = path;
                    total += 4L * e.Size.x * e.Size.y;
                }
                else
                {
                    if (e.Size.x > maximum || e.Size.y > maximum)
                    {
                        Debug.LogWarning($"[SBRenderer] 纹理超出设备尺寸上限: {path}");
                        continue;
                    }
                    e.Path = path;
                    e.KeepLoaded = true;
                }
                candidates.Add(e);
            }

            bool stream = total > StreamThreshold;
            var dimensions = new List<Vector2Int>(candidates.Count);
            var flags = new List<bool>(candidates.Count);
            var registered = stream ? new List<Entry>(candidates.Count) : null;
            if (storyboardTextures.Capacity < candidates.Count)
                storyboardTextures.Capacity = candidates.Count;
            foreach (var e in candidates)
            {
                var texture = e.Path == null ? background : null;
                if (e.Path != null && (!stream || e.KeepLoaded))
                {
                    texture = LoadNow(e.Path, out e.Opaque);
                    if (texture == null)
                        continue;
                    e.Size = new Vector2Int(texture.width, texture.height);
                    e.Path = null;
                }
                e.Id = storyboardTextures.Count;
                storyboardTextures.Add(texture);
                registered?.Add(e);
                textureIndexMap[e.Key] = e.Id;
                dimensions.Add(e.Size);
                flags.Add(e.Opaque);
            }
            opaque = flags.ToArray();
            textureDimensions = dimensions.ToArray();
            Debug.Log(
                $"[SBRenderer] 纹理登记: {storyboardTextures.Count}/{paths.Count}，分时预取={stream}"
            );
            return stream ? new SBTextureStream(registered, storyboardTextures, opaque) : null;
        }

        internal void Initialize(SBFlatTimelineData timeline) =>
            InitializeForPlayback(timeline, null);

        internal void InitializeForPlayback(SBFlatTimelineData timeline, double[] endTimes)
        {
            if (endTimes != null && endTimes.Length != timeline.SpriteCount)
                throw new ArgumentException("可见截止表与精灵数量不符", nameof(endTimes));
            for (int i = 0; i < timeline.SpriteCount; i++)
            {
                var sprite = timeline.Sprites[i];
                if (endTimes != null)
                    sprite.EndTime = Math.Min(sprite.EndTime, endTimes[i]);
                if (sprite.AnimFrameCount == 0)
                {
                    Include(sprite.TexIndex, sprite.StartTime, sprite.EndTime, false);
                    continue;
                }

                // 与 SBEvaluateTimelineJob 一致，按声明帧推进，缺帧不挤占下一帧。
                double delay = sprite.AnimFrameDelay;
                for (int j = 0; j < sprite.AnimFrameCount; j++)
                {
                    int id = timeline.FrameMap[sprite.AnimFrameMapOffset + j];
                    if (!(delay > 0) || double.IsInfinity(delay))
                    {
                        if (j == 0)
                            Include(id, sprite.StartTime, sprite.EndTime, true);
                        break;
                    }
                    double first = sprite.StartTime + j * delay;
                    double end = sprite.EndTime;
                    if (sprite.AnimLoopType == 0)
                    {
                        double period = sprite.AnimFrameCount * delay;
                        double last = Math.Ceiling((end - first) / period) - 1;
                        end = Math.Min(end, first + last * period + delay);
                    }
                    else if (j < sprite.AnimFrameCount - 1)
                        end = Math.Min(end, first + delay);
                    Include(id, first, end, true);
                }
            }

            foreach (var e in entries)
            {
                if (e.Open >= e.Close)
                    continue;
                arrivals.Add(e);
                departures.Add(e);
                if (e.Open <= 0 && e.Close > 0 && !e.Failed && textures[e.Id] == null)
                    Upload(e, SBTextureDecoder.Read(e.Path, maxSize));
            }
            arrivals.Sort((a, b) => a.Open.CompareTo(b.Open));
            departures.Sort((a, b) => a.Close.CompareTo(b.Close));
        }

        // 多处复用时保留到最后一次引用结束，防止短窗口造成反复解码。
        private void Include(int id, double start, double end, bool animation)
        {
            if ((uint)id >= (uint)entries.Count || !(start < end))
                return;
            var e = entries[id];
            if (e.Path == null)
                return;
            e.Open = Math.Min(e.Open, start - (animation ? 500d : 2000d));
            e.Close = Math.Max(e.Close, end + (animation ? 250d : 1000d));
        }

        // 文件头能提供尺寸，但不能证明图像完整。仅对可能决定尾奏时长的图做验证。
        internal bool HasPlayableFrame(SBSpriteFlatData sprite, NativeArray<int> frameMap)
        {
            if (sprite.AnimFrameCount == 0)
                return Verify(sprite.TexIndex);
            for (int i = 0; i < sprite.AnimFrameCount; i++)
                if (Verify(frameMap[sprite.AnimFrameMapOffset + i]))
                    return true;
            return false;
        }

        private bool Verify(int id)
        {
            if ((uint)id >= (uint)entries.Count)
                return false;
            var e = entries[id];
            if (e.Failed || disposed)
                return false;
            if (e.Verified || textures[id] != null)
                return true;
            return Validate(e, SBTextureDecoder.Read(e.Path, maxSize));
        }

        private static bool Validate(Entry e, SBTextureDecoder.Pixels pixels)
        {
            var image = pixels.Image;
            if (image == null || image.Width != e.Size.x || image.Height != e.Size.y)
            {
                e.Failed = true;
                string cause = pixels.Error ?? "纹理尺寸发生变化";
                Debug.LogWarning($"[SBRenderer] 纹理加载异常: {e.Path}, {cause}");
                return false;
            }
            e.Verified = true;
            return true;
        }

        internal void Seek(double time)
        {
            if (disposed)
                return;
            Rebase(time);
            Advance(time);
        }

        private void Rebase(double time)
        {
            Cancel();
            foreach (var e in arrivals)
                if (time < e.Open || time >= e.Close)
                    Retire(e);
            next = expired = 0;
            clock = time;
        }

        // 仅在真正隐藏幕布时清空缓存；暂停仍保留当前纹理。
        internal void Suspend()
        {
            if (disposed || suspended)
                return;
            suspended = true;
            Cancel();
            foreach (var e in entries)
                if (e.Path != null)
                    Retire(e);
            next = expired = 0;
            clock = double.NegativeInfinity;
        }

        // 尾奏允许时钟继续走，但没有新画面要绘制，不再预取。
        internal void Trim(double time)
        {
            if (disposed || suspended)
                return;
            if (time < clock)
                Rebase(time);
            if (pending != null)
            {
                Cancel();
                next = 0;
            }
            ReleaseExpired(time);
        }

        private void ReleaseExpired(double time)
        {
            clock = time;
            while (expired < departures.Count && time >= departures[expired].Close)
                Retire(departures[expired++]);
        }

        internal void Advance(double time)
        {
            if (disposed)
                return;
            suspended = false;
            if (time < clock)
                Rebase(time);
            ReleaseExpired(time);

            // 正常播放时每帧最多上传一张预取结果。后台任务不持有 Unity 对象或原生数组。
            if (pending != null)
            {
                if (!pending.IsCompleted)
                    return;
                Finish(true);
            }
            while (next < arrivals.Count && time >= arrivals[next].Open)
            {
                var e = arrivals[next++];
                if (time >= e.Close || e.Failed || textures[e.Id] != null)
                    continue;
                loading = e;
                var path = e.Path;
                int limit = maxSize;
                cancellation = new CancellationTokenSource();
                var token = cancellation.Token;
                pending = Task.Run(() => SBTextureDecoder.Read(path, limit, token));
                return;
            }
        }

        internal Texture2D Get(int id)
        {
            if (disposed || suspended || (uint)id >= (uint)entries.Count)
                return null;
            var e = entries[id];
            if (e == loading)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (pending.IsCompleted)
                    ReadyOnDemandCount++;
                else
                    PendingWaitCount++;
#endif
                Finish(false);
            }
            // 跳转、变速和极慢存储都可能赶不上预取。按原帧号同步补齐，不能显示上一帧。
            if (!e.Failed && textures[id] == null && e.Path != null)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                DemandReadCount++;
#endif
                Upload(e, SBTextureDecoder.Read(e.Path, maxSize));
            }
            return textures[id];
        }

        private void Finish(bool prefetch)
        {
            var pixels = pending.GetAwaiter().GetResult();
            var e = loading;
            cancellation.Dispose();
            cancellation = null;
            pending = null;
            loading = null;
            if (pixels.Image != null || pixels.Error != null)
                Upload(e, pixels);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (prefetch && textures[e.Id] != null)
                PrefetchUploadCount++;
#endif
        }

        private void Upload(Entry e, SBTextureDecoder.Pixels pixels)
        {
            if (!Validate(e, pixels))
                return;
            var texture = SBTextureDecoder.Upload(e.Path, pixels);
            textures[e.Id] = texture;
            e.Failed = texture == null;
            SetOpaque(e.Id, !e.Failed && pixels.Opaque);
        }

        private void SetOpaque(int id, bool value)
        {
            if (opaque[id] == value)
                return;
            opaque[id] = value;
            Revision++;
        }

        private void Retire(Entry e)
        {
            if (loading == e)
                Cancel();
            SBTextureDecoder.Release(textures[e.Id]);
            textures[e.Id] = null;
            SetOpaque(e.Id, false);
        }

        private void Cancel()
        {
            if (pending == null)
                return;
            cancellation.Cancel();
            cancellation.Dispose();
            cancellation = null;
            pending = null;
            loading = null;
        }

        public void Dispose()
        {
            // 剩余纹理由渲染器统一释放，借用的背景归幕布所有。
            disposed = true;
            Cancel();
        }
    }
}
