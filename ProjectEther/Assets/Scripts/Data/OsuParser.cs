using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Scripting;

namespace OsuVR
{
    // 每次完整解析独享预算。多段和多条贝塞尔曲线均需计入实际细分量。
    internal sealed class SliderBudget
    {
        public int Points;
        public int Spans;
        public int Nodes;
        public const long MaxMapBezierAverages = 67_108_864;
        public long BezierAverages;
    }

    /// <summary>
    /// osu!谱面解析器（完整版，支持滑条和转盘）
    /// </summary>
    public static class OsuParser
    {
        // 单条路径的每个点会生成两层网格。整谱还要常驻相对坐标、控制点和判定节点。
        private const int MaxPathPoints = 16_384;
        private const int MaxMapPoints = 4_194_304;
        private const int MaxMapNodes = 262_144;

        // 正则表达式用于分割属性
        private static readonly char[] CommaSeparator = { ',' };
        private static readonly char[] PipeSeparator = { '|' };
        private static readonly char[] ColonSeparator = { ':' };
        private static readonly char[] PipeChar = { '|' };

        // 文化无关解析缩写 — 防止德语/法语等系统把 '.' 读成 ','
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // 内部结构：用于存储时间点和对应的数值（例如 BPM 或速度倍率）
        private struct VolumePoint
        {
            public double Time;
            public int Volume;
        }

        // 标记当前解析段落的枚举
        private enum Section
        {
            None,
            General,
            Metadata,
            Difficulty,
            Events,
            TimingPoints,
            Colours,
            HitObjects,
            Variables,
        }

        // 完整解析入口：读取文件并分发到各个解析方法
        public static Beatmap Parse(string path)
        {
            var beatmap = new Beatmap();
            var section = Section.None;
            var budget = new SliderBudget();
            bool hasExplicitApproachRate = false;

            if (!File.Exists(path))
            {
                Debug.LogError($"文件未找到: {path}");
                return beatmap;
            }

            foreach (var line in File.ReadLines(path))
            {
                string trim = line.Trim();
                if (string.IsNullOrWhiteSpace(trim) || trim.StartsWith("//"))
                    continue;

                // Storyboard 子命令：以空格或下划线开头的行，归属 [Events] 段
                if (section == Section.Events && (line.StartsWith(" ") || line.StartsWith("_")))
                {
                    beatmap.Events.StoryboardLines.Add(line);
                    continue;
                }

                // 解析文件版本号 (通常在第一行: osu file format v14)
                if (trim.StartsWith("osu file format v"))
                {
                    if (
                        int.TryParse(
                            trim.Substring(17).Trim(),
                            NumberStyles.Integer,
                            Inv,
                            out int ver
                        )
                    )
                        beatmap.FormatVersion = ver;
                    continue;
                }

                // 检测段落标记 (例如 [General])
                if (trim.StartsWith("["))
                {
                    string sectionName = trim.Trim('[', ']');
                    // 尝试解析枚举，如果失败则为 None
                    if (!Enum.TryParse(sectionName, true, out section))
                        section = Section.None;

                    // 特殊处理英式拼写 [Colours]
                    if (sectionName == "Colours")
                        section = Section.Colours;

                    continue;
                }

                // 根据当前段落调用对应的解析方法
                try
                {
                    switch (section)
                    {
                        case Section.General:
                            ParseGeneral(trim, beatmap.General);
                            break;
                        case Section.Metadata:
                            ParseMetadata(trim, beatmap.Metadata);
                            break;
                        case Section.Difficulty:
                            ParseDifficulty(trim, beatmap.Difficulty, ref hasExplicitApproachRate);
                            break;
                        case Section.Events:
                            ParseEvents(trim, beatmap);
                            break;
                        case Section.Variables:
                            ParseVariable(trim, beatmap.Events.Variables);
                            break;
                        case Section.TimingPoints:
                            ParseTimingPoints(trim, beatmap.ControlPoints);
                            break;
                        case Section.Colours:
                            ParseColors(trim, beatmap.ComboColors);
                            break;
                        case Section.HitObjects:
                            // 全谱解析时等所有时点与难度参数到齐，再展开一次节点。
                            ParseHitObjectLine(trim, beatmap, budget);
                            break;
                    }
                }
                catch (Exception e) when (e is not InvalidDataException)
                {
                    Debug.LogWarning($"解析行失败 [{section}]: {trim}\n错误: {e.Message}");
                }
            }

            // 与曲库解析一致，谱面未提供有效 AR 时使用 OD。
            if (!hasExplicitApproachRate)
                beatmap.Difficulty.ApproachRate = Mathf.Clamp(
                    beatmap.Difficulty.OverallDifficulty,
                    0f,
                    10f
                );

            // 即使时点或难度分节排在物件之后，尾节点与判定也使用同一份最终时长。
            foreach (var hitObject in beatmap.HitObjects)
            {
                if (beatmap.ComboColors.Count == 0)
                {
                    beatmap.ComboColors.Add(new Color(1f, 0.3f, 0.3f)); // 红
                    beatmap.ComboColors.Add(new Color(0.3f, 0.6f, 1f)); // 蓝
                    beatmap.ComboColors.Add(new Color(0.3f, 1f, 0.3f)); // 绿
                    beatmap.ComboColors.Add(new Color(1f, 0.8f, 0.2f)); // 黄
                }

                if (hitObject is SliderObject slider)
                {
                    SetSliderTiming(beatmap, slider);
                    budget.Nodes += slider.NestedHitObjects.Count;
                    if (budget.Nodes > MaxMapNodes)
                        throw new InvalidDataException(
                            $"滑条 {slider.StartTime}ms 处，全谱节点总数超过 {MaxMapNodes}。"
                        );
                }
            }
            ApplyControlPointSettings(beatmap);

            CalculateKiaiPeriods(beatmap);

            StackingProcessor.ApplyStacking(beatmap);

            ProcessCombos(beatmap);

            Debug.Log($"谱面解析完成: {beatmap.Metadata.Title} (Ver: {beatmap.Metadata.Version})");
            return beatmap;
        }

