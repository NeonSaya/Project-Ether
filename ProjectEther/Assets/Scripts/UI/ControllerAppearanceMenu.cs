using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using static OsuVR.MainMenuStyle;

namespace OsuVR
{
    /// <summary>手柄外观展台，使用已有网格展示三款外观，由 ControllerAppearance 保存选择。</summary>
    public sealed class ControllerAppearanceMenu : MonoBehaviour
    {
        private const float CanvasWidth = 720f;
        private const float CanvasHeight = 460f;
        private const float CanvasScale = 0.0025f;
        private const float Left = 42f;
        private const float CardWidth = 196f;
        private const float CardHeight = 280f;
        private const float CardGap = 24f;
        private const float DisplayHeight = 162f;
        private const float ModelDiameter = 147f;
        private const float ModelDepth = 79f;
        internal const float CenterViewDistance = MenuPageStyle.ReadingDistance / CanvasScale;

        // 统一大厅与展台的深紫暗衬和卡片底色，减弱原先灰蓝实心盒重量。
        internal static readonly Color CardSurfaceColor = new Color32(28, 22, 42, 152);
        internal static readonly Color CardSelectedSurfaceColor = new Color32(34, 28, 49, 186);
        internal static readonly Color HallShadeColor = new Color32(12, 9, 20, 232);
        internal static readonly Quaternion PreviewAngle = Quaternion.LookRotation(
            new Vector3(0.57f, -0.39f, -0.72f),
            Vector3.up
        );

        private const float FillLightLocalY = -95f;
        private const float FillLightLocalZ = -420f;
        private const float FillLightRange = 2.0f;
        private const float FillLightIntensity = 0.65f;
        private static readonly Color FillLightColor = new Color(0.68f, 0.84f, 1.0f);

        private sealed class Card
        {
            public MainMenuButton button;
            public Image surface;
            public Image indicator;
            public LocalizedText name;
            public LocalizedText state;
            public Transform preview;
            public Vector3 previewPosition;
            public float previewScale;
            public float viewYaw;
            public float hover;
        }

        private readonly Card[] cards = new Card[ControllerAppearance.ModelCount];
        private Canvas canvas;
        private CanvasGroup headerGroup;
        private MainMenuButton back;
        private Action onOpened;
        private Action onClosed;
        private AudioClip clickSound;
        private AudioClip hoverSound;
        private float openedAt;
        private bool revealing;

        private bool IsOpen => canvas != null && canvas.isActiveAndEnabled;

        private void Awake()
        {
            ControllerAppearance.Changed += OnAppearanceChanged;
            LocalizationManager.OnLanguageChanged += RefreshCards;
        }

        private void OnDestroy()
        {
            ControllerAppearance.Changed -= OnAppearanceChanged;
            LocalizationManager.OnLanguageChanged -= RefreshCards;
        }

        public void Initialize(
            Action onOpened,
            Action onClosed,
            AudioClip clickSound,
            AudioClip hoverSound
        )
        {
            this.onOpened = onOpened;
            this.onClosed = onClosed;
            this.clickSound = clickSound;
            this.hoverSound = hoverSound;
        }

        public void Show()
        {
            if (IsOpen)
                return;
            if (canvas == null)
                BuildUI();

            onOpened?.Invoke();
            canvas.gameObject.SetActive(true);
            StageLightingSystem.Instance?.Atrium.ShowControllers(true);
            openedAt = Time.unscaledTime;
            revealing = true;
            foreach (var card in cards)
                card.hover = 0f;

            Animate(0f, 0f);
            RefreshCards();
            RefreshRaycasters();
        }

        public void Close()
        {
            if (!IsOpen)
                return;

            canvas.gameObject.SetActive(false);
            StageLightingSystem.Instance?.Atrium.ShowControllers(false);
            onClosed?.Invoke();
            RefreshRaycasters();
        }

        private void LateUpdate()
        {
            if (IsOpen)
                Animate(Time.unscaledTime - openedAt, Time.unscaledDeltaTime);
        }

