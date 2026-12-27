using System;
using System.Collections.Generic;
using System.IO;

namespace OsuVR
{
    internal static class BeatmapAssetPath
    {
        // UnityWebRequest 读取本地文件时会把未转义的加号解释为空格。
        // 先处理路径中的中文、百分号与井号，再单独编码加号，避免二次转义。
        internal static string AudioUri(string path) =>
            new Uri(Path.GetFullPath(path)).AbsoluteUri.Replace("+", "%2B");

        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg" };

        // 选歌背景、视频和故事板使用相同的目录边界与大小写回退。无扩展名的图片按原顺序查找。
        internal static string ResolveMediaFile(string folder, string reference)
        {
            if (string.IsNullOrWhiteSpace(reference))
                return null;
            string name = reference.Trim().Trim('"').Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(name))
                return null;
            try
            {
                if (Path.HasExtension(name))
                    return ResolveFile(folder, name);
            }
            catch (ArgumentException)
            {
                // 部分 Mono 后端会在检查扩展名时提前拒绝非法路径。只略过这一份素材。
                return null;
            }

            foreach (string extension in ImageExtensions)
            {
                string path = ResolveFile(folder, name + extension);
                if (path != null)
                    return path;
            }
            return null;
        }

        internal static string ResolveFile(string folder, string reference)
        {
            foreach (string candidate in EnumerateCandidates(folder, reference))
            {
                if (File.Exists(candidate))
                    return candidate;
            }
            return null;
        }

        internal static IEnumerable<string> EnumerateCandidates(string folder, string reference)
        {
            string exact = GetExactPath(folder, reference, out string root);
            if (exact == null)
                yield break;

            // 先让调用者尝试原路径，精确命中时不会枚举目录。
            yield return exact;
            string fallback = ResolveBySegment(root, exact);
            if (fallback != null && fallback != exact)
                yield return fallback;
        }

        private static string GetExactPath(string folder, string reference, out string root)
        {
            root = null;
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(reference))
                return null;

            try
            {
                string relative = reference.Trim().Trim('"').Replace('\\', '/');
                if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative))
                    return null;
                // 精确查找与大小写回退共用带分隔符的目录边界，禁止跨谱包取文件。
                root = Path.GetFullPath(folder).TrimEnd('/', '\\') + Path.DirectorySeparatorChar;
                var exact = Path.GetFullPath(Path.Combine(root, relative));
                return exact.StartsWith(root, StringComparison.Ordinal) ? exact : null;
            }
            catch (Exception e)
                when (e is ArgumentException || e is IOException || e is NotSupportedException)
            {
                return null;
            }
        }

        private static string ResolveBySegment(string root, string exact)
        {
            try
            {
                string[] parts = exact.Substring(root.Length).Split(Path.DirectorySeparatorChar);
                string current = root;
                for (int i = 0; i < parts.Length; i++)
                {
                    bool isFile = i == parts.Length - 1;
                    string candidate = Path.Combine(current, parts[i]);
                    if (isFile ? File.Exists(candidate) : Directory.Exists(candidate))
                    {
                        current = candidate;
                        continue;
                    }

                    var entries = isFile
                        ? Directory.EnumerateFiles(current)
                        : Directory.EnumerateDirectories(current);
                    string match = null;
                    foreach (string entry in entries)
                    {
                        if (
                            string.Equals(
                                Path.GetFileName(entry),
                                parts[i],
                                StringComparison.OrdinalIgnoreCase
                            ) && (match == null || string.CompareOrdinal(entry, match) < 0)
                        )
                            match = entry;
                    }

                    if (match == null)
                        return null;
                    current = match;
                }

                return current;
            }
            catch (Exception e)
                when (e is ArgumentException
                    || e is IOException
                    || e is UnauthorizedAccessException
                    || e is NotSupportedException
                )
            {
                return null;
            }
        }
    }
}
