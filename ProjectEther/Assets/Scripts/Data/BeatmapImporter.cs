using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OsuVR
{
    public enum ImportResult
    {
        Success,
        Cancelled,
        Error,
    }

    /// <summary>
    /// 静态工具类：负责解压 .osz 文件 + 跨平台导入
    /// </summary>
    public static class BeatmapImporter
    {
        /// <summary>标记: 有新歌曲导入完成, 选歌界面需要刷新</summary>
        public static bool HasNewImport { get; set; }

        public static string SongsDirectory
        {
            get
            {
                string path = Path.Combine(Application.persistentDataPath, "Songs");
                if (!Directory.Exists(path))
                    Directory.CreateDirectory(path);
                return path;
            }
        }

        // ============================================================
        //  PC: 打开 Songs 文件夹
        // ============================================================

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        // Windows 的 IL2CPP 没有实现 Process.Start 的进程创建接口。直接请系统打开目录，路径按 Unicode 传递。
        [System.Runtime.InteropServices.DllImport(
            "shell32.dll",
            CharSet = System.Runtime.InteropServices.CharSet.Unicode,
            ExactSpelling = true
        )]
        private static extern IntPtr ShellExecuteW(
            IntPtr owner,
            string operation,
            string file,
            string arguments,
            string workingDirectory,
            int show
        );
#endif

        public static bool OpenSongsDirectory()
        {
            try
            {
                string path = SongsDirectory;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                const int showNormal = 1;
                long status = ShellExecuteW(
                        IntPtr.Zero,
                        "open",
                        Path.GetFullPath(path),
                        null,
                        null,
                        showNormal
                    )
                    .ToInt64();
                if (status <= 32)
                {
                    Debug.LogError($"[Importer] 打开目录失败，ShellExecuteW 返回 {status}");
                    return false;
                }
#elif UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
                System.Diagnostics.Process.Start("open", path);
#elif UNITY_EDITOR_LINUX || UNITY_STANDALONE_LINUX
                System.Diagnostics.Process.Start("xdg-open", path);
#else
                return false;
#endif
#if UNITY_EDITOR || UNITY_STANDALONE
                Debug.Log($"[Importer] 已打开 Songs 目录: {path}");
                return true;
#endif
            }
            catch (Exception e)
            {
                Debug.LogError($"[Importer] 打开目录失败: {e.Message}");
                return false;
            }
        }

        // ============================================================
        //  Android: 原生文件选择器导入 .osz
        //
        //  系统选择器切换焦点，部分环境也可能重建 Activity。复制由 Java 后台
        //  完成，结果保存到 SharedPreferences；快通道只唤醒取件，避免重复处理。
        //  提示独立于设置页面，并等待 VR 可显示后再计时：
        //    1. 调用 OpenAndroidFilePicker -> startActivityForResult(1001)
        //    2. Java 复制完成 -> 保存结果 + UnitySendMessage 唤醒取件
        //    3. HandleImportMessage 按本次文件逐个解压并报告实际结果
        // ============================================================

        /// <summary>必须与 FilePickerActivity.java 的 REQUEST_PICK_OSU 一致</summary>
        private const int FilePickerRequestCode = 1001;

        private static System.Action<ImportResult, string> _onFilePicked;
        private static BeatmapImporterHelper _helper;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeAndroidImports()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            GetOrCreateHelper();
#endif
        }

        public static void OpenAndroidFilePicker(
            System.Action<ImportResult, string> onComplete = null
        )
        {
            PullPendingImports();
            if (nativeProgress != null)
            {
                VRToast.Show(nativeProgress.Caption(), Color.white);
                return;
            }
            _onFilePicked = onComplete;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                GetOrCreateHelper();

                using (var intent = new AndroidJavaObject("android.content.Intent"))
                {
                    intent.Call<AndroidJavaObject>(
                        "setAction",
                        "android.intent.action.GET_CONTENT"
                    );
                    intent.Call<AndroidJavaObject>("setType", "*/*");
                    intent.Call<AndroidJavaObject>(
                        "addCategory",
                        "android.intent.category.OPENABLE"
                    );
                    intent.Call<AndroidJavaObject>(
                        "putExtra",
                        "android.intent.extra.ALLOW_MULTIPLE",
                        true
                    );

                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    {
                        activity.Call("startActivityForResult", intent, FilePickerRequestCode);
                    }
                }

                Debug.Log("[Importer] Android 文件选择器已打开");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Importer] Android 文件选择器启动失败: {e.Message}");
                // 典型场景: 设备未注册任何文件选择器 (ActivityNotFoundException)
                string hint =
                    e.Message != null && e.Message.Contains("No Activity found")
                        ? "此设备的系统未提供文件选择器，请手动将 .osz 文件复制到 Songs 目录"
                        : e.Message;
                CompleteImport(ImportResult.Error, hint);
            }
