using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static OsuVR.MainMenuStyle;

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
        private const float RevealDuration = 0.36f;
        private const float HomeCardX = 348f;
        private const float HomeCardY = 162f;
        private const float HomeCardWidth = 172f;
        private const float HomeCardHeight = 174f;
        private const float HomeModelCenterY = 82f;
        private const float HomeModelDiameter = 132f;
        private const float HomeModelDepth = 71f;

        private readonly List<RectTransform> lines = new();
        private readonly List<MainMenuButton> buttons = new(7);
        private readonly GameObject[] previewModels = new GameObject[
            ControllerAppearance.ModelCount
        ];
        private readonly float[] previewScales = new float[ControllerAppearance.ModelCount];
        private readonly Texture2D[] fallbackTextures = new Texture2D[
            ControllerAppearance.ModelCount
        ];
        private Canvas rootCanvas;
        private CanvasGroup headerGroup;
        private TextMeshProUGUI greeting;
        private double nextGreetingCheck;
        private ControllerAppearanceMenu controllerAppearanceMenu;
        private PlayerStatisticsPage statistics;
        private PlayerArchivePage backups;
        private LocalizedText controllerAppearanceName;
        private RectTransform controllerPreviewAnchor;
        private Transform controllerPreviewPivot;
        private RawImage controllerFallbackPreview;
        private int controllerCardIndex = -1;
        private int previewIndex = -1;
        private float previewEntranceScale = 1f;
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
            LocalizationManager.OnLanguageChanged += RefreshGreeting;
            LocalizationManager.ReloadAndNotify();
            if (PlayerDataRecovery.Required)
                OpenBackups();
        }

        private void OnDestroy()
        {
            ControllerAppearance.Changed -= OnControllerAppearanceChanged;
            LocalizationManager.OnLanguageChanged -= RefreshControllerAppearanceEntry;
            LocalizationManager.OnLanguageChanged -= RefreshGreeting;
        }

        private void OnDisable() => pendingAction = null;

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                pendingAction = null;
            else
                nextGreetingCheck = 0;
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

            if (Time.realtimeSinceStartupAsDouble >= nextGreetingCheck)
                RefreshGreeting();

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
            rootCanvas = UILayoutHelper.CreateCanvas("MenuCanvas", CanvasWidth, CanvasHeight);
            rootCanvas.sortingOrder = 100;
            rootCanvas.worldCamera = Camera.main;
            var root = (RectTransform)rootCanvas.transform;
            root.SetParent(transform, false);
            root.localScale = Vector3.one * CanvasScale;
            root.localPosition = MenuPageStyle.HomePosition;
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one * 0.5f;
            rootCanvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;
            MenuLightShade.Place(root, 68f);
            ControllerAppearanceMenu.ApplyHallShade(root);
            ControllerAppearanceMenu.EnsurePreviewFillLight(root);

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
            PlayerLink(root, "Btn_Statistics", "ui_stats_short", 196f, OpenStatistics);
            PlayerLink(root, "Btn_Backups", "ui_backup_short", 368f, OpenBackups);
            MenuPageStyle.Label(
                header,
                "Version",
                $"v{Application.version}",
                null,
                Left,
                352,
                104,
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
                124,
                37,
                19,
                Foreground
            );
            greeting = MenuPageStyle.Label(
                root,
                "Greeting",
                "",
                null,
                214,
                99,
                306,
                35,
                15,
                Muted,
                TextAlignmentOptions.MidlineRight
            );
            Line(root, Left, DividerY, 326, DividerY, Rule);
            Line(root, 331, DividerY, 341, DividerY - 6, Rule);
            Line(root, 350, DividerY - 6, 520, DividerY - 6, Rule);
        }

        private void RefreshGreeting()
        {
            var now = DateTime.Now;
            string key = GreetingKey(now);
            greeting.text = string.Format(LocalizationManager.GetText(key), now.Year - 2026);
            greeting.color = key is "ui_greeting_anniversary" or "ui_greeting_first_year"
                ? Cyan
                : Muted;
            nextGreetingCheck = Time.realtimeSinceStartupAsDouble + 60 - now.Second;
        }

        // 以首版 VR 原型的提交日为纪念日，跨日时在大厅原位更新。
        internal static string GreetingKey(DateTime date)
        {
            if (date.Month == 1 && date.Day == 12 && date.Year > 2026)
                return date.Year == 2027 ? "ui_greeting_first_year" : "ui_greeting_anniversary";
            return date.Hour switch
            {
                < 5 or >= 23 => "ui_greeting_late",
                < 12 => "ui_greeting_morning",
                < 18 => "ui_greeting_day",
                _ => "ui_greeting_evening",
            };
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
                MenuCue.Confirm,
                () => OpenScene("SongSelectScene")
            );

            var settings = MenuPageStyle.Rect(root, "Btn_Settings", Left, 255, 96, 50);
            BuildTextButton(
                settings,
                "ui_settings",
                90,
                Cyan,
                MenuCue.Open,
                () => OpenScene("SettingsScene")
            );
            var credits = MenuPageStyle.Rect(root, "Btn_Credits", Left + 107, 255, 98, 50);
            BuildTextButton(
                credits,
                "ui_credits",
                92,
                Rose,
                MenuCue.Open,
                () => OpenScene("CreditsScene")
            );
            var quit = MenuPageStyle.Rect(root, "Btn_Quit", Left, 311, 80, 46);
            BuildTextButton(quit, "ui_quit", 57, Cyan, MenuCue.Back, OnQuitClicked);
        }

        private void BuildTextButton(
            RectTransform rect,
            string key,
            float underlineWidth,
            Color accent,
            MenuCue cue,
            Action onClick
        )
        {
            float width = rect.rect.width;
            float height = rect.rect.height;
            var visuals = ButtonVisuals(rect);
            var label = ButtonLabel(visuals, key, 8, 0, width - 12, height - 8, 19);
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
            BindButton(rect, visuals, label.rectTransform, end, accent, cue, onClick);
        }

        // 两张个人页面独立直达。保留开演的第一视觉层级和展台原有投影。
        private void PlayerLink(RectTransform root, string name, string key, float x, Action open)
        {
            var rect = MenuPageStyle.Rect(root, name, x, 345, 152, 44);
            var visuals = ButtonVisuals(rect);
            var label = ButtonLabel(visuals, key, 8, 0, 137, 37, 16);
            label.color = Color.Lerp(Muted, Foreground, .55f);
            Line(visuals, 1, 38, 125, 38, DimRule);
            var accent = Line(visuals, 129, 38, 144, 38, Color.white);
            Line(visuals, 144, 38, 151, 33, Rule);
            BindButton(rect, visuals, label.rectTransform, accent, Cyan, MenuCue.Open, open);
        }

        private void OpenStatistics()
        {
            if (statistics == null)
                statistics = PlayerPage.Create<PlayerStatisticsPage>(
                    transform,
                    "PlayerStatisticsCanvas",
                    "ui_stats_title",
                    ShowMainCanvas
                );
            rootCanvas.gameObject.SetActive(false);
            statistics.Show();
        }

        private void OpenBackups()
        {
            if (backups == null)
                backups = PlayerPage.Create<PlayerArchivePage>(
                    transform,
                    "PlayerArchiveCanvas",
                    "ui_backups_title",
                    ShowMainCanvas
                );
            rootCanvas.gameObject.SetActive(false);
            backups.Show();
        }

        private void BuildControllerAppearanceEntry(RectTransform root)
        {
            const float width = HomeCardWidth;
            const float height = HomeCardHeight;
            var card = MenuPageStyle.Rect(
                root,
                "ControllerAppearanceEntry",
                HomeCardX,
                HomeCardY,
                width,
                height
            );
            var visuals = ButtonVisuals(card);
            SongSelectionStyle.Fill(
                MenuPageStyle.Rect(visuals, "Surface", 0, 0, width, height),
                ControllerAppearanceMenu.CardSurfaceColor
            );

            var title = ButtonLabel(visuals, "ui_controller_appearance", 22, 0, width - 34, 32, 16);
            title.fontStyle = FontStyles.Bold;
            // 直接复用展台同款实时模型与透视补偿，保证首页和展台的方向、明暗及发光观感一致。
            controllerPreviewAnchor = MenuPageStyle.Rect(card, "Preview", 0, 0, width, height);
            controllerPreviewPivot = new GameObject("PreviewPivot").transform;
            controllerPreviewPivot.gameObject.layer = controllerPreviewAnchor.gameObject.layer;
            controllerPreviewPivot.SetParent(controllerPreviewAnchor, false);
            ControllerAppearanceMenu.ComputePreviewPose(
                HomeCardX,
                width,
                CanvasWidth,
                HomeModelDepth,
                out float centerShift,
                out float viewYaw
            );
            float pivotWorldY = CanvasHeight * 0.5f - HomeCardY - HomeModelCenterY;
            float centerShiftY =
                -pivotWorldY * (HomeModelDepth / ControllerAppearanceMenu.CenterViewDistance);
            controllerPreviewPivot.localPosition = new Vector3(
                width * 0.5f + centerShift,
                -HomeModelCenterY + centerShiftY,
                -HomeModelDepth
            );
            controllerPreviewPivot.localRotation =
                Quaternion.Euler(0f, viewYaw, 0f) * ControllerAppearanceMenu.PreviewAngle;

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
                controllerPreviewAnchor,
                accent,
                Cyan,
                MenuCue.Open,
                OnControllerAppearanceClicked
            );
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            controllerCardIndex = buttons.Count - 1;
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
            var stroke = Stroke(parent, x1, y1, x2, y2, color, thickness);
            lines.Add(stroke.rectTransform);
            return stroke;
        }

        private MainMenuButton BindButton(
            RectTransform rect,
            RectTransform visuals,
            RectTransform focusContent,
            Image accent,
            Color color,
            MenuCue cue,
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
                () => MenuSounds.Play(MenuCue.Focus, rect.name, hoverSound)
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
                MenuSounds.Play(cue, rect.name, clickSound);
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
                float progress = Mathf.SmoothStep(
                    0f,
                    1f,
                    (revealElapsed - 0.045f - Mathf.Min(i, 4) * 0.029f) / 0.19f
                );
                buttons[i].SetEntrance(progress);
                if (i == controllerCardIndex)
                {
                    previewEntranceScale = Mathf.Lerp(0.90f, 1f, progress);
                    ApplyPreviewScale();
                }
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
                    clickSound,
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

            if (index == previewIndex || controllerPreviewPivot == null)
                return;

            previewIndex = index;
            if (index < 0 || index >= previewModels.Length)
                return;

            if (
                previewModels[index] == null
                && ControllerAppearanceMenu.TryCreateModelPreview(
                    controllerPreviewPivot,
                    id,
                    HomeModelDiameter,
                    out var model,
                    out float scale
                )
            )
            {
                previewModels[index] = model;
                previewScales[index] = scale;
            }

            for (int i = 0; i < previewModels.Length; i++)
                if (previewModels[i] != null)
                    previewModels[i].SetActive(i == index);

            if (previewModels[index] != null)
            {
                if (controllerFallbackPreview != null)
                    controllerFallbackPreview.enabled = false;
                ApplyPreviewScale();
            }
            else
            {
                // 预制体缺失时回退既有静态预览图，避免首页卡片空白。
                ShowFallbackPreview(index, id);
            }
        }

        private void ShowFallbackPreview(int index, char id)
        {
            if (controllerPreviewAnchor == null)
                return;
            if (controllerFallbackPreview == null)
            {
                controllerFallbackPreview = MenuPageStyle
                    .Rect(controllerPreviewAnchor, "FallbackPreview", 2, 29, 168, 126)
                    .gameObject.AddComponent<RawImage>();
                controllerFallbackPreview.raycastTarget = false;
            }
            var texture = fallbackTextures[index];
            if (texture == null)
            {
                texture = Resources.Load<Texture2D>($"ControllerAppearance/Previews/{id}");
                fallbackTextures[index] = texture;
            }
            controllerFallbackPreview.texture = texture;
            controllerFallbackPreview.enabled = texture != null;
        }

        private void ApplyPreviewScale()
        {
            if (
                controllerPreviewPivot == null
                || previewIndex < 0
                || previewIndex >= previewModels.Length
                || previewModels[previewIndex] == null
            )
                return;

            controllerPreviewPivot.localScale =
                Vector3.one * (previewScales[previewIndex] * previewEntranceScale);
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
