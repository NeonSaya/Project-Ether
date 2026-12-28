using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>设置页：保留四标签、即时应用、滚动和返回/重置的原有流程。</summary>
    public class SimpleVRSettingsMenu : MonoBehaviour
    {
        [Header("原子预制体（需在 Inspector 中配置）")]
        public GameObject atomicSliderPrefab;
        public GameObject atomicTogglePrefab;
        public GameObject atomicDropdownPrefab;

        [Header("音效资源（需在 Inspector 中配置）")]
        public AudioClip hoverSound;
        public AudioClip clickSound;

        private const float CanvasWidth = 660;
        private const float CanvasHeight = 495;
        private CanvasGroup canvasGroup;
        private GameSettings tempSettings;
        private SettingsPageBase[] pages;
        private RectTransform[] pagePanels;
        private Button[] tabButtons;
        private int currentTabIndex;
        private ScrollRect settingsScrollRect;

        void Start()
        {
            BuildUI();
            var context = GameContext.Instance;
            if (context != null && context.OpenSettingsForImport)
            {
                context.OpenSettingsForImport = false;
                SwitchTab(2);
            }
            LocalizationManager.ReloadAndNotify();
        }

        void OnEnable() => LocalizationManager.OnLanguageChanged += OnLanguageChanged;

        void OnDisable() => LocalizationManager.OnLanguageChanged -= OnLanguageChanged;

        private void OnLanguageChanged()
        {
            if (pages == null)
                return;
            foreach (var page in pages)
            {
                if (page is GameplaySettingsPage gameplay)
                    gameplay.RefreshLanguageDropdown();
                else if (page is GraphicsSettingsPage graphics)
                    graphics.RefreshLocalizedOptions();
            }
        }

        private void BuildUI()
        {
            var canvas = UILayoutHelper.CreateCanvas("SettingsCanvas", CanvasWidth, CanvasHeight);
            canvas.sortingOrder = 100;
            canvas.transform.SetParent(transform, false);
            canvas.transform.localScale = Vector3.one * 0.0025f;
            var canvasRect = (RectTransform)canvas.transform;
            canvasRect.anchorMin = canvasRect.anchorMax = canvasRect.pivot = Vector2.one * 0.5f;
            canvasRect.localPosition = MenuPageStyle.ReadingPosition;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10;
            canvasGroup = canvas.gameObject.AddComponent<CanvasGroup>();

            var container = MenuPageStyle.Rect(
                canvas.transform,
                "SettingsContainer",
                0,
                0,
                660,
                495
            );
            MenuPageStyle.Stretch(container);
            SongSelectionStyle.Fill(container, Color.clear, true);
            MenuPageStyle.Backdrop(container);
            MainMenuStyle.HeaderSeam(container, 58, 28, 0.58f);
            var tabs = MenuPageStyle.Rect(container, "TabBar", 28, 12, 604, 40);
            var tabsLayout = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
            tabsLayout.spacing = 9;
            tabsLayout.childControlWidth = tabsLayout.childControlHeight = true;
            tabsLayout.childForceExpandWidth = tabsLayout.childForceExpandHeight = true;
            string[] keys =
            {
                "ui_tab_audio",
                "ui_tab_graphics",
                "ui_tab_game",
                "ui_tab_controller",
            };
            string[] labels = { "Audio", "Graphics", "Game", "Controller" };
            tabButtons = new Button[keys.Length];
            for (int i = 0; i < keys.Length; i++)
                CreateTabButton(tabs, i, keys[i], labels[i]);
            MenuReveal.Fade(tabs);

            var well = MenuPageStyle.Rect(container, "SettingsWell", 28, 64, 604, 342);
            SongSelectionStyle.Fill(well, new Color32(14, 12, 21, 110));
            MainMenuStyle.Stroke(well, 0, 12, 0, 94, MainMenuStyle.DimRule);
            settingsScrollRect = MenuPageStyle.Scroll(
                container,
                "ContentArea",
                28,
                64,
                604,
                342,
                out var content
            );
            var contentLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            contentLayout.childControlWidth = contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            tempSettings =
                SettingsManager.Instance?.Settings?.Clone()
                ?? ScriptableObject.CreateInstance<GameSettings>();
            pages = new SettingsPageBase[]
            {
                new AudioSettingsPage(),
                new GraphicsSettingsPage(),
                new GameplaySettingsPage(),
                new ControllerSettingsPage(),
            };
            pagePanels = new RectTransform[pages.Length];
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i]
                    .Initialize(
                        atomicSliderPrefab,
                        atomicTogglePrefab,
                        atomicDropdownPrefab,
                        hoverSound,
                        clickSound
                    );
                var panel = MenuPageStyle.Rect(content, $"Page_{i}", 0, 0, 0, 0);
                var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.padding = new RectOffset(12, 12, 10, 10);
                layout.spacing = 14;
                layout.childAlignment = TextAnchor.UpperCenter;
                layout.childControlWidth = true;
                layout.childControlHeight = false;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;
                panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter
                    .FitMode
                    .PreferredSize;
                pages[i].BuildContent(panel, tempSettings, 0);
                if (pages[i] is GameplaySettingsPage)
                    LocalScoreSettings.Build(panel, container, settingsScrollRect);
                pagePanels[i] = panel;
                panel.gameObject.SetActive(i == 0);
                MenuReveal.Fade(panel, 0.025f, 0.19f);
            }

            var bottom = MenuPageStyle.Rect(container, "BottomButtons", 60, 425, 540, 50);
            var bottomLayout = bottom.gameObject.AddComponent<HorizontalLayoutGroup>();
            bottomLayout.spacing = 36;
            bottomLayout.childControlWidth = bottomLayout.childControlHeight = true;
            bottomLayout.childForceExpandWidth = bottomLayout.childForceExpandHeight = true;
            var back = CreateBottomButton(
                bottom,
                "Back",
                "ui_back",
                () =>
                {
                    MenuSounds.Play(MenuCue.Back, "Settings/Back", clickSound);
                    VRSceneTransitionManager.Instance.TransitionToScene("MainMenuScene");
                }
            );
            MainMenuStyle.StyleButton(back, new Color32(33, 29, 43, 220));
            MainMenuStyle.HorizontalRule(
                (RectTransform)back.transform,
                47,
                MainMenuStyle.DimRule,
                10,
                end: 0.61f
            );
            var reset = CreateBottomButton(bottom, "Reset", "ui_reset", OnResetClicked);
            MainMenuStyle.StyleAction(
                reset,
                Color.Lerp(MainMenuStyle.Control, MainMenuStyle.RoseSurface, 0.5f),
                MainMenuStyle.Rose
            );
            MenuReveal.Fade(bottom, 0.06f);
            currentTabIndex = 0;
            UpdateTabVisuals();
            StartCoroutine(NotifyRayControllerNextFrame());
        }

        private void CreateTabButton(Transform parent, int index, string key, string text)
        {
            int tabIndex = index;
            var button = MenuPageStyle.Button(
                parent,
                $"Tab_{index}",
                text,
                key,
                () =>
                {
                    MenuSounds.Play(MenuCue.Tap, key, clickSound);
                    SwitchTab(tabIndex);
                }
            );
            MenuControlSound.Watch(button, key, hoverSound);
            tabButtons[index] = button;
        }

        private Button CreateBottomButton(
            Transform parent,
            string text,
            string key,
            UnityEngine.Events.UnityAction action
        )
        {
            var button = MenuPageStyle.Button(parent, text, text, key, action);
            MenuControlSound.Watch(button, key, hoverSound);
            return button;
        }

        private void SwitchTab(int index)
        {
            currentTabIndex = index;
            for (int i = 0; i < pagePanels.Length; i++)
                pagePanels[i].gameObject.SetActive(i == index);
            settingsScrollRect.verticalNormalizedPosition = 1;
            UpdateTabVisuals();
            LayoutRebuilder.ForceRebuildLayoutImmediate(pagePanels[index]);
            if (tempSettings != null)
            {
                tempSettings.CopyFrom(SettingsManager.Instance.Settings);
                pages[index].RefreshUI(tempSettings);
            }
        }

        private void UpdateTabVisuals()
        {
            for (int i = 0; i < tabButtons.Length; i++)
                MainMenuStyle.StyleTab(tabButtons[i], i == currentTabIndex);
        }

        private void OnResetClicked()
        {
            MenuSounds.Play(MenuCue.Reset, "Settings/Reset", clickSound);
            SettingsManager.Instance.ResetToDefaults();
            tempSettings.CopyFrom(SettingsManager.Instance.Settings);
            if (currentTabIndex < pages.Length)
                pages[currentTabIndex].RefreshUI(tempSettings);
        }

        public void Show()
        {
            gameObject.SetActive(true);
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1;
                canvasGroup.interactable = canvasGroup.blocksRaycasts = true;
            }
            RayController.NotifyUICanvasChanged();
            if (tempSettings != null && SettingsManager.Instance != null)
            {
                tempSettings.CopyFrom(SettingsManager.Instance.Settings);
                if (currentTabIndex < pages.Length)
                    pages[currentTabIndex].RefreshUI(tempSettings);
            }
        }

        public void Hide()
        {
            if (canvasGroup == null)
                return;
            canvasGroup.alpha = 0;
            canvasGroup.interactable = canvasGroup.blocksRaycasts = false;
        }

        private IEnumerator NotifyRayControllerNextFrame()
        {
            yield return null;
            RayController.NotifyUICanvasChanged();
        }
    }
}
