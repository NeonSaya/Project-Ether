using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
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
        private ScoreDialog settingsDialog;
        private string returnSceneName = "MainMenuScene";

        void Start()
        {
            BuildUI();
            var context = GameContext.Instance;
            bool forImport = context != null && context.OpenSettingsForImport;
            if (context != null)
                context.OpenSettingsForImport = false; // 入口标记只消费一次并立即清除，避免残留到下次进入
            string target = forImport
                ? (context != null ? context.SongSelectSceneName : null)
                : (context != null ? context.MenuSceneName : null);
            returnSceneName = string.IsNullOrEmpty(target)
                ? (forImport ? "SongSelectScene" : "MainMenuScene")
                : target;
            if (forImport)
                SwitchTab(2);
            LocalizationManager.ReloadAndNotify();
        }

        void OnEnable() => LocalizationManager.OnLanguageChanged += OnLanguageChanged;

        void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= OnLanguageChanged;
            settingsDialog?.Close();
        }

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
            settingsDialog = new ScoreDialog(container, settingsScrollRect);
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
                // 仅画面与游戏页微调页内排布，音频与控制器页保持原间距和留白
                layout.padding = new RectOffset(12, 12, 10, i == 1 || i == 2 ? 14 : 10);
                layout.spacing = i == 2 ? 18f : 14f;
                layout.childAlignment = TextAnchor.UpperCenter;
                layout.childControlWidth = true;
                layout.childControlHeight = false;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;
                panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter
                    .FitMode
                    .PreferredSize;
                pages[i].BuildContent(panel, tempSettings, 0);
                if (i == 1)
                {
                    // 舞台选项与背景板分区之间补一段纯布局留白，展开或收起时首屏与页尾都落在行间隙
                    var stageOptions = panel.Find("StageOptions");
                    var spacer = MenuPageStyle.Rect(panel, "StageSectionSpace", 0, 0, 0, 36);
                    var spacerLayout = spacer.gameObject.AddComponent<LayoutElement>();
                    spacerLayout.minHeight = spacerLayout.preferredHeight = 36f;
                    if (stageOptions != null)
                        spacer.SetSiblingIndex(stageOptions.GetSiblingIndex() + 1);
                }
                if (pages[i] is GameplaySettingsPage)
                    LocalScoreSettings.Build(panel, container, settingsScrollRect, settingsDialog);
                pagePanels[i] = panel;
                panel.gameObject.SetActive(i == 0);
                MenuReveal.Fade(panel, 0.025f, 0.19f);
            }

            var bottom = MenuPageStyle.Rect(container, "BottomButtons", 60, 425, 540, 50);
            var bottomLayout = bottom.gameObject.AddComponent<HorizontalLayoutGroup>();
            bottomLayout.spacing = 36;
            bottomLayout.childControlWidth = bottomLayout.childControlHeight = true;
            bottomLayout.childForceExpandWidth = bottomLayout.childForceExpandHeight = true;
            var back = CreateBottomButton(bottom, "Back", "ui_back", OnBackClicked);
            MainMenuStyle.StyleButton(back, new Color32(33, 29, 43, 220));
            MainMenuStyle.HorizontalRule(
                (RectTransform)back.transform,
                47,
                MainMenuStyle.DimRule,
                10,
                end: 0.61f
            );
            var reset = CreateBottomButton(bottom, "Reset", "ui_reset_all", OnResetClicked);
            MainMenuStyle.StyleButton(reset, new Color32(33, 29, 43, 220), MainMenuStyle.Rose);
            reset.GetComponentInChildren<TextMeshProUGUI>(true).color = MainMenuStyle.Rose;
            var resetEdge = MainMenuStyle.Rose;
            resetEdge.a = 0.54f;
            MainMenuStyle.HorizontalRule(
                (RectTransform)reset.transform,
                47,
                resetEdge,
                10,
                end: 0.61f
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
            if (pagePanels == null || index < 0 || index >= pagePanels.Length)
                return;
            currentTabIndex = index;
            for (int i = 0; i < pagePanels.Length; i++)
                pagePanels[i].gameObject.SetActive(i == index);
            // 画面与游戏页缩短视口避开首屏半行并留底部空间，音频与控制器页保持原 342 视口
            float viewportHeight =
                index == 1 ? 304f
                : index == 2 ? 306f
                : 342f;
            settingsScrollRect.StopMovement();
            ((RectTransform)settingsScrollRect.transform).sizeDelta = new Vector2(
                604f,
                viewportHeight
            );
            UpdateTabVisuals();
            LayoutRebuilder.ForceRebuildLayoutImmediate(pagePanels[index]);
            LayoutRebuilder.ForceRebuildLayoutImmediate(settingsScrollRect.content);
            settingsScrollRect.verticalNormalizedPosition = 1f;
            if (tempSettings != null && SettingsManager.Instance != null)
            {
                tempSettings.CopyFrom(SettingsManager.Instance.Settings);
                pages[index].RefreshUI(tempSettings);
            }
        }

        private void UpdateTabVisuals()
        {
            for (int i = 0; i < tabButtons.Length; i++)
            {
                bool selected = i == currentTabIndex;
                var button = tabButtons[i];
                MainMenuStyle.StyleTab(button, selected);
                if (!selected)
                    // 未选中页签降低底色与文字存在感，原按钮尺寸和热区不变
                    MainMenuStyle.StyleButton(button, new Color32(24, 21, 33, 112));
                var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null)
                {
                    label.color = selected ? MainMenuStyle.Cyan : MainMenuStyle.Muted;
                    label.fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
                }
            }
        }

        private void OnResetClicked()
        {
            if (settingsDialog == null || settingsDialog.IsOpen)
                return;
            MenuSounds.Play(MenuCue.Reset, "Settings/Reset", clickSound);
            settingsDialog.Open("ui_reset_all", 632, 328);
            var panel = settingsDialog.Panel;
            var warning = ScoreDialog.Label(panel, "ResetWarning", 24, 70, 584, 34, 18);
            warning.gameObject.AddComponent<LocalizedText>().SetKey("ui_reset_all_warning");
            warning.color = MainMenuStyle.Rose;
            var scope = ScoreDialog.Label(panel, "ResetScope", 24, 110, 584, 31, 16);
            scope.gameObject.AddComponent<LocalizedText>().SetKey("ui_reset_all_scope");
            var scopeMore = ScoreDialog.Label(panel, "ResetScopeMore", 24, 144, 584, 31, 16);
            scopeMore.gameObject.AddComponent<LocalizedText>().SetKey("ui_reset_all_scope_more");
            var preserved = ScoreDialog.Label(panel, "ResetPreserved", 24, 182, 584, 60, 16);
            preserved.gameObject.AddComponent<LocalizedText>().SetKey("ui_reset_all_preserve");
            preserved.color = MainMenuStyle.Muted;

            // 原「重置」在右下角；确认放弹窗左侧并整体上移、取消放右侧，确认热区与原「重置」不重叠
            var confirm = ScoreDialog.Action(
                panel,
                "ConfirmResetAll",
                "ui_reset_all_confirm",
                ConfirmResetAll,
                24,
                264,
                260,
                MenuCue.Reset
            );
            ScoreDialog.StyleRoseOutline(confirm);
            ScoreDialog.Action(
                panel,
                "CancelReset",
                "ui_playlist_cancel",
                settingsDialog.Close,
                348,
                264,
                260,
                MenuCue.Back
            );
        }

        private void ConfirmResetAll()
        {
            if (settingsDialog == null || !settingsDialog.IsOpen)
                return;
            // 先关闭弹窗停用原面板并恢复底层交互，二次进入时 IsOpen 已为 false
            settingsDialog.Close();
            var manager = SettingsManager.Instance;
            if (manager != null)
            {
                manager.ResetToDefaults();
                if (tempSettings == null)
                    tempSettings = manager.Settings.Clone();
                else
                    tempSettings.CopyFrom(manager.Settings);
                for (int i = 0; i < pages.Length; i++)
                    pages[i]?.RefreshUI(tempSettings);
            }
            // 昵称不在重置范围内，刷新分组行确保显示当前真实昵称
            foreach (var row in GetComponentsInChildren<LocalScoreSettings>(true))
                row.RefreshNickname();
        }

        private void OnBackClicked()
        {
            MenuSounds.Play(MenuCue.Back, "Settings/Back", clickSound);
            var transition = VRSceneTransitionManager.Instance;
            if (transition != null)
                transition.TransitionToScene(returnSceneName);
            else
                SceneManager.LoadScene(returnSceneName);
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
