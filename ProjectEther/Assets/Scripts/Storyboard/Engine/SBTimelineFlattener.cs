using System.Collections.Generic;
using OsuVR.Storyboard.Data;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace OsuVR.Storyboard.Engine
{
    /// <summary>
    /// 加载时一次性转换: SBElement 树 → NativeArray 扁平数据
    /// 复用 SBCommandGroupBuilder 进行命令展开 (M、V 分为双轴，S 保留等比缩放)
    /// 输出的 NativeArray 使用 Allocator.Persistent, 运行时只读, 由 StoryboardRenderer 管理生命周期
    /// </summary>
    public struct SBFlatTimelineData : System.IDisposable
    {
        public NativeArray<SBSpriteFlatData> Sprites;
        public NativeArray<SBCommandFlatData> Commands;
        public NativeArray<SBLoopFlatData> Loops;

        /// <summary>动画帧映射: 每个动画 sprite 的声明帧→纹理切片索引 (-1=该帧文件缺失, 不绘制). 按 sprite.AnimFrameMapOffset 寻址</summary>
        public NativeArray<int> FrameMap;
        public NativeArray<SBTriggeredCommand> TriggerCommands;
        public int TriggerCommandCount;
        public int SpriteCount;
        internal bool TracksTriggerBounds;
        internal double[] TriggerChangeBounds;
        internal int InvalidatedTriggers;
        internal SBFrameIndex FrameIndex;
        bool useIndex;

        internal void InitializeFrameIndex(double[] endTimes)
        {
            if (endTimes != null && endTimes.Length != SpriteCount)
                throw new System.ArgumentException(
                    "精灵结束时间表与原始时间轴长度不同。",
                    nameof(endTimes)
                );
            FrameIndex?.Dispose();
            FrameIndex = null;
            useIndex = false;
            FrameIndex = SBFrameIndex.Create(this, endTimes);
        }

        internal int PeakSpriteCount => FrameIndex?.PeakCount ?? SpriteCount;

        internal int PrepareFrame(double time)
        {
            useIndex = FrameIndex != null && math.isfinite(time);
            return useIndex ? FrameIndex.Prepare(time) : SpriteCount;
        }

        internal int SourceSpriteIndex(int index) =>
            useIndex ? FrameIndex.SourceIndex(index) : index;

        internal JobHandle ScheduleEvaluation(
            double time,
            float xOffset,
            NativeArray<SpriteInputData> output,
            int count
        )
        {
            var job = new SBEvaluateTimelineJob
            {
                Sprites = Sprites,
                Commands = Commands,
                Loops = Loops,
                FrameMap = FrameMap,
                TriggerCommands = TriggerCommands,
                Output = output,
                CurrentTime = time,
                SpriteCount = SpriteCount,
                XOffset = xOffset,
            };
            return useIndex ? FrameIndex.Schedule(job, count) : job.Schedule(count, 64);
        }

        public void Dispose()
        {
            FrameIndex?.Dispose();
            FrameIndex = null;
            useIndex = false;
            TriggerChangeBounds = null;
            if (Sprites.IsCreated)
                Sprites.Dispose();
            if (Commands.IsCreated)
                Commands.Dispose();
            if (Loops.IsCreated)
                Loops.Dispose();
            if (FrameMap.IsCreated)
                FrameMap.Dispose();
            if (TriggerCommands.IsCreated)
                TriggerCommands.Dispose();
        }
    }

    public static class SBTimelineFlattener
    {
        /// <summary>
        /// 将 SBStoryboard 扁平化为 NativeArray 数据, 供 Burst Job 零 GC 消费
        /// </summary>
        /// <param name="storyboard">解析器输出的 SB 对象树</param>
        /// <param name="textureIndexMap">纹理路径→索引映射 (静态 sprite 使用)</param>
        /// <param name="textureDimensions">纹理尺寸数组</param>
        public static SBFlatTimelineData Flatten(
            SBStoryboard storyboard,
            Dictionary<string, int> textureIndexMap,
            Vector2Int[] textureDimensions
        )
        {
            // 先精确统计实际参与渲染的图层，直接写最终数组，避免大型命令表的多次整份复制。
            int sprites = 0,
                commands = 0,
                loops = 0,
                frames = 0;
            bool hasTriggers = false;
            checked
            {
                foreach (var element in storyboard.GetAllElementsInRenderOrder())
                {
                    sprites++;
                    hasTriggers |= element.Triggers.Count != 0;
                    commands += SBCommandGroupBuilder.CountDirect(element);
                    loops += element.Loops.Count;
                    foreach (var loop in element.Loops)
                        commands += SBCommandGroupBuilder.CountDirect(loop);
                    if (element is SBStoryboardAnimation animation && animation.FrameCount > 0)
                        frames += animation.FrameCount;
                }
            }

            var writer = new TimelineWriter();
            bool completed = false;
            try
            {
                if (hasTriggers)
                    writer.Data.TriggerChangeBounds = new double[sprites];
                writer.Data.Sprites = new NativeArray<SBSpriteFlatData>(
                    sprites,
                    Allocator.Persistent
                );
                writer.Data.Commands = new NativeArray<SBCommandFlatData>(
                    commands,
                    Allocator.Persistent
                );
                writer.Data.Loops = new NativeArray<SBLoopFlatData>(loops, Allocator.Persistent);
                writer.Data.FrameMap = new NativeArray<int>(frames, Allocator.Persistent);
                writer.Data.TriggerCommands = new NativeArray<SBTriggeredCommand>(
                    0,
                    Allocator.Persistent
                );

                foreach (var element in storyboard.GetAllElementsInRenderOrder())
                    FlattenElement(element, textureIndexMap, textureDimensions, ref writer);
                if (
                    writer.Data.SpriteCount != sprites
                    || writer.CommandCount != commands
                    || writer.LoopCount != loops
                    || writer.FrameCount != frames
                )
                    throw new System.InvalidOperationException("时间轴预分配数量与实际命令不符。");
                SBDebugLog.Log(
                    $"[Flattener] {sprites} sprites, {commands} commands, {loops} loops, {frames} anim frames"
                );
                completed = true;
                return writer.Data;
            }
            finally
            {
                if (!completed)
                    writer.Data.Dispose();
            }
        }

        struct TimelineWriter
        {
            public SBFlatTimelineData Data;
            public int CommandCount;
            public int LoopCount;
            public int FrameCount;
        }

        static void RemoveAbortedParameterWindows(SBCommandGroup group)
        {
            List<(SBBoolCommand command, double offset)> parameters = null;
            foreach (var command in group.Commands)
            {
                if (command is SBBoolCommand parameter)
                    (parameters ??= new List<(SBBoolCommand, double)>()).Add((parameter, 0));
                if (command is SBLoopCommand loop)
                    foreach (var inner in loop.InnerGroup.Commands)
                        if (inner is SBBoolCommand p)
                            (parameters ??= new List<(SBBoolCommand, double)>()).Add(
                                (p, loop.StartTime)
                            );
            }
            if (parameters == null || parameters.Count < 2)
                return;
            parameters.Sort(
                (a, b) =>
                {
                    int order = (a.command.StartTime + a.offset).CompareTo(
                        b.command.StartTime + b.offset
                    );
                    if (order != 0)
                        return order;
                    order = (a.command.EndTime + a.offset).CompareTo(b.command.EndTime + b.offset);
                    return order != 0 ? order : a.command.Sequence.CompareTo(b.command.Sequence);
                }
            );
            // 同属性新窗口会撤销与之重叠的前一窗口。更早窗口要么已结束，要么已被撤销。
            // 仍按声明的时间决定精灵寿命，零时长参数也能撤销先前排队的重置。
            for (
                int target = (int)SBCommandTarget.BlendingMode;
                target <= (int)SBCommandTarget.FlipV;
                target++
            )
            {
                (SBBoolCommand command, double offset) previous = default;
                foreach (var current in parameters)
                {
                    if ((int)current.command.Target != target)
                        continue;
                    var prior = previous.command;
                    if (
                        prior != null
                        && prior.StartTime != prior.EndTime
                        && !(
                            prior.EndTime + previous.offset
                            <= current.command.StartTime + current.offset
                        )
                    )
                    {
                        if (prior.StartTime + previous.offset > 0)
                            prior.Suppressed = true;
                        else
                            prior.ResetSuppressed = true;
                    }
                    previous = current;
                }
            }
        }

        static void FlattenElement(
            SBElement element,
            Dictionary<string, int> textureIndexMap,
            Vector2Int[] textureDimensions,
            ref TimelineWriter writer
        )
        {
            var group = SBCommandGroupBuilder.Build(element);
            RemoveAbortedParameterWindows(group);

            int loopOffset = writer.LoopCount;
            foreach (var command in group.Commands)
                if (command is SBLoopCommand loop)
                    FlattenLoopInner(loop, ref writer);

            // 命令组已排好序，循环体写完后再记录直接命令的起点。
            int cmdOffset = writer.CommandCount;
            foreach (var command in group.Commands)
                if (command is not SBLoopCommand)
                    writer.Data.Commands[writer.CommandCount++] = ConvertCommand(command);
            int cmdCount = writer.CommandCount - cmdOffset;
            int loopCount = writer.LoopCount - loopOffset;

            int texIndex = -1;
            int texWidth = 0,
                texHeight = 0;
            int animFrameCount = 0;
            double animFrameDelay = 0;
            int animLoopType = 0;
            int animFrameMapOffset = 0;

            if (element is SBStoryboardAnimation anim)
            {
                // 动画: 为每个声明帧建立 帧序号→纹理切片 映射
                // 缺失帧 (文件不存在, 未打包进纹理数组) 记为 -1, 渲染时该帧不绘制
                // (与 storybrew/osu! 行为一致: 帧序号按声明的 FrameCount 推进, 缺失帧留空)
                animFrameCount = anim.FrameCount;
                animFrameDelay = anim.FrameDelay;
                animLoopType = (int)anim.LoopType;
                animFrameMapOffset = writer.FrameCount;

                bool dimsResolved = false;
                for (int f = 0; f < anim.FrameCount; f++)
                {
                    string framePath = anim.BuildFramePath(f).Replace('\\', '/').ToLowerInvariant();
                    int slice = -1;
                    if (
                        textureIndexMap != null
                        && textureIndexMap.TryGetValue(framePath, out int idx)
                    )
                    {
                        slice = idx;
                        if (
                            !dimsResolved
                            && textureDimensions != null
                            && idx < textureDimensions.Length
                        )
                        {
                            texWidth = textureDimensions[idx].x;
                            texHeight = textureDimensions[idx].y;
                            dimsResolved = true;
                        }
                    }
                    writer.Data.FrameMap[writer.FrameCount++] = slice;
                }
                // 动画 sprite 的 TexIndex 由 Burst Job 经 FrameMap 动态解析
                texIndex = -1;
            }
            else if (!string.IsNullOrEmpty(element.ImagePath) && textureIndexMap != null)
            {
                string normalized = element.ImagePath.Replace('\\', '/').ToLowerInvariant();
                if (textureIndexMap.TryGetValue(normalized, out int idx))
                {
                    texIndex = idx;
                    if (textureDimensions != null && idx < textureDimensions.Length)
                    {
                        texWidth = textureDimensions[idx].x;
                        texHeight = textureDimensions[idx].y;
                    }
                }
            }

            // 计算声明寿命，保留循环内的首次偏移。
            double startTime = double.MaxValue;
            foreach (var command in group.Commands)
            {
                double first =
                    command is SBLoopCommand loop && loop.InnerGroup.Commands.Count > 0
                        ? loop.StartTime + loop.InnerGroup.StartTime()
                        : command.StartTime;
                startTime = System.Math.Min(startTime, first);
            }
            double endTime = group.EndTime();
            if (startTime >= double.MaxValue)
                startTime = 0;
            if (endTime <= double.MinValue)
                endTime = startTime;

            int originIdx = (int)element.Origin;
            if ((uint)originIdx > 9)
                originIdx = 1; // 回退到 Centre

            var sprite = new SBSpriteFlatData
            {
                InitX = element.InitialPosition.x,
                InitY = element.InitialPosition.y,
                InitAlpha = 1f,
                InitScaleX = 1f,
                InitScaleY = 1f,
                InitUniformScale = 1f,
                InitVectorScaleX = 1f,
                InitVectorScaleY = 1f,
                InitRotation = 0f,
                InitR = 1f,
                InitG = 1f,
                InitB = 1f,
                InitFlipH = 0,
                InitFlipV = 0,
                InitAdditive = 0,

                TriggerHead = -1,
                CmdOffset = cmdOffset,
                CmdCount = cmdCount,
                LoopOffset = loopOffset,
                LoopCount = loopCount,

                StartTime = startTime,
                EndTime = endTime,

                OriginIndex = originIdx,
                TexIndex = texIndex,
                TexWidth = texWidth,
                TexHeight = texHeight,

                AnimFrameCount = animFrameCount,
                AnimFrameDelay = animFrameDelay,
                AnimLoopType = animLoopType,
                AnimFrameMapOffset = animFrameMapOffset,
            };

            // 无循环时可直接读有序命令。存在循环时才需要合并首轮相对命令并重新排序。
            var initialCommands = group.Commands;
            if (loopCount > 0)
            {
                initialCommands = new List<SBSpriteCommand>(cmdCount);
                foreach (var command in group.Commands)
                    if (command is not SBLoopCommand)
                        initialCommands.Add(command);
                foreach (var command in group.Commands)
                    if (command is SBLoopCommand loop)
                        foreach (var inner in loop.InnerGroup.Commands)
                            initialCommands.Add(inner.CreateOffsetCommand(loop.StartTime));
                initialCommands.Sort(CompareCommands);
            }
            ApplyInitialValues(initialCommands, ref sprite);
            writer.Data.Sprites[writer.Data.SpriteCount++] = sprite;
        }

        static void FlattenLoopInner(SBLoopCommand loop, ref TimelineWriter writer)
        {
            int offset = writer.CommandCount;
            foreach (var command in loop.InnerGroup.Commands)
            {
                if (command is SBLoopCommand)
                {
                    SBDebugLog.Log("[Flattener] 警告: 嵌套 Loop 被展平");
                    continue;
                }
                writer.Data.Commands[writer.CommandCount++] = ConvertCommand(command);
            }

            writer.Data.Loops[writer.LoopCount++] = new SBLoopFlatData
            {
                StartTime = loop.StartTime,
                LoopDuration = loop.LoopDuration,
                LoopCount = loop.LoopCount,
                InnerCmdOffset = offset,
                InnerCmdCount = writer.CommandCount - offset,
            };
        }

        static int CompareCommands(SBSpriteCommand a, SBSpriteCommand b)
        {
            int order = a.StartTime.CompareTo(b.StartTime);
            if (order != 0)
                return order;
            order = a.EndTime.CompareTo(b.EndTime);
            return order != 0 ? order : a.Sequence.CompareTo(b.Sequence);
        }

        internal static SBCommandFlatData ConvertCommand(SBSpriteCommand cmd)
        {
            var flat = new SBCommandFlatData
            {
                Sequence = cmd.Sequence,
                StartTime = cmd.StartTime,
                EndTime = cmd.EndTime,
                Easing = (int)cmd.Easing,
                Target = (int)cmd.Target,
            };

            switch (cmd)
            {
                case SBFloatCommand fc:
                    flat.FloatStart = fc.StartValue;
                    flat.FloatEnd = fc.EndValue;
                    break;

                case SBColorCommand cc:
                    flat.ColorStartR = cc.StartValue.r;
                    flat.ColorStartG = cc.StartValue.g;
                    flat.ColorStartB = cc.StartValue.b;
                    flat.ColorEndR = cc.EndValue.r;
                    flat.ColorEndG = cc.EndValue.g;
                    flat.ColorEndB = cc.EndValue.b;
                    break;

                case SBBoolCommand bc:
                    if (bc.Suppressed)
                        flat.Target = -1;
                    if (bc.ResetSuppressed)
                        flat.EndTime = flat.StartTime;
                    flat.BoolStart = bc.StartValue ? (byte)1 : (byte)0;
                    flat.BoolEnd = bc.EndValue || bc.ResetSuppressed ? (byte)1 : (byte)0;
                    break;
            }

            return flat;
        }

        /// <summary>
        /// 从最早命令中提取初始值 (与 SBPlayingSprite.ApplyInitialValues 逻辑一致)
        /// </summary>
        static void ApplyInitialValues(List<SBSpriteCommand> cmds, ref SBSpriteFlatData sprite)
        {
            int found = 0;
            for (int i = 0; i < cmds.Count; i++)
            {
                var cmd = cmds[i];
                if (cmd is SBBoolCommand suppressed && suppressed.Suppressed)
                    continue;
                int target = 1 << (int)cmd.Target;
                if ((found & target) != 0)
                    continue;
                found |= target;

                switch (cmd)
                {
                    case SBFloatCommand fc:
                        switch (fc.Target)
                        {
                            case SBCommandTarget.Alpha:
                                sprite.InitAlpha = fc.StartValue;
                                break;
                            case SBCommandTarget.X:
                                sprite.InitX = fc.StartValue;
                                break;
                            case SBCommandTarget.Y:
                                sprite.InitY = fc.StartValue;
                                break;
                            case SBCommandTarget.ScaleX:
                                sprite.InitScaleX = fc.StartValue;
                                break;
                            case SBCommandTarget.ScaleY:
                                sprite.InitScaleY = fc.StartValue;
                                break;
                            case SBCommandTarget.Rotation:
                                sprite.InitRotation = fc.StartValue;
                                break;
                            case SBCommandTarget.UniformScale:
                                sprite.InitUniformScale = fc.StartValue;
                                break;
                            case SBCommandTarget.VectorScaleX:
                                sprite.InitVectorScaleX = fc.StartValue;
                                break;
                            case SBCommandTarget.VectorScaleY:
                                sprite.InitVectorScaleY = fc.StartValue;
                                break;
                        }
                        break;

                    case SBColorCommand cc:
                        sprite.InitR = cc.StartValue.r;
                        sprite.InitG = cc.StartValue.g;
                        sprite.InitB = cc.StartValue.b;
                        break;

                    case SBBoolCommand bc:
                        // 在 lazer 中，零时长的参数命令是一个永久性的初始值。
                        if (bc.UseInitialValue)
                        {
                            byte value = bc.StartValue ? (byte)1 : (byte)0;
                            if (bc.Target == SBCommandTarget.FlipH)
                                sprite.InitFlipH = value;
                            if (bc.Target == SBCommandTarget.FlipV)
                                sprite.InitFlipV = value;
                            if (bc.Target == SBCommandTarget.BlendingMode)
                                sprite.InitAdditive = value;
                        }
                        break;
                }
            }
        }
    }
}
