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
            public float Retreat;
        }

        private readonly Ripple[] ripples = new Ripple[4];
        private int next;
        private bool retreating;

        internal void Reset()
        {
            Body = Whistle = Clap = Finish = Tick = 0f;
            System.Array.Clear(ripples, 0, ripples.Length);
            next = 0;
            retreating = false;
        }

        internal void Advance(in AudioManager.HitLevels hit, float dt)
        {
            Body = Decay(hit.Normal, Body, 10.5f * dt);
            Whistle = Decay(hit.Whistle, Whistle, 4.8f * dt);
            Clap = Decay(hit.Clap, Clap, 8f * dt);
            Finish = Decay(hit.Finish, Finish, 3.6f * dt);
            Tick = Decay(hit.Tick, Tick, 13f * dt);
            retreating = false;
            for (int i = 0; i < ripples.Length; i++)
            {
                ripples[i].Age += dt;
                if (ripples[i].Retreat > 0f && ripples[i].Age * 2.65f < 1.24f)
                    retreating = true;
            }

            float level = Strength(hit);
            if (level <= 0f)
                return;

            ripples[next] = new Ripple { Level = level };
            next = (next + 1) % ripples.Length;
        }

        private static float Strength(in AudioManager.HitLevels hit)
        {
            float level = Mathf.Max(hit.Normal * .62f, hit.Clap);
            return Mathf.Max(level, Mathf.Max(hit.Finish, .7f * hit.Whistle));
        }

        // 只在落点所在的一侧标记本帧亮纹。对侧保留的弱回声不触发退让，居中或两侧同强时各记一份。
        internal static void MarkHit(
            StageHitLights left,
            StageHitLights right,
            in AudioManager.HitFrame hits
        )
        {
            float l = Strength(hits.Left);
            float r = Strength(hits.Right);
            if (l > .08f && l >= r)
                left.MarkRetreat();
            if (r > .08f && r >= l)
                right.MarkRetreat();
        }

        private void MarkRetreat()
        {
            int i = (next + ripples.Length - 1) % ripples.Length;
            if (ripples[i].Level <= .08f || ripples[i].Age != 0f)
                return;
            ripples[i].Retreat = Mathf.Clamp01(ripples[i].Level * 2f);
            retreating = true;
        }

        // 只撤掉退让，原有亮纹照常保留。
        internal void ClearRetreat()
        {
            if (!retreating)
                return;
            for (int i = 0; i < ripples.Length; i++)
                ripples[i].Retreat = 0f;
            retreating = false;
        }

        internal bool Retreating => retreating;

        // 亮纹两侧的肩部退让。峰芯保持为零，多条亮纹取最大值，不叠加。
        internal float RetreatAt(float t)
        {
            if (!retreating)
                return 0f;
            float dip = 0f,
                core = 0f;
            for (int i = 0; i < ripples.Length; i++)
            {
                var pulse = ripples[i];
                float u = pulse.Age * 2.65f;
                if (pulse.Level <= 0f || u >= 1.24f)
                    continue;
                float d = Mathf.Abs(u - t);
                core = Mathf.Max(core, 1f - Ramp(.06f, .18f, d));
                if (pulse.Retreat <= 0f)
                    continue;
                float life = Ramp(0f, .12f, u) * (1f - Ramp(.9f, 1.24f, u));
                dip = Mathf.Max(dip, (1f - Ramp(.22f, .36f, d)) * life * pulse.Retreat);
            }
            return dip * (1f - core);
        }

        private static float Ramp(float from, float to, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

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
