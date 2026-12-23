using UnityEngine;
using static OsuVR.SpectrumStageGeometry;

namespace OsuVR
{
    /// <summary>同一局的色相起点保持不变。双侧灯、星尘和底色各取同一光谱中的一段。</summary>
    internal readonly struct StageTones
    {
        internal readonly Color Left,
            Right,
            Air;

        internal bool Active => Air.a > 0f;

        internal Color Side(int index) => index == 0 ? Left : Right;

        private StageTones(Color left, Color right, Color air)
        {
            Left = left;
            Right = right;
            Air = air;
        }

        // 同一录音持续使用相同的色系。保留开局色差，副色随乐句和谱师的分组色缓慢变化。
        internal StageTones Arrange(StageScore score, float amount, float reach)
        {
            if (score == null || amount <= 0)
                return this;
            float warmth = Mathf.SmoothStep(0, 1, score.Sparkle * .7f + score.Contrast * .3f);
            float depth = score.Weight;
            float hue = Mathf.Clamp(
                .488f + .228f * depth + .026f * reach + score.Harmony.x * .084f,
                .442f,
                .75f
            );
            var left = Color.HSVToRGB(hue, .57f + .21f * depth, 1f);
            float warmHue = .736f + .387f * warmth + .08f * (1f - depth) + score.Harmony.y * .085f;
            var right = Color.HSVToRGB(
                Mathf.Repeat(Mathf.Clamp(warmHue, .735f, 1.14f), 1f),
                .51f + .14f * score.Contrast,
                1
            );
            var mist = Color.Lerp(left, right, .40f + .20f * reach);
            return new StageTones(
                Color.Lerp(Left, left, .83f * amount),
                Color.Lerp(Right, right, .85f * amount),
                Color.Lerp(Air, mist, .66f * amount)
            );
        }

        internal StageTones(float seed, float seconds, float phrase)
        {
            float phase = seed * 2f * Mathf.PI;
            float drift =
                Mathf.Sin(phase + seconds * .17f) * .026f
                + Mathf.Sin((phrase + seed) * 2f * Mathf.PI) * .012f;
            // 一分钟走完一圈，少量混入原有冷色。各分区保持色差，不做连续全景变色。
            var spectrum = Color.HSVToRGB(Mathf.Repeat(seed + seconds / 60f, 1f), .72f, 1f);
            Left = Color.Lerp(
                Color.HSVToRGB(.538f + .069f * Mathf.Sin(phase) + drift, .84f, 1f),
                spectrum,
                .12f
            );
            Right = Color.Lerp(
                Color.HSVToRGB(.863f + .094f * Mathf.Cos(phase) - drift, .68f, 1f),
                spectrum,
                .12f
            );
            Air = Color.Lerp(
                Color.HSVToRGB(.69f + .079f * Mathf.Sin(phase + .84f) + drift, .69f, 1f),
                spectrum,
                .21f
            );
        }
    }

    /// <summary>束光、实体灯和喷口按实际灯位取色。只在本侧主色附近分色，避免逐拍跳色。</summary>
    internal sealed class StageBeamPalette
    {
        // 与 SpectrumStageGeometry 的灯位次序相同。内束靠近幕布，外束在台面两端。
        private static readonly float[] Spread = { -.053f, .034f, -.089f, .08f, -.009f };
        private readonly Color[] colors = new Color[Spread.Length * 2];
        private readonly Color[] bands = new Color[Zones * 2];
        internal bool Active { get; private set; }

        internal void Update(Color left, Color right, bool active, bool soft, float reach)
        {
            Active = active;
            if (!active)
                return;
            float spread = soft ? .62f : .9f + .1f * reach;
            for (int side = 0; side < 2; side++)
            {
                Color.RGBToHSV(
                    side == 0 ? left : right,
                    out float hue,
                    out float saturation,
                    out float value
                );
                for (int i = 0; i < Spread.Length; i++)
                {
                    float offset = Spread[i] * spread * (side == 0 ? 1 : -1);
                    float depth = i == 0 ? .75f : (i == 3 ? .91f : 1f);
                    colors[2 * i + side] = Color.HSVToRGB(
                        Mathf.Repeat(hue + offset, 1f),
                        Mathf.Clamp(saturation * depth + .145f, .36f, .85f),
                        value
                    );
                }

                // 从本侧外灯过渡到远弧。相邻灯槽略微错开，固定在灯位上，不随拍点轮换。
                const int outerPair = 2;
                for (int zone = 0; zone < Zones; zone++)
                {
                    float t = .06f + .88f * zone / (Zones - 1) + ((zone & 1) == 0 ? -.022f : .022f);
                    bands[2 * zone + side] = Color.Lerp(
                        colors[2 * outerPair + side],
                        colors[2 * FarArcPair + side],
                        t
                    );
                }
            }
        }

        // 近弧和远弧反向取色，保留原来乐句、击打和幕布控制的明暗层次。
        internal void TintZone(int slot, ref Color left, ref Color right)
        {
            int zone = (slot - Rail) % Zones;
            if ((slot >= Wing && slot < Crown) || slot >= Horizon)
                zone = Zones - 1 - zone;
            left = Mix(left, bands[2 * zone]);
            right = Mix(right, bands[2 * zone + 1]);

            static Color Mix(Color source, Color accent)
            {
                var tint = Color.Lerp(source, accent, .48f);
                tint *= source.maxColorComponent / Mathf.Max(.001f, tint.maxColorComponent);
                tint.a = source.a;
                return tint;
            }
        }

        internal Color Get(int side, int pair, Color fallback) =>
            Active ? colors[2 * pair + side] : fallback;
    }
}
