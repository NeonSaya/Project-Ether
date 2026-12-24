using System;
using System.Collections;
using UnityEngine;

namespace OsuVR
{
    /// <summary>
    /// 整曲只作稀疏预读，供大范围灯光编排使用。逐拍和分区细节仍由 AudioLink 与实际击打提供。
    /// 不另行解码、不改变播放位置，不持有整首 PCM。
    /// </summary>
    internal sealed class StageScore : IDisposable
    {
        internal struct Phrase
        {
            internal float Reach,
                Bass,
                Air,
                Rise,
                Refrain,
                Reprise;
        }

        internal struct Motion
        {
            internal float Slide,
                Pan,
                Spin;
        }

        private readonly AudioClip clip;
        private readonly Phrase[] frames;
        private readonly float samplesPerStep,
            stepsPerMs;
        private readonly float lowPass,
            highPass;
        private readonly int channels;
        private readonly int window;
        private StageRefrain refrain;
        private float[] buffer;
        private int cursor;
        private int audible;
        private readonly int[] distribution = new int[101];
        private IEnumerator analysis;
        private readonly float[] silhouette = new float[SpectrumStageGeometry.Zones];

        internal float Contour(int band) => silhouette[band];

        private const int MaxWindows = 7200;
        internal bool Ready { get; private set; }
        internal float Weight { get; private set; }
        internal float Sparkle { get; private set; }
        internal float Contrast { get; private set; }
        internal Vector2 Harmony { get; private set; }
        internal float OpeningCurve { get; private set; } = .5f;
        internal float MeanBass { get; private set; }
        internal float MeanAir { get; private set; }

        internal StageScore(AudioClip clip)
        {
            this.clip = clip;
            if (
                !clip
                || clip.loadType != AudioClipLoadType.DecompressOnLoad
                || clip.samples <= 0
                || clip.channels < 1
                || clip.frequency <= 0
            )
                return;
            channels = clip.channels;
            int count = Mathf.Clamp(Mathf.CeilToInt(clip.length * 4), 1, MaxWindows);
            frames = new Phrase[count];
            samplesPerStep = (float)clip.samples / count;
            stepsPerMs = count / (clip.length * 1000f);
            lowPass = 1f - Mathf.Exp(-2f * Mathf.PI * 170f / clip.frequency);
            highPass = 1f - Mathf.Exp(-2f * Mathf.PI * 2300f / clip.frequency);
            window = Mathf.Min(clip.samples, Mathf.Clamp(clip.frequency / 26, 256, 2048));
            if (clip.length >= 22f && clip.frequency >= 6000)
                refrain = new StageRefrain(clip.frequency, count, clip.length);
            buffer = new float[Mathf.Max(window, refrain?.Window ?? 0) * channels];
        }

        public void Dispose()
        {
            refrain?.Dispose();
            refrain = null;
            buffer = null;
            analysis = null;
        }

        // 在主线程分帧读取小窗。预热期间优先完成，播放时限制每帧开销。
        internal void Advance(int budget)
        {
            if (Ready || (buffer == null && analysis == null))
                return;
            bool failed = true;
            try
            {
                Analyze(budget);
                failed = false;
            }
            catch (Exception e)
            {
                // 本曲只报一次，分析不可用时继续保留原有节拍和击打响应。
                Debug.LogWarning($"[Stage] 已停止该曲的乐句分析，保留实时灯光。{e.Message}");
            }
            finally
            {
                if (failed)
                    Dispose();
            }
        }

        private void Analyze(int budget)
        {
            if (analysis != null)
            {
                if (!analysis.MoveNext())
                {
                    analysis = null;
                    Ready = true;
                }
                return;
            }
            if (!clip || clip.loadState == AudioDataLoadState.Failed)
            {
                Dispose();
                return;
            }
            if (clip.loadState != AudioDataLoadState.Loaded)
                return;
            int maxStart = clip.samples - buffer.Length / channels;
            while (budget-- > 0 && cursor < frames.Length)
            {
                int start = Mathf.Clamp(
                    (int)((cursor + .5f) * samplesPerStep) - buffer.Length / (2 * channels),
                    0,
                    maxStart
                );
                if (!clip.GetData(buffer, start))
                {
                    Dispose();
                    return;
                }
                var raw = Measure(out int strongest);
                frames[cursor++] = raw;
                // 只用可听部分作基准，静音和录音底噪都不参与分位数计算。
                if (raw.Reach <= .13f)
                    continue;
                refrain?.Observe(cursor - 1, buffer, channels, strongest);
                ++distribution[Mathf.RoundToInt(raw.Reach * 100)];
                Weight += raw.Bass;
                Sparkle += raw.Air;
                ++audible;
            }
            if (cursor < frames.Length)
                return;
            buffer = null;
            // 后续比较只用十二音级。读完最后一帧就释放原生 FFT 缓冲。
            if (refrain != null)
                Harmony = refrain.FinishReading();
            analysis = Arrange();
        }

