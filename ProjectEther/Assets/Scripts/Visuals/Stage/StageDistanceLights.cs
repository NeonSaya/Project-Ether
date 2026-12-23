using System.Collections.Generic;
using UnityEngine;
using static OsuVR.SpectrumStageGeometry;

namespace OsuVR
{
    /// <summary>远景与原有灯架取同一张色表。构形只随曲目、画质和幕布距离改变。</summary>
    internal sealed class StageDistanceLights
    {
        private const float OpeningLevel = .42f;
        private readonly LightBank distant;
        private readonly LightBank opening;
        private readonly bool guided;
        private readonly List<Vector3> vertices = new(3200);
        private readonly List<Vector4> uv = new(3200);
        private readonly List<int> triangles = new(12800);
        private int tier = -1;
        private float proximity;
        private StageScore score;

        private readonly struct LightBank
        {
            internal readonly Mesh Mesh;
            internal readonly Renderer Renderer;
            internal readonly Material Material;

            internal LightBank(MeshFilter filter, Shader program)
            {
                Mesh = filter.sharedMesh;
                Renderer = filter.GetComponent<Renderer>();
                Renderer.enabled = false;
                Material = Renderer.sharedMaterial;
                if (program == null)
                    return;
                var palette = Material.GetTexture("_BaseMap");
                Material.shader = program;
                Material.renderQueue = 2880;
                if (Material.HasProperty("_WingPalette"))
                    Material.SetTexture("_WingPalette", palette);
                else
                {
                    // Unity 6 的 Shader Graph 不会把自定义函数里的纹理列为材质属性。
                    // 两组灯各在创建时绑定一次，后续更新仍共用舞台色表。
                    var block = new MaterialPropertyBlock();
                    block.SetTexture("_WingPalette", palette);
                    Renderer.SetPropertyBlock(block);
                }
            }
        }

        internal StageDistanceLights(MeshFilter distant, MeshFilter opening)
        {
            var program = Resources.Load<Shader>("Stage/StageWings");
            guided = program != null && program.isSupported;
            this.distant = new LightBank(distant, guided ? program : null);
            this.opening = new LightBank(opening, guided ? program : null);
        }

        internal void Hide()
        {
            distant.Renderer.enabled = opening.Renderer.enabled = false;
            score = null;
            tier = -1;
        }

        internal void Apply(
            in StageLightingSystem.StageResponse r,
            in StageProfile style,
            float position,
            StageChoreography motion
        )
        {
            if (!style.Scenery || !r.OnStage)
            {
                if (tier >= 0)
                    Hide();
                return;
            }
            // 预读期间先展开同一套侧翼。沿用乐句混合进度交接，读完后只画歌曲自己的轮廓。
            bool resized = tier != style.Tier || !Mathf.Approximately(proximity, position);
            if (!resized && score == r.Score && r.IsPaused)
                return;
            tier = style.Tier;
            proximity = position;
            float blend = r.Arrangement;
            bool showOpening = blend < 1f;
            if (resized || showOpening != opening.Renderer.enabled)
            {
                if (showOpening)
                    Build(opening, null);
                opening.Renderer.enabled = showOpening;
            }
            if (resized || score != r.Score)
            {
                score = r.Score;
                if (score != null)
                    Build(distant, score);
                distant.Renderer.enabled = score != null;
            }
            float strength = style.Soft ? .64f : 1f;
            if (showOpening)
                Illuminate(opening.Material, OpeningLevel * (1f - blend) * strength, motion);
            if (score != null)
            {
                float level = .13f + .76f * r.Music.Reach + .19f * r.Music.Rise;
                level *= 1f - .19f * motion.Theme + .62f * motion.Reprise;
                // 静音起头的录音也保留入场底光，开播后让它渐退，不削弱开场强拍。
                if (r.AnimationTime < .75f)
                    level = Mathf.Max(
                        level,
                        Mathf.SmoothStep(OpeningLevel, 0f, r.AnimationTime / .75f)
                    );
                Illuminate(distant.Material, blend * level * strength, motion);
            }
        }

        private void Illuminate(Material material, float gain, StageChoreography motion)
        {
            if (guided)
                material.SetVector(
                    "_WingCue",
                    new Vector4(Mathf.Min(1.14f, gain), motion.Theme, motion.Reprise, motion.Scan)
                );
            else
                material.SetColor(
                    "_BaseColor",
                    new Color(1.02f, 1.05f, 1.15f, Mathf.Clamp01(gain))
                );
        }

