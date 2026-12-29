using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>在既有画布及三个分区内重排控件，不改场景布局或玩法事件。</summary>
    [DefaultExecutionOrder(10)]
    public sealed class SongSelectionView : MonoBehaviour
    {
        private SimpleSongSelection owner;
        private SongSelectionBackground background;
        public bool HasFullBackground => background != null;

        public void SetBackground(string path) => background?.SetPath(path);

        private TMP_FontAsset font;
        private TMP_InputField search;
        private TextMeshProUGUI count;
        private TextMeshProUGUI session;
        private int shownMinutes = -1;
        private TextMeshProUGUI metadata;
        private int bpmStart;
        private int bpmEnd;
        private Color32 bpmColor;
        private TextMeshProUGUI emptyMessage;
        private Button all;
        private Button favorites;
        private Button recent;
        private Button randomSong;
        private Button sort;
        private Button filter;
        private Button clearFilters;
        private Button resetFilters;
        private Button clearEmptyFilters;
        private Button retryLibrary;
        private Button openPlaylists;
        private string loadingCaption;
        private bool loadFailed;
        private Button importEmptyLibrary;
        private Button selectedFavorite;
        private Button direction;
        private MenuControlIcon sortIcon,
            directionIcon,
            filterDot,
            favoriteIcon;
        private RectTransform sortMenu;
        private RectTransform filterMenu;
        private Button storyboard;
        private Button video;
        private RectTransform empty;
        private ScrollRect libraryScroll;
        private Scrollbar libraryScrollbar;
        private ScrollRect difficultyScroll;
        private SongSearchKeyboard keyboard;
        private PlaylistMenu playlists;
        private LocalScorePanel scores;
        private RectTransform libraryHeader;
        private Button addToPlaylist;
        private TextMeshProUGUI playLabel;
        private RectTransform pendingDifficulty;
        private string pendingSearch;
        private float searchDeadline;
        private int visibleCount;
        private int totalCount;
        private string shownMapPath;
        private MenuReveal statReveal;
        private MenuReveal difficultyReveal;

        internal static readonly Color SecondarySurface = new Color32(23, 19, 32, 168);

        private readonly Dictionary<TextMeshProUGUI, string> labels =
            new Dictionary<TextMeshProUGUI, string>();
        private readonly List<Button[]> filterRows = new List<Button[]>();

        internal ScrollRect LibraryScroll => libraryScroll;
        internal ScrollRect PlaylistScroll => playlists?.Scroll;
        internal bool HasOpenLibraryOverlay =>
            (playlists != null && playlists.IsOpen)
            || (sortMenu != null && sortMenu.gameObject.activeInHierarchy)
            || (filterMenu != null && filterMenu.gameObject.activeInHierarchy)
            || (keyboard != null && keyboard.gameObject.activeInHierarchy);

        public void Build(SimpleSongSelection selection)
        {
            owner = selection;
            font = owner.titleText != null ? owner.titleText.font : TMP_Settings.defaultFontAsset;
            var scroll = owner.listContent.GetComponentInParent<ScrollRect>();
            var area = (RectTransform)scroll.transform.parent;
            var info = (RectTransform)owner.infoPanel.transform;
            if (area.name != "LeftArea_SongList")
                return;

            // 让曲库、难度和弹窗共用同一个射线平面，给玩家前倾留出空间。
            var panel = area.GetComponentInParent<Canvas>().rootCanvas.transform;
            panel.localPosition = new Vector3(0f, MenuPageStyle.HallHeight, 1.75f);

            var background = area.parent.GetComponent<Image>();
            if (background != null)
            {
                background.color = Color.clear;
                background.raycastTarget = false;
            }
            var backgroundRoot = SongSelectionStyle.Rect(
                area.parent,
                "SongSelectionBackground",
                0,
                0,
                1200,
                800
            );
            this.background = backgroundRoot.gameObject.AddComponent<SongSelectionBackground>();
            this.background.Build();
            SongSelectionStyle.Fill(area, new Color32(23, 19, 32, 108));
            var left = libraryHeader = SongSelectionStyle.Rect(
                area,
                "LibraryHeader",
                0,
                0,
                390,
                188
            );
            var title = area.Find("Title").GetComponent<TextMeshProUGUI>();
            title.transform.SetParent(left, false);
            SongSelectionStyle.Place(title.rectTransform, 14, 6, 116, 38);
            SongSelectionStyle.ConfigureText(title, 19);
            title.color = MainMenuStyle.Foreground;
            Bind(title, "ui_library_title");
            playlists = new PlaylistMenu(owner, area, font);
            openPlaylists = playlists.BuildModeSwitch(left, () => ShowPlaylists(false), false);
            randomSong = LocalButton(
                left,
                "LibraryRandom",
                "ui_library_random",
                SelectRandom,
                252,
                5,
                126,
                36,
                15,
                MenuCue.None
            );
            StyleSecondaryButton(randomSong);
            MainMenuStyle.HeaderSeam(left, 46, 14, 0.61f);
            BuildSearch(left);
            all = LocalButton(
                left,
                "LibraryAll",
                "ui_library_all",
                () => owner.SetFavoritesOnly(false),
                12,
                104,
                56,
                36,
                14
            );
            favorites = LocalButton(
                left,
                "LibraryFavorites",
                "ui_library_favorites",
                () => owner.SetFavoritesOnly(true),
                74,
                104,
                96,
                36,
                14
            );
            recent = LocalButton(
                left,
                "LibraryRecent",
                "ui_library_recent",
                owner.ShowRecentSongs,
                176,
                104,
                94,
                36,
                14
            );
            sort = LocalButton(
                left,
                "LibrarySort",
                "ui_library_sort_title",
                ToggleSort,
                176,
                146,
                126,
                36,
                14,
                MenuCue.None
            );
            StyleSecondaryButton(sort);
            filter = LocalButton(
                left,
                "LibraryFilter",
                "ui_library_filter",
                () => ToggleMenu(filterMenu, sortMenu),
                308,
                146,
                70,
                36,
                14,
                MenuCue.None
            );
            StyleSecondaryButton(filter);
            sortIcon = MenuControlIcon.Beside(sort, MenuSymbol.Ascending);
            filterDot = MenuControlIcon.Create(
                filter.transform,
                MenuSymbol.Dot,
                MainMenuStyle.Cyan,
                14,
                27
            );
            count = SongSelectionStyle.Label(left, "LibraryResultCount", font, 15);
            SongSelectionStyle.Place(count.rectTransform, 14, 146, 158, 36);
            count.color = MainMenuStyle.Muted;
            clearFilters = LocalButton(
                left,
                "ClearLibraryFilters",
                "ui_library_clear",
                owner.ClearLibraryFilters,
                276,
                104,
                102,
                36,
                13,
                MenuCue.Reset
            );
            StyleSecondaryButton(clearFilters);

            var scrollRect = (RectTransform)scroll.transform;
            scrollRect.anchorMin = Vector2.zero;
            scrollRect.anchorMax = Vector2.one;
            scrollRect.offsetMin = new Vector2(12, 60);
            scrollRect.offsetMax = new Vector2(-12, -188);
            SongSelectionStyle.Fill(scrollRect, Color.clear, true);
            var viewportImage = scroll.viewport.GetComponent<Image>();
            if (viewportImage != null)
            {
                var stencilMask = scroll.viewport.GetComponent<Mask>();
                if (stencilMask != null)
                {
                    // 模板遮罩仍需不透明几何写入模板；只隐藏颜色，不抹掉裁剪覆盖率。
                    viewportImage.color = Color.white;
                    stencilMask.showMaskGraphic = false;
                }
                else
                {
                    viewportImage.color = Color.clear;
                }
            }
            libraryScroll = scroll;
            libraryScrollbar = SongSelectionStyle.AddScrollbar(scroll, "SongLibraryScrollbar");
            MenuReveal.Fade(area, 0.02f);
            var listLayout = owner.listContent.GetComponent<VerticalLayoutGroup>();
            if (listLayout != null)
            {
                listLayout.padding = new RectOffset();
                listLayout.spacing = 4;
                listLayout.childControlHeight = true;
                listLayout.childForceExpandHeight = false;
            }
            StyleScrollButton(owner.scrollUpButton, "ui_library_scroll_up");
            StyleScrollButton(owner.scrollDownButton, "ui_library_scroll_down");
            BuildEmpty(scroll.viewport);
            BuildSortMenu(area);
            BuildFilterMenu(area);
            StyleDetails(info);
            scores = new LocalScorePanel(
                info,
                ShowScores,
                owner.ReviewScore,
                difficultyScroll.transform,
                info.Find("StatsContainer"),
                info.Find("Divider2"),
                owner.difficultyText.transform.parent
            );
            StyleMods();
            StyleActions();
            var keyboardRoot = SongSelectionStyle.Rect(
                info.parent,
                "SongSearchKeyboard",
                24,
                326,
                702,
                278
            );
            keyboard = keyboardRoot.gameObject.AddComponent<SongSearchKeyboard>();
            keyboard.Build(info.parent, search, font);
            keyboard.VisibilityChanged += RefreshDifficultyVisibility;
            RefreshLanguage();
        }

        private void BuildSearch(RectTransform left)
        {
            var root = SongSelectionStyle.Rect(left, "SongSearch", 12, 52, 294, 44);
            var image = SongSelectionStyle.Fill(root, MainMenuStyle.Control, true);
            var viewport = SongSelectionStyle.Rect(root, "TextArea", 12, 0, 240, 44);
            viewport.gameObject.AddComponent<RectMask2D>();
            var text = SongSelectionStyle.Label(viewport, "Text", font, 17);
            text.overflowMode = TextOverflowModes.Overflow;
            SongSelectionStyle.Place(text.rectTransform, 0, 0, 240, 44);
            text.color = MainMenuStyle.Foreground;
            var placeholder = SongSelectionStyle.Label(viewport, "Placeholder", font, 16);
            placeholder.enableAutoSizing = true;
            placeholder.fontSizeMin = 13;
            placeholder.fontSizeMax = 16;
            SongSelectionStyle.Place(placeholder.rectTransform, 0, 0, 240, 44);
            placeholder.color = MainMenuStyle.Muted;
            Bind(placeholder, "ui_library_search_placeholder");
            search = root.gameObject.AddComponent<TMP_InputField>();
            search.targetGraphic = image;
            search.textViewport = viewport;
            search.textComponent = text;
            search.placeholder = placeholder;
            search.characterLimit = 128;
            search.lineType = TMP_InputField.LineType.SingleLine;
            search.richText = false;
            search.shouldHideSoftKeyboard = true;
            search.onFocusSelectAll = false;
            search.resetOnDeActivation = false;
            search.caretColor = MainMenuStyle.Cyan;
            search.customCaretColor = true;
            search.SetTextWithoutNotify(owner.LibraryQuery.SearchText);
            search.onValueChanged.AddListener(value =>
            {
                pendingSearch = value;
                keyboard?.SetResultCount(null);
                searchDeadline = Time.unscaledTime + 0.12f;
            });
            search.onSelect.AddListener(_ => ShowKeyboard());
            search.onSubmit.AddListener(_ =>
            {
                FlushSearch();
                keyboard?.Close();
            });
            MenuControlSound.Input(search);
            MainMenuStyle.HorizontalRule(root, 43, MainMenuStyle.DimRule, 12, end: 0.86f);
            var clear = SongSelectionStyle.Button(
                root,
                "ClearSearch",
                "",
                font,
                () =>
                {
                    search.text = "";
                    FlushSearch();
                },
                258,
                4,
                32,
                36,
                20,
                MenuCue.Deselect
            );
            MenuControlIcon.Create(clear.transform, MenuSymbol.Close, MainMenuStyle.Foreground);
            var openKeys = LocalButton(
                left,
                "OpenSearchKeyboard",
                "ui_library_keys",
                ShowKeyboard,
                312,
                52,
                66,
                44,
                13,
                MenuCue.Open
            );
            StyleSecondaryButton(openKeys);
        }

        private void Update()
        {
            scores?.Update();
            RefreshSession();
            if (pendingSearch != null && Time.unscaledTime >= searchDeadline)
                FlushSearch();
        }

        private void OnDisable()
        {
            scores?.Close();
            playlists?.Close();
            keyboard?.Close();
        }

        internal void RestoreScores(GameContext.ScoreReview review) => scores?.Restore(review);

        private void ShowScores()
        {
            FlushSearch();
            sortMenu.gameObject.SetActive(false);
            filterMenu.gameObject.SetActive(false);
            keyboard?.Close();
            scores.Open();
        }

        private void ShowPlaylists(bool add)
        {
            if (!owner.CatalogReady)
                return;
            FlushSearch();
            sortMenu.gameObject.SetActive(false);
            filterMenu.gameObject.SetActive(false);
            keyboard?.Close();
            if (add && owner.SelectedMap == null)
                return;
            playlists.Open(add ? owner.SelectedMap : null);
        }

        public string TakePendingSearch()
        {
            string value = pendingSearch;
            pendingSearch = null;
            return value;
        }

        private void FlushSearch()
        {
            if (pendingSearch == null || owner == null)
                return;
            string value = pendingSearch;
            pendingSearch = null;
            owner.SetSearch(value);
        }

        private void ShowKeyboard()
        {
            if (keyboard == null)
                return;
            sortMenu.gameObject.SetActive(false);
            filterMenu.gameObject.SetActive(false);
            keyboard.Show();
        }

        private void SelectRandom()
        {
            sortMenu.gameObject.SetActive(false);
            filterMenu.gameObject.SetActive(false);
            keyboard?.Close();
            owner.SelectRandomSong();
        }

        private void ToggleSort()
        {
            if (owner.LibraryQuery.RecentOnly)
            {
                filterMenu.gameObject.SetActive(false);
                keyboard?.Close();
                MenuSounds.Play(MenuCue.Step, "Song/RecentOrder");
                owner.ReverseRecentOrder();
                return;
            }
            ToggleMenu(sortMenu, filterMenu);
        }

        private void ToggleMenu(RectTransform menu, RectTransform other)
        {
            bool show = !menu.gameObject.activeSelf;
            MenuSounds.Play(show ? MenuCue.Open : MenuCue.Back, menu.name);
            other.gameObject.SetActive(false);
            menu.gameObject.SetActive(show);
            if (show)
                menu.SetAsLastSibling();
            keyboard?.Close();
        }

        private RectTransform Menu(RectTransform parent, string name, string heading, float height)
        {
            var menu = SongSelectionStyle.Rect(parent, name, 12, 188, 366, height);
            SongSelectionStyle.Fill(menu, MainMenuStyle.Surface, true);
            var text = SongSelectionStyle.Label(menu, "Heading", font, 18);
            SongSelectionStyle.Place(text.rectTransform, 14, 8, 280, 34);
            text.color = MainMenuStyle.Foreground;
            Bind(text, heading);
            MainMenuStyle.HeaderSeam(menu, 43, 14, height < 300 ? 0.37f : 0.72f);
            var close = SongSelectionStyle.Button(
                menu,
                "Close",
                "",
                font,
                () => menu.gameObject.SetActive(false),
                310,
                6,
                44,
                36,
                20,
                MenuCue.Back
            );
            MenuControlIcon.Create(close.transform, MenuSymbol.Close, MainMenuStyle.Foreground, 22);
            menu.gameObject.SetActive(false);
            MenuReveal.Fade(menu, duration: 0.16f);
            return menu;
        }

        private void BuildSortMenu(RectTransform left)
        {
            sortMenu = Menu(left, "SongSortMenu", "ui_library_sort", 264);
            for (int i = 0; i < 4; i++)
            {
                var mode = (SongSortMode)i;
                LocalButton(
                    sortMenu,
                    "Sort_" + mode,
                    SortKey(mode),
                    () =>
                    {
                        owner.SetSort(mode, owner.LibraryQuery.Descending);
                        sortMenu.gameObject.SetActive(false);
                    },
                    14,
                    48 + i * 40,
                    338,
                    34,
                    14,
                    MenuCue.Select
                );
            }
            direction = LocalButton(
                sortMenu,
                "SortDirection",
                "ui_library_ascending",
                () => owner.SetSort(owner.LibraryQuery.SortMode, !owner.LibraryQuery.Descending),
                14,
                216,
                338,
                36,
                14,
                MenuCue.Step
            );
            directionIcon = MenuControlIcon.Beside(direction, MenuSymbol.Ascending, true);
        }

        private void BuildFilterMenu(RectTransform left)
        {
            // 高度与下方列表区一致（760 - 188 - 60 = 512），完整遮住被裁开的残行。
            filterMenu = Menu(left, "SongFilterMenu", "ui_library_filter", 512);
            BuildFilterRow(
                0,
                "ui_library_bpm",
                new[] { "", "<120", "120–180", "180+" },
                value => owner.SetBpmRange((SongBpmRange)value)
            );
            BuildFilterRow(
                1,
                "ui_library_length",
                new[] { "", "<2:00", "2–4 min", "4:00+" },
                value => owner.SetLengthRange((SongLengthRange)value)
            );
            BuildFilterRow(
                2,
                "ui_library_ar",
                new[] { "", "<6", "6–8", "8+" },
                value => owner.SetApproachRange((SongApproachRange)value)
            );
            var media = SongSelectionStyle.Label(filterMenu, "MediaHeading", font, 13);
            SongSelectionStyle.Place(media.rectTransform, 14, 276, 338, 26);
            media.color = MainMenuStyle.Muted;
            Bind(media, "ui_media_any");
            storyboard = MediaChoice(
                "FilterStoryboard",
                "ui_media_sb",
                14,
                () =>
                    owner.SetMediaFilters(
                        !owner.LibraryQuery.WithStoryboard,
                        owner.LibraryQuery.WithVideo
                    )
            );
            video = MediaChoice(
                "FilterVideo",
                "ui_media_video",
                186,
                () =>
                    owner.SetMediaFilters(
                        owner.LibraryQuery.WithStoryboard,
                        !owner.LibraryQuery.WithVideo
                    )
            );
            MainMenuStyle.HorizontalRule(filterMenu, 442, MainMenuStyle.DimRule, 14);
            resetFilters = LocalButton(
                filterMenu,
                "ResetFilters",
                "ui_library_clear",
                owner.ClearLibraryFilters,
                14,
                458,
                338,
                36,
                14,
                MenuCue.Reset
            );
        }

        private Button MediaChoice(
            string name,
            string key,
            float x,
            UnityEngine.Events.UnityAction action
        )
        {
            var button = LocalButton(
                filterMenu,
                name,
                key,
                action,
                x,
                304,
                166,
                38,
                14,
                MenuCue.Select
            );
            var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            SongSelectionStyle.Place(label.rectTransform, 38, 0, 122, 38);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            var box = SongSelectionStyle.Rect(button.transform, "Box", 10, 10, 18, 18);
            SongSelectionStyle.Fill(box, MainMenuStyle.DimRule);
            var mark = SongSelectionStyle
                .Rect(box, "Tick", 1, 1, 16, 16)
                .gameObject.AddComponent<MenuCheckmarkGraphic>();
            mark.raycastTarget = false;
            mark.color = MainMenuStyle.Cyan;
            return button;
        }

        private static void CheckMedia(Button button, bool selected)
        {
            MainMenuStyle.StyleChoice(button, selected);
            button.GetComponentInChildren<MenuCheckmarkGraphic>(true).enabled = selected;
        }

        private void BuildFilterRow(int row, string key, string[] values, Action<int> action)
        {
            float top = 48 + row * 76;
            var label = SongSelectionStyle.Label(filterMenu, "FilterLabel_" + row, font, 13);
            SongSelectionStyle.Place(label.rectTransform, 14, top, 338, 26);
            label.color = MainMenuStyle.Muted;
            Bind(label, key);
            var buttons = new Button[4];
            for (int i = 0; i < 4; i++)
            {
                int value = i;
                buttons[i] = SongSelectionStyle.Button(
                    filterMenu,
                    "Filter_" + row + "_" + i,
                    values[i],
                    font,
                    () => action(value),
                    14 + i * 86,
                    top + 28,
                    80,
                    34,
                    12,
                    MenuCue.Select
                );
                if (i == 0)
                    Bind(buttons[i].GetComponentInChildren<TextMeshProUGUI>(), "ui_library_any");
            }
            filterRows.Add(buttons);
        }

        private void BuildEmpty(RectTransform viewport)
        {
            empty = SongSelectionStyle.Rect(viewport, "LibraryEmptyState", 0, 0, 342, 500);
            empty.anchorMin = Vector2.zero;
            empty.anchorMax = Vector2.one;
            empty.offsetMin = empty.offsetMax = Vector2.zero;
            SongSelectionStyle.Fill(empty, MainMenuStyle.Surface);
            emptyMessage = SongSelectionStyle.Label(
                empty,
                "Message",
                font,
                18,
                TextAlignmentOptions.Center
            );
            SongSelectionStyle.Place(emptyMessage.rectTransform, 16, 100, 310, 90);
            emptyMessage.color = MainMenuStyle.Muted;
            emptyMessage.textWrappingMode = TextWrappingModes.Normal;
            clearEmptyFilters = LocalButton(
                empty,
                "ClearEmptyFilters",
                "ui_library_clear",
                owner.ClearLibraryFilters,
                74,
                210,
                194,
                42,
                15,
                MenuCue.Reset
            );
            importEmptyLibrary = LocalButton(
                empty,
                "ImportEmptyLibrary",
                "ui_library_open_import",
                owner.OpenImportSettings,
                74,
                210,
                194,
                42,
                15,
                MenuCue.Open
            );
            retryLibrary = LocalButton(
                empty,
                "RetryLibrary",
                "ui_library_retry",
                owner.RefreshSongList,
                74,
                210,
                194,
                42,
                15,
                MenuCue.Tap
            );
            retryLibrary.gameObject.SetActive(false);
            empty.gameObject.SetActive(false);
        }

        private void StyleDetails(RectTransform info)
        {
            SongSelectionStyle.Fill(info, Color.clear);
            // 标题与元数据宽 702，两端各留 24 单位的羽化范围。
            AddContrastShade(info, "DetailContrastShade", 0, 0, 750, 306, 24);

            var header = info.Find("HeaderBar");
            if (header != null)
                header.gameObject.SetActive(false);
            if (owner.backgroundImage != null)
            {
                var fitter = owner.backgroundImage.GetComponent<AspectRatioFitter>();
                if (fitter != null)
                    fitter.enabled = false;
                owner.backgroundImage.raycastTarget = false;
                owner.backgroundImage.gameObject.SetActive(false);
            }
            SongSelectionStyle.Place(owner.titleText.rectTransform, 24, 16, 702, 54);
            SongSelectionStyle.ConfigureText(owner.titleText, 31);
            owner.titleText.color = MainMenuStyle.Foreground;
            var hover = SongSelectionStyle.Rect(info, "TitleHover", 24, 16, 702, 54);
            SongSelectionStyle.Fill(hover, Color.clear, true);
            hover.gameObject.AddComponent<SongTitleScroll>().Bind(owner.titleText);
            SongSelectionStyle.Place(owner.artistText.rectTransform, 24, 71, 386, 38);
            SongSelectionStyle.ConfigureText(owner.artistText, 20);
            owner.artistText.color = MainMenuStyle.Muted;
            addToPlaylist = LocalButton(
                info,
                "AddToPlaylist",
                "ui_playlist_add",
                () => ShowPlaylists(true),
                422,
                70,
                156,
                40,
                14,
                MenuCue.Open
            );
            StyleSecondaryButton(addToPlaylist);
            selectedFavorite = LocalButton(
                info,
                "SelectedSongFavorite",
                "ui_library_favorite_add",
                owner.ToggleSelectedFavorite,
                590,
                70,
                136,
                40,
                14,
                MenuCue.None
            );
            StyleSecondaryButton(selectedFavorite);
            favoriteIcon = MenuControlIcon.Beside(selectedFavorite, MenuSymbol.Favorite, true);
            var stats = (RectTransform)info.Find("StatsContainer");
            SongSelectionStyle.Place(stats, 24, 156, 702, 80);
            var statsColor = MainMenuStyle.Surface;
            statsColor.a = 0.92f;
            SongSelectionStyle.Fill(stats, statsColor);
            statReveal = MenuReveal.Fade(stats, 0.025f, 0.17f);
            var horizontal = stats.GetComponent<HorizontalLayoutGroup>();
            if (horizontal != null)
                horizontal.enabled = false;
            var statsFitter = stats.GetComponent<ContentSizeFitter>();
            if (statsFitter != null)
                statsFitter.enabled = false;
            int statIndex = 0;
            foreach (Transform cell in stats)
            {
                var vertical = cell.GetComponent<VerticalLayoutGroup>();
                if (vertical != null)
                    vertical.enabled = false;
                var cellFitter = cell.GetComponent<ContentSizeFitter>();
                if (cellFitter != null)
                    cellFitter.enabled = false;
                SongSelectionStyle.Place((RectTransform)cell, statIndex++ * 142, 0, 134, 80);
                SongSelectionStyle.Fill((RectTransform)cell, Color.clear);
                var label = cell.Find("Label").GetComponent<TextMeshProUGUI>();
                var value = cell.Find("Value").GetComponent<TextMeshProUGUI>();
                SongSelectionStyle.Place(label.rectTransform, 4, 2, 120, 28);
                label.rectTransform.anchorMax = new Vector2(1, 1);
                label.rectTransform.sizeDelta = new Vector2(-8, 28);
                SongSelectionStyle.ConfigureText(label, 15, TextAlignmentOptions.Center);
                label.color = MainMenuStyle.Muted;
                Bind(label, "ui_library_stat_" + cell.name.ToLowerInvariant());
                SongSelectionStyle.Place(value.rectTransform, 4, 32, 120, 44);
                value.rectTransform.anchorMax = new Vector2(1, 1);
                value.rectTransform.sizeDelta = new Vector2(-8, 44);
                SongSelectionStyle.ConfigureText(value, 25, TextAlignmentOptions.Center);
                if (MainMenuStyle.DisplayFont != null)
                    value.font = MainMenuStyle.DisplayFont;
            }
            PlaceDivider(info.Find("Divider1"), 146, joint: 0.57f);
            PlaceDivider(info.Find("Divider2"), 326, 0.54f);
            var selector = (RectTransform)owner.difficultyText.transform.parent;
            SongSelectionStyle.Place(selector, 24, 334, 702, 36);
            SongSelectionStyle.Fill(selector, Color.clear);
            SongSelectionStyle.Place(owner.difficultyText.rectTransform, 174, 0, 528, 36);
            SongSelectionStyle.ConfigureText(
                owner.difficultyText,
                16,
                TextAlignmentOptions.MidlineRight
            );
            owner.difficultyText.color = MainMenuStyle.Cyan;
            var caption = SongSelectionStyle.Label(selector, "DifficultyHeading", font, 18);
            SongSelectionStyle.Place(caption.rectTransform, 0, 0, 170, 36);
            Bind(caption, "ui_library_difficulty");
            difficultyScroll = MakeGridScroll(
                (RectTransform)owner.difficultyDropdownContainer,
                "Difficulty",
                24,
                378,
                702,
                202,
                new Vector2(334, 44)
            );
            owner.difficultyDropdownContainer = difficultyScroll.content;
            difficultyReveal = MenuReveal.Fade(difficultyScroll.content, 0.04f, 0.18f);
            metadata = SongSelectionStyle.Label(info, "MapMetadata", font, 16);
            SongSelectionStyle.Place(metadata.rectTransform, 24, 112, 702, 32);
            metadata.color = MainMenuStyle.Muted;
            metadata.OnPreRenderText += TintBpmDigits;
            MenuReveal.Fade(owner.titleText.rectTransform);
            MenuReveal.Fade(owner.artistText.rectTransform, 0.035f);
        }

        private void StyleMods()
        {
            var panel = (RectTransform)owner.modPanel.transform;
            SongSelectionStyle.Fill(panel, new Color32(23, 19, 32, 58));
            AddContrastShade(panel, "ModMultiplierContrastShade", 528, 0, 222, 110, 16);
            var header = panel.Find("HeaderBar");
            if (header != null)
                header.gameObject.SetActive(false);
            var heading = SongSelectionStyle.Label(panel, "ModsHeading", font, 24);
            SongSelectionStyle.Place(heading.rectTransform, 24, 14, 420, 44);
            heading.color = MainMenuStyle.Foreground;
            Bind(heading, "ui_mods");
            SongSelectionStyle.Place(owner.multiplierText.rectTransform, 548, 16, 178, 48);
            SongSelectionStyle.ConfigureText(
                owner.multiplierText,
                28,
                TextAlignmentOptions.MidlineRight
            );
            if (MainMenuStyle.DisplayFont != null)
                owner.multiplierText.font = MainMenuStyle.DisplayFont;
            SongSelectionStyle.Place(owner.activeModsText.rectTransform, 24, 64, 500, 32);
            SongSelectionStyle.ConfigureText(owner.activeModsText, 15);
            owner.activeModsText.color = MainMenuStyle.Muted;
            var multiplierLabel = SongSelectionStyle.Label(
                panel,
                "ScoreMultiplierLabel",
                font,
                13,
                TextAlignmentOptions.MidlineRight
            );
            SongSelectionStyle.Place(multiplierLabel.rectTransform, 548, 64, 178, 30);
            multiplierLabel.color = MainMenuStyle.Muted;
            Bind(multiplierLabel, "ui_library_score_multiplier");
            PlaceDivider(panel.Find("Divider"), 106, joint: 0.72f);
            var scroll = MakeGridScroll(
                (RectTransform)owner.modButtonContainer,
                "Mods",
                24,
                122,
                702,
                480,
                new Vector2(334, 108)
            );
            owner.modButtonContainer = scroll.content;
            MenuReveal.Fade(panel);
        }

        private static void AddContrastShade(
            RectTransform parent,
            string name,
            float x,
            float y,
            float width,
            float height,
            float feather
        )
        {
            var shade = SongSelectionStyle.Rect(parent, name, x, y, width, height);
            shade.SetAsFirstSibling();
            var dark = MainMenuStyle.Surface;
            dark.a = 0.62f;
            var light = dark;
            light.a = 0.53f;
            var graphic = shade.gameObject.AddComponent<SongSelectionBackdropGraphic>();
            graphic.Configure(dark, light, start: 0.34f, featherSize: feather);
        }

        private ScrollRect MakeGridScroll(
            RectTransform root,
            string name,
            float x,
            float y,
            float width,
            float height,
            Vector2 cell
        )
        {
            foreach (var layout in root.GetComponents<LayoutGroup>())
                layout.enabled = false;
            var fit = root.GetComponent<ContentSizeFitter>();
            if (fit != null)
                fit.enabled = false;
            SongSelectionStyle.Place(root, x, y, width, height);
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            var viewport = SongSelectionStyle.Rect(root, name + "Viewport", 0, 0, width, height);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            viewport.gameObject.AddComponent<RectMask2D>();
            SongSelectionStyle.Fill(viewport, Color.clear, true);
            var content = SongSelectionStyle.Rect(viewport, name + "Content", 0, 0, width - 24, 0);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            grid.cellSize = cell;
            grid.spacing = new Vector2(10, 8);
            grid.childAlignment = TextAnchor.UpperLeft;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter
                .FitMode
                .PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30;
            SongSelectionStyle.AddScrollbar(scroll, name + "Scrollbar");
            return scroll;
        }

        private void StyleActions()
        {
            var panel = (RectTransform)owner.playButton.transform.parent.parent;
            var panelImage = panel.GetComponent<Image>();
            if (panelImage != null)
                panelImage.color = Color.clear;
            MainMenuStyle.StyleButton(owner.backMenuButton, new Color32(25, 23, 35, 237));
            var leftAction = (RectTransform)owner.backMenuButton.transform;
            MainMenuStyle.Stroke(leftAction, 1, 15, 1, 43, MainMenuStyle.DimRule);
            MainMenuStyle.Stroke(leftAction, 1, 43, 6, 48, MainMenuStyle.DimRule);
            MainMenuStyle.StyleButton(owner.openModButton, MainMenuStyle.Control);
            MainMenuStyle.HorizontalRule(
                (RectTransform)owner.openModButton.transform,
                0,
                MainMenuStyle.DimRule,
                11
            );
            MainMenuStyle.StyleAction(
                owner.playButton,
                MainMenuStyle.RoseSurface,
                MainMenuStyle.Rose
            );
            foreach (
                var button in new[] { owner.backMenuButton, owner.openModButton, owner.playButton }
            )
            {
                var rect = (RectTransform)button.transform;
                rect.sizeDelta = new Vector2(rect.sizeDelta.x, 64);
                var text = button.GetComponentInChildren<TextMeshProUGUI>();
                SongSelectionStyle.ConfigureText(
                    text,
                    button == owner.playButton ? 27 : 20,
                    TextAlignmentOptions.Center
                );
                text.color = MainMenuStyle.Foreground;
            }
            // 与右侧 Mod 提示共用一行，满一分钟才显示，避免刚进选歌就出现零分钟。
            session = SongSelectionStyle.Label(panel, "SessionLength", font, 14);
            session.color = MainMenuStyle.Muted;
            var rectSession = session.rectTransform;
            rectSession.anchorMin = rectSession.anchorMax = new Vector2(0, .5f);
            rectSession.pivot = Vector2.zero;
            rectSession.anchoredPosition = new Vector2(24, 50);
            rectSession.sizeDelta = new Vector2(286, 30);
            playLabel = owner.playButton.GetComponentInChildren<TextMeshProUGUI>();
            RefreshPlayAction();
            if (owner.modStatusText != null)
            {
                SongSelectionStyle.ConfigureText(
                    owner.modStatusText,
                    14,
                    TextAlignmentOptions.MidlineRight
                );
                owner.modStatusText.color = MainMenuStyle.Cyan;
            }
        }

        private void RefreshSession()
        {
            if (session == null || GameContext.Instance == null)
                return;
            int minutes = (int)(GameContext.Instance.SessionSeconds / 60);
            if (minutes == shownMinutes)
                return;
            shownMinutes = minutes;
            session.text =
                minutes == 0 ? ""
                : minutes < 60
                    ? string.Format(LocalizationManager.GetText("ui_session_minutes"), minutes)
                : string.Format(
                    LocalizationManager.GetText("ui_session_hours"),
                    minutes / 60,
                    minutes % 60
                );
        }

        internal void RefreshPlayAction()
        {
            if (playLabel == null)
                return;
            string key =
                !owner.InPlaylist ? "ui_library_play"
                : GameContext.Instance.SelectedMods.HasMod(ModType.Auto) ? "ui_playlist_auto"
                : "ui_playlist_play";
            if (!labels.TryGetValue(playLabel, out string previous) || previous != key)
                Bind(playLabel, key);
        }

        private void StyleScrollButton(Button button, string key)
        {
            if (button == null)
                return;
            var rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(160, 42);
            MainMenuStyle.StyleButton(button, MainMenuStyle.Control);
            var text = button.GetComponentInChildren<TextMeshProUGUI>();
            SongSelectionStyle.ConfigureText(text, 16, TextAlignmentOptions.Center);
            text.color = MainMenuStyle.Foreground;
            Bind(text, key);
            MenuControlIcon.Beside(
                button,
                button == owner.scrollUpButton ? MenuSymbol.Up : MenuSymbol.Down,
                true
            );
        }

        private static void PlaceDivider(
            Transform divider,
            float y,
            float end = 1,
            float? joint = null
        )
        {
            if (divider == null)
                return;
            var rect = (RectTransform)divider;
            SongSelectionStyle.Place(rect, 24, y, 702, 1);
            SongSelectionStyle.Fill(rect, Color.clear);
            if (joint.HasValue)
                MainMenuStyle.HeaderSeam(rect, 0, 0, joint.Value);
            else
                MainMenuStyle.HorizontalRule(rect, 0, MainMenuStyle.DimRule, end: end);
        }

        public void ConfigureDifficulty(Button button, bool selected)
        {
            MainMenuStyle.StyleChoice(button, selected);
            var text = button.GetComponentInChildren<TextMeshProUGUI>();
            SongSelectionStyle.Place(text.rectTransform, 10, 0, 314, 44);
            SongSelectionStyle.ConfigureText(text, 19);
            text.color = selected ? MainMenuStyle.Cyan : MainMenuStyle.Foreground;
            if (selected)
                pendingDifficulty = (RectTransform)button.transform;
        }

        public void ConfigureMod(ModButtonController controller, ModType type, bool selected)
        {
            // Mod 面板初始停用，按钮控制器的 Awake 可能尚未运行。
            if (controller.button == null)
                controller.button = controller.GetComponent<Button>();
            controller.SetSelected(selected);
            MainMenuStyle.StyleChoice(controller.button, selected);
            SetModSelectionMark(controller.transform, selected);
            var icon = controller.GetComponentInChildren<ModSymbolGraphic>(true);
            if (icon == null)
            {
                var slot = SongSelectionStyle.Rect(
                    controller.transform,
                    "ModSymbol",
                    28,
                    15,
                    36,
                    36
                );
                icon = slot.gameObject.AddComponent<ModSymbolGraphic>();
                icon.raycastTarget = false;
                icon.SetMod(type);
            }
            icon.color = selected ? MainMenuStyle.Cyan : MainMenuStyle.Rule;
            controller.GetComponent<MenuControlSound>()?.SetVisual(icon.rectTransform);
            if (controller.shortNameText != null)
            {
                SongSelectionStyle.Place(controller.shortNameText.rectTransform, 14, 51, 64, 30);
                SongSelectionStyle.ConfigureText(
                    controller.shortNameText,
                    15,
                    TextAlignmentOptions.Center
                );
                controller.shortNameText.color = selected
                    ? MainMenuStyle.Cyan
                    : MainMenuStyle.Muted;
            }
            if (controller.fullNameText != null)
            {
                SongSelectionStyle.Place(controller.fullNameText.rectTransform, 94, 10, 226, 32);
                SongSelectionStyle.ConfigureText(controller.fullNameText, 16);
                controller.fullNameText.color = MainMenuStyle.Foreground;
            }
            if (controller.descriptionText != null)
            {
                SongSelectionStyle.Place(controller.descriptionText.rectTransform, 94, 46, 226, 54);
                SongSelectionStyle.ConfigureText(controller.descriptionText, 12);
                controller.descriptionText.textWrappingMode = TextWrappingModes.Normal;
                controller.descriptionText.color = MainMenuStyle.Muted;
            }
        }

        private static void SetModSelectionMark(Transform card, bool selected)
        {
            var mark = card.Find("ModSelectedMark") as RectTransform;
            if (mark == null)
            {
                mark = SongSelectionStyle.Rect(card, "ModSelectedMark", 6, 25, 20, 16);
                MainMenuStyle.Stroke(mark, 2, 8, 7, 13, MainMenuStyle.Foreground, 1.75f);
                MainMenuStyle.Stroke(mark, 7, 13, 18, 2, MainMenuStyle.Foreground, 1.75f);
            }
            mark.gameObject.SetActive(selected);
        }

        private void LateUpdate()
        {
            // 长曲库不要让滑块缩到射线无法命中的尺寸，保留整条轨道和原有方向。
            if (libraryScrollbar != null && libraryScrollbar.gameObject.activeInHierarchy)
            {
                float height = ((RectTransform)libraryScrollbar.handleRect.parent).rect.height;
                if (height > 36f && libraryScrollbar.size * height < 36f)
                    libraryScrollbar.size = 36f / height;
            }
            if (
                pendingDifficulty == null
                || difficultyScroll == null
                || !difficultyScroll.isActiveAndEnabled
            )
                return;
            Canvas.ForceUpdateCanvases();
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(
                difficultyScroll.viewport,
                pendingDifficulty
            );
            var viewport = difficultyScroll.viewport.rect;
            float delta =
                bounds.max.y > viewport.yMax ? -(bounds.max.y - viewport.yMax)
                : bounds.min.y < viewport.yMin ? viewport.yMin - bounds.min.y
                : 0;
            difficultyScroll.StopMovement();
            difficultyScroll.content.anchoredPosition += new Vector2(0, delta);
            pendingDifficulty = null;
        }

        public void RefreshLibrary(int visible, int total)
        {
            visibleCount = visible;
            totalCount = total;
            RefreshQueryControls();
            // 0 条时立即隐藏；非 0 条的溢出显隐由 AddScrollbar 的原生 AutoHide 管理。
            if (visible == 0)
            {
                libraryScroll.verticalScrollbar = null;
                libraryScrollbar.gameObject.SetActive(false);
            }
            else
            {
                libraryScroll.verticalScrollbar = libraryScrollbar;
            }
            RefreshDifficultyVisibility();
        }

        private void RefreshDifficultyVisibility()
        {
            if (difficultyScroll == null)
                return;
            bool visible =
                visibleCount > 0 && (keyboard == null || !keyboard.gameObject.activeSelf);
            if (!visible)
                difficultyScroll.StopMovement();
            scores?.SetVisible(visible);
        }

        internal void SetLibraryStatus(string caption, bool failed = false)
        {
            if (empty == null || (loadingCaption == caption && loadFailed == failed))
                return;
            bool changed = (loadingCaption == null) != (caption == null) || loadFailed != failed;
            loadFailed = failed;
            loadingCaption = caption;
            if (changed)
                RefreshQueryControls();
            else if (caption != null)
                emptyMessage.text = caption;
        }

        private void RefreshEmptyState()
        {
            if (loadingCaption != null)
            {
                empty.gameObject.SetActive(true);
                clearEmptyFilters.gameObject.SetActive(false);
                importEmptyLibrary.gameObject.SetActive(false);
                retryLibrary.gameObject.SetActive(loadFailed);
                emptyMessage.text = loadingCaption;
                return;
            }
            retryLibrary.gameObject.SetActive(false);
            empty.gameObject.SetActive(visibleCount == 0);
            clearEmptyFilters.gameObject.SetActive(!owner.InPlaylist && totalCount > 0);
            importEmptyLibrary.gameObject.SetActive(!owner.InPlaylist && totalCount == 0);
            var query = owner.LibraryQuery;
            bool noHistory =
                query.RecentOnly
                && !query.HasAttributeFilters
                && string.IsNullOrWhiteSpace(query.SearchText);
            emptyMessage.text = LocalizationManager.GetText(
                owner.InPlaylist ? "ui_playlist_empty"
                : totalCount == 0 ? "ui_library_empty"
                : noHistory ? "ui_library_recent_empty"
                : "ui_library_no_matches"
            );
            clearEmptyFilters.GetComponentInChildren<TextMeshProUGUI>(true).text =
                LocalizationManager.GetText(
                    noHistory ? "ui_library_browse_all" : "ui_library_clear"
                );
        }

        public void RefreshSelected(BeatmapMetadata map)
        {
            playlists?.RefreshSelection();
            scores?.Select(map);
            addToPlaylist.gameObject.SetActive(!owner.InPlaylist);
            addToPlaylist.interactable = map != null;
            owner.artistText.rectTransform.SetSizeWithCurrentAnchors(
                RectTransform.Axis.Horizontal,
                owner.InPlaylist ? 546 : 386
            );
            RefreshBackground();
            if (shownMapPath != map?.OsuFilePath)
            {
                shownMapPath = map?.OsuFilePath;
                statReveal?.Play();
                difficultyReveal?.Play();
            }
            bool favorite = map != null && owner.IsFavorite(map.FolderPath);
            favoriteIcon.SetSymbol(favorite ? MenuSymbol.Favorited : MenuSymbol.Favorite);
            favoriteIcon.color = favorite ? MainMenuStyle.Rose : MainMenuStyle.Muted;
            selectedFavorite.interactable = map != null;
            var favoriteLabel = selectedFavorite.GetComponentInChildren<TextMeshProUGUI>(true);
            favoriteLabel.text = LocalizationManager.GetText(
                favorite ? "ui_library_favorite_remove" : "ui_library_favorite_add"
            );
            favoriteLabel.color =
                favorite ? MainMenuStyle.Rose
                : map != null ? MainMenuStyle.Foreground
                : MainMenuStyle.Muted;
            MainMenuStyle.StyleButton(
                selectedFavorite,
                favorite ? MainMenuStyle.RoseSurface : SecondarySurface,
                favorite ? MainMenuStyle.Rose : (Color?)null
            );
            if (map == null)
            {
                bpmEnd = 0;
                metadata.text = LocalizationManager.GetText(
                    owner.InPlaylist && owner.PlaylistItem >= 0
                        ? "ui_playlist_missing"
                        : "ui_library_pick_hint"
                );
            }
        }

        public void RefreshBpm(BeatmapMetadata map, float bpm, Color? tint)
        {
            string number = bpm.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            string line = string.Format(
                LocalizationManager.GetText("ui_library_metadata"),
                string.IsNullOrWhiteSpace(map.Creator) ? "-" : map.Creator,
                number
            );
            bpmStart = line.LastIndexOf(number, StringComparison.Ordinal);
            bpmEnd = tint.HasValue && bpmStart >= 0 ? bpmStart + number.Length : 0;
            bpmColor = tint ?? metadata.color;
            metadata.text = line;
            // 切换难度时数值可能恰好相同，但变速状态已改变。
            metadata.havePropertiesChanged = true;
        }

        // 谱师名来自外部谱面，维持纯文本，只改 BPM 数字的顶点色。
        private void TintBpmDigits(TMP_TextInfo info)
        {
            if (bpmEnd == 0)
                return;
            for (int i = 0; i < info.characterCount; i++)
            {
                var c = info.characterInfo[i];
                if (!c.isVisible || c.index < bpmStart || c.index >= bpmEnd || c.character == '…')
                    continue;
                var colors = info.meshInfo[c.materialReferenceIndex].colors32;
                for (int corner = 0; corner < 4; corner++)
                    colors[c.vertexIndex + corner] = bpmColor;
            }
        }

        public void PanelChanged(bool modsOpen)
        {
            keyboard?.Close();
            sortMenu.gameObject.SetActive(false);
            filterMenu.gameObject.SetActive(false);
            MainMenuStyle.StyleButton(
                owner.openModButton,
                modsOpen ? MainMenuStyle.Surface : MainMenuStyle.Control
            );
            owner.openModButton.GetComponentInChildren<TextMeshProUGUI>().color =
                MainMenuStyle.Foreground;
        }

        private void RefreshBackground()
        {
            if (background != null)
            {
                background.RefreshUVs();
                return;
            }
            var image = owner.backgroundImage;
            if (image == null || image.texture == null)
                return;
            image.uvRect = SongSelectionStyle.CoverUvRect(
                new Vector2(image.texture.width, image.texture.height),
                image.rectTransform.rect.size
            );
        }

        public void RefreshLanguage()
        {
            foreach (var entry in labels)
                if (entry.Key != null)
                    entry.Key.text = LocalizationManager.GetText(entry.Value);
            shownMinutes = -1;
            RefreshSession();
            keyboard?.RefreshLanguage();
            playlists?.RefreshLanguage();
            // 扫描期间没有选中曲目，语言切换也要同步刷新详情区的提示。
            if (loadingCaption != null)
            {
                metadata.text = LocalizationManager.GetText("ui_library_pick_hint");
                if (loadFailed)
                    loadingCaption = LocalizationManager.GetText("ui_library_read_failed");
            }
            scores?.Refresh();
            RefreshQueryControls();
            if (owner != null && owner.openModButton != null)
                owner.openModButton.GetComponentInChildren<TextMeshProUGUI>().color =
                    MainMenuStyle.Foreground;
        }

        private void RefreshQueryControls()
        {
            if (count == null)
                return;
            openPlaylists.interactable = owner.CatalogReady;
            libraryHeader.gameObject.SetActive(!owner.InPlaylist);
            RefreshPlayAction();
            playlists.RefreshSelection();
            if (owner.InPlaylist)
            {
                sortMenu.gameObject.SetActive(false);
                filterMenu.gameObject.SetActive(false);
                RefreshEmptyState();
                return;
            }
            var query = owner.LibraryQuery;
            count.text = string.Format(
                LocalizationManager.GetText("ui_library_count"),
                visibleCount,
                totalCount
            );
            if (loadingCaption != null)
                count.text = "";
            keyboard?.SetResultCount(pendingSearch == null ? count.text : null);
            clearFilters.gameObject.SetActive(visibleCount > 0 && query.HasFilters);
            resetFilters.gameObject.SetActive(totalCount > 0);
            RefreshEmptyState();
            randomSong.interactable = visibleCount > 0 && loadingCaption == null;
            randomSong.GetComponentInChildren<TextMeshProUGUI>().color =
                visibleCount > 0 ? MainMenuStyle.Foreground : MainMenuStyle.Muted;
            MainMenuStyle.StyleTab(all, !query.FavoritesOnly && !query.RecentOnly);
            MainMenuStyle.StyleTab(favorites, query.FavoritesOnly);
            MainMenuStyle.StyleTab(recent, query.RecentOnly);
            if (query.RecentOnly)
                sortMenu.gameObject.SetActive(false);
            sort.GetComponentInChildren<TextMeshProUGUI>().text = query.RecentOnly
                ? LocalizationManager.GetText(
                    query.OldestFirst ? "ui_library_oldest" : "ui_library_newest"
                )
                : LocalizationManager.GetText(SortKey(query.SortMode));
            bool descending = query.RecentOnly ? !query.OldestFirst : query.Descending;
            sortIcon.SetSymbol(descending ? MenuSymbol.Descending : MenuSymbol.Ascending);
            directionIcon.SetSymbol(
                query.Descending ? MenuSymbol.Descending : MenuSymbol.Ascending
            );
            filterDot.enabled = query.HasAttributeFilters;
            direction.GetComponentInChildren<TextMeshProUGUI>().text = LocalizationManager.GetText(
                query.Descending ? "ui_library_descending" : "ui_library_ascending"
            );
            int[] values =
            {
                (int)query.BpmRange,
                (int)query.LengthRange,
                (int)query.ApproachRange,
            };
            CheckMedia(storyboard, query.WithStoryboard);
            CheckMedia(video, query.WithVideo);
            for (int row = 0; row < filterRows.Count; row++)
            for (int column = 0; column < 4; column++)
                MainMenuStyle.StyleChoice(filterRows[row][column], values[row] == column);
            if (pendingSearch == null)
                search.SetTextWithoutNotify(query.SearchText);
        }

        private Button LocalButton(
            Transform parent,
            string name,
            string key,
            UnityEngine.Events.UnityAction action,
            float x,
            float y,
            float width,
            float height,
            float size = 15,
            MenuCue cue = MenuCue.Tap
        )
        {
            var button = SongSelectionStyle.Button(
                parent,
                name,
                "",
                font,
                action,
                x,
                y,
                width,
                height,
                size,
                cue
            );
            // 排序和筛选标签会随语言、排序字段变化；保留图标用的宽度。
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            label.enableAutoSizing = true;
            label.fontSizeMin = size - 1;
            label.fontSizeMax = size + 2;
            Bind(label, key);
            return button;
        }

        private void Bind(TextMeshProUGUI text, string key)
        {
            labels[text] = key;
            var localized = text.GetComponent<LocalizedText>();
            if (localized != null)
                localized.localizationKey = key;
            text.text = LocalizationManager.GetText(key);
        }

        // 外围次操作改为低饱和深紫底衬配底部细线，保留整块热区并让位给主操作和青色导航。
        internal static void StyleSecondaryButton(Button button)
        {
            if (button == null)
                return;
            MainMenuStyle.StyleButton(button, SecondarySurface);
            var rect = (RectTransform)button.transform;
            if (rect.Find("SecondaryRule") != null)
                return;
            var rule = MainMenuStyle.HorizontalRule(
                rect,
                rect.sizeDelta.y - MainMenuStyle.LineThickness,
                MainMenuStyle.DimRule,
                8f,
                end: 0.92f
            );
            rule.name = "SecondaryRule";
        }

        private static string SortKey(SongSortMode mode) =>
            "ui_library_sort_" + mode.ToString().ToLowerInvariant();
    }
}
