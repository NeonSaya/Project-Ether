using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>游玩 HUD 与暂停界面的显示样式，复用现有布局、热区与更新时序。</summary>
    internal static class GameplayUiStyle
    {
        internal static void Hud(ScoreBoardController board)
        {
            var background = board.transform.Find("Background_Bar") as RectTransform;
            if (background == null || !background.TryGetComponent<Image>(out var plate))
                return;

            var curve = background.GetComponent<CurvedUIEffect>();
            plate.color = Color.clear;
            var oldRule = background.Find("Decor_Line")?.GetComponent<Image>();
            if (oldRule != null)
                oldRule.color = Color.clear;

            // 细线沿用原有曲率，读数后方保持通透。
            HudPiece(
                background,
                curve,
                "AccuracyRail",
                0.195f,
                0.448f,
                -55,
                3.2f,
                WithAlpha(MainMenuStyle.Cyan, 0.62f),
                8
            );
            HudPiece(
                background,
                curve,
                "ScoreRail",
                0.552f,
                0.766f,
                -55,
                3.2f,
                WithAlpha(MainMenuStyle.Rule, 0.57f),
                8
            );
            HudPiece(
                background,
                curve,
                "OuterRail",
                0.773f,
                0.803f,
                -49,
                3.2f,
                WithAlpha(MainMenuStyle.Rose, 0.64f),
                3
            );

            MenuReveal.Fade(background, duration: 0.18f);
            var label = board.comboGroup?.transform.Find("Label_Combo")?.GetComponent<TMP_Text>();
            Display(board.textAcc, MainMenuStyle.Foreground);
            Display(board.textScore, MainMenuStyle.Foreground, 0.65f);
            Display(
                board.textCombo,
                Color.Lerp(MainMenuStyle.Foreground, MainMenuStyle.Cyan, 0.22f)
            );
            Display(label, MainMenuStyle.Muted, 1f);
        }

        private static void HudPiece(
            RectTransform parent,
            CurvedUIEffect sourceCurve,
            string name,
            float start,
            float end,
            float centerY,
            float height,
            Color color,
            int segments
        )
        {
            var rect = MenuPageStyle.Rect(parent, name, 0, 0, 0, height);
            rect.anchorMin = new Vector2(start, 0.5f);
            rect.anchorMax = new Vector2(end, 0.5f);
            rect.offsetMin = new Vector2(0, centerY - height * 0.5f);
            rect.offsetMax = new Vector2(0, centerY + height * 0.5f);
            SongSelectionStyle.Fill(rect, color);
            if (sourceCurve == null || !sourceCurve.enabled)
                return;

            var curve = rect.gameObject.AddComponent<CurvedUIEffect>();
            curve.curveRadius = sourceCurve.curveRadius;
            curve.curveMultiplier = sourceCurve.curveMultiplier;
            curve.tessellationSegments = segments;
        }

        internal static Image Pause(VRPauseMenu menu)
        {
            var panel = menu.transform.Find("PauseMenu_Container") as RectTransform;
            if (panel == null)
                return null;

            if (panel.TryGetComponent<Image>(out var background))
                background.color = WithAlpha(MainMenuStyle.Surface, 0.94f);
            MenuReveal.Fade(panel, duration: 0.20f);

            var title = panel.Find("Title")?.GetComponent<TextMeshProUGUI>();
            // 本地化组件会记住英文用的字体，并按语言切回已有的思源黑体。
            Display(title, MainMenuStyle.Foreground, 0.65f);
            AttachPauseOutline(title);
            MainMenuStyle.Stroke(panel, 15, 34, 15, 16, MainMenuStyle.DimRule);
            MainMenuStyle.Stroke(panel, 15, 16, 57, 16, MainMenuStyle.DimRule);
            MainMenuStyle.HeaderSeam(panel, 69, 36, 0.64f);
            MainMenuStyle.HorizontalRule(
                panel,
                278,
                WithAlpha(MainMenuStyle.Rose, 0.42f),
                17,
                start: 0.71f
            );

            PauseButton(menu.continueButton, MainMenuStyle.SelectedSurface, MainMenuStyle.Cyan);
            PauseButton(menu.retryButton, MainMenuStyle.Control, MainMenuStyle.Rose);
            PauseButton(menu.backToMenuButton, new Color32(29, 25, 40, 218), MainMenuStyle.Cyan);
            if (menu.continueButton != null)
                MainMenuStyle.HorizontalRule(
                    (RectTransform)menu.continueButton.transform,
                    0,
                    WithAlpha(MainMenuStyle.Cyan, 0.64f),
                    10,
                    end: 0.34f
                );
            if (menu.backToMenuButton != null)
                MainMenuStyle.HorizontalRule(
                    (RectTransform)menu.backToMenuButton.transform,
                    47,
                    MainMenuStyle.DimRule,
                    12,
                    start: 0.38f
                );

            Display(
                menu.countdownText,
                Color.Lerp(MainMenuStyle.Foreground, MainMenuStyle.Cyan, 0.18f)
            );
            AttachPauseOutline(menu.countdownText);
            if (menu.countdownPanel != null)
            {
                var clock = menu.countdownPanel.transform;
                MainMenuStyle.Stroke(clock, 32, 73, 32, 118, MainMenuStyle.DimRule);
                MainMenuStyle.Stroke(clock, 32, 118, 43, 129, MainMenuStyle.DimRule);
                MainMenuStyle.Stroke(clock, 157, 71, 168, 82, WithAlpha(MainMenuStyle.Cyan, 0.76f));
                MainMenuStyle.Stroke(clock, 168, 82, 168, 127, MainMenuStyle.DimRule);
                MenuReveal.Fade(clock, duration: 0.16f);
            }
            return background;
        }

        private static void PauseButton(Button button, Color surface, Color accent)
        {
            if (button == null)
                return;
            MainMenuStyle.StyleButton(button, surface, accent);
            var text = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null)
                text.color = MainMenuStyle.Foreground;
        }

        private static void Display(TMP_Text text, Color color, float spacing = 0f)
        {
            if (text == null)
                return;
            var displayFont = MainMenuStyle.DisplayFont;
            if (displayFont != null)
            {
                text.font = displayFont;
                text.fontStyle = FontStyles.Normal;
            }
            text.color = color;
            text.characterSpacing = spacing;
        }

        private static void AttachPauseOutline(TextMeshProUGUI text)
        {
            if (text == null)
                return;
            var outline = text.GetComponent<PauseTextOutline>();
            if (outline == null)
                outline = text.gameObject.AddComponent<PauseTextOutline>();
            outline.Bind(text);
        }

        // 只强化字形边缘，浅色幕布上也可读。调用方负责释放这份显示材质。
        internal static Material OutlineHint(TextMeshProUGUI text)
        {
            return OutlineHint(text, 0.44f, 0.34f);
        }

        internal static Material OutlineHint(
            TextMeshProUGUI text,
            float outlineWidth,
            float faceDilate
        )
        {
            if (text == null)
                return null;
            var source = text.fontSharedMaterial;
            if (source == null || !source.HasProperty(ShaderUtilities.ID_OutlineWidth))
                return null;

            var material = new Material(source);
            material.SetColor(ShaderUtilities.ID_OutlineColor, MainMenuStyle.Surface);
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, outlineWidth);
            material.SetFloat(ShaderUtilities.ID_FaceDilate, faceDilate);
            var keyword = material.shader.keywordSpace.FindKeyword(ShaderUtilities.Keyword_Outline);
            if (keyword.isValid)
                material.EnableKeyword(keyword);
            text.fontSharedMaterial = material;
            text.UpdateMeshPadding();
            return material;
        }

        private static Color WithAlpha(Color color, float alpha) =>
            new Color(color.r, color.g, color.b, alpha);
    }

    /// <summary>
    /// 暂停标题与倒计时的独立深紫描边：不动字号、位置、颜色和队列；字体或材质被本地化替换后重建，
    /// 且只释放本组件持有的材质副本，不改动全局共享字体材质。
    /// </summary>
    internal sealed class PauseTextOutline : MonoBehaviour
    {
        // 只加薄暗边、不加 FaceDilate，避免把数字笔画撑粗改变字形观感。
        private const float OutlineWidth = 0.2f;
        private const float FaceDilate = 0f;

        private TextMeshProUGUI text;
        private Material ownedMaterial;
        private Material lastSourceMaterial;
        private TMP_FontAsset lastFont;
        private bool attempted;

        internal void Bind(TextMeshProUGUI target)
        {
            text = target;
            RefreshIfNeeded();
        }

        private void OnEnable()
        {
            RefreshIfNeeded();
        }

        private void LateUpdate()
        {
            RefreshIfNeeded();
        }

        private void OnDestroy()
        {
            ReleaseMaterial(ownedMaterial);
            ownedMaterial = null;
        }

        private void RefreshIfNeeded()
        {
            if (text == null)
                return;
            if (ownedMaterial != null && text.fontSharedMaterial == ownedMaterial)
                return;
            if (
                ownedMaterial == null
                && attempted
                && lastFont == text.font
                && lastSourceMaterial == text.fontSharedMaterial
            )
                return;

            lastFont = text.font;
            lastSourceMaterial = text.fontSharedMaterial;
            attempted = true;
            var oldMaterial = ownedMaterial;
            ownedMaterial = GameplayUiStyle.OutlineHint(text, OutlineWidth, FaceDilate);
            // 文本已不再引用旧副本时才销毁，避免 TMP 渲染器短暂指向已销毁材质。
            if (oldMaterial != null && text.fontSharedMaterial != oldMaterial)
                ReleaseMaterial(oldMaterial);
        }

        private static void ReleaseMaterial(Material material)
        {
            if (material == null)
                return;
            if (Application.isPlaying)
                Destroy(material);
            else
                DestroyImmediate(material);
        }
    }
}
