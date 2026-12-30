using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace OsuVR
{
    internal static class PlayerArchiveTransfer
    {
        private const string DirectoryName = "PlayerBackups";
        private const string ImportPrefix = "Ether-import-";
        private const string ZipExtension = ".zip";
        private const int MaxDisplayNameBytes = 144;
        private const long MaxZipBytes = 76L * 1024 * 1024;
        private static readonly Encoding DisplayNameEncoding = new UTF8Encoding(false, true);

        internal enum Operation
        {
            None,
            Import,
            Export,
        }

        internal enum State
        {
            Idle,
            Pending,
            Succeeded,
            Cancelled,
            Failed,
        }

        internal readonly struct Result
        {
            internal Operation Kind { get; }
            internal State Status { get; }
            internal string ImportedZipPath { get; }

            internal Result(Operation kind, State status, string importedZipPath = null)
            {
                Kind = kind;
                Status = status;
                ImportedZipPath = importedZipPath;
            }
        }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        // Windows IL2CPP 直接调用 Shell，保留 Unicode 路径与失败状态。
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

        internal static bool OpenDirectory()
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            return OpenDirectoryAt(
                Application.persistentDataPath,
                path => ShellExecuteW(IntPtr.Zero, "open", path, null, null, 1).ToInt64()
            );
#else
            return false;
#endif
        }

        private static bool OpenDirectoryAt(string persistentPath, Func<string, long> open)
        {
            try
            {
                string directory = GetBackupDirectory(persistentPath, create: true);
                long status = open(directory);
                if (status > 32)
                    return true;

                Debug.LogWarning($"[PlayerArchiveTransfer] 打开备份目录失败，Shell 返回 {status}");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PlayerArchiveTransfer] 打开备份目录失败: {ex.Message}");
            }

            return false;
        }

        internal static bool Import()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return CallAndroid<bool>("startImport", Application.persistentDataPath);
#else
            return false;
#endif
        }

        internal static bool Export(string fullZipPath)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            string persistentPath = Application.persistentDataPath;
            return IsLocalZip(persistentPath, fullZipPath)
                && CallAndroid<bool>("startExport", persistentPath, fullZipPath);
#else
            return false;
#endif
        }

        /// <summary>由已恢复焦点的界面主动拉取。终态由第一个读取者取走。</summary>
        internal static Result Poll()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return DecodeResult(Application.persistentDataPath, CallAndroid<string>("poll"));
#else
            return default;