        private Phrase Measure(out int strongest)
        {
            strongest = 0;
            float peak = 0;
            int start = (buffer.Length / channels - window) / 2 * channels;
            int end = start + window * channels;
            float sum = 0,
                bass = 0,
                air = 0;
            // 各声道分开计能量，立体声相消时也能保持稳定。
            for (int channel = 0; channel < channels; channel++)
            {
                float low = 0,
                    mid = 0;
                float power = 0;
                for (int i = start + channel; i < end; i += channels)
                {
                    float sample = buffer[i];
                    low += lowPass * (sample - low);
                    mid += highPass * (sample - mid);
                    power += sample * sample;
                    bass += low * low;
                    air += (sample - mid) * (sample - mid);
                }
                sum += power;
                if (power > peak)
                {
                    strongest = channel;
                    peak = power;
                }
            }
            if (!(sum > 0) || float.IsInfinity(sum))
                return default;
            return new Phrase
            {
                Reach = Mathf.InverseLerp(-55f, 0, 10f * Mathf.Log10(sum / (window * channels))),
                Bass = Mathf.Clamp01(Mathf.Sqrt(bass / sum)),
                Air = Mathf.Clamp01(Mathf.Sqrt(air / sum)),
            };
        }

        // 整理阶段也要分帧。每次只处理一批，避免长曲加载结束时的主线程尖峰。
        private IEnumerator Arrange()
        {
            if (audible == 0)
            {
                refrain = null;
                yield break;
            }
            const int chunk = 512;
            int budget = chunk;
            float Percentile(float ratio)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt(ratio * audible));
                for (int i = 0; i < distribution.Length; ++i)
                    if ((n -= distribution[i]) <= 0)
                        return .01f * i;
                return 1;
            }
            float high = Percentile(.94f);
            float low = Percentile(.10f);
            MeanBass = Weight / audible;
            MeanAir = Sparkle / audible;
            Weight = Mathf.InverseLerp(.435f, .71f, MeanBass);
            Sparkle = Mathf.InverseLerp(.19f, .408f, MeanAir);
            Contrast = Mathf.InverseLerp(.105f, .33f, high - low);
            low = Mathf.Min(low, high - .16f);

