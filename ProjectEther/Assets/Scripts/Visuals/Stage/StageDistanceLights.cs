using System.Collections.Generic;
using UnityEngine;
using static OsuVR.SpectrumStageGeometry;

namespace OsuVR
{
    /// <summary>远景与原有灯架取同一张色表。曲目决定骨架，音乐驱动各层在预留行程内展开。</summary>
    internal sealed class StageDistanceLights
    {
        private const float OpeningLevel = .42f;
        private readonly LightBank distant;
        private readonly LightBank opening;
        private readonly bool guided;
        private readonly List<Vector3> vertices = new(3200);
        private readonly List<Vector4> travel = new(3200);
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
                // Unity 6 首次校验图材质时会沿用原着色器的队列基数，手动固定在透明舞台层。
                if (Material.HasProperty("_QueueControl"))
                    Material.SetFloat("_QueueControl", 1f);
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
                // 弱段保留少量轮廓，静音和强拍都不额外抬亮。
                level += .24f * Mathf.SmoothStep(0f, 1f, r.Music.Reach * 5f) * (1f - r.Music.Reach);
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
            {
                material.SetVector("_WingSpread", motion.Spread);
                material.SetVector(
                    "_WingCue",
                    new Vector4(Mathf.Min(1.14f, gain), motion.Theme, motion.Reprise, motion.Scan)
                );
            }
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
            travel.Clear();
            Vector2 extent = default;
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
            float bend = score?.OpeningCurve ?? .5f;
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
                    // 横向只可向外，低端不越过舞台地平线。建模时连同完全展开的范围一起计入剔除。
                    float low =
                        group == 0 ? .78f - .28f * u
                        : group == 1 ? .25f * (1f - u)
                        : 0f;
                    float high =
                        group == 2 ? .51f + .33f * u
                        : group == 1 ? .28f * u
                        : 0f;
                    Endpoint P(float a, float b, float z, float dx = 0f, float dy = 0f)
                    {
                        float move = Mathf.Max(0, dx) * z;
                        float rise = Mathf.Max(-b, dy) * z;
                        extent.x = Mathf.Max(extent.x, move);
                        extent.y = Mathf.Max(extent.y, Mathf.Abs(rise));
                        return new Endpoint(
                            new Vector3(side * a * z, 2.46f + b * z, z),
                            new Vector4(side * move, rise, low, high)
                        );
                    }

