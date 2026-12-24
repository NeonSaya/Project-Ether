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
            scan,
            low,
            body,
            high,
            lead;
        private bool active;
        internal float Theme => theme.x;
        internal float Reprise => reprise.x;
        internal float Scan => scan.x;
        internal Vector4 Spread => new(low.x, body.x, high.x, 0f);
        internal float FloorLevel { get; private set; } = 1f;
        internal float NearLevel { get; private set; } = 1f;
        internal float FarLevel { get; private set; } = 1f;
        internal float WingLevel { get; private set; } = 1f;

        internal float PairLevel(int pair) =>
            pair switch
            {
                NearArcPair => NearLevel,
                FarArcPair => FarLevel,
                1 => FloorLevel,
                _ => WingLevel,
            };

        internal void Advance(
            in StageLightingSystem.StageResponse r,
            in StageProfile style,
            bool reset,
            float delta
        )
        {
            if (!style.Active || !r.OnStage)
            {
                active = false;
                theme = reprise = scan = low = body = high = lead = default;
                FloorLevel = NearLevel = FarLevel = WingLevel = 1f;
                return;
            }
            bool entering = !active;
            bool snap = entering || reset || delta > .32f;
            if (r.IsPaused && !snap)
                return;
            active = true;
            float dt = r.IsPaused ? 0f : Mathf.Max(0, delta);
            // 整个灯组共用同一组子步。长帧或 DT 下也不会一帧越过收束过程。
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 90f), 1, 12);
            float stepTime = dt / steps;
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
            var bands = ReadBands(r, Scan);
            // 没有重复段也能从低音、亮音与乐句起势决定主光。首遍留在近弧，重现时送往远弧。
            float answer =
                .74f * (bands.high - bands.low)
                + .56f * (Scan - .5f)
                + .32f * r.Music.Rise
                + .24f * (.5f - (r.Score?.OpeningCurve ?? .5f));
            float direction = Mathf.Lerp(answer, -.82f, Theme) + 1.84f * Reprise;
            lead = Step(lead, Mathf.Clamp(direction, -1f, 1f), 4.4f);
            float mix = r.Arrangement * (style.Soft ? .62f : 1f);
            FloorLevel = 1f + mix * (.32f * (bands.low - bands.high) - .1f * lead.x);
            NearLevel = 1f - mix * (.30f * lead.x + .06f * (1f - bands.lift));
            FarLevel = 1f + mix * (.36f * lead.x - .20f * (1f - bands.lift));
            WingLevel = 1f + mix * (.21f * lead.x + .14f * (bands.lift - .5f));

            if (!style.Scenery || (entering && r.Score == null))
                low = body = high = default;
            else
            {
                // 低音推近层，亮音带起后层，最远处留给乐句的回归。柔光及密集段收窄行程。
                float amount =
                    travel
                    * (
                        style.Tier == 0 ? .5f
                        : style.Tier == 1 ? .74f
                        : 1f
                    );
                float attack = 1.65f * (1f - r.Arrangement);
                body = Step(
                    body,
                    amount * (.82f * bands.lift + .18f * r.Music.Rise),
                    3.6f + attack
                );
                // 一体机低档整体呼吸，中档分两层，高档以上分三层。PC 各档均为完整演出。
                low =
                    style.Tier == 0
                        ? body
                        : Step(low, amount * (.54f * bands.lift + .46f * bands.low), 4.7f + attack);
                high =
                    style.Tier < 2
                        ? body
                        : Step(
                            high,
                            amount * (.47f * bands.lift + .32f * bands.high + .21f * Reprise),
                            3.1f + attack
                        );
            }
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
                float range = Mathf.Min(1f, PairLevel(j));
                target = .5f + (Mathf.Clamp01(target) - .5f) * travel * range;
                heads[i] = Step(heads[i], target, ease);
            }

            (float x, float v) Step((float x, float v) state, float goal, float speed)
            {
                if (snap)
                    return (goal, 0);
                if (stepTime <= 0)
                    return state;
                for (int k = 0; k < steps; k++)
                    state = CdsTween.Step(state, goal, speed, stepTime);
                return state;
            }
        }

        private static (float low, float lift, float high) ReadBands(
            in StageLightingSystem.StageResponse r,
            float scan
        )
        {
            float bass = 0f,
                lift = 0f,
                air = 0f;
            if (r.Score != null)
            {
                bass = Mathf.Clamp01(.5f + 2.5f * (r.Music.Bass - r.Score.MeanBass));
                air = Mathf.Clamp01(.5f + 3.8f * (r.Music.Air - r.Score.MeanAir));
                lift = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.17f, .85f, r.Music.Reach));
            }
            // 长曲预读期间用现有平滑频谱，随开场灯阵的淡出同时交给整曲编排。
            if (r.InGameplay && r.Arrangement < 1f)
            {
                // 实时窄带值远小于整曲的相对强度。保留零点并压缩峰值，不用固定底光冒充鼓点。
                float power = .43f * r.Low + .35f * r.Mid + .22f * r.High;
                float live = Mathf.Sqrt(power / (power + .10f));
                bass = Mathf.Lerp(r.Low / (r.Low + .04f), bass, r.Arrangement);
                air = Mathf.Lerp(r.High / (r.High + .04f), air, r.Arrangement);
                lift = Mathf.Lerp(live * (.8f + .2f * scan), lift, r.Arrangement);
            }
            return (bass, lift, air);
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
