using UnityEngine;
using static OsuVR.SpectrumStageGeometry;

namespace OsuVR
{
    /// <summary>共用原有频谱坐标。低频在直线灯槽中，内外弧分别显示实时峰值与余辉。</summary>
    internal sealed class SpectrumRail
    {
        internal const int Count = 128;
        internal const float Height = .023f;
        internal const float Spacing = .06f;
        private const float Stretch = 6f;
        private const float Angle = 15f;
        private static readonly Vector3 Origin = new Vector3(3.5f, 0f, 3.5f);
        private static readonly Vector3 Step =
            Quaternion.Euler(0, Angle, 0) * Vector3.forward * (Spacing * Stretch);
        private const int ArcStart = 13;
        private const int DeckRow = RampRows + 4;
        private const int DeckRows = 6;
        private static readonly byte[] DeckAlpha = BuildDeckAlpha();
        private readonly Color[] tints = new Color[PaletteWidth];
        private readonly float[] samples = new float[Count];
        private readonly float[] energy = new float[Count];
        private readonly float[] afterglow = new float[Count];

        internal static Vector3 Point(int i) => Origin + Step * i;

        internal static float Progress(float z) =>
            Mathf.Clamp01((z - Origin.z) / (Step.z * (Count - 1)));

        internal static void Place(Transform rail, Transform parent, int side)
        {
            rail.SetParent(parent, false);
            rail.localPosition = new Vector3(side * Origin.x, Origin.y, Origin.z);
            rail.localRotation = Quaternion.Euler(0, side * Angle, 0);
            rail.localScale = new Vector3(1, 1, Stretch);
        }

        internal static Vector2 ArcUV(float channel)
        {
            bool far = channel >= Horizon;
            float t = (channel - (far ? Horizon : Crown)) / (Zones - 1);
            // 先写右侧，镜像时退回一行。
            return new Vector2(
                (Mathf.Lerp(ArcStart, Count - 1, t) + .5f) / PaletteWidth,
                (RampRows + (far ? 3.5f : 1.5f)) / PaletteHeight
            );
        }

        internal static Vector2 FloorUV(int side, float t, int distance) =>
            new Vector2(
                (t * (Count - 1) + .5f) / PaletteWidth,
                (DeckRow + (side > 0 ? DeckRows : 0) + distance + .5f) / PaletteHeight
            );

        // 两侧沿用同一条纵深渐隐曲线。只有颜色随音乐变化，透明度由灯槽位置决定。
        private static byte[] BuildDeckAlpha()
        {
            float[] coverage = { 1f, .67f, .3f, .12f, .034f, 0f };
            var alpha = new byte[Count * DeckRows];
            for (int i = 0; i < Count; i++)
            {
                float u = i / (Count - 1f);
                float fade =
                    1f - .974f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.04f, .31f, u));
                fade *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .022f, u));
                for (int d = 0; d < DeckRows; d++)
                    alpha[i * DeckRows + d] = (byte)Mathf.RoundToInt(coverage[d] * fade * 255f);
            }
            return alpha;
        }

        internal void Advance(EtherealEnvironment spectrum, float delta, bool reset)
        {
            for (int i = 0; i < Count; i++)
                samples[i] = spectrum != null ? spectrum.GetRailEnergy(i, i + 1) : 0f;
            float attack = 1f - Mathf.Exp(-32f * delta);
            float release = 1f - Mathf.Exp(-8f * delta);
            float trail = 1f - Mathf.Exp(-4.6f * delta);
            for (int i = 0; i < Count; i++)
            {
                float target = (
                    .5f * samples[i]
                    + .25f * (samples[Mathf.Max(0, i - 1)] + samples[Mathf.Min(i + 1, Count - 1)])
                );
                // 邻频只柔化边缘，不再移动灯体。余辉略向高频传递，形成有方向的退光。
                if (reset)
                    energy[i] = afterglow[i] = target;
                else
                {
                    energy[i] = Mathf.Lerp(
                        energy[i],
                        target,
                        target > energy[i] ? attack : release
                    );
                    afterglow[i] = Mathf.Lerp(afterglow[i], energy[Mathf.Max(0, i - 3)], trail);
                }
            }
        }

        internal void Write(Color32[] palette)
        {
            // 相邻采样共用相同的色阶，先把灯芯行转换一次再插值。
            for (int i = 0; i < PaletteWidth; i++)
                tints[i] = palette[(RampRows - 1) * PaletteWidth + i];
            for (int side = 0; side < 2; side++)
            {
                int source = side * (PaletteWidth / 2);
                int near = (RampRows + side) * PaletteWidth;
                int far = near + 2 * PaletteWidth;
                int floor = (DeckRow + side * DeckRows) * PaletteWidth;
                for (int i = 0; i < Count; i++)
                {
                    float u = i / (Count - 1f);
                    float zone = Mathf.Max(0, i - ArcStart) * (Zones - 1f) / (Count - 1 - ArcStart);
                    float current = energy[i];
                    float echo = afterglow[i];
                    float attack = Mathf.Max(0, current - echo);
                    Color a = Sample(source + Crown, zone);
                    Color b = Sample(source + Horizon, zone);
                    // 前环留即时亮峰，后环慢半步。色温随瞬态变冷，饱和度随后恢复。
                    palette[near + i] = Glass(a, .46f + .9f * current, attack * .7f);
                    palette[far + i] = Glass(b, .4f + 1.16f * echo, .27f * echo);
                    Color32 rail = Glass(
                        Sample(source + Rail, u * (Zones - 1)),
                        .62f + .9f * current,
                        .56f * attack
                    );
                    for (int d = 0; d < DeckRows; d++)
                    {
                        rail.a = DeckAlpha[i * DeckRows + d];
                        palette[floor + i + d * PaletteWidth] = rail;
                    }
                }
            }
        }

        private Color Sample(int first, float zone)
        {
            int i = Mathf.Min((int)zone, Zones - 2);
            return Color.Lerp(tints[first + i], tints[first + i + 1], zone - i);
        }

        private static Color32 Glass(Color tint, float strength, float lift)
        {
            var c = Color.Lerp(tint, Color.white * tint.maxColorComponent, lift) * strength;
            c.a = 1f;
            return c;
        }
    }
}
