using System;
using System.Collections.Generic;
using System.IO;

namespace OsuVR
{
    internal static class BeatmapAssetPath
    {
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
            string exact = GetExactPath(folder, reference);
            if (exact == null)
                yield break;

            // 先让调用者尝试原路径，精确命中时不会枚举目录。
            yield return exact;
            string fallback = ResolveBySegment(folder, exact);
            if (fallback != null && fallback != exact)
                yield return fallback;
        }

        private static string GetExactPath(string folder, string reference)
        {
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(reference))
                return null;

            try
            {
                string relative = reference.Trim().Trim('"').Replace('\\', '/');
                return string.IsNullOrWhiteSpace(relative)
                    ? null
                    : Path.GetFullPath(Path.Combine(folder, relative));
            }
            catch (Exception e)
                when (e is ArgumentException || e is IOException || e is NotSupportedException)
            {
                return null;
            }
        }

        private static string ResolveBySegment(string folder, string exact)
        {
            try
            {
                // 仅在谱面目录内逐段回退，保留精确路径原有的查找规则。
                string root =
                    Path.GetFullPath(folder).TrimEnd('/', '\\') + Path.DirectorySeparatorChar;
                if (!exact.StartsWith(root, StringComparison.Ordinal))
                    return null;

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
