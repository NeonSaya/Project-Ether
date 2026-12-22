using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;

namespace OsuVR
{
    /// <summary>
    /// 前奏和尾奏共用的跳过入口：右下侧低干扰提示，悬停恢复清晰，绝不自动跳过。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas), typeof(HUDFollower), typeof(GraphicRaycaster))]
    public sealed class IntroSkipOverlay : MonoBehaviour
    {
        private const float IdleAlpha = 0.28f;
        private const float IdleForegroundAlpha = 0.9f;

        [SerializeField]
        private RhythmGameManager gameManager;

        [SerializeField]
        private TMP_FontAsset font;

        private Canvas overlayCanvas;
        private CanvasGroup group;
        private FeatheredShadowGraphic backing;
        private Image buttonFace;
        private Material labelOutline;
        private Material iconOutline;
        private RectTransform content;
        private RectTransform progress;
        private Button skipButton;
        private TextMeshProUGUI label;
        private Beatmap displayedBeatmap;
        private double lastMusicTimeMs;
        private double displayStartTimeMs;
        private float shownAt;
        private float alpha;
        private int hoverCount;
        private bool wasAvailable;
        private bool desktopMode;
        private bool showingOutro;
        private string SoundKey => showingOutro ? "Game/SkipOutro" : "Game/SkipIntro";

        private void Awake()
        {
            overlayCanvas = GetComponent<Canvas>();
            overlayCanvas.worldCamera = Camera.main;
            CreateContent();
            HideImmediately();
        }

        private void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += UpdateLabels;
            UpdateLabels();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= UpdateLabels;
            HideImmediately();
        }

        private void OnDestroy()
        {
            if (labelOutline != null)
                Destroy(labelOutline);
            if (iconOutline != null)
                Destroy(iconOutline);
        }

        private void Update()
        {
            bool desktop = !XRSettings.isDeviceActive;
            // 跳过后保留尾奏文案直至淡出，不能短暂闪回“跳过前奏”。
            bool outro = gameManager != null && (gameManager.IsInOutro || gameManager.isGameEnded);
            if (desktopMode != desktop || showingOutro != outro)
            {
                desktopMode = desktop;
                showingOutro = outro;
                wasAvailable = false;
                UpdateLabels();
            }
            if (overlayCanvas.worldCamera == null)
                overlayCanvas.worldCamera = Camera.main;

            double targetTimeMs = 0;
            bool available =
                gameManager != null
                && (
                    showingOutro
                        ? gameManager.TryGetOutroSkipTarget(out targetTimeMs)
                        : gameManager.TryGetIntroSkipTarget(out targetTimeMs)
                );
            double nowMs = gameManager != null ? gameManager.GetCurrentMusicTimeMs() : 0;
            var beatmap = gameManager != null ? gameManager.GetCurrentBeatmap() : null;
            if (
                available
                && (!wasAvailable || beatmap != displayedBeatmap || nowMs < lastMusicTimeMs - 1)
            )
            {
                displayedBeatmap = beatmap;
                displayStartTimeMs = showingOutro ? gameManager.OutroStartTimeMs : nowMs;
                shownAt = Time.unscaledTime;
                hoverCount = 0;
            }
            wasAvailable = available;
            lastMusicTimeMs = nowMs;

            // 仅刚出现的半秒防误触；闲置时仍留淡提示，避免不可见的点击区域。
            bool armed = available && Time.unscaledTime - shownAt >= 0.5f;
            float targetAlpha = available
                ? (hoverCount > 0 || Time.unscaledTime - shownAt < 1.5f ? 1f : IdleAlpha)
                : 0f;
            alpha = Mathf.MoveTowards(alpha, targetAlpha, Time.unscaledDeltaTime / 0.25f);
            ApplyOpacity();
            group.interactable = armed;
            group.blocksRaycasts = armed && alpha >= 0.1f;
            skipButton.interactable = armed;
            overlayCanvas.enabled = alpha > 0f;
            if (!available)
                hoverCount = 0;

            // 悬停只改亮度和颜色，命中区域不移动，边缘射线不会因动画反复进出。
            float remaining =
                available && targetTimeMs > displayStartTimeMs
                    ? Mathf.Clamp01(
                        (float)((targetTimeMs - nowMs) / (targetTimeMs - displayStartTimeMs))
                    )
                    : 0f;
            progress.sizeDelta = new Vector2(344f * remaining, 3f);

            if (
                armed
                && desktopMode
                && Mouse.current != null
                && Mouse.current.leftButton.wasPressedThisFrame
            )
                RequestSkip();
        }

        private void ApplyOpacity()
        {
            // 底面在闲置时淡出，字和细线保留足够亮度；两者沿用同一段淡入淡出时序。
            float backingAlpha = Mathf.InverseLerp(IdleAlpha, 1f, alpha);
            group.alpha =
                alpha <= IdleAlpha
                    ? IdleForegroundAlpha * (alpha / IdleAlpha)
                    : Mathf.Lerp(IdleForegroundAlpha, 1f, backingAlpha);
            buttonFace.color = new Color(1f, 1f, 1f, backingAlpha);
            backing.canvasRenderer.SetAlpha(backingAlpha);
        }

        private void RequestSkip()
        {
            if (!group.interactable || gameManager == null)
                return;
            if (!(showingOutro ? gameManager.TrySkipOutro() : gameManager.TrySkipIntro()))
                return;
            MenuSounds.Play(MenuCue.Confirm, SoundKey);
            group.interactable = false;
            group.blocksRaycasts = false;
            skipButton.interactable = false;
            hoverCount = 0;
        }

