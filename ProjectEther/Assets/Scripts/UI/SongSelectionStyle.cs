using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>选歌与 Mod 页共用的扁平化配色及控件样式。</summary>
    internal static class SongSelectionStyle
    {
        /// <summary>按原始比例居中裁剪，填满预览框，不拉伸图片。</summary>
        internal static Rect CoverUvRect(Vector2 textureSize, Vector2 frameSize)
        {
            if (textureSize.x <= 0 || textureSize.y <= 0 || frameSize.x <= 0 || frameSize.y <= 0)
                return new Rect(0, 0, 1, 1);
            float sourceAspect = textureSize.x / textureSize.y;
            float targetAspect = frameSize.x / frameSize.y;
            if (sourceAspect > targetAspect)
            {
                float width = targetAspect / sourceAspect;
                return new Rect((1 - width) * 0.5f, 0, width, 1);
            }
            float height = sourceAspect / targetAspect;
            return new Rect(0, (1 - height) * 0.5f, 1, height);
        }

        internal static RectTransform Rect(
            Transform parent,
            string name,
            float x,
            float y,
            float width,
            float height
        )
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            Place(rect, x, y, width, height);
            return rect;
        }

        internal static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static Image Fill(RectTransform rect, Color color, bool raycast = false)
        {
            var image = rect.GetComponent<Image>() ?? rect.gameObject.AddComponent<Image>();
            image.sprite = null;
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        internal static TextMeshProUGUI Label(
            Transform parent,
            string name,
            TMP_FontAsset font,
            float size = 16f,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft
        )
        {
            var rect = Rect(parent, name, 0, 0, 100, Mathf.Ceil(size * 1.6f + 4));
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font != null ? font : TMP_Settings.defaultFontAsset;
            ConfigureText(text, size, alignment);
            text.text = "";
            return text;
        }

        internal static void ConfigureText(
            TextMeshProUGUI text,
            float size,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft
        )
        {
            text.fontSize = size;
            text.color = MainMenuStyle.Foreground;
            text.enableAutoSizing = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.richText = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.alignment = alignment;
            text.raycastTarget = false;
        }

        internal static Button Button(
            Transform parent,
            string name,
            string label,
            TMP_FontAsset font,
            UnityAction action,
            float x,
            float y,
            float width,
            float height,
            float size = 15f,
            MenuCue cue = MenuCue.Tap
        ) => MakeButton<Button>(parent, name, label, font, action, x, y, width, height, size, cue);

        internal static DeleteConfirmButton DeleteButton(
            Transform parent,
            string name,
            string label,
            TMP_FontAsset font,
            UnityAction action,
            float x,
            float y,
            float width,
            float height,
            float size = 15f,
            MenuCue cue = MenuCue.Tap
        ) =>
            MakeButton<DeleteConfirmButton>(
                parent,
                name,
                label,
                font,
                action,
                x,
                y,
                width,
                height,
                size,
                cue
            );

        private static T MakeButton<T>(
            Transform parent,
            string name,
            string label,
            TMP_FontAsset font,
            UnityAction action,
            float x,
            float y,
            float width,
            float height,
            float size,
            MenuCue cue
        )
            where T : Button
        {
            var rect = Rect(parent, name, x, y, width, height);
            var button = rect.gameObject.AddComponent<T>();
            button.targetGraphic = Fill(rect, Color.white, true);
            MainMenuStyle.StyleButton(button, MainMenuStyle.Control);
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var text = Label(rect, "Text", font, size, TextAlignmentOptions.Center);
            Place(text.rectTransform, 6, 0, width - 12, height);
            text.text = label;
            text.color = MainMenuStyle.Foreground;
            MenuControlSound.Button(button, cue);
            if (action != null)
                button.onClick.AddListener(action);
            return button;
        }

        internal static void ConfigureButton(Button button, Color color, Color? accent = null)
        {
            if (button.targetGraphic != null)
                button.targetGraphic.color = Color.white;
            var colors = button.colors;
            colors.normalColor = color;
            colors.highlightedColor = Color.Lerp(color, accent ?? MainMenuStyle.Cyan, 0.18f);
            colors.pressedColor = Color.Lerp(color, accent ?? MainMenuStyle.Cyan, 0.32f);
            colors.selectedColor = color;
            colors.disabledColor = new Color(0.14f, 0.16f, 0.21f, 0.65f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.transition = Selectable.Transition.ColorTint;
            if (button.targetGraphic != null)
                button.targetGraphic.CrossFadeColor(
                    button.IsInteractable() ? color : colors.disabledColor,
                    0,
                    true,
                    true
                );
        }

        internal static Scrollbar AddScrollbar(ScrollRect scroll, string name)
        {
            var track = Rect(scroll.transform, name, 0, 0, 18, 100);
            track.anchorMin = new Vector2(1, 0);
            track.anchorMax = new Vector2(1, 1);
            track.pivot = new Vector2(1, 0.5f);
            track.offsetMin = new Vector2(-18, 0);
            track.offsetMax = Vector2.zero;
            Fill(track, MainMenuStyle.Surface, true);
            ScrollbarLine(track, "TrackLine", MainMenuStyle.LineThickness, MainMenuStyle.DimRule);
            var area = Rect(track, "SlidingArea", 0, 0, 18, 100);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = new Vector2(3, 3);
            area.offsetMax = new Vector2(-3, -3);
            var handle = Rect(area, "Handle", 0, 0, 12, 50);
            handle.anchorMin = Vector2.zero;
            handle.anchorMax = Vector2.one;
            handle.offsetMin = handle.offsetMax = Vector2.zero;
            // 细线只负责显示，拖动和点击仍使用原来的滑块与整条轨道。
            Fill(handle, Color.clear, true);
            var graphic = ScrollbarLine(handle, "ThumbLine", 3, Color.white);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = graphic;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            var colors = scrollbar.colors;
            colors.normalColor = MainMenuStyle.Rule;
            colors.highlightedColor = MainMenuStyle.Cyan;
            colors.pressedColor = MainMenuStyle.Cyan;
            colors.selectedColor = MainMenuStyle.Rule;
            scrollbar.colors = colors;
            scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            scroll.verticalScrollbar = scrollbar;
            // 原生 AutoHide 仅控制滚动条显隐，保留视口右侧 24 单位槽位不跳动。
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            scroll.viewport.offsetMin = Vector2.zero;
            scroll.viewport.offsetMax = new Vector2(-24, 0);
            return scrollbar;
        }

        private static Image ScrollbarLine(
            RectTransform parent,
            string name,
            float width,
            Color color
        )
        {
            var line = Rect(parent, name, 0, 0, width, 0);
            line.anchorMin = new Vector2(0.5f, 0);
            line.anchorMax = new Vector2(0.5f, 1);
            line.pivot = new Vector2(0.5f, 0.5f);
            line.anchoredPosition = Vector2.zero;
            return Fill(line, color);
        }
    }
}
