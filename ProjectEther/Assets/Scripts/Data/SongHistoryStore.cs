using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OsuVR
{
    /// <summary>按曲目去重，保存相对于 Songs 的最后一个难度路径，最新的在前。</summary>
    internal sealed class SongHistoryStore
    {
        private const int Limit = 50;

        [Serializable]
        private sealed class Document
        {
            public int version;
            public List<string> maps;
        }

        private static readonly StringComparer Paths =
            Path.DirectorySeparatorChar == '\\'
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal;
        private readonly string root;
        private readonly string filePath;
        private readonly List<string> folders = new List<string>();
        private readonly Dictionary<string, string> lastMaps = new Dictionary<string, string>(
            Paths
        );
        private bool primaryValid;
        private bool canWrite = true;

        internal static SongHistoryStore Open() =>
            new SongHistoryStore(
                Path.Combine(Application.persistentDataPath, "Songs"),
                Path.Combine(Application.persistentDataPath, "song_recent.json")
            );

        public SongHistoryStore(string songsDirectory, string storagePath)
        {
            root = Path.GetFullPath(songsDirectory);
            filePath = storagePath;
            primaryValid = TryLoad(filePath);
            if (!primaryValid && canWrite)
                TryLoad(filePath + ".bak");
        }

        private bool TryLoad(string path)
        {
            if (!File.Exists(path))
                return false;
            try
            {
                var doc = JsonUtility.FromJson<Document>(File.ReadAllText(path));
                if (doc != null && doc.version > 1)
                {
                    canWrite = false;
                    Debug.LogWarning("[SongHistory] 最近游玩文件版本较新，保留文件并暂停写入");
                    return false;
                }
                if (doc == null || doc.version != 1 || doc.maps == null)
                    return false;
                SetMaps(doc.maps);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    $"[SongHistory] 最近游玩读取失败，将尝试备份: {exception.Message}"
                );
                return false;
            }
        }

        private static bool IsSongPath(string map) =>
            !string.IsNullOrEmpty(map)
            && !map.Contains('\0')
            && !Path.IsPathRooted(map)
            && map.IndexOf('/') > 0
            && map.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)
            && Array.IndexOf(map.Split('/'), "..") < 0
            && !map.Contains('\\');

        private void SetMaps(List<string> maps)
        {
            folders.Clear();
            lastMaps.Clear();
            foreach (var map in maps)
            {
                if (!IsSongPath(map))
                    continue;
                var folder = Path.GetDirectoryName(Path.Combine(root, map));
                if (lastMaps.TryAdd(folder, map))
                    folders.Add(folder);
                if (folders.Count == Limit)
                    break;
            }
        }

        internal void MatchCatalog(SongReferenceCase index)
        {
            if (folders.Count == 0)
                return;
            var maps = folders.ConvertAll(folder => lastMaps[folder]);
            if (index.Match(maps, maps: true, byFolder: true))
                SetMaps(maps);
        }

        public bool Record(string path)
        {
            if (!canWrite || string.IsNullOrEmpty(path))
                return false;
            try
            {
                string map = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (!IsSongPath(map))
                    return false;
                string folder = Path.GetDirectoryName(Path.GetFullPath(path));
                if (folders.Count > 0 && Paths.Equals(lastMaps[folders[0]], map))
                    return true;
                var maps = new List<string> { map };
                foreach (var previous in folders)
                    if (!Paths.Equals(previous, folder) && maps.Count < Limit)
                        maps.Add(lastMaps[previous]);
                string json = JsonUtility.ToJson(new Document { version = 1, maps = maps });
                SongLibraryFile.Write(filePath, json, primaryValid);
                primaryValid = true;
                SetMaps(maps);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[SongHistory] 最近游玩保存失败: {exception.Message}");
                return false;
            }
        }

        public List<BeatmapSet> InPlayOrder(IReadOnlyList<BeatmapSet> catalog)
        {
            var available = new Dictionary<string, BeatmapSet>(Paths);
            foreach (var set in catalog)
            {
                string folder = Path.GetFullPath(set.FolderPath);
                if (lastMaps.ContainsKey(folder))
                    available[folder] = set;
            }
            var result = new List<BeatmapSet>();
            foreach (var folder in folders)
                if (available.TryGetValue(folder, out var set))
                    result.Add(set);
            return result;
        }

        public BeatmapMetadata PreferredDifficulty(BeatmapSet set)
        {
            if (lastMaps.TryGetValue(Path.GetFullPath(set.FolderPath), out var map))
            {
                string name = Path.GetFileName(map);
                foreach (var diff in set.Difficulties)
                    if (Paths.Equals(Path.GetFileName(diff.OsuFilePath), name))
                        return diff;
            }
            return set.GetDefaultDifficulty();
        }
    }
}
