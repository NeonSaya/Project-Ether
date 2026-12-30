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
            // TryGetComponent 正确处理 Unity 假 null，避免拿到未挂上的组件包装器导致后续访问抛异常
            if (!surface.gameObject.TryGetComponent<CanvasGroup>(out var existing))
                existing = surface.gameObject.AddComponent<CanvasGroup>();
            below = existing;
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
        ) =>
            StyleAction(
                SongSelectionStyle.Button(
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
                ),
                key,
                cue
            );

        internal static DeleteConfirmButton DeleteAction(
            Transform parent,
            string name,
            string key,
            UnityAction click,
            float x,
            float y,
            float width,
            MenuCue cue = MenuCue.Tap
        ) =>
            StyleAction(
                SongSelectionStyle.DeleteButton(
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
                ),
                key,
                cue
            );

        private static T StyleAction<T>(T button, string key, MenuCue cue)
            where T : Button
        {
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

        /// <summary>设置内重置/清空专用：与底部「重置全部设置」同源的玫瑰文字、细玫瑰线与深紫弱底。</summary>
        internal static void StyleRoseOutline(Button button)
        {
            if (button == null)
                return;
            MainMenuStyle.StyleButton(button, new Color32(33, 29, 43, 220), MainMenuStyle.Rose);
            var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null)
                label.color = MainMenuStyle.Rose;
            var rect = (RectTransform)button.transform;
            float top = Mathf.Max(0f, rect.rect.height - 2f);
            var edge = MainMenuStyle.Rose;
            edge.a = 0.85f;
            MainMenuStyle.HorizontalRule(rect, top, edge, 12f);
        }
    }
}
