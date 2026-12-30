using System;
using System.Globalization;
using System.Threading;
using TMPro;
using UnityEngine;
using static OsuVR.LocalizationManager;
using static OsuVR.MainMenuStyle;
using static OsuVR.MenuPageStyle;

namespace OsuVR
{
    /// <summary>统计已完成的手打记录。跨曲聚合留在这里，单曲历史仍从选歌页打开。</summary>
    internal sealed class PlayerStatisticsPage : PlayerPage
    {
        private static readonly string[] Grades = { "SS", "S", "A", "B", "C", "D", "F" };
        private readonly TextMeshProUGUI[] counts = new TextMeshProUGUI[7];
        private readonly RectTransform[] bars = new RectTransform[7];
        private readonly TextMeshProUGUI[] artists = new TextMeshProUGUI[5];
        private readonly TextMeshProUGUI[] titles = new TextMeshProUGUI[5];
        private readonly TextMeshProUGUI[] plays = new TextMeshProUGUI[5];
        private RectTransform totals,
            empty;
        private TextMeshProUGUI runs,
            hits,
            fullCombo,
            time,
            notice,
            emptyTitle,
            emptyHint,
            footer,
            noDetails;
        private PlayerStatistics data;
        private CancellationTokenSource reading;
        private bool failed;

        protected override void Build()
        {
            Label(
                Body,
                "Scope",
                "",
                "ui_stats_scope",
                280,
                11,
                354,
                39,
                14,
                Muted,
                TextAlignmentOptions.MidlineRight
            );
            footer = Label(
                Body,
                "Footnote",
                "",
                null,
                166,
                441,
                468,
                38,
                14,
                Muted,
                TextAlignmentOptions.MidlineRight
            );
            totals = Rect(Body, "Totals", 0, 0, 660, 432);
            var strip = Panel(totals, "Overview", 22, 72, 616, 82);
            runs = Metric(strip, 0, 122, "Plays", "ui_stats_plays", Foreground);
            hits = Metric(strip, 123, 185, "Hits", "ui_stats_hits", Foreground);
            time = Metric(strip, 309, 177, "Time", "ui_stats_time", Foreground);
            fullCombo = Metric(strip, 487, 129, "FullCombo", "ui_stats_fc", Amber);
            foreach (float x in new[] { 123, 309, 487 })
                Stroke(strip, x, 15, x, 67, DimRule);
            var ranks = Panel(totals, "Grades", 22, 166, 226, 263);
            var top = Panel(totals, "Tracks", 260, 166, 378, 263);
            Label(ranks, "GradesTitle", "", "ui_stats_ranks", 16, 4, 191, 31, 16, Cyan);
            Label(top, "TracksTitle", "", "ui_stats_top", 16, 4, 249, 31, 16, Cyan);
            notice = Label(
                top,
                "PlayedMaps",
                "",
                null,
                138,
                5,
                224,
                29,
                13,
                Muted,
                TextAlignmentOptions.MidlineRight
            );
            noDetails = Label(
                top,
                "NoTrackInfo",
                "",
                "ui_stats_unavailable",
                12,
                115,
                354,
                34,
                15,
                Muted,
                TextAlignmentOptions.Center
            );
            for (int i = 0; i < Grades.Length; i++)
            {
                float y = 39 + i * 31;
                var color = ResultData.GetRankColor(Grades[i]);
                var grade = Label(ranks, "Grade" + i, Grades[i], null, 16, y, 35, 30, 16, color);
                UseFigures(grade, 13);
                Stroke(ranks, 54, y + 15, 153, y + 15, new Color32(97, 93, 117, 112), 2.5f);
                bars[i] = Stroke(
                    ranks,
                    54,
                    y + 15,
                    153,
                    y + 15,
                    Color.Lerp(color, Muted, .18f),
                    2.5f
                ).rectTransform;
                counts[i] = Label(
                    ranks,
                    "GradeCount" + i,
                    "",
                    null,
                    155,
                    y,
                    56,
                    30,
                    15,
                    Foreground,
                    TextAlignmentOptions.MidlineRight
                );
                UseFigures(counts[i], 11);
            }
            for (int i = 0; i < plays.Length; i++)
            {
                float y = 34 + i * 45;
                var row = Rect(top, "Track" + i, 14, y, 348, 45);
                titles[i] = Label(row, "SongTitle" + i, "", null, 1, 0, 283, 28, 14.5f);
                artists[i] = Label(row, "SongArtist" + i, "", null, 1, 20, 283, 24, 12, Muted);
                plays[i] = Label(
                    row,
                    "TrackCount" + i,
                    "",
                    null,
                    284,
                    6,
                    64,
                    32,
                    17,
                    Foreground,
                    TextAlignmentOptions.MidlineRight
                );
                UseFigures(plays[i], 12);
            }
            empty = Panel(Body, "StatisticsEmpty", 22, 143, 616, 169);
            emptyTitle = Label(
                empty,
                "EmptyTitle",
                "",
                null,
                18,
                35,
                580,
                45,
                22,
                Foreground,
                TextAlignmentOptions.Center
            );
            emptyHint = Label(
                empty,
                "EmptyHint",
                "",
                null,
                12,
                90,
                592,
                38,
                15,
                Muted,
                TextAlignmentOptions.Center
            );
        }

