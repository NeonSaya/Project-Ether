using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace OsuVR
{
    public partial class SimpleSongSelection
    {
        private bool refreshOnEnable;
        private CancellationTokenSource scan;
        private CancellationTokenSource media;
        private bool videoReady;
        private bool storyboardReady;
        private bool checkingVideo;
        private bool checkingStoryboard;
        private LibraryProgress progress;
        private float nextCaption;
        internal bool CatalogReady => songListInitialized && scan == null;

        public void RefreshSongList()
        {
            if (listContent == null)
            {
                Debug.LogError("[SimpleSongSelection] listContent 未设置！");
                return;
            }

            if (songItemPrefab == null)
            {
                Debug.LogError("[SimpleSongSelection] songItemPrefab 未设置！请先创建预制体。");
                return;
            }

            if (!isActiveAndEnabled)
            {
                refreshOnEnable = true;
                return;
            }
            refreshOnEnable = false;
            BeatmapImporter.HasNewImport = false;
            SaveSongSelectionState();
            CancelRead(ref scan);
            CancelRead(ref media);
            scan = new CancellationTokenSource();
            progress = new LibraryProgress();
            nextCaption = 0;
            selectionHiddenByQuery = true;
            songListInitialized = false;
            currentSelectedView = null;
            firstVisible = -1;
            restoringScrollPosition = false;
            foreach (var view in songItemViews)
                if (view != null)
                    view.gameObject.SetActive(false);
            visibleSets = new List<BeatmapSet>();
            ClearSelection();
            libraryView?.RefreshLibrary(0, 0);
            libraryView?.SetLibraryStatus(progress.Caption());
            ReadLibrary(scan, progress);
        }

        private void StopLibraryRead()
        {
            refreshOnEnable |= scan != null;
            refreshQueryOnEnable |= media != null;
            CancelRead(ref scan);
            CancelRead(ref media);
            progress = null;
        }

        private static void CancelRead(ref CancellationTokenSource pending)
        {
            var old = pending;
            pending = null;
            old?.Cancel();
        }

        private void Update()
        {
            if (
                BeatmapImporter.HasNewImport
                && libraryView != null
                && scan == null
                && (
                    VRSceneTransitionManager.Instance == null
                    || !VRSceneTransitionManager.Instance.IsTransitioning
                )
            )
                RefreshSongList();
            if (progress != null && Time.unscaledTime >= nextCaption)
            {
                nextCaption = Time.unscaledTime + 0.1f;
                libraryView?.SetLibraryStatus(progress.Caption());
            }
        }

        private void ReadFailed(System.Exception error)
        {
            Debug.LogWarning($"[SimpleSongSelection] 曲库读取失败：{error}");
            progress = null;
            libraryView?.SetLibraryStatus(
                LocalizationManager.GetText("ui_library_read_failed"),
                true
            );
        }

        // 任务只在主线程取得路径、报告结果和换表。过期请求不能覆盖重试或新场景。
        private async void ReadLibrary(CancellationTokenSource request, LibraryProgress status)
        {
            List<BeatmapSet> catalog;
            SongReferenceCase spelling = null;
            try
            {
                var token = request.Token;
                string folder = BeatmapImporter.SongsDirectory;
                string index = SongMetaLoader.IndexCachePath;
                var batch = await BeatmapImporter.ImportFromFolderAsync(status, token);
                if (scan != request)
                    return;
                // 在导入队列中先于本次扫描结束的选择器批次也会被这次扫描覆盖。
                BeatmapImporter.HasNewImport = false;
                batch.Report(false);
                catalog = await LibraryProgress.Run(
                    () =>
                    {
                        var loaded = SongMetaLoader.ScanGrouped(folder, index, status, token);
                        // Windows 文件名忽略大小写。Android 只在新目录就绪时建立临时对照，不在滚动中找文件。
                        if (System.IO.Path.DirectorySeparatorChar == '/' && loaded.Count != 0)
                            spelling = new SongReferenceCase(folder, loaded);
                        return loaded;
                    },
                    token
                );
            }
            catch (System.Exception e)
            {
                if (scan == request)
                    ReadFailed(e);
                return;
            }
            finally
            {
                if (scan == request)
                    scan = null;
                request.Dispose();
            }
            if (this != null && isActiveAndEnabled && !request.IsCancellationRequested)
            {
                if (spelling != null)
                {
                    Favorites.MatchCatalog(spelling);
                    History.MatchCatalog(spelling);
                    Playlists.MatchCatalog(spelling);
                }
                RebuildSongList(catalog);
            }
        }

        // 同一批次内切换搜索、排序或语言只改变最终查询，不重复读取媒体。
        private bool WaitForMedia(bool closeMods, bool preferLastPlayed)
        {
            var query = LibraryQuery;
            bool storyboard = !InPlaylist && query.WithStoryboard && !storyboardReady;
            bool video = !InPlaylist && query.WithVideo && !videoReady;
            if (media != null && checkingStoryboard == storyboard && checkingVideo == video)
                return true;
            CancelRead(ref media);
            progress = null;
            if ((!storyboard && !video) || beatmapSets.Count == 0)
            {
                libraryView?.SetLibraryStatus(null);
                return false;
            }
            checkingStoryboard = storyboard;
            checkingVideo = video;
            media = new CancellationTokenSource();
            progress = new LibraryProgress();
            progress.Begin("ui_library_media", beatmapSets.Count);
            libraryView?.SetLibraryStatus(progress.Caption());
            ReadMedia(media, progress, beatmapSets, storyboard, video, closeMods, preferLastPlayed);
            return true;
        }

        private async void ReadMedia(
            CancellationTokenSource request,
            LibraryProgress status,
            List<BeatmapSet> catalog,
            bool storyboard,
            bool video,
            bool closeMods,
            bool preferLastPlayed
        )
        {
            bool[] flags;
            try
            {
                var token = request.Token;
                // 即使空目录能立即完成，也要先让本帧结束清空旧列表。
                await Task.Yield();
                flags = await Task.Run(
                    () => status.Inspect(catalog, storyboard, video, token),
                    token
                );
            }
            catch (System.Exception e)
            {
                if (media == request)
                    ReadFailed(e);
                return;
            }
            finally
            {
                if (media == request)
                    media = null;
                request.Dispose();
            }
            if (
                request.IsCancellationRequested
                || this == null
                || !isActiveAndEnabled
                || beatmapSets != catalog
            )
                return;
            for (int i = 0; i < catalog.Count; i++)
                catalog[i]
                    .CacheMedia(storyboard ? flags[2 * i] : null, video ? flags[2 * i + 1] : null);
            storyboardReady |= storyboard;
            videoReady |= video;
            RenderLibrary(false, closeMods, preferLastPlayed && LibraryQuery.RecentOnly);
            RestoreReview();
        }
    }
}
