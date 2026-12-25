using System;
using TMPro;
using UnityEngine;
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
        private const float CenterViewDistance = MenuPageStyle.ReadingDistance / CanvasScale;

        private static readonly Color Panel = new Color32(18, 28, 42, 234);
        private static readonly Color SelectedPanel = new Color32(20, 35, 47, 244);
        private static readonly Quaternion PreviewAngle = Quaternion.LookRotation(
            new Vector3(0.57f, -0.39f, -0.72f),
            Vector3.up
        );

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
                Panel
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

        private static void BuildPreview(RectTransform parent, float x, char id, Card card)
        {
            var prefab = Resources.Load<GameObject>($"ControllerAppearance/Models/{id}");
            if (prefab == null)
            {
                Debug.LogWarning($"[ControllerAppearanceMenu] 缺少手柄模型：{id}");
                return;
            }

            var pivot = new GameObject("Preview").transform;
            pivot.SetParent(parent, false);
            var model = Instantiate(prefab, pivot, false);
            var renderers = model.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0)
            {
                Debug.LogWarning($"[ControllerAppearanceMenu] 手柄模型缺少网格：{id}");
                return;
            }

            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            model.transform.localPosition -= pivot.InverseTransformPoint(bounds.center);
            card.preview = pivot;
            card.previewScale = ModelDiameter * pivot.lossyScale.x / bounds.size.magnitude;

            // 模型位于 UI 前方。补偿侧边展品的透视偏移，并让三款保持接近的展示角度。
            float centerOffset = x + CardWidth * 0.5f - CanvasWidth * 0.5f;
            float centerShift = -centerOffset * (ModelDepth / CenterViewDistance);
            card.viewYaw = Mathf.Atan2(centerOffset, CenterViewDistance) * Mathf.Rad2Deg;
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
                card.surface.color = active ? SelectedPanel : Panel;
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