        /// <summary>
        /// 后处理：计算每个物件的 ComboIndex 并分配颜色
        /// </summary>
        private static void ProcessCombos(Beatmap beatmap)
        {
            // 1. 确保有颜色定义 (如果没有，使用默认 osu! 颜色)
            if (beatmap.ComboColors == null || beatmap.ComboColors.Count == 0)
            {
                beatmap.ComboColors = new List<Color>
                {
                    new Color(1f, 192 / 255f, 0f), // 黄
                    new Color(0f, 202 / 255f, 0f), // 绿
                    new Color(18 / 255f, 124 / 255f, 1f), // 蓝
                    new Color(242 / 255f, 24 / 255f, 57 / 255f), // 红
                };
            }

            int currentComboIndex = 0;
            // 强制让第一个 Note 成为新 Combo，这样索引从 1 开始 (符合 osu 逻辑)
            bool forceNewCombo = true;

            foreach (var obj in beatmap.HitObjects)
            {
                // 如果是 Spinner，通常不影响 Combo 颜色计数，但会重置 Combo 计数器
                if (obj is SpinnerObject)
                {
                    forceNewCombo = true; // Spinner 结束后下一个通常是新 Combo
                    continue;
                }

                // 检查是否是新连击
                if (obj.IsNewCombo || forceNewCombo)
                {
                    currentComboIndex++;

                    // 应用 Combo Offset (跳过颜色)
                    currentComboIndex += obj.ComboOffset;

                    forceNewCombo = false;
                }

                // 把计算出的索引赋值给对象
                obj.ComboIndex = currentComboIndex;

                // 根据索引分配颜色
                int colorIndex = (obj.ComboIndex - 1) % beatmap.ComboColors.Count;
                // 防止负数取模问题
                if (colorIndex < 0)
                    colorIndex += beatmap.ComboColors.Count;

                obj.Color = beatmap.ComboColors[colorIndex];
            }
        }

        /// <summary>
        /// 解析击打对象行（融合版：位运算入口 + 原版滑条逻辑）
        /// </summary>
        public static void ParseHitObject(string line, Beatmap beatmap) =>
            ParseHitObjectLine(line, beatmap, null);

        private static void ParseHitObjectLine(string line, Beatmap beatmap, SliderBudget budget)
        {
            try
            {
                // 空的 edgeSounds 和 edgeSets 同样占列，末列文件名可含逗号。
                string[] parts = line.Split(CommaSeparator, 11, StringSplitOptions.None);
                if (parts.Length < 4)
                    return;

                // 1. 基础属性
                float x = float.Parse(parts[0], Inv);
                float y = float.Parse(parts[1], Inv);
                Vector2 position = new Vector2(x, y);
                double time = double.Parse(parts[2], Inv);

                // 2. 使用位运算解析类型
                int rawType = int.Parse(parts[3], Inv);
                int hitSoundInt =
                    parts.Length > 4 && parts[4].Length > 0 ? int.Parse(parts[4], Inv) : 0;

                // 3. 连击逻辑
                int comboOffset = (rawType >> 4) & 7;
                bool isNewCombo = (rawType & 4) != 0;

                // 4. 分发 (调用你原来的逻辑)
                if ((rawType & 1) != 0) // Circle (圆圈)
                {
                    CreateHitCircle(
                        parts,
                        time,
                        position,
                        beatmap,
                        isNewCombo,
                        comboOffset,
                        hitSoundInt
                    );
                }
                else if ((rawType & 2) != 0) // Slider (滑条)
                {
                    CreateSlider(
                        parts,
                        time,
                        position,
                        beatmap,
                        isNewCombo,
                        comboOffset,
                        hitSoundInt,
                        budget
                    );
                }
                else if ((rawType & 8) != 0) // Spinner (转盘)
                {
                    CreateSpinner(parts, time, beatmap, isNewCombo, hitSoundInt);
                }
            }
            catch (Exception e) when (e is not InvalidDataException)
            {
                Debug.LogError($"解析 HitObject 失败: {line}\n{e.Message}");
            }
        }

