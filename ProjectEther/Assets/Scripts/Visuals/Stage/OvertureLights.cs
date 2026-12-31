using System;
using UnityEngine;

namespace OsuVR
{
    /// <summary>十四枚弧翼的快芯与慢棱。只读舞台响应，按调用方传入的谱面时间推进。</summary>
    internal sealed class OvertureLights
    {
        private const int Width = 32;
        private const int Rows = 16;
        private const int WingsPerSide = 7;
        private const int FrontWings = 4;
        private const int Columns = WingsPerSide * 4;
        private const float CoreLimit = .68f;
        private const float RimLimit = .36f;
        private const float SideLimit = .60f;
        private const float PauseLevel = .26f;
        private const float RepriseEnd = 1.25f;
        private const int Shoulder = 3;

        // 底光偏向中肩和外肩，天顶留白。侧穹渐弱，侧向仍能分辨三枚翼。
        private static readonly float[] BedWeights = { .65f, .78f, .98f, 1f, 1f, .82f, .58f };
        private static readonly float[] PeakWeights = { .88f, 1f, .93f, 1f, 1f, .82f, .64f };
        private static readonly float[] ReleaseAt =
        {
            0f,
            .073f,
            .151f,
            .230f,
            .410f,
            .505f,
            .603f,
        };
        private static readonly float[] EchoDelay = { .16f, .20f, .24f };
        private static readonly int[] BandAt = { 2, 2, 1, 0, 0, 1, 2 };
        private static readonly Vector2[] Ramp = BuildRamp();

        private struct Wing
        {
            internal float Core,
                Rim;
            internal float CoreGlow,
                RimGlow;
            internal float PendingCore,
                PendingRim,
                Delay;
        }

        private readonly Wing[] wings = new Wing[WingsPerSide * 2];
        private readonly Color32[] last = new Color32[Columns];
        private Color32[] palette;
        private Vector3 slowBands;
        private float bassSupport;
        private bool active,
            paused,
            finishing,
            inReprise;
        private float repriseAge,
            repriseLevel,
            curtainPeak;
        private float leftGap,
            rightGap,
            musicGap;

        internal void Reset()
        {
            Array.Clear(wings, 0, wings.Length);
            Array.Clear(last, 0, last.Length);
            active = paused = finishing = inReprise = false;
            slowBands = default;
            bassSupport = 0f;
            repriseAge = RepriseEnd;
            repriseLevel = curtainPeak = leftGap = rightGap = musicGap = 0f;
        }

