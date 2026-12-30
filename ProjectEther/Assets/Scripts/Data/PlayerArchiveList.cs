using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using static OsuVR.PlayerArchiveJson;

namespace OsuVR
{
    internal sealed partial class PlayerArchive
    {
        internal enum SnapshotSource
        {
            Manual,
            Automatic,
            External,
        }

        internal sealed class Snapshot
        {
            internal readonly string Path;
            internal readonly DateTime ModifiedUtc;
            internal readonly SnapshotSource Source;

            internal readonly DateTime EstimatedUtc;
            internal DateTime CreatedUtc;
            internal string Platform;
            internal Error? IndexError;
            internal SnapshotCounts? ValidatedSummary;
            internal readonly string Id;
            internal bool ShowSeconds;
            internal string ShortId;
            internal string DisplayName;

            internal Snapshot(string path, DateTime modifiedUtc)
            {
                Path = path;
                ModifiedUtc = modifiedUtc;
                string name = System.IO.Path.GetFileName(path);
                Source =
                    BackupName.IsMatch(name) ? SnapshotSource.Automatic
                    : ManualBackupName.IsMatch(name) ? SnapshotSource.Manual
                    : SnapshotSource.External;
                EstimatedUtc = modifiedUtc;
                if (Source != SnapshotSource.External)
                {
                    Id = name.Substring(name.Length - 36, 32);
                    if (
                        DateTime.TryParseExact(
                            name.Substring(name.Length - 52, 15),
                            "yyyyMMdd-HHmmss",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                            out var utc
                        )
                    )
                        EstimatedUtc = utc;
                }
                CreatedUtc = EstimatedUtc;
            }
        }

        internal readonly struct SnapshotCounts
        {
            internal readonly long ScoreCount;
            internal readonly int FavoriteCount;
            internal readonly int PlaylistCount;

            internal SnapshotCounts(Summary summary)
            {
                ScoreCount = summary.ScoreCount;
                FavoriteCount = summary.FavoriteCount;
                PlaylistCount = summary.PlaylistCount;
            }
        }

        // 仅供列表显示，不保留可用于还原的 Preview 或指纹。
        private static readonly ConcurrentDictionary<
            string,
            (DateTime ModifiedUtc, long Length, SnapshotCounts Counts)
        > SnapshotSummaries = new ConcurrentDictionary<string, (DateTime, long, SnapshotCounts)>(
            StringComparer.Ordinal
        );

