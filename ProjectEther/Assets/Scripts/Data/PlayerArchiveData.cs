using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using static OsuVR.PlayerArchiveJson;

namespace OsuVR
{
    internal sealed partial class PlayerArchive
    {
        private static readonly HashSet<string> ScoreTextFields = new HashSet<string>(
            StringComparer.Ordinal
        )
        {
            "songTitle",
            "songTitleUnicode",
            "songArtist",
            "songArtistUnicode",
            "difficultyName",
            "mapperName",
            "rank",
            "modString",
        };
        private static readonly HashSet<string> ScoreCountFields = new HashSet<string>(
            StringComparer.Ordinal
        )
        {
            "maxCombo",
            "totalNotes",
            "hit300",
            "hit100",
            "hit50",
            "hitMiss",
            "totalTicks",
            "ticksHit",
            "totalSliders",
            "slidersPerfect",
            "slidersOk",
            "slidersMiss",
            "spinnerBonus",
            "totalJudgements",
            "perfectJudgements",
        };
        private static readonly char[] WindowsPathCharacters =
        {
            ':',
            '<',
            '>',
            '"',
            '|',
            '?',
            '*',
        };
        private static readonly HashSet<string> ReservedPathComponents = new HashSet<string>(
            new[]
            {
                "CON",
                "PRN",
                "AUX",
                "NUL",
                "CONIN$",
                "CONOUT$",
                "COM1",
                "COM2",
                "COM3",
                "COM4",
                "COM5",
                "COM6",
                "COM7",
                "COM8",
                "COM9",
                "LPT1",
                "LPT2",
                "LPT3",
                "LPT4",
                "LPT5",
                "LPT6",
                "LPT7",
                "LPT8",
                "LPT9",
                "COM¹",
                "COM²",
                "COM³",
                "LPT¹",
                "LPT²",
                "LPT³",
            },
            StringComparer.OrdinalIgnoreCase
        );

        private Package ReadIncoming(
            string path,
            SynchronizationContext main,
            Action<string> validateSettings,
            out Preview preview
        )
        {
            try
            {
                var package = OpenPackage(path, false, true);
                ValidateSettings(main, validateSettings, Text(package), Error.InvalidArchive);
                var settings = Read(package.Files[SettingsName]);
                settings.TryGetValue("sourcePlatform", out object source);
                preview = new Preview(
                    path,
                    package.Fingerprint,
                    package.CreatedUtc,
                    Describe(package, windowsPaths, !Equals(source, "windows"))
                );
                return package;
            }
            catch (Exception ex) when (IsFormatError(ex))
            {
                throw Failure(Error.InvalidArchive, "备份格式无效或文件已损坏", ex);
            }
        }

        private Package ReadCurrent(
            string settings,
            SynchronizationContext main,
            Action<string> validateSettings,
            out Package journal,
            bool retainRaw
        )
        {
            var current = ScanCurrent(
                settings,
                main,
                validateSettings,
                out var raw,
                out int damaged
            );
            if (damaged != 0)
                throw Failure(Error.CurrentDataInvalid, "当前存档与回退副本均无法读取");
            journal = retainRaw ? raw : null;
            return current;
        }

