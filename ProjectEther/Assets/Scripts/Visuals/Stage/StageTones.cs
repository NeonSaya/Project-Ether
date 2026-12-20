using UnityEngine;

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
}
