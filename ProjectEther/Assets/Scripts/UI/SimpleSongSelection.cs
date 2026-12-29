using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OsuVR
{
    public partial class SimpleSongSelection : MonoBehaviour
    {
        [Header("UI 引用 - 列表区")]
        public Transform listContent;
        public GameObject songItemPrefab;

        [Header("UI 引用 - Info 面板")]
        public GameObject infoPanel;
        public RawImage backgroundImage;
        public TextMeshProUGUI titleText;
        public TextMeshProUGUI artistText;
        public TextMeshProUGUI csText;
        public TextMeshProUGUI arText;
        public TextMeshProUGUI odText;
        public TextMeshProUGUI hpText;
        public TextMeshProUGUI lengthText;
        public TextMeshProUGUI difficultyText;
        public Transform difficultyDropdownContainer;

        [Header("UI 引用 - Mod 面板")]
        public GameObject modPanel;
        public Transform modButtonContainer;
        public GameObject modButtonPrefab;
        public TextMeshProUGUI multiplierText;
        public TextMeshProUGUI activeModsText;

        [Header("UI 引用 - 选歌界面Mod状态显示")]
        public TextMeshProUGUI modStatusText;

        [Header("UI 引用 - 控制台按钮")]
        public Button openModButton;
        public Button backMenuButton;
        public Button playButton;

        [Header("场景配置")]
        public string gameSceneName = "GameScene";

        [Header("音效")]
        public AudioSource sfxSource;
        public AudioClip selectSound;

        private List<BeatmapSet> beatmapSets = new List<BeatmapSet>();
        private List<BeatmapSet> visibleSets = new List<BeatmapSet>();
        private BeatmapSet selectedSet;
        private Texture2D _runtimeBgTexture; // 运行时加载的背景纹理（负责销毁）
        private BeatmapMetadata selectedDifficulty;
        private SongPreviewPlayer songPreviewPlayer;

        private bool isModPanelActive = false;
        private readonly Dictionary<ModType, Image> generatedModImages =
            new Dictionary<ModType, Image>();

        private TextMeshProUGUI toggleModsButtonText;
        private ScrollRect cachedScrollRect;
        private List<GameObject> difficultyButtons = new List<GameObject>();
        private readonly List<SongItemView> songItemViews = new List<SongItemView>();
        private SongItemView currentSelectedView = null;
        private bool songListInitialized;
        private bool windowed;
        private int firstVisible = -1;
        private const int WindowLimit = 50;
        private const float RowHeight = 92f;
        private const float RowStride = 96f;
        private bool restoringScrollPosition;
        private bool revealSelectedRow;
        private float pendingScrollPosition;
        private bool selectionHiddenByQuery;
        private SongFavoritesStore favoritesStore;
        private SongHistoryStore historyStore;
        private SongPlaylistStore playlistStore;
        internal SongPlaylistStore Playlists => playlistStore ??= SongPlaylistStore.Open();
        internal bool InPlaylist =>
            GameContext.Instance != null && GameContext.Instance.PlaylistName != null;
        internal int PlaylistIndex =>
            InPlaylist ? Playlists.IndexOf(GameContext.Instance.PlaylistName) : -1;
        internal int PlaylistItem => InPlaylist ? visibleSets.IndexOf(selectedSet) : -1;
        internal BeatmapMetadata SelectedMap => selectedDifficulty;
        private SongHistoryStore History => historyStore ??= SongHistoryStore.Open();
        private SongSelectionView libraryView;
        private bool refreshQueryOnEnable;
        private string runtimeBackgroundPath;

        public SongLibraryQuery LibraryQuery
        {
            get
            {
                EnsureGameContext();
                return GameContext.Instance.SongSelectionQuery;
            }
        }

        private SongFavoritesStore Favorites =>
            favoritesStore ??= new SongFavoritesStore(
                BeatmapImporter.SongsDirectory,
                System.IO.Path.Combine(Application.persistentDataPath, "song_favorites.json")
            );

        [Header("滚动按钮")]
        public Button scrollUpButton;
        public Button scrollDownButton;
        public float scrollAmount = 100f;

        void Start()
        {
            AutoAttachLocalizedTexts();
            BeatmapImporter.PullPendingImports();

            SetupButtonReferences();
            EnsureGameContext();
            libraryView =
                GetComponent<SongSelectionView>() ?? gameObject.AddComponent<SongSelectionView>();
            libraryView.Build(this);
            GenerateModButtons();

            SetupButtonListeners();

            if (modPanel != null)
                modPanel.SetActive(false);
            if (infoPanel != null)
                infoPanel.SetActive(true);
            isModPanelActive = false;

            UpdateToggleModsButtonText();
            LocalizationManager.ReloadAndNotify();
            RefreshSongList();
        }

        private void RestoreReview()
        {
            var context = GameContext.Instance;
            if (context?.Review != null && media == null && CatalogReady)
            {
                libraryView.RestoreScores(context.Review);
                context.Review = null;
            }
        }

        void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += OnLanguageChanged;
            // 首次由 Start 接线。若在扫描中途离开，回来后重新取得完整快照。
            if (libraryView == null && !songListInitialized && !refreshOnEnable)
                return;
            if (refreshOnEnable || BeatmapImporter.HasNewImport)
                RefreshSongList();
            else if (refreshQueryOnEnable)
            {
                ApplyLibraryQuery(true);
            }
            else if (selectedDifficulty != null)
            {
                PlaySelectedPreview();
            }
            refreshQueryOnEnable = false;
        }

        void OnDisable()
        {
            StopLibraryRead();
            string pending = libraryView?.TakePendingSearch();
            if (pending != null && GameContext.Instance != null)
            {
                GameContext.Instance.SongSelectionQuery.SearchText = pending;
                GameContext.Instance.SongSelectionScrollPosition = 1f;
                pendingScrollPosition = 1f;
                restoringScrollPosition = true;
                refreshQueryOnEnable = true;
            }
            SaveSongSelectionState();
            LocalizationManager.OnLanguageChanged -= OnLanguageChanged;
            if (songPreviewPlayer != null)
                songPreviewPlayer.StopPreview();
        }

        void OnDestroy()
        {
            if (cachedScrollRect != null)
                cachedScrollRect.onValueChanged.RemoveListener(OnSongListScrolled);
        }

        void LateUpdate()
        {
            if (media != null || refreshQueryOnEnable || !restoringScrollPosition)
                return;

            // 条目高度与 ContentSizeFitter 更新后再定位，避免首帧被布局重置到顶部。
            Canvas.ForceUpdateCanvases();
            if (listContent is RectTransform contentRect)
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
            if (cachedScrollRect != null)
            {
                cachedScrollRect.StopMovement();
                cachedScrollRect.verticalNormalizedPosition = pendingScrollPosition;
                UpdateVisibleWindow();
                if (revealSelectedRow && windowed && selectedSet != null)
                {
                    int index = visibleSets.IndexOf(selectedSet);
                    float height = cachedScrollRect.viewport.rect.height;
                    float travel = cachedScrollRect.content.rect.height - height;
                    if (index >= 0 && travel > 0)
                        cachedScrollRect.verticalNormalizedPosition =
                            1f
                            - Mathf.Clamp01(
                                (index * RowStride + (RowHeight - height) * 0.5f) / travel
                            );
                    UpdateVisibleWindow();
                }
                else if (revealSelectedRow && currentSelectedView != null)
                {
                    var viewport = cachedScrollRect.viewport;
                    float travel = cachedScrollRect.content.rect.height - viewport.rect.height;
                    if (travel > 0)
                    {
                        var row = (RectTransform)currentSelectedView.transform;
                        float center = viewport
                            .InverseTransformPoint(row.TransformPoint(row.rect.center))
                            .y;
                        cachedScrollRect.verticalNormalizedPosition = Mathf.Clamp01(
                            cachedScrollRect.verticalNormalizedPosition
                                + (center - viewport.rect.center.y) / travel
                        );
                    }
                }
            }
            revealSelectedRow = false;
            restoringScrollPosition = false;
            SaveSongSelectionState();
        }

        private void CacheScrollRect()
        {
            var scrollRect = listContent.GetComponentInParent<ScrollRect>();
            if (cachedScrollRect == scrollRect)
                return;
            if (cachedScrollRect != null)
                cachedScrollRect.onValueChanged.RemoveListener(OnSongListScrolled);
            cachedScrollRect = scrollRect;
            if (cachedScrollRect != null)
                cachedScrollRect.onValueChanged.AddListener(OnSongListScrolled);
        }

        private void OnSongListScrolled(Vector2 position)
        {
            UpdateVisibleWindow();
            if (
                songListInitialized
                && media == null
                && !restoringScrollPosition
                && GameContext.Instance != null
            )
                SaveScroll(position.y);
        }

        private void SaveScroll(float value)
        {
            if (InPlaylist)
                GameContext.Instance.PlaylistScroll = Mathf.Clamp01(value);
            else
                GameContext.Instance.SongSelectionScrollPosition = Mathf.Clamp01(value);
        }

        private void SaveSongSelectionState()
        {
            if (!songListInitialized || GameContext.Instance == null)
                return;

            var context = GameContext.Instance;
            if (InPlaylist)
                context.PlaylistMap = selectedSet?.Difficulties[0].OsuFilePath;
            else if (!selectionHiddenByQuery)
            {
                context.SongSelectionBeatmapPath = selectedDifficulty?.OsuFilePath;
                context.SongSelectionFolderPath = selectedSet?.FolderPath;
            }
            if (media == null && !restoringScrollPosition && cachedScrollRect != null)
                SaveScroll(cachedScrollRect.verticalNormalizedPosition);
        }

        private void PlaySelectedPreview()
        {
            if (songPreviewPlayer == null)
            {
                songPreviewPlayer = GetComponent<SongPreviewPlayer>();
                if (songPreviewPlayer == null)
                    songPreviewPlayer = gameObject.AddComponent<SongPreviewPlayer>();
            }
            songPreviewPlayer.RequestPreview(selectedDifficulty);
        }

        private void AutoAttachLocalizedTexts()
        {
            var allTexts = GetComponentsInChildren<TextMeshProUGUI>(true);
            var mapping = new Dictionary<string, string>
            {
                { "BEATMAPS", "ui_beatmaps" },
                { "MODS", "ui_mods" },
                { "PLAY", "ui_play_button" },
                { "Back", "ui_back" },
                { "CS", "ui_cs" },
                { "AR", "ui_ar" },
                { "OD", "ui_od" },
                { "HP", "ui_hp" },
                { "Length", "ui_length" },
                { "Select a Beatmap", "ui_select_beatmap" },
                { "CONFIRM MODS", "ui_confirm_mods" },
            };

            foreach (var text in allTexts)
            {
                // 曲目标题是动态内容，由选曲与语言刷新负责，不能被占位文案覆盖。
                if (text == titleText)
                    continue;
                if (text.text != null && mapping.TryGetValue(text.text, out string key))
                {
                    if (text.GetComponent<LocalizedText>() == null)
                    {
                        var lt = text.gameObject.AddComponent<LocalizedText>();
                        lt.localizationKey = key;
                    }
                }
            }
        }

        private void OnLanguageChanged()
        {
            UpdateToggleModsButtonText();
            UpdateModDisplay();
            libraryView?.RefreshLanguage();
            if (songListInitialized)
            {
                ApplyLibraryQuery(false);
                return;
            }
            if (selectedDifficulty != null)
            {
                UpdateInfoPanel(selectedDifficulty);
            }
            else if (titleText != null)
            {
                titleText.text = LocalizationManager.GetText("ui_select_beatmap");
            }
            if (selectedSet != null)
            {
                GenerateDifficultyButtons(selectedSet);
            }

            // 若歌名/艺术家文本需要更新，也一并刷新歌曲列表
            foreach (var view in songItemViews)
            {
                if (view != null)
                {
                    // 强制刷新各列表项的 UI 显示
                    view.RefreshDisplay();
                }
            }
        }

        void SetupButtonReferences()
        {
            if (openModButton == null)
            {
                GameObject btnObj = GameObject.Find("Btn_ToggleMods");
                if (btnObj != null)
                    openModButton = btnObj.GetComponent<Button>();
            }
            if (backMenuButton == null)
            {
                GameObject btnObj = GameObject.Find("Btn_Back");
                if (btnObj != null)
                    backMenuButton = btnObj.GetComponent<Button>();
            }
            if (playButton == null)
            {
                GameObject btnObj = GameObject.Find("Btn_Play");
                if (btnObj != null)
                    playButton = btnObj.GetComponent<Button>();
            }

            if (openModButton != null)
            {
                toggleModsButtonText = openModButton.GetComponentInChildren<TextMeshProUGUI>();
            }
        }

        void SetupButtonListeners()
        {
            if (openModButton != null)
            {
                openModButton.onClick.RemoveAllListeners();
                MenuControlSound.Watch(openModButton, "Song/Mods");
                openModButton.onClick.AddListener(OnModPanelClicked);
            }
            if (backMenuButton != null)
            {
                backMenuButton.onClick.RemoveAllListeners();
                MenuControlSound.Watch(backMenuButton, "Song/Back");
                backMenuButton.onClick.AddListener(GoBack);
            }
            if (playButton != null)
            {
                playButton.onClick.RemoveAllListeners();
                MenuControlSound.Watch(playButton, "Song/Play");
                playButton.onClick.AddListener(OnPlayButtonClicked);
            }
            if (scrollUpButton != null)
            {
                scrollUpButton.onClick.RemoveAllListeners();
                MenuControlSound.Button(scrollUpButton, MenuCue.Step);
                scrollUpButton.onClick.AddListener(ScrollUp);
            }
            if (scrollDownButton != null)
            {
                scrollDownButton.onClick.RemoveAllListeners();
                MenuControlSound.Button(scrollDownButton, MenuCue.Step);
                scrollDownButton.onClick.AddListener(ScrollDown);
            }
        }

        // 长列表的翻页按视口移动，避免万首时一次跨过几千首。
        private float ScrollStep()
        {
            if (!windowed)
                return scrollAmount / 1000f * 3f;
            float height = cachedScrollRect.viewport.rect.height;
            return Mathf.Max(RowStride, height - RowStride)
                / Mathf.Max(1, cachedScrollRect.content.rect.height - height);
        }

        public void ScrollUp()
        {
            if (cachedScrollRect == null)
                return;
            cachedScrollRect.verticalNormalizedPosition += ScrollStep();
            cachedScrollRect.verticalNormalizedPosition = Mathf.Clamp01(
                cachedScrollRect.verticalNormalizedPosition
            );
        }

        public void ScrollDown()
        {
            if (cachedScrollRect == null)
                return;
            cachedScrollRect.verticalNormalizedPosition -= ScrollStep();
            cachedScrollRect.verticalNormalizedPosition = Mathf.Clamp01(
                cachedScrollRect.verticalNormalizedPosition
            );
        }

        private void EnsureGameContext()
        {
            if (GameContext.Instance == null)
            {
                GameObject gcObj = new GameObject("GameContext");
                gcObj.AddComponent<GameContext>();
            }
        }

        private void RebuildSongList(List<BeatmapSet> sets)
        {
            EnsureGameContext();
            CacheScrollRect();
            SaveSongSelectionState();
            CancelRead(ref scan);
            CancelRead(ref media);
            progress = null;
            videoReady = storyboardReady = false;
            beatmapSets = sets;
            RenderLibrary(false, true);
            RestoreReview();
        }

        private void ApplyLibraryQuery(bool resetScroll, bool preferLastPlayed = false)
        {
            if (!songListInitialized)
            {
                if (resetScroll && GameContext.Instance != null)
                    GameContext.Instance.SongSelectionScrollPosition = 1f;
                libraryView?.RefreshLibrary(0, 0);
                return;
            }
            SaveSongSelectionState();
            RenderLibrary(resetScroll, false, preferLastPlayed);
        }

        private void RenderLibrary(bool resetScroll, bool closeMods, bool preferLastPlayed = false)
        {
            var context = GameContext.Instance;
            int listIndex = PlaylistIndex;
            if (listIndex < 0)
                context.PlaylistName = null;
            string beatmapPath = context.SongSelectionBeatmapPath;
            string folderPath = context.SongSelectionFolderPath;
            pendingScrollPosition =
                resetScroll ? 1f
                : InPlaylist ? context.PlaylistScroll
                : context.SongSelectionScrollPosition;
            SaveScroll(pendingScrollPosition);
            restoringScrollPosition = true;
            if (resetScroll)
                revealSelectedRow = false;
            selectionHiddenByQuery = false;

            // 先用全库验证目标是否仍存在，筛选暂时隐藏曲目时保留它的恢复书签。
            BeatmapMetadata remembered = null;
            if (!string.IsNullOrEmpty(beatmapPath))
            {
                foreach (var set in beatmapSets)
                {
                    remembered = set.Difficulties.Find(diff => diff.OsuFilePath == beatmapPath);
                    if (remembered == null && set.FolderPath == folderPath)
                        remembered = set.GetDefaultDifficulty();
                    if (remembered != null)
                        break;
                }
            }
            context.SongSelectionBeatmapPath = remembered?.OsuFilePath;
            context.SongSelectionFolderPath = remembered?.FolderPath;
            beatmapPath = remembered?.OsuFilePath;
            folderPath = remembered?.FolderPath;

            firstVisible = -1;
            foreach (Transform child in listContent)
            {
                // Destroy 延迟到帧末，先停用旧条目，使本帧布局只计算新列表。
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }

            songItemViews.Clear();
            currentSelectedView = null;

            songListInitialized = true;
            bool originalLanguage =
                SettingsManager.Instance != null
                && SettingsManager.Instance.Settings != null
                && SettingsManager.Instance.Settings.displayOriginalLanguage;
            if (WaitForMedia(closeMods, preferLastPlayed))
            {
                visibleSets = new List<BeatmapSet>();
                selectionHiddenByQuery = remembered != null;
                ClearSelection();
                libraryView?.RefreshLibrary(0, beatmapSets.Count);
                return;
            }
            if (InPlaylist)
                visibleSets = Playlists.Rows(listIndex, beatmapSets);
            else
            {
                var catalog = LibraryQuery.RecentOnly
                    ? History.InPlayOrder(beatmapSets)
                    : beatmapSets;
                visibleSets = LibraryQuery.Apply(catalog, IsFavorite, originalLanguage);
            }

            if (beatmapSets.Count == 0)
            {
                Debug.LogWarning("[SimpleSongSelection] 未找到歌曲");
            }

            // 大曲库仅保留视口和上下缓冲区，内容高度仍按整个查询结果计算。
            var layout = listContent.GetComponent<VerticalLayoutGroup>();
            var fitter = listContent.GetComponent<ContentSizeFitter>();
            bool useWindow =
                visibleSets.Count > WindowLimit
                && cachedScrollRect != null
                && cachedScrollRect.viewport != null
                && layout != null
                && fitter != null;
            if (windowed != useWindow)
            {
                layout.enabled = !useWindow;
                fitter.enabled = !useWindow;
                windowed = useWindow;
            }
            int rowCount = visibleSets.Count;
            if (windowed)
            {
                var rect = (RectTransform)listContent;
                rect.SetSizeWithCurrentAnchors(
                    RectTransform.Axis.Vertical,
                    (rowCount - 1) * RowStride + RowHeight
                );
                rowCount = Mathf.Min(
                    rowCount,
                    Mathf.Max(
                        12,
                        Mathf.CeilToInt(cachedScrollRect.viewport.rect.height / RowStride) + 5
                    )
                );
            }
            for (int i = 0; i < rowCount; i++)
            {
                var set = visibleSets[i];
                GameObject obj = Instantiate(songItemPrefab, listContent);
                obj.transform.localScale = Vector3.one;
                obj.transform.localPosition = Vector3.zero;
                obj.transform.localRotation = Quaternion.identity;

                var view = obj.GetComponent<SongItemView>();
                if (view != null)
                {
                    BeatmapMetadata defaultDiff = DefaultDifficulty(set);
                    view.Setup(
                        defaultDiff,
                        set.Difficulties.Count,
                        (meta) => OnBeatmapSetSelected(set)
                    );
                    view.ConfigureLibraryRow(
                        IsFavorite(set.FolderPath),
                        () => ToggleFavorite(set.FolderPath),
                        titleText != null ? titleText.font : null
                    );
                    if (windowed)
                        view.ProtectRecycledButtons();
                    if (InPlaylist)
                        view.ShowPlaylistPosition(songItemViews.Count + 1, set.Missing);
                    songItemViews.Add(view);
                }
                else
                {
                    Debug.LogWarning($"[SimpleSongSelection] 预制体缺少 SongItemView 组件");
                }
            }

            if (windowed)
            {
                firstVisible = 0;
                for (int i = 0; i < songItemViews.Count; i++)
                    PlaceSong(songItemViews[i], i);
            }
            libraryView?.RefreshLibrary(visibleSets.Count, beatmapSets.Count);
            if (InPlaylist)
            {
                var row =
                    visibleSets.Find(set => set.Difficulties[0].OsuFilePath == context.PlaylistMap)
                    ?? visibleSets.Find(set => !set.Missing)
                    ?? (visibleSets.Count == 0 ? null : visibleSets[0]);
                if (row != null)
                {
                    SelectBeatmap(row, row.Difficulties[0], false, closeMods);
                    revealSelectedRow = true;
                }
                else
                    ClearSelection();
                return;
            }
            foreach (var set in visibleSets)
            {
                var difficulty = set.Difficulties.Find(diff => diff.OsuFilePath == beatmapPath);
                if (
                    (difficulty == null || preferLastPlayed)
                    && set.FolderPath == folderPath
                    && folderPath != null
                )
                    difficulty = DefaultDifficulty(set);
                if (difficulty == null || string.IsNullOrEmpty(beatmapPath))
                    continue;

                SelectBeatmap(set, difficulty, false, closeMods);
                // 从演奏返回时，最近列表里的同一首歌可能已经移到了另一端。
                if (
                    closeMods
                    && LibraryQuery.RecentOnly
                    && beatmapPath == context.CurrentBeatmapPath
                )
                    revealSelectedRow = true;
                return;
            }

            selectionHiddenByQuery = remembered != null;
            ClearSelection();
            SaveSongSelectionState();
        }

        private static void PlaceSong(SongItemView view, int index)
        {
            var rect = (RectTransform)view.transform;
            rect.pivot = rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = new Vector2(0, RowHeight);
            rect.anchoredPosition = new Vector2(0, -index * RowStride);
        }

        private void UpdateVisibleWindow()
        {
            if (!windowed || firstVisible < 0 || songItemViews.Count == 0)
                return;
            var rect = (RectTransform)listContent;
            int count = songItemViews.Count;
            int next = Mathf.Clamp(
                Mathf.FloorToInt(rect.anchoredPosition.y / RowStride) - 2,
                0,
                visibleSets.Count - count
            );
            if (next == firstVisible)
                return;
            // 已经在视口内的行保持对象身份，不重置悬停和两手指向。
            for (int i = next; i < next + count; i++)
            {
                if (i >= firstVisible && i < firstVisible + count)
                    continue;
                var view = songItemViews[i % count];
                var set = visibleSets[i];
                if (currentSelectedView == view)
                    currentSelectedView = null;
                view.gameObject.SetActive(false);
                view.Setup(
                    DefaultDifficulty(set),
                    set.Difficulties.Count,
                    _ => OnBeatmapSetSelected(set)
                );
                view.RebindFavorite(
                    IsFavorite(set.FolderPath),
                    () => ToggleFavorite(set.FolderPath)
                );
                PlaceSong(view, i);
                if (InPlaylist)
                    view.ShowPlaylistPosition(i + 1, set.Missing);
                if (selectedSet == set)
                {
                    view.SetSelected(true);
                    currentSelectedView = view;
                }
                view.gameObject.SetActive(true);
            }
            firstVisible = next;
        }

        internal void PlaylistAdded() =>
            ShowToast(LocalizationManager.GetText("ui_playlist_added"));

        internal void OpenPlaylist(int index)
        {
            if (!CatalogReady)
                return;
            if (!InPlaylist)
                CommitPendingSearch();
            SaveSongSelectionState();
            var context = GameContext.Instance;
            context.PlaylistName = index < 0 ? null : Playlists.Lists[index].Name;
            context.PlaylistMap = null;
            context.PlaylistScroll = 1f;
            RenderLibrary(false, true);
        }

        internal void ReloadPlaylist(int index, int nextItem = -1)
        {
            var context = GameContext.Instance;
            context.PlaylistName = Playlists.Lists[index].Name;
            if (nextItem >= 0)
                context.PlaylistMap = Playlists.MapPath(index, nextItem);
            RenderLibrary(false, false);
        }

        internal IReadOnlyList<BeatmapSet> PlaylistRows => visibleSets;
        internal IReadOnlyList<BeatmapSet> Catalog => beatmapSets;

        internal void MovePlaylistItem(int offset)
        {
            int from = PlaylistItem;
            if (from < 0 || (uint)(from + offset) >= visibleSets.Count)
                return;
            if (Playlists.MoveMap(PlaylistIndex, from, from + offset))
                ReloadPlaylist(PlaylistIndex, from + offset);
            else
                ShowToast(LocalizationManager.GetText("ui_playlist_error"));
        }

        public void SetSearch(string value)
        {
            libraryView?.TakePendingSearch();
            LibraryQuery.SearchText = value ?? "";
            ApplyLibraryQuery(true);
        }

        private void CommitPendingSearch()
        {
            string value = libraryView?.TakePendingSearch();
            if (value != null)
                LibraryQuery.SearchText = value;
        }

        public void SetSort(SongSortMode mode, bool descending)
        {
            CommitPendingSearch();
            LibraryQuery.SortMode = mode;
            LibraryQuery.Descending = descending;
            ApplyLibraryQuery(true);
        }

        public void SetFavoritesOnly(bool value)
        {
            CommitPendingSearch();
            LibraryQuery.RecentOnly = false;
            LibraryQuery.FavoritesOnly = value;
            ApplyLibraryQuery(true);
        }

        public void ShowRecentSongs()
        {
            CommitPendingSearch();
            LibraryQuery.FavoritesOnly = false;
            LibraryQuery.RecentOnly = true;
            ApplyLibraryQuery(true, preferLastPlayed: true);
        }

        public void ReverseRecentOrder()
        {
            CommitPendingSearch();
            LibraryQuery.OldestFirst = !LibraryQuery.OldestFirst;
            ApplyLibraryQuery(true);
        }

        public void SelectRandomSong()
        {
            string pending = libraryView?.TakePendingSearch();
            if (pending != null)
                SetSearch(pending);
            if (visibleSets.Count == 0)
                return;

            if (visibleSets.Count == 1 && visibleSets[0] == selectedSet)
                SelectBeatmap(selectedSet, selectedDifficulty, true);
            else
                OnBeatmapSetSelected(GameContext.Instance.Shuffle.Draw(visibleSets, selectedSet));

            pendingScrollPosition = GameContext.Instance.SongSelectionScrollPosition;
            restoringScrollPosition = true;
            revealSelectedRow = true;
        }

        public void SetBpmRange(SongBpmRange value)
        {
            CommitPendingSearch();
            LibraryQuery.BpmRange = value;
            ApplyLibraryQuery(true);
        }

        public void SetLengthRange(SongLengthRange value)
        {
            CommitPendingSearch();
            LibraryQuery.LengthRange = value;
            ApplyLibraryQuery(true);
        }

        public void SetApproachRange(SongApproachRange value)
        {
            CommitPendingSearch();
            LibraryQuery.ApproachRange = value;
            ApplyLibraryQuery(true);
        }

        public void SetMediaFilters(bool storyboard, bool video)
        {
            CommitPendingSearch();
            LibraryQuery.WithStoryboard = storyboard;
            LibraryQuery.WithVideo = video;
            ApplyLibraryQuery(true);
        }

        public void ClearLibraryFilters()
        {
            libraryView?.TakePendingSearch();
            LibraryQuery.ClearFilters();
            ApplyLibraryQuery(true);
        }

        public bool IsFavorite(string folderPath) => Favorites.IsFavorite(folderPath);

        public void ToggleSelectedFavorite()
        {
            if (selectedDifficulty != null)
                ToggleFavorite(selectedDifficulty.FolderPath);
        }

        public void ToggleFavorite(string folderPath)
        {
            if (!Favorites.TryToggle(folderPath))
            {
                ShowToast(LocalizationManager.GetText("ui_library_favorite_failed"));
                return;
            }
            MenuSounds.Play(
                Favorites.IsFavorite(folderPath) ? MenuCue.Select : MenuCue.Deselect,
                folderPath
            );
            if (!InPlaylist && LibraryQuery.FavoritesOnly)
                ApplyLibraryQuery(false);
            else
            {
                foreach (var view in songItemViews)
                    if (view != null)
                        view.SetFavorite(IsFavorite(view.Metadata.FolderPath));
                libraryView?.RefreshSelected(selectedDifficulty);
            }
        }

        private BeatmapMetadata DefaultDifficulty(BeatmapSet set) =>
            GameContext.Instance != null && !InPlaylist && LibraryQuery.RecentOnly
                ? History.PreferredDifficulty(set)
                : set.GetDefaultDifficulty();

        void OnBeatmapSetSelected(BeatmapSet set)
        {
            SelectBeatmap(set, DefaultDifficulty(set), true);
        }

        private void SelectBeatmap(
            BeatmapSet set,
            BeatmapMetadata difficulty,
            bool playSound,
            bool closeMods = true
        )
        {
            selectionHiddenByQuery = false;
            if (set.Missing)
            {
                ClearSelection();
                selectedSet = set;
                UpdateSelectionHighlight(set);
                libraryView?.RefreshSelected(null);
                SaveSongSelectionState();
                return;
            }
            selectedSet = set;
            selectedDifficulty = difficulty;
            PlaySelectedPreview();

            UpdateSelectionHighlight(set);

            Debug.Log(
                $"[SimpleSongSelection] 选中 BeatmapSet: {set.Title} ({set.Difficulties.Count} 个难度)"
            );

            if (playSound)
                MenuSounds.Play(MenuCue.Select, set.FolderPath, selectSound);

            if (
                closeMods
                || runtimeBackgroundPath != set.BackgroundPath
                || _runtimeBgTexture == null
            )
                LoadBackgroundImage(set.BackgroundPath);
            UpdateInfoPanel(selectedDifficulty);
            GenerateDifficultyButtons(set);
            if (playButton != null)
                playButton.interactable = true;
            SaveSongSelectionState();

            if (isModPanelActive && closeMods)
            {
                ToggleModPanel();
            }
        }

        private void ClearSelection()
        {
            selectedSet = null;
            selectedDifficulty = null;
            ClearDifficultyButtons();
            if (songPreviewPlayer != null)
                songPreviewPlayer.StopPreview();
            LoadBackgroundImage(null);
            if (backgroundImage != null)
                backgroundImage.texture = null;
            if (playButton != null)
                playButton.interactable = false;
            if (titleText != null)
                titleText.text = LocalizationManager.GetText("ui_select_beatmap");
            if (lengthText != null)
                lengthText.color = MainMenuStyle.Foreground;
            foreach (
                var text in new[]
                {
                    artistText,
                    csText,
                    arText,
                    odText,
                    hpText,
                    lengthText,
                    difficultyText,
                }
            )
            {
                if (text != null)
                    text.text = "-";
            }
            libraryView?.RefreshSelected(null);
        }

        void UpdateSelectionHighlight(BeatmapSet set)
        {
            if (currentSelectedView != null)
            {
                currentSelectedView.SetSelected(false);
                currentSelectedView = null;
            }

            foreach (var view in songItemViews)
            {
                if (
                    view.Metadata != null
                    && (
                        InPlaylist
                            ? view.Metadata == set.Difficulties[0]
                            : view.Metadata.FolderPath == set.FolderPath
                    )
                )
                {
                    view.SetSelected(true);
                    currentSelectedView = view;
                    return;
                }
            }
        }

        void LoadBackgroundImage(string backgroundPath)
        {
            if (libraryView != null && libraryView.HasFullBackground)
            {
                runtimeBackgroundPath = backgroundPath;
                libraryView.SetBackground(backgroundPath);
                return;
            }
            if (backgroundImage == null)
                return;
            runtimeBackgroundPath = backgroundPath;

            // 释放上一张运行时背景纹理，防止浏览谱面时显存无限泄漏（一体机 OOM）
            if (_runtimeBgTexture != null)
            {
                Destroy(_runtimeBgTexture);
                _runtimeBgTexture = null;
            }

            Texture2D bgTex = SongMetaLoader.LoadBackground(backgroundPath);
            if (bgTex != null)
            {
                _runtimeBgTexture = bgTex;
                backgroundImage.texture = bgTex;
                backgroundImage.color = new Color(1f, 1f, 1f, 0.12f);
                if (libraryView != null)
                    backgroundImage.color = new Color(1f, 1f, 1f, 0.23f);
                backgroundImage.gameObject.SetActive(true);
            }
            else
            {
                backgroundImage.gameObject.SetActive(false);
            }
        }

        void GenerateDifficultyButtons(BeatmapSet set)
        {
            if (difficultyDropdownContainer == null)
                return;

            ClearDifficultyButtons();

            foreach (var diff in set.Difficulties)
            {
                GameObject btnObj = new GameObject($"Diff_{diff.Version}");
                btnObj.transform.SetParent(difficultyDropdownContainer, false);

                RectTransform rt = btnObj.AddComponent<RectTransform>();
                rt.sizeDelta = new Vector2(90, 30);

                Image img = btnObj.AddComponent<Image>();
                img.color = GetDifficultyColor(diff.OverallDifficulty);

                Button btn = btnObj.AddComponent<Button>();

                GameObject textObj = new GameObject("Text");
                textObj.transform.SetParent(btnObj.transform, false);
                RectTransform textRt = textObj.AddComponent<RectTransform>();
                textRt.anchorMin = Vector2.zero;
                textRt.anchorMax = Vector2.one;
                textRt.sizeDelta = Vector2.zero;
                textRt.offsetMin = new Vector2(4, 2);
                textRt.offsetMax = new Vector2(-4, -2);
                TextMeshProUGUI tmp = textObj.AddComponent<TextMeshProUGUI>();
                tmp.text = string.IsNullOrEmpty(diff.Version)
                    ? LocalizationManager.GetText("ui_normal")
                    : diff.Version;
                tmp.fontSize = 12;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;

                BeatmapMetadata capturedDiff = diff;
                MenuControlSound.Watch(btn, diff.OsuFilePath);
                btn.onClick.AddListener(() => OnDifficultySelected(capturedDiff));

                difficultyButtons.Add(btnObj);
                libraryView?.ConfigureDifficulty(btn, diff == selectedDifficulty);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(
                difficultyDropdownContainer as RectTransform
            );
        }

        private void ClearDifficultyButtons()
        {
            foreach (var btn in difficultyButtons)
            {
                if (btn != null)
                {
                    btn.SetActive(false);
                    Destroy(btn);
                }
            }
            difficultyButtons.Clear();
        }

        void OnDifficultySelected(BeatmapMetadata diff)
        {
            selectedDifficulty = diff;
            PlaySelectedPreview();
            Debug.Log($"[SimpleSongSelection] 切换难度: {diff.Version}");
            UpdateInfoPanel(diff);
            SaveSongSelectionState();
            if (libraryView != null && selectedSet != null)
                for (int i = 0; i < difficultyButtons.Count; i++)
                    libraryView.ConfigureDifficulty(
                        difficultyButtons[i].GetComponent<Button>(),
                        selectedSet.Difficulties[i] == diff
                    );

            MenuSounds.Play(MenuCue.Select, diff.OsuFilePath, selectSound);
        }

        Color GetDifficultyColor(float od)
        {
            if (od < 3)
                return new Color(0.4f, 0.8f, 0.4f);
            if (od < 5)
                return new Color(0.6f, 0.8f, 0.3f);
            if (od < 6.5f)
                return new Color(0.9f, 0.7f, 0.2f);
            if (od < 8)
                return new Color(1f, 0.5f, 0.3f);
            return new Color(1f, 0.3f, 0.4f);
        }

        void UpdateInfoPanel(BeatmapMetadata mapData)
        {
            bool useOriginalLanguage = false;
            if (SettingsManager.Instance != null && SettingsManager.Instance.Settings != null)
            {
                useOriginalLanguage = SettingsManager.Instance.Settings.displayOriginalLanguage;
            }

            if (titleText != null)
            {
                string displayTitle = mapData.GetDisplayTitle(useOriginalLanguage);
                titleText.text = string.IsNullOrEmpty(displayTitle)
                    ? LocalizationManager.GetText("ui_unknown_title")
                    : displayTitle;
            }

            if (artistText != null)
            {
                string displayArtist = mapData.GetDisplayArtist(useOriginalLanguage);
                artistText.text = string.IsNullOrEmpty(displayArtist) ? "-" : displayArtist;
            }

            try
            {
                if (difficultyText != null)
                {
                    string diffName = string.IsNullOrEmpty(mapData.Version)
                        ? LocalizationManager.GetText("ui_normal")
                        : mapData.Version;
                    difficultyText.text = diffName;
                }

                // 切歌、切难度和语言刷新都重新应用 Mod，避免基础数值覆盖等效 AR。
                UpdateStatsWithMods();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[SimpleSongSelection] 更新四维数据失败: {e.Message}");

                if (csText != null)
                    csText.text = "-";
                if (arText != null)
                    arText.text = "-";
                if (odText != null)
                    odText.text = "-";
                if (hpText != null)
                    hpText.text = "-";
                if (lengthText != null)
                    lengthText.text = "-";
            }
            libraryView?.RefreshSelected(mapData);
        }

        void UpdateStatsWithMods()
        {
            if (selectedDifficulty == null)
                return;

            EnsureGameContext();
            var mods = GameContext.Instance.SelectedMods;
            var effects = new ModEffectsApplier(mods);

            float origAr = selectedDifficulty.ApproachRate;
            float ar = effects.GetEffectiveAR(origAr);
            float cs = effects.GetModifiedCS(selectedDifficulty.CircleSize);

            Color normalColor = Color.white;
            Color increasedColor = new Color(1f, 0.5f, 0.5f);
            Color decreasedColor = new Color(0.5f, 1f, 0.5f);

            // 两项都标记播放速度。加速标红，减速标绿，原速各自恢复默认颜色。
            float speed = effects.SpeedMultiplier;
            Color? speedTint =
                speed > 1f ? increasedColor
                : speed < 1f ? decreasedColor
                : null;
            libraryView?.RefreshBpm(selectedDifficulty, selectedDifficulty.BPM * speed, speedTint);
            if (lengthText != null)
            {
                lengthText.text = BeatmapMetadata.FormatLength(selectedDifficulty.Length / speed);
                lengthText.color = speedTint ?? MainMenuStyle.Foreground;
            }

            try
            {
                if (csText != null)
                {
                    csText.text = cs.ToString("F1", CultureInfo.InvariantCulture);
                    csText.color =
                        effects.IsHardRock ? increasedColor
                        : mods.HasMod(ModType.Easy) ? decreasedColor
                        : normalColor;
                }
                if (arText != null)
                {
                    arText.text = ar.ToString("F1", CultureInfo.InvariantCulture);
                    arText.color = Mathf.Approximately(ar, origAr)
                        ? normalColor
                        : (ar > origAr ? increasedColor : decreasedColor);
                }
                if (odText != null)
                {
                    odText.text = selectedDifficulty.OverallDifficulty.ToString(
                        "F1",
                        CultureInfo.InvariantCulture
                    );
                    odText.color = normalColor;
                }
                if (hpText != null)
                {
                    hpText.text = selectedDifficulty.HPDrainRate.ToString(
                        "F1",
                        CultureInfo.InvariantCulture
                    );
                    hpText.color = normalColor;
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[SimpleSongSelection] 更新Mod后四维数据失败: {e.Message}");
            }
        }

        void GenerateModButtons()
        {
            if (modButtonContainer == null || modButtonPrefab == null)
                return;

            foreach (Transform child in modButtonContainer)
            {
                Destroy(child.gameObject);
            }

            generatedModImages.Clear();

            var allMods = ModDatabase.GetAllMods();
            // 仅将自动演示移到第一格，其余顺序、存档与刷新键值映射均保持不变。
            int autoIndex = allMods.FindIndex(mod => mod.type == ModType.Auto);
            if (autoIndex > 0)
            {
                var autoMod = allMods[autoIndex];
                allMods.RemoveAt(autoIndex);
                allMods.Insert(0, autoMod);
            }
            foreach (var modInfo in allMods)
            {
                GameObject btnObj = Instantiate(modButtonPrefab, modButtonContainer);

                RectTransform rt = btnObj.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchoredPosition3D = Vector3.zero;
                    rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, 0);
                    rt.localRotation = Quaternion.identity;
                    rt.localScale = Vector3.one;
                }

                var controller = btnObj.GetComponent<ModButtonController>();
                if (controller == null)
                {
                    controller = btnObj.AddComponent<ModButtonController>();
                }

                bool isSelected = false;
                if (GameContext.Instance != null && GameContext.Instance.SelectedMods != null)
                {
                    isSelected = GameContext.Instance.SelectedMods.HasMod(modInfo.type);
                }

                controller.Initialize(modInfo, isSelected);
                var button = btnObj.GetComponent<Button>();
                if (button != null)
                    MenuControlSound.Watch(button, modInfo.shortName);
                controller.OnModClicked += ToggleMod;

                var img = btnObj.GetComponent<Image>();
                if (img != null)
                    generatedModImages[modInfo.type] = img;
            }

            UpdateModDisplay();
        }

        void ToggleMod(ModType modType)
        {
            EnsureGameContext();
            var mods = GameContext.Instance.SelectedMods;
            bool wasSelected = mods.HasMod(modType);
            mods.ToggleMod(modType);
            bool selected = mods.HasMod(modType);
            if (wasSelected != selected)
                MenuSounds.Play(selected ? MenuCue.Select : MenuCue.Deselect, modType.ToString());
            UpdateModDisplay();
        }

        void UpdateModDisplay()
        {
            EnsureGameContext();
            libraryView?.RefreshPlayAction();

            var mods = GameContext.Instance.SelectedMods;
            var effects = new ModEffectsApplier(mods);
            float mult = effects.ScoreMultiplierForCalculation;
            string multiplier = mult.ToString("F2", CultureInfo.InvariantCulture) + "x";
            string modString = mods.GetModString();

            if (multiplierText != null)
            {
                multiplierText.text = multiplier;
                multiplierText.color =
                    effects.IsAutoPlay || mult > 1f ? MainMenuStyle.Cyan
                    : mult < 1f ? MainMenuStyle.Rose
                    : MainMenuStyle.Foreground;
            }

            if (activeModsText != null)
            {
                activeModsText.text = string.IsNullOrEmpty(modString)
                    ? LocalizationManager.GetText("ui_no_mod")
                    : LocalizationManager.FormatModStatus(modString, effects.IsAutoPlay);
            }

            if (modStatusText != null)
            {
                if (string.IsNullOrEmpty(modString))
                {
                    modStatusText.text = "";
                    modStatusText.gameObject.SetActive(false);
                }
                else
                {
                    modStatusText.text = LocalizationManager.FormatModStatus(
                        modString,
                        effects.IsAutoPlay,
                        mult
                    );
                    modStatusText.gameObject.SetActive(true);
                }
            }

            Color inactiveColor = new Color(0.1f, 0.1f, 0.15f, 0.9f);
            foreach (var kvp in generatedModImages)
            {
                ModType type = kvp.Key;
                Image img = kvp.Value;
                if (img != null)
                {
                    ModInfo info = ModDatabase.GetModInfo(type);
                    bool isActive = mods.HasMod(type);
                    if (isActive)
                    {
                        Color modColor = info.displayColor;
                        img.color = new Color(modColor.r, modColor.g, modColor.b, 0.95f);
                    }
                    else
                    {
                        img.color = inactiveColor;
                    }
                    if (libraryView != null)
                        libraryView.ConfigureMod(
                            img.GetComponent<ModButtonController>(),
                            type,
                            isActive
                        );
                }
            }

            UpdateStatsWithMods();
        }

        private void OnModPanelClicked()
        {
            if (infoPanel == null || modPanel == null)
                return;
            MenuSounds.Play(isModPanelActive ? MenuCue.Back : MenuCue.Open, "Song/Mods");
            ToggleModPanel();
        }

        public void ToggleModPanel()
        {
            if (infoPanel == null || modPanel == null)
                return;

            isModPanelActive = !isModPanelActive;

            if (isModPanelActive)
            {
                infoPanel.SetActive(false);
                modPanel.SetActive(true);

                if (backMenuButton != null)
                    backMenuButton.gameObject.SetActive(false);
            }
            else
            {
                modPanel.SetActive(false);
                infoPanel.SetActive(true);

                if (backMenuButton != null)
                    backMenuButton.gameObject.SetActive(true);
            }

            UpdateToggleModsButtonText();
            libraryView?.PanelChanged(isModPanelActive);
        }

        void UpdateToggleModsButtonText()
        {
            if (toggleModsButtonText != null)
            {
                if (isModPanelActive)
                {
                    toggleModsButtonText.text = LocalizationManager.GetText("ui_back");
                    toggleModsButtonText.color = new Color(1f, 0.3f, 0.3f);
                }
                else
                {
                    toggleModsButtonText.text = LocalizationManager.GetText("ui_mods");
                    toggleModsButtonText.color = Color.white;
                }
            }
        }

        internal void ReviewScore(GameContext.ScoreReview review)
        {
            var context = GameContext.Instance;
            var transition = VRSceneTransitionManager.Instance;
            if (
                context == null
                || transition == null
                || transition.IsTransitioning
                || context.Review != null
                || selectedDifficulty?.OsuFilePath != review.Map
            )
                return;

            SaveSongSelectionState();
            context.Review = review;
            songPreviewPlayer?.StopPreview();
            transition.TransitionToScene(context.ResultSceneName);
        }

        public void OnPlayButtonClicked()
        {
            if (
                VRSceneTransitionManager.Instance != null
                && VRSceneTransitionManager.Instance.IsTransitioning
            )
            {
                // 确认开演后的离场淡出期间忽略连点，其余场景仍保持硬停。
                if (songPreviewPlayer != null && !songPreviewPlayer.IsExiting)
                    songPreviewPlayer.StopPreview();
                return;
            }
            if (selectedDifficulty == null)
            {
                ShowToast(LocalizationManager.GetText("ui_select_song_prompt"));
                return;
            }

            Debug.Log(
                $"[SimpleSongSelection] 开始游玩: {selectedDifficulty.Title} [{selectedDifficulty.Version}]"
            );

            EnsureGameContext();

            if (InPlaylist && !System.IO.File.Exists(selectedDifficulty.OsuFilePath))
            {
                ShowToast(LocalizationManager.GetText("ui_playlist_missing"));
                RefreshSongList();
                return;
            }
            SaveSongSelectionState();

            if (Application.CanStreamedLevelBeLoaded(gameSceneName))
            {
                GameContext.Instance.BeginSong(selectedDifficulty, InPlaylist ? visibleSets : null);
                MenuSounds.Play(MenuCue.Confirm, "Song/Play");
                // 试听随黑幕短淡出，转场本身不等待。
                if (songPreviewPlayer != null)
                    songPreviewPlayer.FadeOutPreview();
                VRSceneTransitionManager.Instance.TransitionToScene(gameSceneName);
                StageLightingSystem.Instance?.Atrium.Depart();
            }
            else
            {
                Debug.LogError(
                    $"[SimpleSongSelection] 无法加载场景！请确保 '{gameSceneName}' 已添加到 Build Settings！"
                );
            }
        }

        public void GoBack()
        {
            StopLibraryRead();
            MenuSounds.Play(MenuCue.Back, "Song/Back");
            SaveSongSelectionState();
            if (songPreviewPlayer != null)
                songPreviewPlayer.StopPreview();
            VRSceneTransitionManager.Instance.TransitionToScene("MainMenuScene");
        }

        internal void OpenImportSettings()
        {
            var transition = VRSceneTransitionManager.Instance;
            if (transition != null && transition.IsTransitioning)
                return;

            EnsureGameContext();
            var context = GameContext.Instance;
            StopLibraryRead();
            context.OpenSettingsForImport = true;
            if (transition != null)
                transition.TransitionToScene(context.SettingsSceneName);
            else
                SceneManager.LoadScene(context.SettingsSceneName);
        }

        // ============================================================
        //  Toast 提示
        // ============================================================

        private GameObject _toastObj;
        private Coroutine _toastCoroutine;

        private void ShowToast(string message)
        {
            if (_toastObj == null)
            {
                // 提示贴近曲库面板，侧身时与内容保持相近的视差。
                _toastObj = new GameObject("Toast_Prompt");
                var panel = listContent.GetComponentInParent<Canvas>().rootCanvas.transform;
                _toastObj.transform.SetPositionAndRotation(
                    panel.position - panel.forward * 0.03f,
                    panel.rotation
                );
                _toastObj.transform.localScale = panel.lossyScale;

                var canvas = _toastObj.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                // 始终压在其它 UI 之上（主 UI 的 sortingOrder=100，场景切换遮罩=9999）
                canvas.overrideSorting = true;
                canvas.sortingOrder = 500;
                var scaler = _toastObj.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.dynamicPixelsPerUnit = 10f;
                _toastObj.AddComponent<CanvasGroup>();

                var toastText = new GameObject("Text");
                toastText.transform.SetParent(_toastObj.transform, false);
                var rt = toastText.AddComponent<RectTransform>();
                rt.sizeDelta = new Vector2(600f, 60f);

                var tmp = toastText.AddComponent<TextMeshProUGUI>();
                tmp.fontSize = 28f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.color = new Color(1f, 0.85f, 0.3f, 1f);
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.enableAutoSizing = false;
            }

            var text = _toastObj.GetComponentInChildren<TextMeshProUGUI>();
            text.text = message;
            text.color = new Color(1f, 0.85f, 0.3f, 1f);
            _toastObj.SetActive(true);

            if (_toastCoroutine != null)
                StopCoroutine(_toastCoroutine);
            _toastCoroutine = StartCoroutine(ToastFadeOut(text, 2.5f));
        }

        private System.Collections.IEnumerator ToastFadeOut(TextMeshProUGUI tmp, float duration)
        {
            yield return new WaitForSeconds(duration * 0.6f);

            float fadeTime = duration * 0.4f;
            float elapsed = 0f;
            Color startColor = tmp.color;

            while (elapsed < fadeTime)
            {
                elapsed += Time.deltaTime;
                float alpha = 1f - (elapsed / fadeTime);
                tmp.color = new Color(startColor.r, startColor.g, startColor.b, alpha);
                yield return null;
            }

            _toastObj.SetActive(false);
            _toastCoroutine = null;
        }
    }
}
