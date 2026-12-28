using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>设置、结算与制作人员页共用的扁平控件；只负责呈现，不订阅业务回调。</summary>
    internal static class MenuPageStyle
    {
        private static TMP_FontAsset font;

        internal static TMP_FontAsset Font
        {
            get
            {
                if (font == null)
                    font = Resources.Load<TMP_FontAsset>(
                        "Fonts & Materials/SourceHanSansSC-Regular SDF"
                    );
                return font != null ? font : TMP_Settings.defaultFontAsset;
            }
        }

        internal static RectTransform Rect(
            Transform parent,
            string name,
            float x,
            float y,
            float width,
            float height
        ) => SongSelectionStyle.Rect(parent, name, x, y, width, height);

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        internal static void Backdrop(RectTransform parent)
        {
            var rect = Rect(parent, "MenuBackdrop", 0, 0, 1, 1);
            Stretch(rect);
            rect.SetAsFirstSibling();
            var surface = MainMenuStyle.Surface;
            surface.a = 0.91f;
            SongSelectionStyle.Fill(rect, surface);
        }

        internal static TextMeshProUGUI Label(
            Transform parent,
            string name,
            string text,
            string key,
            float x,
            float y,
            float width,
            float height,
            float size = 14,
            Color? color = null,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft
        )
        {
            var label = SongSelectionStyle.Label(parent, name, Font, size, alignment);
            SongSelectionStyle.Place(label.rectTransform, x, y, width, height);
            label.text = text;
            label.color = color ?? MainMenuStyle.Foreground;
            if (!string.IsNullOrEmpty(key))
                label.gameObject.AddComponent<LocalizedText>().localizationKey = key;
            return label;
        }

        // 大厅页面共用阅读距离。保留各自的场景锚点，避免覆盖父级的布局和朝向。
        internal const float ReadingDistance = 1.45f;
        internal const float HallHeight = 2.41f;

        // 大厅根在原点后方 25 厘米，设置和鸣谢的根另带 2.5 米高度。
        internal static readonly Vector3 HomePosition = new(
            0f,
            HallHeight,
            ReadingDistance + 0.25f
        );
        internal static readonly Vector3 ReadingPosition = HomePosition - Vector3.up * 2.5f;

        internal static Button Button(
            Transform parent,
            string name,
            string text,
            string key,
            UnityAction onClick,
            float width = 240,
            float height = 50
        )
        {
            var button = SongSelectionStyle.Button(
                parent,
                name,
                text,
                Font,
                onClick,
                0,
                0,
                width,
                height,
                17,
                MenuCue.None
            );
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            Stretch(label.rectTransform);
            label.fontStyle = FontStyles.Bold;
            label.gameObject.AddComponent<LocalizedText>().localizationKey = key;
            return button;
        }

        internal static void ButtonStyle(
            Button button,
            Color color,
            float size = 15,
            Color? accent = null
        )
        {
            if (accent.HasValue)
                MainMenuStyle.StyleButton(button, color, accent);
            else
                SongSelectionStyle.ConfigureButton(button, color);
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            foreach (var label in button.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                label.font = Font;
                SongSelectionStyle.ConfigureText(label, size, TextAlignmentOptions.Center);
                if (accent.HasValue)
                    label.color = MainMenuStyle.Foreground;
                label.fontStyle = FontStyles.Bold;
                Stretch(label.rectTransform);
            }
        }

        internal static ScrollRect Scroll(
            Transform parent,
            string name,
            float x,
            float y,
            float width,
            float height,
            out RectTransform content
        )
        {
            var rect = Rect(parent, name, x, y, width, height);
            var scroll = rect.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.elasticity = 0.1f;
            scroll.scrollSensitivity = 50;
            var viewport = Rect(rect, "Viewport", 0, 0, width, height);
            Stretch(viewport);
            // 模板遮罩仍用不透明几何写入，只隐藏自身颜色。
            SongSelectionStyle.Fill(viewport, Color.white, true);
            viewport.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            content = Rect(viewport, "ScrollContent", 0, 0, width, 0);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = Vector2.zero;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;
            SongSelectionStyle.AddScrollbar(scroll, "Scrollbar");
            return scroll;
        }

        internal static void Divider(Transform parent)
        {
            var row = Rect(parent, "Divider", 0, 0, 100, 12);
            var layout = row.gameObject.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = 12;
            MainMenuStyle.HorizontalRule(row, 5, MainMenuStyle.DimRule, end: 0.84f);
        }

        private static void Width(Transform child, float width, float flexible = 0)
        {
            var layout =
                child.GetComponent<LayoutElement>()
                ?? child.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = width;
            layout.preferredWidth = width;
            layout.flexibleWidth = flexible;
        }

        private static void Row(RectTransform row, float height, float labelWidth = 190)
        {
            row.sizeDelta = new Vector2(0, height);
            var group = row.GetComponent<HorizontalLayoutGroup>();
            group.childAlignment = TextAnchor.MiddleLeft;
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = false;
            var label = row.Find("Label");
            if (label != null)
                Width(label, labelWidth);
            foreach (var text in row.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                text.font = Font;
                SongSelectionStyle.ConfigureText(text, 16);
                text.color = MainMenuStyle.Foreground;
            }
        }

        internal static void Slider(Slider slider, bool standalone = false)
        {
            const float handleWidth = 12f;
            var offsetSlider = slider as AudioOffsetSlider;
            // 非独立且非音频偏移的正负跨零滑条统一从零点向两侧填充，保持反射调用的双参数签名。
            bool centered =
                !standalone && offsetSlider == null && slider.minValue < 0f && slider.maxValue > 0f;
            if (!standalone)
            {
                var row = (RectTransform)slider.transform.parent;
                Row(row, 38);
                Width(slider.transform, 120, 1);
                var value = row.Find("ValueText");
                if (value != null)
                {
                    Width(value, 65);
                    value.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.MidlineRight;
                }
            }
            // 保留整条滑杆的热区，包含代码生成且原本没有根 Image 的音频偏移滑杆。
            var rootImage = slider.GetComponent<Image>() ?? slider.gameObject.AddComponent<Image>();
            rootImage.color = Color.clear;
            rootImage.raycastTarget = true;
            if (offsetSlider != null)
                rootImage.canvasRenderer.cullTransparentMesh = false;
            var background = (RectTransform)slider.transform.Find("Background");
            var fillArea = (RectTransform)slider.transform.Find("Fill Area");
            foreach (var track in new[] { background, fillArea })
            {
                track.anchorMin = new Vector2(0, 0.5f);
                track.anchorMax = new Vector2(1, 0.5f);
                track.anchoredPosition = Vector2.zero;
                track.sizeDelta = new Vector2(0, 8);
            }
            var backgroundImage = background.GetComponent<Image>();
            backgroundImage.color = Color.clear;
            backgroundImage.raycastTarget = false;
            foreach (var tick in background.GetComponentsInChildren<Image>())
                if (tick != backgroundImage)
                {
                    tick.color = MainMenuStyle.DimRule;
                    tick.raycastTarget = false;
                    tick.rectTransform.sizeDelta = new Vector2(1, 6);
                }
            var fill = slider.fillRect.GetComponent<Image>();
            fill.color = Color.clear;
            fill.raycastTarget = false;
            if (offsetSlider != null || centered)
            {
                // 细轨与柄的行程同宽，避免满值时填充越过柄中心。
                background.sizeDelta = new Vector2(-handleWidth, 8);
                var rail = SliderRail(background, MainMenuStyle.DimRule);
                rail.sizeDelta = new Vector2(0, 2);
                rail.SetAsFirstSibling();
                var range =
                    offsetSlider != null
                        ? SliderRail(background, MainMenuStyle.Cyan)
                        : Rect(background, "OffsetRange", 0, 0, 0, 0);
                range.name = "OffsetRange";
                var zero = Rect(background, "ZeroTick", 0, 0, 2, 30);
                zero.pivot = Vector2.one * 0.5f;
                zero.anchoredPosition = Vector2.zero;
                SongSelectionStyle.Fill(zero, MainMenuStyle.Rule);
                if (offsetSlider != null)
                {
                    offsetSlider.SetCenteredTrack(range.GetComponent<Image>(), zero);
                }
                else
                {
                    float zeroPosition = Mathf.InverseLerp(slider.minValue, slider.maxValue, 0f);
                    zero.anchorMin = zero.anchorMax = new Vector2(zeroPosition, 0.5f);
                    range.pivot = Vector2.one * 0.5f;
                    range.anchoredPosition = Vector2.zero;
                    range.sizeDelta = new Vector2(0, -4);
                    var centeredFill = range.gameObject.AddComponent<CenteredSliderFill>();
                    centeredFill.Zero = zeroPosition;
                    centeredFill.type = Image.Type.Filled;
                    centeredFill.raycastTarget = false;
                    slider.fillRect = range;
                }
            }
            else
            {
                // 常规滑条仍由 Slider 的原有矩形决定进度。
                SliderRail(background, MainMenuStyle.Control).SetAsFirstSibling();
                SliderRail(slider.fillRect, MainMenuStyle.Cyan);
            }
            var handleArea = (RectTransform)slider.handleRect.parent;
            // Slider.UpdateVisuals 会把柄的纵向锚点重设为全拉伸，因此由父区域限定高度。
            handleArea.anchorMin = new Vector2(0, 0.5f);
            handleArea.anchorMax = new Vector2(1, 0.5f);
            handleArea.anchoredPosition = Vector2.zero;
            handleArea.sizeDelta = new Vector2(-handleWidth, 24);
            slider.handleRect.sizeDelta = new Vector2(handleWidth, 0);
            var handle = slider.handleRect.GetComponent<Image>();
            handle.color = MainMenuStyle.Foreground;
            slider.targetGraphic = handle;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = slider.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = MainMenuStyle.Cyan;
            colors.pressedColor = MainMenuStyle.Cyan;
            colors.selectedColor = Color.white;
            slider.colors = colors;
        }

        private static RectTransform SliderRail(RectTransform parent, Color color)
        {
            var line = Rect(parent, "TrackLine", 0, 0, 0, 4);
            line.anchorMin = new Vector2(0, 0.5f);
            line.anchorMax = new Vector2(1, 0.5f);
            line.pivot = new Vector2(0.5f, 0.5f);
            line.anchoredPosition = Vector2.zero;
            SongSelectionStyle.Fill(line, color);
            return line;
        }

        internal static void Toggle(Toggle toggle)
        {
            Row((RectTransform)toggle.transform.parent, 32);
            Width(toggle.transform.parent.Find("Label"), 165, 1);
            Width(toggle.transform, 36);
            var animation = toggle.GetComponent<ToggleCheckboxAnimation>();
            if (animation != null)
            {
                animation.offBgColor = MainMenuStyle.Control;
                animation.onBgColor = MainMenuStyle.SelectedSurface;
                animation.fillColor = MainMenuStyle.Cyan;
                var oldFill =
                    toggle.graphic
                    ?? toggle.transform.Find("Background/Fill").GetComponent<Image>();
                oldFill.name = "LegacyFill";
                var markRect = Rect(oldFill.transform.parent, "Fill", 0, 0, 20, 20);
                markRect.anchorMin = markRect.anchorMax = markRect.pivot = Vector2.one * 0.5f;
                markRect.anchoredPosition = Vector2.zero;
                var mark = markRect.gameObject.AddComponent<MenuCheckmarkGraphic>();
                mark.raycastTarget = false;
                oldFill.gameObject.SetActive(false);
                animation.SetFillGraphic(mark);
            }
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        internal static void Dropdown(TMP_Dropdown dropdown)
        {
            Row((RectTransform)dropdown.transform.parent, 38);
            Width(dropdown.transform, 150, 1);
            dropdown.GetComponent<Image>().color = MainMenuStyle.Control;
            dropdown.navigation = new Navigation { mode = Navigation.Mode.None };
            dropdown.captionText.color = MainMenuStyle.Foreground;
            var arrow = dropdown.transform.Find("Arrow");
            arrow.GetComponent<Image>().enabled = false;
            var mark = Rect(arrow, "Chevron", 0, 0, 10, 6);
            Stretch(mark);
            var chevron = mark.gameObject.AddComponent<MenuDropdownArrowGraphic>();
            chevron.color = MainMenuStyle.Muted;
            chevron.raycastTarget = false;
            var template = dropdown.template;
            template.sizeDelta = new Vector2(template.sizeDelta.x, 152);
            template.GetComponent<Image>().color = MainMenuStyle.Surface;
            var viewport = template.Find("Viewport");
            viewport.GetComponent<Image>().color = Color.white;
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            var item = dropdown.itemText.GetComponentInParent<Toggle>(true);
            var itemRect = (RectTransform)item.transform;
            itemRect.sizeDelta = new Vector2(itemRect.sizeDelta.x, 36);
            item.GetComponent<LayoutElement>().preferredHeight = 36;
            var colors = item.colors;
            colors.normalColor = MainMenuStyle.Surface;
            colors.highlightedColor = MainMenuStyle.Control;
            colors.pressedColor = MainMenuStyle.SelectedSurface;
            colors.selectedColor = MainMenuStyle.SelectedSurface;
            item.colors = colors;
            item.GetComponent<Image>().color = Color.white;
            var oldCheck = item.graphic;
            var checkRect = Rect(oldCheck.transform, "Checkmark", 0, 0, 16, 16);
            Stretch(checkRect);
            var check = checkRect.gameObject.AddComponent<MenuCheckmarkGraphic>();
            check.raycastTarget = false;
            check.color = MainMenuStyle.Cyan;
            oldCheck.enabled = false;
            item.graphic = check;
            dropdown.itemText.font = Font;
            if (dropdown.itemText is TextMeshProUGUI itemText)
            {
                SongSelectionStyle.ConfigureText(itemText, 14);
                itemText.color = MainMenuStyle.Foreground;
            }
        }

        internal static void PairDropdowns(TMP_Dropdown left, TMP_Dropdown right)
        {
            var first = (RectTransform)left.transform.parent;
            var second = (RectTransform)right.transform.parent;
            var row = Rect(first.parent, "QualityFields", 0, 0, 100, 66);
            row.SetSiblingIndex(first.GetSiblingIndex());
            var group = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            group.spacing = 20;
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = group.childForceExpandHeight = true;
            foreach (var field in new[] { first, second })
            {
                field.SetParent(row, false);
                field.GetComponent<HorizontalLayoutGroup>().enabled = false;
                Width(field, 0, 1);
                var label = (RectTransform)field.Find("Label");
                var control = (RectTransform)field.GetComponentInChildren<TMP_Dropdown>().transform;
                foreach (var child in new[] { label, control })
                {
                    child.anchorMin = new Vector2(0, 1);
                    child.anchorMax = new Vector2(1, 1);
                    child.pivot = new Vector2(0.5f, 1);
                    child.sizeDelta = new Vector2(0, 30);
                }
                label.anchoredPosition = Vector2.zero;
                control.anchoredPosition = new Vector2(0, -32);
            }
        }
    }

    /// <summary>使用 Slider 自身驱动的进度值，从零点绘制到当前值。</summary>
    internal sealed class CenteredSliderFill : Image
    {
        internal float Zero { get; set; }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            float current = fillAmount;
            if (current == Zero)
                return;

            var rect = rectTransform.rect;
            float x0 = Mathf.Lerp(rect.xMin, rect.xMax, Mathf.Min(Zero, current));
            float x1 = Mathf.Lerp(rect.xMin, rect.xMax, Mathf.Max(Zero, current));
            Color32 tint = current < Zero ? MainMenuStyle.Rose : MainMenuStyle.Cyan;
            vertices.AddVert(new Vector3(x0, rect.yMin), tint, Vector2.zero);
            vertices.AddVert(new Vector3(x0, rect.yMax), tint, Vector2.zero);
            vertices.AddVert(new Vector3(x1, rect.yMax), tint, Vector2.zero);
            vertices.AddVert(new Vector3(x1, rect.yMin), tint, Vector2.zero);
            vertices.AddTriangle(0, 1, 2);
            vertices.AddTriangle(2, 3, 0);
        }
    }
}
