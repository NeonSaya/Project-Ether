using System.Collections.Generic;
using UnityEngine;

namespace OsuVR
{
    /// <summary>按曲目目录洗牌。只保留路径，选歌场景重建和更换排序不会重抽。</summary>
    internal sealed class SongShuffle
    {
        private readonly HashSet<string> pool = new();
        private readonly HashSet<string> drawn = new();
        private readonly List<int> choices = new();

        internal BeatmapSet Draw(List<BeatmapSet> songs, BeatmapSet current)
        {
            if (songs.Count == 1)
                return songs[0];
            if (pool.Count != songs.Count || songs.Exists(song => !pool.Contains(song.FolderPath)))
            {
                pool.Clear();
                drawn.Clear();
                foreach (var song in songs)
                    pool.Add(song.FolderPath);
            }

            choices.Clear();
            for (int i = 0; i < songs.Count; i++)
                if (songs[i] != current && !drawn.Contains(songs[i].FolderPath))
                    choices.Add(i);

            // 手动选中了本轮唯一剩下的曲目时也直接换轮，避免连续点到同一首。
            if (choices.Count == 0)
            {
                drawn.Clear();
                for (int i = 0; i < songs.Count; i++)
                    if (songs[i] != current)
                        choices.Add(i);
            }
            var next = songs[choices[Random.Range(0, choices.Count)]];
            drawn.Add(next.FolderPath);
            return next;
        }
    }
}
