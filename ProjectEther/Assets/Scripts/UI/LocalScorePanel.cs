using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static OsuVR.ScoreDialog;

namespace OsuVR
{
    /// <summary>选歌页右侧切换难度与本地榜。单局详情交给原结算页，返回时恢复滚动位置。</summary>
    internal sealed class LocalScorePanel
    {
        private const int Stride = 68;
        private const int Height = 402;
        private const int Window = 8;
        private readonly Transform info;
        private readonly Transform difficultyList;
        private readonly Transform[] details;
        private readonly Button summary;
        private readonly RectTransform metrics;
        private readonly TextMeshProUGUI best,
            rating,
            accuracy,
            message;
        private readonly List<Row> rows = new List<Row>();
        private BeatmapMetadata selected;
        private LocalScoreStore.Board board;
        private Task<LocalScoreStore.Board> loading;
        private string loadingPath;
        private RectTransform panel;
        private readonly System.Action<GameContext.ScoreReview> inspect;
        private float? restoredOffset;
        private ScrollRect scroll;
        private Scrollbar bar;
        private TextMeshProUGUI heading,
            count,
            empty;
        private int first;
        private int recentIndex = -1;
        private bool visible = true;
        private bool IsOpen => panel != null && panel.gameObject.activeSelf;

        private static string Text(string key) => LocalizationManager.GetText(key);

        internal LocalScorePanel(
            Transform info,
            UnityEngine.Events.UnityAction open,
            System.Action<GameContext.ScoreReview> inspect,
            Transform difficultyList,
            params Transform[] details
        )
        {
            this.inspect = inspect;
            this.info = info;
            this.details = details;
            this.difficultyList = difficultyList;
            const float h = 50;
            summary = SongSelectionStyle.Button(
                info,
                "OpenLocalScores",
                "",
                MenuPageStyle.Font,
                open,
                24,
                256,
                702,
                h,
                17,
                MenuCue.Open
            );
            MainMenuStyle.StyleAction(summary, new Color32(28, 26, 41, 235), MainMenuStyle.Cyan);
            var title = summary.GetComponentInChildren<TextMeshProUGUI>(true);
            SongSelectionStyle.Place(title.rectTransform, 520, 0, 132, h);
            title.color = MainMenuStyle.Cyan;
            title.gameObject.AddComponent<LocalizedText>().SetKey("ui_record_entry");
            var arrow = MenuControlIcon.Create(
                summary.transform,
                MenuSymbol.Enter,
                MainMenuStyle.Cyan,
                19
            );
            arrow.rectTransform.anchoredPosition = new Vector2(318, 0);
            Divider(summary.transform, 506);
            metrics = SongSelectionStyle.Rect(summary.transform, "BestMetrics", 0, 0, 506, h);
            rating = Label(metrics, "BestGrade", 5, 0, 75, h, 29, TextAlignmentOptions.Center);
            ResultScreenView.StyleNumber(rating, 29);
            Divider(metrics, 84);
            var caption = Label(metrics, "BestCaption", 106, 0, 104, h, 17);
            caption.gameObject.AddComponent<LocalizedText>().SetKey("ui_score_best");
            best = Label(metrics, "PersonalBest", 214, 0, 154, h, 25);
            ResultScreenView.StyleNumber(best, 25);
            accuracy = Label(
                metrics,
                "BestAccuracy",
                370,
                0,
                110,
                h,
                18,
                TextAlignmentOptions.MidlineRight
            );
            ResultScreenView.StyleNumber(accuracy, 18);
            accuracy.color = MainMenuStyle.Muted;
            message = Label(summary.transform, "ScoreStatus", 24, 0, 458, h, 17);
            message.color = MainMenuStyle.Muted;
            Refresh();
        }

        private static void Divider(Transform parent, float x) =>
            SongSelectionStyle.Fill(
                SongSelectionStyle.Rect(parent, "ScoreDivider", x, 10, 1, 30),
                MainMenuStyle.DimRule
            );

        internal void SetVisible(bool show)
        {
            visible = show;
            if (!show)
                Close();
            summary.gameObject.SetActive(show && !IsOpen);
            difficultyList.gameObject.SetActive(show && !IsOpen);
        }

        internal void Select(BeatmapMetadata map)
        {
            if (selected?.OsuFilePath != map?.OsuFilePath)
            {
                selected = map;
                board = null;
                restoredOffset = null;
                if (map == null)
                    Close();
                if (loading == null)
                    Load();
                if (IsOpen)
                    Browse();
            }
            Refresh();
        }