        private static void SetSliderTiming(Beatmap beatmap, SliderObject slider)
        {
            double time = slider.StartTime;
            double beatLength = beatmap.GetTimingPointAt(time).MsPerBeat;
            double speed = beatmap.GetDifficultyPointAt(time).SpeedMultiplier;
            double multiplier = beatmap.Difficulty.SliderMultiplier;
            double pxPerBeat = multiplier * 100.0 * speed;
            if (
                !(beatLength > 0)
                || !(multiplier > 0)
                || !(speed > 0)
                || !double.IsFinite(pxPerBeat)
                || pxPerBeat <= 0
            )
                throw new InvalidDataException($"滑条 {time}ms 的拍长、倍率或速度无效。");

            slider.Duration = slider.PixelLength * slider.SpanCount / pxPerBeat * beatLength;
            slider.CalculateNestedHitObjects(beatmap.Difficulty.SliderTickRate, beatLength);
        }

        /// <summary>
        /// 创建滑条
        /// </summary>
        private static void CreateSlider(
            string[] parts,
            double time,
            Vector2 startPosition,
            Beatmap beatmap,
            bool isNewCombo,
            int comboOffset,
            int hitSoundInt,
            SliderBudget budget
        )
        {
            try
            {
                if (parts.Length < 8)
                    throw new InvalidDataException("缺少曲线、跨度或长度。");

                int repeatCount = int.Parse(parts[6], Inv);
                double pixelLength = double.Parse(parts[7], Inv);
                if (
                    !double.IsFinite(time)
                    || !float.IsFinite(startPosition.sqrMagnitude)
                    || !double.IsFinite(pixelLength)
                    || pixelLength <= 0
                )
                    throw new InvalidDataException("起点、时刻或长度无效。");
                if (repeatCount < 1 || repeatCount > SliderObject.MaxNestedObjects)
                    throw new InvalidDataException($"跨度超出 1–{SliderObject.MaxNestedObjects}。");

                // 在拆分各点、展开音效和分配细分缓冲区前先检查输入规模。
                string[] curveParts = parts[5]
                    .Split(
                        PipeSeparator,
                        SliderPathCalculator.MaxGeneratedPoints + 1,
                        StringSplitOptions.RemoveEmptyEntries
                    );
                if (
                    curveParts.Length < 2
                    || curveParts.Length > SliderPathCalculator.MaxGeneratedPoints
                )
                    throw new InvalidDataException(
                        $"控制点数超出 2–{SliderPathCalculator.MaxGeneratedPoints}。"
                    );
                if (budget != null)
                {
                    budget.Spans += repeatCount;
                    budget.Points += curveParts.Length;
                    if (budget.Spans > MaxMapNodes || budget.Points > MaxMapPoints)
                        throw new InvalidDataException(
                            $"全谱跨度超过 {MaxMapNodes} 或路径与控制点超过 {MaxMapPoints}。"
                        );
                }

                var controlPoints = new List<Vector2>(curveParts.Length) { Vector2.zero };
                for (int i = 1; i < curveParts.Length; i++)
                {
                    string[] coords = curveParts[i].Split(ColonSeparator);
                    if (coords.Length < 2)
                        throw new InvalidDataException($"第 {i} 个控制点缺少坐标。");
                    Vector2 relative =
                        new Vector2(float.Parse(coords[0], Inv), float.Parse(coords[1], Inv))
                        - startPosition;
                    if (!float.IsFinite(relative.sqrMagnitude))
                        throw new InvalidDataException($"第 {i} 个控制点无效。");
                    controlPoints.Add(relative);
                }

                bool actuallyNewCombo =
                    beatmap.HitObjects.Count == 0
                    || beatmap.HitObjects[^1] is SpinnerObject
                    || isNewCombo;
                var slider = new SliderObject(
                    time,
                    startPosition,
                    ParseCurveType(curveParts[0]),
                    controlPoints,
                    repeatCount,
                    pixelLength,
                    actuallyNewCombo,
                    comboOffset
                )
                {
                    HitSound = (HitSoundType)hitSoundInt,
                    // 未提供对象级附加音色时，由各边自己的基础音色决定。
                    AdditionSet = SampleSet.None,
                };

                if (beatmap.HitObjects.Count > 0)
                    slider.UpdateComboInformation(beatmap.HitObjects[^1]);

                CalculateSliderPath(slider, budget);
                if (budget != null)
                {
                    budget.Points += slider.PathPoints.Count;
                    if (budget.Points > MaxMapPoints)
                        throw new InvalidDataException($"全谱路径与控制点超过 {MaxMapPoints}。");
                }
                else
                {
                    // 独立解析一行的调用者要求立即获得完整的滑条。
                    SetSliderTiming(beatmap, slider);
                }

                if (parts.Length > 10)
                    ParseExtras(slider, parts[10]);
                // 单行解析也要把省略的音量交还给时点，与整谱的默认值一致。
                if (slider.SampleVolume <= 0.01f)
                    slider.SampleVolume = 100f;
                if (
                    (parts.Length > 8 && parts[8].Length > 0)
                    || (parts.Length > 9 && parts[9].Length > 0)
                )
                    ParseSliderNodeSamples(slider, parts);

                beatmap.HitObjects.Add(slider);
            }
            catch (Exception e)
                when (e is InvalidDataException or FormatException or OverflowException)
            {
                // 不能只跳过这条滑条，否则玩家会在没有提示的情况下游玩残缺谱面。
                throw new InvalidDataException($"滑条 {time}ms 无法载入：{e.Message}", e);
            }
        }

