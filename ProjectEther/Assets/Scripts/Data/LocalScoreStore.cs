using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

namespace OsuVR
{
    /// <summary>每份难度文件独立存档。曲库索引可以重建，成绩不能随索引或歌单一起清空。</summary>
    internal sealed class LocalScoreStore
    {
        private const string NicknameKey = "LocalScoreNickname";
        private const string DefaultName = "Ether";
        internal const int NameLimit = 24;
        private static LocalScoreStore current;
        internal static LocalScoreStore Current =>
            current ??= new LocalScoreStore(Path.Combine(PlayerDataRecovery.Root, "LocalScores"));

        internal static string Nickname => PlayerPrefs.GetString(NicknameKey, DefaultName);

        internal static void SetNickname(string name)
        {
            name = name.Trim();
            PlayerPrefs.SetString(NicknameKey, name.Length == 0 ? DefaultName : name);
            PlayerPrefs.Save();
        }

        [Serializable]
        internal sealed class Entry
        {
            public string id;
            public string player;
            public long utcTicks;
            public ResultData result;

            internal string Date =>
                new DateTime(utcTicks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        }

        [Serializable]
        internal sealed class Board
        {
            public int version;
            public List<Entry> scores;

            [NonSerialized]
            internal string path;

            [NonSerialized]
            internal bool primaryValid;
            internal Entry Best => scores.Count == 0 ? null : scores[0];
        }

        // 只有成功落盘才给出比较结果。首次完成时没有旧纪录。
        internal sealed class Comparison
        {
            internal string EntryId;
            internal long? Difference;
        }

        private readonly string directory;
        internal string ScoreDirectory => directory;
        private Task tail = Task.CompletedTask;

        internal LocalScoreStore(string directory) => this.directory = directory;

        // 主线程按交互顺序入队，磁盘访问、解析和写入交给后台。返回选歌时不会抢在上一局保存之前读榜。
        internal Task<T> Enqueue<T>(Func<T> work)
        {
            var task = tail.ContinueWith(
                _ =>
                {
                    try
                    {
                        return work();
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[LocalScores] 本地成绩操作失败: {ex.Message}");
                        return default;
                    }
                },
                TaskScheduler.Default
            );
            tail = task;
            return task;
        }

        private string FileFor(string beatmap)
        {
            using var stream = File.OpenRead(beatmap);
            using var hash = SHA256.Create();
            string key = BitConverter
                .ToString(hash.ComputeHash(stream))
                .Replace("-", "")
                .ToLowerInvariant();
            return Path.Combine(directory, key + ".json");
        }

        // 载谱时锁定难度，演奏后即使文件被改名也不改变本局归属。
        internal Task<string> Identify(string beatmap) => Enqueue(() => FileFor(beatmap));

        internal Task<Board> Load(string beatmap) => Enqueue(() => Read(FileFor(beatmap)));

        internal Task<Comparison> Record(Task<string> file, string player, ResultData result)
        {
            if (result.isAutoPlay || file == null)
                return null;
            var entry = new Entry
            {
                id = Guid.NewGuid().ToString("N"),
                player = player,
                utcTicks = DateTime.UtcNow.Ticks,
                result = result,
            };
            return Enqueue(() =>
            {
                if (file.Result == null)
                    return null;
                Board board = Read(file.Result);
                long? previous = board.Best?.result.finalScore;
                // 插到第一个不高于本局的位置，同分只看入榜先后，不受系统时钟回拨影响。
                int index = board.scores.FindIndex(other =>
                    other.result.finalScore <= result.finalScore
                );
                board.scores.Insert(index < 0 ? board.scores.Count : index, entry);
                Save(board, false);
                return new Comparison
                {
                    EntryId = entry.id,
                    Difference = result.finalScore - previous,
                };
            });
        }

        internal Task<Board> Delete(Board shown, string id) =>
            Enqueue(() =>
            {
                Board latest = Read(shown.path);
                int index = latest.scores.FindIndex(entry => entry.id == id);
                if (index >= 0)
                {
                    latest.scores.RemoveAt(index);
                    Save(latest, true);
                }
                return latest;
            });

        // 仅处理本模块生成的文件，包含回退副本。昵称存放在单独的偏好键中。
        internal Task<bool> Clear() =>
            Enqueue(() =>
            {
                if (!Directory.Exists(directory))
                    return true;
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                    return false;
                var owned = new Regex(
                    @"\A[0-9a-f]{64}\.json(?:\.tmp|\.bak|\.invalid-[0-9a-f]{32})?\z"
                );
                foreach (string path in Directory.GetFiles(directory))
                    if (owned.IsMatch(Path.GetFileName(path)))
                        File.Delete(path);
                return true;
            });

        internal static Board Read(string path)
        {
            string backup = path + ".bak";
            bool primary = File.Exists(path);
            if (!primary && !File.Exists(backup))
                return new Board
                {
                    version = 1,
                    path = path,
                    scores = new List<Entry>(),
                };

            var board = primary ? Parse(path) : null;
            bool valid = board != null;
            if (!valid && File.Exists(backup))
                board = Parse(backup);
            if (board == null)
                throw new InvalidDataException("成绩与备份均无法读取，保留原件");
            board.path = path;
            board.primaryValid = valid;
            return board;
        }

        internal static Board Parse(string path)
        {
            Board board;
            try
            {
                board = JsonUtility.FromJson<Board>(File.ReadAllText(path));
            }
            catch (ArgumentException)
            {
                return null;
            }
            if (board != null && board.version > 1)
                throw new InvalidDataException("不支持新版成绩存档");
            if (board == null || board.version != 1 || board.scores == null)
                return null;
            long last = long.MaxValue;
            var ids = new HashSet<string>();
            foreach (var entry in board.scores)
            {
                var result = entry?.result;
                if (
                    result == null
                    || result.isAutoPlay
                    || result.finalScore < 0
                    || result.finalScore > last
                    || !Guid.TryParseExact(entry.id, "N", out _)
                    || !ids.Add(entry.id)
                    || string.IsNullOrWhiteSpace(entry.player)
                    || entry.utcTicks <= 0
                    || entry.utcTicks > DateTime.MaxValue.Ticks
                )
                    return null;
                last = result.finalScore;
            }
            return board;
        }

        private static void Save(Board board, bool deleting)
        {
            string path = board.path;
            SongLibraryFile.Write(path, JsonUtility.ToJson(board), board.primaryValid);
            // 删除的记录不能从上一次备份中复活。新建的榜也保留一份可读副本。
            if (deleting || !File.Exists(path + ".bak"))
                File.Copy(path, path + ".bak", true);
        }
    }
}