#else
            Debug.Log("[Importer] 非 Android 平台，跳过文件选择器");
            CompleteImport(ImportResult.Cancelled, null);
#endif
        }

        internal static void InvokeCallback(ImportResult result, string detail)
        {
            var callback = _onFilePicked;
            _onFilePicked = null;
            callback?.Invoke(result, detail);
        }

        private static void CompleteImport(
            ImportResult result,
            string detail,
            bool duplicatesOnly = false
        )
        {
            string text;
            Color color;
            if (result == ImportResult.Success)
            {
                text = string.Format(
                    LocalizationManager.GetText(
                        duplicatesOnly ? "ui_import_duplicate" : "ui_import_success"
                    ),
                    detail
                );
                color = duplicatesOnly ? new Color(1f, 0.85f, 0.3f) : Color.green;
            }
            else if (result == ImportResult.Cancelled)
            {
                text = LocalizationManager.GetText("ui_import_cancelled");
                color = new Color(1f, 0.85f, 0.3f);
            }
            else
            {
                text = LocalizationManager.GetText("ui_import_error");
                if (!string.IsNullOrEmpty(detail))
                    text += "\n" + detail;
                color = Color.red;
            }

            VRToast.Show(text, color, result == ImportResult.Error ? 8f : 5f);
            Debug.Log($"[Importer] 导入结果: {result}; {detail}");
            InvokeCallback(result, detail);
        }

        private static BeatmapImporterHelper GetOrCreateHelper()
        {
            if (_helper == null)
            {
                // GameObject 名必须与 FilePickerActivity.java 的 UNITY_HELPER_OBJECT 一致
                var go = new GameObject("[BeatmapImporterHelper]");
                _helper = go.AddComponent<BeatmapImporterHelper>();
                Object.DontDestroyOnLoad(go);
            }
            return _helper;
        }

        /// <summary>
        /// 处理 Java 端回传的导入结果消息。
        /// 格式: "cancel:"=取消; "ok:a.osz|b.osz[|err:原因]"=复制结果; "err:原因"=失败。
        /// 此处只处理已取出的结果，不再次消费 Java 存档，避免误删下一份结果。
        /// </summary>
        internal static void HandleImportMessage(string message)
        {
            if (string.IsNullOrEmpty(message) || message == "cancel:")
            {
                Debug.Log("[Importer] 文件选择已取消");
                CompleteImport(ImportResult.Cancelled, null);
                return;
            }

            if (message.StartsWith("ok:", StringComparison.Ordinal))
            {
                ImportPicked(message.Substring(3).Split('|'));
            }
            else if (message.StartsWith("err:"))
            {
                string detail = message.Substring(4);
                CompleteImport(
                    ImportResult.Error,
                    detail == "empty_result"
                        ? LocalizationManager.GetText("ui_import_empty_result")
                        : detail
                );
            }
            else
            {
                CompleteImport(ImportResult.Error, message);
            }
        }

        internal static void ReceiveNativeResult(string notification)
        {
            string pending = ConsumePendingResult();
            if (!string.IsNullOrEmpty(pending))
                HandleImportMessage(pending);
            else if (pending == null || string.IsNullOrEmpty(notification))
                // 存储不可读时保留快通道；空消息兼容旧版 Java 的取消回调。
                HandleImportMessage(notification);
        }

        /// <summary>
        /// 兜底通道: 从 Java 侧拉取未送达的导入结果（UnitySendMessage 因
        /// Activity 重建/Unity 重启丢失时，结果仍保存在 SharedPreferences）。
        /// 在 OnApplicationFocus 与选歌界面启动时调用。
        /// </summary>
        public static void PullPendingImports()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                string message = ConsumePendingResult();
                if (!string.IsNullOrEmpty(message))
                {
                    Debug.Log($"[Importer] 拉取到未送达的导入结果: {message}");
                    HandleImportMessage(message);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Importer] 拉取导入结果失败: {e.Message}");
            }