        private static RectTransform Panel(
            RectTransform parent,
            string name,
            float x,
            float y,
            float w,
            float h
        )
        {
            var rect = Rect(parent, name, x, y, w, h);
            var purple = Surface;
            purple.a = .8f;
            SongSelectionStyle.Fill(rect, purple);
            Stroke(rect, 0, 0, 21, 0, Cyan);
            Stroke(rect, w - 26, h, w - 7, h, DimRule);
            Stroke(rect, w - 7, h, w, h - 5, DimRule);
            return rect;
        }

        private static TextMeshProUGUI Metric(
            RectTransform strip,
            float x,
            float width,
            string name,
            string key,
            Color color
        )
        {
            Label(strip, name + "Caption", "", key, x + 15, 4, width - 23, 27, 14, Muted);
            var number = Label(
                strip,
                name + "Value",
                "",
                null,
                x + 14,
                25,
                width - 23,
                54,
                29,
                color
            );
            UseFigures(number, 15);
            return number;
        }

        private static void UseFigures(TextMeshProUGUI text, float min)
        {
            if (DisplayFont != null)
                text.font = DisplayFont;
            text.enableAutoSizing = true;
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = min;
        }

        protected override async void Enter()
        {
            data = null;
            failed = false;
            totals.gameObject.SetActive(false);
            empty.gameObject.SetActive(true);
            var request = reading = new CancellationTokenSource();
            try
            {
                var snapshot = await PlayerStatistics.LoadAsync(request.Token);
                if (reading == request)
                    data = snapshot;
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (reading == request)
                    failed = true;
                Debug.LogWarning($"[Statistics] 读取本机成绩失败。{ex.GetType().Name}");
            }
            finally
            {
                if (reading == request)
                {
                    reading = null;
                    RefreshText();
                }
                request.Dispose();
            }
        }

        protected override void Leave()
        {
            var request = reading;
            reading = null;
            request?.Cancel();
            data = null;
        }

        private static string Number(long value) =>
            value.ToString("N0", CultureInfo.InvariantCulture);

        protected override void RefreshText()
        {
            bool any = data != null && data.TotalPlays > 0;
            totals.gameObject.SetActive(any);
            empty.gameObject.SetActive(!any);
            footer.text = "";
            if (!any)
            {
                bool error = failed || data?.HasReadError == true;
                emptyTitle.text = GetText(
                    reading != null ? "ui_stats_wait"
                    : error ? "ui_stats_error"
                    : "ui_stats_no_plays"
                );
                emptyHint.text = reading != null || error ? "" : GetText("ui_stats_no_plays_hint");
                return;
            }
            runs.text = Number(data.TotalPlays);
            hits.text = Number(data.TotalHits);
            fullCombo.text = Number(data.FullComboPlays);
            var seconds = Math.Min((double)long.MaxValue / 2, Math.Floor(data.PlaySeconds));
            long t = (long)seconds;
            time.text =
                data.TimedPlays == 0
                    ? "—"
                    : FormattableString.Invariant($"{t / 3600}:{t / 60 % 60:00}:{t % 60:00}");
            notice.text = string.Format(
                GetText(data.PlayedDifficulties == 1 ? "ui_stats_one_map" : "ui_stats_maps"),
                Number(data.PlayedDifficulties)
            );
            string timing =
                data.TimedPlays == 0 ? GetText("ui_stats_time_old")
                : data.TimedPlays < data.TotalPlays
                    ? string.Format(
                        GetText(data.TimedPlays == 1 ? "ui_stats_time_one" : "ui_stats_time_part"),
                        Number(data.TimedPlays)
                    )
                : "";
            string warning =
                data.HasReadError ? GetText("ui_stats_error")
                : data.RecoveredBoards > 0 ? GetText("ui_stats_fallback")
                : "";
            footer.text = warning == "" ? timing : warning;
            footer.color = warning == "" ? Muted : Rose;
            long peak = 1;
            foreach (var grade in Grades)
                peak = Math.Max(peak, data.RankCounts[grade]);
            for (int i = 0; i < Grades.Length; i++)
            {
                var n = data.RankCounts[Grades[i]];
                counts[i].text = Number(n);
                counts[i].color = n == 0 ? Muted : Foreground;
                bars[i]
                    .SetSizeWithCurrentAnchors(
                        RectTransform.Axis.Horizontal,
                        n == 0 ? 0f : Mathf.Max(2f, 99f * n / peak)
                    );
            }
            noDetails.gameObject.SetActive(data.TopSongs.Count == 0);
            bool original = SettingsManager.Instance?.Settings.displayOriginalLanguage == true;
            for (int i = 0; i < plays.Length; i++)
            {
                bool active = i < data.TopSongs.Count;
                plays[i].transform.parent.gameObject.SetActive(active);
                if (!active)
                    continue;
                var song = data.TopSongs[i];
                titles[i].text = Name(song.Title, song.TitleUnicode, original);
                artists[i].text = Name(song.Artist, song.ArtistUnicode, original);
                plays[i].text = Number(song.Plays);
            }
        }

        private static string Name(string romanized, string original, bool displayOriginal)
        {
            string text =
                (displayOriginal || string.IsNullOrEmpty(romanized))
                && !string.IsNullOrEmpty(original)
                    ? original
                    : romanized;
            return text?.Replace('\r', ' ').Replace('\n', ' ') ?? "";
        }
    }
}
