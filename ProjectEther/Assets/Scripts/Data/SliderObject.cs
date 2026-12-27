using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Scripting;

namespace OsuVR
{
    // 定义滑条内部的事件类型
    [Preserve]
    public enum SliderEventType
    {
        Tick,
        Repeat,
        Tail,
    }

    // 滑条嵌套物件（代表滑条过程中的每一个判定点）
    [Preserve]
    public class SliderNestedObject
    {
        public double Time; // 判定时间
        public SliderEventType Type; // 类型
        public int SpanIndex; // 属于第几个跨度
        public bool IsHit; // 是否已击中（运行时状态）
        public bool IsTimeFixed; // 时间是否已锁定（防止重复计算）
    }

    /// <summary>
    /// 表示一个滑条击打对象
    /// </summary>
    [Preserve]
    public class SliderObject : HitObject
    {
        // 每个 Tick 都会借用一个可见对象，折返点还会展开独立的节点音效。
        internal const int MaxNestedObjects = 4096;

        #region 核心属性

        /// <summary>
        /// 滑条的曲线类型 (Bezier, Linear, Perfect, Catmull)
        /// </summary>
        public CurveType CurveType { get; set; }

        /// <summary>
        /// 定义曲线的原始控制点（相对于滑条起点 Position）
        /// </summary>
        public List<Vector2> ControlPoints { get; set; }

        /// <summary>
        /// 计算后的真实路径点（相对于滑条起点 Position）
        /// </summary>
        public List<Vector2> PathPoints { get; set; }

        /// <summary>
        /// 滑条总跨数（即 osu! 中的 repeat count，1=单次，2=往返）
        /// </summary>
        public int RepeatCount { get; set; }

        /// <summary>
        /// 为了代码可读性，提供 SpanCount 别名
        /// </summary>
        public int SpanCount => RepeatCount;

        /// <summary>
        /// 滑条预期的像素长度
        /// </summary>
        public double PixelLength { get; set; }

        /// <summary>
        /// 滑条持续时间（毫秒）
        /// </summary>
        public double Duration { get; set; }

        /// <summary>
        /// 滑条结束时间
        /// </summary>
        public new double EndTime
        {
            get => StartTime + Duration;
            set => Duration = value - StartTime;
        }

        // 存储所有 Tick (检查点) 的时间
        public List<SliderNestedObject> NestedHitObjects { get; private set; } =
            new List<SliderNestedObject>();

        /// <summary>
        /// 滑条节点的音效列表 [节点索引][音效列表]
        /// </summary>
        public List<List<HitSampleInfo>> NodeSamples { get; set; } =
            new List<List<HitSampleInfo>>();

        #endregion

        /// <summary>堆叠会移动起点，尾点必须使用最新位置并考虑折返。</summary>
        public override Vector2 EndPosition =>
            SpanCount % 2 == 0 || PathPoints == null || PathPoints.Count == 0
                ? Position
                : Position + PathPoints[^1];

        #region 构造函数

        /// <summary>
        /// 构造函数
        /// </summary>
        public SliderObject(
            double startTime,
            Vector2 position,
            CurveType curveType,
            List<Vector2> controlPoints,
            int repeatCount,
            double pixelLength,
            bool isNewCombo,
            int comboOffset
        )
            : base(startTime, position, HitObjectType.Slider, isNewCombo, comboOffset)
        {
            CurveType = curveType;
            ControlPoints = controlPoints ?? new List<Vector2>();
            RepeatCount = repeatCount;
            PixelLength = pixelLength;

            // 确保控制点列表中包含起点（0,0）
            if (ControlPoints.Count == 0 || ControlPoints[0] != Vector2.zero)
            {
                ControlPoints.Insert(0, Vector2.zero);
            }
        }

        #endregion

        /// <summary>
        /// 更新 Combo 信息 (例如堆叠处理)
        /// </summary>
        public new void UpdateComboInformation(HitObject previousObject)
        {
            // 保留滑条的空实现，避免解析时改用基类的连击更新逻辑。
        }

        /// <summary>
        /// [核心重写] 按照 osu! 逻辑生成所有嵌套判定物件 (Ticks, Repeats, Tail)
        /// </summary>
        public void CalculateNestedHitObjects(double tickRate, double beatLength)
        {
            NestedHitObjects.Clear();
            if (PathPoints == null)
                throw new System.ArgumentNullException(nameof(PathPoints));
            if (PathPoints.Count == 0)
                throw new System.InvalidOperationException("滑条路径不能为空。");
            if (RepeatCount < 1 || RepeatCount > MaxNestedObjects)
                throw new InvalidDataException(
                    $"滑条 {StartTime}ms 的跨度超出 1–{MaxNestedObjects}。"
                );

            // 1. 计算 Tick 间隔
            double tickInterval = beatLength / tickRate;
            // 2. 单次滑行的时间
            double spanDuration = Duration / RepeatCount;
            // 3. 最小 Tick 距离 (防止 Tick 离头尾太近)
            double minTickDistanceFromEnd = 0.01 * spanDuration;
            double tickEnd = spanDuration - minTickDistanceFromEnd;
            if (
                !double.IsFinite(tickInterval)
                || tickInterval <= 0
                || !double.IsFinite(spanDuration)
                || spanDuration <= 0
                || !double.IsFinite(EndTime)
                || EndTime <= StartTime
            )
                throw new InvalidDataException($"滑条 {StartTime}ms 的时长或 Tick 间隔无效。");

            // Tick 严格早于 tickEnd，每跨还需一个折返点或尾节点。先估算，防止转为整数时溢出。
            if (System.Math.Ceiling(tickEnd / tickInterval) * RepeatCount > MaxNestedObjects)
                throw new InvalidDataException(
                    $"滑条 {StartTime}ms 的节点数超过 {MaxNestedObjects}。"
                );

            for (int span = 0; span < RepeatCount; span++)
            {
                double spanStartTime = StartTime + (span * spanDuration);

                // --- A. 生成 Ticks ---
                // Ticks 是基于长度生成的，这里简化为基于时间
                double currentTickTime = tickInterval;

                while (currentTickTime < tickEnd)
                {
                    // 保留逐次累加的原时序，同时防止边界舍入多生成节点。
                    if (NestedHitObjects.Count >= MaxNestedObjects - (RepeatCount - span))
                        throw new InvalidDataException(
                            $"滑条 {StartTime}ms 的节点数超过 {MaxNestedObjects}。"
                        );
                    double absoluteTime = spanStartTime + currentTickTime;

                    NestedHitObjects.Add(
                        new SliderNestedObject
                        {
                            Time = absoluteTime,
                            Type = SliderEventType.Tick,
                            SpanIndex = span,
                            IsHit = false,
                        }
                    );

                    currentTickTime += tickInterval;
                }

                // --- B. 生成 Repeat (折返点) 或 Tail (终点) ---
                double spanEndTime =
                    span == RepeatCount - 1 ? EndTime : spanStartTime + spanDuration;

                NestedHitObjects.Add(
                    new SliderNestedObject
                    {
                        Time = spanEndTime,
                        Type =
                            span < RepeatCount - 1 ? SliderEventType.Repeat : SliderEventType.Tail,
                        SpanIndex = span,
                        IsHit = false,
                    }
                );
            }

            // 确保按时间排序 (理论上已经是排序的，但为了保险)
            NestedHitObjects.Sort((a, b) => a.Time.CompareTo(b.Time));
        }
    }
}
