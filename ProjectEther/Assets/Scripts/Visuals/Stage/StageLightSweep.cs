using System.Collections.Generic;
using UnityEngine;
using static OsuVR.SpectrumStageGeometry;

namespace OsuVR
{
    /// <summary>沿真实灯口投射窄光束。只更新顶点，深度遮挡由场景几何负责。</summary>
    internal sealed class StageLightSweep
    {
        private readonly Mesh mesh;
        private readonly Renderer renderer;
        private readonly List<Vector3> points = new(4800);
        private readonly List<Vector2> uv = new(4800);
        private readonly List<int> triangles = new(24000);
        private int tier = -1;
        private int volumeMask;
        internal StageBeamVolume Volume { get; set; }
        private int vertex;
        private bool building;
        internal readonly Vector3[] Targets = new Vector3[4];
        internal StageChoreography Motion { get; } = new();
        private static readonly float[] Height = { 0, .045f, .16f, .36f, .62f, .85f, 1f };
        private static readonly Vector2[] Circle = CreateCircle();
        private readonly Vector3[] section = new Vector3[Circle.Length];

        private static Vector2[] CreateCircle()
        {
            var samples = new Vector2[16];
            for (int i = 0; i < samples.Length; i++)
            {
                float a = 2f * Mathf.PI * i / samples.Length;
                samples[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }
            return samples;
        }

        internal StageLightSweep(MeshFilter target)
        {
            mesh = target.sharedMesh;
            mesh.MarkDynamic();
            renderer = target.GetComponent<Renderer>();
            renderer.enabled = false;
        }

        internal void Hide()
        {
            Volume?.Hide();
            if (renderer != null)
                renderer.enabled = false;
        }

        internal void Apply(
            int quality,
            float offset,
            float phase,
            float kiai,
            Vector3 eye,
            Vector3[] sockets,
            StagePanelMesh mounts
        )
        {
            int mask = Volume?.Mask ?? 0;
            building = tier != quality || mask != volumeMask;
            volumeMask = mask;
            if (building)
            {
                points.Clear();
                uv.Clear();
                triangles.Clear();
                mesh.Clear();
                tier = quality;
            }
            vertex = 0;
            for (int side = -1; side <= 1; side += 2)
            {
                Trace(side);
                int index = side > 0 ? 1 : 0;
                for (int j = 0; j < tier + 2; j++)
                {
                    var start = sockets[FirstFan + j * 2 + index];
                    start.y += .008f;
                    float channel = Fan + j + index * (PaletteWidth / 2);
                    float turn = Motion.Turn(j, index, phase);
                    bool aimed = j == NearArcPair || j == FarArcPair;
                    Vector3 axis;
                    if (aimed)
                    {
                        var end = mounts.Aim(j == FarArcPair, turn);
                        end.x *= side;
                        Targets[(j == FarArcPair ? 2 : 0) + index] = end;
                        // 末端收在受光面前，最后一段由真实照到灯架的高光接上。
                        axis = end - start;
                        axis = Motion.StopAtFrame(axis);
                    }
                    else
                    {
                        float slope =
                            j == 1 ? .05f
                            : j == 2 ? .49f
                            : .35f;
                        float dx =
                            Mathf.Lerp(
                                .625f + .412f * offset - Mathf.Abs(start.x) / start.z,
                                slope,
                                .1f + .9f * turn
                            )
                            + kiai * (.07f + j * .049f);
                        axis =
                            new Vector3(side * dx, .84f + .17f * turn, j == 1 ? -.145f : 0f)
                            * start.z;
                    }
                    var tangent = Vector3.Cross(axis, start - eye).normalized;
                    var normal = Vector3.Cross(axis.normalized, tangent);
                    // 每束只旋转一次截面，沿轴的各层与外圈散射共用这些方向。
                    for (int k = 0; k < Circle.Length; k += tier >= 2 ? 1 : 2)
                        section[k] = Circle[k].x * tangent + Circle[k].y * normal;
                    Cone(start, axis, channel, aimed, false);
                    if ((volumeMask & (1 << j)) != 0)
                        Volume.Add(start, axis, (int)channel, section);
                    else if (tier > 0)
                        Cone(start, axis, channel, aimed, true);
                    Reflection(start, axis, channel, eye, offset);
                }
            }
            mesh.SetVertices(points);
            if (building)
            {
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(triangles, 0, false);
                mesh.bounds = new Bounds(new Vector3(0, 32, 22), new Vector3(170, 80, 80));
            }
            renderer.enabled = true;
        }

        // 两层闭合截面。沿视线的弦长决定散射强度，中心比外圈窄，反面也参与叠色。
        private void Cone(Vector3 start, Vector3 axis, float slot, bool aimed, bool scatter)
        {
            int count = tier >= 2 && !scatter ? 16 : 8;
            // 以灯口纵深补偿远近。保留很小的发散角，低分辨率下稍放宽线芯，避免头动时断线。
            float radius =
                start.z
                * (
                    scatter ? .0049f
                    : tier == 0 ? .0024f
                    : .00168f
                );
            float spread = axis.magnitude * (scatter ? .0082f : .00095f);
            for (int i = 0; i < Height.Length; i++)
            {
                float t = Height[i];
                var middle = start + axis * t;
                float width = radius + spread * t;
                float fade = 0f;
                if (building)
                    fade =
                        (1f - (aimed ? .29f : .54f) * t)
                        * (
                            1f
                            - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(aimed ? .81f : .58f, 1f, t))
                        );
                for (int j = 0; j < count; j++)
                {
                    int k = j * (Circle.Length / count);
                    var p = middle + width * section[k];
                    p.y = Mathf.Max(start.y, p.y);
                    // 掠射时光锥远缘会先碰到灯架，整个截面都要收在前表面以内。
                    if (aimed && p.z > start.z + axis.z)
                        p = Vector3.Lerp(start, p, axis.z / (p.z - start.z));
                    if (building)
                    {
                        float weight = Mathf.Abs(Circle[k].y) * fade * (scatter ? .305f : .792f);
                        Add(p, slot, .03125f + weight);
                        if (i > 0)
                            Link(count, j == 0 ? vertex + count - 1 : vertex - 1);
                    }
                    else
                        points[vertex] = p;
                    vertex++;
                }
            }
        }