        /// <summary>
        /// 创建点击圆圈
        /// </summary>
        private static void CreateHitCircle(
            string[] parts,
            double time,
            Vector2 position,
            Beatmap beatmap,
            bool isNewCombo,
            int comboOffset,
            int hitSoundInt
        )
        {
            // 判断是否真正开始新连击的条件：
            // 1. 这是第一个对象
            // 2. 上一个对象是旋转圆圈
            // 3. 对象本身标记为新连击
            bool actuallyNewCombo =
                beatmap.HitObjects.Count == 0
                || (
                    beatmap.HitObjects.Count > 0
                    && beatmap.HitObjects[beatmap.HitObjects.Count - 1] is SpinnerObject
                )
                || isNewCombo;

            // 创建点击圆圈对象
            HitCircle circle = new HitCircle(time, position, actuallyNewCombo, comboOffset);
            circle.HitSound = (HitSoundType)hitSoundInt;

            // 如果有上一个对象，更新连击信息
            if (beatmap.HitObjects.Count > 0)
            {
                circle.UpdateComboInformation(beatmap.HitObjects[beatmap.HitObjects.Count - 1]);
            }

            // 将对象添加到谱面
            beatmap.HitObjects.Add(circle);

            // 2. 解析 SampleInfo (parts[5] 是 extras)
            if (parts.Length > 5 && !string.IsNullOrEmpty(parts[5]))
            {
                ParseExtras(circle, parts[5]);
            }
        }

        /// <summary>
        /// 创建转盘
        /// </summary>
        private static void CreateSpinner(
            string[] parts,
            double time,
            Beatmap beatmap,
            bool isNewCombo,
            int hitSoundInt
        )
        {
            try
            {
                // 转盘格式: x,y,time,type,hitSound,endTime
                if (parts.Length < 6)
                {
                    Debug.LogError($"转盘格式错误: 参数不足 ({parts.Length}/6)");
                    return;
                }

                // 解析结束时间
                double endTime = double.Parse(parts[5], Inv);

                // 判断是否真正开始新连击
                bool actuallyNewCombo =
                    beatmap.HitObjects.Count == 0
                    || (
                        beatmap.HitObjects.Count > 0
                        && beatmap.HitObjects[beatmap.HitObjects.Count - 1] is SpinnerObject
                    )
                    || isNewCombo;

                // 创建转盘对象
                SpinnerObject spinner = new SpinnerObject(time, endTime, actuallyNewCombo);

                spinner.HitSound = (HitSoundType)hitSoundInt;

                // 如果有上一个对象，更新连击信息
                if (beatmap.HitObjects.Count > 0)
                {
                    spinner.UpdateComboInformation(
                        beatmap.HitObjects[beatmap.HitObjects.Count - 1]
                    );
                }

                // 解析音效信息（如果有）

                if (parts.Length > 6)
                    ParseExtras(spinner, parts[6]);

                // 将转盘添加到谱面
                beatmap.HitObjects.Add(spinner);

                Debug.Log(
                    $"创建转盘: 开始时间={time}ms, 结束时间={endTime}ms, 持续时间={(endTime - time)}ms"
                );
            }
            catch (FormatException e)
            {
                Debug.LogError($"解析转盘时格式错误: {e.Message}");
            }
            catch (Exception e)
            {
                Debug.LogError($"创建转盘时发生错误: {e.Message}");
            }
        }

        private static void CalculateSliderPath(SliderObject slider, SliderBudget budget)
        {
            slider.PathPoints = SliderPathCalculator.CalculateRelativePath(
                slider,
                slider.PixelLength,
                budget
            );
            if (slider.PathPoints.Count < 2 || slider.PathPoints.Count > MaxPathPoints)
                throw new InvalidDataException($"裁剪后路径点数超出 2–{MaxPathPoints}。");
            foreach (var point in slider.PathPoints)
                if (!float.IsFinite(point.sqrMagnitude))
                    throw new InvalidDataException("滑条路径包含无效坐标。");
        }