#endif
        }

        /// <summary>取走 Java 保存结果：空串表示无，null 表示存储不可读。</summary>
        private static string ConsumePendingResult()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    using (
                        var cls = new AndroidJavaClass("com.nyaon.projectether.FilePickerActivity")
                    )
                        return cls.CallStatic<string>("consumePendingResult", activity);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Importer] 消费导入结果失败: {e.Message}");
                return null;
            }
#else
            return "";
#endif
        }

        // ============================================================
        //  OSZ 解压
        // ============================================================

        // 在主线程先取路径和初始化多语言字典。后台操作只处理文件，不能触发 PlayerPrefs。
        // 给原同步调用方保留入口。选歌与 Android 文件选择器均使用下面的非阻塞路径。
        public static void ImportNewOszFiles()
        {
            var folder = SongsDirectory;
            var status = new LibraryProgress();
            var batch = LibraryProgress.Exclusive(() => ImportFromFolder(folder, status, default));
            batch.Report(false);
        }

        internal static Task<Batch> ImportFromFolderAsync(
            LibraryProgress progress,
            CancellationToken token
        )
        {
            string folder = SongsDirectory;
            LocalizationManager.GetCurrentLanguage();
            return LibraryProgress.Run(() => ImportFromFolder(folder, progress, token), token);
        }

        private static Batch ImportFromFolder(
            string folder,
            LibraryProgress progress,
            CancellationToken token
        )
        {
            var names = new List<string>();
            foreach (string path in Directory.EnumerateFiles(folder))
            {
                token.ThrowIfCancellationRequested();
                if (path.EndsWith(".osz", StringComparison.OrdinalIgnoreCase))
                    names.Add(Path.GetFileName(path));
            }
            return ImportFiles(folder, names, progress, token);
        }

        private static LibraryProgress nativeProgress;
        internal static string ImportStatus => nativeProgress?.Caption();

        // 文件选择器的结果独立于设置页面，返回大厅后也必须完成已领取的批次。
        private static async void ImportPicked(string[] names)
        {
            var progress = new LibraryProgress();
            nativeProgress = progress;
            try
            {
                string folder = SongsDirectory;
                LocalizationManager.GetCurrentLanguage();
                var batch = await LibraryProgress.Run(
                    () => ImportFiles(folder, names, progress, default),
                    default
                );
                if (batch.Added.Count > 0)
                    HasNewImport = true;
                batch.Report(true);
            }
            catch (Exception e)
            {
                CompleteImport(ImportResult.Error, e.Message);
            }
            finally
            {
                if (nativeProgress == progress)
                    nativeProgress = null;
            }
        }

        internal sealed class Batch
        {
            internal readonly List<string> Added = new();
            internal readonly List<string> Duplicates = new();
            internal readonly List<string> Errors = new();

            internal void Report(bool native)
            {
                int total = Added.Count + Duplicates.Count + Errors.Count;
                if (total == 0 && !native)
                    return;
                bool success = Added.Count + Duplicates.Count > 0;
                bool duplicatesOnly = success && Added.Count == 0;
                string detail = string.Join(", ", duplicatesOnly ? Duplicates : Added);
                if (!duplicatesOnly && Duplicates.Count > 0)
                    detail +=
                        "\n"
                        + string.Format(
                            LocalizationManager.GetText("ui_import_duplicate"),
                            string.Join(", ", Duplicates)
                        );
                if (Errors.Count > 0)
                {
                    string errors = string.Join("\n", Errors);
                    detail = success
                        ? detail
                            + "\n"
                            + string.Format(
                                LocalizationManager.GetText("ui_import_partial_error"),
                                errors
                            )
                        : errors;
                }
                var result = success ? ImportResult.Success : ImportResult.Error;
                if (native && total <= 1)
                {
                    CompleteImport(result, detail, duplicatesOnly);
                    return;
                }
                string summary = string.Format(
                    LocalizationManager.GetText("ui_import_summary"),
                    Added.Count,
                    Duplicates.Count,
                    Errors.Count
                );
                if (Errors.Count > 0)
                    summary += "\n" + Errors[0];
                VRToast.Show(
                    summary,
                    !success ? Color.red
                        : Errors.Count > 0 || duplicatesOnly ? new Color(1f, 0.85f, 0.3f)
                        : Color.green,
                    Errors.Count > 0 ? 8f : 5f
                );
                if (native)
                    InvokeCallback(result, detail);
            }
        }

        private static Batch ImportFiles(
            string folder,
            IReadOnlyList<string> names,
            LibraryProgress progress,
            CancellationToken token
        )
        {
            var batch = new Batch();
            if (names.Count > 0)
                progress.Begin("ui_library_importing", names.Count);
            foreach (string name in names)
            {
                // 当前包必须完成暂存、验证和发布。只在两个包之间响应离场取消。
                token.ThrowIfCancellationRequested();
                if (name.StartsWith("err:", StringComparison.Ordinal))
                    batch.Errors.Add(name.Substring(4));
                else if (name.Length != 0)
                    ImportOne(folder, name, batch);
                progress.Advance();
            }
            return batch;
        }

        private static void ImportOne(string folder, string token, Batch batch)
        {
            if (
                token != Path.GetFileName(token)
                || token.Contains("\\")
                || !token.EndsWith(".osz", StringComparison.OrdinalIgnoreCase)
                || !IsFolderName(Path.GetFileNameWithoutExtension(token))
            )
            {
                batch.Errors.Add(LocalizationManager.GetText("ui_import_invalid_filename"));
                return;
            }
            string name = Path.GetFileNameWithoutExtension(token);
            string path = Path.Combine(folder, token);
            if (!File.Exists(path) && Directory.Exists(Path.Combine(folder, name)))
                batch.Duplicates.Add(name);
            else if (ImportOsz(path, out bool duplicate, out string error))
                (duplicate ? batch.Duplicates : batch.Added).Add(name);
            else
                batch.Errors.Add($"{name}: {error}");
        }

        // 明确标作备份的子目录只随主谱包保存，不参与难度目录选择。
        private static bool IsBackupFolder(string root, string folder)
        {
            if (!folder.StartsWith(root, StringComparison.Ordinal) || folder == root)
                return false;
            int end = folder.IndexOf('/', root.Length);
            if (end < 0)
                return false;
            string name = folder.Substring(root.Length, end - root.Length);
            return name.Equals("backup", StringComparison.OrdinalIgnoreCase)
                || name.Equals("backups", StringComparison.OrdinalIgnoreCase)
                || name.Equals("bak", StringComparison.OrdinalIgnoreCase)
                || name.Equals("autosave", StringComparison.OrdinalIgnoreCase)
                || name == "备份";
        }

        // 先收集所有难度目录，再选唯一的主目录。保留内部相对路径和 ZIP 中的其他素材。
        private static List<(ZipArchiveEntry entry, string path)> ReadFiles(ZipArchive archive)
        {
            var files = new List<(ZipArchiveEntry entry, string path)>();
            var mapFolders = new HashSet<string>(StringComparer.Ordinal);
            string prefix = null;
            foreach (var entry in archive.Entries)
            {
                string path = entry.FullName.Replace('\\', '/');
                while (path.StartsWith("./", StringComparison.Ordinal))
                    path = path.Substring(2);
                if (
                    path.StartsWith("/")
                    || path.Contains(':')
                    || Array.IndexOf(path.Split('/'), "..") >= 0
                )
                    throw new InvalidDataException(
                        LocalizationManager.GetText("ui_import_invalid_filename")
                    );
                if (string.IsNullOrEmpty(path) || path.EndsWith("/"))
                    continue;
                files.Add((entry, path));
                // macOS 资源分叉文件也可能以 .osu 结尾，只保留原件，不据此判断多谱包。
                if (
                    !path.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
                    || path.IndexOf("/__MACOSX/", StringComparison.OrdinalIgnoreCase) >= 0
                    || Path.GetFileName(path).StartsWith("._", StringComparison.Ordinal)
                )
                    continue;
                string folder = path.Substring(0, path.LastIndexOf('/') + 1);
                mapFolders.Add(folder);
                if (prefix == null || folder.Length < prefix.Length)
                    prefix = folder;
            }

            if (prefix == null)
                throw new InvalidDataException(
                    LocalizationManager.GetText("ui_import_no_standard")
                );

            foreach (string folder in mapFolders)
                if (folder != prefix && !IsBackupFolder(prefix, folder))
                    throw new InvalidDataException(
                        LocalizationManager.GetText("ui_import_multiple_folders")
                    );

            for (int i = 0; i < files.Count; i++)
            {
                var (entry, path) = files[i];
                if (prefix.Length > 0 && path.StartsWith(prefix, StringComparison.Ordinal))
                    path = path.Substring(prefix.Length);
                if (Path.IsPathRooted(path))
                    throw new InvalidDataException(
                        LocalizationManager.GetText("ui_import_invalid_filename")
                    );
                files[i] = (entry, path.Replace('/', Path.DirectorySeparatorChar));
            }
            return files;
        }

        private static void ExtractZipSafely(
            List<(ZipArchiveEntry entry, string path)> files,
            string target
        )
        {
            Directory.CreateDirectory(target);
            string root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
            foreach (var (entry, path) in files)
            {
                string dest = Path.GetFullPath(Path.Combine(root, path));
                if (!dest.StartsWith(root, StringComparison.Ordinal))
                    throw new InvalidDataException(
                        LocalizationManager.GetText("ui_import_invalid_filename")
                    );
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                // 展开后同名文件不能相互覆盖。任何失败都只回收本次临时目录。
                entry.ExtractToFile(dest, false);
            }
        }

        // 历史摘要只用于定位候选。即使目录仍在，里面的曲目也可能已经被移动、替换或修改。
        private static bool MatchesArchive(
            string folder,
            List<(ZipArchiveEntry entry, string path)> files
        )
        {
            if (!Directory.Exists(folder))
                return false;
            foreach (var (entry, path) in files)
            {
                var existing = new FileInfo(Path.Combine(folder, path));
                if (!existing.Exists || existing.Length != entry.Length)
                    return false;
            }
            if (!SongMetaLoader.HasDiscoverableDifficulty(folder))
                return false;

            var left = new byte[32768];
            var right = new byte[left.Length];
            foreach (var (entry, path) in files)
            {
                using var src = entry.Open();
                using var dst = File.OpenRead(Path.Combine(folder, path));
                int count;
                while ((count = src.Read(left, 0, left.Length)) != 0)
                {
                    int offset = 0;
                    while (offset < count)
                    {
                        int n = dst.Read(right, offset, count - offset);
                        if (n == 0)
                            return false;
                        offset += n;
                    }
                    if (!left.AsSpan(0, count).SequenceEqual(right.AsSpan(0, count)))
                        return false;
                }
                if (dst.ReadByte() != -1)
                    return false;
            }

            return true;
        }

        /// <summary>仅在已验证曲库有同内容、或新曲目完整移入后才消费归档。</summary>
        private static bool ImportOsz(string oszPath, out bool duplicate, out string error)
        {
            duplicate = false;
            error = null;
            string staging = null;
            try
            {
                string name = Path.GetFileNameWithoutExtension(oszPath);
                if (
                    !IsFolderName(name)
                    || !oszPath.EndsWith(".osz", StringComparison.OrdinalIgnoreCase)
                )
                    throw new InvalidDataException(
                        LocalizationManager.GetText("ui_import_invalid_filename")
                    );
                if (!File.Exists(oszPath))
                    throw new FileNotFoundException(
                        LocalizationManager.GetText("ui_import_file_missing")
                    );

                string root = Path.GetDirectoryName(Path.GetFullPath(oszPath));
                string target = Path.Combine(root, name);
                string history = Path.Combine(root, ".imported.md5");
                string hash = ComputeFileMd5(oszPath);
                string recorded = FindRecord(history, hash, out bool legacy);
                string matched = null;
                using (var archive = ZipFile.OpenRead(oszPath))
                {
                    var files = ReadFiles(archive);
                    if (recorded != null && MatchesArchive(Path.Combine(root, recorded), files))
                        matched = recorded;
                    else if (legacy && recorded == null)
                    {
                        // 仅在旧版摘要首次命中时寻找实际目录。确认后补记关联，后续不再遍历。
                        foreach (string folder in Directory.EnumerateDirectories(root))
                            if (MatchesArchive(folder, files))
                            {
                                matched = Path.GetFileName(folder);
                                break;
                            }
                    }
                    if (matched == null)
                    {
                        if (Directory.Exists(target) || File.Exists(target))
                            throw new IOException(
                                LocalizationManager.GetText("ui_import_name_conflict")
                            );

                        // 同卷预解压，扫描曲库时不会把中间状态当作可玩的谱面。
                        staging = Path.Combine(root, ".osz-import-" + Guid.NewGuid().ToString("N"));
                        string unpacked = Path.Combine(staging, "files");
                        ExtractZipSafely(files, unpacked);
                        if (!SongMetaLoader.HasDiscoverableDifficulty(unpacked))
                            throw new InvalidDataException(
                                LocalizationManager.GetText("ui_import_no_standard")
                            );

                        Directory.Move(unpacked, target);
                    }
                }

                duplicate = matched != null;
                if (hash != null && recorded != (matched ?? name))
                    SaveRecord(history, hash, matched ?? name);
                TryDeleteOsz(oszPath, duplicate ? "重复内容" : "导入成功");
                return true;
            }
            catch (System.Exception e)
            {
                error = e.Message;
                Debug.LogWarning($"[Importer] 未导入 {oszPath}，保留归档：{error}");
                return false;
            }
            finally
            {
                if (staging != null && Directory.Exists(staging))
                {
                    try
                    {
                        Directory.Delete(staging, true);
                    }
                    catch (System.Exception e)
                    {
                        Debug.LogWarning($"[Importer] 清理临时目录失败：{e.Message}");
                    }
                }
            }
        }

        private static bool IsFolderName(string name) =>
            !string.IsNullOrWhiteSpace(name)
            && name != "."
            && name != ".."
            && name.IndexOfAny(new[] { '/', '\\', ':', '\t', '\r', '\n' }) < 0;

        private static void TryDeleteOsz(string oszPath, string reason)
        {
            try
            {
                File.Delete(oszPath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Importer] 清理 .osz 失败 ({reason}): {e.Message}");
            }
        }

        /// <summary>流式计算文件 MD5（返回小写十六进制；失败返回 null，不阻塞导入）</summary>
        private static string ComputeFileMd5(string path)
        {
            try
            {
                using (var md5 = MD5.Create())
                using (var stream = File.OpenRead(path))
                    return System
                        .BitConverter.ToString(md5.ComputeHash(stream))
                        .Replace("-", "")
                        .ToLowerInvariant();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Importer] 计算 MD5 失败 ({path}): {e.Message}");
                return null;
            }
        }

        // 旧记录仅有摘要。新记录追加文件夹名，最后一条有效关联优先，不重写用户既有记录。
        private static string FindRecord(string history, string hash, out bool legacy)
        {
            legacy = false;
            if (hash == null || !File.Exists(history))
                return null;

            string latest = null;
            string prefix = hash + "\t";
            try
            {
                foreach (string line in File.ReadLines(history))
                {
                    if (line == hash)
                        legacy = true;
                    else if (line.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        string folder = line.Substring(prefix.Length);
                        if (IsFolderName(folder))
                            latest = folder;
                    }
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Importer] 读取导入记录失败：{e.Message}");
            }
            return latest;
        }

        private static void SaveRecord(string history, string hash, string name)
        {
            try
            {
                File.AppendAllText(history, hash + "\t" + name + Environment.NewLine);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Importer] 写入导入记录失败：{e.Message}");
            }
        }
    }

    /// <summary>
    /// Android 回调辅助 MonoBehaviour。
    /// 由 FilePickerActivity.java 通过 UnitySendMessage("[BeatmapImporterHelper]", "OnFilesPicked", ...) 调用
    /// </summary>
    public class BeatmapImporterHelper : MonoBehaviour
    {
        /// <summary>
        /// message: ""=取消; "ok:a.osz|b.osz[|err:原因]"=Java 复制完成; "err:原因"=失败
        /// </summary>
        public void OnFilesPicked(string message)
        {
            BeatmapImporter.ReceiveNativeResult(message);
        }

        private void Start()
        {
            BeatmapImporter.PullPendingImports();
        }

        private float nextProgress;

        private void Update()
        {
            if (Time.unscaledTime < nextProgress)
                return;
            nextProgress = Time.unscaledTime + 0.4f;
            var status = BeatmapImporter.ImportStatus;
            if (status != null)
                VRToast.Show(status, Color.white, 1f);
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused)
                BeatmapImporter.PullPendingImports();
        }

        // 从 2D 选择器返回 VR 时触发。若 UnitySendMessage 因 Activity 重建
        // 丢失，这里从 Java 侧 SharedPreferences 拉取同一结果兜底
        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
                BeatmapImporter.PullPendingImports();
        }
    }
}
