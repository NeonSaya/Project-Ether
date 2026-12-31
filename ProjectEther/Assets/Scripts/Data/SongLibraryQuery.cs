using System;
using System.Collections.Generic;
using System.Text;

namespace OsuVR
{
    public enum SongSortMode
    {
        Title,
        Artist,
        Bpm,
        Length,
    }

    public enum SongBpmRange
    {
        Any,
        Under120,
        From120To180,
        AtLeast180,
    }

    public enum SongLengthRange
    {
        Any,
        Under2Minutes,
        From2To4Minutes,
        AtLeast4Minutes,
    }

    public enum SongApproachRange
    {
        Any,
        Under6,
        From6To8,
        AtLeast8,
    }

    /// <summary>选歌查询条件。仅投影元数据，不修改索引或正式谱面。</summary>
    public sealed class SongLibraryQuery
    {
        public string SearchText = "";
        public SongSortMode SortMode;
        public bool Descending;
        public bool FavoritesOnly;
        public bool RecentOnly;
        public bool OldestFirst;
        public bool WithStoryboard;
        public bool WithVideo;
        public SongBpmRange BpmRange;
        public SongLengthRange LengthRange;
        public SongApproachRange ApproachRange;

        public bool HasAttributeFilters =>
            BpmRange != SongBpmRange.Any
            || LengthRange != SongLengthRange.Any
            || ApproachRange != SongApproachRange.Any
            || WithVideo
            || WithStoryboard;
        public bool HasFilters =>
            !string.IsNullOrWhiteSpace(SearchText)
            || FavoritesOnly
            || RecentOnly
            || HasAttributeFilters;

        public void ClearFilters()
        {
            SearchText = "";
            FavoritesOnly = false;
            RecentOnly = false;
            WithStoryboard = WithVideo = false;
            BpmRange = SongBpmRange.Any;
            LengthRange = SongLengthRange.Any;
            ApproachRange = SongApproachRange.Any;
        }

        public List<BeatmapSet> Apply(
            IReadOnlyList<BeatmapSet> catalog,
            Func<string, bool> isFavorite,
            bool originalLanguage = false
        )
        {
            var result = new List<BeatmapSet>();
            // 每个筛选后的谱包只选一次排序用的难度，避免比较器反复扫描并转换难度名。
            var sortable = RecentOnly
                ? null
                : new List<(BeatmapSet set, BeatmapMetadata key)>(catalog.Count);
            string[] words = Normalize(SearchText)
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var versions = words.Length == 0 ? null : new Dictionary<string, string>();
            foreach (var source in catalog)
            {
                if (FavoritesOnly && (isFavorite == null || !isFavorite(source.FolderPath)))
                    continue;
                // 媒体属于整套谱面，其余属性仍需由同一难度满足。
                if (
                    (WithVideo || WithStoryboard)
                    && !(WithVideo && source.HasVideo)
                    && !(WithStoryboard && source.HasStoryboard)
                )
                    continue;
                BeatmapSet visible;
                if (
                    words.Length == 0
                    && BpmRange == SongBpmRange.Any
                    && LengthRange == SongLengthRange.Any
                    && ApproachRange == SongApproachRange.Any
                )
                {
                    if (source.Difficulties.Count == 0)
                        continue;
                    visible = ProjectSet(source);
                    visible.Difficulties.AddRange(source.Difficulties);
                }
                else
                {
                    visible = null;
                    SearchPrefix prefix = default;
                    foreach (var difficulty in source.Difficulties)
                    {
                        if (!MatchesAttributes(difficulty))
                            continue;
                        if (
                            words.Length != 0
                            && !MatchesSearch(difficulty, words, versions, ref prefix)
                        )
                            continue;
                        visible ??= ProjectSet(source);
                        visible.Difficulties.Add(difficulty);
                    }
                }
                if (visible == null)
                    continue;
                if (RecentOnly)
                    result.Add(visible);
                else
                    sortable.Add((visible, visible.GetDefaultDifficulty()));
            }
            // 最近游玩的输入已经按开播时间排列，保留其他页原来的排序偏好。
            if (!RecentOnly)
            {
                sortable.Sort(
                    (left, right) =>
                    {
                        int order = CompareTracks(left.key, right.key, SortMode, originalLanguage);
                        if (order != 0)
                            return Descending ? -order : order;
                        return StringComparer.Ordinal.Compare(
                            left.set.FolderPath,
                            right.set.FolderPath
                        );
                    }
                );
                result.Capacity = sortable.Count;
                foreach (var entry in sortable)
                    result.Add(entry.set);
            }
            else if (OldestFirst)
                result.Reverse();
            return result;
        }