        internal bool Write(
            Color32[] pixels,
            in StageLightingSystem.StageResponse r,
            in StageProfile style,
            StageChoreography motion,
            StageHitLights left,
            StageHitLights right,
            Color cool,
            Color warm,
            float gain,
            float dt,
            bool reset,
            bool ending,
            float curtain
        )
        {
            if (!style.Active || !style.Scenery)
            {
                Reset();
                return Paint(pixels, 0f);
            }

            // 转场与 OnStage 复位可能同帧发生。保留最后一次计算的两侧颜色，只按黑幕收暗。
            if (ending)
            {
                finishing = true;
                curtainPeak = Mathf.Max(curtainPeak, Mathf.Clamp01(curtain));
                float factor = 1f - Mathf.SmoothStep(0f, 1f, curtainPeak);
                return Paint(pixels, factor * (paused ? PauseLevel : 1f));
            }
            if (!r.OnStage)
            {
                Reset();
                return Paint(pixels, 0f);
            }

            bool snap = reset || !active || finishing || dt > .32f;
            if (snap)
                Reset();
            if (r.IsPaused && !snap)
            {
                paused = true;
                return Paint(pixels, PauseLevel);
            }

            active = true;
            paused = r.IsPaused;
            dt = snap ? 0f : Mathf.Max(0f, dt);
            bool playing = r.InGameplay && !r.IsOpening;
            float arrangement = Mathf.Clamp01(r.Arrangement);
            float rise = arrangement * r.Music.Rise;
            var bands = new Vector3(
                Mathf.Lerp(Live(r.Low), r.Music.Bass, arrangement),
                Mathf.Lerp(
                    Live(.32f * r.Low + .50f * r.Mid + .18f * r.High),
                    r.Music.Reach,
                    arrangement
                ),
                Mathf.Lerp(Live(r.High), r.Music.Air, arrangement)
            );
            float density = Ease(.40f, .66f, r.Activity);
            float clear = Ease(.23f, .42f, gain) * (1f - Ease(.10f, .46f, r.Rest));
            float focus = playing ? clear : 0f;
            float reprise = arrangement * r.Music.Reprise;
            if (snap)
            {
                slowBands = bands;
                bassSupport = bands.x;
                // 定位到已经展开的乐句时，只恢复底光，等待下一次真正的回归。
                inReprise = reprise >= .20f;
            }
            repriseAge = Mathf.Min(RepriseEnd, repriseAge + dt);
            if (reprise < .20f)
                inReprise = false;
            else if (!inReprise && reprise >= .38f && playing)
            {
                inReprise = true;
                if (focus > .30f && repriseAge >= RepriseEnd)
                {
                    repriseAge = 0f;
                    repriseLevel = Mathf.Lerp(.47f, 1f, Ease(.20f, .72f, r.Music.Reach));
                }
            }
            // 休止和低增益黑场撤掉待释放能量，避免画面恢复时补出暗场中的亮点。
            if (focus <= .10f)
            {
                Array.Clear(wings, 0, wings.Length);
                repriseAge = RepriseEnd;
                slowBands = bands;
            }
            else if (dt > 0f)
            {
                AdvancePending(dt);
                musicGap -= dt;
                if (musicGap <= 0f)
                {
                    var onset = bands - slowBands;
                    int band =
                        onset.z > onset.y && onset.z > onset.x ? 2
                        : onset.x > onset.y ? 0
                        : 1;
                    // 预读包络已被平滑，较小的上扬也能起振。实时频谱留更宽的死区。
                    float strength =
                        Ease(
                            Mathf.Lerp(.13f, .055f, arrangement),
                            Mathf.Lerp(.47f, .24f, arrangement),
                            onset[band]
                        ) * (.72f + .28f * bands.y);
                    if (strength > .12f)
                    {
                        musicGap = .27f + .16f * density;
                        int inner = band == 2 ? 1 : 3 - band;
                        int outer = band == 2 ? 0 : inner;
                        Strike(0, inner, strength * focus * (band == 0 ? .61f : .86f));
                        Strike(1, outer, strength * focus * (band == 2 ? .60f : .84f));
                    }
                }
                slowBands = Vector3.Lerp(slowBands, bands, 1f - Mathf.Exp(-3.8f * dt));

                float hits = focus * (1f - .72f * density);
                Accent(0, left, r.Hits.Left, r.Hits.Right, hits, density, dt, ref leftGap);
                Accent(1, right, r.Hits.Right, r.Hits.Left, hits, density, dt, ref rightGap);
            }
            // 肩柱和前两枚侧翼共用缓降的低音支撑，静音后约 1.1 秒落到一成。
            bassSupport = Mathf.Lerp(
                bassSupport,
                bands.x,
                1f - Mathf.Exp(-(bands.x > bassSupport ? 6f : 2.1f) * dt)
            );

            // Rise 放宽慢棱的延音，密集段则缩短。衰减时间取亮度降到约一成的时长。
            float sustain = rise * (1f - .80f * density);
            float releaseScale = Mathf.Lerp(.13f, 1f, focus) * (1f - .22f * density);
            float fallCore = Falloff(dt, .21f * releaseScale);
            Vector3 fallRim = new(
                Falloff(dt, Mathf.Lerp(1.05f, 1.60f, sustain) * releaseScale),
                Falloff(dt, Mathf.Lerp(.70f, 1.48f, sustain) * releaseScale),
                Falloff(dt, Mathf.Lerp(.47f, 1.36f, sustain) * releaseScale)
            );
            float attackCore = 1f - Mathf.Exp(-43f * dt);
            float attackRim = 1f - Mathf.Exp(-11f * dt);
            float spread = Mathf.Lerp(.88f, 1f, motion.Reprise);
            float level = Mathf.Max(0f, gain) * clear * (playing ? 1f : .28f);
            // 静前奏从轮廓慢慢起光。直接进密段的谱面交给当下乐句，跳过前奏也不重放开场。
            float entrance = Mathf.Max(
                Ease(0f, 8f, r.AnimationTime),
                Mathf.Clamp01(2f * r.Activity)
            );
            level *= Mathf.Lerp(.27f, 1f, entrance);
            float presence = Mathf.Lerp(.26f, 1f, Ease(.025f, .32f, bands.y));
            float resolve = repriseLevel * spread * (1f - .27f * density);

            for (int i = 0; i < wings.Length; i++)
            {
                int side = i / WingsPerSide;
                int index = i % WingsPerSide;
                bool front = index < FrontWings;
                int band = BandAt[index];
                ref Wing wing = ref wings[i];
                wing.CoreGlow = Mathf.Lerp(wing.CoreGlow, wing.Core, attackCore);
                wing.RimGlow = Mathf.Lerp(wing.RimGlow, wing.Rim, attackRim);
                wing.Core *= fallCore;
                wing.Rim *= fallRim[band];

                // 只有乐句第一次回归才逐枚展开，每枚在原地起振。
                float age = repriseAge - ReleaseAt[index] - side * .083f;
                float sweepCore = resolve * Ease(0f, .065f, age) * (1f - Ease(.065f, .29f, age));
                float sweepRim = resolve * Ease(.035f, .19f, age) * (1f - Ease(.19f, .54f, age));
                float tone =
                    index == Shoulder ? Mathf.Lerp(bands.x, bassSupport, .55f) : bands[band];
                float bed = front
                    ? (.09f + .27f * tone + .20f * bands.y) * (.46f + .54f * bands.y)
                    : .045f + .24f * bassSupport * bands.y;
                // 提中间调后再乘既有 lightGain；黑场、密段和柔光调节仍能直接收光。
                float baseLight = Lift(bed, front ? .145f : .105f) * BedWeights[index] * presence;
                float rimBed =
                    baseLight
                    * (
                        index >= Shoulder && index <= 5
                            ? .77f + .17f * bassSupport + .12f * sustain
                            : .75f + .20f * sustain
                    );
                float weight = level * (index < 2 ? 1f - .25f * density : 1f);
                float cap = front ? 1f : SideLimit;
                // 乐句、重音与回声共用峰值。由底光向上开一段亮度空间，暗处也能看见起振。
                float coreSignal = Mathf.Max(wing.CoreGlow, sweepCore) * (front ? 1f : .80f);
                float rimSignal = Mathf.Max(wing.RimGlow, sweepRim);
                float core = Mathf.Lerp(
                    baseLight,
                    Mathf.Max(baseLight, PeakWeights[index]),
                    coreSignal
                );
                float rim = Mathf.Lerp(rimBed, Mathf.Max(rimBed, PeakWeights[index]), rimSignal);
                var tint = side == 0 ? cool : warm;
                last[i * 2] = Shade(tint, .12f, CoreLimit * cap * Mathf.Min(1f, core * weight));
                last[i * 2 + 1] = Shade(tint, .035f, RimLimit * cap * Mathf.Min(1f, rim * weight));
            }
            return Paint(pixels, paused ? PauseLevel : 1f);
        }

