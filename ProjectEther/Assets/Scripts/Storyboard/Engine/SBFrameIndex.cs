using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace OsuVR.Storyboard.Engine
{
    /// <summary>加载时建立两种独立索引。原始精灵和命令保留原序，触发链仍使用原始编号。</summary>
    internal sealed class SBFrameIndex : IDisposable
    {
        const int MinSprites = 1024;
        const int MinCommands = 256;

        // 同时刻先退场再入场。入场用原编号，退场取按位反码，便于逆向跳转时撤销。
        readonly struct Boundary : IComparable<Boundary>
        {
            internal readonly double Time;
            internal readonly int Code;

            public Boundary(double time, int code)
            {
                Time = time;
                Code = code;
            }

            public int CompareTo(Boundary other)
            {
                int order = Time.CompareTo(other.Time);
                return order != 0 ? order : Code.CompareTo(other.Code);
            }
        }

        Boundary[] events;
        int eventCount;
        int cursor;
        ulong[] active;
        int activeCount;
        NativeArray<int> sourceIds;
        NativeArray<int> lookup;
        internal int PeakCount { get; private set; }

        internal static SBFrameIndex Create(in SBFlatTimelineData timeline, double[] endTimes)
        {
            int n = timeline.SpriteCount;
            int lookupSize = 0;
            for (int i = 0; i < n; i++)
            {
                int count = timeline.Sprites[i].CmdCount;
                if (count >= MinCommands)
                    lookupSize = checked(lookupSize + count + HeaderLength);
            }

            if (n < MinSprites && lookupSize == 0)
                return null;

            var result = new SBFrameIndex { PeakCount = n };
            try
            {
                if (n >= MinSprites)
                    result.BuildEvents(timeline.Sprites, endTimes);
                result.sourceIds = new NativeArray<int>(
                    result.events == null ? 0 : result.PeakCount,
                    Allocator.Persistent
                );
                result.lookup = new NativeArray<int>(
                    lookupSize == 0 ? 0 : checked(n + lookupSize),
                    Allocator.Persistent
                );
                if (lookupSize != 0)
                    result.BuildLookup(timeline);
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        void BuildEvents(NativeArray<SBSpriteFlatData> sprites, double[] endTimes)
        {
            var boundaries = new Boundary[checked(2 * sprites.Length)];
            int count = 0;
            for (int i = 0; i < sprites.Length; i++)
            {
                var sprite = sprites[i];
                double start = sprite.StartTime;
                double end =
                    endTimes == null ? sprite.EndTime : Math.Min(sprite.EndTime, endTimes[i]);
                if (!math.isfinite(start) || !math.isfinite(end))
                    return;
                if (start >= end)
                    continue;
                boundaries[count++] = new Boundary(start, i);
                boundaries[count++] = new Boundary(end, ~i);
            }
            Array.Sort(boundaries, 0, count);
            int current = 0,
                peak = 0;
            for (int i = 0; i < count; i++)
            {
                current += boundaries[i].Code >= 0 ? 1 : -1;
                peak = Math.Max(peak, current);
            }
            events = boundaries;
            eventCount = count;
            PeakCount = peak;
            active = new ulong[(sprites.Length + 63) / 64];
        }

        void Apply(int code)
        {
            int id = code >= 0 ? code : ~code;
            ulong bit = 1UL << (id & 63);
            if (code >= 0)
                active[id >> 6] |= bit;
            else
                active[id >> 6] &= ~bit;
        }

        internal int Prepare(double time)
        {
            if (events == null)
                return PeakCount;

            int before = cursor;
            while (cursor < eventCount && events[cursor].Time <= time)
                Apply(events[cursor++].Code);
            while (cursor > 0 && events[cursor - 1].Time > time)
                Apply(~events[--cursor].Code);
            if (before == cursor)
                return activeCount;

            // 位序即原始绘制顺序，只在跨越寿命端点时重新生成紧凑的任务下标表。
            activeCount = 0;
            for (int word = 0; word < active.Length; word++)
            {
                ulong bits = active[word];
                while (bits != 0)
                {
                    sourceIds[activeCount++] = (word << 6) + math.tzcnt(bits);
                    bits &= bits - 1;
                }
            }
            return activeCount;
        }

        internal void Reset()
        {
            cursor = activeCount = 0;
            if (active != null)
                Array.Clear(active, 0, active.Length);
        }

        internal int SourceIndex(int i) => events == null ? i : sourceIds[i];

        // 每个精灵先存一个表头偏移，0 表示原路扫描。表头按属性保存各段的排他终点。
        // P 的两次状态变化不依次按开始时间胜出，和未知属性一起保序放在最后一段。
        internal const int Other = 13;
        internal const int HeaderLength = Other + 1;

        static int Bucket(int target) =>
            (uint)target >= Other || (target >= 7 && target <= 9) ? Other : target;

        void BuildLookup(in SBFlatTimelineData timeline)
        {
            var write = new int[HeaderLength];
            int offset = timeline.SpriteCount;
            for (int i = 0; i < timeline.SpriteCount; i++)
            {
                var sprite = timeline.Sprites[i];
                if (sprite.CmdCount < MinCommands)
                    continue;
                int end = sprite.CmdOffset + sprite.CmdCount;
                Array.Clear(write, 0, write.Length);
                double lastStart = double.NegativeInfinity;
                double lastEnd = double.NegativeInfinity;
                bool ordered = true;
                for (int c = sprite.CmdOffset; c < end; c++)
                {
                    var cmd = timeline.Commands[c];
                    int bucket = Bucket(cmd.Target);
                    write[bucket]++;
                    if (bucket == Other)
                        continue;
                    if (
                        !math.isfinite(cmd.StartTime)
                        || !math.isfinite(cmd.EndTime)
                        || cmd.StartTime < lastStart
                        || (cmd.StartTime == lastStart && cmd.EndTime < lastEnd)
                    )
                    {
                        ordered = false;
                        break;
                    }
                    lastStart = cmd.StartTime;
                    lastEnd = cmd.EndTime;
                }
                if (!ordered || write[Other] == sprite.CmdCount)
                    continue;

                lookup[i] = offset;
                int next = offset + HeaderLength;
                for (int b = 0; b < HeaderLength; b++)
                {
                    int count = write[b];
                    write[b] = next;
                    next += count;
                    lookup[offset + b] = next;
                }
                for (int c = sprite.CmdOffset; c < end; c++)
                {
                    int bucket = Bucket(timeline.Commands[c].Target);
                    lookup[write[bucket]++] = c;
                }
                offset = next;
            }
        }

        internal JobHandle Schedule(SBEvaluateTimelineJob job, int count)
        {
            var indexed = new SBIndexedEvaluateJob
            {
                Evaluator = job,
                SourceIds = sourceIds,
                Lookup = lookup,
            };
            return indexed.Schedule(count, lookup.Length > 0 ? 8 : 64);
        }

        public void Dispose()
        {
            if (sourceIds.IsCreated)
                sourceIds.Dispose();
            if (lookup.IsCreated)
                lookup.Dispose();
        }
    }
}