        /// <summary>
        /// 解析 Extras 字符串 (SampleSet:AdditionSet:Index:Volume:Filename)
        /// </summary>
        private static void ParseExtras(HitObject obj, string extras)
        {
            if (string.IsNullOrEmpty(extras))
                return;
            string[] p = extras.Split(ColonSeparator);

            // 格式: sampleSet:addSet:index:volume:filename
            if (p.Length > 0 && int.TryParse(p[0], NumberStyles.Integer, Inv, out int ss))
                obj.SampleSet = (SampleSet)ss;
            if (p.Length > 1 && int.TryParse(p[1], NumberStyles.Integer, Inv, out int ads))
                obj.AdditionSet = (SampleSet)ads;
            if (p.Length > 2 && int.TryParse(p[2], NumberStyles.Integer, Inv, out int idx))
                obj.CustomIndex = idx;
            if (p.Length > 3 && float.TryParse(p[3], NumberStyles.Float, Inv, out float vol))
                obj.SampleVolume = vol;
            if (p.Length > 4)
                obj.AudioFilename = p[4].Trim().Trim('"').Replace('\\', '/');

            // 兜底逻辑
            if (obj.SampleSet == SampleSet.None)
                obj.SampleSet = SampleSet.Normal;
            if (obj.AdditionSet == SampleSet.None && obj is not SliderObject)
                obj.AdditionSet = SampleSet.Normal;
        }

        // 解析 [General]
        private static void ParseGeneral(string line, GeneralSection general)
        {
            var pair = line.Split(':');
            if (pair.Length < 2)
                return;
            var key = pair[0].Trim();
            var value = pair[1].Trim();

            switch (key)
            {
                case "AudioFilename":
                    general.AudioFilename = value;
                    break;
                case "AudioLeadIn":
                    int.TryParse(value, NumberStyles.Integer, Inv, out int leadIn);
                    general.AudioLeadIn = leadIn;
                    break;
                case "PreviewTime":
                    int.TryParse(value, NumberStyles.Integer, Inv, out int preview);
                    general.PreviewTime = preview;
                    break;
                case "Mode":
                    int.TryParse(value, NumberStyles.Integer, Inv, out int mode);
                    general.Mode = mode;
                    break;
                case "StackLeniency":
                    float.TryParse(value, NumberStyles.Float, Inv, out float stack);
                    general.StackLeniency = stack;
                    break;
                case "WidescreenStoryboard":
                    general.WidescreenStoryboard = value == "1";
                    break;
                case "SampleSet":
                    general.SampleSet = value;
                    break;
                case "Countdown":
                    int.TryParse(value, NumberStyles.Integer, Inv, out int cd);
                    general.Countdown = cd;
                    break;
            }
        }

        // 解析 [Variables] ($key=value)
        private static void ParseVariable(string line, Dictionary<string, string> variables)
        {
            if (string.IsNullOrEmpty(line) || !line.StartsWith("$"))
                return;
            int eqIndex = line.IndexOf('=');
            if (eqIndex < 0)
                return;
            string key = line.Substring(0, eqIndex).Trim();
            string value = line.Substring(eqIndex + 1).Trim();
            variables[key] = value;
        }

        // 解析 [Metadata]
        private static void ParseMetadata(string line, MetadataSection metadata)
        {
            var pair = line.Split(ColonSeparator, 2);
            if (pair.Length < 2)
                return;
            var key = pair[0].Trim();
            var value = pair[1].Trim();

            switch (key)
            {
                case "Title":
                    metadata.Title = value;
                    break;
                case "TitleUnicode":
                    metadata.TitleUnicode = value;
                    break;
                case "Artist":
                    metadata.Artist = value;
                    break;
                case "ArtistUnicode":
                    metadata.ArtistUnicode = value;
                    break;
                case "Creator":
                    metadata.Creator = value;
                    break;
                case "Version":
                    metadata.Version = value;
                    break;
                case "BeatmapID":
                    int.TryParse(value, NumberStyles.Integer, Inv, out int bid);
                    metadata.BeatmapID = bid;
                    break;
                case "Source":
                    metadata.Source = value;
                    break;
                case "Tags":
                    metadata.Tags = value;
                    break;
                case "BeatmapSetID":
                    int.TryParse(value, NumberStyles.Integer, Inv, out int sid);
                    metadata.BeatmapSetID = sid;
                    break;
            }
        }

