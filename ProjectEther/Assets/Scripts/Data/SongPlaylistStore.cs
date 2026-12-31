using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OsuVR
{
    /// <summary>歌单独立于可重建的曲库索引。写入成功后才替换正在使用的列表。</summary>
    public sealed class SongPlaylistStore
    {
        public const int MaxNameLength = 32;

        [Serializable]
        public sealed class Playlist
        {
            [SerializeField]
            internal string name;

            [SerializeField]
            internal List<string> maps = new List<string>();
            public string Name => name;
            public int Count => maps.Count;
        }

        [Serializable]
        private sealed class Document
        {
            public int version;
            public List<Playlist> lists;
        }

        private readonly string storagePath;
        private readonly string root;
        private static readonly StringComparer Paths =
            Path.DirectorySeparatorChar == '\\'
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal;
        private bool primaryValid;
        private List<Playlist> lists = new List<Playlist>();
        public IReadOnlyList<Playlist> Lists => lists;
        public bool CanWrite { get; private set; } = true;

        internal static SongPlaylistStore Open() =>
            new SongPlaylistStore(
                BeatmapImporter.SongsDirectory,
                Path.Combine(Application.persistentDataPath, "song_playlists.json")
            );

        public SongPlaylistStore(string songsDirectory, string storagePath)
        {
            root = songsDirectory;
            this.storagePath = storagePath;
            primaryValid = Read(storagePath);
            if (
                !primaryValid
                && CanWrite
                && !Read(storagePath + ".bak")
                && (File.Exists(storagePath) || File.Exists(storagePath + ".bak"))
            )
                CanWrite = false;
        }

        private bool Read(string path)
        {
            if (!File.Exists(path))
                return false;
            try
            {
                var data = JsonUtility.FromJson<Document>(File.ReadAllText(path));
                if (data != null && data.version > 1)
                    CanWrite = false;
                if (data == null || data.version != 1 || data.lists == null)
                    return false;
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var list in data.lists)
                {
                    if (
                        list == null
                        || !ValidName(list.name)
                        || !names.Add(list.name)
                        || list.maps == null
                    )
                        return false;
                    var seen = new HashSet<string>(Paths);
                    foreach (var key in list.maps)
                        if (!ValidKey(key) || !seen.Add(key))
                            return false;
                }
                lists = data.lists;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Playlist] 歌单读取失败: {ex.Message}");
                return false;
            }
        }

        private bool Save(List<Playlist> updated)
        {
            if (!CanWrite)
                return false;
            try
            {
                string json = JsonUtility.ToJson(new Document { version = 1, lists = updated });
                SongLibraryFile.Write(storagePath, json, primaryValid);
                primaryValid = true;
                lists = updated;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Playlist] 歌单保存失败: {ex.Message}");
                return false;
            }
        }

        public int IndexOf(string name) =>
            lists.FindIndex(list =>
                string.Equals(list.name, name, StringComparison.OrdinalIgnoreCase)
            );

        private static bool ValidName(string name) =>
            !string.IsNullOrWhiteSpace(name)
            && name.Length <= MaxNameLength
            && name == name.Trim()
            && !Array.Exists(name.ToCharArray(), char.IsControl);

        private string Key(string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

        public bool Create(string name) => CreatePlaylist(name, null);

        internal bool CreatePlaylist(string name, string firstMap)
        {
            name = name?.Trim();
            if (!ValidName(name) || IndexOf(name) >= 0)
                return false;
            var list = new Playlist { name = name };
            if (firstMap != null)
            {
                string key = Key(firstMap);
                if (!File.Exists(firstMap) || !ValidKey(key))
                    return false;
                list.maps.Add(key);
            }
            return Save(new List<Playlist>(lists) { list });
        }

        public bool Rename(int index, string name)
        {
            name = name?.Trim();
            int other = IndexOf(name);
            if ((uint)index >= lists.Count || !ValidName(name) || (other >= 0 && other != index))
                return false;
            var updated = new List<Playlist>(lists);
            updated[index] = new Playlist { name = name, maps = lists[index].maps };
            return Save(updated);
        }

        public bool Delete(int index)
        {
            if ((uint)index >= lists.Count)
                return false;
            var updated = new List<Playlist>(lists);
            updated.RemoveAt(index);
            return Save(updated);
        }

        private static bool Reorder<T>(List<T> items, int from, int to)
        {
            if ((uint)from >= items.Count || (uint)to >= items.Count || from == to)
                return false;
            T item = items[from];
            items.RemoveAt(from);
            items.Insert(to, item);
            return true;
        }

        public bool Move(int from, int to)
        {
            var updated = new List<Playlist>(lists);
            return Reorder(updated, from, to) && Save(updated);
        }

        // 存档只认 Songs 内的相对路径，不跟随外部绝对路径或上级目录。
        private static bool ValidKey(string key) =>
            !string.IsNullOrEmpty(key)
            && key.IndexOf('/') > 0
            && key.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)
            && !key.Contains(':')
            && !key.Contains('\\')
            && !key.Contains('\0')
            && !Array.Exists(
                key.Split('/'),
                part => part.Length == 0 || part == "." || part == ".."
            );

        public string MapPath(int index, int item) =>
            Path.Combine(root, lists[index].maps[item].Replace('/', Path.DirectorySeparatorChar));

        internal void MatchCatalog(SongReferenceCase index)
        {
            foreach (var list in lists)
                index.Match(list.maps, maps: true, byFolder: false);
        }

        internal bool Contains(int index, string path)
        {
            string key = Key(path);
            return lists[index].maps.Exists(previous => Paths.Equals(previous, key));
        }

        // 打开歌单浏览器时按当前曲库索引匹配一次。滚动复用行时不用逐个检查磁盘文件。
        internal Dictionary<string, float> Lengths(IReadOnlyList<BeatmapSet> catalog)
        {
            var lengths = new Dictionary<string, float>(Paths);
            foreach (var set in catalog)
            foreach (var map in set.Difficulties)
                lengths[Key(map.OsuFilePath)] = map.Length;
            return lengths;
        }

        // 歌单按难度展开。失效的条目仍占原位置，只允许编辑，不替换成同曲别的难度。
        internal List<BeatmapSet> Rows(int index, IReadOnlyList<BeatmapSet> catalog)
        {
            var available = new Dictionary<string, (BeatmapMetadata map, string background)>(Paths);
            foreach (var set in catalog)
            foreach (var map in set.Difficulties)
                available[Path.GetFullPath(map.OsuFilePath)] = (map, set.BackgroundPath);
            var rows = new List<BeatmapSet>();
            for (int i = 0; i < lists[index].Count; i++)
            {
                string path = MapPath(index, i);
                bool missing =
                    !available.TryGetValue(Path.GetFullPath(path), out var entry)
                    || !File.Exists(path);
                var map = entry.map;
                if (missing)
                    map = new BeatmapMetadata
                    {
                        Title = Path.GetFileNameWithoutExtension(path),
                        FolderPath = Path.GetDirectoryName(path),
                        OsuFilePath = path,
                    };
                rows.Add(
                    new BeatmapSet
                    {
                        Title = map.Title,
                        Artist = map.Artist,
                        FolderPath = map.FolderPath,
                        Missing = missing,
                        BackgroundPath = missing ? null : entry.background,
                        Difficulties = { map },
                    }
                );
            }
            return rows;
        }

        private bool EditMaps(int index, Func<List<string>, bool> edit)
        {
            if ((uint)index >= lists.Count)
                return false;
            var copy = new List<string>(lists[index].maps);
            if (!edit(copy))
                return false;
            var updated = new List<Playlist>(lists);
            updated[index] = new Playlist { name = lists[index].name, maps = copy };
            return Save(updated);
        }

        public bool AddMap(int index, string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return false;
            string key = Key(path);
            return ValidKey(key)
                && EditMaps(
                    index,
                    maps =>
                    {
                        if (maps.Exists(previous => Paths.Equals(previous, key)))
                            return false;
                        maps.Add(key);
                        return true;
                    }
                );
        }

        // 预览和确认使用同一次排序。同值保持相对顺序，失效谱面保留原位置。
        internal static BeatmapSet[] OrderedTracks(
            IReadOnlyList<BeatmapSet> rows,
            SongSortMode mode,
            bool descending,
            bool originalLanguage
        )
        {
            var valid = new List<int>();
            for (int i = 0; i < rows.Count; i++)
                if (!rows[i].Missing)
                    valid.Add(i);
            valid.Sort(
                (left, right) =>
                {
                    int order = SongLibraryQuery.CompareTracks(
                        rows[left].Difficulties[0],
                        rows[right].Difficulties[0],
                        mode,
                        originalLanguage
                    );
                    if (order == 0)
                        return left.CompareTo(right);
                    return descending ? -order : order;
                }
            );
            var sorted = new BeatmapSet[rows.Count];
            int item = 0;
            for (int i = 0; i < rows.Count; i++)
                sorted[i] = rows[i].Missing ? rows[i] : rows[valid[item++]];
            return sorted;
        }

        internal bool SaveTrackOrder(int index, IReadOnlyList<BeatmapSet> sorted)
        {
            return EditMaps(
                index,
                maps =>
                {
                    if (sorted.Count != maps.Count)
                        return false;
                    var remaining = new HashSet<string>(maps, Paths);
                    for (int i = 0; i < sorted.Count; i++)
                    {
                        var key = Key(sorted[i].Difficulties[0].OsuFilePath);
                        if (!remaining.Remove(key))
                            return false;
                        maps[i] = key;
                    }
                    return true;
                }
            );
        }

        public bool MoveMap(int index, int from, int to) =>
            EditMaps(index, maps => Reorder(maps, from, to));

        public bool RemoveMap(int index, int item) =>
            EditMaps(
                index,
                maps =>
                {
                    if ((uint)item >= maps.Count)
                        return false;
                    maps.RemoveAt(item);
                    return true;
                }
            );
    }
}