        private void Build(in LightBank wing, StageScore score)
        {
            var mesh = wing.Mesh;
            vertices.Clear();
            uv.Clear();
            triangles.Clear();

            // 用视角划出读谱区和最靠近玩家时的幕布边界，再将各层固定到世界空间。
            float edge = .585f + .428f * proximity;
            float bass = score?.Weight ?? .5f,
                air = score?.Sparkle ?? .5f,
                contrast = score?.Contrast ?? .5f;
            var harmony = score?.Harmony ?? Vector2.zero;
            if (guided)
                wing.Material.SetVector(
                    "_WingTimbre",
                    new Vector4(air, bass, contrast, (RampRows - .5f) / PaletteHeight)
                );
            int n = 9 + tier * 4;
            for (int side = -1; side <= 1; side += 2)
            {
                int offset = side > 0 ? PaletteWidth / 2 : 0;
                for (int j = 0; j < n; j++)
                {
                    int group = j % 3;
                    float u = (j + .5f + (1 - group) * .26f) / n;
                    float s = .5f - .5f * Mathf.Cos(u * Mathf.PI);
                    int band = Mathf.FloorToInt(u * Zones);
                    float contour = score?.Contour(band) ?? .5f;
                    float depth = 40f - 11f * u + 8f * contrast + group * 7f;
                    float peak =
                        .5f + .5f * Mathf.Sin((1.35f + air * 1.7f) * u * Mathf.PI + bass * 2.1f);
                    peak = Mathf.Lerp(peak, contour, .43f);
                    float x = edge + .014f + 1.04f * u + .23f * s;
                    float foot = .004f + .052f * s;
                    float h = .31f + peak * (.24f + .36f * bass) + .22f * air;
                    int slot = offset + (group == 1 ? Crown : Horizon) + band;
                    float width = (.00125f + .00032f * peak) * (group == 1 ? 1f : .77f);
                    Vector3 P(float a, float b, float z) =>
                        new Vector3(side * a * z, 2.46f + b * z, z);
                    if (air > .58f && bass < .69f)
                    {
                        // 明亮音色用悬弦，长短相间的灯芯沿外弧向两翼落下。
                        float y =
                            .08f
                            + (.22f + .14f * contrast) * s
                            + .21f * peak
                            + group * (.035f + .06f * contour);
                        var tip = P(x, y, depth);
                        float ceiling =
                            y + .23f + .68f * (1f - .16f * group) * (.38f + .62f * peak);
                        float lean = .14f * Mathf.Abs(harmony.x) * (.48f + .52f * contour);
                        var top = P(x + lean, ceiling, depth + 4);
                        Line(tip, top, width, slot, group == 1 ? .92f : .70f);
                        Line(
                            tip,
                            Vector3.Lerp(tip, top, (.026f + .026f * contour) / (ceiling - y)),
                            width,
                            offset + Crown + band,
                            1f
                        );
                        if (tier >= 2 && group == 1)
                            Line(
                                P(x - .012f, y - .035f, depth),
                                P(x + .012f, y - .035f, depth),
                                width * .69f,
                                slot,
                                .66f
                            );
                    }
                    else if (bass > .63f)
                    {
                        // 低频突出的歌曲采用分段的掠射灯，从地平线逐级向外展开。
                        float y = .036f + .86f * u;
                        float start = edge + .038f + .26f * s + .115f * contour;
                        float slope = .015f + contrast * .21f + .12f * Mathf.Abs(harmony.y);
                        float span = .26f + peak * .54f;
                        Line(
                            P(start, y, depth),
                            P(start + span, y + slope * span, depth + 6),
                            width,
                            slot,
                            .9f
                        );
                        Line(
                            P(start, y, depth),
                            P(start + .05f, y + slope * .05f, depth + .3f),
                            width * 1.04f,
                            offset + Wing + band,
                            1f
                        );
                        if (tier >= 1 && (j & 1) == 0)
                            Line(
                                P(start + .1f, y + .012f + slope * .1f, depth),
                                P(
                                    start + span + .36f,
                                    y + .012f + slope * (span + .36f),
                                    depth + 4f
                                ),
                                width * .76f,
                                slot,
                                .62f
                            );
                    }
                    else
                    {
                        // 声音越舒展，侧翼越接近平行的高挑灯列。冲击较强时张成低角度扇面。
                        float flare =
                            .04f + .66f * contrast + .29f * bass + .18f * Mathf.Abs(harmony.x);
                        float angle = flare * (.36f + .71f * u);
                        h *= .78f + .2f * contour + .13f * group;
                        float top = foot + h;
                        Line(
                            P(x, foot, depth),
                            P(x + angle * h, top, depth + 5),
                            width,
                            slot,
                            .91f
                        );
                        Line(
                            P(x + angle * (h - .03f), top - .03f, depth + 5),
                            P(x + angle * h, top, depth + 5),
                            width * 1.02f,
                            offset + Crown + band,
                            1f
                        );
                        if (tier >= 1 && (j & 1) == 0)
                            Line(
                                P(x + .011f, foot + .06f, depth),
                                P(x + .011f + angle * h, top + .06f, depth + 5),
                                width * .84f,
                                slot,
                                .54f
                            );
                    }
                    // 两道错层的短光线接到侧台外缘，避免悬空灯柱切进台面。
                    if (tier > 0 && j % 3 == 0)
                        Line(
                            P(x, .014f, depth),
                            P(x + .3f, .014f, depth),
                            .0014f,
                            offset + Rail + band,
                            .82f
                        );
                }
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
        }

        private void Line(Vector3 a, Vector3 b, float width, int slot, float power)
        {
            var axis = Vector3.Cross(b - a, (a + b) * .5f - Vector3.up * 2.46f).normalized;
            float channel = (slot + .5f) / PaletteWidth;
            for (int j = 0; j < 4; j++)
            {
                float t =
                    j == 0 ? 0
                    : j == 1 ? .16f
                    : j == 2 ? .74f
                    : 1f;
                var p = Vector3.Lerp(a, b, t);
                for (int k = -2; k <= 2; k++)
                {
                    float extent = Mathf.Abs(k) == 2 ? k * 2.65f : k * .61f;
                    float strength =
                        k == 0 ? 1f
                        : Mathf.Abs(k) == 1 ? .68f
                        : 0f;
                    if (j == 0 || j == 3)
                        strength = 0;
                    int index = vertices.Count;
                    vertices.Add(p + axis * (extent * width * p.z));
                    uv.Add(
                        guided
                            ? new Vector4(channel, power, t, extent)
                            : new Vector4(
                                channel,
                                (.5f + 13f * strength * power) / PaletteHeight,
                                0,
                                0
                            )
                    );
                    if (j == 0 || k == -2)
                        continue;
                    triangles.Add(index - 6);
                    triangles.Add(index - 5);
                    triangles.Add(index);
                    triangles.Add(index);
                    triangles.Add(index - 1);
                    triangles.Add(index - 6);
                }
            }
        }
    }
}