        private Package ScanCurrent(
            string settings,
            SynchronizationContext main,
            Action<string> validateSettings,
            out Package journal,
            out int damaged
        )
        {
            try
            {
                byte[] settingBytes = ReadCurrentSettings(settings, main, validateSettings);
                var existing = FindOwned(out bool hasScoreDirectory);
                journal = new Package { HadScoreDirectory = hasScoreDirectory };
                journal.Files.Add(SettingsName, settingBytes);
                long journalSize = settingBytes.Length;
                foreach (string name in existing)
                {
                    byte[] bytes = ReadLocalFile(DiskPath(name));
                    RejectNewerLocal(bytes);
                    journalSize += bytes.Length;
                    if (journalSize > 2 * PayloadLimit)
                        throw new InvalidDataException("当前存档和回退副本总大小超限");
                    journal.Files.Add(name, bytes);
                }

                var primaryNames = new HashSet<string>(
                    existing.Select(PrimaryName),
                    StringComparer.Ordinal
                );
                if (primaryNames.Count + 1 > FileCountLimit)
                    throw new InvalidDataException("当前成绩文件数量超限");
                var current = new Package { CreatedUtc = journal.CreatedUtc };
                current.Files.Add(SettingsName, settingBytes);
                damaged = 0;
                long size = settingBytes.Length;
                foreach (string name in primaryNames)
                {
                    journal.Files.TryGetValue(name, out byte[] primary);
                    journal.Files.TryGetValue(name + BackupSuffix, out byte[] backup);
                    bool primaryValid = ValidCurrentFile(name, primary);
                    bool backupValid = ValidCurrentFile(name, backup);
                    if (!primaryValid && !backupValid)
                    {
                        damaged++;
                        continue;
                    }
                    byte[] readable = primaryValid ? primary : backup;
                    size += readable.Length;
                    if (size > PayloadLimit)
                        throw new InvalidDataException("当前存档总大小超限");
                    current.Files.Add(name, readable);
                }
                return current;
            }
            catch (Exception ex)
                when (IsFormatError(ex) || ex is ArchiveException { Kind: Error.UnsupportedVersion }
                )
            {
                throw Failure(Error.CurrentDataInvalid, "当前存档无法完整备份，已保留原件", ex);
            }
        }

        private static string PrimaryName(string name) =>
            name.EndsWith(BackupSuffix, StringComparison.Ordinal)
                ? name.Substring(0, name.Length - BackupSuffix.Length)
                : name;

        private static void RejectNewerLocal(byte[] bytes)
        {
            if (HasNewerVersion(bytes, Version))
                throw Failure(Error.CurrentDataInvalid, "本机存在较新版存档，已保留原件");
        }

        private static string ReviewFingerprint(Package journal)
        {
            var stamps = new StringBuilder(journal.HadScoreDirectory ? "1\n" : "0\n");
            foreach (var pair in journal.Files.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                stamps.Append(pair.Key).Append(':').Append(Digest(pair.Value)).Append('\n');
            return Digest(Encode(stamps.ToString()));
        }

        private static byte[] ReadCurrentSettings(
            string settings,
            SynchronizationContext main,
            Action<string> validateSettings
        )
        {
            if (settings == null || settings.Length > SettingsLimit)
                throw new InvalidDataException("当前设置缺失或超限");
            byte[] bytes = Encode(settings);
            if (bytes.Length > SettingsLimit)
                throw new InvalidDataException("当前设置大小超限");
            Read(bytes);
            ValidateSettings(main, validateSettings, settings, Error.CurrentDataInvalid);
            return bytes;
        }

        private Package ReadEmergency(
            string settings,
            SynchronizationContext main,
            Action<string> validateSettings
        )
        {
            ScanCurrent(settings, main, validateSettings, out var snapshot, out _);
            snapshot.IsRescue = true;
            return snapshot;
        }

        private static byte[] ReadLocalFile(string path)
        {
            Exists(path, false);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > FileLimit)
                throw new InvalidDataException("当前存档文件超限");
            return ReadExactly(stream, (int)stream.Length);
        }

        private static bool ValidCurrentFile(string name, byte[] bytes)
        {
            if (bytes == null)
                return false;
            try
            {
                DescribeFile(new Counts(), name, bytes);
                return true;
            }
            catch (Exception ex)
                when (ex is InvalidDataException
                    || ex is DecoderFallbackException
                    || ex is OverflowException
                )
            {
                return false;
            }
        }

        private static bool IsFormatError(Exception ex) =>
            ex is InvalidDataException
            || ex is EndOfStreamException
            || ex is DecoderFallbackException
            || ex is EncoderFallbackException
            || ex is InvalidSongPathException
            || ex is LimitExceededException
            || ex is OverflowException;

        private sealed class InvalidSongPathException : Exception
        {
            internal InvalidSongPathException(string message)
                : base(message) { }
        }