        private void HideImmediately()
        {
            wasAvailable = false;
            hoverCount = 0;
            alpha = 0f;
            if (overlayCanvas != null)
                overlayCanvas.enabled = false;
            if (group != null)
            {
                ApplyOpacity();
                group.interactable = false;
                group.blocksRaycasts = false;
            }
        }

        private void UpdateLabels()
        {
            if (label == null)
                return;
            label.text = LocalizationManager.GetText(
                showingOutro ? "ui_skip_outro" : "ui_skip_intro"
            );
        }

        private void CreateContent()
        {
            var root = new GameObject(
                "IntroSkipContent",
                typeof(RectTransform),
                typeof(CanvasGroup)
            );
            content = root.GetComponent<RectTransform>();
            content.SetParent(transform, false);
            content.anchorMin = content.anchorMax = content.pivot = Vector2.one * 0.5f;
            content.sizeDelta = new Vector2(400f, 150f);
            content.anchoredPosition = new Vector2(640f, 0f);
            group = root.GetComponent<CanvasGroup>();

            var shadowObject = new GameObject(
                "SoftBacking",
                typeof(RectTransform),
                typeof(FeatheredShadowGraphic)
            );
            shadowObject.transform.SetParent(content, false);
            shadowObject.GetComponent<RectTransform>().sizeDelta = new Vector2(520f, 240f);
            backing = shadowObject.GetComponent<FeatheredShadowGraphic>();
            var shadowColor = MainMenuStyle.Surface;
            shadowColor.a = 0.28f;
            backing.color = shadowColor;
            backing.raycastTarget = false;

            var buttonObject = new GameObject(
                "SkipIntroButton",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button)
            );
            buttonObject.transform.SetParent(content, false);
            var buttonRect = buttonObject.GetComponent<RectTransform>();
            buttonRect.sizeDelta = new Vector2(380f, 136f);
            buttonFace = buttonObject.GetComponent<Image>();
            buttonFace.raycastTarget = true;
            // 闲置底面全透明时仍维持原命中范围。
            buttonFace.canvasRenderer.cullTransparentMesh = false;
            buttonFace.raycastPadding = new Vector4(-18f, -16f, -18f, -16f);
            skipButton = buttonObject.GetComponent<Button>();
            skipButton.targetGraphic = buttonFace;
            skipButton.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = skipButton.colors;
            colors.normalColor = MainMenuStyle.Surface;
            colors.highlightedColor = MainMenuStyle.SelectedSurface;
            colors.pressedColor = Color.Lerp(
                MainMenuStyle.SelectedSurface,
                MainMenuStyle.Cyan,
                0.25f
            );
            colors.selectedColor = colors.normalColor;
            colors.fadeDuration = 0.12f;
            skipButton.colors = colors;
            skipButton.onClick.AddListener(RequestSkip);

            var events = buttonObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ =>
            {
                if (hoverCount++ == 0 && skipButton.IsInteractable())
                    MenuSounds.Play(MenuCue.Focus, SoundKey);
            });
            events.triggers.Add(enter);
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => hoverCount = Mathf.Max(0, hoverCount - 1));
            events.triggers.Add(exit);

            label = CreateText(buttonRect, 34f, new Vector2(294f, 62f), new Vector2(-25f, 14f));
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.fontStyle = FontStyles.Bold;
            label.enableAutoSizing = true;
            label.fontSizeMin = 27f;
            label.fontSizeMax = 34f;
            label.color = MainMenuStyle.Foreground;
            labelOutline = GameplayUiStyle.OutlineHint(label);
            var icon = CreateText(buttonRect, 30f, new Vector2(52f, 54f), new Vector2(152f, 14f));
            icon.richText = false;
            icon.font = MainMenuStyle.DisplayFont ?? icon.font;
            icon.fontStyle = FontStyles.Normal;
            icon.text = ">>";
            icon.color = MainMenuStyle.Cyan;
            iconOutline = GameplayUiStyle.OutlineHint(icon);

            var accent = UILayoutHelper.CreatePanel(
                buttonRect,
                "Accent",
                MainMenuStyle.Rose,
                2f,
                36f
            );
            accent.anchoredPosition = new Vector2(-190f, 25f);
            var track = UILayoutHelper.CreatePanel(
                buttonRect,
                "TimeTrack",
                MainMenuStyle.Surface,
                344f,
                5f
            );
            track.anchoredPosition = new Vector2(0f, -46f);
            UILayoutHelper.CreatePanel(track, "TimeTrackRule", MainMenuStyle.DimRule, 344f, 1f);
            progress = UILayoutHelper.CreatePanel(
                buttonRect,
                "TimeRemaining",
                MainMenuStyle.Cyan,
                344f,
                3f
            );
            progress.pivot = new Vector2(0f, 0.5f);
            progress.anchoredPosition = new Vector2(-172f, -46f);
            foreach (var child in GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = gameObject.layer;
        }

        private TextMeshProUGUI CreateText(
            Transform parent,
            float size,
            Vector2 dimensions,
            Vector2 position
        )
        {
            var text = UILayoutHelper.CreateText(
                parent,
                string.Empty,
                size,
                width: dimensions.x,
                height: dimensions.y
            );
            text.font = font != null ? font : TMP_Settings.defaultFontAsset;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.rectTransform.anchoredPosition = position;
            return text;
        }
    }
}
