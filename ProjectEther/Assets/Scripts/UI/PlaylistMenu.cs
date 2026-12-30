using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>歌单与曲库共用列表、试听和 Mod 面板，只有顶部操作和弹窗不同。</summary>
    internal sealed partial class PlaylistMenu
    {
        private static readonly Color DangerSurface = new Color32(42, 26, 36, 178);

        private readonly SimpleSongSelection owner;
        private readonly TMP_FontAsset font;
        private readonly RectTransform header;
        private readonly CanvasGroup headerGroup;
        private readonly TextMeshProUGUI title;
        private readonly TextMeshProUGUI position;
        private readonly TextMeshProUGUI duration;
        private System.Collections.Generic.IReadOnlyList<BeatmapSet> timedRows;
        private readonly Button sortTracks;
        private readonly Button up,
            down,
            remove;
        private readonly RectTransform overlay;
        private readonly CanvasGroup library;
        private RectTransform panel;
        private TextMeshProUGUI feedback;
        private BeatmapMetadata adding;
        private SongPlaylistStore Store => owner.Playlists;
        internal bool IsOpen => overlay.gameObject.activeInHierarchy;

        private static string Text(string key) => LocalizationManager.GetText(key);

        internal PlaylistMenu(SimpleSongSelection owner, RectTransform area, TMP_FontAsset font)
        {
            this.owner = owner;
            this.font = font;
            header = SongSelectionStyle.Rect(area, "PlaylistHeader", 0, 0, 390, 188);
            headerGroup = header.gameObject.AddComponent<CanvasGroup>();
            var mode = Label(header, "PlaylistMode", 14, 6, 116, 38, 19);
            mode.color = MainMenuStyle.Cyan;
            mode.gameObject.AddComponent<LocalizedText>().SetKey("ui_playlist_mode");
            BuildModeSwitch(header, () => owner.OpenPlaylist(-1), true);
            var managePlaylists = ActionButton(
                header,
                "ManagePlaylists",
                "ui_playlist_manage",
                () => Open(null),
                252,
                5,
                126,
                36,
                MenuCue.Open
            );
            SongSelectionView.StyleSecondaryButton(managePlaylists);
            MainMenuStyle.HeaderSeam(header, 46, 14, .61f);
            title = Label(header, "PlaylistTitle", 14, 54, 258, 42, 23);
            duration = Label(header, "PlaylistDuration", 276, 54, 100, 42, 18);
            duration.color = MainMenuStyle.Muted;
            duration.alignment = TextAlignmentOptions.MidlineRight;
            ResultScreenView.StyleNumber(duration, 18);
            position = Label(header, "PlaylistPosition", 14, 96, 214, 30, 15);
            position.color = MainMenuStyle.Cyan;
            sortTracks = ActionButton(
                header,
                "PlaylistSortTracks",
                "ui_playlist_sort_tracks",
                OrderTracks,
                228,
                93,
                150,
                36,
                MenuCue.Open
            );
            up = ActionButton(
                header,
                "PlaylistMoveUp",
                "ui_playlist_up",
                () => owner.MovePlaylistItem(-1),
                12,
                136,
                114,
                40,
                MenuCue.Step
            );
            down = ActionButton(
                header,
                "PlaylistMoveDown",
                "ui_playlist_down",
                () => owner.MovePlaylistItem(1),
                132,
                136,
                114,
                40,
                MenuCue.Step
            );
            remove = ActionButton(
                header,
                "PlaylistRemove",
                "ui_playlist_remove",
                ConfirmRemove,
                252,
                136,
                126,
                40
            );
            StyleDangerButton(remove);
            header.gameObject.SetActive(false);
            library = area.parent.gameObject.AddComponent<CanvasGroup>();
            overlay = SongSelectionStyle.Rect(area.parent.parent, "PlaylistDialog", 0, 0, 0, 0);
            MenuPageStyle.Stretch(overlay);
            // 压暗弹层背后干扰文字，保持与 MenuPageStyle.Backdrop 相近的遮衬浓度，不动 Z 与射线。
            SongSelectionStyle.Fill(overlay, new Color32(8, 6, 14, 232), true);
            overlay.gameObject.SetActive(false);
        }

        // 两个模式的切换键共用位置和大小，玩家可以在原处返回曲库。
        internal Button BuildModeSwitch(RectTransform parent, UnityAction action, bool exit)
        {
            var button = ActionButton(
                parent,
                exit ? "ExitPlaylist" : "LibraryPlaylists",
                exit ? "ui_playlist_exit" : "ui_playlist_enter",
                action,
                134,
                5,
                112,
                36,
                exit ? MenuCue.Back : MenuCue.Open
            );
            MainMenuStyle.StyleAction(
                button,
                MainMenuStyle.SelectedSurface,
                MainMenuStyle.Cyan,
                cutLeft: exit
            );
            button.GetComponentInChildren<TextMeshProUGUI>().color = MainMenuStyle.Cyan;
            MenuControlIcon.Beside(button, exit ? MenuSymbol.Return : MenuSymbol.Enter, exit);
            return button;
        }

        private TextMeshProUGUI Label(
            Transform parent,
            string name,
            float x,
            float y,
            float width,
            float height,
            float size
        )
        {
            var text = SongSelectionStyle.Label(parent, name, font, size);
            SongSelectionStyle.Place(text.rectTransform, x, y, width, height);
            return text;
        }

        private Button ActionButton(
            Transform parent,
            string name,
            string key,
            UnityAction action,
            float x,
            float y,
            float width,
            float height,
            MenuCue cue = MenuCue.Tap
        ) =>
            SetActionText(
                SongSelectionStyle.Button(
                    parent,
                    name,
                    key == null ? "" : Text(key),
                    font,
                    action,
                    x,
                    y,
                    width,
                    height,
                    15,
                    cue
                ),
                key
            );

        private DeleteConfirmButton DeleteActionButton(
            Transform parent,
            string name,
            string key,
            UnityAction action,
            float x,
            float y,
            float width,
            float height,
            MenuCue cue = MenuCue.Tap
        ) =>
            SetActionText(
                SongSelectionStyle.DeleteButton(
                    parent,
                    name,
                    key == null ? "" : Text(key),
                    font,
                    action,
                    x,
                    y,
                    width,
                    height,
                    15,
                    cue
                ),
                key
            );

        private static T SetActionText<T>(T button, string key)
            where T : Button
        {
            if (key != null)
                button
                    .GetComponentInChildren<TextMeshProUGUI>()
                    .gameObject.AddComponent<LocalizedText>()
                    .SetKey(key);
            return button;
        }

        // 与单曲详情使用同一原速谱面长度，先合计毫秒再取整，不包含菜单和额外片尾。
        private static string FormatDuration(double milliseconds)
        {
            long seconds = (long)Math.Round(milliseconds / 1000);
            return seconds < 3600
                ? $"{seconds / 60}:{seconds % 60:00}"
                : $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";
        }

        internal void RefreshSelection()
        {
            int index = owner.PlaylistIndex;
            headerGroup.interactable = owner.CatalogReady;
            header.gameObject.SetActive(index >= 0);
            if (index < 0)
                return;
            var list = Store.Lists[index];
            title.text = list.Name;
            if (timedRows != owner.PlaylistRows)
            {
                timedRows = owner.PlaylistRows;
                double total = 0;
                foreach (var row in timedRows)
                    if (!row.Missing)
                        total += row.Difficulties[0].Length;
                duration.text = FormatDuration(total);
            }
            int item = owner.PlaylistItem;
            position.text = string.Format(Text("ui_playlist_position"), item + 1, list.Count);
            sortTracks.interactable = list.Count > 1 && Store.CanWrite;
            up.interactable = item > 0;
            down.interactable = item >= 0 && item + 1 < list.Count;
            remove.interactable = item >= 0;
        }

        internal void RefreshLanguage()
        {
            RefreshSelection();
            if (Scroll != null)
                FilterLists();
            if (IsOpen)
                overlay.GetComponentInChildren<SongSearchKeyboard>(true)?.RefreshLanguage();
        }

        internal void Open(BeatmapMetadata map)
        {
            adding = map;
            searchTerm = "";
            scrollOffset = 0;
            revealIndex = owner.PlaylistIndex;
            Browse();
        }

        private void ClearPanel()
        {
            if (panel == null)
                return;
            ReleaseBrowser();
            panel.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(panel.gameObject);
            panel = null;
        }

        internal void Close()
        {
            if (library != null)
                library.blocksRaycasts = library.interactable = true;
            if (overlay == null)
                return;
            overlay.gameObject.SetActive(false);
            ClearPanel();
            adding = null;
        }

        private void Show(string heading, float height)
        {
            // 新遮罩的射线深度要等到下一次 Canvas 重建，先阻止同帧另一只手点到底层。
            library.blocksRaycasts = library.interactable = false;
            ClearPanel();
            overlay.SetAsLastSibling();
            overlay.gameObject.SetActive(true);
            panel = SongSelectionStyle.Rect(overlay, "PlaylistPanel", 0, 0, 750, height);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            SongSelectionStyle.Fill(panel, MainMenuStyle.Surface, true);
            var label = Label(panel, "Heading", 24, 12, 570, 42, 23);
            label.gameObject.AddComponent<LocalizedText>().SetKey(heading);
            var close = ActionButton(
                panel,
                "ClosePlaylists",
                null,
                Close,
                666,
                12,
                60,
                42,
                MenuCue.Back
            );
            MenuControlIcon.Create(close.transform, MenuSymbol.Close, MainMenuStyle.Foreground, 22);
            MainMenuStyle.HeaderSeam(panel, 64, 24, .68f);
            feedback = Label(panel, "PlaylistHint", 24, 72, 702, 32, 15);
            feedback.color = MainMenuStyle.Muted;
            MenuReveal.Fade(panel, duration: .14f);
        }

        private void Error(string key = "ui_playlist_error")
        {
            feedback.color = MainMenuStyle.Rose;
            feedback.text = Text(key);
        }

        private void Choose(int index)
        {
            if (!IsOpen)
                return;
            if (adding != null)
            {
                if (!Store.AddMap(index, adding.OsuFilePath))
                {
                    Error();
                    return;
                }
                Close();
                owner.PlaylistAdded();
                return;
            }
            Close();
            owner.OpenPlaylist(index);
        }

        private TMP_InputField Input(
            string name,
            float y,
            float width,
            float textWidth,
            string value
        )
        {
            return SongSearchKeyboard.CreateField(
                panel,
                font,
                name,
                y,
                width,
                textWidth,
                value,
                SongPlaylistStore.MaxNameLength
            );
        }

        private void Edit(int index)
        {
            Show(index < 0 ? "ui_playlist_new" : "ui_playlist_rename", 546);
            feedback.text = Text("ui_playlist_name_hint");
            var input = Input(
                "PlaylistName",
                114,
                702,
                678,
                index < 0 ? "" : Store.Lists[index].Name
            );
            var keyboardRoot = SongSelectionStyle.Rect(
                panel,
                "PlaylistKeyboard",
                24,
                174,
                702,
                278
            );
            var keyboard = keyboardRoot.gameObject.AddComponent<SongSearchKeyboard>();
            keyboard.Build(panel, input, font, "ui_playlist_name");
            SongSelectionStyle.Place(keyboardRoot, 24, 174, 702, 278);
            input.onSelect.AddListener(_ => keyboard.Show());
            keyboard.Show();
            ActionButton(
                panel,
                "CancelPlaylistEdit",
                "ui_back",
                Browse,
                24,
                478,
                198,
                44,
                MenuCue.Back
            );
            var save = ActionButton(
                panel,
                "SavePlaylist",
                "ui_playlist_save",
                () => Save(index, input.text),
                528,
                478,
                198,
                44,
                MenuCue.Confirm
            );
            MainMenuStyle.StyleAction(save, MainMenuStyle.SelectedSurface, MainMenuStyle.Cyan);
        }

        private void Save(int index, string name)
        {
            if (!IsOpen)
                return;
            name = name.Trim();
            int existing = Store.IndexOf(name);
            if (name.Length == 0 || (existing >= 0 && existing != index))
            {
                Error("ui_playlist_invalid");
                return;
            }
            bool active = index >= 0 && owner.PlaylistIndex == index;
            if (
                !(
                    index < 0
                        ? Store.CreatePlaylist(name, adding?.OsuFilePath)
                        : Store.Rename(index, name)
                )
            )
            {
                Error();
                return;
            }
            if (adding != null)
            {
                Close();
                owner.PlaylistAdded();
                return;
            }
            if (active)
                owner.ReloadPlaylist(index);
            if (index < 0)
                searchTerm = "";
            revealIndex = index < 0 ? Store.Lists.Count - 1 : index;
            Browse();
        }

        private void ConfirmDelete(int index)
        {
            Show("ui_playlist_delete_confirm", 236);
            feedback.text = Store.Lists[index].Name;
            Label(panel, "Help", 24, 108, 702, 34, 16).text = Text("ui_playlist_keep_maps");
            ActionButton(panel, "KeepPlaylist", "ui_back", Browse, 24, 166, 198, 46, MenuCue.Back);
            var button = DeleteActionButton(
                panel,
                "ConfirmDeletePlaylist",
                "ui_playlist_delete",
                () =>
                {
                    if (!IsOpen)
                        return;
                    bool active = index == owner.PlaylistIndex;
                    if (!Store.Delete(index))
                    {
                        Error();
                        return;
                    }
                    if (active)
                        owner.OpenPlaylist(-1);
                    Browse();
                },
                528,
                166,
                198,
                46,
                MenuCue.Reset
            );
            StyleDangerButton(button, action: true);
            button.BeginConfirmation();
        }

        private void OrderTracks()
        {
            var current = owner.PlaylistRows;
            int previewCount = Math.Min(3, current.Count);
            float footerY = 251 + previewCount * 50;
            Show("ui_playlist_sort_tracks", footerY + 122);
            feedback.text = Store.Lists[owner.PlaylistIndex].Name;
            var modes = new[]
            {
                SongSortMode.Title,
                SongSortMode.Artist,
                SongSortMode.Bpm,
                SongSortMode.Length,
            };
            var choices = new Button[modes.Length];
            var directions = new Button[2];
            int selected = 0;
            int direction = 0;
            var original = SettingsManager.Instance?.Settings?.displayOriginalLanguage ?? false;
            BeatmapSet[] ordered = null;

            var heading = Label(panel, "PreviewHeading", 24, 174, 268, 42, 18);
            heading.gameObject.AddComponent<LocalizedText>().SetKey("ui_playlist_preview");
            var titles = new TextMeshProUGUI[previewCount];
            var details = new TextMeshProUGUI[previewCount];
            var well = SongSelectionStyle.Rect(
                panel,
                "OrderPreview",
                24,
                227,
                702,
                50 * previewCount
            );
            SongSelectionStyle.Fill(well, new Color32(14, 12, 23, 175));
            for (int i = 0; i < previewCount; i++)
            {
                float y = i * 50;
                var number = Label(well, "Position", 14, y, 40, 50, 16);
                number.color = MainMenuStyle.Cyan;
                number.text = (i + 1).ToString("00");
                titles[i] = Label(well, "TrackPreview_" + i, 58, y, 388, 50, 16);
                details[i] = Label(well, "SortValue", 458, y, 228, 50, 15);
                details[i].alignment = TextAlignmentOptions.MidlineRight;
                details[i].color = MainMenuStyle.Muted;
                if (i > 0)
                    MainMenuStyle.HorizontalRule(well, y, MainMenuStyle.DimRule, 14);
            }

            void RefreshChoices()
            {
                for (int i = 0; i < choices.Length; i++)
                    MainMenuStyle.StyleTab(choices[i], i == selected);
                for (int i = 0; i < directions.Length; i++)
                    MainMenuStyle.StyleChoice(directions[i], i == direction);
                var mode = modes[selected];
                ordered = SongPlaylistStore.OrderedTracks(current, mode, direction == 1, original);
                for (int i = 0; i < previewCount; i++)
                {
                    var row = ordered[i];
                    var map = row.Difficulties[0];
                    titles[i].text = map.GetDisplayTitle(original);
                    details[i].text = row.Missing
                        ? Text("ui_playlist_missing")
                        : mode switch
                        {
                            SongSortMode.Bpm => map.BPM.ToString("0.#") + " BPM",
                            SongSortMode.Artist => map.GetDisplayArtist(original),
                            SongSortMode.Length => map.GetDisplayLength(),
                            _ => map.Version,
                        };
                }
            }

            for (int i = 0; i < modes.Length; i++)
            {
                int slot = i;
                choices[i] = ActionButton(
                    panel,
                    "TrackSort_" + modes[i],
                    "ui_library_sort_" + modes[i].ToString().ToLowerInvariant(),
                    () =>
                    {
                        selected = slot;
                        RefreshChoices();
                    },
                    24 + i * 178,
                    110,
                    168,
                    46,
                    MenuCue.Select
                );
            }
            for (int i = 0; i < directions.Length; i++)
            {
                int slot = i;
                directions[i] = ActionButton(
                    panel,
                    i == 0 ? "TrackSortAscending" : "TrackSortDescending",
                    i == 0 ? "ui_library_ascending" : "ui_library_descending",
                    () =>
                    {
                        direction = slot;
                        RefreshChoices();
                    },
                    382 + i * 178,
                    174,
                    166,
                    40,
                    MenuCue.Select
                );
                MenuControlIcon.Beside(
                    directions[i],
                    i == 0 ? MenuSymbol.Ascending : MenuSymbol.Descending,
                    true
                );
            }
            RefreshChoices();
            var hint = Label(panel, "SaveHint", 24, footerY - 11, 702, 30, 14);
            hint.color = MainMenuStyle.Muted;
            hint.gameObject.AddComponent<LocalizedText>().SetKey("ui_playlist_sort_hint");
            MainMenuStyle.HorizontalRule(panel, footerY + 32, MainMenuStyle.DimRule, 24);
            ActionButton(
                panel,
                "CancelTrackSort",
                "ui_playlist_cancel",
                Close,
                24,
                footerY + 50,
                168,
                48,
                MenuCue.Back
            );
            var confirm = ActionButton(
                panel,
                "ConfirmTrackSort",
                "ui_playlist_save_order",
                () =>
                {
                    if (!IsOpen || !owner.InPlaylist)
                        return;
                    if (!Store.SaveTrackOrder(owner.PlaylistIndex, ordered))
                    {
                        Error();
                        return;
                    }
                    Close();
                    owner.ReloadPlaylist(owner.PlaylistIndex);
                },
                470,
                footerY + 50,
                256,
                48,
                MenuCue.Confirm
            );
            MainMenuStyle.StyleAction(confirm, MainMenuStyle.SelectedSurface, MainMenuStyle.Cyan);
        }

        private void ConfirmRemove()
        {
            int index = owner.PlaylistIndex;
            int item = owner.PlaylistItem;
            if (item < 0 || index < 0)
                return;
            Show("ui_playlist_remove_confirm", 192);
            feedback.text = System.IO.Path.GetFileNameWithoutExtension(Store.MapPath(index, item));
            ActionButton(
                panel,
                "KeepPlaylistItem",
                "ui_back",
                Close,
                24,
                122,
                198,
                46,
                MenuCue.Back
            );
            var button = DeleteActionButton(
                panel,
                "ConfirmRemove",
                "ui_playlist_remove",
                () =>
                {
                    if (!IsOpen)
                        return;
                    if (!Store.RemoveMap(index, item))
                    {
                        Error();
                        return;
                    }
                    Close();
                    owner.ReloadPlaylist(index, Mathf.Min(item, Store.Lists[index].Count - 1));
                },
                528,
                122,
                198,
                46,
                MenuCue.Reset
            );
            StyleDangerButton(button, action: true);
            button.BeginConfirmation();
        }

        // 危险动作改为弱底配玫瑰字与细边线，与主操作实心玫瑰区隔，不改位置热区与确认语义。
        private static void StyleDangerButton(Button button, bool action = false)
        {
            if (action)
                MainMenuStyle.StyleAction(button, DangerSurface, MainMenuStyle.Rose);
            else
            {
                MainMenuStyle.StyleButton(button, DangerSurface, MainMenuStyle.Rose);
                var rect = (RectTransform)button.transform;
                var ruleColor = MainMenuStyle.Rose;
                ruleColor.a = 0.55f;
                if (rect.Find("DangerRule") == null)
                    MainMenuStyle
                        .HorizontalRule(
                            rect,
                            rect.sizeDelta.y - MainMenuStyle.LineThickness,
                            ruleColor,
                            8f,
                            end: 0.92f
                        )
                        .name = "DangerRule";
            }
            var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null)
                label.color = MainMenuStyle.Rose;
        }
    }
}
