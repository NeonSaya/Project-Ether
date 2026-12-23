using Klak.Math;
using UnityEngine;
using static OsuVR.SpectrumStageGeometry;

namespace OsuVR
{
    /// <summary>近弧、远弧和地灯共用一套转向。按音乐时间推进阻尼，跳时直接落到目标姿态。</summary>
    internal sealed class StageChoreography
    {
        private readonly (float x, float v)[] heads = new (float, float)[FanCount];
        private (float x, float v) theme,
            reprise,
            scan;
        private bool active;
        internal float Theme => theme.x;
        internal float Reprise => reprise.x;
        internal float Scan => scan.x;

        internal void Advance(
            in StageLightingSystem.StageResponse r,
            in StageProfile style,
            bool reset,
            float delta
        )
        {
            if (!style.Active || !r.InGameplay)
            {
                active = false;
                theme = reprise = scan = default;
                return;
            }
            bool snap = !active || reset || delta > .32f;
            if (r.IsPaused && !snap)
                return;
            active = true;
            float dt = r.IsPaused ? 0f : Mathf.Max(0, delta);
            float ease = style.Soft ? 5.5f : 8.5f;
            float phrase = r.Arrangement * r.Music.Refrain;
            float returnLevel = r.Arrangement * r.Music.Reprise;
            // 轻声的复现保留主色和收束，展开幅度留给有力度的那一遍。
            returnLevel *=
                .38f + .62f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.27f, .70f, r.Music.Reach));
            theme = Step(theme, phrase, 4.6f);
            reprise = Step(reprise, returnLevel, 4.2f);

            float air = r.Score?.Sparkle ?? .5f;
            float bass = r.Score?.Weight ?? .5f;
            float contrast = r.Score?.Contrast ?? .5f;
            float travel = (style.Soft ? .44f : 1f) * (1f - .23f * r.Activity);
            float phase = r.PhrasePhase + .051f * r.Motion.Pan;
            scan = Step(scan, .5f - .5f * Mathf.Cos(phase * 2f * Mathf.PI), style.Soft ? 3.2f : 6f);
            for (int i = 0; i < heads.Length; i++)
            {
                int j = i / 2;
                float side = (i & 1) == 0 ? -1f : 1f;
                float wave = phase + side * (.025f + .095f * air) - j * (.045f + .068f * contrast);
                float drift = .5f + .43f * Mathf.Sin(wave * 2f * Mathf.PI);
                // 同一主题先将两侧灯收向近弧，旋律回来时让相邻灯沿相反方向展开。
                float focus = .43f + .13f * Mathf.Sin((phase + .12f * j) * 2f * Mathf.PI);
                float split = (j & 1) == 0 ? 1f : -1f;
                float sweep =
                    .5f - .5f * Mathf.Cos((phase - .065f * j + side * .027f) * 2f * Mathf.PI);
                float fan = .5f + split * (.11f + sweep * (.26f + .10f * bass));
                float target = Mathf.Lerp(Mathf.Lerp(drift, focus, Theme), fan, Reprise);
                target += .12f * r.Music.Rise * r.Arrangement * split + .05f * r.Motion.Spin * side;
                target = .5f + (Mathf.Clamp01(target) - .5f) * travel;
                heads[i] = Step(heads[i], target, ease);
            }

            (float x, float v) Step((float x, float v) state, float goal, float speed)
            {
                if (snap)
                    return (goal, 0);
                if (dt <= 0)
                    return state;
                // 在长帧中细分积分，避免因编辑器卡顿或 DT 而一帧跃过收束过程。
                int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 90f), 1, 12);
                for (int k = 0; k < steps; k++)
                    state = CdsTween.Step(state, goal, speed, dt / steps);
                return state;
            }
        }

        internal float Turn(int pair, int side, float phase) =>
            active
                ? heads[pair * 2 + side].x
                : .5f
                    + .5f
                        * Mathf.Sin(
                            (phase - pair * .066f + (side == 0 ? -.093f : .093f)) * 2f * Mathf.PI
                        );

        // 沿整条光轴缩短，实体灯、光芯和散射区共线。基础舞台沿用旧光程。
        internal Vector3 StopAtFrame(Vector3 axis) =>
            active && axis.z > .59f ? axis * (1f - .59f / axis.z) : axis - Vector3.forward * .59f;

        internal float Deck(int side, float phase) =>
            active
                ? (heads[NearArcPair * 2 + side].x + heads[FarArcPair * 2 + side].x - 1f)
                : Mathf.Sin((phase + (side == 0 ? -.074f : .074f)) * 2f * Mathf.PI);
    }
}