        // 解析 [Difficulty]
        private static void ParseDifficulty(
            string line,
            DifficultySection difficulty,
            ref bool hasExplicitApproachRate
        )
        {
            var pair = line.Split(ColonSeparator, 2);
            if (pair.Length < 2)
                return;
            var key = pair[0].Trim();
            var value = pair[1].Trim();

            // 使用 Inv (CultureInfo.InvariantCulture) 确保小数解析正确
            switch (key)
            {
                case "HPDrainRate":
                    float.TryParse(value, NumberStyles.Float, Inv, out float hp);
                    difficulty.HPDrainRate = hp;
                    break;
                case "CircleSize":
                    float.TryParse(value, NumberStyles.Float, Inv, out float cs);
                    difficulty.CircleSize = cs;
                    break;
                case "OverallDifficulty":
                    if (float.TryParse(value, NumberStyles.Float, Inv, out float od))
                        difficulty.OverallDifficulty = od;
                    break;
                case "ApproachRate":
                    if (float.TryParse(value, NumberStyles.Float, Inv, out float ar))
                    {
                        difficulty.ApproachRate = Mathf.Clamp(ar, 0f, 10f);
                        hasExplicitApproachRate = true;
                    }
                    break;
                case "SliderMultiplier":
                    double.TryParse(value, NumberStyles.Float, Inv, out double sm);
                    difficulty.SliderMultiplier = sm;
                    break;
                case "SliderTickRate":
                    double.TryParse(value, NumberStyles.Float, Inv, out double str);
                    difficulty.SliderTickRate = str;
                    break;
            }
        }

        // 解析 [Events] (背景图、休息时间、视频、故事板)
        private static void ParseEvents(string line, Beatmap beatmap)
        {
            var parts = OsuVR.Storyboard.StoryboardParser.SplitCsv(line).ToArray();
            if (parts.Length < 3)
                return;

            string type = parts[0].Trim();

            // 背景图事件: 0,0,"filename",0,0  或  Background,0,"filename",0,0
            if (
                (type == "0" || type.Equals("Background", StringComparison.OrdinalIgnoreCase))
                && parts[1].Trim() == "0"
            )
            {
                string filename = parts[2].Trim('"');
                beatmap.Events.BackgroundFilename = filename;
            }
            // 视频事件: 1,startTime,"video.mp4"  或  Video,startTime,"video.mp4"
            // osu! 格式: startTime 在 parts[1], 表示视频在 map 时间到达该值时开始播放
            else if (type == "1" || type.Equals("Video", StringComparison.OrdinalIgnoreCase))
            {
                string filename = parts[2].Trim('"');
                int offset = int.TryParse(
                    parts[1].Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int off
                )
                    ? off
                    : 0;
                beatmap.Events.VideoFilename = filename;
                beatmap.Events.VideoOffset = offset;
            }
            // 休息时间: 2,Start,End 或 Break,Start,End
            else if (type == "2" || type.Equals("Break", StringComparison.OrdinalIgnoreCase))
            {
                if (
                    double.TryParse(
                        parts[1],
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double start
                    )
                    && double.TryParse(
                        parts[2],
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double end
                    )
                )
                {
                    beatmap.Events.Breaks.Add(new BreakPeriod(start, end));
                }
            }
            // 故事板主对象: Sprite, Animation, Sample (osu! v14+ 使用字符串名称)
            else if (
                type == "4"
                || type == "5"
                || type == "6"
                || type.Equals("Sprite", StringComparison.OrdinalIgnoreCase)
                || type.Equals("Animation", StringComparison.OrdinalIgnoreCase)
                || type.Equals("Sample", StringComparison.OrdinalIgnoreCase)
            )
            {
                beatmap.Events.StoryboardLines.Add(line);
            }
        }

        // 解析 [TimingPoints] (BPM 和 速度变化)
        private static void ParseTimingPoints(string line, ControlPoints controlPoints)
        {
            var parts = line.Split(',');
            if (parts.Length < 2)
                return;

            double time = double.Parse(parts[0], CultureInfo.InvariantCulture);
            double beatLength = double.Parse(parts[1], CultureInfo.InvariantCulture);
            int volume = 100;
            if (parts.Length > 5)
                int.TryParse(parts[5], NumberStyles.Integer, Inv, out volume);

            bool uninherited = parts.Length <= 6 || parts[6].Trim() == "1";

            int effects = 0;
            if (parts.Length > 7)
                int.TryParse(parts[7], NumberStyles.Integer, Inv, out effects);
            bool isKiai = (effects & 1) != 0;

            if (uninherited)
            {
                int timeSignature = parts.Length > 2 ? int.Parse(parts[2], Inv) : 4;
                var tp = new TimingPoint(time, beatLength, timeSignature);
                tp.Volume = volume;
                tp.IsKiai = isKiai;
                controlPoints.Timing.Add(tp);
            }
            else
            {
                double speedMultiplier = beatLength < 0 ? 100.0 / -beatLength : 1.0;
                var dp = new DifficultyPoint(time, speedMultiplier);
                dp.Volume = volume;
                dp.IsKiai = isKiai;
                controlPoints.Difficulty.Add(dp);
            }
        }