        private static void ValidateSettings(
            SynchronizationContext main,
            Action<string> validate,
            string json,
            Error error
        )
        {
            try
            {
                OnMain(
                    main,
                    () =>
                    {
                        validate(json);
                        return true;
                    }
                );
            }
            catch (NotSupportedException ex) when (error == Error.InvalidArchive)
            {
                throw Failure(Error.UnsupportedVersion, "备份设置版本较新", ex);
            }
            catch (Exception ex)
            {
                throw Failure(error, "设置快照格式无效", ex);
            }
        }

        private static Counts Describe(
            Package package,
            bool windows = false,
            bool checkSharedAliases = false
        )
        {
            var summary = new Counts();
            var aliases = windows && checkSharedAliases ? new WindowsPathAliases(null) : null;
            foreach (var pair in package.Files)
                if (pair.Key != SettingsName)
                    DescribeFile(summary, pair.Key, pair.Value, windows, aliases);
            return summary;
        }

        private static void DescribeFile(
            Counts summary,
            string name,
            byte[] bytes,
            bool windows = false,
            WindowsPathAliases aliases = null
        )
        {
            var document = Read(bytes);
            long version = Integer(document.Field("version"));
            if (version > Version)
                throw Failure(Error.UnsupportedVersion, "存档文件版本较新");
            if (version != Version)
                throw new InvalidDataException("存档文件版本无效");

            switch (name)
            {
                case FavoriteName:
                    document.Fields("version", "folderKeys");
                    summary.FavoriteCount = CountPaths(
                        Array(document.Field("folderKeys")),
                        false,
                        false,
                        windows,
                        aliases
                    );
                    return;
                case RecentName:
                    document.Fields("version", "maps");
                    summary.RecentCount = CountPaths(
                        Array(document.Field("maps")),
                        true,
                        true,
                        windows,
                        aliases
                    );
                    if (summary.RecentCount > 50)
                        throw new InvalidDataException("最近记录数量超限");
                    return;
                case PlaylistName:
                    document.Fields("version", "lists");
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (object item in Array(document.Field("lists")))
                    {
                        var list = Object(item);
                        list.Fields("name", "maps");
                        string title = String(list.Field("name"));
                        if (
                            string.IsNullOrWhiteSpace(title)
                            || title.Length > SongPlaylistStore.MaxNameLength
                            || title != title.Trim()
                            || title.Any(char.IsControl)
                            || !names.Add(title)
                        )
                            throw new InvalidDataException("歌单名称无效或重复");
                        summary.PlaylistTrackCount += CountPaths(
                            Array(list.Field("maps")),
                            true,
                            false,
                            windows,
                            aliases,
                            playlist: true
                        );
                    }
                    summary.PlaylistCount = names.Count;
                    return;
                default:
                    document.Fields("version", "scores");
                    summary.ScoreCount += CountScores(Array(document.Field("scores")));
                    summary.BoardCount++;
                    return;
            }
        }

