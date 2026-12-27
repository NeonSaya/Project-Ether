using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OsuVR.Storyboard.Data;
using UnityEngine;

namespace OsuVR.Storyboard
{
    /// <summary>
    /// Storyboard 纯 C# 解析引擎：
    /// 将原始命令字符串列表转换为内存对象树 (SBStoryboard)
    /// 支持 Sprite, Animation, Loop, Trigger 及所有标准命令类型
    /// </summary>
    public static class StoryboardParser
    {
        /// <summary>
        /// 解析 StoryboardLines 列表，返回完整的内存对象树
        /// 自动提取并应用 [Variables] 段中的变量替换
        /// </summary>
        public static SBStoryboard Parse(List<string> lines)
        {
            var processedLines = PreprocessLines(lines, null);
            return ParseInternal(processedLines);
        }

        /// <summary>
        /// 解析 StoryboardLines 列表，使用外部传入的变量进行替换
        /// 用于 .osu 内联 SB 命令 (外部变量来自 .osu 的 [Variables] 段)
        /// </summary>
        public static SBStoryboard Parse(
            List<string> lines,
            Dictionary<string, string> externalVariables
        )
        {
            var processedLines = PreprocessLines(lines, externalVariables);
            return ParseInternal(processedLines);
        }

        /// <summary>
        /// 预处理: 提取 [Variables]、过滤注释和段头、执行变量替换
        /// </summary>
        static List<string> PreprocessLines(
            List<string> lines,
            Dictionary<string, string> externalVariables
        )
        {
            // 合并外部变量与内部变量
            var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (externalVariables != null)
            {
                foreach (var kv in externalVariables)
                    variables[kv.Key] = kv.Value;
            }

            // 第一遍: 提取 [Variables] 段中的变量定义
            bool inVariables = false;
            var filtered = new List<string>(lines.Count);
            foreach (var rawLine in lines)
            {
                if (!inVariables && IsPropertyLine(rawLine))
                {
                    filtered.Add(rawLine);
                    continue;
                }
                if (string.IsNullOrWhiteSpace(rawLine))
                    continue;
                string trimmed = rawLine.Trim();

                // 跳过注释
                if (trimmed.StartsWith("//"))
                    continue;

                // 检测段头
                if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                {
                    string sectionName = trimmed.Substring(1, trimmed.Length - 2);
                    if (string.Equals(sectionName, "Variables", StringComparison.OrdinalIgnoreCase))
                    {
                        inVariables = true;
                        continue;
                    }
                    inVariables = false;
                    filtered.Add(rawLine);
                    continue;
                }

                if (inVariables)
                {
                    // 解析 $key=value
                    if (trimmed.StartsWith("$"))
                    {
                        int eqIndex = trimmed.IndexOf('=');
                        if (eqIndex > 0)
                        {
                            string key = trimmed.Substring(0, eqIndex).Trim();
                            string value = trimmed.Substring(eqIndex + 1).Trim();
                            variables[key] = value;
                        }
                    }
                    continue;
                }

                filtered.Add(rawLine);
            }

            // 第二遍: 对所有行执行变量替换
            if (variables.Count == 0)
                return filtered;

            for (int i = 0; i < filtered.Count; i++)
                filtered[i] = SubstituteVariables(filtered[i], variables);
            return filtered;
        }

        /// <summary>
        /// 递归替换行中的 $variable 引用 (防循环引用)
        /// </summary>
        internal static string SubstituteVariables(
            string line,
            Dictionary<string, string> variables
        )
        {
            if (string.IsNullOrEmpty(line) || !line.Contains("$"))
                return line;

            var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string result = line;
            int safetyLimit = 100;

            while (safetyLimit-- > 0 && result.Contains("$"))
            {
                bool anyReplaced = false;
                foreach (var kv in variables)
                {
                    if (replaced.Contains(kv.Key))
                        continue;
                    if (result.Contains(kv.Key))
                    {
                        result = result.Replace(kv.Key, kv.Value);
                        replaced.Add(kv.Key);
                        anyReplaced = true;
                    }
                }
                if (!anyReplaced)
                    break;
            }
            return result;
        }

