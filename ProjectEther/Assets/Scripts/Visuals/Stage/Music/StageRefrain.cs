using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace OsuVR
{
    /// <summary>
    /// 参考 pychorus 的色度时滞图。在固定时差上寻找连续相似的音乐，比较前后两次出现。
    /// 每次只遍历一条对角线，内存随曲长线性增长。结果使用原曲时间，换难度和变速都不重排。
    /// </summary>
    public sealed class StageRefrain : IDisposable
    {
        private readonly StageChroma chroma;
        private readonly float3x4[] notes;
        private readonly int hop;
        private readonly float rate;
        private int present;
        private float3x4 pitchSum;

        public StageRefrain(int frequency, int frames, float seconds)
        {
            // 长曲逐级降低乐句分析的时间分辨率，节拍、响度和实际击打依然用原精度。
            hop = Mathf.Max(1, Mathf.CeilToInt(frames / 1200f));
            notes = new float3x4[(frames + hop - 1) / hop];
            rate = frames / (seconds * hop);
            chroma = new StageChroma(frequency);
        }

        public int Window => chroma.Window;

        public void Observe(int index, float[] pcm, int channels, int strongest)
        {
            if (index % hop != 0)
                return;
            var note = chroma.Read(pcm, channels, strongest);
            notes[index / hop] = note;
            pitchSum += note;
            present++;
        }

        // 将音级投影到五度圈。同一和声的音色分布相近，弱重心的打击乐自然退回基础配色。
        public Vector2 FinishReading()
        {
            chroma.Dispose();
            if (present == 0)
                return Vector2.zero;
            Vector2 axis = default;
            for (int i = 0; i < 12; i++)
            {
                float angle = (i * 7 % 12) * Mathf.PI / 6f;
                float value = pitchSum[i / 3][i % 3];
                axis += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * value;
            }
            return Vector2.ClampMagnitude(axis * (1.7f / present), 1f);
        }

        public void Dispose() => chroma.Dispose();

        private static float Similarity(in float3x4 a, in float3x4 b) =>
            math.dot(a.c0, b.c0)
            + math.dot(a.c1, b.c1)
            + math.dot(a.c2, b.c2)
            + math.dot(a.c3, b.c3);

        // 只让跨段落的相似轨迹形成灯光主题。平稳延音、静音和同一和弦中的小循环没有足够对比度。
        public IEnumerable<int> Find(Vector2[] cues)
        {
            int span = Mathf.Max(8, Mathf.RoundToInt(rate * 9f));
            int apart = Mathf.Max(span + 1, Mathf.RoundToInt(rate * 13f));
            if (present < 2 * span || notes.Length < span + apart)
                yield break;
            var variation = new float[notes.Length];
            int near = Mathf.Max(1, Mathf.RoundToInt(rate * 1.35f));
            for (int i = near; i < notes.Length; i++)
                variation[i] = Mathf.Max(0, Similarity(notes[i], notes[i - near]));

            // 比较连续窗口是否指向同一段原曲。单个鼓点和同音高的巧合不会让整排灯突然打开。
            int hold = Mathf.Max(2, Mathf.RoundToInt(rate * 2.75f));
            var support = new float[hold];
            var history = new float[span];
            var local = new float[span];
            const int work = 6400;
            int left = work;
            for (int lag = apart; lag <= notes.Length - span; lag++)
            {
                float sum = 0,
                    floor = 0,
                    sustained = 0;
                for (int i = 0; i < notes.Length - lag; i++)
                {
                    if (--left == 0)
                    {
                        left = work;
                        yield return 0;
                    }
                    int j = i + lag;
                    int slot = i % span;
                    if (i >= span)
                    {
                        sum -= history[slot];
                        floor -= local[slot];
                    }
                    sum += history[slot] = Similarity(notes[i], notes[j]);
                    floor += local[slot] = .5f * (variation[i] + variation[j]);
                    int end = i + 1 - span;
                    if (end < 0)
                        continue;
                    int tail = end % hold;
                    if (end >= hold)
                        sustained -= support[tail];
                    float match =
                        sum < span * .35f
                            ? 0
                            : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, .66f, sum / span))
                                * Mathf.InverseLerp(.075f, .30f, (sum - floor) / span);
                    sustained += support[tail] = match;
                    if (end + 1 < hold || sustained < hold * .18f)
                        continue;
                    float strength = Mathf.SmoothStep(
                        0,
                        1,
                        Mathf.InverseLerp(.18f, .83f, sustained / hold)
                    );
                    int first = (i - (span + hold - 1) / 2) * hop;
                    int next = first + lag * hop;
                    cues[first].x = Mathf.Max(cues[first].x, strength);
                    cues[next].x = Mathf.Max(cues[next].x, strength);
                    cues[next].y = Mathf.Max(cues[next].y, strength);
                }
            }
            // 窗口中心向两侧平滑展开。相邻乐句重叠时取强者，不将多次重复叠加成闪光。
            float decay = 1f / Mathf.Max(1, rate * hop * 3.25f);
            yield return 0;
            for (int i = 1; i < cues.Length; i++)
            {
                if ((i & 1023) == 0)
                    yield return 0;
                cues[i] = Vector2.Max(cues[i], cues[i - 1] - Vector2.one * decay);
            }
            for (int i = cues.Length - 2; i >= 0; i--)
            {
                if ((i & 1023) == 0)
                    yield return 0;
                cues[i] = Vector2.Max(cues[i], cues[i + 1] - Vector2.one * decay);
            }
        }
    }
}
