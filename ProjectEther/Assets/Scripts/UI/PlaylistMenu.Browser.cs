using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    internal sealed partial class PlaylistMenu
    {
        private const int WindowSize = 6;
        private const float Stride = 61f;
        private const float ListTop = 166f;
        private readonly List<int> matches = new List<int>();
        private readonly List<ListRow> rows = new List<ListRow>();
        private string searchTerm = "";
        private float scrollOffset;
        private float offsetBeforeSearch;
        private int revealIndex = -1;
        private IReadOnlyList<BeatmapSet> timedCatalog;
        private Dictionary<string, float> lengths;

        private enum ListOrder
        {
            Manual,
            Name,
            NameDescending,
        }

        private ListOrder listOrder;
        private Button orderButton;
        private MenuControlIcon orderSymbol;
        private TextMeshProUGUI countLabel;
        private TextMeshProUGUI noMatches;
        private RectTransform footer;
        private SongSearchKeyboard searchKeyboard;
        private Scrollbar bar;
        internal ScrollRect Scroll { get; private set; }

        private sealed class ListRow
        {
            public RectTransform Root;
            public Button Select,
                Up,
                Down,
                Rename,
                Delete;
            public TextMeshProUGUI Name,
                Caption;
            public MenuControlIcon Action,
                UpIcon,
                DownIcon;
            public int Index = -1;
            public int Position;
        }

        private void ReleaseBrowser()
        {
            if (Scroll == null)
                return;
            Scroll.onValueChanged.RemoveListener(Scrolled);
            Scroll = null;
            rows.Clear();
            matches.Clear();
            searchKeyboard = null;
        }

        private void Browse()
        {
            int count = Store.Lists.Count;
            Show(adding == null ? "ui_playlists" : "ui_playlist_add", 195);
            feedback.text =
                adding != null
                    ? $"{adding.Title}  /  {adding.Version}"
                    : Text(count == 0 ? "ui_playlist_first" : "ui_playlist_pick");
            footer = SongSelectionStyle.Rect(panel, "PlaylistFooter", 24, 129, 702, 44);
            var create = ActionButton(
                footer,
                "NewPlaylist",
                "ui_playlist_new",
                () => Edit(-1),
                0,
                0,
                235,
                44,
                MenuCue.Open
            );
            MainMenuStyle.StyleAction(create, MainMenuStyle.SelectedSurface, MainMenuStyle.Cyan);
            create.interactable = Store.CanWrite;
            if (!Store.CanWrite)
                Error();
            if (count == 0)
                return;

            countLabel = Label(footer, "PlaylistMatchCount", 342, 0, 360, 44, 15);
            countLabel.alignment = TextAlignmentOptions.MidlineRight;
            countLabel.color = MainMenuStyle.Muted;
            BuildListSearch();
            var root = SongSelectionStyle.Rect(panel, "PlaylistScroll", 24, ListTop, 702, 1);
            Scroll = root.gameObject.AddComponent<PlaylistScrollRect>();
            Scroll.horizontal = false;
            Scroll.movementType = ScrollRect.MovementType.Clamped;
            Scroll.scrollSensitivity = Stride;
            var viewport = SongSelectionStyle.Rect(root, "Viewport", 0, 0, 0, 0);
            MenuPageStyle.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            SongSelectionStyle.Fill(viewport, Color.clear, true);
            Scroll.viewport = viewport;
            Scroll.content = SongSelectionStyle.Rect(viewport, "PlaylistRows", 0, 0, 678, 0);
            bar = SongSelectionStyle.AddScrollbar(Scroll, "PlaylistScrollbar");
            Scroll.onValueChanged.AddListener(Scrolled);
            noMatches = Label(viewport, "PlaylistNoMatches", 0, 0, 678, 52, 16);
            noMatches.alignment = TextAlignmentOptions.Center;
            noMatches.color = MainMenuStyle.Muted;
            FilterLists();
        }

        private void BuildListSearch()
        {
            var field = Input("PlaylistSearch", 108, 448, 378, searchTerm);
            var hint = Label(field.textViewport, "Hint", 0, 0, 378, 46, 15);
            hint.color = MainMenuStyle.Muted;
            hint.gameObject.AddComponent<LocalizedText>().SetKey("ui_playlist_search");
            field.placeholder = hint;
            field.ForceLabelUpdate();
            var clear = ActionButton(
                field.transform,
                "ClearPlaylistSearch",
                null,
                () => field.text = "",
                402,
                3,
                40,
                40,
                MenuCue.Deselect
            );
            MenuControlIcon.Create(clear.transform, MenuSymbol.Close, MainMenuStyle.Muted);
            field.onValueChanged.AddListener(value =>
            {
                string term = value.Trim();
                if (term == searchTerm)
                    return;
                if (searchTerm.Length == 0)
                    offsetBeforeSearch = scrollOffset;
                searchTerm = term;
                scrollOffset = searchTerm.Length == 0 ? offsetBeforeSearch : 0;
                FilterLists();
            });
            void ShowKeyboard()
            {
                if (searchKeyboard == null)
                {
                    var keys = SongSelectionStyle.Rect(
                        panel,
                        "PlaylistSearchKeyboard",
                        24,
                        290,
                        702,
                        278
                    );
                    searchKeyboard = keys.gameObject.AddComponent<SongSearchKeyboard>();
                    searchKeyboard.Build(panel, field, font, "ui_playlist_search");
                    searchKeyboard.SetResultCount(countLabel.text);
                    SongSelectionStyle.Place(keys, 24, 290, 702, 278);
                    searchKeyboard.VisibilityChanged += LayoutBrowser;
                }
                searchKeyboard.Show();
            }
            field.onSelect.AddListener(_ => ShowKeyboard());
            field.onSubmit.AddListener(_ => searchKeyboard?.Close());
            ActionButton(
                panel,
                "PlaylistKeys",
                "ui_library_keys",
                ShowKeyboard,
                480,
                108,
                82,
                46,
                MenuCue.Open
            );
            orderButton = ActionButton(
                panel,
                "PlaylistListSort",
                null,
                () =>
                {
                    listOrder = listOrder switch
                    {
                        ListOrder.Manual => ListOrder.Name,
                        ListOrder.Name => ListOrder.NameDescending,
                        _ => ListOrder.Manual,
                    };
                    scrollOffset = 0;
                    offsetBeforeSearch = 0;
                    FilterLists();
                },
                570,
                108,
                156,
                46,
                MenuCue.Step
            );
            orderSymbol = MenuControlIcon.Beside(orderButton, MenuSymbol.Manual, true);
        }

        private void LayoutBrowser()
        {
            if (Scroll == null)
                return;
            bool typing = searchKeyboard != null && searchKeyboard.gameObject.activeSelf;
            int visible = typing ? 2 : Mathf.Clamp(matches.Count, 1, WindowSize);
            float height = visible * Stride - 9;
            ((RectTransform)Scroll.transform).sizeDelta = new Vector2(702, height);
            float top = typing ? 580 : ListTop + height + 15;
            footer.anchoredPosition = new Vector2(24, -top);
            panel.sizeDelta = new Vector2(750, top + 66);
            PositionRows();
        }

        private void FilterLists()
        {
            // 排序只影响当前可见索引，增删改仍按存档下标定位。
            matches.Clear();
            for (int i = 0; i < Store.Lists.Count; i++)
                if (
                    Store.Lists[i].Name.IndexOf(searchTerm, StringComparison.OrdinalIgnoreCase) >= 0
                )
                    matches.Add(i);
            if (listOrder != ListOrder.Manual)
                matches.Sort(
                    (a, b) =>
                        listOrder == ListOrder.Name
                            ? StringComparer.OrdinalIgnoreCase.Compare(
                                Store.Lists[a].Name,
                                Store.Lists[b].Name
                            )
                            : StringComparer.OrdinalIgnoreCase.Compare(
                                Store.Lists[b].Name,
                                Store.Lists[a].Name
                            )
                );
            orderButton.GetComponentInChildren<TextMeshProUGUI>().text = Text(
                listOrder switch
                {
                    ListOrder.Name => "ui_playlist_name_asc",
                    ListOrder.NameDescending => "ui_playlist_name_desc",
                    _ => "ui_playlist_manual",
                }
            );
            orderSymbol.SetSymbol(
                listOrder switch
                {
                    ListOrder.Name => MenuSymbol.Ascending,
                    ListOrder.NameDescending => MenuSymbol.Descending,
                    _ => MenuSymbol.Manual,
                }
            );
            MainMenuStyle.StyleChoice(orderButton, listOrder != ListOrder.Manual);
            countLabel.text = string.Format(
                Text("ui_playlist_count"),
                matches.Count,
                Store.Lists.Count
            );
            searchKeyboard?.SetResultCount(countLabel.text);
            noMatches.text = Text("ui_playlist_no_match");
            noMatches.gameObject.SetActive(matches.Count == 0);
            Scroll.content.sizeDelta = new Vector2(678, Mathf.Max(0, matches.Count * Stride - 9));
            foreach (var row in rows)
                row.Index = -1;
            LayoutBrowser();
        }

        private void PositionRows()
        {
            if (revealIndex >= 0)
            {
                int found = matches.IndexOf(revealIndex);
                if (found >= 0)
                    scrollOffset = Mathf.Clamp(
                        scrollOffset,
                        (found + 1) * Stride - 9 - Scroll.viewport.rect.height,
                        found * Stride
                    );
                revealIndex = -1;
            }
            Scroll.StopMovement();
            float travel = Mathf.Max(0, Scroll.content.rect.height - Scroll.viewport.rect.height);
            scrollOffset = Mathf.Clamp(scrollOffset, 0, travel);
            Scroll.content.anchoredPosition = new Vector2(0, scrollOffset);
            Scroll.verticalScrollbar = travel > 0 ? bar : null;
            bar.gameObject.SetActive(travel > 0);
            Scrolled(Vector2.zero);
        }

        // 只创建一屏和上下缓冲行。复用控件时始终按存档中的实际索引操作。
        private void Scrolled(Vector2 unused)
        {
            int start = Mathf.Max(
                0,
                Mathf.FloorToInt(Scroll.content.anchoredPosition.y / Stride) - 1
            );
            scrollOffset = Scroll.content.anchoredPosition.y;
            int capacity = Mathf.Min(matches.Count, WindowSize + 3);
            while (rows.Count < capacity)
                rows.Add(CreateRow());
            for (int i = 0; i < rows.Count; i++)
            {
                int slot = start + i;
                var row = rows[slot % rows.Count];
                if (slot >= matches.Count)
                {
                    row.Root.gameObject.SetActive(false);
                    row.Index = -1;
                    continue;
                }
                if (row.Index == matches[slot] && row.Position == slot)
                    continue;
                row.Position = slot;
                row.Index = matches[slot];
                row.Root.gameObject.SetActive(true);
                row.Root.anchoredPosition = new Vector2(0, -slot * Stride);
                BindRow(row);
            }
        }

        private ListRow CreateRow()
        {
            var row = new ListRow
            {
                Root = SongSelectionStyle.Rect(Scroll.content, "ListRow", 0, 0, 678, 52),
            };
            float width = adding == null ? 350 : 678;
            row.Select = ActionButton(
                row.Root,
                "Choose",
                null,
                () => Choose(row.Index),
                0,
                0,
                width,
                52,
                MenuCue.Select
            );
            row.Name = row.Select.GetComponentInChildren<TextMeshProUGUI>();
            row.Name.alignment = TextAlignmentOptions.MidlineLeft;
            row.Name.margin = new Vector4(13, 0, 146, 0);
            row.Caption = Label(row.Select.transform, "PlaylistCount", width - 145, 0, 132, 52, 14);
            row.Caption.alignment = TextAlignmentOptions.MidlineRight;
            row.Caption.color = MainMenuStyle.Cyan;
            row.Caption.enableAutoSizing = true;
            row.Caption.fontSizeMin = 12;
            row.Caption.fontSizeMax = 14;
            row.Action = MenuControlIcon.Create(
                row.Select.transform,
                adding == null ? MenuSymbol.Enter : MenuSymbol.Add,
                MainMenuStyle.Cyan,
                18,
                -18
            );
            row.Action.rectTransform.anchorMin = row.Action.rectTransform.anchorMax = new Vector2(
                1,
                .5f
            );
            row.Caption.rectTransform.anchorMin = row.Caption.rectTransform.anchorMax = Vector2.one;
            row.Caption.rectTransform.anchoredPosition = new Vector2(-145, 0);
            MenuPageStyle.Stretch(row.Name.rectTransform);
            if (adding != null)
                return row;
            row.Up = ActionButton(
                row.Root,
                "Up",
                null,
                () => Move(row.Position, -1),
                358,
                0,
                50,
                52,
                MenuCue.Step
            );
            row.UpIcon = MenuControlIcon.Create(
                row.Up.transform,
                MenuSymbol.Up,
                MainMenuStyle.Foreground
            );
            row.Down = ActionButton(
                row.Root,
                "Down",
                null,
                () => Move(row.Position, 1),
                414,
                0,
                50,
                52,
                MenuCue.Step
            );
            row.DownIcon = MenuControlIcon.Create(
                row.Down.transform,
                MenuSymbol.Down,
                MainMenuStyle.Foreground
            );
            row.Rename = ActionButton(
                row.Root,
                "Rename",
                "ui_playlist_rename",
                () => Edit(row.Index),
                472,
                0,
                104,
                52
            );
            row.Delete = ActionButton(
                row.Root,
                "Delete",
                "ui_playlist_delete",
                () => ConfirmDelete(row.Index),
                584,
                0,
                94,
                52
            );
            MainMenuStyle.StyleButton(row.Delete, MainMenuStyle.RoseSurface, MainMenuStyle.Rose);
            return row;
        }

        private string PlaylistCaption(SongPlaylistStore.Playlist list)
        {
            if (adding != null)
                return string.Format(Text("ui_playlist_add_row"), list.Count);
            if (timedCatalog != owner.Catalog)
            {
                timedCatalog = owner.Catalog;
                lengths = Store.Lengths(timedCatalog);
            }
            double total = 0;
            foreach (string key in list.maps)
                if (lengths.TryGetValue(key, out float length))
                    total += length;
            return string.Format(Text("ui_playlist_open_row"), list.Count, FormatDuration(total));
        }

        private void BindRow(ListRow row)
        {
            int index = row.Index;
            var list = Store.Lists[index];
            bool exists = adding != null && Store.Contains(index, adding.OsuFilePath);
            row.Select.name = "PlaylistOpen_" + index;
            row.Name.text = list.Name;
            row.Caption.text = exists ? Text("ui_playlist_added") : PlaylistCaption(list);
            row.Select.interactable = !exists && (adding == null || Store.CanWrite);
            row.Action.enabled = !exists;
            row.Caption.margin = new Vector4(0, 0, exists ? 0 : 20, 0);
            MainMenuStyle.StyleChoice(row.Select, owner.PlaylistIndex == index || exists);
            if (adding != null)
                return;
            bool manual = listOrder == ListOrder.Manual;
            row.Up.gameObject.SetActive(manual);
            row.Down.gameObject.SetActive(manual);
            ((RectTransform)row.Select.transform).sizeDelta = new Vector2(manual ? 350 : 464, 52);
            row.Up.name = "ListUp_" + index;
            row.Down.name = "ListDown_" + index;
            row.Rename.name = "RenamePlaylist_" + index;
            row.Delete.name = "DeletePlaylist_" + index;
            row.Up.interactable = Store.CanWrite && manual && row.Position > 0;
            row.Down.interactable = Store.CanWrite && manual && row.Position + 1 < matches.Count;
            row.UpIcon.color = row.Up.interactable
                ? MainMenuStyle.Foreground
                : MainMenuStyle.DimRule;
            row.DownIcon.color = row.Down.interactable
                ? MainMenuStyle.Foreground
                : MainMenuStyle.DimRule;
            row.Rename.interactable = row.Delete.interactable = Store.CanWrite;
        }

        private void Move(int slot, int step)
        {
            if (listOrder != ListOrder.Manual || (uint)(slot + step) >= matches.Count)
                return;
            int target = matches[slot + step];
            if (!Store.Move(matches[slot], target))
            {
                Error();
                return;
            }
            revealIndex = target;
            FilterLists();
        }
    }
}