        // 新增：应用控制点设置 (音量继承)
        private static void ApplyControlPointSettings(Beatmap beatmap)
        {
            // 1. 将所有控制点（红线和绿线）合并按时间排序，因为它们都可能改变音量
            var allPoints = new List<VolumePoint>();

            // 假设你的 TimingPoint 和 DifficultyPoint 类现在都有 Volume 属性
            foreach (var tp in beatmap.ControlPoints.Timing)
                allPoints.Add(new VolumePoint { Time = tp.Time, Volume = tp.Volume });

            foreach (var dp in beatmap.ControlPoints.Difficulty)
                allPoints.Add(new VolumePoint { Time = dp.Time, Volume = dp.Volume });

            // 按时间排序
            var sortedPoints = allPoints.OrderBy(p => p.Time).ToList();

            // 2. 遍历所有 HitObject
            foreach (var obj in beatmap.HitObjects)
            {
                // 查找当前对象时间点生效的最后一个控制点
                // 默认音量 100
                int currentVolume = 100;

                // 找到时间 <= obj.StartTime 的最后一个点
                int foundIndex = sortedPoints.FindLastIndex(p => p.Time <= obj.StartTime);
                if (foundIndex != -1)
                {
                    currentVolume = sortedPoints[foundIndex].Volume;
                }

                // 存储 TimingPoint 音量，供 AudioManager 计算最终音量
                obj.TimingPointVolume = currentVolume;

                // 3. 如果对象自身音量为 0 (未设置)，设为 100 表示 100% 倍率
                // 最终音量 = TimingPointVolume × (SampleVolume / 100)
                if (obj.SampleVolume <= 0.01f) // 考虑到 float 精度，判断接近0
                {
                    obj.SampleVolume = 100f;
                }

                // 节点音量为零表示继承。播放端会在此时使用时点音量与物件音量的乘积。
            }
        }

        private static void CalculateKiaiPeriods(Beatmap beatmap)
        {
            var allPoints = new List<(double Time, bool IsKiai)>();

            foreach (var tp in beatmap.ControlPoints.Timing)
                allPoints.Add((tp.Time, tp.IsKiai));

            foreach (var dp in beatmap.ControlPoints.Difficulty)
                allPoints.Add((dp.Time, dp.IsKiai));

            allPoints = allPoints.OrderBy(p => p.Time).ToList();

            double? kiaiStartTime = null;

            for (int i = 0; i < allPoints.Count; i++)
            {
                var current = allPoints[i];

                if (current.IsKiai && !kiaiStartTime.HasValue)
                {
                    kiaiStartTime = current.Time;
                }
                else if (!current.IsKiai && kiaiStartTime.HasValue)
                {
                    beatmap.ControlPoints.KiaiPeriods.Add(
                        new KiaiPeriod(kiaiStartTime.Value, current.Time)
                    );
                    kiaiStartTime = null;
                }
            }

            if (kiaiStartTime.HasValue)
            {
                double lastHitObjectTime =
                    beatmap.HitObjects.Count > 0
                        ? beatmap.HitObjects.Max(h =>
                            h is SliderObject slider ? slider.EndTime : h.EndTime
                        )
                        : double.MaxValue;
                beatmap.ControlPoints.KiaiPeriods.Add(
                    new KiaiPeriod(kiaiStartTime.Value, lastHitObjectTime)
                );
            }

            Debug.Log(
                $"[OsuParser] 检测到 {beatmap.ControlPoints.KiaiPeriods.Count} 个 Kiai 时间段"
            );
        }

        // 解析 [Colours] (Combo 颜色)
        private static void ParseColors(string line, List<Color> colors)
        {
            var pair = line.Split(':');
            if (pair.Length < 2)
                return;

            var key = pair[0].Trim();
            if (key.StartsWith("Combo"))
            {
                var rgb = pair[1].Trim().Split(',');
                if (rgb.Length >= 3)
                {
                    float r = int.Parse(rgb[0].Trim(), Inv) / 255f;
                    float g = int.Parse(rgb[1].Trim(), Inv) / 255f;
                    float b = int.Parse(rgb[2].Trim(), Inv) / 255f;
                    colors.Add(new Color(r, g, b));
                }
            }
        }

        /// <summary>
        /// 解析曲线类型
        /// </summary>
        private static CurveType ParseCurveType(string curveTypeStr)
        {
            if (string.IsNullOrEmpty(curveTypeStr))
                return CurveType.Bezier;

            char curveChar = curveTypeStr[0];

            switch (curveChar)
            {
                case 'L':
                    return CurveType.Linear;
                case 'P':
                    return CurveType.Perfect;
                case 'B':
                    return CurveType.Bezier;
                case 'C':
                    return CurveType.Catmull;
                default:
                    Debug.LogWarning($"未知的曲线类型: {curveChar}，使用贝塞尔曲线");
                    return CurveType.Bezier;
            }
        }

