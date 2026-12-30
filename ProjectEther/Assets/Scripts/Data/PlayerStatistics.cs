using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace OsuVR
{
    /// <summary>按本机仍保留的手打存档计算，成绩不依赖当前曲库。</summary>
    internal sealed class PlayerStatistics
    {
        internal sealed class FavoriteSong
        {
            internal string Title { get; private set; } = "";
            internal string TitleUnicode { get; private set; } = "";
            internal string Artist { get; private set; } = "";
            internal string ArtistUnicode { get; private set; } = "";
            internal long Plays { get; private set; }

            internal void Add(ResultData result)
            {
                Plays++;
                Title = PreferredName(Title, result.songTitle);
                TitleUnicode = PreferredName(TitleUnicode, result.songTitleUnicode);
                Artist = PreferredName(Artist, result.songArtist);
                ArtistUnicode = PreferredName(ArtistUnicode, result.songArtistUnicode);
            }

            // 同一组中保留非空原文，代表文案不依赖目录枚举顺序或系统语言。
            private static string PreferredName(string current, string candidate)
            {
                string name = candidate?.Trim();
                return
                    !string.IsNullOrEmpty(name)
                    && (current.Length == 0 || string.CompareOrdinal(name, current) < 0)
                    ? name
                    : current;
            }
        }

        private static readonly Regex OwnedBoard = new Regex(@"\A[0-9a-f]{64}\.json(?:\.bak)?\z");
        private readonly Dictionary<string, long> rankCounts = new Dictionary<string, long>
        {
            ["SS"] = 0,
            ["S"] = 0,
            ["A"] = 0,
            ["B"] = 0,
            ["C"] = 0,
            ["D"] = 0,
            ["F"] = 0,
        };
        private bool directoryReadFailed;

        private PlayerStatistics() => RankCounts = new ReadOnlyDictionary<string, long>(rankCounts);

        internal long TotalPlays { get; private set; }
        internal long TimedPlays { get; private set; }
        internal double PlaySeconds { get; private set; }
        internal long TotalHits { get; private set; }
        internal long FullComboPlays { get; private set; }
        internal int PlayedDifficulties { get; private set; }
        internal IReadOnlyDictionary<string, long> RankCounts { get; }
        internal IReadOnlyList<FavoriteSong> TopSongs { get; private set; } =
            Array.Empty<FavoriteSong>();
        internal int RecoveredBoards { get; private set; }
        internal int UnreadableBoards { get; private set; }
        internal int PartialBoards { get; private set; }
        internal int FutureBoards { get; private set; }
        internal long UnknownRankPlays { get; private set; }
        internal bool HasReadError =>
            directoryReadFailed
            || UnreadableBoards > 0
            || PartialBoards > 0
            || FutureBoards > 0
            || UnknownRankPlays > 0;

        // 在主线程从界面进入已有成绩队列，保证先前入队的写入和删除已经处理。
        internal static Task<PlayerStatistics> LoadAsync(
            CancellationToken cancellationToken = default
        ) =>
            LoadAsync(
                LocalScoreStore.Current,
                LocalScoreStore.Current.ScoreDirectory,
                cancellationToken
            );

        internal static async Task<PlayerStatistics> LoadAsync(
            LocalScoreStore store,
            string directory,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reading = store.Enqueue(() => ReadDirectory(directory, cancellationToken));

            // 取消时不必等前面的存档操作结束。队列中只保留可提前返回的读取。
            if (cancellationToken.CanBeCanceled)
            {
                var canceled = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                using var registration = cancellationToken.Register(() =>
                    canceled.TrySetResult(true)
                );
                await Task.WhenAny(reading, canceled.Task).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }

            return await reading.ConfigureAwait(false)
                ?? new PlayerStatistics { directoryReadFailed = true };
        }

        private static PlayerStatistics ReadDirectory(
            string directory,
            CancellationToken cancellationToken
        )
        {
            var stats = new PlayerStatistics();
            var songs = new Dictionary<(string Title, string Artist), FavoriteSong>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                foreach (string file in Directory.EnumerateFiles(directory))
                {
                    if (cancellationToken.IsCancellationRequested)
                        return null;
                    if (!OwnedBoard.IsMatch(Path.GetFileName(file)))
                        continue;

                    string primary = file.EndsWith(".bak", StringComparison.Ordinal)
                        ? file.Substring(0, file.Length - 4)
                        : file;
                    if (!seen.Add(primary))
                        continue;

                    var entries = stats.ReadBoard(primary, cancellationToken);
                    if (entries == null || entries.Count == 0)
                        continue;

                    stats.PlayedDifficulties++;
                    foreach (var entry in entries)
                    {
                        if (cancellationToken.IsCancellationRequested)
                            return null;
                        stats.Add(entry.result, songs);
                    }
                }
            }
            catch (DirectoryNotFoundException) when (seen.Count == 0)
            {
                // 还没有成绩时不会创建目录。同名文件占住目录位置也应提示。
                stats.directoryReadFailed = File.Exists(directory);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                stats.directoryReadFailed = true;
            }

            stats.TopSongs = Array.AsReadOnly(
                songs
                    .OrderByDescending(pair => pair.Value.Plays)
                    .ThenBy(pair => pair.Key.Title, StringComparer.Ordinal)
                    .ThenBy(pair => pair.Key.Artist, StringComparer.Ordinal)
                    .Take(5)
                    .Select(pair => pair.Value)
                    .ToArray()
            );
            return stats;
        }

        private List<LocalScoreStore.Entry> ReadBoard(string path, CancellationToken token)
        {
            var primary = ReadEntries(path, token, out bool partial, out bool future);
            if (partial)
                PartialBoards++;
            if (future)
            {
                FutureBoards++;
                return null;
            }

            // 空主榜也有权威性。可辨认的受损主榜保留有效项，避免从较旧快照复活已删项。
            if (primary != null && (!partial || primary.Count > 0))
                return primary;
            if (token.IsCancellationRequested)
                return null;

            var backup = ReadEntries(path + ".bak", token, out bool partialBackup, out future);
            if (future)
                FutureBoards++;
            else if (backup == null || (partialBackup && backup.Count == 0))
                UnreadableBoards++;
            else
            {
                if (partialBackup && !partial)
                    PartialBoards++;
                RecoveredBoards++;
            }
            return backup;
        }

        private static List<LocalScoreStore.Entry> ReadEntries(
            string path,
            CancellationToken token,
            out bool partial,
            out bool future
        )
        {
            partial = future = false;
            try
            {
                var board = LocalScoreStore.Parse(path);
                if (board != null)
                    return board.scores;
                if (token.IsCancellationRequested)
                    return null;

                // 正常成绩入口仍用严格校验。统计只读时允许逐条保留同一份可解析主榜的有效项。
                board = JsonUtility.FromJson<LocalScoreStore.Board>(File.ReadAllText(path));
                if (board != null && board.version > 1)
                {
                    future = true;
                    return null;
                }
                if (board?.version != 1 || board.scores == null)
                    return null;

                partial = true;
                var entries = new List<LocalScoreStore.Entry>();
                var ids = new HashSet<Guid>();
                foreach (var entry in board.scores)
                {
                    if (token.IsCancellationRequested)
                        return null;
                    if (
                        entry?.result != null
                        && !entry.result.isAutoPlay
                        && entry.result.finalScore >= 0
                        && !string.IsNullOrWhiteSpace(entry.player)
                        && entry.utcTicks > 0
                        && entry.utcTicks <= DateTime.MaxValue.Ticks
                        && Guid.TryParseExact(entry.id, "N", out var id)
                        && ids.Add(id)
                    )
                        entries.Add(entry);
                }
                return entries;
            }
            catch (InvalidDataException)
            {
                // LocalScoreStore.Parse 只对未来版抛出 InvalidDataException。
                future = true;
                return null;
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                )
            {
                return null;
            }
        }

        private void Add(
            ResultData result,
            Dictionary<(string Title, string Artist), FavoriteSong> songs
        )
        {
            TotalPlays++;
            if (result.isFullCombo)
                FullComboPlays++;
            TotalHits +=
                (long)Math.Max(0, result.hit300)
                + Math.Max(0, result.hit100)
                + Math.Max(0, result.hit50);
            if (result.playTime > 0 && !float.IsInfinity(result.playTime))
            {
                TimedPlays++;
                PlaySeconds += result.playTime;
            }

            if (result.rank != null && rankCounts.TryGetValue(result.rank, out long count))
                rankCounts[result.rank] = count + 1;
            else
                UnknownRankPlays++;

            string title = SongKey(result.songTitle, result.songTitleUnicode);
            if (title.Length == 0)
                return;
            var key = (title, SongKey(result.songArtist, result.songArtistUnicode));
            if (!songs.TryGetValue(key, out var song))
                songs[key] = song = new FavoriteSong();
            song.Add(result);
        }

        private static string SongKey(string romanized, string original) =>
            (string.IsNullOrWhiteSpace(romanized) ? original : romanized)?.Trim().ToUpperInvariant()
            ?? "";
    }
}
