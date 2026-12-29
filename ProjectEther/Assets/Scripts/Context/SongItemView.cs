using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OsuVR
{
    public class SongItemView : MonoBehaviour
    {
        [Header("UI 组件")]
        public TextMeshProUGUI titleText;
        public TextMeshProUGUI artistText;
        public TextMeshProUGUI difficultyCountText;
        public Button myButton;
        public Image backgroundImage;

        private BeatmapMetadata _metadata;
        private bool _isSelected = false;
        private bool hovered;
        private int difficultyCount;
        private int playlistPosition;
        private bool missing;
        private TextMeshProUGUI metadataText;
        private Button favoriteButton;
        private MenuControlIcon favoriteIcon;

        private Image selectionMark;

        public BeatmapMetadata Metadata => _metadata;

        void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += OnLanguageChanged;
        }

        void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= OnLanguageChanged;
        }

        private void OnLanguageChanged()
        {
            RefreshDisplay();
        }

        public void Setup(
            BeatmapMetadata metadata,
            int difficultyCount,
            UnityAction<BeatmapMetadata> onClickAction
        )
        {
            _metadata = metadata;
            this.difficultyCount = difficultyCount;

            bool useOriginalLanguage = false;
            if (SettingsManager.Instance != null && SettingsManager.Instance.Settings != null)
            {
                useOriginalLanguage = SettingsManager.Instance.Settings.displayOriginalLanguage;
            }

            if (titleText)
                titleText.text = metadata.GetDisplayTitle(useOriginalLanguage);
            if (artistText)
                artistText.text = metadata.GetDisplayArtist(useOriginalLanguage);
            if (difficultyCountText)
                difficultyCountText.text = $"{difficultyCount}D";

            if (backgroundImage == null)
            {
                backgroundImage = GetComponent<Image>();
            }

            SetSelected(false);

            myButton.onClick.RemoveAllListeners();
            MenuControlSound.Watch(myButton, metadata.OsuFilePath);
            myButton.onClick.AddListener(() =>
            {
                onClickAction.Invoke(_metadata);
            });
        }

        public void SetSelected(bool selected)
        {
            _isSelected = selected;

            if (backgroundImage != null)
            {
                backgroundImage.color =
                    selected ? MainMenuStyle.SelectedSurface
                    : hovered ? MainMenuStyle.Control
                    : MainMenuStyle.Surface;
            }

            if (selectionMark != null)
                selectionMark.color = selected ? MainMenuStyle.Cyan : Color.clear;
            Color textColor = selected ? MainMenuStyle.Cyan : MainMenuStyle.Foreground;
            if (titleText)
                titleText.color = textColor;
            if (artistText)
                artistText.color = MainMenuStyle.Muted;
        }

        public bool IsSelected => _isSelected;

        internal void SetHovered(bool value)
        {
            hovered = value;
            SetSelected(_isSelected);
        }

        public void ConfigureLibraryRow(
            bool favorite,
            System.Action toggleFavorite,
            TMP_FontAsset font
        )
        {
            var layout = GetComponent<LayoutElement>() ?? gameObject.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = 92;
            layout.flexibleHeight = 0;
            titleText =
                titleText != null
                    ? titleText
                    : SongSelectionStyle.Label(transform, "Title", font, 17);
            artistText =
                artistText != null
                    ? artistText
                    : SongSelectionStyle.Label(transform, "Artist", font, 13);
            StyleRowText(titleText, 1, 36, 20);
            // 短标题优先用大字；长标题先缩到原字号，再按原规则省略。
            titleText.fontSizeMin = 17;
            titleText.fontSizeMax = 20;
            titleText.enableAutoSizing = true;
            gameObject.AddComponent<SongTitleScroll>().Bind(titleText, this);
            StyleRowText(artistText, 36, 30, 16);
            if (difficultyCountText != null)
                difficultyCountText.gameObject.SetActive(false);
            metadataText = SongSelectionStyle.Label(transform, "LibraryMetadata", font, 12);
            StyleRowText(metadataText, 63, 28, 14);
            metadataText.color = MainMenuStyle.Muted;
            favoriteButton = SongSelectionStyle.Button(
                transform,
                "Favorite",
                "",
                font,
                () => toggleFavorite?.Invoke(),
                0,
                24,
                40,
                42,
                22,
                MenuCue.None
            );
            var favoriteRect = (RectTransform)favoriteButton.transform;
            MenuControlSound.Watch(favoriteButton, $"Favorite/{_metadata?.OsuFilePath}");
            favoriteRect.anchorMin = favoriteRect.anchorMax = new Vector2(1, 1);
            favoriteRect.anchoredPosition = new Vector2(-48, -24);
            favoriteIcon = MenuControlIcon.Create(
                favoriteButton.transform,
                MenuSymbol.Favorite,
                MainMenuStyle.Muted,
                23
            );
            var divider = SongSelectionStyle.Rect(transform, "Divider", 0, 91, 342, 1);
            divider.anchorMax = new Vector2(1, 1);
            divider.sizeDelta = new Vector2(0, 1);
            SongSelectionStyle.Fill(divider, MainMenuStyle.DimRule);
            selectionMark = MainMenuStyle.Stroke(
                transform,
                3,
                10,
                3,
                31,
                _isSelected ? MainMenuStyle.Cyan : Color.clear
            );
            if (myButton != null)
            {
                var colors = myButton.colors;
                colors.normalColor = colors.highlightedColor = colors.selectedColor = Color.white;
                colors.pressedColor = new Color(0.9f, 0.95f, 1f);
                myButton.colors = colors;
            }
            SetFavorite(favorite);
            RefreshDisplay();
        }

        private static void StyleRowText(TextMeshProUGUI text, float y, float height, float size)
        {
            SongSelectionStyle.Place(text.rectTransform, 12, y, 270, height);
            text.rectTransform.anchorMax = new Vector2(1, 1);
            text.rectTransform.sizeDelta = new Vector2(-68, height);
            SongSelectionStyle.ConfigureText(text, size);
        }

        internal void ProtectRecycledButtons()
        {
            myButton.gameObject.AddComponent<RecycledRowPress>();
            favoriteButton.gameObject.AddComponent<RecycledRowPress>();
        }

        internal void RebindFavorite(bool favorite, System.Action toggle)
        {
            favoriteButton.onClick.RemoveAllListeners();
            favoriteButton.onClick.AddListener(() => toggle());
            MenuControlSound.Watch(favoriteButton, $"Favorite/{_metadata?.OsuFilePath}");
            SetFavorite(favorite);
            RefreshDisplay();
        }

        public void SetFavorite(bool value)
        {
            if (favoriteIcon == null)
                return;
            favoriteIcon.SetSymbol(value ? MenuSymbol.Favorited : MenuSymbol.Favorite);
            favoriteIcon.color = value ? MainMenuStyle.Rose : MainMenuStyle.Muted;
            MainMenuStyle.StyleButton(
                favoriteButton,
                value ? MainMenuStyle.RoseSurface : MainMenuStyle.Surface,
                value ? MainMenuStyle.Rose : (Color?)null
            );
        }

        public void RefreshDisplay()
        {
            if (_metadata == null)
                return;

            bool useOriginalLanguage = false;
            if (SettingsManager.Instance != null && SettingsManager.Instance.Settings != null)
            {
                useOriginalLanguage = SettingsManager.Instance.Settings.displayOriginalLanguage;
            }

            if (titleText)
                titleText.text = _metadata.GetDisplayTitle(useOriginalLanguage);
            if (artistText)
                artistText.text = _metadata.GetDisplayArtist(useOriginalLanguage);
            if (metadataText != null && playlistPosition > 0)
            {
                metadataText.text =
                    $"{playlistPosition:00}   /   "
                    + (
                        missing
                            ? LocalizationManager.GetText("ui_playlist_missing")
                            : _metadata.Version
                    );
                metadataText.color = missing ? MainMenuStyle.Rose : MainMenuStyle.Cyan;
            }
            else if (metadataText != null)
                metadataText.text = string.Format(
                    LocalizationManager.GetText("ui_library_row_metadata"),
                    _metadata.BPM.ToString(
                        "0.#",
                        System.Globalization.CultureInfo.InvariantCulture
                    ),
                    _metadata.GetDisplayLength(),
                    difficultyCount
                );
        }

        internal void ShowPlaylistPosition(int position, bool unavailable)
        {
            playlistPosition = position;
            missing = unavailable;
            favoriteButton.gameObject.SetActive(!missing);
            RefreshDisplay();
        }
    }

    // 射线按下即消费，普通指针在抬起时才产生点击。行被复用时只取消该行尚未消费的按压。
    internal sealed class RecycledRowPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        private readonly System.Collections.Generic.HashSet<PointerEventData> presses = new();

        public void OnPointerDown(PointerEventData data) => presses.Add(data);

        public void OnPointerUp(PointerEventData data) => presses.Remove(data);

        private void OnDisable()
        {
            foreach (var press in presses)
                press.eligibleForClick = false;
            presses.Clear();
        }
    }
}