        private void BuildUI()
        {
            canvas = UILayoutHelper.CreateCanvas(
                "ControllerAppearanceCanvas",
                CanvasWidth,
                CanvasHeight
            );
            canvas.sortingOrder = 110;
            canvas.worldCamera = Camera.main;
            canvas.transform.SetParent(transform, false);
            canvas.transform.localScale = Vector3.one * CanvasScale;
            canvas.transform.localPosition = MenuPageStyle.HomePosition;
            var root = (RectTransform)canvas.transform;
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one * 0.5f;

            // 空白区域也挡住后层的射线，画面继续透出主菜单场景。
            SongSelectionStyle.Fill(root, Color.clear, true);
            MenuLightShade.Place(root, 33f);
            ApplyHallShade(root);
            EnsurePreviewFillLight(root);
            var header = MenuPageStyle.Rect(root, "Header", 0, 0, CanvasWidth, 115);
            headerGroup = header.gameObject.AddComponent<CanvasGroup>();
            headerGroup.blocksRaycasts = false;
            var title = Label(header, "Title", "ui_controller_appearance", Left, 28, 620, 52, 31);
            title.fontStyle = FontStyles.Bold;
            Label(header, "Hint", "ui_controller_appearance_hint", Left, 80, 632, 28, 15, Muted);
            Stroke(header, Left, 116, 414, 116, Rule);
            Stroke(header, 420, 116, 430, 110, Rule);
            MenuReveal.Trace(Stroke(header, 438, 110, CanvasWidth - Left, 110, Rule));

            for (int i = 0; i < cards.Length; i++)
                cards[i] = CreateCard(root, i);

            BuildFooter(root);
            canvas.gameObject.SetActive(false);
        }

        private Card CreateCard(RectTransform root, int index)
        {
            char id = (char)('A' + index);
            float x = Left + index * (CardWidth + CardGap);
            var rect = MenuPageStyle.Rect(
                root,
                $"ControllerCard_{id}",
                x,
                132,
                CardWidth,
                CardHeight
            );
            var visuals = ButtonVisuals(rect);
            var surface = SongSelectionStyle.Fill(
                MenuPageStyle.Rect(visuals, "Surface", 0, 0, CardWidth, DisplayHeight),
                CardSurfaceColor
            );
            var accent = Stroke(visuals, 0, 0, 63, 0, Color.white);
            Stroke(visuals, 69, 0, 112, 0, Rule);
            Stroke(visuals, 0, 0, 0, 16, Rule);
            Stroke(visuals, CardWidth - 16, 0, CardWidth, 0, Rule);
            Stroke(visuals, CardWidth, 0, CardWidth, 16, Rule);
            Stroke(visuals, 0, DisplayHeight, CardWidth - 29, DisplayHeight, Rule);
            Stroke(visuals, CardWidth - 29, DisplayHeight, CardWidth - 21, DisplayHeight - 6, Rule);
            Stroke(visuals, CardWidth - 17, DisplayHeight - 6, CardWidth, DisplayHeight - 6, Rose);

            var modelName = MenuPageStyle.Label(
                visuals,
                "ModelName",
                "",
                null,
                8,
                170,
                CardWidth - 22,
                36,
                20,
                Foreground
            );
            modelName.fontStyle = FontStyles.Bold;
            modelName.enableAutoSizing = true;
            modelName.fontSizeMin = 13;
            modelName.fontSizeMax = 20;
            var description = Label(
                visuals,
                "Description",
                $"ui_controller_description_{char.ToLowerInvariant(id)}",
                8,
                211,
                CardWidth - 16,
                39,
                13,
                Muted
            );
            description.textWrappingMode = TextWrappingModes.Normal;
            var state = MenuPageStyle.Label(
                visuals,
                "SelectionState",
                "",
                null,
                33,
                250,
                CardWidth - 41,
                28,
                13,
                Muted
            );
            var indicator = SongSelectionStyle.Fill(
                MenuPageStyle.Rect(visuals, "SelectionIndicator", 8, 264, 17, LineThickness),
                Color.clear
            );

            var button = Bind(
                rect,
                visuals,
                modelName.rectTransform,
                accent,
                index == 1 ? Rose : Cyan,
                MenuCue.Select,
                () => ControllerAppearance.SetSelectedIndex(index)
            );
            var card = new Card
            {
                button = button,
                surface = surface,
                indicator = indicator,
                name = modelName.gameObject.AddComponent<LocalizedText>(),
                state = state.gameObject.AddComponent<LocalizedText>(),
            };
            BuildPreview(rect, x, id, card);
            return card;
        }

        // 仅调整本页刚放置的羽化暗衬，避免远处地平线灯轨穿透文字。
        internal static void ApplyHallShade(RectTransform root)
        {
            var shadeTransform = root.Find("MenuLightShade");
            if (
                shadeTransform != null
                && shadeTransform.TryGetComponent<MenuLightShade>(out var shade)
            )
            {
                shade.color = HallShadeColor;
            }
        }