#endif
        }

        /// <summary>从导入文件名读取纯文本显示名，不访问文件系统。</summary>
        internal static string DisplayName(string fullPath)
        {
            string fileName = null;
            try
            {
                fileName = Path.GetFileName(fullPath);
                if (!TryGetImportedNameToken(fileName, out string token) || token == null)
                    return fileName;

                string base64 = token.Replace('-', '+').Replace('_', '/');
                base64 = base64.PadRight((base64.Length + 3) / 4 * 4, '=');
                string display = DisplayNameEncoding.GetString(Convert.FromBase64String(base64));
                if (
                    display.Length <= ZipExtension.Length
                    || !display.EndsWith(ZipExtension, StringComparison.OrdinalIgnoreCase)
                )
                    return fileName;

                for (int i = 0; i < display.Length; i++)
                {
                    char c = display[i];
                    UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(display, i);
                    if (
                        c is '<' or '>' or '/' or '\\'
                        || category
                            is UnicodeCategory.Control
                                or UnicodeCategory.Format
                                or UnicodeCategory.Surrogate
                                or UnicodeCategory.LineSeparator
                                or UnicodeCategory.ParagraphSeparator
                    )
                        return fileName;

                    if (char.IsHighSurrogate(c))
                        i++;
                }

                return display;
            }
            catch (Exception)
            {
                return fileName;
            }
        }

        private static Result DecodeResult(string persistentPath, string message)
        {
            if (string.IsNullOrEmpty(message))
                return default;

            string[] fields = message.Split(new[] { '|' }, 3);
            Operation kind = fields[0] switch
            {
                "import" => Operation.Import,
                "export" => Operation.Export,
                _ => Operation.None,
            };

            if (fields.Length != 3 || kind == Operation.None)
                return new Result(kind, State.Failed);

            switch (fields[1])
            {
                case "pending":
                    return new Result(kind, State.Pending);
                case "cancelled":
                    return new Result(kind, State.Cancelled);
                case "succeeded" when kind == Operation.Export:
                    return new Result(kind, State.Succeeded);
                case "succeeded":
                    string path = ResolveImportedZip(persistentPath, fields[2]);
                    return path == null
                        ? new Result(kind, State.Failed)
                        : new Result(kind, State.Succeeded, path);
                default:
                    return new Result(kind, State.Failed);
            }
        }

        private static string ResolveImportedZip(string persistentPath, string name)
        {
            if (string.IsNullOrEmpty(persistentPath) || !TryGetImportedNameToken(name, out _))
                return null;

            string path = Path.Combine(persistentPath, DirectoryName, name);
            return IsLocalZip(persistentPath, path) ? path : null;
        }

        private static bool TryGetImportedNameToken(string fileName, out string token)
        {
            token = null;
            int guidEnd = ImportPrefix.Length + 36;
            if (
                fileName == null
                || fileName.Length < guidEnd + ZipExtension.Length
                || !fileName.StartsWith(ImportPrefix, StringComparison.Ordinal)
                || !fileName.EndsWith(ZipExtension, StringComparison.Ordinal)
                || !Guid.TryParseExact(fileName.Substring(ImportPrefix.Length, 36), "D", out _)
            )
                return false;

            int suffixLength = fileName.Length - guidEnd - ZipExtension.Length;
            if (suffixLength == 0)
                return true;
            const int maxTokenLength = MaxDisplayNameBytes / 3 * 4;
            if (suffixLength <= 1 || suffixLength > maxTokenLength + 1 || fileName[guidEnd] != '~')
                return false;

            int start = guidEnd + 1;
            int end = start + suffixLength - 1;
            for (int i = start; i < end; i++)
            {
                char c = fileName[i];
                if (
                    c
                    is not (
                        >= 'A'
                        and <= 'Z'
                        or >= 'a'
                        and <= 'z'
                        or >= '0'
                        and <= '9'
                        or '-'
                        or '_'
                    )
                )
                    return false;
            }

            token = fileName.Substring(start, end - start);
            return true;
        }

        private static bool IsLocalZip(string persistentPath, string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path))
                    return false;

                string directory = GetBackupDirectory(persistentPath, create: false);
                string fullPath = Path.GetFullPath(path);
                var comparison =
                    Path.DirectorySeparatorChar == '\\'
                        ? StringComparison.OrdinalIgnoreCase
                        : StringComparison.Ordinal;
                if (
                    !string.Equals(path, fullPath, comparison)
                    || !string.Equals(Path.GetDirectoryName(fullPath), directory, comparison)
                    || !string.Equals(
                        Path.GetExtension(fullPath),
                        ZipExtension,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    return false;

                FileAttributes attributes = File.GetAttributes(fullPath);
                return (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0
                    && new FileInfo(fullPath).Length is > 0 and <= MaxZipBytes;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string GetBackupDirectory(string persistentPath, bool create)
        {
            if (string.IsNullOrEmpty(persistentPath))
                throw new IOException("缺少持久数据目录");

            string root = Path.GetFullPath(persistentPath);
            if (Directory.Exists(root))
                RequireDirectory(root);

            string directory = Path.Combine(root, DirectoryName);
            if (create)
                Directory.CreateDirectory(directory);

            RequireDirectory(directory);
            return directory;
        }

        private static void RequireDirectory(string path)
        {
            FileAttributes attributes = File.GetAttributes(path);
            if (
                (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint))
                != FileAttributes.Directory
            )
                throw new IOException("备份路径不是普通目录");
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static T CallAndroid<T>(string method, params object[] arguments)
        {
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null)
                    return default;

                using var transfer = new AndroidJavaClass(
                    "com.nyaon.projectether.PlayerArchiveTransfer"
                );
                var supplied = new object[arguments.Length + 1];
                supplied[0] = activity;
                Array.Copy(arguments, 0, supplied, 1, arguments.Length);
                return transfer.CallStatic<T>(method, supplied);
            }
            catch (Exception ex)
            {
                Debug.LogWarning(
                    $"[PlayerArchiveTransfer] 无法请求 Android 文件传输: {ex.Message}"
                );
                return default;
            }
        }
#endif
    }
}