        /// <summary>
        /// 解析滑条节点音效
        /// osu! 格式：
        /// - 第8个参数: 节点音效类型（用|分隔）如 "2|0|2"
        /// - 第9个参数: 节点音效库（用|分隔）如 "0:0:0:0:|2:0:0:0:|0:0:0:0:"
        /// </summary>
        private static void ParseSliderNodeSamples(SliderObject slider, string[] parts)
        {
            // 空项保留原索引。节点提供的有效值优先，其余继承滑条末列。
            var types = parts[8].Split(PipeChar);
            var sets = parts.Length > 9 ? parts[9].Split(PipeChar) : Array.Empty<string>();
            for (int i = 0; i <= slider.SpanCount; i++)
            {
                int soundType =
                    i < types.Length
                    && int.TryParse(types[i], NumberStyles.Integer, Inv, out int sound)
                        ? sound
                        : (int)slider.HitSound;
                var values =
                    i < sets.Length ? sets[i].Split(ColonSeparator, 5) : Array.Empty<string>();
                int Read(int index) =>
                    index < values.Length
                    && int.TryParse(values[index], NumberStyles.Integer, Inv, out int number)
                        ? number
                        : 0;

                var normal = ParseSampleBank(Read(0));
                if (normal == SampleBank.None)
                    normal = ParseSampleBank((int)slider.SampleSet);
                var addition = ParseSampleBank(Read(1));
                if (addition == SampleBank.None)
                    addition =
                        slider.AdditionSet == SampleSet.None
                            ? normal
                            : ParseSampleBank((int)slider.AdditionSet);
                int customIndex = Read(2);
                string filename =
                    values.Length > 4 ? values[4].Trim().Trim('"').Replace('\\', '/') : null;
                var bank = new SampleBankInfo
                {
                    Normal = normal,
                    Add = addition,
                    CustomSampleBank = customIndex > 0 ? customIndex : slider.CustomIndex,
                    Volume = Read(3),
                    Filename = string.IsNullOrEmpty(filename) ? slider.AudioFilename : filename,
                };
                slider.NodeSamples.Add(ConvertSoundType(soundType, bank));
            }
        }

        /// <summary>
        /// 将音效类型转换为音效信息列表
        /// </summary>
        private static List<HitSampleInfo> ConvertSoundType(int soundType, SampleBankInfo bankInfo)
        {
            List<HitSampleInfo> samples = new List<HitSampleInfo>();

            if (!string.IsNullOrEmpty(bankInfo.Filename))
            {
                // 使用自定义音效文件
                samples.Add(
                    new FileHitSampleInfo
                    {
                        Filename = bankInfo.Filename,
                        CustomSampleBank = bankInfo.CustomSampleBank,
                        Volume = bankInfo.Volume,
                        Bank = bankInfo.Normal,
                    }
                );
            }
            else
            {
                // 使用默认音效库
                bool isLayered =
                    (soundType != (int)HitSoundType.None)
                    && ((soundType & (int)HitSoundType.Normal) == 0);

                samples.Add(
                    new BankHitSampleInfo(
                        BankHitSampleInfo.HIT_NORMAL,
                        bankInfo.Normal,
                        bankInfo.CustomSampleBank,
                        bankInfo.Volume,
                        isLayered
                    )
                );
            }

            // 文件替代基础音，附加的 Finish、Whistle、Clap 独立保留。
            if ((soundType & (int)HitSoundType.Finish) != 0)
            {
                samples.Add(
                    new BankHitSampleInfo(
                        BankHitSampleInfo.HIT_FINISH,
                        bankInfo.Add,
                        bankInfo.CustomSampleBank,
                        bankInfo.Volume
                    )
                );
            }

            if ((soundType & (int)HitSoundType.Whistle) != 0)
            {
                samples.Add(
                    new BankHitSampleInfo(
                        BankHitSampleInfo.HIT_WHISTLE,
                        bankInfo.Add,
                        bankInfo.CustomSampleBank,
                        bankInfo.Volume
                    )
                );
            }

            if ((soundType & (int)HitSoundType.Clap) != 0)
            {
                samples.Add(
                    new BankHitSampleInfo(
                        BankHitSampleInfo.HIT_CLAP,
                        bankInfo.Add,
                        bankInfo.CustomSampleBank,
                        bankInfo.Volume
                    )
                );
            }

            return samples;
        }

        /// <summary>
        /// 解析音效库枚举
        /// </summary>
        private static SampleBank ParseSampleBank(int sampleBank)
        {
            switch (sampleBank)
            {
                case 0:
                    return SampleBank.None;
                case 1:
                    return SampleBank.Normal;
                case 2:
                    return SampleBank.Soft;
                case 3:
                    return SampleBank.Drum;
                default:
                    return SampleBank.None;
            }
        }
    }

    /// <summary>
    /// 音效库信息（用于解析）
    /// </summary>
    [Preserve]
    public class SampleBankInfo
    {
        public string Filename = "";
        public SampleBank Normal = SampleBank.None;
        public SampleBank Add = SampleBank.None;
        public int Volume = 0;
        public int CustomSampleBank = 0;
    }

    /// <summary>
    /// 文件音效信息
    /// </summary>
    [Preserve]
    public class FileHitSampleInfo : HitSampleInfo
    {
        public string Filename { get; set; }
        public int CustomSampleBank { get; set; }
        public new int Volume { get; set; }
    }
}