                    if (air > .58f && bass < .69f)
                    {
                        // 高音用悬灯。蓄力较长的引子沿外侧斜展，轻快开场则俯垂在高处。
                        float lean =
                            (.022f + .64f * bend + .08f * Mathf.Abs(harmony.x)) * (.7f + .61f * u);
                        float stagger =
                            group == 1 ? -.024f
                            : group == 0 ? .032f
                            : .106f;
                        float y =
                            .166f
                            + .11f * s
                            + .218f * peak
                            + .14f * Mathf.Lerp(s, 1f - s, bend)
                            + stagger;
                        // 沿斜灯自身错开灯头，保留灯列之间的暗隙。
                        float anchor = x + lean * stagger;
                        float drop = .105f + .094f * peak;
                        float reach = .024f + .035f * s;
                        var tip = P(anchor, y, depth, reach, -drop);
                        float length = .28f + .65f * (1f - .16f * group) * (.38f + .62f * peak);
                        var top = P(
                            anchor + lean * length,
                            y + length,
                            depth + 4f,
                            .115f + .13f * u,
                            .046f * contour
                        );
                        Line(tip, top, width, slot, group == 1 ? .92f : .70f);
                        Line(
                            tip,
                            Endpoint.Lerp(tip, top, (.026f + .026f * contour) / length),
                            width,
                            offset + Crown + band,
                            1f
                        );
                        if (tier >= 2 && group == 1)
                            Line(
                                P(anchor - .012f, y - .035f, depth, reach, -drop),
                                P(anchor + .012f, y - .035f, depth, reach, -drop),
                                width * .69f,
                                slot,
                                .66f
                            );
                    }
                    else if (bass > .63f)
                    {
                        // 低频灯列的近端落在弧外，按声压向侧上方送出。副线沿同一方向移动。
                        float y = .044f + .81f * u;
                        float stagger =
                            group == 1 ? 0f
                            : group == 0 ? .065f
                            : .132f;
                        float start =
                            edge + .038f + (.15f + .14f * bend) * s + .09f * contour + stagger;
                        float slope =
                            .015f + contrast * .14f + .08f * Mathf.Abs(harmony.y) + .23f * bend;
                        float span = .26f + peak * .54f - .64f * stagger;
                        // 同组共用倾角，错位沿光轴计算，展开后各灯仍按原来的次序排列。
                        Endpoint Ray(float t, float z, float shift = 0f) =>
                            P(
                                start + t,
                                y + slope * (t + stagger) + shift,
                                z,
                                .024f + .38f * t,
                                slope * (.024f + .38f * t) + .021f * u + (.052f + .12f * u) * t
                            );
                        var tip = Ray(0, depth);
                        var end = Ray(span, depth + 6);
                        Line(tip, end, width, slot, group == 1 ? 1f : .68f);
                        Line(
                            tip,
                            Endpoint.Lerp(tip, end, .05f / span),
                            width * 1.04f,
                            offset + Wing + band,
                            1f
                        );
                        if (tier >= 1 && group == 1)
                            Line(
                                Ray(.12f, depth, .012f),
                                Ray(span + .21f, depth + 4, .012f),
                                width * .70f,
                                slot,
                                .54f
                            );
                    }
                    else
                    {
                        // 扇形远灯保留固定的支点，只有灯梢抬高，亮尖与灯身始终共线。
                        float flare =
                            .04f
                            + .43f * contrast
                            + .25f * bass
                            + .17f * Mathf.Abs(harmony.x)
                            + .35f * bend;
                        float angle = flare * (.36f + .71f * u);
                        h *= .78f + .2f * contour + .13f * group;
                        float top = foot + h;
                        float spread = h * (.18f + .19f * u);
                        float rise = h * (.21f - .13f * u);
                        var root = P(x, foot, depth);
                        var end = P(x + angle * h, top, depth + 5, spread, rise);
                        Line(root, end, width, slot, .91f);
                        Line(
                            Endpoint.Lerp(root, end, 1f - .03f / h),
                            end,
                            width * 1.02f,
                            offset + Crown + band,
                            1f
                        );
                        if (tier >= 1 && (j & 1) == 0)
                            Line(
                                P(x + .011f, foot + .06f, depth),
                                P(x + .011f + angle * h, top + .06f, depth + 5, spread, rise),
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
            if (guided)
                mesh.SetUVs(1, travel);
            mesh.SetTriangles(triangles, 0);
            var bounds = mesh.bounds;
            bounds.Expand(new Vector3(2f * extent.x, 2f * extent.y, 0f));
            mesh.bounds = bounds;
        }

        private readonly struct Endpoint
        {
            internal readonly Vector3 Position;
            internal readonly Vector4 Travel;

            internal Endpoint(Vector3 position, Vector4 travel)
            {
                Position = position;
                Travel = travel;
            }

            internal static Endpoint Lerp(in Endpoint a, in Endpoint b, float t) =>
                new Endpoint(
                    Vector3.Lerp(a.Position, b.Position, t),
                    Vector4.Lerp(a.Travel, b.Travel, t)
                );
        }

        private void Line(in Endpoint start, in Endpoint end, float width, int slot, float power)
        {
            var a = start.Position;
            var b = end.Position;
            var axis = Vector3.Cross(b - a, (a + b) * .5f - Vector3.up * 2.46f).normalized;
            float channel = (slot + .5f) / PaletteWidth;
            // 片元已能连续求出亮度时只保留两边和中心。回退材质仍需两列辅助顶点插值。
            int columns = guided ? 3 : 5;
            for (int j = 0; j < 4; j++)
            {
                float t =
                    j == 0 ? 0
                    : j == 1 ? .16f
                    : j == 2 ? .74f
                    : 1f;
                var p = Vector3.Lerp(a, b, t);
                var shift = Vector4.Lerp(start.Travel, end.Travel, t);
                for (int k = -2; k <= 2; k += guided ? 2 : 1)
                {
                    float extent = Mathf.Abs(k) == 2 ? k * 2.65f : k * .61f;
                    int index = vertices.Count;
                    vertices.Add(p + axis * (extent * width * p.z));
                    if (guided)
                    {
                        travel.Add(shift);
                        uv.Add(new Vector4(channel, power, t, extent));
                    }
                    else
                    {
                        float strength =
                            j == 0 || j == 3 || Mathf.Abs(k) == 2 ? 0f
                            : k == 0 ? 1f
                            : .68f;
                        uv.Add(
                            new Vector4(
                                channel,
                                (.5f + 13f * strength * power) / PaletteHeight,
                                0,
                                0
                            )
                        );
                    }
                    if (j == 0 || k == -2)
                        continue;
                    triangles.Add(index - columns - 1);
                    triangles.Add(index - columns);
                    triangles.Add(index);
                    triangles.Add(index);
                    triangles.Add(index - 1);
                    triangles.Add(index - columns - 1);
                }
            }
        }
    }
}
