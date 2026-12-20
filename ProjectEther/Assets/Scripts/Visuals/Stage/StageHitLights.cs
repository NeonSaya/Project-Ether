using UnityEngine;

namespace OsuVR
{
    /// <summary>单侧灯组的击打响应。包络按谱面时间衰减，连打取峰值，避免回声叠亮。</summary>
    internal sealed class StageHitLights
    {
        internal float Body { get; private set; }
        internal float Whistle { get; private set; }
        internal float Clap { get; private set; }
        internal float Finish { get; private set; }
        internal float Tick { get; private set; }

        private struct Ripple
        {
            public float Age;
            public float Level;
        }

        private readonly Ripple[] ripples = new Ripple[4];
        private int next;

        internal void Reset()
        {
            Body = Whistle = Clap = Finish = Tick = 0f;
            System.Array.Clear(ripples, 0, ripples.Length);
            next = 0;
        }

        internal void Advance(in AudioManager.HitLevels hit, float dt)
        {
            Body = Decay(hit.Normal, Body, 10.5f * dt);
            Whistle = Decay(hit.Whistle, Whistle, 4.8f * dt);
            Clap = Decay(hit.Clap, Clap, 8f * dt);
            Finish = Decay(hit.Finish, Finish, 3.6f * dt);
            Tick = Decay(hit.Tick, Tick, 13f * dt);
            for (int i = 0; i < ripples.Length; i++)
                ripples[i].Age += dt;

            float level = Mathf.Max(hit.Normal * .62f, hit.Clap);
            level = Mathf.Max(level, Mathf.Max(hit.Finish, .7f * hit.Whistle));
            if (level <= 0f)
                return;

            ripples[next] = new Ripple { Level = level };
            next = (next + 1) % ripples.Length;
        }

        private static float Decay(float hit, float previous, float falloff)
        {
            return previous < .0001f ? hit : Mathf.Max(hit, previous * Mathf.Exp(-falloff));
        }

        internal float At(float t)
        {
            float wave = 0f;
            for (int i = 0; i < ripples.Length; i++)
            {
                // 380 毫秒内从近端灯槽向拱架送出一小段亮纹，前缘和尾部都软收口。
                var pulse = ripples[i];
                float u = pulse.Age * 2.65f;
                if (pulse.Level <= 0f || u >= 1.24f)
                    continue;
                float d = Mathf.Clamp01(1f - Mathf.Abs(u - t) * 4.15f);
                wave = Mathf.Max(wave, d * d * (3f - 2f * d) * pulse.Level);
            }
            return wave;
        }
    }
}