            // 前后各平滑一次，消除单向跟随的滞后。远景不会逐个复制鼓点。
            float blend = 1f - Mathf.Exp(-1f / (stepsPerMs * 740f));
            Phrase last = default;
            for (int i = 0; i < frames.Length; ++i)
            {
                if (--budget == 0)
                {
                    budget = chunk;
                    yield return null;
                }
                var v = frames[i];
                float gate = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.08f, .43f, v.Reach));
                float local = Mathf.InverseLerp(low, high, v.Reach);
                v.Reach = gate * (.10f + .59f * local + .22f * v.Bass + .09f * v.Air);
                v.Bass *= gate;
                v.Air *= gate;
                last = frames[i] = Mix(last, v, blend);
            }
            last = default;
            for (int i = frames.Length - 1; i >= 0; --i)
            {
                if (--budget == 0)
                {
                    budget = chunk;
                    yield return null;
                }
                last = frames[i] = Mix(last, frames[i], blend);
            }
            int center = 0;
            Vector2[] cues = null;
            if (refrain != null)
            {
                cues = new Vector2[frames.Length];
                foreach (var _ in refrain.Find(cues))
                    yield return null;
                refrain = null;
            }
            float strongest = 0;
            int onset = -1;
            int ahead = Mathf.Max(1, Mathf.RoundToInt(stepsPerMs * 1200));
            for (int i = 0; i < frames.Length; ++i)
            {
                if (--budget == 0)
                {
                    budget = chunk;
                    yield return null;
                }
                if (onset < 0 && frames[i].Reach >= .18f)
                    onset = i;
                float diff =
                    frames[Mathf.Min(frames.Length - 1, i + ahead)].Reach
                    - frames[Mathf.Max(0, i - ahead)].Reach;
                frames[i].Rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.10f, .40f, diff));
                if (cues != null)
                {
                    float audibleAmount = Mathf.SmoothStep(
                        0,
                        1,
                        Mathf.InverseLerp(.08f, .42f, frames[i].Reach)
                    );
                    frames[i].Refrain = cues[i].x * audibleAmount;
                    frames[i].Reprise = cues[i].y * audibleAmount;
                }
                float weight = frames[i].Rise * frames[i].Reach;
                if (weight > strongest)
                {
                    center = i;
                    strongest = weight;
                }
            }
            // 略过录音前的留白，比较连续三段的强度变化。先冲后稳和逐步蓄力采用不同的开场倾角。
            // 只在编排完成时读一次，每段最长八秒，短曲按可用长度等分。
            int span = Mathf.Min(Mathf.RoundToInt(8000 * stepsPerMs), (frames.Length - onset) / 3);
            if (onset >= 0 && span > 0)
            {
                float bend = 0f;
                for (int i = onset; i < onset + span; i++)
                    bend +=
                        frames[i].Reach - 2f * frames[i + span].Reach + frames[i + 2 * span].Reach;
                // 平滑压缩极端值，避免强弱反差大的曲子都落在同一端。
                bend /= span;
                OpeningCurve = .5f + .5f * bend / Mathf.Sqrt(.15f * .15f + bend * bend);
            }
            // 取最明显的起势前后各段强弱，形成固定的远景轮廓。
            int stride = Mathf.Max(1, Mathf.RoundToInt(stepsPerMs * 850f));
            int head = Mathf.Clamp(
                center - stride * 4,
                0,
                Mathf.Max(0, frames.Length - stride * silhouette.Length)
            );
            for (int j = 0; j < silhouette.Length; j++)
            {
                var f = frames[Mathf.Min(frames.Length - 1, head + stride * j)];
                silhouette[j] = Mathf.Clamp01(.64f * f.Reach + .24f * f.Air + .12f * f.Rise);
            }
        }

        private static Phrase Mix(Phrase a, Phrase b, float t) =>
            new Phrase
            {
                Reach = a.Reach + (b.Reach - a.Reach) * t,
                Bass = a.Bass + (b.Bass - a.Bass) * t,
                Air = a.Air + (b.Air - a.Air) * t,
                Rise = a.Rise + (b.Rise - a.Rise) * t,
                Refrain = a.Refrain + (b.Refrain - a.Refrain) * t,
                Reprise = a.Reprise + (b.Reprise - a.Reprise) * t,
            };

        internal Phrase At(double ms)
        {
            if (!Ready || !(ms >= 0) || ms * stepsPerMs >= frames.Length)
                return default;
            float pos = Mathf.Max(0, (float)ms * stepsPerMs - .5f);
            int i = (int)pos;
            return Mix(frames[i], frames[Mathf.Min(i + 1, frames.Length - 1)], pos - i);
        }

        // 只读谱面时钟，不创建影子判定。滑条路径相对起点，往返的奇偶改变方向。
        internal static Motion Gesture(Beatmap map, double ms)
        {
            var notes = map?.HitObjects;
            if (notes == null || notes.Count == 0)
                return default;
            int lo = 0,
                hi = notes.Count;
            while (lo < hi)
            {
                int i = (lo + hi) / 2;
                if (notes[i].StartTime <= ms)
                    lo = i + 1;
                else
                    hi = i;
            }
            if (lo == 0)
                return default;
            var note = notes[lo - 1];
            var slider = note as SliderObject;
            double stop = slider != null ? slider.EndTime : note.EndTime;
            if (!(stop > ms) || double.IsInfinity(stop))
                return default;
            float body = Mathf.SmoothStep(
                0,
                1,
                Mathf.Clamp01((float)Math.Min(ms - note.StartTime, stop - ms) / 190f)
            );
            if (note is SpinnerObject)
                return new Motion { Spin = body };
            if (slider == null || slider.PathPoints == null || slider.PathPoints.Count < 2)
                return default;
            double t =
                (ms - note.StartTime) / (stop - note.StartTime) * Math.Max(1, slider.SpanCount);
            float p = (float)(1 - Math.Abs(t % 2 - 1));
            // 侧灯只取走势，限制极长曲线的逐帧代价。
            float index = p * (slider.PathPoints.Count - 1);
            int a = Mathf.Min((int)index, slider.PathPoints.Count - 2);
            float x =
                slider.Position.x
                + Mathf.Lerp(slider.PathPoints[a].x, slider.PathPoints[a + 1].x, index - a);
            if (float.IsNaN(x))
                return default;
            return new Motion
            {
                Slide = body,
                Pan = body * Mathf.Clamp((x - 256f) / 256f, -1f, 1f),
            };
        }
    }
}