        // 将每段光路在 Y=0 的虚像投回台面。倾斜、侧移与下蹲会改变反光方向。
        private void Reflection(Vector3 start, Vector3 axis, float slot, Vector3 eye, float offset)
        {
            float depth = Mathf.Max(.25f, eye.y - start.y);
            float length = Mathf.Min(1.58f, depth * .7f);
            var delta = axis * (length / axis.y);
            delta.y = -length;
            var sideways = Vector3.Cross(start + delta - eye, Vector3.up).normalized;
            for (int i = 0; i < Height.Length; i++)
            {
                float t = Height[i];
                var center = Vector3.Lerp(eye, start + delta * t, depth / (depth + length * t));
                center.y = start.y;
                for (int j = -4; j <= 4; j++)
                {
                    int k = Mathf.Abs(j);
                    float width = k switch
                    {
                        4 => .026f,
                        3 => .012f,
                        2 => .0052f,
                        1 => .0019f,
                        _ => 0f,
                    };
                    var p =
                        center + sideways * ((j < 0 ? -width : width) * start.z * (.9f + .94f * t));
                    float edge =
                        Mathf.Max(3.68f + .268f * (p.z - 3.5f), .564f * p.z + .37f)
                        + .412f * offset * p.z;
                    p.x = Mathf.Sign(start.x) * Mathf.Max(edge + .13f, Mathf.Abs(p.x));
                    if (building)
                    {
                        float w = k switch
                        {
                            4 => 0f,
                            3 => .19f,
                            2 => .295f,
                            1 => .47f,
                            _ => .65f,
                        };
                        Add(p, slot, .03125f + w * (1f - t));
                        if (i > 0 && j > -4)
                            Link(9);
                    }
                    else
                        points[vertex] = p;
                    vertex++;
                }
            }
        }

        private void Add(Vector3 p, float slot, float v)
        {
            points.Add(p);
            uv.Add(new Vector2((slot + .5f) / PaletteWidth, v * .5f));
        }

        private void Link(int row, int previous = -1)
        {
            if (previous < 0)
                previous = vertex - 1;
            triangles.Add(previous - row);
            triangles.Add(previous);
            triangles.Add(vertex - row);
            triangles.Add(vertex - row);
            triangles.Add(previous);
            triangles.Add(vertex);
        }

        // 保留两条外撇 15 度的基准线。第一排传递低频亮峰，远段在幕布之前渐隐。
        private void Trace(int side)
        {
            const int steps = 24;
            const int stride = 11;
            if (!building)
            {
                vertex += (steps + 1) * stride;
                return;
            }
            var along = SpectrumRail.Point(SpectrumRail.Count - 1) - SpectrumRail.Point(0);
            var across = Vector3.Cross(Vector3.up, along).normalized;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Vector3 p = SpectrumRail.Point(0) + along * t;
                p.y = SpectrumRail.Height;
                for (int k = -5; k <= 5; k++)
                {
                    int n = Mathf.Abs(k);
                    float w = n switch
                    {
                        5 => .097f,
                        4 => .048f,
                        3 => .022f,
                        2 => .0105f,
                        1 => .0048f,
                        _ => 0f,
                    };
                    var v = p + across * ((k < 0 ? -w : w) * (1f + .031f * p.z));
                    v.x *= side;
                    points.Add(v);
                    uv.Add(SpectrumRail.FloorUV(side, t, n));
                    if (i > 0 && k > -5)
                        Link(stride);
                    vertex++;
                }
            }
        }
    }
}
