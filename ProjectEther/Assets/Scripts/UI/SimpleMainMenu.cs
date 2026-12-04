using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>启动场景的世界空间主菜单，保留原有入口和手柄外观选择页。</summary>
    public class SimpleMainMenu : MonoBehaviour
    {
        [Header("音效资源")]
        public AudioClip hoverSound;
        public AudioClip clickSound;

        private const string GameTitle = "Project Ether";
        private const string Subtitle = "以太计划";
        private const float CanvasWidth = 600f;
        private const float CanvasHeight = 450f;
        private const float CanvasScale = 0.0025f;
        private const float Left = 84f;
        private const float DividerY = 142f;
        private const float LineThickness = 1.1f;
        private const float RevealDuration = 0.36f;

        private static readonly Color Foreground = new Color32(243, 242, 247, 255);
        private static readonly Color Muted = new Color32(193, 189, 205, 255);
        private static readonly Color Rule = new Color32(148, 173, 181, 225);
        private static readonly Color Cyan = new Color32(102, 205, 211, 255);
        private static readonly Color Rose = new Color32(207, 152, 176, 255);

        private readonly List<RectTransform> lines = new();
        private readonly List<MainMenuButton> buttons = new(5);
        private Canvas rootCanvas;
        private CanvasGroup headerGroup;
        private AudioSource audioSource;
        private AudioClip defaultFeedback;
        private ControllerAppearanceMenu controllerAppearanceMenu;
        private LocalizedText controllerAppearanceName;
        private RawImage controllerPreview;
        private int previewIndex = -1;
        private float revealElapsed;
        private float activateAt;
        private Action pendingAction;
        private bool applicationPaused;
        private bool quitting;

        private void Start()
        {
            BuildUI();
            ControllerAppearance.Changed += OnControllerAppearanceChanged;
            LocalizationManager.OnLanguageChanged += RefreshControllerAppearanceEntry;
            LocalizationManager.ReloadAndNotify();
        }

        private void OnDestroy()
        {
            ControllerAppearance.Changed -= OnControllerAppearanceChanged;
            LocalizationManager.OnLanguageChanged -= RefreshControllerAppearanceEntry;
        }

        private void OnDisable() => pendingAction = null;

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                pendingAction = null;
        }

        private void OnApplicationPause(bool paused)
        {
            applicationPaused = paused;
            if (paused)
                pendingAction = null;
        }

        private void Update()
        {
            if (rootCanvas == null || !rootCanvas.isActiveAndEnabled)
            {
                pendingAction = null;
                return;
            }

            // 等原有转场遮罩淡完，让从子场景返回时也能看见入场。
            if (revealElapsed < RevealDuration && !IsSceneTransitioning())
            {
                revealElapsed = Mathf.Min(revealElapsed + Time.unscaledDeltaTime, RevealDuration);
                ApplyEntrance();
            }

            if (pendingAction == null || Time.unscaledTime < activateAt)
                return;

            var action = pendingAction;
            pendingAction = null;
            if (CanActivate())
                action();
        }

        private void BuildUI()
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            defaultFeedback = Resources.Load<AudioClip>("MainMenu/KeyTick");

            rootCanvas = UILayoutHelper.CreateCanvas("MenuCanvas", CanvasWidth, CanvasHeight);
            rootCanvas.sortingOrder = 100;
            rootCanvas.worldCamera = Camera.main;
            var root = (RectTransform)rootCanvas.transform;
            root.SetParent(transform, false);
            root.localScale = Vector3.one * CanvasScale;
            root.localPosition = new Vector3(0f, 2.5f, 1.5f);
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one * 0.5f;
            rootCanvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;

            // 浮尘在独立的子 Canvas 更新网格，避免持续重建有文字和按钮的批次。
            var dust = MenuPageStyle.Rect(root, "AmbientDust", -72, -37, 744, 524);
            dust.gameObject.AddComponent<Canvas>();
            dust.gameObject.AddComponent<MainMenuDust>().raycastTarget = false;

            var header = MenuPageStyle.Rect(root, "Header", 0, 0, CanvasWidth, CanvasHeight);
            headerGroup = header.gameObject.AddComponent<CanvasGroup>();
            headerGroup.blocksRaycasts = false;
            BuildHeader(header);
            BuildActions(root);
            BuildControllerAppearanceEntry(root);
            MenuPageStyle.Label(
                header,
                "Version",
                $"v{Application.version}",
                null,
                Left,
                352,
                196,
                30,
                13,
                Muted
            );

            ShowMainCanvas();
            StartCoroutine(NotifyRayControllerNextFrame());
        }

        private void BuildHeader(RectTransform root)
        {
            var title = MenuPageStyle.Label(
                root,
                "Title",
                GameTitle,
                null,
                Left - 2,
                49,
                440,
                58,
                43,
                Foreground
            );
            var titleFont = Resources.Load<TMP_FontAsset>("MainMenu/Oxanium Title SDF");
            if (titleFont != null)
                title.font = titleFont;

            MenuPageStyle.Label(
                root,
                "Subtitle",
                Subtitle,
                null,
                Left,
                98,
                360,
                37,
                19,
                Foreground
            );
            Line(root, Left, DividerY, 326, DividerY, Rule);
            Line(root, 331, DividerY, 341, DividerY - 6, Rule);
            Line(root, 350, DividerY - 6, 520, DividerY - 6, Rule);
        }

        private void BuildActions(RectTransform root)
        {
            var play = MenuPageStyle.Rect(root, "Btn_Play", Left, 165, 205, 83);
            var visuals = ButtonVisuals(play);
            var start = ButtonLabel(visuals, "ui_play_button", 17, 8, 145, 66, 34);
            start.fontStyle = FontStyles.Bold;
            var startAccent = Line(visuals, 0, 7, 84, 7, Color.white);
            Line(visuals, 88, 7, 160, 7, Rule);
            Line(visuals, 0, 7, 0, 49, Rule);
            Line(visuals, 1, 75, 174, 75, Rule);
            Line(visuals, 174, 75, 181, 70, Rule);
            Line(visuals, 184, 70, 205, 70, Rose);
            Line(visuals, 175, 29, 185, 38, Rule, 1.45f);
            Line(visuals, 185, 38, 175, 47, Rule, 1.45f);
            BindButton(
                play,
                visuals,
                start.rectTransform,
                startAccent,
                Cyan,
                () => OpenScene("SongSelectScene")
            );

            var settings = MenuPageStyle.Rect(root, "Btn_Settings", Left, 255, 96, 50);
            BuildTextButton(settings, "ui_settings", 90, Cyan, () => OpenScene("SettingsScene"));
            var credits = MenuPageStyle.Rect(root, "Btn_Credits", Left + 107, 255, 98, 50);
            BuildTextButton(credits, "ui_credits", 92, Rose, () => OpenScene("CreditsScene"));
            var quit = MenuPageStyle.Rect(root, "Btn_Quit", Left, 311, 80, 46);
            BuildTextButton(quit, "ui_quit", 57, Cyan, OnQuitClicked);
        }

        private void BuildTextButton(
            RectTransform rect,
            string key,
            float underlineWidth,
            Color accent,
            Action onClick
        )
        {
            float width = rect.rect.width;
            float height = rect.rect.height;
            var visuals = ButtonVisuals(rect);
            var label = ButtonLabel(visuals, key, 8, 0, width - 12, height - 8, 17);
            float lineY = height - 6;
            Line(visuals, 1, lineY, underlineWidth - 17, lineY, Rule);
            var end = Line(
                visuals,
                underlineWidth - 14,
                lineY,
                underlineWidth - 5,
                lineY,
                Color.white
            );
            Line(visuals, underlineWidth - 5, lineY, underlineWidth, lineY - 5, accent);
            BindButton(rect, visuals, label.rectTransform, end, accent, onClick);
        }

        private void BuildControllerAppearanceEntry(RectTransform root)
        {
            const float width = 172f;
            const float height = 174f;
            var card = MenuPageStyle.Rect(
                root,
                "ControllerAppearanceEntry",
                348,
                162,
                width,
                height
            );
            var visuals = ButtonVisuals(card);
            SongSelectionStyle.Fill(
                MenuPageStyle.Rect(visuals, "Surface", 0, 0, width, height),
                new Color32(18, 28, 42, 236)
            );

            var title = ButtonLabel(visuals, "ui_controller_appearance", 22, 0, width - 34, 32, 16);
            title.fontStyle = FontStyles.Bold;
            // A/B/C 共用 4:3 源图。Unity 将预览纹理导入为方形，显示时还原源比例。
            controllerPreview = MenuPageStyle
                .Rect(visuals, "Preview", 2, 29, 168, 126)
                .gameObject.AddComponent<RawImage>();
            controllerPreview.raycastTarget = false;
            var modelName = MenuPageStyle.Label(
                visuals,
                "CurrentModel",
                "",
                null,
                69,
                145,
                width - 77,
                30,
                15,
                Foreground
            );
            modelName.enableAutoSizing = true;
            modelName.fontSizeMin = 11;
            modelName.fontSizeMax = 15;
            // 复用切换语言时的字体选取，名称随当前外观变化。
            controllerAppearanceName = modelName.gameObject.AddComponent<LocalizedText>();

            Line(visuals, 0, 0, 14, 0, Cyan);
            Line(visuals, 0, 0, 0, 14, Cyan);
            Line(visuals, width - 14, 0, width, 0, Rule);
            Line(visuals, width, 0, width, 14, Rule);
            Line(visuals, 0, height - 14, 0, height, Rule);
            Line(visuals, 0, height, 14, height, Rule);
            Line(visuals, width - 14, height, width, height, Rose);
            Line(visuals, width, height - 14, width, height, Rose);
            var accent = Line(visuals, 43, 160, 61, 160, Color.white);
            var button = BindButton(
                card,
                visuals,
                controllerPreview.rectTransform,
                accent,
                Cyan,
                OnControllerAppearanceClicked
            );
            button.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        private static RectTransform ButtonVisuals(RectTransform button)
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

        private static TextMeshProUGUI ButtonLabel(
            RectTransform parent,
            string key,
            float x,
            float y,
            float width,
            float height,
            float size
        ) =>
            MenuPageStyle.Label(
                parent,
                "Text",
                LocalizationManager.GetText(key),
                key,
                x,
                y,
                width,
                height,
                size,
                Foreground
            );

        private Image Line(
            RectTransform parent,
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
            lines.Add(rect);
            return SongSelectionStyle.Fill(rect, color);
        }

        private MainMenuButton BindButton(
            RectTransform rect,
            RectTransform visuals,
            RectTransform focusContent,
            Image accent,
            Color color,
            Action onClick
        )
        {
            // 热区覆盖整块按钮，包括留白。子物体的文字、线条和预览不拦射线。
            SongSelectionStyle.Fill(rect, Color.clear, true);
            var button = rect.gameObject.AddComponent<MainMenuButton>();
            button.ConfigureFeedback(
                visuals,
                focusContent,
                accent,
                color,
                CanActivate,
                PlayHoverSound
            );
            buttons.Add(button);
            button.onClick.AddListener(() =>
            {
                if (!CanActivate())
                    return;

                // 同一时刻的两手输入只确认一个入口，画完反馈再执行对应动作。
                pendingAction = onClick;
                activateAt = Time.unscaledTime + MainMenuButton.ConfirmationDuration;
                button.PlayConfirmation();
                PlaySound(
                    clickSound != null ? clickSound : defaultFeedback,
                    clickSound != null ? 0.8f : 0.38f
                );
            });
            return button;
        }

        private bool CanActivate() =>
            isActiveAndEnabled
            && !applicationPaused
            && !quitting
            && pendingAction == null
            && rootCanvas.isActiveAndEnabled
            && !IsSceneTransitioning();

        private static bool IsSceneTransitioning()
        {
            var transition = VRSceneTransitionManager.Instance;
            return transition != null && transition.IsTransitioning;
        }

        private void ShowMainCanvas()
        {
            rootCanvas.gameObject.SetActive(true);
            revealElapsed = 0f;
            ApplyEntrance();
        }

        private void ApplyEntrance()
        {
            float title = Mathf.SmoothStep(0f, 1f, revealElapsed / 0.24f);
            headerGroup.alpha = Mathf.Lerp(0.58f, 1f, title);
            ((RectTransform)headerGroup.transform).anchoredPosition = new Vector2(
                0f,
                -8f * (1f - title)
            );

            float remaining = 1f - Mathf.Clamp01(revealElapsed / 0.26f);
            SetLineReveal(Mathf.Lerp(0.04f, 1f, 1f - remaining * remaining * remaining));
            for (int i = 0; i < buttons.Count; i++)
            {
                float progress = (revealElapsed - 0.045f - i * 0.029f) / 0.19f;
                buttons[i].SetEntrance(Mathf.SmoothStep(0f, 1f, progress));
            }
        }

        private void SetLineReveal(float amount)
        {
            var scale = new Vector3(amount, 1f, 1f);
            foreach (var line in lines)
                line.localScale = scale;
        }

        private void OnControllerAppearanceClicked()
        {
            if (controllerAppearanceMenu == null)
            {
                controllerAppearanceMenu = gameObject.AddComponent<ControllerAppearanceMenu>();
                controllerAppearanceMenu.Initialize(
                    () => rootCanvas.gameObject.SetActive(false),
                    ShowMainCanvas,
                    () => PlaySound(clickSound, 0.8f),
                    audioSource,
                    hoverSound
                );
            }
            controllerAppearanceMenu.Show();
        }

        private void OnControllerAppearanceChanged(int index) => RefreshControllerAppearanceEntry();

        private void RefreshControllerAppearanceEntry()
        {
            int index = ControllerAppearance.SelectedIndex;
            char id = (char)('A' + index);
            controllerAppearanceName.SetTextDirectly(
                $"{id} · {ControllerAppearance.GetModelName(index)}"
            );

            if (index == previewIndex)
                return;

            previewIndex = index;
            var texture = Resources.Load<Texture2D>($"ControllerAppearance/Previews/{id}");
            controllerPreview.texture = texture;
            controllerPreview.enabled = texture != null;
        }

        private void PlayHoverSound()
        {
            if (CanActivate())
                PlaySound(
                    hoverSound != null ? hoverSound : defaultFeedback,
                    hoverSound != null ? 0.5f : 0.13f
                );
        }

        private void PlaySound(AudioClip clip, float volume)
        {
            if (clip == null)
                return;

            var settings = SettingsManager.Instance?.Settings;
            if (settings != null)
                volume *= Mathf.Clamp01(settings.masterVolume) * Mathf.Clamp01(settings.sfxVolume);

            if (volume > 0f)
                audioSource.PlayOneShot(clip, volume);
        }

        private static IEnumerator NotifyRayControllerNextFrame()
        {
            yield return null;
            Canvas.ForceUpdateCanvases();
            RayController.NotifyUICanvasChanged();
        }

        private static void OpenScene(string scene) =>
            VRSceneTransitionManager.Instance.TransitionToScene(scene);

        private void OnQuitClicked()
        {
            quitting = true;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
