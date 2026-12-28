using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>
    /// 结算界面控制器：管理游戏结束后的成绩显示
    /// 支持动画效果、按钮交互、场景跳转
    /// </summary>
    public class ResultScreenController : MonoBehaviour
    {
        public static ResultScreenController Instance { get; private set; }

        // =========================================================
        // UI 引用
        // =========================================================
        [Header("UI 引用")]
        public GameObject resultPanel; // 结算面板根对象
        public CanvasGroup canvasGroup; // 用于淡入淡出

        [Header("歌曲信息")]
        public TextMeshProUGUI textTitle; // 曲名
        public TextMeshProUGUI textArtist; // 艺术家
        public TextMeshProUGUI textDifficulty; // 难度名称
        public TextMeshProUGUI textMapper; // 谱师

        [Header("分数显示")]
        public TextMeshProUGUI textScore; // 最终分数
        public TextMeshProUGUI textAccuracy; // 准确率
        public TextMeshProUGUI textMaxCombo; // 最大连击
        public TextMeshProUGUI textRank; // 评级 (SS/S/A/B/C/D/F)

        [Header("判定统计")]
        public TextMeshProUGUI textHit300; // 300 判定数
        public TextMeshProUGUI textHit100; // 100 判定数
        public TextMeshProUGUI textHit50; // 50 判定数
        public TextMeshProUGUI textMiss; // Miss 判定数

        [Header("滑条统计")]
        public TextMeshProUGUI textSliderInfo; // 滑条完成情况

        [Header("奖励")]
        public TextMeshProUGUI textSpinnerBonus; // 转盘奖励分

        [Header("Mod 显示")]
        public TextMeshProUGUI textMods; // 使用的 Mod

        [Header("按钮")]
        public Button buttonRetry; // 重试按钮
        public Button buttonBackToMenu; // 返回菜单按钮
        public Button buttonWatchReplay; // 观看回放按钮 (未实现)

        // =========================================================
        // 动画设置
        // =========================================================
        [Header("动画设置")]
        [Tooltip("分数滚动时长 (秒)")]
        public float scoreAnimDuration = 0.52f;

        [Tooltip("评级出现延迟 (秒)")]
        public float rankAppearDelay = 0.05f;

        [Tooltip("整张结算卡片淡入时长（秒）")]
        public float fadeDuration = 0.32f;

        [Tooltip("单项判定统计滚动时长 (秒)")]
        public float statAnimDuration = 0.12f;

        [Tooltip("判定统计间隔 (秒)")]
        public float statDelay = 0.035f;

        [Header("评级动画")]
        [Tooltip("评级显现时长 (秒)")]
        public float rankRevealDuration = 0.24f;

        [Header("全连特效")]
        public GameObject fullComboEffect; // 全连特效对象
        public ParticleSystem fullComboParticles; // 全连粒子效果

        [Header("音效")]
        public AudioClip resultAppearSound; // 结算出现音效
        public AudioClip rankAppearSound; // 评级出现音效
        public AudioClip fullComboSound; // 全连音效
        public AudioSource audioSource; // 音源

        // =========================================================
        // 内部状态
        // =========================================================
        private const float ReadoutsAt = 0.11f;
        private const float BackButtonAt = 0.19f;
        private const float ButtonRevealDuration = 0.19f;
        private const float RankTraceLead = 0.1f;
        private const float RankTraceDuration = 0.2f;

        private GameContext.ScoreReview review;
        private bool deleting;
        private ResultData currentResult; // 当前结算数据
        private Coroutine animationRoutine;
        private ResultScreenView resultView;
        private Vector3 rankRestScale = Vector3.one;
        private const float AdvanceDelay = 5f;
        private float remaining;
        private bool suspended;

        // =========================================================
        // 生命周期
        // =========================================================

        void Awake()
        {
            // 单例模式
            if (Instance == null)
            {
                Instance = this;
            }
            else
            {
                Destroy(gameObject);
                return;
            }

            review = GameContext.Instance?.Review;
            resultView = ResultScreenView.Build(this);
            if (textRank != null)
                rankRestScale = textRank.rectTransform.localScale;
            AutoAttachLocalizedTexts();
        }

        void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += OnLanguageChanged;
        }

        void OnDisable()
        {
            CancelAdvance();
            LocalizationManager.OnLanguageChanged -= OnLanguageChanged;
            if (animationRoutine == null)
                return;

            StopCoroutine(animationRoutine);
            animationRoutine = null;
            CompletePresentation(currentResult);
        }

        private void AutoAttachLocalizedTexts()
        {
            var allTexts = GetComponentsInChildren<TextMeshProUGUI>(true);
            var mapping = new Dictionary<string, string>
            {
                { "RESULT", "ui_result_title" },
                { "Score", "ui_score" },
                { "Accuracy", "ui_accuracy" },
                { "Max Combo", "ui_max_combo" },
                { "Rank", "ui_rank" },
                { "RETRY", "ui_retry" },
                { "Back to Menu", "ui_song_select" }, // 实际跳选歌场景（:701），与 VRPauseMenu 同一映射
                { "Mapper", "ui_mapper" },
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
            resultView?.UpdateAdvance(remaining, AdvanceDelay, true);
            if (animationRoutine == null)
                resultView?.ShowComparison(currentResult);
            if (currentResult != null)
            {
                SetSongInfo(currentResult);
                SetModDisplay(currentResult);
                if (animationRoutine == null)
                    UpdateStatisticsTexts(currentResult);
            }
        }

        private void UpdateStatisticsTexts(ResultData result)
        {
            SetStatistic(textHit300, result.hit300, "ui_hit300");
            SetStatistic(textHit100, result.hit100, "ui_hit100");
            SetStatistic(textHit50, result.hit50, "ui_hit50");
            SetStatistic(textMiss, result.hitMiss, "ui_miss");

            if (textSliderInfo != null && result.totalSliders > 0)
            {
                string sliderTemplate = LocalizationManager.GetText("ui_sliders_info");
                textSliderInfo.text = string.Format(
                    sliderTemplate,
                    result.slidersPerfect,
                    result.totalSliders
                );
            }

            if (textSpinnerBonus != null && result.spinnerBonus > 0)
            {
                string spinnerTemplate = LocalizationManager.GetText("ui_spinner_bonus_text");
                textSpinnerBonus.text = string.Format(spinnerTemplate, result.spinnerBonus);
            }
        }

        private void SetStatistic(TextMeshProUGUI text, int value, string key, float alpha = 1f)
        {
            if (text == null)
                return;

            text.text =
                resultView != null
                    ? value.ToString()
                    : $"{LocalizationManager.GetText(key)}: {value}";
            text.alpha = alpha;
        }

        void Start()
        {
            if (review != null)
            {
                if (buttonRetry != null)
                    buttonRetry.gameObject.SetActive(false);
                if (buttonWatchReplay != null)
                    buttonWatchReplay.gameObject.SetActive(false);
            }
            else if (buttonRetry != null)
            {
                MenuControlSound.Watch(buttonRetry, "Result/Retry");
                buttonRetry.onClick.AddListener(OnRetryClicked);
            }
            if (buttonBackToMenu != null)
            {
                MenuControlSound.Watch(buttonBackToMenu, "Result/Back");
                buttonBackToMenu.onClick.AddListener(OnBackToMenuClicked);
            }
            if (buttonWatchReplay != null)
            {
                MenuControlSound.Button(buttonWatchReplay, MenuCue.Tap, "Result/Replay");
                buttonWatchReplay.onClick.AddListener(OnWatchReplayClicked);
            }

            // 外部可能在 Start 前已经送来正式成绩。
            if (currentResult != null)
                return;

            if (resultPanel != null)
                resultPanel.SetActive(false);

            if (fullComboEffect != null)
                fullComboEffect.SetActive(false);

            if (review != null)
            {
                ShowResult(review.Score.result);
                resultView?.ShowHistory(
                    review.Score,
                    buttonBackToMenu,
                    () => StartCoroutine(DeleteViewedScore())
                );
            }
            else if (GameContext.Instance != null && GameContext.Instance.LastResult != null)
            {
                ShowResult(GameContext.Instance.LastResult);
            }
            else
            {
                Debug.LogWarning("[ResultScreen] GameContext 或 LastResult 为空，无法显示结算");
            }
        }

        // =========================================================
        // 公开接口
        // =========================================================

        /// <summary>
        /// 显示结算界面 (带动画)
        /// </summary>
        /// <param name="result">结算数据</param>
        public void ShowResult(ResultData result)
        {
            if (result == null || !isActiveAndEnabled)
                return;
            if (animationRoutine != null)
                StopCoroutine(animationRoutine);
            currentResult = result;
            resultView?.ShowComparison(null);
            var next = review == null ? GameContext.Instance?.NextSong() : null;
            remaining = resultView != null && result.isAutoPlay && next != null ? AdvanceDelay : 0f;
            resultView?.ShowNext(next, PlayNext, CancelAdvance);
            resultView?.UpdateAdvance(remaining, AdvanceDelay, true);
            if (review == null)
                animationRoutine = StartCoroutine(ShowResultCoroutine(result));
            else
            {
                // 回看直接使用同一张结算页的最终姿态，不再触发计分动画、音效或连播。
                resultPanel.SetActive(true);
                SetSongInfo(result);
                SetModDisplay(result);
                CompletePresentation(result);
            }
        }

        // =========================================================
        // 动画协程
        // =========================================================

        /// <summary>
        /// 显示结算界面的完整动画流程
        /// </summary>
        private IEnumerator ShowResultCoroutine(ResultData result)
        {
            ResetPlaceholders();
            SetSongInfo(result);
            SetModDisplay(result);

            if (fullComboEffect != null)
            {
                if (fullComboParticles != null)
                    fullComboParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                fullComboEffect.SetActive(false);
            }

            SetCombo(result);
            SetMissColor(result.hitMiss);
            SetOpeningPose(0f);
            SetRankPose(0f);
            for (int i = 0; i < 4; i++)
                resultView?.SetJudgementEntrance(i, 0f);
            if (resultPanel != null)
                resultPanel.SetActive(true);

            // 舞台先随黑幕显露，黑幕退去后整张卡片和内容按同一条时间轴入场。
            yield return null;
            float scoreDuration = Mathf.Max(0f, scoreAnimDuration);
            float statsAt = ReadoutsAt + scoreDuration * 0.55f;
            float interval = Mathf.Max(0f, statDelay);
            float statDuration = Mathf.Max(0f, statAnimDuration);
            float statsEnd = statsAt + 3f * interval + statDuration;
            float rankAt =
                Mathf.Max(ReadoutsAt + scoreDuration, statsEnd) + Mathf.Max(0f, rankAppearDelay);
            float rankDuration = Mathf.Max(0f, rankRevealDuration);
            float endAt = Mathf.Max(
                rankAt + Mathf.Max(rankDuration, RankTraceDuration - RankTraceLead),
                BackButtonAt + ButtonRevealDuration,
                fadeDuration
            );
            var values = new[] { result.hit300, result.hit100, result.hit50, result.hitMiss };
            var texts = new[] { textHit300, textHit100, textHit50, textMiss };
            string[] keys = { "ui_hit300", "ui_hit100", "ui_hit50", "ui_miss" };
            double start = -1d;
            bool scoreSettled = false;
            bool rankStarted = false;
            bool completed = false;
            int settledStats = 0;
            while (resultPanel == null || resultPanel.activeInHierarchy)
            {
                if (start < 0d)
                {
                    if (IsSceneTransitioning())
                    {
                        yield return null;
                        continue;
                    }
                    start = Time.unscaledTimeAsDouble;
                    PlaySound(resultAppearSound);
                }

                float elapsed = (float)(Time.unscaledTimeAsDouble - start);
                SetOpeningPose(elapsed);
                if (!scoreSettled && elapsed >= ReadoutsAt)
                {
                    float progress = MenuReveal.EaseOut(Phase(elapsed, ReadoutsAt, scoreDuration));
                    // 末值直接写 long，避免 double 把 long.MaxValue 舍入为 2^63。
                    scoreSettled = progress >= 1f;
                    SetReadouts(
                        scoreSettled
                            ? result.finalScore
                            : (long)(result.finalScore * (double)progress),
                        result.accuracy * progress
                    );
                }

                // 判定列依次抬起，在分数减速时接续，避免轮到下一组前停顿。
                for (int i = settledStats; i < texts.Length; i++)
                {
                    float at = statsAt + i * interval;
                    if (elapsed < at)
                        break;
                    float progress = MenuReveal.EaseOut(Phase(elapsed, at, statDuration));
                    resultView?.SetJudgementEntrance(i, progress);
                    SetStatistic(
                        texts[i],
                        progress >= 1f ? values[i] : (int)(values[i] * (double)progress),
                        keys[i],
                        resultView != null ? 1f : progress
                    );
                    if (progress >= 1f)
                        settledStats++;
                }

                resultView?.SetRankTrace(
                    MenuReveal.EaseOut(Phase(elapsed, rankAt - RankTraceLead, RankTraceDuration))
                );
                if (elapsed >= rankAt && textRank != null)
                {
                    if (!rankStarted)
                    {
                        rankStarted = true;
                        SetRank(result.rank);
                        StageLightingSystem.Instance?.Atrium.RevealRank(
                            ResultData.GetRankColor(result.rank)
                        );
                        PlaySound(rankAppearSound);
                    }
                    SetRankPose(MenuReveal.EaseOut(Phase(elapsed, rankAt, rankDuration)));
                }

                if (elapsed >= endAt)
                {
                    completed = true;
                    break;
                }
                yield return null;
            }

            CompletePresentation(result);
            animationRoutine = null;
            if (completed && result.isFullCombo && fullComboEffect != null)
            {
                fullComboEffect.SetActive(true);
                if (fullComboParticles != null)
                    fullComboParticles.Play();
                PlaySound(fullComboSound);
            }
        }

        private static bool IsSceneTransitioning() =>
            VRSceneTransitionManager.Instance != null
            && VRSceneTransitionManager.Instance.IsTransitioning;

        private static float Phase(float elapsed, float at, float duration) =>
            elapsed < at ? 0f
            : duration > 0f ? Mathf.Clamp01((elapsed - at) / duration)
            : 1f;

        private void SetOpeningPose(float elapsed)
        {
            if (canvasGroup != null)
                canvasGroup.alpha = Mathf.SmoothStep(0f, 1f, Phase(elapsed, 0f, fadeDuration));

            resultView?.SetOpening(
                Mathf.SmoothStep(0f, 1f, Phase(elapsed, 0f, 0.24f)),
                MenuReveal.EaseOut(Phase(elapsed, 0.035f, 0.26f)),
                MenuReveal.EaseOut(Phase(elapsed, ReadoutsAt, 0.24f)),
                Mathf.SmoothStep(0f, 1f, Phase(elapsed, 0.15f, ButtonRevealDuration)),
                Mathf.SmoothStep(0f, 1f, Phase(elapsed, BackButtonAt, ButtonRevealDuration))
            );
        }

        private void CompletePresentation(ResultData result)
        {
            if (canvasGroup != null)
                canvasGroup.alpha = 1f;
            resultView?.CompleteEntrance();
            resultView?.ShowComparison(result);
            SetReadouts(result.finalScore, result.accuracy);
            SetCombo(result);
            SetRank(result.rank);
            SetRankPose(1f);
            SetMissColor(result.hitMiss);
            // 入场时可能切换语言，额外统计用当前语言在收尾时更新。
            UpdateStatisticsTexts(result);
        }

        /// <summary>
        /// 清空上一局的滚动读数，等待各列入场。
        /// </summary>
        private void ResetPlaceholders()
        {
            // 清空分数相关
            if (textScore != null)
                textScore.text = "";

            if (textAccuracy != null)
                textAccuracy.text = "";

            if (textRank != null)
                textRank.text = "";

            // 清空判定统计
            if (textHit300 != null)
                textHit300.text = "";
            if (textHit100 != null)
                textHit100.text = "";
            if (textHit50 != null)
                textHit50.text = "";
            if (textMiss != null)
                textMiss.text = "";

            // 清空滑条和转盘信息
            if (textSliderInfo != null)
                textSliderInfo.text = "";
            if (textSpinnerBonus != null)
                textSpinnerBonus.text = "";
        }

        private void SetCombo(ResultData result)
        {
            if (textMaxCombo == null)
                return;

            textMaxCombo.text = $"{result.maxCombo}x";
            textMaxCombo.color = result.isFullCombo
                ? MainMenuStyle.Amber
                : MainMenuStyle.Foreground;
        }

        private void SetReadouts(long score, double accuracy)
        {
            if (textScore != null)
                textScore.text = ResultScreenView.FormatScore(score);
            if (textAccuracy != null)
                textAccuracy.text =
                    (accuracy * 100).ToString(
                        "F2",
                        System.Globalization.CultureInfo.InvariantCulture
                    ) + "%";
        }

        private void SetMissColor(int count)
        {
            if (textMiss != null)
                textMiss.color = count > 0 ? ResultScreenView.MissColor : MainMenuStyle.Foreground;
        }

        private void SetRankPose(float progress)
        {
            resultView?.SetFullCombo(currentResult, progress);
            if (textRank == null)
                return;

            textRank.alpha = progress;
            textRank.rectTransform.localScale = rankRestScale * Mathf.Lerp(0.95f, 1f, progress);
        }

        private void SetRank(string rank)
        {
            if (textRank == null)
                return;

            textRank.text = rank;
            textRank.color = Color.Lerp(
                ResultData.GetRankColor(rank),
                MainMenuStyle.Foreground,
                0.25f
            );
        }

        // =========================================================
        // 辅助方法
        // =========================================================

        /// <summary>
        /// 设置歌曲信息
        /// </summary>
        private void SetSongInfo(ResultData result)
        {
            bool useOriginalLanguage = false;
            if (SettingsManager.Instance != null && SettingsManager.Instance.Settings != null)
                useOriginalLanguage = SettingsManager.Instance.Settings.displayOriginalLanguage;

            // Inspector 未绑定时自动查找子对象
            if (textTitle == null)
                textTitle = FindChildText("Title", "SongTitle");
            if (textArtist == null)
                textArtist = FindChildText("Artist", "SongArtist");
            if (textDifficulty == null)
                textDifficulty = FindChildText("Difficulty", "Version");
            if (textMapper == null)
                textMapper = FindChildText("Mapper", "Creator");

            string title = result.GetDisplayTitle(useOriginalLanguage);
            string artist = result.GetDisplayArtist(useOriginalLanguage);

            if (textTitle != null)
            {
                ApplyCJKFont(textTitle);
                // 应用 Quote 样式 (TMP 样式表定义: <i><size=75%><margin=10%>)
                string titleText = title ?? LocalizationManager.GetText("ui_unknown_title");
                textTitle.text =
                    resultView != null
                        ? titleText
                        : $"<i><size=75%><margin=10%>{titleText}</i></size></margin>";
                ApplySingleLineStyle(textTitle);
            }
            else
                Debug.LogWarning("[Result] textTitle 未绑定且未找到子对象, 歌名无法显示");

            if (textArtist != null)
            {
                ApplyCJKFont(textArtist);
                string artistText = artist ?? LocalizationManager.GetText("ui_unknown_artist");
                textArtist.text =
                    resultView != null
                        ? artistText
                        : $"<i><size=75%><margin=10%>{artistText}</i></size></margin>";
                ApplySingleLineStyle(textArtist);
            }

            if (textDifficulty != null)
            {
                ApplyCJKFont(textDifficulty);
                string diffName = string.IsNullOrEmpty(result.difficultyName)
                    ? LocalizationManager.GetText("ui_normal")
                    : result.difficultyName;
                textDifficulty.text = $"[{diffName}]";
                ApplySingleLineStyle(textDifficulty);
            }

            if (textMapper != null)
            {
                ApplyCJKFont(textMapper);
                string mapperName = string.IsNullOrEmpty(result.mapperName)
                    ? LocalizationManager.GetText("ui_unknown_mapper")
                    : result.mapperName;
                string mappedByTemplate = LocalizationManager.GetText("ui_mapped_by");
                textMapper.text = string.Format(mappedByTemplate, mapperName);
                ApplySingleLineStyle(textMapper);
            }

            Debug.Log(
                $"[Result] 歌曲信息: title={title}, artist={artist}, diff={result.difficultyName}"
            );
        }

        /// <summary>
        /// 歌曲信息行统一单行样式：禁用换行（长文本不再折行）、超宽省略号截断、宽度铺满结算面板（左右留边）
        /// </summary>
        void ApplySingleLineStyle(TextMeshProUGUI tmp)
        {
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;

            var rt = tmp.rectTransform;
            if (resultView != null)
            {
                // 新布局有各自的列宽，语言刷新不得重新铺成旧版全宽。
                rt.sizeDelta = new Vector2(
                    rt.sizeDelta.x,
                    Mathf.Max(rt.sizeDelta.y, tmp.fontSize * 1.6f + 4)
                );
                return;
            }
            var panelRt = rt.parent as RectTransform;
            // 面板为全拉伸矩形，宽度 = 画布宽；留 80 边距，布局异常时兜底 1120
            float width = panelRt != null ? panelRt.rect.width - 80f : 1120f;
            if (width < 200f)
                width = 1120f;

            // TMP 省略号模式要求"单行行高"能放进矩形（CJK 字体行高约 1.55×字号），
            // 行高不足时 TMP 判定整行放不下会直接不渲染（实测 22 号字在 30 高矩形下为空）。
            // 保证最小高度；文本垂直居中，加高不改变视觉位置。
            float minH = tmp.fontSize * 1.6f + 4f;
            float h = Mathf.Max(rt.sizeDelta.y, minH);
            rt.sizeDelta = new Vector2(width, h);
        }

        TextMeshProUGUI FindChildText(params string[] names)
        {
            var allTexts = GetComponentsInChildren<TextMeshProUGUI>(true);
            foreach (var text in allTexts)
            {
                string goName = text.gameObject.name;
                foreach (var name in names)
                {
                    if (goName.Contains(name))
                        return text;
                }
            }
            return null;
        }

        // =========================================================
        //  字体: 歌名/艺术家使用 CJK 字体 (SourceHanSansSC, 支持中日韩)
        // =========================================================

        static TMP_FontAsset _cjkFont;

        void ApplyCJKFont(TMP_Text tmpText)
        {
            if (tmpText == null)
                return;

            if (_cjkFont == null)
            {
                _cjkFont = Resources.Load<TMP_FontAsset>(
                    "Fonts & Materials/SourceHanSansSC-Regular SDF"
                );
                if (_cjkFont == null)
                    _cjkFont = Resources.Load<TMP_FontAsset>("SourceHanSansSC-Regular SDF");
                if (_cjkFont == null)
                {
                    foreach (var font in Resources.LoadAll<TMP_FontAsset>(""))
                    {
                        if (font.HasCharacter('\u65E5'))
                        {
                            _cjkFont = font;
                            break;
                        }
                    }
                }
                if (_cjkFont != null)
                    Debug.Log($"[Result] CJK 字体: {_cjkFont.name}");
                else
                    Debug.LogWarning("[Result] 未找到 CJK 字体");
            }

            if (_cjkFont != null)
                tmpText.font = _cjkFont;
        }

        /// <summary>
        /// 设置 Mod 显示
        /// </summary>
        private void SetModDisplay(ResultData result)
        {
            if (textMods != null)
            {
                if (string.IsNullOrEmpty(result.modString))
                {
                    textMods.gameObject.SetActive(false);
                }
                else
                {
                    textMods.gameObject.SetActive(true);
                    textMods.text = LocalizationManager.FormatModStatus(
                        result.modString,
                        result.isAutoPlay,
                        result.scoreMultiplier
                    );
                }
            }
        }

        /// <summary>
        /// 播放音效
        /// </summary>
        private void PlaySound(AudioClip clip)
        {
            if (clip != null && audioSource != null)
            {
                audioSource.PlayOneShot(clip);
            }
        }

        // =========================================================
        // 按钮事件
        // =========================================================

        private void OnApplicationPause(bool paused) => suspended = paused;

        // 转场黑幕退去后再计时，应用失焦或暂停期间保留取消时间。
        private void LateUpdate()
        {
            resultView?.CheckPendingComparison();
            if (
                suspended
                || IsSceneTransitioning()
                || (!Application.isFocused && !Application.isBatchMode)
                || resultPanel == null
                || !resultPanel.activeInHierarchy
            )
                return;
            resultView?.UpdateRecordLight(Time.unscaledDeltaTime);
            if (remaining <= 0)
                return;
            remaining = Mathf.Max(0f, remaining - Mathf.Min(Time.unscaledDeltaTime, .25f));
            if (remaining <= 0f)
                StartNextSong(false);
            else
                resultView.UpdateAdvance(remaining, AdvanceDelay);
        }

        private void CancelAdvance()
        {
            if (remaining <= 0)
                return;
            remaining = 0;
            resultView?.UpdateAdvance(0, AdvanceDelay);
        }

        private void PlayNext() => StartNextSong(true);

        // 自动连播静默前进，手点下一首保留确认音。
        private void StartNextSong(bool confirm)
        {
            var context = GameContext.Instance;
            var transition = VRSceneTransitionManager.Instance;
            if (context == null || transition == null || transition.IsTransitioning)
                return;
            remaining = 0f;
            var next = context.NextSong();
            if (next == null)
            {
                resultView?.ShowNext(null, null, null);
                return;
            }
            if (confirm)
                MenuSounds.Play(MenuCue.Confirm, "Result/Next");
            MusicManager.Instance?.FadeOutAndDestroy(
                transition.isActiveAndEnabled ? transition.fadeDuration : 0f
            );
            context.SelectForPlay(next);
            transition.TransitionToScene(context.GameSceneName);
        }

        private IEnumerator DeleteViewedScore()
        {
            if (review == null || deleting || IsSceneTransitioning())
                yield break;
            deleting = true;
            var operation = LocalScoreStore.Current.Delete(review.Board, review.Score.id);
            while (!operation.IsCompleted)
                yield return null;
            deleting = false;
            if (operation.Result == null)
            {
                resultView.ShowDeleteError();
                yield break;
            }
            OnBackToMenuClicked();
        }

        /// <summary>重试按钮点击：停止音乐，重新游玩同一张谱面。</summary>
        private void OnRetryClicked()
        {
            if (review != null || IsSceneTransitioning())
                return;

            // 停止跨场景音乐
            if (MusicManager.Instance != null)
            {
                MusicManager.Instance.StopAndDestroy();
            }

            if (GameContext.Instance != null)
            {
                MenuSounds.Play(MenuCue.Confirm, "Result/Retry");
                // 恢复谱面路径，标记为重试
                GameContext.Instance.SelectedBeatmapPath = GameContext.Instance.CurrentBeatmapPath;
                GameContext.Instance.ShouldRetry = true;

                // 跳转到游戏场景
                VRSceneTransitionManager.Instance.TransitionToScene(
                    GameContext.Instance.GameSceneName
                );
            }
        }

        /// <summary>
        /// 返回菜单按钮点击：停止音乐，清除数据，返回选歌界面
        /// </summary>
        private void OnBackToMenuClicked()
        {
            if (deleting || IsSceneTransitioning())
                return;

            MenuSounds.Play(MenuCue.Back, "Result/Back");
            // 停止跨场景音乐
            if (MusicManager.Instance != null)
            {
                MusicManager.Instance.StopAndDestroy();
            }

            if (GameContext.Instance != null)
            {
                // 清除结算数据
                if (review == null)
                {
                    // 可以在落盘前返回。榜单读取排在保存之后，成功后再按单局 ID 标记。
                    GameContext.Instance.RecentScore = currentResult?.localScore;
                    GameContext.Instance.ClearResult();
                    GameContext.Instance.ShouldRetry = false;
                }

                // 跳转到菜单场景
                VRSceneTransitionManager.Instance.TransitionToScene(
                    GameContext.Instance.SongSelectSceneName
                );
            }
            else
            {
                VRSceneTransitionManager.Instance.TransitionToScene("SongSelectScene");
            }
        }

        /// <summary>
        /// 观看回放按钮点击 (未实现)
        /// </summary>
        private void OnWatchReplayClicked()
        {
            Debug.Log("[Result] Replay feature not implemented yet");
        }
    }
}