        private void AdvancePending(float dt)
        {
            for (int i = 0; i < wings.Length; i++)
            {
                ref Wing wing = ref wings[i];
                if (wing.Delay <= 0f)
                    continue;
                wing.Delay -= dt;
                if (wing.Delay > 0f)
                    continue;
                wing.Core = Mathf.Max(wing.Core, wing.PendingCore);
                wing.Rim = Mathf.Max(wing.Rim, wing.PendingRim);
                wing.PendingCore = wing.PendingRim = 0f;
            }
        }

        private void Accent(
            int side,
            StageHitLights hit,
            in AudioManager.HitLevels here,
            in AudioManager.HitLevels there,
            float amount,
            float density,
            float dt,
            ref float gap
        )
        {
            gap -= dt;
            if (gap > 0f)
                return;

            // 现有包络给力度，本帧采样只负责确认起点和落点侧，排除对侧串音和旧包络。
            float whistle =
                here.Whistle >= there.Whistle ? Mathf.Min(hit.Whistle, here.Whistle) : 0f;
            float clap = here.Clap >= there.Clap ? Mathf.Min(hit.Clap, here.Clap) : 0f;
            float finish = here.Finish >= there.Finish ? Mathf.Min(hit.Finish, here.Finish) : 0f;
            float peak = Mathf.Max(whistle, Mathf.Max(clap, finish));
            if (peak <= .25f)
                return;
            int index =
                finish == peak ? 3
                : clap == peak ? 2
                : 1;
            float strength = .94f * amount * Ease(.23f, .79f, peak);
            if (strength <= 0f)
                return;
            gap = Mathf.Lerp(.22f, .41f, density);
            int start = side * WingsPerSide;
            // 地轨先亮。肩柱约 55 毫秒后起振，上方两枚再接 90/150 毫秒的递减棱光。
            Queue(start + Shoulder, .055f, strength, .86f * strength);
            Queue(start + 2, .145f, .23f * strength, .68f * strength);
            Queue(start + 1, .205f, .11f * strength, .46f * strength);
            QueueEcho(start, index, strength);
        }

