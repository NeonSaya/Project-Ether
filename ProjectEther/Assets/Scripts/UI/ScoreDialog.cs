using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>设置页的昵称与成绩清理对话框。遮罩与原面板同级，打开时先关掉底层双手交互。</summary>
    internal sealed class ScoreDialog
    {
        private readonly CanvasGroup below;
        private readonly RectTransform shade;
        private readonly ScrollRect backgroundScroll;
        private bool wasScrollable;
        internal RectTransform Panel { get; private set; }
        internal bool IsOpen => shade != null && shade.gameObject.activeSelf;

        internal ScoreDialog(Transform surface, ScrollRect backgroundScroll = null)
        {
            below = surface.gameObject.AddComponent<CanvasGroup>();
            this.backgroundScroll = backgroundScroll;
            shade = SongSelectionStyle.Rect(surface.parent, "ScoreDialog", 0, 0, 0, 0);
            MenuPageStyle.Stretch(shade);
            SongSelectionStyle.Fill(shade, new Color32(8, 6, 14, 194), true);
            shade.gameObject.SetActive(false);
        }

        internal void Open(string titleKey, float width, float height)
        {
            if (!IsOpen && backgroundScroll != null)
            {
                wasScrollable = backgroundScroll.enabled;
                backgroundScroll.StopMovement();
                backgroundScroll.enabled = false;
            }
            below.interactable = below.blocksRaycasts = false;
            ClearPanel();
            shade.SetAsLastSibling();
            shade.gameObject.SetActive(true);
            Panel = SongSelectionStyle.Rect(shade, "ScorePanel", 0, 0, width, height);
            Panel.anchorMin = Panel.anchorMax = Panel.pivot = Vector2.one * .5f;
            SongSelectionStyle.Fill(Panel, MainMenuStyle.Surface, true);
            var title = Label(Panel, "Heading", 24, 11, width - 208, 46, 24);
            title.gameObject.AddComponent<LocalizedText>().SetKey(titleKey);
            MainMenuStyle.HeaderSeam(Panel, 64, 24, .64f);
            MenuReveal.Fade(Panel, duration: .15f);
        }

        private void ClearPanel()
        {
            if (Panel == null)
                return;
            Panel.gameObject.SetActive(false);
            Object.Destroy(Panel.gameObject);
            Panel = null;
        }

        internal void Close()
        {
            if (!IsOpen)
                return;
            shade.gameObject.SetActive(false);
            ClearPanel();
            if (below != null)
                below.interactable = below.blocksRaycasts = true;
            if (backgroundScroll != null && wasScrollable)
                backgroundScroll.enabled = true;
        }

        internal static TextMeshProUGUI Label(
            Transform parent,
            string name,
            float x,
            float y,
            float w,
            float h,
            float size,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft
        )
        {
            var label = SongSelectionStyle.Label(parent, name, MenuPageStyle.Font, size, align);
            SongSelectionStyle.Place(label.rectTransform, x, y, w, h);
            label.enableAutoSizing = true;
            label.fontSizeMin = Mathf.Min(14, size);
            label.fontSizeMax = size;
            return label;
        }

        internal static Button Action(
            Transform parent,
            string name,
            string key,
            UnityAction click,
            float x,
            float y,
            float width,
            MenuCue cue = MenuCue.Tap
        )
        {
            var button = SongSelectionStyle.Button(
                parent,
                name,
                "",
                MenuPageStyle.Font,
                click,
                x,
                y,
                width,
                44,
                18,
                cue
            );
            button
                .GetComponentInChildren<TextMeshProUGUI>(true)
                .gameObject.AddComponent<LocalizedText>()
                .SetKey(key);
            if (cue == MenuCue.Confirm)
                MainMenuStyle.StyleAction(
                    button,
                    MainMenuStyle.SelectedSurface,
                    MainMenuStyle.Cyan
                );
            if (cue == MenuCue.Reset)
                MainMenuStyle.StyleButton(button, MainMenuStyle.RoseSurface, MainMenuStyle.Rose);
            return button;
        }
    }
}
