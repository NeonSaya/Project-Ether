using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OsuVR.Storyboard;

namespace OsuVR
{
    // 工作线程只交付计数和数据。显示文本、场景和索引路径都由主线程处理。
    internal sealed class LibraryProgress
    {
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        private readonly object sync = new object();
        private string key = "ui_library_loading";
        private int completed;
        private int total;

        public void Begin(string phase, int count)
        {
            lock (sync)
            {
                key = phase;
                completed = 0;
                total = count;
            }
        }

        public void Advance()
        {
            lock (sync)
                completed++;
        }

        public string Caption()
        {
            lock (sync)
                return string.Format(LocalizationManager.GetText(key), completed, total);
        }

        public static T Exclusive<T>(Func<T> read)
        {
            Gate.Wait();
            try
            {
                return read();
            }
            finally
            {
                Gate.Release();
            }
        }

        // Android 通知、进场导入与扫描共用一个队列，避免同一归档被重复解压或扫描到半成品。
        public static async Task<T> Run<T>(Func<T> read, CancellationToken token)
        {
            await Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return await Task.Run(read, token).ConfigureAwait(false);
            }
            finally
            {
                Gate.Release();
            }
        }

        // 媒体声明不等于文件可用。只读本次曲库快照，完成后由主线程一次发布匹配结果。
        public bool[] Inspect(
            List<BeatmapSet> sets,
            bool storyboard,
            bool video,
            CancellationToken token
        )
        {
            Begin("ui_library_media", sets.Count);
            var flags = new bool[sets.Count * 2];
            for (int i = 0; i < sets.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var set = sets[i];
                if (storyboard)
                    flags[2 * i] = MediaAssetScanner.HasVisualStoryboard(set, token);
                if (video)
                    flags[2 * i + 1] = set.Difficulties.Exists(map =>
                        MediaAssetScanner.HasVideoFile(set.FolderPath, map.VideoFilename)
                    );
                Advance();
            }
            return flags;
        }
    }
}
