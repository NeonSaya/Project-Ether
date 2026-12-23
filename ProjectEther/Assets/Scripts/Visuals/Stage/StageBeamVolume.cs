using System.Collections.Generic;
using UnityEngine;
using static OsuVR.SpectrumStageGeometry;

namespace OsuVR
{
    /// <summary>所有局部散射体共用一个网格。光路来自真实灯口，双眼分别在锥体内部求光程。</summary>
    internal sealed class StageBeamVolume
    {
        private const int Sides = 8;
        private const int Ring = Sides * 2;
        private readonly Mesh mesh;
        private readonly Renderer surface;
        private readonly List<Vector3> vertices = new(FanCount * Ring);
        private readonly List<Vector4> sources = new(FanCount * Ring);
        private readonly List<Vector4> ends = new(FanCount * Ring);
        private readonly List<Color> colors = new(FanCount * Ring);
        private readonly List<int> triangles = new(FanCount * (Sides - 1) * 12);
        private readonly int[] slots = new int[FanCount];
        private int previousCount;
        private int count;
        private float divergence;

        internal int Mask { get; private set; }

        internal StageBeamVolume(MeshFilter filter)
        {
            mesh = filter.sharedMesh;
            surface = filter.GetComponent<Renderer>();
            mesh.MarkDynamic();
            Hide();
        }

        internal void Hide()
        {
            Mask = 0;
            if (surface != null)
                surface.enabled = false;
        }

        internal void Begin(
            in StageProfile profile,
            in StageLightingSystem.StageResponse r,
            StageChoreography motion
        )
        {
            if (!profile.Active || !r.InGameplay || profile.Tier < 2)
            {
                if (Mask != 0)
                    Hide();
                return;
            }
            // 一体机高档只给近弧一对，超高档再加远弧。PC 的五对灯均有独立光程。
            Mask =
                !profile.Standalone ? AllPairs
                : profile.Tier == 3 ? ArcMask
                : 1 << NearArcPair;
            count = 0;
            vertices.Clear();
            sources.Clear();
            ends.Clear();
            divergence = .030f + .018f * r.Music.Bass * r.Arrangement + .016f * motion.Reprise;
            if (profile.Soft)
                divergence *= .79f;
        }

        internal void Add(Vector3 origin, Vector3 axis, int slot, Vector3[] section)
        {
            slots[count++] = slot;
            var end = origin + axis;
            float r0 = origin.z * .011f;
            float r1 = Mathf.Min(.48f, r0 + axis.magnitude * divergence);
            Vector4 a = new(origin.x, origin.y, origin.z, r0);
            Vector4 b = new(end.x, end.y, end.z, r1);
            // 八边形外接真实圆锥，留出像素边界，避免头动时出现多边形切边。
            for (int i = 0; i < Ring; i++)
            {
                var rim = section[i % Sides * 2] * 1.083f;
                var p = i < Sides ? origin + rim * r0 : end + rim * r1;
                p.y = Mathf.Max(origin.y, p.y);
                vertices.Add(p);
                sources.Add(a);
                ends.Add(b);
            }
        }

        internal void Draw(
            Color32[] palette,
            in StageLightingSystem.StageResponse r,
            StageChoreography motion
        )
        {
            if (Mask == 0)
                return;
            bool rebuild = previousCount != count;
            if (rebuild)
            {
                mesh.Clear();
                triangles.Clear();
                for (int i = 0; i < count; i++)
                    Hull(i * Ring);
                previousCount = count;
            }
            colors.Clear();
            float intensity =
                (
                    1.28f
                    + .45f * r.Music.Air * r.Arrangement
                    + .22f * motion.Theme
                    + .66f * motion.Reprise
                ) * (1f - .38f * r.Activity);
            for (int i = 0; i < count; i++)
            {
                // 色阶已含侧灯的实时音量、击打、柔光与幕布避让。递送同一束的线性光强。
                Color color = palette[slots[i] + PaletteWidth * (RampRows - 1)];
                color = color.linear * intensity;
                color.a = r.AnimationTime * .73f + slots[i] * .89f;
                for (int j = 0; j < Ring; j++)
                    colors.Add(color);
            }
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, sources);
            mesh.SetUVs(1, ends);
            mesh.SetColors(colors);
            if (rebuild)
            {
                mesh.SetTriangles(triangles, 0, false);
                mesh.bounds = new Bounds(new Vector3(0, 32, 22), new Vector3(170, 80, 80));
            }
            surface.enabled = true;
        }

        private void Hull(int start)
        {
            for (int i = 0; i < Sides; i++)
            {
                int a = start + i,
                    b = start + (i + 1) % Sides;
                Face(a, b, a + Sides);
                Face(b, b + Sides, a + Sides);
                if (i > 0 && i < Sides - 1)
                {
                    Face(start, b, a);
                    Face(start + Sides, a + Sides, b + Sides);
                }
            }
        }

        private void Face(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }
    }
}