        // 在默认层补一盏冷色低位柔光，提亮深蓝机身暗部并中和场景主光的偏暖色调；
        // 光源随画布显隐，作用范围停在地板上方，不照向舞台层。
        internal static Light EnsurePreviewFillLight(RectTransform root)
        {
            var existing = root.Find("ControllerPreviewLight");
            if (existing != null && existing.TryGetComponent<Light>(out var existingLight))
                return existingLight;

            var go = new GameObject("ControllerPreviewLight");
            go.layer = root.gameObject.layer;
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(0f, FillLightLocalY, FillLightLocalZ);

            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = FillLightColor;
            light.intensity = FillLightIntensity;
            light.range = FillLightRange;
            light.shadows = LightShadows.None;
            light.bounceIntensity = 0f;
            light.renderMode = LightRenderMode.ForcePixel;
            light.cullingMask = 1 << root.gameObject.layer;
            return light;
        }

        // 按模型局部网格边界归中与定尺，不依赖层级是否激活或父级缩放动画。
        internal static bool TryCreateModelPreview(
            Transform parent,
            char id,
            float diameter,
            out GameObject model,
            out float scale
        )
        {
            model = null;
            scale = 0f;
            var prefab = Resources.Load<GameObject>($"ControllerAppearance/Models/{id}");
            if (prefab == null)
            {
                Debug.LogWarning($"[ControllerAppearanceMenu] 缺少手柄模型：{id}");
                return false;
            }

            var instance = Instantiate(prefab, parent, false);
            instance.name = $"Model_{id}";
            foreach (var child in instance.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = parent.gameObject.layer;

            var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length == 0)
            {
                Destroy(instance);
                Debug.LogWarning($"[ControllerAppearanceMenu] 手柄模型缺少网格：{id}");
                return false;
            }

            bool hasBounds = false;
            var bounds = default(Bounds);
            foreach (var renderer in renderers)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (
                    !renderer.TryGetComponent<MeshFilter>(out var filter)
                    || filter.sharedMesh == null
                )
                    continue;

                var toInstance = Matrix4x4.identity;
                for (
                    var node = filter.transform;
                    node != null && node != instance.transform;
                    node = node.parent
                )
                {
                    toInstance =
                        Matrix4x4.TRS(node.localPosition, node.localRotation, node.localScale)
                        * toInstance;
                }

                var meshBounds = filter.sharedMesh.bounds;
                var min = meshBounds.min;
                var max = meshBounds.max;
                for (int corner = 0; corner < 8; corner++)
                {
                    var localCorner = new Vector3(
                        (corner & 1) == 0 ? min.x : max.x,
                        (corner & 2) == 0 ? min.y : max.y,
                        (corner & 4) == 0 ? min.z : max.z
                    );
                    var instancePoint = toInstance.MultiplyPoint3x4(localCorner);
                    if (!hasBounds)
                    {
                        bounds = new Bounds(instancePoint, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        bounds.Encapsulate(instancePoint);
                    }
                }
            }

            if (!hasBounds || bounds.size.sqrMagnitude <= 0f)
            {
                Destroy(instance);
                Debug.LogWarning($"[ControllerAppearanceMenu] 手柄模型网格边界无效：{id}");
                return false;
            }

            instance.transform.localPosition -= bounds.center;
            model = instance;
            scale = diameter / bounds.size.magnitude;
            return true;
        }

        // 补偿侧边展品相对阅读视点的透视偏移与偏航，保持首页和展台朝向一致。
        internal static void ComputePreviewPose(
            float cardX,
            float cardWidth,
            float canvasWidth,
            float modelDepth,
            out float centerShift,
            out float viewYaw
        )
        {
            float centerOffset = cardX + cardWidth * 0.5f - canvasWidth * 0.5f;
            centerShift = -centerOffset * (modelDepth / CenterViewDistance);
            viewYaw = Mathf.Atan2(centerOffset, CenterViewDistance) * Mathf.Rad2Deg;
        }

        private static void BuildPreview(RectTransform parent, float x, char id, Card card)
        {
            var pivot = new GameObject("Preview").transform;
            pivot.gameObject.layer = parent.gameObject.layer;
            pivot.SetParent(parent, false);
            if (!TryCreateModelPreview(pivot, id, ModelDiameter, out _, out float scale))
            {
                Destroy(pivot.gameObject);
                return;
            }

            card.preview = pivot;
            card.previewScale = scale;

            // 模型位于 UI 前方。补偿侧边展品的透视偏移，并让三款保持接近的展示角度。
            ComputePreviewPose(
                x,
                CardWidth,
                CanvasWidth,
                ModelDepth,
                out float centerShift,
                out float viewYaw
            );
            card.viewYaw = viewYaw;
            card.previewPosition = new Vector3(
                CardWidth * 0.5f + centerShift,
                -DisplayHeight * 0.49f,
                -ModelDepth
            );
        }

