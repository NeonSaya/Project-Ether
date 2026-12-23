using System;
using Lasp;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace OsuVR
{
    /// <summary>只保留 LASP 2.1.8 的频谱内核。独立程序集不引用桌面采集设备，一体机也能读同一份 PCM。</summary>
    internal sealed class StageChroma : IDisposable
    {
        private const int Width = 512;
        private readonly int stride;
        private readonly float binHz;
        private readonly float[] pitches = new float[12];
        private readonly float[] amplitude = new float[Width / 2];
        private FftBuffer fft;
        private NativeArray<float> pcm;

        public int Window => Width * stride;

        public StageChroma(int frequency)
        {
            stride = Mathf.Clamp(Mathf.RoundToInt(frequency / 6000f), 1, 32);
            // Window 已经按源采样点计入了降采样步长。
            binHz = (float)frequency / Window;
        }

        public void Dispose()
        {
            fft?.Dispose();
            fft = null;
            if (pcm.IsCreated)
                pcm.Dispose();
        }

        // 由调用方选能量较大的声道，避免反相立体声混成静音。降采样前作分组均值。
        public float3x4 Read(float[] samples, int channels, int channel)
        {
            if (fft == null)
            {
                fft = new FftBuffer(Width);
                pcm = new NativeArray<float>(
                    Width,
                    Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory
                );
            }
            int p = (samples.Length / channels - Window) / 2 * channels + channel;
            for (int i = 0; i < Width; i++)
            {
                float sum = 0;
                for (int j = 0; j < stride; j++, p += channels)
                    sum += samples[p];
                pcm[i] = sum / stride;
            }
            fft.Push(new NativeSlice<float>(pcm));
            fft.Analyze(-96f, 0f);
            var spectrum = fft.Spectrum;
            int lo = Mathf.Clamp(Mathf.CeilToInt(153f / binHz), 2, amplitude.Length - 2);
            int hi = Mathf.Min(amplitude.Length - 2, Mathf.FloorToInt(2460f / binHz));
            float peak = 0;
            for (int i = lo - 1; i <= hi + 1; i++)
                peak = Mathf.Max(peak, amplitude[i] = spectrum[i]);
            if (!(peak > .18f))
                return default;

            // 在对数幅度的局部峰上作抛物线插值，折叠八度。忽略离最强峰超过约 30 dB 的底噪。
            Array.Clear(pitches, 0, pitches.Length);
            for (int i = lo; i <= hi; i++)
            {
                float a = amplitude[i - 1],
                    b = amplitude[i],
                    c = amplitude[i + 1];
                if (b < peak - .31f || b < a || b <= c)
                    continue;
                float f = (i + .5f * (c - a) / Mathf.Max(1e-6f, 2f * b - a - c)) * binHz;
                float note = 69f + 12f * math.log2(f / 440f);
                int key = Mathf.FloorToInt(note);
                float t = note - key;
                float w = 1f + (b - peak) / .31f;
                pitches[key % 12] += w * w * (1f - t);
                pitches[(key + 1) % 12] += w * w * t;
            }
            var x = new float3(pitches[0], pitches[1], pitches[2]);
            var y = new float3(pitches[3], pitches[4], pitches[5]);
            var z = new float3(pitches[6], pitches[7], pitches[8]);
            var u = new float3(pitches[9], pitches[10], pitches[11]);
            float mean = math.csum(x + y + z + u) / 12f;
            x -= mean;
            y -= mean;
            z -= mean;
            u -= mean;
            float norm = math.csum(x * x + y * y + z * z + u * u);
            return norm > 1e-5f ? new float3x4(x, y, z, u) * math.rsqrt(norm) : default;
        }
    }
}