        private void Strike(int side, int index, float strength)
        {
            int start = side * WingsPerSide;
            ref Wing wing = ref wings[start + index];
            wing.Core = Mathf.Max(wing.Core, strength);
            wing.Rim = Mathf.Max(wing.Rim, .86f * strength);
            ref Wing neighbour = ref wings[start + (index == 0 ? 1 : index - 1)];
            neighbour.Rim = Mathf.Max(neighbour.Rim, .69f * strength);
            QueueEcho(start, index, strength);
        }

        private void QueueEcho(int start, int index, float strength)
        {
            int echoIndex = Mathf.Max(0, index - 1);
            Queue(start + FrontWings + echoIndex, EchoDelay[echoIndex], .63f * strength, strength);
        }

        private void Queue(int index, float delay, float core, float rim)
        {
            ref Wing wing = ref wings[index];
            wing.Delay = wing.Delay <= 0f ? delay : Mathf.Min(wing.Delay, delay);
            wing.PendingCore = Mathf.Max(wing.PendingCore, core);
            wing.PendingRim = Mathf.Max(wing.PendingRim, rim);
        }

        private bool Paint(Color32[] pixels, float factor)
        {
            bool differentBuffer = !ReferenceEquals(palette, pixels);
            bool changed = false;
            for (int col = 0; col < Width; col++)
            {
                var color = col < Columns ? last[col] : default;
                if (factor < 1f)
                    color = ScaleRgb(color, factor);
                color.a = col < Columns ? byte.MaxValue : (byte)0;
                if (!differentBuffer && Same(pixels[col + Width * (Rows - 1)], color))
                    continue;
                for (int row = 0; row < Rows; row++)
                {
                    var shade = ScaleRgb(color, Ramp[row].x);
                    shade.a = col < Columns ? (byte)Ramp[row].y : (byte)0;
                    int i = col + row * Width;
                    if (Same(pixels[i], shade))
                        continue;
                    pixels[i] = shade;
                    changed = true;
                }
            }
            palette = pixels;
            return changed;
        }

        private static Vector2[] BuildRamp()
        {
            var ramp = new Vector2[Rows];
            for (int row = 0; row < Rows; row++)
            {
                float t = Mathf.Min(1f, row / 13.5f);
                ramp[row] = new Vector2(
                    t < .46f ? Mathf.Sqrt(t / .46f) : 1f,
                    Mathf.RoundToInt(t * t * Mathf.Max(.46f, t) * 255f)
                );
            }
            return ramp;
        }

        private static Color32 Shade(Color tint, float silver, float light)
        {
            tint = Color.Lerp(tint, Color.white, silver);
            // 色表向下量化，8 位舍入也不能越过光芯和慢棱的上限。
            return new Color32(
                (byte)(Mathf.Clamp01(tint.r) * light * 255f),
                (byte)(Mathf.Clamp01(tint.g) * light * 255f),
                (byte)(Mathf.Clamp01(tint.b) * light * 255f),
                255
            );
        }

        private static Color32 ScaleRgb(Color32 color, float factor) =>
            new(
                (byte)(color.r * factor),
                (byte)(color.g * factor),
                (byte)(color.b * factor),
                color.a
            );

        private static bool Same(Color32 a, Color32 b) =>
            a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        private static float Live(float band) => band / (band + .085f);

        private static float Lift(float level, float knee) => level / (knee + (1f - knee) * level);

        private static float Ease(float from, float to, float x) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, x));

        private static float Falloff(float dt, float duration) => Mathf.Exp(-2.3f * dt / duration);
    }
}
