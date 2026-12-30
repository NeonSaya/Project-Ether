using System;
using System.IO;
using OsuVR.Storyboard;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>结算的布局与入场姿态，时间轴及成绩由控制器驱动。</summary>
    internal sealed class ResultScreenView
    {
        internal static readonly Color MissColor = new Color32(232, 112, 135, 255);

        private readonly CanvasGroup songInfo;
        private readonly CanvasGroup scoreWell;
        private readonly CanvasGroup headerSeam;
        private readonly CanvasGroup readouts;
        private readonly CanvasGroup rankRule;
        private readonly CanvasGroup[] judgements = new CanvasGroup[4];
        private readonly CanvasGroup retryButton;
        private readonly CanvasGroup backButton;
        private readonly RectTransform resultPanel;
        private RectTransform nextPanel;
        private TextMeshProUGUI nextTitle;
        private TextMeshProUGUI nextDifficulty;
        private TextMeshProUGUI nextLabel;
        private Button nextButton;
        private Button cancelButton;
        private RectTransform timer;
        private int shownSeconds = -1;
        private bool useDefaultDifficulty;
        private TextMeshProUGUI comparison;
        private TextMeshProUGUI scoreDelta;
        private ResultData pendingComparison;
        private readonly TextMeshProUGUI fullCombo;
        private LocalScoreStore.Comparison litRecord;
        private float lightTime = -1f;

        internal static ResultScreenView Build(ResultScreenController owner)
        {
            var panel =
                owner.resultPanel != null ? owner.resultPanel.GetComponent<RectTransform>() : null;
            return panel != null ? new ResultScreenView(owner, panel) : null;
        }

        private ResultScreenView(ResultScreenController owner, RectTransform panel)
        {
            resultPanel = panel;
            if (owner.TryGetComponent<Canvas>(out var canvas))
                canvas.transform.localPosition = new Vector3(0f, MenuPageStyle.HallHeight, 2.25f);
            // 保留原有 85% 展示比例，入场时画布尺寸固定。
            panel.localScale *= 0.85f;
            var image = panel.GetComponent<Image>();
            if (image != null)
                image.color = Color.clear;
            var backgroundRect = MenuPageStyle.Rect(panel, "ResultBackground", 0, 0, 1200, 600);
            var background = backgroundRect.gameObject.AddComponent<SongSelectionBackground>();
            background.Build();
            background.ConfigureTint(
                new Color(0.075f, 0.066f, 0.12f),
                new Color(0.29f, 0.27f, 0.37f)
            );
            var context = GameContext.Instance;
            background.SetPath(FindBackground(context?.Review?.Map ?? context?.CurrentBeatmapPath));
            var well = MenuPageStyle.Rect(panel, "ScoreWell", 45, 177, 655, 309);
            well.SetSiblingIndex(1);
            SongSelectionStyle.Fill(well, new Color32(18, 15, 27, 108));
            scoreWell = DisplayGroup(well);

            // 歌名独占顶部约 75% 宽度，其余信息止于 x=688，保留右侧背景展示区。
            var info = Layer(panel, "ResultSongInfo");
            songInfo = DisplayGroup(info);
            Place(info, owner.textTitle, 56, 22, 900, 54, 30);
            Place(
                info,
                owner.textArtist,
                56,
                76,
                context?.Review == null ? 632 : 354,
                32,
                17,
                MainMenuStyle.Muted
            );
            Place(info, owner.textDifficulty, 56, 107, 632, 32, 17, MainMenuStyle.Cyan);
            Place(
                info,
                owner.textMapper,
                56,
                139,
                context?.Review == null ? 632 : 354,
                30,
                16,
                MainMenuStyle.Muted
            );
            var header = MenuPageStyle.Rect(panel, "ResultHeader", 56, 176, 632, 1);
            MainMenuStyle.HeaderSeam(header, 0, 0, 0.34f, MainMenuStyle.Rule);
            // 保留共用线段的形状，整条接缝统一跟随结算时间轴。
            var tailReveal = header.GetComponentInChildren<MenuReveal>(true);
            if (tailReveal != null)
                tailReveal.enabled = false;
            headerSeam = DisplayGroup(header);

            var metrics = Layer(panel, "ResultReadouts");
            readouts = DisplayGroup(metrics);
            Caption(metrics, "RankLabel", "ui_rank", 56, 184, 144, 28, 15);
            fullCombo = MenuPageStyle.Label(
                metrics,
                "FullComboMark",
                LocalizationManager.GetText("ui_full_combo_short"),
                null,
                202,
                184,
                54,
                28,
                18
            );
            StyleNumber(fullCombo, 18);
            fullCombo.alignment = TextAlignmentOptions.MidlineRight;
            fullCombo.color = MainMenuStyle.Amber;
            fullCombo.gameObject.SetActive(false);
            Place(
                panel,
                owner.textRank,
                56,
                205,
                200,
                170,
                142,
                alignment: TextAlignmentOptions.Center,
                numbers: true
            );
            Line(metrics, "RankDivider", 278, 199, MainMenuStyle.LineThickness, 159);
            var rose = MainMenuStyle.Rose;
            rose.a = 0.55f;
            rankRule = DisplayGroup(
                MainMenuStyle.Stroke(panel, 56, 380, 132, 380, rose).rectTransform
            );
            Caption(metrics, "ScoreLabel", "ui_score", 286, 184, 104, 28, 15);
            if (owner.textMods == null)
                owner.textMods = SongSelectionStyle.Label(
                    metrics,
                    "ResultMods",
                    MenuPageStyle.Font,
                    14
                );
            Place(
                metrics,
                owner.textMods,
                390,
                184,
                298,
                28,
                14,
                MainMenuStyle.Cyan,
                TextAlignmentOptions.MidlineRight
            );
            Place(metrics, owner.textScore, 280, 210, 408, 94, 70, numbers: true);
            Caption(metrics, "AccuracyLabel", "ui_accuracy", 286, 307, 182, 28, 15);
            Place(metrics, owner.textAccuracy, 286, 333, 182, 48, 29, numbers: true);
            Line(metrics, "MetricDivider", 479, 307, 1, 65);
            Caption(metrics, "ComboLabel", "ui_max_combo", 500, 307, 188, 28, 15);
            Place(metrics, owner.textMaxCombo, 500, 333, 188, 48, 29, numbers: true);

            Line(metrics, "StatisticsDivider", 56, 394, 632, 1);
            var values = new[]
            {
                owner.textHit300,
                owner.textHit100,
                owner.textHit50,
                owner.textMiss,
            };
            string[] keys = { "ui_hit300", "ui_hit100", "ui_hit50", "ui_miss" };
            Color[] colors =
            {
                MainMenuStyle.Cyan,
                new Color32(150, 211, 182, 255),
                MainMenuStyle.Amber,
                MissColor,
            };
            for (int i = 0; i < values.Length; i++)
            {
                var cell = Layer(panel, $"ResultJudgement_{i}");
                judgements[i] = DisplayGroup(cell);
                var label = Caption(
                    cell,
                    $"JudgementLabel_{i}",
                    keys[i],
                    56 + i * 158,
                    404,
                    158,
                    28,
                    14
                );
                label.color = colors[i];
                label.alignment = TextAlignmentOptions.Center;
                Place(
                    cell,
                    values[i],
                    56 + i * 158,
                    432,
                    158,
                    48,
                    28,
                    alignment: TextAlignmentOptions.Center,
                    numbers: true
                );
                if (i > 0)
                    Line(cell, $"JudgementDivider_{i}", 56 + i * 158, 414, 1, 60);
            }
            if (context?.Review == null)
            {
                retryButton = Button(owner.buttonRetry, "ui_retry", 56, 300, retry: true);
                backButton = Button(
                    owner.buttonBackToMenu,
                    "ui_song_select",
                    372,
                    316,
                    retry: false
                );
            }
            else
            {
                backButton = Button(
                    owner.buttonBackToMenu,
                    "ui_song_select",
                    56,
                    316,
                    retry: false
                );
                MainMenuStyle.StyleAction(
                    owner.buttonBackToMenu,
                    MainMenuStyle.SelectedSurface,
                    MainMenuStyle.Cyan,
                    cutLeft: true
                );
                owner.buttonBackToMenu.GetComponentInChildren<TextMeshProUGUI>(true).color =
                    MainMenuStyle.Cyan;
            }
        }

        private TextMeshProUGUI deletionStatus;
        private Button cancelDelete;

        internal void ShowHistory(
            LocalScoreStore.Entry entry,
            Button back,
            UnityEngine.Events.UnityAction delete
        )
        {
            var header = songInfo.transform;
            var name = ScoreDialog.Label(
                header,
                "RecordedPlayer",
                422,
                76,
                266,
                32,
                17,
                TextAlignmentOptions.MidlineRight
            );
            name.text = entry.player;
            name.color = MainMenuStyle.Cyan;
            var date = ScoreDialog.Label(
                header,
                "RecordedDate",
                422,
                139,
                266,
                30,
                16,
                TextAlignmentOptions.MidlineRight
            );
            StyleNumber(date, 16);
            date.text = entry.Date;
            date.color = Color.Lerp(MainMenuStyle.Muted, MainMenuStyle.Foreground, 0.55f);
            // 历史视图亮图区域给日期补局部深紫底衬，保持现有排版与左右主操作不动。
            if (!string.IsNullOrWhiteSpace(entry.Date))
            {
                date.ForceMeshUpdate(true);
                float dateWidth = Mathf.Clamp(date.preferredWidth + 20f, 96f, 274f);
                var dateShade = MenuPageStyle.Rect(
                    header,
                    "RecordedDateShade",
                    696f - dateWidth,
                    140f,
                    dateWidth,
                    28f
                );
                dateShade.SetSiblingIndex(date.transform.GetSiblingIndex());
                SongSelectionStyle.Fill(dateShade, new Color32(18, 15, 27, 196));
            }
            var erase = ScoreDialog.Action(
                resultPanel,
                "DeleteScore",
                "ui_score_delete",
                null,
                388,
                509,
                300,
                MenuCue.Reset
            );
            SongSelectionStyle.Place((RectTransform)erase.transform, 388, 509, 300, 58);
            var eraseLabel = erase.GetComponentInChildren<TextMeshProUGUI>();
            eraseLabel.color = MainMenuStyle.Rose;
            eraseLabel.fontSizeMax = 20;
            eraseLabel.fontSize = 20;
            MenuPageStyle.Stretch(erase.GetComponentInChildren<TextMeshProUGUI>().rectTransform);
            var choice = MenuPageStyle.Rect(resultPanel, "DeleteConfirmation", 56, 509, 632, 58);
            deletionStatus = ScoreDialog.Label(
                choice,
                "Warning",
                158,
                0,
                316,
                58,
                16,
                TextAlignmentOptions.Center
            );
            deletionStatus.color = MainMenuStyle.Rose;
            var confirm = ScoreDialog.DeleteAction(
                choice,
                "ConfirmDeleteScore",
                "ui_score_confirm_delete",
                null,
                0,
                7,
                150,
                MenuCue.Reset
            );
            cancelDelete = ScoreDialog.Action(
                choice,
                "CancelDelete",
                "ui_playlist_cancel",
                () =>
                {
                    choice.gameObject.SetActive(false);
                    erase.gameObject.SetActive(true);
                    back.gameObject.SetActive(true);
                },
                482,
                7,
                150,
                MenuCue.Back
            );
            confirm.onClick.AddListener(() =>
            {
                if (!confirm.IsInteractable() || !confirm.isActiveAndEnabled)
                    return;
                cancelDelete.interactable = confirm.interactable = false;
                delete();
            });
            choice.gameObject.SetActive(false);
            erase.onClick.AddListener(() =>
            {
                if (
                    VRSceneTransitionManager.Instance != null
                    && VRSceneTransitionManager.Instance.IsTransitioning
                )
                    return;
                erase.gameObject.SetActive(false);
                back.gameObject.SetActive(false);
                deletionStatus.text = LocalizationManager.GetText("ui_score_confirm");
                confirm.interactable = true;
                choice.gameObject.SetActive(true);
                confirm.BeginConfirmation();
            });
        }

        internal void ShowDeleteError()
        {
            deletionStatus.text = LocalizationManager.GetText("ui_score_delete_error");
            cancelDelete.interactable = true;
        }

        internal void SetFullCombo(ResultData result, float progress)
        {
            bool visible =
                result != null && result.isFullCombo && !result.isAutoPlay && result.maxCombo > 0;
            fullCombo.gameObject.SetActive(visible);
            if (visible)
                fullCombo.alpha = progress;
        }

        internal void CheckPendingComparison()
        {
            if (pendingComparison != null && pendingComparison.localScore.IsCompleted)
                ShowComparison(pendingComparison);
        }

        internal void ShowComparison(ResultData result)
        {
            pendingComparison = null;
            if (comparison != null)
                comparison.transform.parent.gameObject.SetActive(false);
            if (result == null || result.isAutoPlay || result.localScore == null)
                return;
            if (!result.localScore.IsCompleted)
            {
                pendingComparison = result;
                return;
            }
            if (comparison == null)
            {
                var strip = MenuPageStyle.Rect(resultPanel, "ScoreComparison", 710, 232, 382, 56);
                SongSelectionStyle.Fill(strip, new Color32(18, 15, 27, 199));
                comparison = SongSelectionStyle.Label(
                    strip,
                    "ScoreDifference",
                    MenuPageStyle.Font,
                    22
                );
                SongSelectionStyle.Place(comparison.rectTransform, 16, 0, 350, 56);
                comparison.enableAutoSizing = true;
                comparison.fontSizeMin = 16;
                comparison.fontSizeMax = 22;
                scoreDelta = ScoreDialog.Label(
                    strip,
                    "ScoreDelta",
                    206,
                    0,
                    160,
                    56,
                    25,
                    TextAlignmentOptions.MidlineRight
                );
                StyleNumber(scoreDelta, 25);
                MenuReveal.Fade(strip, duration: .2f);
            }
            var outcome = result.localScore.Result;
            long? delta = outcome?.Difference;
            string key =
                outcome == null ? "ui_score_unsaved"
                : !delta.HasValue ? "ui_score_first"
                : delta > 0 ? "ui_score_record"
                : delta == 0 ? "ui_score_tie"
                : "ui_score_gap";
            bool hasDelta = delta.HasValue && delta.Value != 0;
            comparison.rectTransform.sizeDelta = new Vector2(hasDelta ? 186 : 350, 56);
            comparison.text = LocalizationManager.GetText(key);
            scoreDelta.text = hasDelta
                ? delta.Value.ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture)
                : "";
            scoreDelta.color = delta > 0 ? MainMenuStyle.Amber : MainMenuStyle.Cyan;
            comparison.color =
                outcome == null ? MainMenuStyle.Rose
                : delta > 0 ? MainMenuStyle.Amber
                : MainMenuStyle.Cyan;
            comparison.transform.parent.gameObject.SetActive(true);
            if (delta > 0 && litRecord != outcome)
            {
                litRecord = outcome;
                lightTime = 0;
            }
            else if (delta.GetValueOrDefault() <= 0)
                lightTime = -1;
        }

        // 只在创纪录时给分差的金色字形扫过一次暖光，不改变背景、字号和入场节奏。
        internal void UpdateRecordLight(float deltaTime)
        {
            if (lightTime < 0 || scoreDelta == null || !scoreDelta.isActiveAndEnabled)
                return;
            lightTime += Mathf.Min(deltaTime, .05f);
            const float duration = .72f;
            var info = scoreDelta.textInfo;
            if (info.characterCount == 0)
            {
                if (lightTime >= duration)
                    lightTime = -1;
                return;
            }
            var first = info.characterInfo[0].bottomLeft.x;
            var last = info.characterInfo[info.characterCount - 1].topRight.x;
            const float radius = 25f;
            float center = Mathf.Lerp(first - radius, last + radius, lightTime / duration);
            Color32 gold = scoreDelta.color;
            for (int i = 0; i < info.characterCount; i++)
            {
                var c = info.characterInfo[i];
                if (!c.isVisible)
                    continue;
                var mesh = info.meshInfo[c.materialReferenceIndex];
                for (int j = c.vertexIndex; j < c.vertexIndex + 4; j++)
                {
                    float gain = Mathf.Clamp01(
                        1f - Mathf.Abs(mesh.vertices[j].x - center) / radius
                    );
                    mesh.colors32[j] =
                        lightTime >= duration
                            ? gold
                            : Color32.Lerp(gold, new Color32(255, 248, 205, gold.a), gain);
                }
            }
            scoreDelta.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
            if (lightTime >= duration)
                lightTime = -1;
        }

        internal void ShowNext(
            BeatmapMetadata map,
            UnityEngine.Events.UnityAction play,
            UnityEngine.Events.UnityAction cancel
        )
        {
            if (map == null)
            {
                if (nextPanel != null)
                    nextPanel.gameObject.SetActive(false);
                return;
            }
            if (nextPanel == null)
            {
                // 标题向上扩一行，保留下方倒计时、下一首和取消按钮的原位置。
                nextPanel = MenuPageStyle.Rect(resultPanel, "NextSongPanel", 710, 417, 434, 150);
                var strip = MenuPageStyle.Rect(nextPanel, "NextSongStrip", 0, 0, 434, 82);
                SongSelectionStyle.Fill(strip, new Color32(18, 15, 27, 182));
                nextTitle = NextLine(strip, "NextSongTitle", 0);
                nextDifficulty = NextLine(strip, "NextSongDifficulty", 39);
                nextDifficulty.color = MainMenuStyle.Cyan;
                nextButton = SongSelectionStyle.Button(
                    nextPanel,
                    "PlaylistNext",
                    "",
                    MenuPageStyle.Font,
                    play,
                    0,
                    92,
                    434,
                    58,
                    20,
                    MenuCue.None
                );
                nextLabel = nextButton.GetComponentInChildren<TextMeshProUGUI>(true);
                MenuPageStyle.Stretch(nextLabel.rectTransform);
                MainMenuStyle.StyleAction(
                    nextButton,
                    MainMenuStyle.SelectedSurface,
                    MainMenuStyle.Cyan
                );
                cancelButton = SongSelectionStyle.Button(
                    nextPanel,
                    "CancelAutoNext",
                    "",
                    MenuPageStyle.Font,
                    cancel,
                    260,
                    92,
                    174,
                    58,
                    17,
                    MenuCue.Back
                );
                cancelButton
                    .GetComponentInChildren<TextMeshProUGUI>(true)
                    .gameObject.AddComponent<LocalizedText>()
                    .SetKey("ui_playlist_cancel_auto");
                timer = MenuPageStyle.Rect(strip, "AdvanceTime", 0, 80, 434, 2);
                SongSelectionStyle.Fill(timer, MainMenuStyle.Cyan);
            }
            bool original = SettingsManager.Instance?.Settings?.displayOriginalLanguage ?? false;
            nextTitle.text = map.GetDisplayTitle(original);
            useDefaultDifficulty = string.IsNullOrWhiteSpace(map.Version);
            nextDifficulty.text = useDefaultDifficulty
                ? LocalizationManager.GetText("ui_normal")
                : map.Version;
            nextPanel.gameObject.SetActive(true);
        }

        private static TextMeshProUGUI NextLine(RectTransform strip, string name, float top)
        {
            var line = SongSelectionStyle.Label(strip, name, MenuPageStyle.Font, 18);
            SongSelectionStyle.Place(line.rectTransform, 14, top, 406, 38);
            line.enableAutoSizing = true;
            line.fontSizeMin = 14;
            line.fontSizeMax = 18;
            return line;
        }

        internal void UpdateAdvance(float remaining, float duration, bool force = false)
        {
            if (nextPanel == null || !nextPanel.gameObject.activeSelf)
                return;
            int seconds = Mathf.CeilToInt(remaining);
            timer.localScale = new Vector3(remaining / duration, 1f, 1f);
            if (!force && shownSeconds == seconds)
                return;
            if (force && useDefaultDifficulty)
                nextDifficulty.text = LocalizationManager.GetText("ui_normal");
            shownSeconds = seconds;
            bool auto = seconds > 0;
            cancelButton.gameObject.SetActive(auto);
            ((RectTransform)nextButton.transform).sizeDelta = new Vector2(auto ? 248 : 434, 58);
            nextLabel.text =
                LocalizationManager.GetText("ui_playlist_next") + (auto ? $"   ·   {seconds}" : "");
        }

        internal void SetOpening(float title, float seam, float score, float retry, float back)
        {
            scoreWell.alpha = Mathf.Lerp(0.3f, 1f, title);
            Lift(songInfo, title, 8f, initialAlpha: 0.32f);
            Trace(headerSeam, seam);
            Lift(readouts, score, 9f);
            // 动画只改按钮透明度，保持整块矩形在原位，射线和导航照常生效。
            if (retryButton != null)
                retryButton.alpha = Mathf.Lerp(0.3f, 1f, retry);
            if (backButton != null)
                backButton.alpha = Mathf.Lerp(0.3f, 1f, back);
        }

        internal void SetJudgementEntrance(int index, float progress) =>
            Lift(judgements[index], progress, 5f);

        internal void SetRankTrace(float progress) => Trace(rankRule, progress);

        internal void CompleteEntrance()
        {
            SetOpening(1f, 1f, 1f, 1f, 1f);
            for (int i = 0; i < judgements.Length; i++)
                SetJudgementEntrance(i, 1f);
            SetRankTrace(1f);
        }

        private static RectTransform Layer(RectTransform panel, string name)
        {
            // 与面板共用坐标和尺度，子项的锚点与最终布局不变。
            var layer = MenuPageStyle.Rect(panel, name, 0, 0, 0, 0);
            MenuPageStyle.Stretch(layer);
            return layer;
        }

        private static CanvasGroup DisplayGroup(RectTransform rect)
        {
            var group = rect.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            return group;
        }

        private static void Lift(
            CanvasGroup group,
            float progress,
            float distance,
            float initialAlpha = 0f
        )
        {
            group.alpha = Mathf.Lerp(initialAlpha, 1f, progress);
            ((RectTransform)group.transform).anchoredPosition = new Vector2(
                0,
                -distance * (1f - progress)
            );
        }

        private static void Trace(CanvasGroup group, float progress)
        {
            group.alpha = progress;
            group.transform.localScale = new Vector3(Mathf.Lerp(0.12f, 1f, progress), 1, 1);
        }

        private static void Place(
            RectTransform layer,
            TextMeshProUGUI text,
            float x,
            float y,
            float width,
            float height,
            float size,
            Color? color = null,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            bool numbers = false
        )
        {
            if (text == null)
                return;
            Vector2 pivot = text.rectTransform.pivot;
            if (text.rectTransform.parent != layer)
                text.rectTransform.SetParent(layer, false);
            SongSelectionStyle.Place(text.rectTransform, x, y, width, height);
            text.rectTransform.pivot = pivot;
            text.rectTransform.anchoredPosition = new Vector2(
                x + width * pivot.x,
                -y - height * (1 - pivot.y)
            );
            text.font = MenuPageStyle.Font;
            text.fontStyle = FontStyles.Normal;
            text.margin = Vector4.zero;
            SongSelectionStyle.ConfigureText(text, size, alignment);
            text.color = color ?? MainMenuStyle.Foreground;
            if (numbers)
                StyleNumber(text, size);
        }

        // 榜单、个人记录入口和结算共享字形、字距与七位补零规则。
        internal static string FormatScore(long value) =>
            value.ToString("D7", System.Globalization.CultureInfo.InvariantCulture);

        internal static void StyleNumber(TextMeshProUGUI text, float size)
        {
            text.font = MainMenuStyle.DisplayFont ?? text.font;
            text.fontStyle = FontStyles.Normal;
            text.characterSpacing = size >= 28 ? .35f : 0f;
            text.enableAutoSizing = true;
            text.fontSizeMin = Mathf.Min(size, 20);
            text.fontSizeMax = size;
            text.overflowMode = TextOverflowModes.Ellipsis;
        }

        private static TextMeshProUGUI Caption(
            Transform parent,
            string name,
            string key,
            float x,
            float y,
            float width,
            float height,
            float size
        )
        {
            return MenuPageStyle.Label(
                parent,
                name,
                LocalizationManager.GetText(key),
                key,
                x,
                y,
                width,
                height,
                size,
                MainMenuStyle.Muted
            );
        }

        private static void Line(
            Transform parent,
            string name,
            float x,
            float y,
            float width,
            float height
        )
        {
            SongSelectionStyle.Fill(
                MenuPageStyle.Rect(parent, name, x, y, width, height),
                MainMenuStyle.DimRule
            );
        }

        private static CanvasGroup Button(
            Button button,
            string key,
            float x,
            float width,
            bool retry
        )
        {
            if (button == null)
                return null;
            SongSelectionStyle.Place((RectTransform)button.transform, x, 509, width, 58);
            var surface = retry ? MainMenuStyle.RoseSurface : MainMenuStyle.Control;
            var accent = retry ? MainMenuStyle.Rose : MainMenuStyle.Cyan;
            MenuPageStyle.ButtonStyle(button, surface, 22, accent);
            if (retry)
                MainMenuStyle.StyleAction(button, surface, accent, cutLeft: true);
            else
            {
                var rect = (RectTransform)button.transform;
                MainMenuStyle.HorizontalRule(
                    rect,
                    55,
                    MainMenuStyle.DimRule,
                    start: 0.45f,
                    end: 0.95f
                );
                MainMenuStyle.Stroke(
                    rect,
                    width * 0.95f,
                    55.5f,
                    width - 8,
                    50.5f,
                    MainMenuStyle.DimRule
                );
            }
            var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null)
            {
                var localized =
                    label.GetComponent<LocalizedText>()
                    ?? label.gameObject.AddComponent<LocalizedText>();
                localized.SetKey(key);
            }
            var group = button.GetComponent<CanvasGroup>();
            return group != null ? group : button.gameObject.AddComponent<CanvasGroup>();
        }

        private static string FindBackground(string beatmapPath)
        {
            if (string.IsNullOrEmpty(beatmapPath) || !File.Exists(beatmapPath))
                return null;
            try
            {
                bool events = false;
                foreach (string source in File.ReadLines(beatmapPath))
                {
                    string line = source.Trim();
                    if (line.StartsWith("["))
                    {
                        if (events)
                            break;
                        events = line.Equals("[Events]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!events || line.Length == 0 || line.StartsWith("//"))
                        continue;
                    // 与正式解析共用 CSV 和路径回退，兼容带逗号的文件名与 Android 大小写。
                    var parts = StoryboardParser.SplitCsv(line);
                    if (parts.Count >= 3 && (parts[0] == "0" || parts[0] == "Background"))
                        return StoryboardRenderer.ResolveStoryboardAssetPath(
                            Path.GetDirectoryName(Path.GetFullPath(beatmapPath)),
                            parts[2]
                        );
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            return null;
        }
    }
}