        private void Load()
        {
            loadingPath = selected?.OsuFilePath;
            loading = loadingPath == null ? null : LocalScoreStore.Current.Load(loadingPath);
        }

        // 每次只排队读取一个难度，快速切歌时丢弃不再选中的响应。
        internal void Update()
        {
            if (loading != null && loading.IsCompleted)
            {
                if (loadingPath != selected?.OsuFilePath)
                    Load();
                else
                {
                    board = loading.Result;
                    loading = null;
                    if (IsOpen)
                        Browse();
                }
                Refresh();
            }
            if (restoredOffset.HasValue && loading == null)
            {
                Open();
                restoredOffset = null;
            }
        }

        internal void Restore(GameContext.ScoreReview review)
        {
            if (review.Map == selected?.OsuFilePath)
                restoredOffset = review.Scroll;
        }

        private string Status() =>
            loading != null ? "…"
            : board == null ? Text("ui_score_unavailable")
            : Text("ui_scores_empty");

        internal void Refresh()
        {
            summary.interactable = board != null;
            var top = board?.Best;
            metrics.gameObject.SetActive(top != null);
            message.gameObject.SetActive(top == null);
            if (top == null)
            {
                message.text = selected == null ? "" : Status();
                return;
            }
            var result = top.result;
            rating.text = result.rank;
            rating.color = ResultData.GetRankColor(result.rank);
            best.text = ResultScreenView.FormatScore(result.finalScore);
            accuracy.text = FormattableString.Invariant($"{result.accuracy * 100:F2}%");
        }

        internal void Open()
        {
            if (board == null || IsOpen || !visible)
                return;
            if (panel == null)
                Build();
            foreach (var item in details)
                if (item != null)
                    item.gameObject.SetActive(false);
            summary.gameObject.SetActive(false);
            difficultyList.gameObject.SetActive(false);
            panel.gameObject.SetActive(true);
            Browse();
        }

        internal void Close()
        {
            if (!IsOpen)
                return;
            panel.gameObject.SetActive(false);
            foreach (var item in details)
                if (item != null)
                    item.gameObject.SetActive(true);
            summary.gameObject.SetActive(visible);
            difficultyList.gameObject.SetActive(visible);
        }

        private void Build()
        {
            panel = SongSelectionStyle.Rect(info, "LocalRanking", 24, 154, 702, 458);
            var back = Action(
                panel,
                "CloseScores",
                "ui_score_back",
                Close,
                0,
                0,
                158,
                MenuCue.Back
            );
            MenuControlIcon.Beside(back, MenuSymbol.Return, true);
            heading = Label(panel, "ScoreBeatmap", 174, 0, 396, 44, 19);
            heading.color = MainMenuStyle.Cyan;
            count = Label(
                panel,
                "ScoreCount",
                574,
                0,
                128,
                44,
                16,
                TextAlignmentOptions.MidlineRight
            );
            count.color = MainMenuStyle.Muted;
            empty = Label(panel, "EmptyScores", 0, 178, 702, 52, 21, TextAlignmentOptions.Center);
            var root = SongSelectionStyle.Rect(panel, "ScoreScroll", 0, 56, 702, Height);
            scroll = root.gameObject.AddComponent<PlaylistScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = Stride;
            var viewport = SongSelectionStyle.Rect(root, "Viewport", 0, 0, 0, 0);
            MenuPageStyle.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            SongSelectionStyle.Fill(viewport, Color.clear, true);
            scroll.viewport = viewport;
            scroll.content = SongSelectionStyle.Rect(viewport, "ScoreRows", 0, 0, 678, 0);
            bar = SongSelectionStyle.AddScrollbar(scroll, "ScoreScrollbar");
            scroll.onValueChanged.AddListener(Scrolled);
            MenuReveal.Fade(panel, duration: .16f);
        }

        private void Browse()
        {
            heading.text = $"{Text("ui_scores")}   /   {selected.Version}";
            count.text =
                board == null ? "" : string.Format(Text("ui_scores_count"), board.scores.Count);
            empty.gameObject.SetActive(board?.Best == null);
            scroll.gameObject.SetActive(board?.Best != null);
            if (board?.Best == null)
            {
                empty.text = Status();
                return;
            }
            var recent = GameContext.Instance?.RecentScore;
            string id =
                recent != null && recent.IsCompletedSuccessfully ? recent.Result?.EntryId : null;
            recentIndex = id == null ? -1 : board.scores.FindIndex(entry => entry.id == id);
            // 正常打开时让刚打的一局出现在可见区域。详情返回优先恢复离开前的位置。
            float offset = restoredOffset ?? Mathf.Max(0, (recentIndex - 2) * Stride);
            scroll.StopMovement();
            float height = (float)board.scores.Count * Stride - 6;
            scroll.content.sizeDelta = new Vector2(678, height);
            scroll.content.anchoredPosition = new Vector2(
                0,
                Mathf.Clamp(offset, 0, Mathf.Max(0, height - Height))
            );
            scroll.verticalScrollbar = height > Height ? bar : null;
            bar.gameObject.SetActive(height > Height);
            while (rows.Count < Mathf.Min(Window, board.scores.Count))
                rows.Add(new Row(scroll.content, Inspect));
            first = -1;
            Scrolled(Vector2.zero);
        }

