using System.Collections.Generic;
using OsuVR.Storyboard.Data;

namespace OsuVR.Storyboard.Engine
{
    /// <summary>加载时按原始精灵编号计算画面贡献上限，不改写声明寿命和动画起点。</summary>
    internal readonly struct SBVisualLifetime
    {
        internal readonly double DeclaredEndMs;
        internal readonly double LastVisibleMs;
        internal readonly double[] EndTimes;
        internal readonly bool CanStopRendering;

        private SBVisualLifetime(double declared, double visible, double[] ends, bool canStop)
        {
            DeclaredEndMs = declared;
            LastVisibleMs = visible;
            EndTimes = ends;
            CanStopRendering = canStop;
        }

        internal static SBVisualLifetime Analyze(
            SBStoryboard storyboard,
            in SBFlatTimelineData timeline,
            SBTextureStream textureStream
        )
        {
            var ends = new double[timeline.SpriteCount];
            double declared = 0d;
            double visible = 0d;
            bool canStop = true;
            int declaredId = -1;
            int visibleId = -1;
            int i = 0;
            // 与扁平化及触发器共用图层顺序。动画只要有一帧可用，就保留整个可能播放的区间。
            foreach (var element in storyboard.GetAllElementsInRenderOrder())
            {
                int id = i++;
                var sprite = timeline.Sprites[id];
                double end = GetVisualEnd(element, sprite, timeline);
                ends[id] = end;
                if (sprite.TexWidth <= 0 || sprite.TexHeight <= 0)
                    continue;
                // 循环跨度乘次数可能溢出。结算沿用有限终点，但不能据此冻结仍在变化的画面。
                if (!double.IsFinite(sprite.EndTime))
                {
                    canStop = false;
                    continue;
                }
                if (sprite.EndTime > declared)
                {
                    declared = sprite.EndTime;
                    declaredId = id;
                }
                if (end > visible)
                {
                    visible = end;
                    visibleId = id;
                }
            }

            // 分时加载的图片可能只有尺寸可读。通常只需验证决定两个上限的候选精灵。
            if (textureStream != null && declaredId >= 0)
            {
                bool declaredValid = textureStream.HasPlayableFrame(
                    timeline.Sprites[declaredId],
                    timeline.FrameMap
                );
                if (!declaredValid)
                    declared = NextPlayableEnd(timeline, textureStream, declaredId, null);
                if (visibleId >= 0)
                {
                    bool visibleValid =
                        visibleId == declaredId
                            ? declaredValid
                            : textureStream.HasPlayableFrame(
                                timeline.Sprites[visibleId],
                                timeline.FrameMap
                            );
                    if (!visibleValid)
                        visible = NextPlayableEnd(timeline, textureStream, visibleId, ends);
                }
            }
            return new SBVisualLifetime(declared, visible, ends, canStop);
        }

        // 仅在最晚候选解码失败时排序。由晚至早验证，找到可播放的候选即止。
        private static double NextPlayableEnd(
            in SBFlatTimelineData timeline,
            SBTextureStream textureStream,
            int invalidId,
            double[] ends
        )
        {
            var candidates = new List<(double End, int Id)>();
            for (int i = 0; i < timeline.SpriteCount; i++)
            {
                var sprite = timeline.Sprites[i];
                if (i == invalidId || sprite.TexWidth <= 0 || sprite.TexHeight <= 0)
                    continue;
                double end = ends == null ? sprite.EndTime : ends[i];
                if (end > 0 && double.IsFinite(end))
                    candidates.Add((end, i));
            }
            candidates.Sort((a, b) => b.End.CompareTo(a.End));
            foreach (var candidate in candidates)
                if (
                    textureStream.HasPlayableFrame(
                        timeline.Sprites[candidate.Id],
                        timeline.FrameMap
                    )
                )
                    return candidate.End;
            return 0d;
        }

        private static double GetVisualEnd(
            SBElement element,
            in SBSpriteFlatData sprite,
            in SBFlatTimelineData timeline
        )
        {
            if (
                element.FadeCommands.Count == 0
                || element.Triggers.Count != 0
                || sprite.TriggerHead >= 0
                || !double.IsFinite(sprite.StartTime)
                || !double.IsFinite(sprite.EndTime)
            )
                return sprite.EndTime;

            // 循环中的 F 仍可能恢复画面。移动、颜色与 P 等其他属性不改写透明度。
            foreach (var loop in element.Loops)
                if (loop.FadeCommands.Count != 0)
                    return sprite.EndTime;
            foreach (var fade in element.FadeCommands)
                if (
                    !double.IsFinite(fade.StartTime)
                    || !double.IsFinite(fade.EndTime)
                    || fade.EndTime < fade.StartTime
                    || !float.IsFinite(fade.StartValue)
                    || !float.IsFinite(fade.EndValue)
                )
                    return sprite.EndTime;

            // 扁平直接命令已按开始、结束、声明顺序排列。最后一条 F 到达终值后持续生效，
            // 早先被覆盖的命令不会恢复。只认精确零，不能按黑色、微弱亮度或缺帧裁尾。
            for (int i = sprite.CmdOffset + sprite.CmdCount - 1; i >= sprite.CmdOffset; i--)
            {
                var command = timeline.Commands[i];
                if (command.Target == (int)SBCommandTarget.Alpha)
                    return command.FloatEnd == 0f
                        ? System.Math.Min(sprite.EndTime, command.EndTime)
                        : sprite.EndTime;
            }
            return sprite.EndTime;
        }
    }
}
