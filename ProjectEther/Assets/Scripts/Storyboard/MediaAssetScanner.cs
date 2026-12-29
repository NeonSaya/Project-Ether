using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using OsuVR.Storyboard.Data;
using UnityEngine;

namespace OsuVR.Storyboard
{
    /// <summary>
    /// 资产嗅探器：在谱面目录中检测视频、故事板(.osb)、静态背景图等媒体资产
    /// </summary>
    public static class MediaAssetScanner
    {
        public struct ScanResult
        {
            public bool HasVideo;
            public string VideoPath;
            public int VideoOffset;
            public bool HasStoryboard;
            public string OsbPath;
            public int StoryboardCommandCount;
            public string BackgroundPath;
        }

        /// <summary>Unity VideoPlayer 跨平台可解码的格式（Windows WMF / Android MediaCodec 均保证）</summary>
        static readonly string[] SupportedVideoExtensions = { ".mp4", ".webm", ".mov" };

        internal static bool HasVideoFile(string folder, string name) =>
            !string.IsNullOrEmpty(name)
            && Array.Exists(
                SupportedVideoExtensions,
                ext => name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)
            )
            && HasAsset(folder, name);

        internal static bool IsVisual(string type) =>
            type == "4"
            || type == "6"
            || type.Equals("Sprite", StringComparison.OrdinalIgnoreCase)
            || type.Equals("Animation", StringComparison.OrdinalIgnoreCase);

        private static string FindStoryboard(string folder)
        {
            string first = null;
            foreach (string file in Directory.EnumerateFiles(folder))
                if (
                    file.EndsWith(".osb", StringComparison.OrdinalIgnoreCase)
                    && (first == null || StringComparer.OrdinalIgnoreCase.Compare(file, first) < 0)
                )
                    first = file;
            return first;
        }

        // 只在首次启用筛选时检查。找到一张可用图就退出，不解析整条演出时间轴。
        internal static bool HasVisualStoryboard(BeatmapSet set, CancellationToken token = default)
        {
            try
            {
                var osb = FindStoryboard(set.FolderPath);
                if (osb != null && ContainsVisual(set.FolderPath, osb, true, token))
                    return true;
                foreach (var map in set.Difficulties)
                    if (
                        map.HasInlineVisual
                        && ContainsVisual(set.FolderPath, map.OsuFilePath, false, token)
                    )
                        return true;
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                )
            {
                Debug.LogWarning($"[MediaScanner] 无法检查故事板: {ex.Message}");
            }
            return false;
        }

        private static bool ContainsVisual(
            string folder,
            string path,
            bool shared,
            CancellationToken token
        )
        {
            var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var missing = new HashSet<string>(StringComparer.Ordinal);
            bool events = shared;
            bool definitions = false;
            foreach (string line in File.ReadLines(path))
            {
                token.ThrowIfCancellationRequested();
                if (line.Length == 0 || line[0] == ' ' || line[0] == '_' || line[0] == '/')
                    continue;
                if (line[0] == '[')
                {
                    definitions = line.Trim()
                        .Equals("[Variables]", StringComparison.OrdinalIgnoreCase);
                    events = line.Trim().Equals("[Events]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (definitions && line[0] == '$')
                {
                    int eq = line.IndexOf('=');
                    if (eq > 1)
                        variables[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                if (!events)
                    continue;
                string expanded = StoryboardParser.SubstituteVariables(line, variables);
                int comma = expanded.IndexOf(',');
                if (comma < 1 || !IsVisual(expanded.Substring(0, comma).Trim()))
                    continue;
                var parts = StoryboardParser.SplitCsv(expanded);
                if (
                    parts.Count < 6
                    || (
                        Enum.TryParse(parts[1].Trim(), true, out SBLayer layer)
                        && layer == SBLayer.Fail
                    )
                )
                    continue;
                string name = parts[3].Trim().Trim('"');
                string type = parts[0].Trim();
                if (type == "6" || type.Equals("Animation", StringComparison.OrdinalIgnoreCase))
                    name = SBStoryboardAnimation.FramePath(name, 0);
                if (missing.Add(name) && HasAsset(folder, name))
                    return true;
            }
            return false;
        }

        private static bool HasAsset(string folder, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(folder))
                return false;
            string path = name.Trim().Replace('\\', '/');
            if (
                path.StartsWith("/")
                || path.Contains(':')
                || Array.IndexOf(path.Split('/'), "..") >= 0
            )
                return false;
            try
            {
                return File.Exists(BeatmapAssetPath.ResolveMediaFile(folder, path));
            }
            catch (System.Exception ex)
                when (ex is IOException
                    || ex is System.UnauthorizedAccessException
                    || ex is System.ArgumentException
                )
            {
                return false;
            }
        }

        /// <summary>
        /// 扫描谱面目录，检测可用的媒体资产
        /// </summary>
        public static ScanResult Scan(Beatmap beatmap, string osuFilePath)
        {
            string folder = Path.GetDirectoryName(osuFilePath);
            var result = new ScanResult();

            // 1. 从 [Events] 解析结果获取视频引用
            if (!string.IsNullOrEmpty(beatmap.Events.VideoFilename))
            {
                // Android 反斜杠非分隔符：归一化谱面里的 Windows 风格路径
                string path = StoryboardRenderer.ResolveStoryboardAssetPath(
                    folder,
                    beatmap.Events.VideoFilename
                );
                if (File.Exists(path))
                {
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    if (System.Array.IndexOf(SupportedVideoExtensions, ext) >= 0)
                    {
                        result.HasVideo = true;
                        result.VideoPath = path;
                        result.VideoOffset = beatmap.Events.VideoOffset;
                        Debug.Log($"[MediaScanner] 检测到视频: {beatmap.Events.VideoFilename}");
                    }
                    else
                    {
                        // 此前直接把 .avi/.mkv/.flv 交给 VideoPlayer，必然解码失败
                        // 现在显式跳过并回退背景图，日志告知原因
                        Debug.LogWarning(
                            $"[MediaScanner] 视频格式 VideoPlayer 无法解码 ({ext})，回退到背景图: {beatmap.Events.VideoFilename}"
                        );
                    }
                }
                else
                {
                    Debug.LogWarning($"[MediaScanner] [Events] 引用了视频文件但不存在: {path}");
                }
            }

            // 2. 扫描目录中的 .osb 文件
            try
            {
                result.OsbPath = FindStoryboard(folder);
                if (result.OsbPath != null)
                {
                    result.HasStoryboard = true;
                    Debug.Log($"[MediaScanner] 检测到 .osb: {Path.GetFileName(result.OsbPath)}");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[MediaScanner] 扫描 .osb 失败: {e.Message}");
            }

            // 3. 检查 [Events] 中是否有内联 Storyboard 命令
            if (beatmap.Events.StoryboardLines.Count > 0)
            {
                result.HasStoryboard = true;
                result.StoryboardCommandCount = beatmap.Events.StoryboardLines.Count;
                Debug.Log(
                    $"[MediaScanner] 检测到内联故事板命令: {result.StoryboardCommandCount} 行"
                );
            }

            // 4. 查找静态背景图
            if (!string.IsNullOrEmpty(beatmap.Events.BackgroundFilename))
            {
                string bgPath = StoryboardRenderer.ResolveStoryboardAssetPath(
                    folder,
                    beatmap.Events.BackgroundFilename
                );
                if (File.Exists(bgPath))
                {
                    result.BackgroundPath = bgPath;
                }
            }

            return result;
        }
    }
}
