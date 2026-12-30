using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OsuVR
{
    /// <summary>离线备份与全量恢复。普通入口从主线程调用，并在完成前暂停收藏、最近和歌单写入。</summary>
    internal sealed partial class PlayerArchive
    {
        internal enum Error
        {
            InvalidArchive,
            UnsupportedVersion,
            CurrentDataInvalid,
            IoFailure,
            SettingsFailure,
            RecoveryRequired,
            IncompatiblePaths,
            OtherInstance,
            CurrentDataChanged,
        }

        internal sealed class ArchiveException : Exception
        {
            internal Error Kind { get; }
            internal string AutomaticBackupPath { get; }

            internal ArchiveException(Error kind, string message, Exception cause, string backup)
                : base(message, cause)
            {
                Kind = kind;
                AutomaticBackupPath = backup;
            }
        }

        internal class Summary
        {
            private readonly Counts counts;

            public DateTime CreatedUtc { get; }
            public long ScoreCount => counts.ScoreCount;
            public int BoardCount => counts.BoardCount;
            public int FavoriteCount => counts.FavoriteCount;
            public int RecentCount => counts.RecentCount;
            public int PlaylistCount => counts.PlaylistCount;
            public int PlaylistTrackCount => counts.PlaylistTrackCount;

            internal Summary(DateTime createdUtc, Counts counts)
            {
                CreatedUtc = createdUtc;
                this.counts = counts;
            }
        }

        internal sealed class Counts
        {
            internal long ScoreCount;
            internal int BoardCount;
            internal int FavoriteCount;
            internal int RecentCount;
            internal int PlaylistCount;
            internal int PlaylistTrackCount;
        }

        internal sealed class Preview : Summary
        {
            internal string SourcePath { get; }
            internal string Fingerprint { get; }

            internal Preview(
                string sourcePath,
                string fingerprint,
                DateTime createdUtc,
                Counts counts
            )
                : base(createdUtc, counts)
            {
                SourcePath = sourcePath;
                Fingerprint = fingerprint;
            }
        }

        internal sealed class Review : Summary
        {
            internal int DamagedCount { get; }
            internal string Fingerprint { get; }

            internal Review(
                DateTime createdUtc,
                Counts counts,
                int damagedCount,
                string fingerprint
            )
                : base(createdUtc, counts)
            {
                DamagedCount = damagedCount;
                Fingerprint = fingerprint;
            }
        }

        internal sealed class ExportResult : Summary
        {
            public string Path { get; }

            internal ExportResult(string path, DateTime createdUtc, Counts counts)
                : base(createdUtc, counts) => Path = path;
        }

        internal sealed class RestoreResult
        {
            public string AutomaticBackupPath { get; }

            internal RestoreResult(string backupPath) => AutomaticBackupPath = backupPath;
        }

        private const string ScoreFolder = "LocalScores";
        private const string FavoriteName = "song_favorites.json";
        private const string RecentName = "song_recent.json";
        private const string PlaylistName = "song_playlists.json";
        private const string BackupFolder = "PlayerBackups";
        private const string JournalName = ".restore-pending.zip";
        private const string EmergencyFolder = ".recovery";
        private const string BackupSuffix = ".bak";

        private static readonly string[] SongNames = { FavoriteName, RecentName, PlaylistName };
        private static readonly Regex ScoreName = new Regex(@"\A[0-9a-f]{64}\.json\z");
        private static readonly Regex BackupName = new Regex(
            @"\AEther-before-restore-[0-9]{8}-[0-9]{6}-[0-9a-f]{32}\.zip\z"
        );
        private static readonly Regex EmergencyName = new Regex(@"\A[0-9a-f]{32}\.zip\z");

        private readonly string root;
        private readonly string backups;
        private readonly string journalPath;
        private readonly LocalScoreStore scores;
        private readonly bool windowsPaths;
        private static int busy;

#if UNITY_EDITOR
        // 编辑器回归在真实文件替换之前注入一次磁盘故障。
        internal Action<string> BeforeRestoreWrite { private get; set; }
        internal Action BeforeJournalPublish { private get; set; }
#endif

        internal PlayerArchive(string root, LocalScoreStore scores)
            : this(root, scores, Path.DirectorySeparatorChar == '\\') { }

        // 隔离回归可模拟目标平台的曲库路径语义。
        internal PlayerArchive(string root, LocalScoreStore scores, bool windowsPaths)
        {
            this.root = Path.GetFullPath(root);
            this.scores = scores ?? throw new ArgumentNullException(nameof(scores));
            this.windowsPaths = windowsPaths;
            backups = Path.Combine(this.root, BackupFolder);
            journalPath = Path.Combine(backups, JournalName);
        }

        internal string BackupDirectory => backups;

        // 启动阶段只做存在性检查，不创建目录，也不占用后台队列。
        internal bool HasPendingRecovery
        {
            get
            {
                try
                {
                    return CheckPendingJournal();
                }
                catch (InvalidDataException)
                {
                    // 路径类型不匹配时不当作还原日志。权限或 I/O 异常必须向上报告，先恢复访问再开放写入。
                    return false;
                }
            }
        }

        internal Task<ExportResult> ExportAsync(
            string settingsJson,
            Action<string> validateSettings
        ) =>
            Run(main =>
            {
                RequireNoJournal();
                var current = ReadCurrent(settingsJson, main, validateSettings, out _, false);
                var counts = Describe(current);
                return new ExportResult(PublishBackup(current, false), current.CreatedUtc, counts);
            });

        internal Task<Preview> PreviewAsync(string zipPath, Action<string> validateSettings) =>
            Run(main =>
            {
                string path = Path.GetFullPath(zipPath);
                ReadIncoming(path, main, validateSettings, out var preview);
                return preview;
            });

        internal Task<Review> ReviewCurrentAsync(
            string settings,
            Action<string> validateSettings
        ) =>
            Run(main =>
            {
                RequireNoJournal();
                var current = ScanCurrent(
                    settings,
                    main,
                    validateSettings,
                    out var raw,
                    out int damaged
                );
                return new Review(
                    current.CreatedUtc,
                    Describe(current),
                    damaged,
                    ReviewFingerprint(raw)
                );
            });

        // 只有已展示本机摘要并确认替换的入口可以使用，损坏组需额外明确确认。
        internal Task<RestoreResult> RestoreReviewedAsync(
            Preview preview,
            Review review,
            Func<string> captureSettings,
            Action<string> validateSettings,
            Action<string> applySettings
        ) =>
            Run(main =>
            {
                if (review == null)
                    throw Failure(Error.CurrentDataChanged, "需要重新预览本机存档");
                return RestoreConfirmed(
                    main,
                    preview,
                    captureSettings,
                    validateSettings,
                    applySettings,
                    false,
                    review
                );
            });

        internal Task<RestoreResult> RestoreAsync(
            Preview preview,
            Func<string> captureSettings,
            Action<string> validateSettings,
            Action<string> applySettings
        ) =>
            Run(main =>
                RestoreConfirmed(
                    main,
                    preview,
                    captureSettings,
                    validateSettings,
                    applySettings,
                    false
                )
            );

        // 仅供恢复页在玩家选择备份并完成双重确认后调用。
        internal Task<RestoreResult> RescueAsync(
            Preview preview,
            Func<string> captureSettings,
            Action<string> validateSettings,
            Action<string> applySettings
        ) =>
            Run(main =>
                RestoreConfirmed(
                    main,
                    preview,
                    captureSettings,
                    validateSettings,
                    applySettings,
                    true
                )
            );

        private RestoreResult RestoreConfirmed(
            SynchronizationContext main,
            Preview preview,
            Func<string> captureSettings,
            Action<string> validateSettings,
            Action<string> applySettings,
            bool rescue,
            Review review = null
        )
        {
            if (rescue && !CheckPendingJournal())
                throw Failure(Error.IoFailure, "当前没有待处理的恢复日志");
            if (!rescue)
                RequireNoJournal();
            if (preview == null)
                throw Failure(Error.InvalidArchive, "恢复前需要成功预检");
            var incoming = ReadIncoming(preview.SourcePath, main, validateSettings, out _);
            if (incoming.Fingerprint != preview.Fingerprint)
                throw Failure(Error.InvalidArchive, "备份在确认前已发生变化，请重新预检");

            string originalSettings = CaptureSettings(main, captureSettings);
            Package journal;
            string backupPath;
            if (rescue)
            {
                journal = ReadEmergency(originalSettings, main, validateSettings);
                backupPath = PublishEmergencyBackup(journal);
            }
            else
            {
                var current = ScanCurrent(
                    originalSettings,
                    main,
                    validateSettings,
                    out journal,
                    out int damaged
                );
                if (review != null && review.Fingerprint != ReviewFingerprint(journal))
                    throw Failure(Error.CurrentDataChanged, "本机存档已变化，请重新预览");
                if (damaged != 0 && review == null)
                    throw Failure(Error.CurrentDataInvalid, "当前存档与回退副本均无法读取");

                backupPath = NewBackupPath(current, true);
                journal.AutomaticBackupName = Path.GetFileName(backupPath);
                if (damaged != 0)
                {
                    string directory = Path.Combine(backups, EmergencyFolder);
                    CheckAncestors(directory);
                    Directory.CreateDirectory(directory);
                    WritePackage(
                        Path.Combine(directory, Guid.NewGuid().ToString("N") + ".zip"),
                        journal,
                        true
                    );
                }
                WritePackage(backupPath, current, false);
            }
            journal.AutomaticBackupName = Path.GetFileName(backupPath);
            bool journalWritten = false;
            bool settingsAttempted = false;
            try
            {
                WritePackage(
                    journalPath,
                    journal,
                    true,
                    replace: rescue,
                    beforePublish: () =>
                    {
#if UNITY_EDITOR
                        BeforeJournalPublish?.Invoke();
#endif
                        CheckSnapshot(
                            journal,
                            CaptureSettings(main, captureSettings),
                            originalSettings,
                            review != null
                        );
                    }
                );
                journalWritten = true;
                var replacement = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                foreach (var pair in incoming.Files)
                {
                    if (pair.Key == SettingsName)
                        continue;
                    replacement.Add(pair.Key, pair.Value);
                    replacement.Add(pair.Key + BackupSuffix, pair.Value);
                }
                ReplaceFiles(replacement, journal.HadScoreDirectory, true);
                settingsAttempted = true;
                ApplySettings(main, applySettings, Text(incoming));
                File.Delete(journalPath);
            }
            catch (Exception ex)
            {
                // 日志落盘前失败时，正式存档和设置尚未开始替换。
                if (journalWritten)
                {
                    FinishRecovery(
                        journal,
                        () => ReplaceFiles(journal.Files, journal.HadScoreDirectory, false),
                        settingsAttempted
                            ? (Action)(() => ApplySettings(main, applySettings, originalSettings))
                            : null,
                        initialFailure: ex
                    );
                }
                var kind = ex is ArchiveException known ? known.Kind : Error.IoFailure;
                if (rescue && kind != Error.CurrentDataInvalid)
                    kind = Error.RecoveryRequired;
                throw Failure(kind, "恢复失败，保留原存档及自动备份", ex, backupPath);
            }
            return new RestoreResult(backupPath);
        }

        private void CheckSnapshot(
            Package journal,
            string settings,
            string originalSettings,
            bool reviewed
        )
        {
            const string changed = "存档在备份后发生了变化，请重新确认";
            try
            {
                var current = FindOwned(out bool scoreDirectory);
                if (
                    settings != originalSettings
                    || scoreDirectory != journal.HadScoreDirectory
                    || current.Count + 1 != journal.Files.Count
                    || current.Any(name =>
                        !journal.Files.TryGetValue(name, out byte[] bytes)
                        || !SameBytes(DiskPath(name), bytes)
                    )
                )
                {
                    foreach (string name in current)
                        RejectNewerLocal(ReadLocalFile(DiskPath(name)));
                    throw Failure(
                        reviewed ? Error.CurrentDataChanged : Error.CurrentDataInvalid,
                        changed
                    );
                }
            }
            catch (Exception ex)
                when (ex is InvalidDataException
                    || ex is FileNotFoundException
                    || ex is DirectoryNotFoundException
                )
            {
                throw Failure(Error.CurrentDataInvalid, changed, ex);
            }
        }

        // 首场景和设置首次读取前调用。调用者暂不启动其它存档操作。
        internal void Recover(Action<string> applySettings)
        {
            if (!HasPendingRecovery)
                return;
            Enter();
            try
            {
                Package journal;
                try
                {
                    journal = Queue(() =>
                        {
                            var pending = OpenPackage(journalPath, true, false);
                            CheckExistingVersions(FindOwned(out _));
                            return pending;
                        })
                        .GetAwaiter()
                        .GetResult();
                }
                catch (Exception ex)
                {
                    throw Failure(Error.RecoveryRequired, "恢复日志无法读取，已保留恢复现场", ex);
                }
                FinishRecovery(
                    journal,
                    () =>
                        Queue(() =>
                            {
                                ReplaceFiles(journal.Files, journal.HadScoreDirectory, false);
                                return true;
                            })
                            .GetAwaiter()
                            .GetResult(),
                    () => applySettings(Text(journal)),
                    () =>
                        Queue(() =>
                            {
                                CompleteRollback(journal);
                                return true;
                            })
                            .GetAwaiter()
                            .GetResult()
                );
                if (journal.IsRescue)
                    throw Failure(
                        Error.RecoveryRequired,
                        "已恢复救援前的现场，仍需处理原恢复日志",
                        backup: JournalBackupPath(journal)
                    );
            }
            finally
            {
                Volatile.Write(ref busy, 0);
            }
        }

        private void FinishRecovery(
            Package journal,
            Action restoreFiles,
            Action restoreSettings,
            Action removeJournal = null,
            Exception initialFailure = null
        )
        {
            Exception diskFailure = null;
            try
            {
                restoreFiles();
            }
            catch (Exception ex)
            {
                diskFailure = ex;
            }
            // 发现较新文件时保留日志，也暂停恢复设置。
            if (!(diskFailure is ArchiveException { Kind: Error.CurrentDataInvalid }))
            {
                try
                {
                    restoreSettings?.Invoke();
                }
                catch (Exception ex)
                {
                    diskFailure =
                        diskFailure == null ? ex : new AggregateException(diskFailure, ex);
                }
            }

            if (diskFailure == null)
            {
                try
                {
                    if (removeJournal == null)
                        CompleteRollback(journal);
                    else
                        removeJournal();
                    return;
                }
                catch (Exception ex)
                {
                    diskFailure = ex;
                }
            }
            throw Failure(
                Error.RecoveryRequired,
                "回滚未完成，已保留恢复日志和自动备份",
                initialFailure == null
                    ? diskFailure
                    : new AggregateException(initialFailure, diskFailure),
                JournalBackupPath(journal)
            );
        }

        private async Task<T> Run<T>(Func<SynchronizationContext, T> action)
        {
            var main = SynchronizationContext.Current;
            if (main == null)
                throw Failure(Error.SettingsFailure, "需要从主线程调用备份操作");
            Enter();
            try
            {
                return await Queue(() => action(main)).ConfigureAwait(false);
            }
            catch (ArchiveException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw Failure(Error.IoFailure, "备份文件读写失败", ex);
            }
            finally
            {
                Volatile.Write(ref busy, 0);
            }
        }

        private static void Enter()
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0)
                throw Failure(Error.IoFailure, "有另一个备份操作正在执行");
        }

        private async Task<T> Queue<T>(Func<T> action)
        {
            // 成绩队列会吞掉工作异常，单独带出异常以保留错误类别与原始堆栈。
            ExceptionDispatchInfo error = null;
            T result = await scores
                .Enqueue(() =>
                {
                    try
                    {
                        return action();
                    }
                    catch (Exception ex)
                    {
                        error = ExceptionDispatchInfo.Capture(ex);
                        return default;
                    }
                })
                .ConfigureAwait(false);
            error?.Throw();
            return result;
        }

        private static T OnMain<T>(SynchronizationContext main, Func<T> action)
        {
            var completion = new TaskCompletionSource<T>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            main.Post(
                _ =>
                {
                    try
                    {
                        completion.SetResult(action());
                    }
                    catch (Exception ex)
                    {
                        completion.SetException(ex);
                    }
                },
                null
            );
            return completion.Task.GetAwaiter().GetResult();
        }

        private static void ApplySettings(
            SynchronizationContext main,
            Action<string> apply,
            string settings
        )
        {
            try
            {
                OnMain(
                    main,
                    () =>
                    {
                        apply(settings);
                        return true;
                    }
                );
            }
            catch (Exception ex)
            {
                throw Failure(Error.SettingsFailure, "设置无法保存", ex);
            }
        }

        private static string CaptureSettings(SynchronizationContext main, Func<string> capture)
        {
            try
            {
                return OnMain(main, capture);
            }
            catch (Exception ex)
            {
                throw Failure(Error.SettingsFailure, "无法读取当前设置", ex);
            }
        }

        private bool CheckPendingJournal()
        {
            CheckAncestors(backups);
            return Exists(journalPath, false);
        }

        private void RequireNoJournal()
        {
            if (CheckPendingJournal())
                throw Failure(Error.RecoveryRequired, "必须先完成上一次恢复");
        }

        private static ArchiveException Failure(
            Error kind,
            string message,
            Exception cause = null,
            string backup = null
        ) => new ArchiveException(kind, message, cause, backup);

        private static string Text(Package package) =>
            PlayerArchiveJson.Decode(package.Files[SettingsName]);

        private static bool IsScorePath(string relative) =>
            relative.StartsWith(ScoreFolder + "/", StringComparison.Ordinal);

        private static bool OwnedPath(string relative, bool allowBackup)
        {
            if (allowBackup && relative.EndsWith(BackupSuffix, StringComparison.Ordinal))
                relative = relative.Substring(0, relative.Length - BackupSuffix.Length);
            return IsScorePath(relative)
                ? ScoreName.IsMatch(relative.Substring(ScoreFolder.Length + 1))
                : System.Array.IndexOf(SongNames, relative) >= 0;
        }

        private string DiskPath(string relative) =>
            Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

        private static bool Exists(string path, bool directory)
        {
            try
            {
                var attributes = File.GetAttributes(path);
                if (
                    (attributes & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0
                    || ((attributes & FileAttributes.Directory) != 0) != directory
                )
                    throw new InvalidDataException("路径指向外链或类型无效");
                return true;
            }
            catch (FileNotFoundException)
            {
                return false;
            }
            catch (DirectoryNotFoundException)
            {
                return false;
            }
        }

        private static void CheckAncestors(string path)
        {
            if (string.IsNullOrEmpty(path))
                return;
            CheckAncestors(Path.GetDirectoryName(path));
            Exists(path, true);
        }

        private string PublishBackup(Package package, bool automatic)
        {
            string path = NewBackupPath(package, automatic);
            WritePackage(path, package, false);
            return path;
        }

        private string NewBackupPath(Package package, bool automatic)
        {
            CheckAncestors(backups);
            Directory.CreateDirectory(backups);
            string prefix = automatic ? "Ether-before-restore-" : "Ether-backup-";
            string filename = FormattableString.Invariant(
                $"{prefix}{package.CreatedUtc:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.zip"
            );
            return Path.Combine(backups, filename);
        }

        private string PublishEmergencyBackup(Package journal)
        {
            string directory = Path.Combine(backups, EmergencyFolder);
            CheckAncestors(directory);
            Directory.CreateDirectory(directory);
            journal.AutomaticBackupName = Guid.NewGuid().ToString("N") + ".zip";
            string path = JournalBackupPath(journal);
            CopyJournal(journalPath, path + ".journal", false);
            WritePackage(path, journal, true);
            return path;
        }

        private string JournalBackupPath(Package journal) =>
            Path.Combine(
                journal.IsRescue ? Path.Combine(backups, EmergencyFolder) : backups,
                journal.AutomaticBackupName
            );

        private void CompleteRollback(Package journal)
        {
            if (journal.IsRescue)
                CopyJournal(JournalBackupPath(journal) + ".journal", journalPath, true);
            else
                File.Delete(journalPath);
        }

        private static void CopyJournal(string from, string to, bool replace)
        {
            CheckAncestors(Path.GetDirectoryName(from));
            CheckAncestors(Path.GetDirectoryName(to));
            Exists(from, false);
            if (replace && !Exists(to, false))
                throw new IOException("活动日志已消失");
            string scratch = Path.Combine(
                Path.GetDirectoryName(to),
                ".writing-" + Guid.NewGuid().ToString("N")
            );
            try
            {
                using (
                    var input = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read)
                )
                using (
                    var output = new FileStream(
                        scratch,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None
                    )
                )
                {
                    input.CopyTo(output);
                    output.Flush(true);
                }
                PublishScratch(scratch, to, replace);
            }
            finally
            {
                TryDeleteScratch(scratch);
            }
        }

        private static void TryDeleteScratch(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void ReplaceFiles(
            Dictionary<string, byte[]> files,
            bool keepScoreDirectory,
            bool importing
        )
        {
            var existing = FindOwned(out bool hadScoreDirectory);
            CheckExistingVersions(existing);
            var exactNames = new HashSet<string>(existing, StringComparer.Ordinal);
            // 对所有目标先检查路径，之后只使用预先验证的白名单。
            foreach (string relative in files.Keys)
                if (
                    relative != SettingsName
                    && Exists(DiskPath(relative), false)
                    && !exactNames.Contains(relative)
                )
                    throw new InvalidDataException("恢复目标与非存档文件重名");

            if (!hadScoreDirectory && (keepScoreDirectory || files.Keys.Any(IsScorePath)))
                Directory.CreateDirectory(DiskPath(ScoreFolder));

            foreach (string relative in files.Keys.OrderBy(name => name, StringComparer.Ordinal))
            {
                if (relative == SettingsName)
                    continue;
                string path = DiskPath(relative);
                if (exactNames.Contains(relative) && SameBytes(path, files[relative]))
                    continue;
#if UNITY_EDITOR
                if (importing)
                    BeforeRestoreWrite?.Invoke(relative);
#endif
                WriteFile(path, files[relative]);
            }

            foreach (string relative in existing)
                if (!files.ContainsKey(relative))
                {
                    string path = DiskPath(relative);
                    if (Exists(path, false))
                    {
                        RejectNewerLocal(ReadLocalFile(path));
                        File.Delete(path);
                    }
                }

            string directory = DiskPath(ScoreFolder);
            if (
                !keepScoreDirectory
                && Exists(directory, true)
                && !Directory.EnumerateFileSystemEntries(directory).Any()
            )
                Directory.Delete(directory);
        }

        private void CheckExistingVersions(List<string> files)
        {
            foreach (string name in files)
                RejectNewerLocal(ReadLocalFile(DiskPath(name)));
        }

        private static bool SameBytes(string path, byte[] expected)
        {
            if (!Exists(path, false))
                return false;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length != expected.Length)
                return false;
            Span<byte> buffer = stackalloc byte[4096];
            int offset = 0;
            while (offset < expected.Length)
            {
                int read = file.Read(
                    buffer.Slice(0, Math.Min(buffer.Length, expected.Length - offset))
                );
                if (
                    read == 0
                    || !buffer.Slice(0, read).SequenceEqual(expected.AsSpan(offset, read))
                )
                    return false;
                offset += read;
            }
            return file.ReadByte() == -1;
        }

        private void WriteFile(string path, byte[] bytes)
        {
            string scratch = Path.Combine(backups, ".writing-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (
                    var stream = new FileStream(
                        scratch,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None
                    )
                )
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (Exists(path, false))
                {
                    RejectNewerLocal(ReadLocalFile(path));
                    try
                    {
                        File.Replace(scratch, path, null);
                        return;
                    }
                    catch (PlatformNotSupportedException)
                    {
                        // 已持久化的日志覆盖不支持 Replace 的平台上的发布间隙。
                        File.Delete(path);
                    }
                }
                File.Move(scratch, path);
            }
            finally
            {
                TryDeleteScratch(scratch);
            }
        }

        private List<string> FindOwned(out bool hasScoreDirectory)
        {
            CheckAncestors(root);
            var files = new List<string>();
            foreach (string name in SongNames)
            {
                if (Exists(DiskPath(name), false))
                    files.Add(name);
                string backup = name + BackupSuffix;
                if (Exists(DiskPath(backup), false))
                    files.Add(backup);
            }

            string directory = DiskPath(ScoreFolder);
            hasScoreDirectory = Exists(directory, true);
            if (hasScoreDirectory)
            {
                bool windows = Path.DirectorySeparatorChar == '\\';
                var scoreNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (string path in Directory.EnumerateFileSystemEntries(directory))
                {
                    string filename = Path.GetFileName(path);
                    string canonical = windows ? filename.ToLowerInvariant() : filename;
                    string relative = ScoreFolder + "/" + canonical;
                    if (!OwnedPath(relative, true))
                        continue;
                    if (Exists(path, false))
                    {
                        if (
                            !scoreNames.Add(relative)
                            || (filename != canonical && !Exists(DiskPath(relative), false))
                        )
                            throw new InvalidDataException("成绩路径大小写与正式存档重名");
                        files.Add(relative);
                    }
                    if (files.Count >= 2 * FileCountLimit)
                        throw new InvalidDataException("当前成绩文件数量超限");
                }
            }
            files.Sort(StringComparer.Ordinal);
            return files;
        }
    }
}