        private static int CountPaths(
            List<object> keys,
            bool beatmap,
            bool uniqueByFolder,
            bool windows,
            WindowsPathAliases aliases,
            bool playlist = false
        )
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var windowsKeys = windows
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : null;
            foreach (object item in keys)
            {
                string key = String(item);
                string[] parts = key.Split('/');
                if (
                    key.Length == 0
                    || key.Contains('\\')
                    || key.Contains('\0')
                    || (playlist && key.Contains(':'))
                    || (key.Length >= 3 && IsAsciiLetter(key[0]) && key[1] == ':' && key[2] == '/')
                    || (
                        beatmap
                        && (
                            key.IndexOf('/') <= 0
                            || !key.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)
                        )
                    )
                    || parts.Any(part => part.Length == 0 || part == "." || part == "..")
                )
                    throw new InvalidSongPathException("曲库引用不是有效的 Songs 相对路径");
                string identity = uniqueByFolder ? key.Substring(0, key.LastIndexOf('/')) : key;
                if (!seen.Add(identity))
                    throw new InvalidSongPathException("曲库引用重复");
                if (windows)
                {
                    if (
                        key.IndexOfAny(WindowsPathCharacters) >= 0
                        || key.Any(c => c < ' ')
                        || parts.Any(InvalidPathComponent)
                        || !windowsKeys.Add(identity)
                    )
                        throw Failure(
                            Error.IncompatiblePaths,
                            "曲库引用在目标 Windows 上无效或发生合并"
                        );
                    aliases?.Add(parts);
                }
            }
            return seen.Count;
        }

        private static bool IsAsciiLetter(char value) =>
            (value >= 'A' && value <= 'Z') || (value >= 'a' && value <= 'z');

        private sealed class WindowsPathAliases
        {
            private readonly string spelling;
            private Dictionary<string, WindowsPathAliases> children;

            internal WindowsPathAliases(string spelling) => this.spelling = spelling;

            internal void Add(string[] parts)
            {
                var node = this;
                foreach (string part in parts)
                {
                    node.children ??= new Dictionary<string, WindowsPathAliases>(
                        StringComparer.OrdinalIgnoreCase
                    );
                    if (!node.children.TryGetValue(part, out var child))
                    {
                        child = new WindowsPathAliases(part);
                        node.children.Add(part, child);
                    }
                    else if (child.spelling != part)
                        throw Failure(
                            Error.IncompatiblePaths,
                            "曲库引用在目标 Windows 上发生大小写合并"
                        );
                    node = child;
                }
            }
        }

        private static bool InvalidPathComponent(string part)
        {
            if (
                part.EndsWith(".", StringComparison.Ordinal)
                || part.EndsWith(" ", StringComparison.Ordinal)
            )
                return true;
            int dot = part.IndexOf('.');
            return ReservedPathComponents.Contains(
                dot < 0 ? part : part.Substring(0, dot).TrimEnd()
            );
        }

        private static int CountScores(List<object> scores)
        {
            long previous = long.MaxValue;
            var ids = new HashSet<Guid>();
            foreach (object item in scores)
            {
                var entry = Object(item);
                entry.Fields("id", "player", "utcTicks", "result");
                long ticks = Integer(entry.Field("utcTicks"));
                var result = Object(entry.Field("result"));
                long finalScore = Integer(result.Field("finalScore"));
                if (
                    finalScore < 0
                    || finalScore > previous
                    || ticks <= 0
                    || ticks > DateTime.MaxValue.Ticks
                    || !Guid.TryParseExact(String(entry.Field("id")), "N", out Guid id)
                    || !ids.Add(id)
                    || string.IsNullOrWhiteSpace(String(entry.Field("player")))
                )
                    throw new InvalidDataException("成绩顺序或记录标识无效");
                previous = finalScore;
                foreach (var field in result)
                    ValidateScoreField(field);
            }
            return scores.Count;
        }

        private static void ValidateScoreField(KeyValuePair<string, object> field)
        {
            switch (field.Key)
            {
                case "finalScore":
                    return;
                case "isAutoPlay":
                    if (field.Value is false)
                        return;
                    break;
                case "isFullCombo":
                case "isPerfectPlay":
                    if (field.Value is bool)
                        return;
                    break;
                case "accuracy":
                    double accuracy = Decimal(field.Value);
                    if (accuracy >= 0 && accuracy <= 1)
                        return;
                    break;
                case "playTime":
                case "scoreMultiplier":
                    double scalar = Decimal(field.Value);
                    if (scalar >= 0 && scalar <= float.MaxValue)
                        return;
                    break;
                default:
                    if (
                        ScoreTextFields.Contains(field.Key)
                        && (field.Value == null || field.Value is string)
                    )
                        return;
                    if (ScoreCountFields.Contains(field.Key))
                    {
                        long count = Integer(field.Value);
                        if (count >= 0 && count <= int.MaxValue)
                            return;
                    }
                    break;
            }
            throw new InvalidDataException("成绩字段无效或未知");
        }
    }
}