        private static BeatmapSet ProjectSet(BeatmapSet source) =>
            new BeatmapSet
            {
                Title = source.Title,
                Artist = source.Artist,
                FolderPath = source.FolderPath,
                BackgroundPath = source.BackgroundPath,
            };

        private bool MatchesAttributes(BeatmapMetadata map)
        {
            bool bpm =
                BpmRange == SongBpmRange.Any
                || (BpmRange == SongBpmRange.Under120 && map.BPM < 120f)
                || (BpmRange == SongBpmRange.From120To180 && map.BPM >= 120f && map.BPM < 180f)
                || (BpmRange == SongBpmRange.AtLeast180 && map.BPM >= 180f);
            bool length =
                LengthRange == SongLengthRange.Any
                || (LengthRange == SongLengthRange.Under2Minutes && map.Length < 120000f)
                || (
                    LengthRange == SongLengthRange.From2To4Minutes
                    && map.Length >= 120000f
                    && map.Length < 240000f
                )
                || (LengthRange == SongLengthRange.AtLeast4Minutes && map.Length >= 240000f);
            bool approach =
                ApproachRange == SongApproachRange.Any
                || (ApproachRange == SongApproachRange.Under6 && map.ApproachRate < 6f)
                || (
                    ApproachRange == SongApproachRange.From6To8
                    && map.ApproachRate >= 6f
                    && map.ApproachRate < 8f
                )
                || (ApproachRange == SongApproachRange.AtLeast8 && map.ApproachRate >= 8f);
            return bpm && length && approach;
        }

        private static bool MatchesSearch(
            BeatmapMetadata map,
            string[] words,
            Dictionary<string, string> versions,
            ref SearchPrefix prefix
        )
        {
            string text = prefix.NormalizeFor(map);
            string version = map.Version ?? "";
            if (!versions.TryGetValue(version, out string normalizedVersion))
            {
                normalizedVersion = Normalize(version);
                // 常见难度名在多个谱包中重复。只在一次查询内保留少量短名称。
                if (versions.Count < 64 && version.Length <= 64)
                    versions.Add(version, normalizedVersion);
            }

            // 查询词不含换行，不能跨越两部分。两部分都先执行规范化，沿用运行时的异常行为。
            foreach (string word in words)
                if (!text.Contains(word) && !normalizedVersion.Contains(word))
                    return false;
            return true;
        }

        private struct SearchPrefix
        {
            private string title;
            private string titleUnicode;
            private string artist;
            private string artistUnicode;
            private string creator;
            private string normalized;

            public string NormalizeFor(BeatmapMetadata map)
            {
                // 谱包内常共享这些字段。逐难度比较字段值，避免复用其他难度的元数据。
                if (
                    normalized == null
                    || title != map.Title
                    || titleUnicode != map.TitleUnicode
                    || artist != map.Artist
                    || artistUnicode != map.ArtistUnicode
                    || creator != map.Creator
                )
                {
                    title = map.Title;
                    titleUnicode = map.TitleUnicode;
                    artist = map.Artist;
                    artistUnicode = map.ArtistUnicode;
                    creator = map.Creator;
                    normalized = Normalize(
                        string.Join("\n", title, titleUnicode, artist, artistUnicode, creator)
                    );
                }
                return normalized;
            }
        }

        internal static int CompareTracks(
            BeatmapMetadata a,
            BeatmapMetadata b,
            SongSortMode mode,
            bool originalLanguage
        )
        {
            return mode switch
            {
                SongSortMode.Artist => StringComparer.OrdinalIgnoreCase.Compare(
                    a.GetDisplayArtist(originalLanguage),
                    b.GetDisplayArtist(originalLanguage)
                ),
                SongSortMode.Bpm => a.BPM.CompareTo(b.BPM),
                SongSortMode.Length => a.Length.CompareTo(b.Length),
                _ => StringComparer.OrdinalIgnoreCase.Compare(
                    a.GetDisplayTitle(originalLanguage),
                    b.GetDisplayTitle(originalLanguage)
                ),
            };
        }

        private static string Normalize(string text) =>
            (text ?? "").Normalize(NormalizationForm.FormKC).ToUpperInvariant();
    }
}
