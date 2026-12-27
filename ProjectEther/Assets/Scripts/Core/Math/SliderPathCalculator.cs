using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OsuVR
{
    /// <summary>
    /// 滑条路径计算器：将各种曲线类型转换为点集
    /// 参考 osu-droid 的 PathApproximation.kt
    /// </summary>
    public static class SliderPathCalculator
    {
        // 常量定义
        public const int CATMULL_DETAIL = 50;
        public const float BEZIER_TOLERANCE = 0.25f;
        public const float CIRCULAR_ARC_TOLERANCE = 0.1f;
        private const float EPSILON = 0.0001f; // 用于浮点数比较的精度

        // 限制单条曲线的临时展开量。超出时交由加载入口报告，不能截断后继续判定。
        internal const int MaxGeneratedPoints = 131_072;
        private const long MaxBezierAverages = 2_097_152;

        private static void CheckPointCount(long count)
        {
            if (count > MaxGeneratedPoints)
                throw new InvalidDataException($"滑条展开点数超过 {MaxGeneratedPoints}。");
        }

        /// <summary>
        /// 创建贝塞尔曲线的分段线性逼近
        /// 通过自适应重复细分控制点，直到它们的逼近误差低于给定阈值
        /// </summary>
        /// <param name="controlPoints">曲线的控制点</param>
        /// <returns>表示结果分段线性逼近的点</returns>
        public static List<Vector2> ApproximatedBezier(List<Vector2> controlPoints) =>
            BuildBezier(controlPoints, null);

        private static List<Vector2> BuildBezier(List<Vector2> controlPoints, SliderBudget budget)
        {
            CheckPointCount(controlPoints.Count);
            var output = new List<Vector2>(controlPoints.Count);
            if (controlPoints.Count == 0)
                return output;

            // 旧格式用连续重合的控制点标记转角。末点不能另起一段。
            int first = 0;
            long remaining = MaxBezierAverages;
            for (int i = 1; i < controlPoints.Count - 1; i++)
            {
                if (!controlPoints[i].Equals(controlPoints[i - 1]))
                    continue;
                AppendBezier(controlPoints, first, i - first, output, ref remaining, budget);
                first = i;
            }
            AppendBezier(
                controlPoints,
                first,
                controlPoints.Count - first,
                output,
                ref remaining,
                budget
            );
            CheckPointCount(output.Count + 1);
            output.Add(controlPoints[^1]);
            return output;
        }

        // 每段只写起点和中间点，共用的端点由下一段写入一次。
        private static void AppendBezier(
            List<Vector2> controlPoints,
            int first,
            int length,
            List<Vector2> output,
            ref long remaining,
            SliderBudget budget
        )
        {
            if (length < 2)
                return;
            if (length == 2)
            {
                CheckPointCount(output.Count + 1);
                output.Add(controlPoints[first]);
                return;
            }
            int count = length - 1;

            // 每次弹栈都要做一次完整细分，平坦分支内的近似也不例外。
            long cost = (long)length * count / 2;
            if (cost > remaining)
                throw new InvalidDataException(
                    $"贝塞尔单段有 {length} 个控制点，超出剩余细分预算（每条最多 {MaxBezierAverages} 次向量平均）。"
                );

            // "toFlatten" 包含所有尚未足够近似的曲线
            // 我们使用栈来模拟递归，而没有栈溢出的风险
            Stack<Vector2[]> toFlatten = new Stack<Vector2[]>();
            Stack<Vector2[]> freeBuffers = new Stack<Vector2[]>();

            var segment = new Vector2[length];
            controlPoints.CopyTo(first, segment, 0, length);
            toFlatten.Push(segment);
            Vector2[] subdivisionBuffer1 = new Vector2[count + 1];
            Vector2[] subdivisionBuffer2 = new Vector2[count * 2 + 1];

            while (toFlatten.Count > 0)
            {
                remaining -= cost;
                if (remaining < 0)
                    throw new InvalidDataException(
                        $"贝塞尔细分超过 {MaxBezierAverages} 次向量平均。"
                    );
                if (budget != null)
                {
                    budget.BezierAverages += cost;
                    if (budget.BezierAverages > SliderBudget.MaxMapBezierAverages)
                        throw new InvalidDataException(
                            $"全谱贝塞尔细分超过 {SliderBudget.MaxMapBezierAverages} 次向量平均。"
                        );
                }
                Vector2[] parent = toFlatten.Pop();

                if (BezierIsFlatEnough(parent))
                {
                    CheckPointCount(output.Count + count);
                    // 如果当前操作的控制点足够"平坦"，我们使用
                    // De Casteljau 算法的扩展来获得由我们的控制点表示的贝塞尔曲线的分段线性逼近
                    BezierApproximate(
                        parent,
                        output,
                        subdivisionBuffer1,
                        subdivisionBuffer2,
                        count + 1
                    );
                    freeBuffers.Push(parent);
                    continue;
                }

                // 如果我们还没有足够"平坦"（换句话说，详细）的逼近，我们继续细分当前操作的曲线
                Vector2[] rightChild =
                    freeBuffers.Count > 0 ? freeBuffers.Pop() : new Vector2[count + 1];
                BezierSubdivide(
                    parent,
                    subdivisionBuffer2,
                    rightChild,
                    subdivisionBuffer1,
                    count + 1
                );

                // 我们为其中一个子节点重用父节点的缓冲区，这样每次迭代可以节省一次分配
                for (int i = 0; i <= count; i++)
                {
                    parent[i] = subdivisionBuffer2[i];
                }

                toFlatten.Push(rightChild);
                toFlatten.Push(parent);
            }
        }

        /// <summary>
        /// 创建 Catmull-Rom 样条的分段线性逼近
        /// </summary>
        /// <param name="controlPoints">控制点</param>
        /// <returns>表示结果分段线性逼近的点</returns>
        public static List<Vector2> ApproximatedCatmull(List<Vector2> controlPoints)
        {
            CheckPointCount((long)(controlPoints.Count - 1) * CATMULL_DETAIL * 2);
            List<Vector2> result = new List<Vector2>();

            for (int i = 0; i < controlPoints.Count - 1; i++)
            {
                Vector2 v1 = i > 0 ? controlPoints[i - 1] : controlPoints[i];
                Vector2 v2 = controlPoints[i];
                Vector2 v3 = i < controlPoints.Count - 1 ? controlPoints[i + 1] : v2 + v2 - v1;
                Vector2 v4 = i < controlPoints.Count - 2 ? controlPoints[i + 2] : v3 + v3 - v2;

                for (int c = 0; c < CATMULL_DETAIL; c++)
                {
                    result.Add(CatmullFindPoint(v1, v2, v3, v4, c / (float)CATMULL_DETAIL));
                    result.Add(CatmullFindPoint(v1, v2, v3, v4, (c + 1) / (float)CATMULL_DETAIL));
                }
            }

            return result;
        }

        /// <summary>
        /// 创建圆形弧曲线的分段线性逼近
        /// </summary>
        /// <param name="controlPoints">控制点（应为3个点）</param>
        /// <returns>表示结果分段线性逼近的点</returns>
        public static List<Vector2> ApproximatedCircularArc(List<Vector2> controlPoints) =>
            BuildCircularArc(controlPoints, null);

        private static List<Vector2> BuildCircularArc(
            List<Vector2> controlPoints,
            SliderBudget budget
        )
        {
            if (controlPoints.Count != 3)
            {
                // 如果不是3个点，退回到贝塞尔曲线逼近
                return BuildBezier(controlPoints, budget);
            }

            Vector2 a = controlPoints[0];
            Vector2 b = controlPoints[1];
            Vector2 c = controlPoints[2];

            // 如果我们有一个退化的三角形，其中边长几乎为零，则放弃并回退到更数值稳定的方法
            float cross = (b.y - a.y) * (c.x - a.x) - (b.x - a.x) * (c.y - a.y);
            if (Mathf.Abs(cross) < EPSILON)
            {
                return BuildBezier(controlPoints, budget);
            }

            // 参见：https://en.wikipedia.org/wiki/Circumscribed_circle#Cartesian_coordinates_2
            float d = 2 * (a.x * (b.y - c.y) + b.x * (c.y - a.y) + c.x * (a.y - b.y));

            float aSq = a.x * a.x + a.y * a.y;
            float bSq = b.x * b.x + b.y * b.y;
            float cSq = c.x * c.x + c.y * c.y;

            Vector2 center = new Vector2(
                (aSq * (b.y - c.y) + bSq * (c.y - a.y) + cSq * (a.y - b.y)) / d,
                (aSq * (c.x - b.x) + bSq * (a.x - c.x) + cSq * (b.x - a.x)) / d
            );

            Vector2 dA = a - center;
            Vector2 dC = c - center;

            float radius = dA.magnitude;
            double thetaStart = Math.Atan2(dA.y, dA.x);
            double thetaEnd = Math.Atan2(dC.y, dC.x);

            while (thetaEnd < thetaStart)
            {
                thetaEnd += 2 * Math.PI;
            }

            double direction = 1.0;
            double thetaRange = thetaEnd - thetaStart;

            // 根据 B 在 AC 的哪一侧来决定绘制圆的方向
            Vector2 orthoAtoC = c - a;
            orthoAtoC = new Vector2(orthoAtoC.y, -orthoAtoC.x);

            if (Vector2.Dot(orthoAtoC, b - a) < 0)
            {
                direction = -direction;
                thetaRange = 2 * Math.PI - thetaRange;
            }

            // 我们通过要求离散曲率小于提供的容差来选择逼近的点数
            // 满足容差所需的确切角度是：2 * acos(1 - TOLERANCE / radius)
            // 特殊情况是针对半径小于容差的极短滑条。这是一个病态情况而非现实情况
            int amountPoints;
            if (2 * radius <= CIRCULAR_ARC_TOLERANCE)
            {
                amountPoints = 2;
            }
            else
            {
                double required = Math.Ceiling(
                    thetaRange / (2 * Math.Acos(1 - CIRCULAR_ARC_TOLERANCE / radius))
                );
                if (!double.IsFinite(required) || required > MaxGeneratedPoints)
                    throw new InvalidDataException(
                        $"圆弧采样点数无效或超过 {MaxGeneratedPoints}。"
                    );
                amountPoints = Mathf.Max(2, (int)required);
            }

            List<Vector2> output = new List<Vector2>();

            for (int i = 0; i < amountPoints; i++)
            {
                double fraction = (double)i / (amountPoints - 1);
                double theta = thetaStart + direction * fraction * thetaRange;
                Vector2 o = new Vector2((float)Math.Cos(theta), (float)Math.Sin(theta)) * radius;

                output.Add(center + o);
            }

            return output;
        }

        /// <summary>
        /// 创建线性曲线的分段线性逼近（基本上就是返回输入）
        /// </summary>
        /// <param name="controlPoints">控制点</param>
        public static List<Vector2> ApproximatedLinear(List<Vector2> controlPoints)
        {
            CheckPointCount(controlPoints.Count);
            // 线性曲线：直接返回输入点
            return new List<Vector2>(controlPoints);
        }

        /// <summary>
        /// 计算给定曲线类型和参数的点集
        /// </summary>
        /// <param name="curveType">曲线类型</param>
        /// <param name="controlPoints">控制点</param>
        /// <returns>逼近的点集</returns>
        public static List<Vector2> CalculatePoints(
            CurveType curveType,
            List<Vector2> controlPoints
        ) => BuildPoints(curveType, controlPoints, null);

        private static List<Vector2> BuildPoints(
            CurveType curveType,
            List<Vector2> controlPoints,
            SliderBudget budget
        )
        {
            switch (curveType)
            {
                case CurveType.Linear:
                    return ApproximatedLinear(controlPoints);

                case CurveType.Bezier:
                    return BuildBezier(controlPoints, budget);

                case CurveType.Catmull:
                    return ApproximatedCatmull(controlPoints);

                case CurveType.Perfect:
                    return BuildCircularArc(controlPoints, budget);

                default:
                    Debug.LogWarning($"未知的曲线类型: {curveType}，使用线性逼近");
                    return ApproximatedLinear(controlPoints);
            }
        }

        /// <summary>所有分段拼好后再处理整条滑条的声明长度，保留中间的精确转角。</summary>
        internal static List<Vector2> CalculateRelativePath(
            SliderObject slider,
            double length,
            SliderBudget budget = null
        )
        {
            var points = BuildPoints(slider.CurveType, slider.ControlPoints, budget);
            if (points.Count < 2 || !(length > 0) || !double.IsFinite(length))
                return points;

            double remaining = length;
            for (int i = 1; i < points.Count; i++)
            {
                Vector2 delta = points[i] - points[i - 1];
                float distance = delta.magnitude;
                if (distance >= remaining)
                {
                    points[i] = points[i - 1] + delta * (float)(remaining / distance);
                    points.RemoveRange(i + 1, points.Count - i - 1);
                    return points;
                }
                remaining -= distance;
            }

            // 贝塞尔曲线短于声明长度时沿最后一段延伸，重合尾点没有可延伸的方向。
            if (slider.CurveType == CurveType.Bezier)
            {
                Vector2 direction = (points[^1] - points[^2]).normalized;
                points[^1] += direction * (float)remaining;
            }
            return points;
        }

        /// <summary>
        /// 检查贝塞尔曲线是否足够平坦以进行逼近
        /// 确保二阶导数（使用有限元近似）在可容忍的范围内
        /// </summary>
        /// <param name="controlPoints">控制点</param>
        /// <returns>是否足够平坦</returns>
        private static bool BezierIsFlatEnough(Vector2[] controlPoints)
        {
            for (int i = 1; i < controlPoints.Length - 1; i++)
            {
                Vector2 prev = controlPoints[i - 1];
                Vector2 current = controlPoints[i];
                Vector2 next = controlPoints[i + 1];
                Vector2 finalVec = prev - current * 2 + next;

                // 检查向量的平方长度是否大于容差平方的4倍
                if (finalVec.sqrMagnitude > BEZIER_TOLERANCE * BEZIER_TOLERANCE * 4)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 逼近贝塞尔曲线
        /// 使用德卡斯特里奥算法获得最优的分段线性逼近
        /// </summary>
        /// <param name="controlPoints">描述要逼近的贝塞尔曲线的控制点</param>
        /// <param name="output">表示结果分段线性逼近的点</param>
        /// <param name="subdivisionBuffer1">包含当前细分状态的第一缓冲区</param>
        /// <param name="subdivisionBuffer2">包含当前细分状态的第二缓冲区</param>
        /// <param name="count">原始数组中的控制点数量</param>
        private static void BezierApproximate(
            Vector2[] controlPoints,
            List<Vector2> output,
            Vector2[] subdivisionBuffer1,
            Vector2[] subdivisionBuffer2,
            int count
        )
        {
            BezierSubdivide(
                controlPoints,
                subdivisionBuffer2,
                subdivisionBuffer1,
                subdivisionBuffer1,
                count
            );

            for (int i = 0; i < count - 1; i++)
            {
                subdivisionBuffer2[count + i] = subdivisionBuffer1[i + 1];
            }

            output.Add(controlPoints[0]);

            for (int i = 1; i < count - 1; i++)
            {
                int index = 2 * i;
                Vector2 p =
                    (
                        subdivisionBuffer2[index - 1]
                        + subdivisionBuffer2[index] * 2
                        + subdivisionBuffer2[index + 1]
                    ) * 0.25f;
                output.Add(p);
            }
        }

        /// <summary>
        /// 将表示贝塞尔曲线的 n 个控制点细分为 2 组 n 个控制点，每组描述相当于原始曲线一半的贝塞尔曲线
        /// </summary>
        /// <param name="controlPoints">滑条的锚点</param>
        /// <param name="l">用于逼近的滑条部分</param>
        /// <param name="r">用于逼近的滑条部分</param>
        /// <param name="subdivisionBuffer">用于逼近的滑条部分</param>
        /// <param name="count">滑条中的锚点数量</param>
        private static void BezierSubdivide(
            Vector2[] controlPoints,
            Vector2[] l,
            Vector2[] r,
            Vector2[] subdivisionBuffer,
            int count
        )
        {
            // 将控制点复制到细分缓冲区
            for (int i = 0; i < count; i++)
            {
                subdivisionBuffer[i] = controlPoints[i];
            }

            // 进行细分
            for (int i = 0; i < count; i++)
            {
                l[i] = subdivisionBuffer[0];
                r[count - i - 1] = subdivisionBuffer[count - i - 1];

                for (int j = 0; j < count - i - 1; j++)
                {
                    subdivisionBuffer[j] = (subdivisionBuffer[j] + subdivisionBuffer[j + 1]) * 0.5f;
                }
            }
        }

        /// <summary>
        /// 在样条的参数位置找到一个点
        /// </summary>
        /// <param name="vec1">第一个点</param>
        /// <param name="vec2">第二个点</param>
        /// <param name="vec3">第三个点</param>
        /// <param name="vec4">第四个点</param>
        /// <param name="t">在样条上找到点的参数，范围 [0, 1]</param>
        private static Vector2 CatmullFindPoint(
            Vector2 vec1,
            Vector2 vec2,
            Vector2 vec3,
            Vector2 vec4,
            float t
        )
        {
            float t2 = t * t;
            float t3 = t2 * t;

            float x =
                0.5f
                * (
                    2 * vec2.x
                    + (-vec1.x + vec3.x) * t
                    + (2 * vec1.x - 5 * vec2.x + 4 * vec3.x - vec4.x) * t2
                    + (-vec1.x + 3 * vec2.x - 3 * vec3.x + vec4.x) * t3
                );

            float y =
                0.5f
                * (
                    2 * vec2.y
                    + (-vec1.y + vec3.y) * t
                    + (2 * vec1.y - 5 * vec2.y + 4 * vec3.y - vec4.y) * t2
                    + (-vec1.y + 3 * vec2.y - 3 * vec3.y + vec4.y) * t3
                );

            return new Vector2(x, y);
        }

        /// <summary>
        /// 计算路径的总长度
        /// </summary>
        /// <param name="points">路径点集</param>
        /// <returns>总长度</returns>
        public static float CalculatePathLength(List<Vector2> points)
        {
            if (points == null || points.Count < 2)
                return 0f;

            float length = 0f;
            for (int i = 0; i < points.Count - 1; i++)
            {
                length += Vector2.Distance(points[i], points[i + 1]);
            }
            return length;
        }

        /// <summary>
        /// 在路径上找到指定进度处的位置
        /// </summary>
        /// <param name="points">路径点集</param>
        /// <param name="progress">进度 (0-1)</param>
        /// <returns>位置</returns>
        public static Vector2 FindPointOnPath(List<Vector2> points, float progress)
        {
            if (points == null || points.Count == 0)
                return Vector2.zero;

            if (points.Count == 1 || progress <= 0)
                return points[0];

            if (progress >= 1)
                return points[points.Count - 1];

            // 计算总长度
            float totalLength = CalculatePathLength(points);
            if (!float.IsFinite(totalLength) || totalLength <= 0)
                return points[0];
            float targetLength = totalLength * progress;

            // 找到目标点所在的线段
            float accumulatedLength = 0f;
            for (int i = 0; i < points.Count - 1; i++)
            {
                float segmentLength = Vector2.Distance(points[i], points[i + 1]);
                if (segmentLength <= 0)
                    continue;

                if (accumulatedLength + segmentLength >= targetLength)
                {
                    float segmentProgress = (targetLength - accumulatedLength) / segmentLength;
                    return Vector2.Lerp(points[i], points[i + 1], segmentProgress);
                }

                accumulatedLength += segmentLength;
            }

            return points[points.Count - 1];
        }
    }

    /// <summary>
    /// 扩展方法，便于在游戏中使用
    /// </summary>
    public static class SliderPathExtensions
    {
        /// <summary>
        /// 获取滑条路径上的点（基于像素长度）
        /// </summary>
        /// <param name="slider">滑条对象</param>
        /// <param name="pixelLength">像素长度（如果为0或负值，则使用滑条的PixelLength）</param>
        /// <returns>路径点集</returns>
        public static List<Vector2> GetSliderPath(this SliderObject slider, float pixelLength = 0f)
        {
            if (slider.ControlPoints == null || slider.ControlPoints.Count == 0)
                return new List<Vector2>();

            // 复用解析后的相对路径，不按像素重新采样，否则转角可能被跨过。
            var relative =
                pixelLength > 0
                    ? SliderPathCalculator.CalculateRelativePath(slider, pixelLength)
                    : slider.PathPoints
                        ?? SliderPathCalculator.CalculateRelativePath(slider, slider.PixelLength);
            var absolute = new List<Vector2>(relative.Count);
            foreach (var point in relative)
                absolute.Add(slider.Position + point);
            return absolute;
        }
    }
}
