using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    [RequireComponent(typeof(Canvas))]
    [RequireComponent(typeof(CanvasGroup))]
    public class VRPauseMenu : MonoBehaviour
    {
        [Header("按钮引用")]
        public Button continueButton;
        public Button retryButton;
        public Button backToMenuButton;

        [Header("按钮文本引用")]
        public TextMeshProUGUI continueButtonText;
        public TextMeshProUGUI retryButtonText;
        public TextMeshProUGUI backToMenuButtonText;

        [Header("倒计时显示")]
        public TextMeshProUGUI countdownText;
        public GameObject countdownPanel;

        [Header("音效")]
        public AudioSource audioSource;
        public AudioClip hoverSound;
        public AudioClip clickSound;

        [Header("引用")]
        [Tooltip("自动从场景中查找RhythmGameManager")]
        public RhythmGameManager gameManager;

        [Header("UI配置")]
        [Tooltip("暂停菜单固定位置")]
        public Vector3 fixedPosition = new Vector3(0f, 2.2f, 1.5f);

        [Tooltip("暂停菜单的旋转角度")]
        public Vector3 menuRotation = new Vector3(0f, 0f, 0f);

        private Canvas canvas;
        private CanvasGroup canvasGroup;
        private Image backdrop;
        private Color pauseColor;
        private bool isPaused = false;
        private bool isCountingDown = false;
        private float countdownTimer = 0f;
        private const float COUNTDOWN_DURATION = 3f;

        void Awake()
        {
            canvas = GetComponent<Canvas>();
            canvasGroup = GetComponent<CanvasGroup>();

            backdrop = GameplayUiStyle.Pause(this);
            if (backdrop != null)
                pauseColor = backdrop.color;
            AutoAttachLocalizedTexts();

            if (canvas.renderMode != RenderMode.WorldSpace)
            {
                canvas.renderMode = RenderMode.WorldSpace;
            }
            canvas.sortingOrder = 100;

            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.alpha = 1f;

            transform.position = fixedPosition;
            transform.rotation = Quaternion.Euler(menuRotation);

            SetupButtons();
            HideCountdown();
            gameObject.SetActive(false);
        }

        void Start()
        {
            LocalizationManager.ReloadAndNotify();
        }

        void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += OnLanguageChanged;
            UpdateButtonTexts();
        }

        void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= OnLanguageChanged;
        }

        private void AutoAttachLocalizedTexts()
        {
            var allTexts = GetComponentsInChildren<TextMeshProUGUI>(true);
            var mapping = new Dictionary<string, string>
            {
                { "PAUSED", "ui_pause" },
                { "Continue", "ui_resume" },
                { "Retry", "ui_retry" },
                { "Back to Menu", "ui_song_select" },
            };

            foreach (var text in allTexts)
            {
                if (mapping.TryGetValue(text.text, out string key))
                {
                    if (text.GetComponent<LocalizedText>() == null)
                    {
                        var lt = text.gameObject.AddComponent<LocalizedText>();
                        lt.localizationKey = key;
                    }
                }
            }
        }

        private void OnLanguageChanged()
        {
            UpdateButtonTexts();
        }

        private void UpdateButtonTexts()
        {
            if (continueButtonText != null)
                continueButtonText.text = LocalizationManager.GetText("ui_resume");
            if (retryButtonText != null)
                retryButtonText.text = LocalizationManager.GetText("ui_retry");
            if (backToMenuButtonText != null)
                backToMenuButtonText.text = LocalizationManager.GetText("ui_song_select");
        }

        void Update()
        {
            if (isCountingDown)
            {
                UpdateCountdown();
            }
        }

        void SetupButtons()
        {
            if (continueButton != null)
            {
                continueButton.onClick.AddListener(OnContinueClicked);
                MenuControlSound.Watch(continueButton, "Pause/Continue", hoverSound);
            }

            if (retryButton != null)
            {
                retryButton.onClick.AddListener(OnRetryClicked);
                MenuControlSound.Watch(retryButton, "Pause/Retry", hoverSound);
            }

            if (backToMenuButton != null)
            {
                backToMenuButton.onClick.AddListener(OnBackToMenuClicked);
                MenuControlSound.Watch(backToMenuButton, "Pause/Back", hoverSound);
            }
        }

        public void ShowPauseMenu()
        {
            if (gameManager == null)
            {
                gameManager = FindFirstObjectByType<RhythmGameManager>();
            }

            isPaused = true;
            isCountingDown = false;

            transform.position = fixedPosition;
            transform.rotation = Quaternion.Euler(menuRotation);

            gameObject.SetActive(true);
            HideCountdown();

            // 通知 RayController 立即刷新缓存，消除 UI 出现后2秒延迟
            RayController.NotifyUICanvasChanged();

            if (gameManager != null)
            {
                gameManager.PauseGame();
            }

            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.alpha = 1f;

            UpdateButtonTexts();

            Debug.Log($"[VRPauseMenu] 显示暂停菜单，位置: {transform.position}");
        }

        public void HidePauseMenu()
        {
            isPaused = false;
            isCountingDown = false;
            gameObject.SetActive(false);
            HideCountdown();
            RayController.NotifyUICanvasChanged();
        }

        void OnContinueClicked()
        {
            MenuSounds.Play(MenuCue.Confirm, "Pause/Continue", clickSound);

            // Auto 模式：按下继续时立即接管手柄并重置位置
            if (
                gameManager != null
                && gameManager.useAutoPlay
                && gameManager.autoPlayManager != null
            )
            {
                gameManager.autoPlayManager.OnGameResumed();
            }

            StartCountdown();
        }

        /// <summary>
        /// 再按暂停键时，使用“继续”按钮的三秒倒计时。
        /// 倒计时进行中忽略重复请求，避免按键重置倒计时。
        /// </summary>
        public void RequestContinue()
        {
            if (isCountingDown)
                return;
            if (!isPaused)
                return;
            OnContinueClicked();
        }

        void OnRetryClicked()
        {
            MenuSounds.Play(MenuCue.Confirm, "Pause/Retry", clickSound);
            HidePauseMenu();
            if (gameManager != null)
            {
                gameManager.RestartGame();
            }
        }

        void OnBackToMenuClicked()
        {
            MenuSounds.Play(MenuCue.Back, "Pause/Back", clickSound);
            HidePauseMenu();
            if (GameContext.Instance != null)
                VRSceneTransitionManager.Instance.TransitionToScene(
                    GameContext.Instance.SongSelectSceneName
                );
            else
                VRSceneTransitionManager.Instance.TransitionToScene("SongSelectScene");
        }

        void StartCountdown()
        {
            isCountingDown = true;
            countdownTimer = COUNTDOWN_DURATION;
            ShowCountdown();
            UpdateCountdownDisplay();
        }

        void UpdateCountdown()
        {
            countdownTimer -= Time.deltaTime;
            UpdateCountdownDisplay();

            if (countdownTimer <= 0f)
            {
                FinishCountdown();
            }
        }

        void UpdateCountdownDisplay()
        {
            // 只淡出底板，保留数字、标题和射线热区。每次换数后缓动，余下时间保持稳定。
            if (backdrop != null)
            {
                const float fadeSeconds = 0.35f;
                var color = pauseColor;
                color.a =
                    countdownTimer > 2f ? pauseColor.a
                    : countdownTimer > 1f
                        ? Mathf.SmoothStep(pauseColor.a, 0.6f, (2f - countdownTimer) / fadeSeconds)
                    : Mathf.SmoothStep(0.6f, 0.25f, (1f - countdownTimer) / fadeSeconds);
                backdrop.color = color;
            }
            if (countdownText != null)
            {
                int seconds = Mathf.CeilToInt(countdownTimer);
                countdownText.text = seconds.ToString();
            }
        }

        void ShowCountdown()
        {
            if (countdownPanel != null)
            {
                countdownPanel.SetActive(true);
            }
            if (continueButton != null)
                continueButton.gameObject.SetActive(false);
            if (retryButton != null)
                retryButton.gameObject.SetActive(false);
            if (backToMenuButton != null)
                backToMenuButton.gameObject.SetActive(false);
        }

        void HideCountdown()
        {
            if (backdrop != null)
                backdrop.color = pauseColor;
            if (countdownPanel != null)
            {
                countdownPanel.SetActive(false);
            }
            if (continueButton != null)
                continueButton.gameObject.SetActive(true);
            if (retryButton != null)
                retryButton.gameObject.SetActive(true);
            if (backToMenuButton != null)
                backToMenuButton.gameObject.SetActive(true);
        }

        void FinishCountdown()
        {
            isCountingDown = false;
            HidePauseMenu();
            if (gameManager != null)
            {
                gameManager.ResumeGame();
            }
        }

        public bool IsPaused()
        {
            return isPaused || isCountingDown;
        }

        void OnDestroy()
        {
            var tmpComponents = GetComponentsInChildren<TextMeshProUGUI>(true);
            foreach (var tmp in tmpComponents)
            {
                if (tmp != null)
                {
                    tmp.text = string.Empty;
                }
            }
        }
    }
}