        private void BuildFooter(RectTransform root)
        {
            const float width = 129f;
            const float height = 41f;
            var rect = MenuPageStyle.Rect(root, "Back", Left, 414, width, height);
            var visuals = ButtonVisuals(rect);
            var label = Label(visuals, "Text", "ui_back", 23, 0, width - 27, 37, 17);
            Stroke(visuals, 12, 13, 6, 19, Rule);
            Stroke(visuals, 6, 19, 12, 25, Rule);
            var accent = Stroke(visuals, 1, 37, 25, 37, Color.white);
            Stroke(visuals, 29, 37, width - 10, 37, Rule);
            Stroke(visuals, width - 10, 37, width - 4, 31, Rule);
            back = Bind(rect, visuals, label.rectTransform, accent, Cyan, MenuCue.Back, Close);
            MenuPageStyle.Label(
                root,
                "AutoSaveHint",
                LocalizationManager.GetText("ui_controller_auto_save"),
                "ui_controller_auto_save",
                278,
                416,
                CanvasWidth - Left - 278,
                38,
                14,
                Muted,
                TextAlignmentOptions.MidlineRight
            );
        }

        private MainMenuButton Bind(
            RectTransform rect,
            RectTransform visuals,
            RectTransform focus,
            Image accent,
            Color color,
            MenuCue cue,
            Action activate
        )
        {
            SongSelectionStyle.Fill(rect, Color.clear, true);
            var button = rect.gameObject.AddComponent<MainMenuButton>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.ConfigureFeedback(
                visuals,
                focus,
                accent,
                color,
                () => IsOpen,
                () => MenuSounds.Play(MenuCue.Focus, rect.name, hoverSound)
            );
            button.onClick.AddListener(() =>
            {
                if (!IsOpen)
                    return;
                button.PlayConfirmation();
                MenuSounds.Play(cue, rect.name, clickSound);
                activate();
            });
            return button;
        }

        private static TextMeshProUGUI Label(
            RectTransform root,
            string name,
            string key,
            float x,
            float y,
            float width,
            float height,
            float size,
            Color? color = null
        ) =>
            MenuPageStyle.Label(
                root,
                name,
                LocalizationManager.GetText(key),
                key,
                x,
                y,
                width,
                height,
                size,
                color ?? Foreground
            );

        private void Animate(float elapsed, float delta)
        {
            if (revealing)
            {
                float title = Mathf.SmoothStep(0f, 1f, elapsed / 0.24f);
                headerGroup.alpha = Mathf.Lerp(0.58f, 1f, title);
                ((RectTransform)headerGroup.transform).anchoredPosition =
                    Vector2.down * (7f * (1f - title));
                back.SetEntrance(Mathf.SmoothStep(0f, 1f, (elapsed - 0.1f) / 0.23f));
            }

            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                float progress = Mathf.SmoothStep(0f, 1f, (elapsed - i * 0.055f) / 0.25f);
                if (revealing)
                    card.button.SetEntrance(progress);
                if (card.preview == null)
                    continue;

                card.hover = Mathf.MoveTowards(
                    card.hover,
                    card.button.IsHovered ? 1f : 0f,
                    delta / 0.23f
                );
                float hover = Mathf.SmoothStep(0f, 1f, card.hover);
                float wave = Mathf.Sin(elapsed * 0.85f + i * 1.7f);
                float lift = 1.4f * wave + 5f * hover - 7f * (1f - progress);
                card.preview.localPosition = card.previewPosition + Vector3.up * lift;
                card.preview.localRotation =
                    Quaternion.Euler(0f, card.viewYaw + 5f * wave + 11f * hover, 0f) * PreviewAngle;
                if (revealing)
                    card.preview.localScale =
                        Vector3.one * (card.previewScale * Mathf.Lerp(0.90f, 1f, progress));
            }
            revealing = elapsed < 0.36f;
        }

        private void OnAppearanceChanged(int index) => RefreshCards();

        private void RefreshCards()
        {
            if (canvas == null)
                return;

            int selected = ControllerAppearance.SelectedIndex;
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                bool active = i == selected;
                card.surface.color = active ? CardSelectedSurfaceColor : CardSurfaceColor;
                card.indicator.color = active ? Cyan : Color.clear;
                card.name.SetTextDirectly(
                    $"{(char)('A' + i)} · {ControllerAppearance.GetModelName(i)}"
                );
                card.state.SetTextDirectly(
                    LocalizationManager.GetText(
                        active ? "ui_controller_selected" : "ui_controller_select"
                    )
                );
                card.state.GetComponent<TextMeshProUGUI>().color = active ? Cyan : Muted;
            }
        }

        private static void RefreshRaycasters()
        {
            Canvas.ForceUpdateCanvases();
            RayController.NotifyUICanvasChanged();
        }
    }
}