        internal static (DateTime ModifiedUtc, long Length)? ReadSnapshotStamp(string path)
        {
            try
            {
                var file = new FileInfo(path);
                return (file.LastWriteTimeUtc, file.Length);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        internal static SnapshotCounts? RememberSnapshotSummary(
            string path,
            (DateTime ModifiedUtc, long Length)? stamp,
            Summary summary
        )
        {
            if (!stamp.HasValue || !stamp.Equals(ReadSnapshotStamp(path)))
                return null;

            var counts = new SnapshotCounts(summary);
            SnapshotSummaries[path] = (stamp.Value.ModifiedUtc, stamp.Value.Length, counts);
            return counts;
        }

        internal static void ForgetSnapshotSummary(string path) =>
            SnapshotSummaries.TryRemove(path, out _);

        private static readonly System.Text.RegularExpressions.Regex ManualBackupName =
            new System.Text.RegularExpressions.Regex(
                @"\AEther-backup-[0-9]{8}-[0-9]{6}-[0-9a-f]{32}\.zip\z"
            );

        // 枚举阶段只读取目录属性。页码切换时才打开当前可见 ZIP 的清单和设置摘要。
        internal Task<List<Snapshot>> ListAsync() =>
            Task.Run(() =>
            {
                CheckAncestors(backups);
                var snapshots = new List<Snapshot>();
                var paths = Exists(backups, true)
                    ? Directory.EnumerateFiles(backups)
                    : Enumerable.Empty<string>();
                foreach (string path in paths)
                {
                    if (
                        !path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(path, journalPath, StringComparison.OrdinalIgnoreCase)
                    )
                        continue;

                    var snapshot = new Snapshot(path, File.GetLastWriteTimeUtc(path));
                    snapshots.Add(snapshot);
                }

                snapshots.Sort(
                    (a, b) =>
                    {
                        int time = b.ModifiedUtc.CompareTo(a.ModifiedUtc);
                        return time != 0 ? time : StringComparer.Ordinal.Compare(a.Path, b.Path);
                    }
                );
                var listedPaths = new HashSet<string>(
                    snapshots.Select(item => item.Path),
                    StringComparer.Ordinal
                );
                foreach (string path in SnapshotSummaries.Keys)
                    if (Path.GetDirectoryName(path) == backups && !listedPaths.Contains(path))
                        ForgetSnapshotSummary(path);

                return snapshots;
            });

        internal static Task InspectPageAsync(List<Snapshot> snapshots, int start, int count) =>
            Task.Run(() =>
            {
                for (int i = start; i < snapshots.Count && i - start < count; i++)
                    Inspect(snapshots[i]);
            });

        internal static void UpdateSnapshotLabels(List<Snapshot> snapshots)
        {
            var generated = snapshots.Where(item => item.Id != null);
            foreach (
                var minute in generated.GroupBy(item =>
                    item.CreatedUtc.ToLocalTime().Ticks / TimeSpan.TicksPerMinute
                )
            )
            {
                bool showSeconds = minute.Skip(1).Any();
                foreach (var item in minute)
                {
                    item.ShowSeconds = showSeconds;
                    item.ShortId = null;
                }
                if (!showSeconds)
                    continue;

                foreach (
                    var second in minute.GroupBy(item =>
                        item.CreatedUtc.ToLocalTime().Ticks / TimeSpan.TicksPerSecond
                    )
                )
                {
                    var items = second
                        .OrderBy(item => item.Id, StringComparer.Ordinal)
                        .ThenBy(item => item.Path, StringComparer.Ordinal)
                        .ToArray();
                    if (items.Length < 2)
                        continue;

                    for (int i = 0; i < items.Length; i++)
                    {
                        string id = items[i].Id;
                        int before = i > 0 ? CommonPrefix(id, items[i - 1].Id) : 0;
                        int after = i + 1 < items.Length ? CommonPrefix(id, items[i + 1].Id) : 0;
                        int shared = Math.Max(before, after);
                        items[i].ShortId =
                            shared < id.Length
                                ? id.Substring(0, Math.Max(4, shared + 1))
                                : id.Substring(0, 4)
                                    + "-"
                                    + (i + 1).ToString(CultureInfo.InvariantCulture);
                    }
                }
            }
        }

        private static int CommonPrefix(string first, string second)
        {
            int length = 0;
            while (length < first.Length && first[length] == second[length])
                length++;
            return length;
        }

        private static void Inspect(Snapshot snapshot)
        {
            snapshot.CreatedUtc = snapshot.EstimatedUtc;
            snapshot.Platform = null;
            snapshot.IndexError = null;
            snapshot.ValidatedSummary = null;

            try
            {
                CheckAncestors(Path.GetDirectoryName(snapshot.Path));
                Exists(snapshot.Path, false);
                var stamp = ReadSnapshotStamp(snapshot.Path);
                using var stream = new FileStream(
                    snapshot.Path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read
                );
                if (stream.Length > PayloadLimit + ManifestLimit + 8 * 1024 * 1024)
                    throw new InvalidDataException("ZIP 超出大小限制");

                var checksums = ReadZipDirectory(stream, FileCountLimit + 1);
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read, true);
                var manifest = Read(
                    ReadZipEntry(zip.GetEntry(ManifestName), checksums, ManifestLimit)
                );
                if (String(manifest.Field("format")) != ArchiveFormat)
                    throw new InvalidDataException("ZIP 类型未知");
                long version = Integer(manifest.Field("version"));
                if (version > Version)
                    throw Failure(Error.UnsupportedVersion, "备份由较新版本创建");
                if (version != Version)
                    throw new InvalidDataException("备份版本无效");

                long ticks = Integer(manifest.Field("createdUtcTicks"));
                if (ticks <= 0 || ticks > DateTime.MaxValue.Ticks)
                    throw new InvalidDataException("备份时间无效");
                var settings = Read(
                    ReadZipEntry(zip.GetEntry(SettingsName), checksums, SettingsLimit)
                );
                string platform = String(settings.Field("sourcePlatform"));
                if (platform != "windows" && platform != "android")
                    throw new InvalidDataException("备份平台无效");

                snapshot.CreatedUtc = new DateTime(ticks, DateTimeKind.Utc);
                snapshot.Platform = platform;
                if (SnapshotSummaries.TryGetValue(snapshot.Path, out var cached))
                {
                    if (
                        stamp.HasValue
                        && stamp.Value == (cached.ModifiedUtc, cached.Length)
                        && stamp.Equals(ReadSnapshotStamp(snapshot.Path))
                    )
                        snapshot.ValidatedSummary = cached.Counts;
                    else
                        ForgetSnapshotSummary(snapshot.Path);
                }
            }
            catch (ArchiveException ex)
            {
                snapshot.IndexError = ex.Kind;
            }
            catch (Exception ex) when (IsFormatError(ex))
            {
                snapshot.IndexError = Error.InvalidArchive;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                snapshot.IndexError = Error.IoFailure;
            }

            if (snapshot.IndexError.HasValue)
                ForgetSnapshotSummary(snapshot.Path);
        }

        internal Task<Summary> ReadCurrentSummaryAsync(string settings, Action<string> validate) =>
            Run(main =>
            {
                RequireNoJournal();
                var current = ReadCurrent(settings, main, validate, out _, false);
                return new Summary(current.CreatedUtc, Describe(current));
            });
    }
}