        private void Scrolled(Vector2 unused)
        {
            if (board?.Best == null || !IsOpen)
                return;
            int index = Mathf.Clamp(
                Mathf.FloorToInt(scroll.content.anchoredPosition.y / Stride) - 1,
                0,
                Mathf.Max(0, board.scores.Count - rows.Count)
            );
            if (first == index)
                return;
            first = index;
            for (int i = 0; i < rows.Count; i++)
                rows[i]
                    .Bind(
                        first + i,
                        first + i < board.scores.Count ? board.scores[first + i] : null,
                        first + i == recentIndex
                    );
        }

        private sealed class Row
        {
            private readonly Button button;
            private readonly RectTransform recentMark;
            private readonly TextMeshProUGUI place,
                grade,
                player,
                date,
                points,
                mods,
                stats;
            private LocalScoreStore.Entry score;

            internal Row(Transform content, System.Action<LocalScoreStore.Entry> inspect)
            {
                button = SongSelectionStyle.Button(
                    content,
                    "ScoreRow",
                    "",
                    MenuPageStyle.Font,
                    () => inspect(score),
                    0,
                    0,
                    678,
                    62,
                    16,
                    MenuCue.Select
                );
                var root = button.transform;
                recentMark = SongSelectionStyle.Rect(root, "RecentScoreMark", 2, 11, 2, 40);
                SongSelectionStyle.Fill(recentMark, MainMenuStyle.Cyan);
                place = Label(root, "Position", 4, 0, 64, 62, 18, TextAlignmentOptions.Center);
                place.color = MainMenuStyle.Muted;
                grade = Label(root, "Grade", 68, 0, 64, 62, 30, TextAlignmentOptions.Center);
                player = Label(root, "Player", 144, 0, 196, 34, 18);
                date = Label(root, "PlayedOn", 144, 32, 196, 29, 15);
                date.color = MainMenuStyle.Muted;
                mods = Label(root, "Mods", 346, 0, 132, 62, 16, TextAlignmentOptions.Center);
                mods.color = MainMenuStyle.Cyan;
                points = Label(
                    root,
                    "Points",
                    482,
                    0,
                    180,
                    35,
                    20,
                    TextAlignmentOptions.MidlineRight
                );
                stats = Label(
                    root,
                    "AccuracyCombo",
                    482,
                    32,
                    180,
                    29,
                    15,
                    TextAlignmentOptions.MidlineRight
                );
                stats.color = MainMenuStyle.Muted;
                foreach (var number in new[] { place, grade, points, stats, date })
                    ResultScreenView.StyleNumber(number, number.fontSize);
            }

            internal void Bind(int index, LocalScoreStore.Entry entry, bool recent)
            {
                recentMark.gameObject.SetActive(recent);
                score = entry;
                button.gameObject.SetActive(entry != null);
                if (entry == null)
                    return;
                var result = entry.result;
                ((RectTransform)button.transform).anchoredPosition = new Vector2(
                    0,
                    -index * Stride
                );
                MainMenuStyle.StyleButton(
                    button,
                    index == 0 ? MainMenuStyle.SelectedSurface : MainMenuStyle.Control
                );
                place.text = $"#{index + 1}";
                grade.text = result.rank;
                grade.color = ResultData.GetRankColor(result.rank);
                player.text = entry.player;
                date.text = entry.Date;
                points.text = ResultScreenView.FormatScore(result.finalScore);
                mods.text = result.modString ?? string.Empty;
                stats.text = FormattableString.Invariant(
                    $"{result.accuracy * 100:F2}%    {result.maxCombo}x"
                );
            }
        }

        private void Inspect(LocalScoreStore.Entry entry)
        {
            if (entry == null || !IsOpen || board == null || loading != null)
                return;
            scroll.StopMovement();
            inspect(
                new GameContext.ScoreReview
                {
                    Map = selected.OsuFilePath,
                    Board = board,
                    Score = entry,
                    Scroll = scroll.content.anchoredPosition.y,
                }
            );
        }
    }
}