        /// <summary>
        /// 计算行的缩进层级（前导空格/下划线数）。osu! 规范：1 级=sprite 直接命令，2 级=Loop 内层命令。
        /// </summary>
        static int GetIndentLevel(string rawLine)
        {
            int level = 0;
            foreach (char ch in rawLine)
            {
                if (ch == ' ' || ch == '_')
                    level++;
                else
                    break;
            }
            return level;
        }

        // 只快速识别标准缩进的属性命令。变量、循环、触发、旧式对象和特殊前缀走原分支。
        static bool IsPropertyLine(string line)
        {
            if (string.IsNullOrEmpty(line) || (line[0] != ' ' && line[0] != '_'))
                return false;
            int i = GetIndentLevel(line);
            if (i + 1 >= line.Length)
                return false;
            char type = line[i];
            if (type == 'M' && (line[i + 1] == 'X' || line[i + 1] == 'Y'))
                return i + 2 < line.Length && line[i + 2] == ',';
            return line[i + 1] == ',' && type is 'F' or 'M' or 'S' or 'V' or 'R' or 'C' or 'P';
        }

        /// <summary>
        /// 内部解析核心 (变量替换已完成)
        /// </summary>
        static SBStoryboard ParseInternal(List<string> lines)
        {
            var storyboard = new SBStoryboard();
            SBElement currentElement = null;
            SBLoop currentLoop = null;
            SBTrigger currentTrigger = null;
            int commandSequence = 0;

            foreach (var rawLine in lines)
            {
                if (string.IsNullOrWhiteSpace(rawLine))
                    continue;

                try
                {
                    if (IsPropertyLine(rawLine))
                    {
                        if (currentElement != null)
                            AddProperty(rawLine.AsSpan().Trim().TrimStart('_'), rawLine);
                        continue;
                    }
                    // 判断是主对象行还是命令行
                    // 主对象行: 不以空格开头 (Sprite, Animation)
                    // 命令行: 以空格或下划线开头, 或者是 L,/T, 开头的循环/触发器
                    string line = rawLine.Trim().TrimStart('_');
                    bool isCommand =
                        rawLine.StartsWith(" ")
                        || rawLine.StartsWith("_")
                        || line.StartsWith("L,")
                        || line.StartsWith("l,")
                        || line.StartsWith("T,")
                        || line.StartsWith("t,");

                    if (!isCommand)
                    {
                        // 主对象行
                        currentLoop = null;
                        currentTrigger = null;
                        currentElement = ParseElement(line, storyboard);
                        if (currentElement != null)
                            storyboard.AddElement(currentElement);
                    }
                    else if (currentElement != null)
                    {
                        // 命令行
                        if (
                            line.StartsWith("_L")
                            || line.StartsWith("_l")
                            || line.StartsWith("L,")
                            || line.StartsWith("l,")
                        )
                        {
                            // Loop 命令: _L,startTime,loopCount 或 L,startTime,loopCount
                            // 去掉前缀 ("_L," 或 "L,") 后传给 ParseLoop
                            string loopData = line;
                            if (loopData.StartsWith("_L,") || loopData.StartsWith("_l,"))
                                loopData = loopData.Substring(3);
                            else if (loopData.StartsWith("L,") || loopData.StartsWith("l,"))
                                loopData = loopData.Substring(2);
                            currentTrigger = null;
                            currentLoop = ParseLoop(loopData);
                            if (currentLoop != null)
                                currentElement.Loops.Add(currentLoop);
                        }
                        else if (
                            line.StartsWith("_T")
                            || line.StartsWith("_t")
                            || line.StartsWith("T,")
                            || line.StartsWith("t,")
                        )
                        {
                            // Trigger 命令: _T,triggerName,startTime,endTime 或 T,triggerName,startTime,endTime
                            currentLoop = null;
                            string triggerData = line;
                            if (triggerData.StartsWith("_T,") || triggerData.StartsWith("_t,"))
                                triggerData = triggerData.Substring(3);
                            else if (triggerData.StartsWith("T,") || triggerData.StartsWith("t,"))
                                triggerData = triggerData.Substring(2);
                            currentTrigger = ParseTrigger(triggerData, currentElement);
                        }
                        else
                        {
                            AddProperty(line.AsSpan(), rawLine);
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[SBParser] 解析行失败: {rawLine}\n{e.Message}");
                }
            }

            void AddProperty(ReadOnlySpan<char> line, string rawLine)
            {
                // 缩进回到一级时关闭循环或触发块，确保后续命令回到精灵自身。
                if (GetIndentLevel(rawLine) < 2)
                {
                    currentLoop = null;
                    currentTrigger = null;
                }
                object target =
                    currentTrigger != null
                        ? (object)currentTrigger
                        : (currentLoop != null ? (object)currentLoop : currentElement);
                ParseCommand(line, target, commandSequence++);
            }

            SBDebugLog.Mem(
                $"ParseInternal 完成: {storyboard.TotalElementCount} 元素, {lines.Count} 行"
            );
            return storyboard;
        }

        /// <summary>
        /// 从 .osb 文件解析 Storyboard
        /// </summary>
        public static SBStoryboard ParseFile(string osbPath)
        {
            if (string.IsNullOrEmpty(osbPath) || !File.Exists(osbPath))
            {
                Debug.LogWarning($"[SBParser] .osb 文件不存在: {osbPath}");
                return new SBStoryboard();
            }

            try
            {
                var lines = new List<string>(File.ReadLines(osbPath));
                Debug.Log(
                    $"[SBParser] 读取 .osb 文件: {Path.GetFileName(osbPath)}, {lines.Count} 行"
                );
                return Parse(lines);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SBParser] 读取 .osb 文件失败: {e.Message}");
                return new SBStoryboard();
            }
        }

        // =====================================================
        //  元素解析
        // =====================================================

        static SBElement ParseElement(string line, SBStoryboard storyboard)
        {
            var parts = SplitCsv(line);
            if (parts.Count < 4)
                return null;

            string type = parts[0].Trim();
            if (type == "5" || type.Equals("Sample", StringComparison.OrdinalIgnoreCase))
            {
                // 声音事件只有四或五列，必须先于图像的六列检查。项目没有失败状态。
                if (
                    !double.TryParse(
                        parts[1],
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double time
                    )
                    || double.IsNaN(time)
                    || double.IsInfinity(time)
                    || !Enum.TryParse(parts[2].Trim(), true, out SBLayer sampleLayer)
                    || sampleLayer == SBLayer.Fail
                    || (uint)sampleLayer > (uint)SBLayer.Overlay
                )
                    return null;

                string filename = parts[3].Trim().Trim('"').Replace('\\', '/');
                float volume =
                    parts.Count > 4 && !string.IsNullOrWhiteSpace(parts[4])
                        ? Mathf.Clamp01(ParseFloat(parts[4]) / 100f)
                        : 1f;
                if (filename.Length > 0 && volume > 0)
                    storyboard.Samples.Add(new SBSample(time, filename, volume));
                return null;
            }

            if (parts.Count < 6)
                return null;

            // 远古谱面可能缺少 Layer/Origin 声明，使用 osu! 官方默认值
            SBLayer layer = SBLayer.Background;
            SBOrigin origin = SBOrigin.Centre;
            if (parts.Count > 1 && !string.IsNullOrWhiteSpace(parts[1]))
                Enum.TryParse(parts[1].Trim(), true, out layer);
            if (parts.Count > 2 && !string.IsNullOrWhiteSpace(parts[2]))
                Enum.TryParse(parts[2].Trim(), true, out origin);

            string imagePath = parts[3].Trim().Trim('"');
            float x = ParseFloat(parts[4]);
            float y = ParseFloat(parts[5]);

            var pos = new Vector2(x, y);

            if (type == "4" || type.Equals("Sprite", StringComparison.OrdinalIgnoreCase))
            {
                return new SBStoryboardSprite(layer, origin, imagePath, pos);
            }
            else if (type == "6" || type.Equals("Animation", StringComparison.OrdinalIgnoreCase))
            {
                // Animation,layer,origin,"imagePath",x,y,frameCount,frameDelay,loopType（依次为: 图层,原点,图片路径,坐标,帧数,帧延迟,循环方式）
                int frameCount = parts.Count > 6 ? ParseInt(parts[6]) : 1;
                double frameDelay = parts.Count > 7 ? ParseDouble(parts[7]) : 0;
                var loopType =
                    parts.Count > 8
                    && (
                        parts[8].Trim() == "1"
                        || parts[8].Trim().Equals("LoopOnce", StringComparison.OrdinalIgnoreCase)
                    )
                        ? SBAnimationLoopType.LoopOnce
                        : SBAnimationLoopType.LoopForever;
                return new SBStoryboardAnimation(
                    layer,
                    origin,
                    imagePath,
                    pos,
                    frameCount,
                    frameDelay,
                    loopType
                );
            }

            return null;
        }

        // =====================================================
        //  命令解析
        // =====================================================

        // 最长的 C 命令使用前十列。只保存列尾位置，空列、引号和多余列沿用 SplitCsv 的规则。
        readonly ref struct CommandFields
        {
            readonly ReadOnlySpan<char> line;
            readonly ReadOnlySpan<int> ends;
            public int Count => ends.Length;
            public ReadOnlySpan<char> this[int index]
            {
                get
                {
                    int start = index == 0 ? 0 : ends[index - 1] + 1;
                    return line.Slice(start, ends[index] - start);
                }
            }

            public CommandFields(ReadOnlySpan<char> line, Span<int> buffer)
            {
                this.line = line;
                int count = 0;
                bool quoted = false;
                for (int i = 0; i < line.Length && count < buffer.Length; i++)
                {
                    if (line[i] == '"')
                        quoted = !quoted;
                    else if (line[i] == ',' && !quoted)
                        buffer[count++] = i;
                }
                if (count < buffer.Length)
                    buffer[count++] = line.Length;
                ends = buffer.Slice(0, count);
            }
        }

        static void ParseCommand(ReadOnlySpan<char> line, object target, int sequence)
        {
            var parts = new CommandFields(line, stackalloc int[10]);
            if (parts.Count < 4)
                return;

            // osu! 格式: Type,Easing,StartTime,EndTime,Values...
            //             [0]    [1]      [2]       [3]     [4+]
            var type = parts[0].Trim();

            // Easing 可以是数值 0–35 或名称。
            SBEasing easing = SBEasing.Linear;
            var easingField = parts[1].Trim();
            if (int.TryParse(easingField, out int easingInt))
            {
                if (easingInt >= 0 && easingInt <= 35)
                    easing = (SBEasing)easingInt;
            }
            else
                Enum.TryParse(easingField.ToString(), true, out easing);

            // StartTime 开始时间 (parts[2]), EndTime 结束时间 (parts[3])
            double startTime = ParseDouble(parts[2]);
            double endTime = parts[3].Trim().IsEmpty ? startTime : ParseDouble(parts[3]);

            // 确保 endTime >= startTime
            if (endTime < startTime)
                endTime = startTime;

            // MX、MY 是仅有的双字母命令，不能把单独的 X 或 Y 当成移动。
            if (type.Length == 2 && type[0] == 'M' && (type[1] == 'X' || type[1] == 'Y'))
            {
                float from = parts.Count > 4 ? ParseFloat(parts[4]) : 0f;
                float to = parts.Count > 5 ? ParseFloat(parts[5]) : from;
                if (type[1] == 'X')
                    AddMoveXCommand(target, sequence, easing, startTime, endTime, from, to);
                else
                    AddMoveYCommand(target, sequence, easing, startTime, endTime, from, to);
                return;
            }
            if (type.Length != 1)
                return;
            switch (type[0])
            {
                case 'F':
                    // F,easing,startTime,endTime,startOpacity[,endOpacity]（依次为: 缓动,开始时间,结束时间,起始不透明度[,结束不透明度]）
                    // F,easing,startTime,,opacity (空 endTime = 立即设置)
                    {
                        float fadeStart = parts.Count > 4 ? ParseFloat(parts[4]) : 1f;
                        float fadeEnd = parts.Count > 5 ? ParseFloat(parts[5]) : fadeStart;
                        AddFadeCommand(
                            target,
                            sequence,
                            easing,
                            startTime,
                            endTime,
                            fadeStart,
                            fadeEnd
                        );
                    }
                    break;

                case 'M':
                    // M,easing,startTime,endTime,startX,startY[,endX,endY]（依次为: 缓动,开始时间,结束时间,起始X,起始Y[,结束X,结束Y]）
                    if (parts.Count < 6)
                        break; // 至少需要 startX,startY
                    AddMoveCommand(
                        target,
                        sequence,
                        easing,
                        startTime,
                        endTime,
                        new Vector2(ParseFloat(parts[4]), ParseFloat(parts[5])),
                        parts.Count > 7
                            ? new Vector2(ParseFloat(parts[6]), ParseFloat(parts[7]))
                            : new Vector2(ParseFloat(parts[4]), ParseFloat(parts[5]))
                    );
                    break;

                case 'S':
                    // S,easing,startTime,endTime,startScale[,endScale]（依次为: 缓动,开始时间,结束时间,起始缩放[,结束缩放]）
                    AddScaleCommand(
                        target,
                        sequence,
                        easing,
                        startTime,
                        endTime,
                        parts.Count > 4 ? ParseFloat(parts[4]) : 1f,
                        parts.Count > 5
                            ? ParseFloat(parts[5])
                            : (parts.Count > 4 ? ParseFloat(parts[4]) : 1f)
                    );
                    break;

                case 'V':
                    // V,easing,startTime,endTime,startScaleX,startScaleY,endScaleX,endScaleY（依次为: 缓动,开始时间,结束时间,起始缩放X,起始缩放Y,结束缩放X,结束缩放Y）
                    if (parts.Count < 6)
                        break;
                    AddScaleVectorCommand(
                        target,
                        sequence,
                        easing,
                        startTime,
                        endTime,
                        ParseFloat(parts[4]),
                        ParseFloat(parts[5]),
                        parts.Count > 7 ? ParseFloat(parts[6]) : ParseFloat(parts[4]),
                        parts.Count > 7 ? ParseFloat(parts[7]) : ParseFloat(parts[5])
                    );
                    break;

                case 'R':
                    // R,easing,startTime,endTime,startRotation[,endRotation]（依次为: 缓动,开始时间,结束时间,起始旋转[,结束旋转]）
                    AddRotateCommand(
                        target,
                        sequence,
                        easing,
                        startTime,
                        endTime,
                        parts.Count > 4 ? ParseFloat(parts[4]) : 0f,
                        parts.Count > 5
                            ? ParseFloat(parts[5])
                            : (parts.Count > 4 ? ParseFloat(parts[4]) : 0f)
                    );
                    break;

                case 'C':
                    if (parts.Count < 7)
                        break;
                    var startColor = new Color(
                        ParseFloat(parts[4]) / 255f,
                        ParseFloat(parts[5]) / 255f,
                        ParseFloat(parts[6]) / 255f,
                        1
                    );
                    var endColor = new Color(
                        parts.Count > 7 ? ParseFloat(parts[7]) / 255f : startColor.r,
                        parts.Count > 8 ? ParseFloat(parts[8]) / 255f : startColor.g,
                        parts.Count > 9 ? ParseFloat(parts[9]) / 255f : startColor.b,
                        1
                    );
                    AddColorCommand(
                        target,
                        sequence,
                        easing,
                        startTime,
                        endTime,
                        startColor,
                        endColor
                    );
                    break;

                case 'P':
                    // P,easing,startTime,endTime,parameter（依次为: 缓动,开始时间,结束时间,参数名）
                    string param = parts.Count > 4 ? parts[4].Trim().ToString() : "";
                    AddParameterCommand(target, sequence, easing, startTime, endTime, param);
                    break;
            }
        }

        static SBLoop ParseLoop(string data)
        {
            var parts = SplitCsv(data);
            if (parts.Count < 2)
                return null;
            // LegacyStoryboardDecoder 向 lazer 传入 max(0, fileCount - 1),
            // 因为 lazer 内部的重复次数不含首次播放。
            return new SBLoop(ParseDouble(parts[0]), Math.Max(1, ParseInt(parts[1])));
        }

        static SBTrigger ParseTrigger(string data, SBElement element)
        {
            var parts = SplitCsv(data);
            if (parts.Count == 0)
                return null;
            var trigger = new SBTrigger(
                parts[0].Trim(),
                parts.Count > 1 && parts[1].Length > 0 ? ParseDouble(parts[1]) : double.MinValue,
                parts.Count > 2 && parts[2].Length > 0 ? ParseDouble(parts[2]) : double.MaxValue
            );
            trigger.GroupNumber = parts.Count > 3 ? -ParseInt(parts[3]) : 0;
            element.Triggers.Add(trigger);
            return trigger;
        }

        // =====================================================
        //  命令分发到正确的容器
        // =====================================================

        static void AddFadeCommand(
            object target,
            int sequence,
            SBEasing easing,
            double start,
            double end,
            float v1,
            float v2
        )
        {
            var cmd = new SBFadeCommand(easing, start, end, v1, v2);
            cmd.Sequence = sequence;
            if (target is SBElement elem)
                elem.FadeCommands.Add(cmd);
            else if (target is SBLoop loop)
                loop.FadeCommands.Add(cmd);
            else if (target is SBTrigger trigger)
                trigger.Commands.Add(cmd);
        }

        static void AddMoveCommand(
            object target,
            int sequence,
            SBEasing easing,
            double start,
            double end,
            Vector2 v1,
            Vector2 v2
        )
        {
            var cmd = new SBMoveCommand(easing, start, end, v1, v2);
            cmd.Sequence = sequence;
            if (target is SBElement elem)
                elem.MoveCommands.Add(cmd);
            else if (target is SBLoop loop)
                loop.MoveCommands.Add(cmd);
            else if (target is SBTrigger trigger)
                trigger.Commands.Add(cmd);
        }

        static void AddMoveXCommand(
            object target,
            int sequence,
            SBEasing easing,
            double start,
            double end,
            float v1,
            float v2
        )
        {
            var cmd = new SBMoveAxisCommand(SBCommandType.MX, easing, start, end, v1, v2);
            cmd.Sequence = sequence;
            if (target is SBElement elem)
                elem.MoveXCommands.Add(cmd);
            else if (target is SBLoop loop)
                loop.MoveXCommands.Add(cmd);
            else if (target is SBTrigger trigger)
                trigger.Commands.Add(cmd);
        }

        static void AddMoveYCommand(
            object target,
            int sequence,
            SBEasing easing,
            double start,
            double end,
            float v1,
            float v2
        )
        {
            var cmd = new SBMoveAxisCommand(SBCommandType.MY, easing, start, end, v1, v2);
            cmd.Sequence = sequence;
            if (target is SBElement elem)
                elem.MoveYCommands.Add(cmd);
            else if (target is SBLoop loop)
                loop.MoveYCommands.Add(cmd);
            else if (target is SBTrigger trigger)
                trigger.Commands.Add(cmd);
        }

        static void AddScaleCommand(
            object target,
            int sequence,
            SBEasing easing,
            double start,
            double end,
            float v1,
            float v2
        )
        {
            var cmd = new SBScaleCommand(easing, start, end, v1, v2);
            cmd.Sequence = sequence;
            if (target is SBElement elem)
                elem.ScaleCommands.Add(cmd);
            else if (target is SBLoop loop)
                loop.ScaleCommands.Add(cmd);
            else if (target is SBTrigger trigger)
                trigger.Commands.Add(cmd);
        }

        static void AddScaleVectorCommand(
            object target,
            int sequence,
            SBEasing easing,
            double start,
            double end,
            float startX,
            float startY,
            float endX,
            float endY
        )
        {
            // V 命令: 非均匀缩放
            var cmd = new SBScaleVectorCommand(easing, start, end, startX, startY, endX, endY);
            cmd.Sequence = sequence;
            if (target is SBElement elem)
                elem.ScaleVectorCommands.Add(cmd);
            else if (target is SBLoop loop)
                loop.ScaleVectorCommands.Add(cmd);
            else if (target is SBTrigger trigger)
                trigger.Commands.Add(cmd);
        }

        static void AddRotateCommand(
            object target,
            int sequence,
            SBEasing easing,
            double start,
            double end,
            float v1,
            float v2
        )
        {
            var cmd = new SBRotateCommand(easing, start, end, v1, v2);
            cmd.Sequence = sequence;
            if (target is SBElement elem)
                elem.RotateCommands.Add(cmd);
            else if (target is SBLoop loop)
                loop.RotateCommands.Add(cmd);
            else if (target is SBTrigger trigger)
                trigger.Commands.Add(cmd);
        }

        static void AddColorCommand(
            object target,
            int sequence,
            SBEasing easing,
            double start,
            double end,
            Color v1,
            Color v2
        )
        {
            var cmd = new SBColorCommand(easing, start, end, v1, v2);
            cmd.Sequence = sequence;
            if (target is SBElement elem)
                elem.ColorCommands.Add(cmd);
            else if (target is SBLoop loop)
                loop.ColorCommands.Add(cmd);
            else if (target is SBTrigger trigger)
                trigger.Commands.Add(cmd);
        }

        static void AddParameterCommand(
            object target,
            int sequence,
            SBEasing easing,
            double start,
            double end,
            string param
        )
        {
            var cmd = new SBParameterCommand(easing, start, end, param);
            cmd.Sequence = sequence;
            if (target is SBElement elem)
                elem.ParameterCommands.Add(cmd);
            else if (target is SBLoop loop)
                loop.ParameterCommands.Add(cmd);
            else if (target is SBTrigger trigger)
                trigger.Commands.Add(cmd);
        }

        // =====================================================
        //  工具方法
        // =====================================================

        internal static List<string> SplitCsv(string line)
        {
            var result = new List<string>();
            bool inQuotes = false;
            int start = 0;

            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '"')
                    inQuotes = !inQuotes;
                else if (line[i] == ',' && !inQuotes)
                {
                    result.Add(line.Substring(start, i - start));
                    start = i + 1;
                }
            }
            result.Add(line.Substring(start));
            return result;
        }

        static float ParseFloat(ReadOnlySpan<char> s)
        {
            if (
                float.TryParse(
                    s.Trim(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out float v
                )
            )
                return v;
            return 0f;
        }

        static double ParseDouble(ReadOnlySpan<char> s)
        {
            if (
                double.TryParse(
                    s.Trim(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double v
                )
            )
                return v;
            return 0.0;
        }

        static int ParseInt(string s)
        {
            if (
                int.TryParse(
                    s.Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int v
                )
            )
                return v;
            return 0;
        }
    }
}
