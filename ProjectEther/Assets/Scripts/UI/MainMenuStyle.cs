using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>主菜单与子页共用的细线、哑光底色和文字配色。</summary>
    internal static class MainMenuStyle
    {
        internal const float LineThickness = 1.1f;

        internal static readonly Color Foreground = new Color32(243, 242, 247, 255);
        internal static readonly Color Muted = new Color32(193, 189, 205, 255);
        internal static readonly Color Rule = new Color32(148, 173, 181, 225);
        internal static readonly Color Cyan = new Color32(102, 205, 211, 255);
        internal static readonly Color Rose = new Color32(207, 152, 176, 255);
        internal static readonly Color Surface = new Color32(23, 19, 32, 255);
        internal static readonly Color Control = new Color32(37, 31, 48, 242);
        internal static readonly Color SelectedSurface = new Color32(30, 47, 55, 247);
        internal static readonly Color RoseSurface = new Color32(65, 41, 56, 249);
        internal static readonly Color DimRule = new Color32(145, 156, 175, 124);
        internal static readonly Color Amber = new Color32(232, 196, 140, 255);

        private static TMP_FontAsset displayFont;

        internal static TMP_FontAsset DisplayFont =>
            displayFont ??= Resources.Load<TMP_FontAsset>("MainMenu/Oxanium Title SDF");

        internal static Image HorizontalRule(
            RectTransform parent,
            float top,
            Color color,
            float inset = 0,
            float start = 0,
            float end = 1
        )
        {
            var rule = MenuPageStyle.Rect(parent, "Rule", 0, 0, 0, LineThickness);
            rule.anchorMin = new Vector2(start, 1);
            rule.anchorMax = new Vector2(end, 1);
            rule.offsetMin = new Vector2(Mathf.Lerp(inset, -inset, start), -top - LineThickness);
            rule.offsetMax = new Vector2(Mathf.Lerp(inset, -inset, end), -top);
            return SongSelectionStyle.Fill(rule, color);
        }

        internal static void HeaderSeam(
            RectTransform parent,
            float top,
            float inset,
            float joint,
            Color? tailColor = null
        )
        {
            // 与启动标题一样先留窄缝，再接一段稍高的细线。
            var rail = MenuPageStyle.Rect(parent, "HeaderSeam", 0, top, 0, 0);
            rail.anchorMax = Vector2.one;
            rail.offsetMin = new Vector2(inset, -top);
            rail.offsetMax = new Vector2(-inset, -top);
            HorizontalRule(rail, 0, DimRule, end: joint);

            var turn = MenuPageStyle.Rect(rail, "SeamJoin", 0, 0, 0, 0);
            turn.anchorMin = turn.anchorMax = new Vector2(joint, 1);
            turn.anchoredPosition = new Vector2(4, -LineThickness * 0.5f);
            Stroke(turn, 0, 0, 7, -4, tailColor ?? DimRule);

            var tail = MenuPageStyle.Rect(rail, "Rule", 0, -4, 0, LineThickness);
            tail.anchorMin = new Vector2(joint, 1);
            tail.anchorMax = Vector2.one;
            tail.offsetMin = new Vector2(16, 4 - LineThickness);
            tail.offsetMax = new Vector2(0, 4);
            MenuReveal.Trace(SongSelectionStyle.Fill(tail, tailColor ?? DimRule));
        }

        internal static void StyleButton(Button button, Color surface, Color? accent = null) =>
            SongSelectionStyle.ConfigureButton(button, surface, accent ?? Cyan);

        internal static void StyleChoice(Button button, bool selected) =>
            StyleButton(
                button,
                selected ? SelectedSurface : Control,
                selected ? Cyan : (Color?)null
            );

        internal static void StyleTab(Button button, bool selected)
        {
            StyleChoice(button, selected);
            var mark = button.transform.Find("TabUnderline") as RectTransform;
            if (mark == null && selected)
            {
                mark = MenuPageStyle.Rect(button.transform, "TabUnderline", 0, 0, 0, 0);
                mark.anchorMin = new Vector2(0.29f, 0);
                mark.anchorMax = new Vector2(0.71f, 0);
                mark.offsetMin = new Vector2(0, 2);
                mark.offsetMax = new Vector2(0, 2 + LineThickness);
                MenuReveal.Trace(SongSelectionStyle.Fill(mark, Cyan), 0f);
            }
            if (mark != null)
                mark.gameObject.SetActive(selected);
        }

        internal static void StyleAction(
            Button button,
            Color surface,
            Color accent,
            bool cutLeft = false
        )
        {
            // 斜切只画在显示层，原 Image 继续提供整块矩形热区。
            if (button.targetGraphic != null)
                button.targetGraphic.color = Color.clear;
            var face = MenuPageStyle.Rect(button.transform, "ActionFace", 0, 0, 0, 0);
            face.pivot = Vector2.one * 0.5f;
            MenuPageStyle.Stretch(face);
            if (cutLeft)
                face.localScale = new Vector3(-1, 1, 1);
            face.SetAsFirstSibling();
            var graphic = face.gameObject.AddComponent<MenuActionFace>();
            graphic.raycastTarget = false;
            button.targetGraphic = graphic;
            StyleButton(button, surface, accent);

            const float cut = MenuActionFace.CornerCut;
            var edge = MenuPageStyle.Rect(face, "ActionEdge", 0, 0, cut, cut);
            edge.anchorMin = edge.anchorMax = Vector2.one;
            edge.anchoredPosition = new Vector2(-cut, 0);
            accent.a = 0.68f;
            Stroke(edge, -21, 0.5f, 0, 0.5f, accent);
            Stroke(edge, 0, 0.5f, cut - 0.5f, cut, accent);
        }

        internal static RectTransform ButtonVisuals(RectTransform button)
        {
            var visuals = MenuPageStyle.Rect(
                button,
                "Visuals",
                0,
                0,
                button.rect.width,
                button.rect.height
            );
            visuals.anchorMin = visuals.anchorMax = visuals.pivot = Vector2.one * 0.5f;
            visuals.anchoredPosition = Vector2.zero;
            return visuals;
        }

        internal static Image Stroke(
            Transform parent,
            float x1,
            float y1,
            float x2,
            float y2,
            Color color,
            float thickness = LineThickness
        )
        {
            var direction = new Vector2(x2 - x1, y1 - y2);
            var rect = MenuPageStyle.Rect(parent, "Line", x1, y1, direction.magnitude, thickness);
            rect.pivot = new Vector2(0, 0.5f);
            rect.localRotation = Quaternion.Euler(
                0,
                0,
                Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg
            );
            return SongSelectionStyle.Fill(rect, color);
        }
    }
}
