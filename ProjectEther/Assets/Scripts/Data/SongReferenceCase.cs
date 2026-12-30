using System;
using System.Collections.Generic;
using System.IO;

namespace OsuVR
{
    /// <summary>只用这次扫描到的谱面校正存档引用的大小写。先找原拼写，歧义或缺谱时保留原键。</summary>
    internal sealed class SongReferenceCase
    {
        private readonly Dictionary<string, BeatmapSet> folders;
        private Dictionary<string, BeatmapSet> exact;

        internal SongReferenceCase(string root, IReadOnlyList<BeatmapSet> catalog)
        {
            string prefix = Path.GetFullPath(root).TrimEnd('/', '\\') + Path.DirectorySeparatorChar;
            folders = new Dictionary<string, BeatmapSet>(
                catalog.Count,
                StringComparer.OrdinalIgnoreCase
            );
            foreach (var set in catalog)
            {
                // ScanGrouped 只索引 Songs 的直接子目录，不从备份提供的路径访问磁盘。
                string path = set.FolderPath;
                if (
                    string.IsNullOrEmpty(path) || !path.StartsWith(prefix, StringComparison.Ordinal)
                )
                    continue;
                string name = path.Substring(prefix.Length);
                if (
                    name.Length == 0
                    || name == ".."
                    || name == "."
                    || name.Contains('/')
                    || name.Contains('\\')
                )
                    continue;
                if (folders.TryAdd(name, set))
                    continue;
                exact ??= new Dictionary<string, BeatmapSet>(StringComparer.Ordinal);
                if (folders[name] is BeatmapSet other)
                    exact[Path.GetFileName(other.FolderPath)] = other;
                exact[name] = set;
                folders[name] = null;
            }
        }

        // 最近按目录去重，歌单按整条难度路径去重。存档中有多种拼写时不合并。
        internal bool Match(List<string> keys, bool maps, bool byFolder)
        {
            if (keys.Count == 0 || folders.Count == 0)
                return false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> ambiguous = null;
            string Identity(string key) =>
                maps && byFolder ? key.Substring(0, key.LastIndexOf('/')) : key;
            foreach (var key in keys)
            {
                string id = Identity(key);
                if (!seen.Add(id))
                {
                    ambiguous ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    ambiguous.Add(id);
                }
            }

            bool changed = false;
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                if (ambiguous?.Contains(Identity(key)) == true)
                    continue;
                int slash = maps ? key.LastIndexOf('/') : -1;
                string name = maps ? key.Substring(0, slash) : key;
                if (
                    !folders.TryGetValue(name, out var set)
                    || (set == null && !exact.TryGetValue(name, out set))
                )
                    continue;
                string resolved = Path.GetFileName(set.FolderPath);
                if (maps)
                {
                    string file = FileName(set, key.Substring(slash + 1));
                    if (file == null)
                        continue;
                    resolved += "/" + file;
                }
                if (key == resolved)
                    continue;
                keys[i] = resolved;
                changed = true;
            }
            return changed;
        }

        private static string FileName(BeatmapSet set, string requested)
        {
            string candidate = null;
            bool ambiguous = false;
            foreach (var map in set.Difficulties)
            {
                string file = Path.GetFileName(map.OsuFilePath);
                if (file == requested)
                    return requested;
                if (string.Equals(file, requested, StringComparison.OrdinalIgnoreCase))
                {
                    ambiguous |= candidate != null;
                    candidate = file;
                }
            }
            return ambiguous ? null : candidate;
        }
    }
}
