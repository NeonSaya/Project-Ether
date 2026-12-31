using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OsuVR
{
    /// <summary>把 Blender 的增量细节层合为一个网格，换档时才读顶点。每层只存右半边。</summary>
    internal sealed class StagePanelMesh
    {
        private readonly List<Vector3> positions = new();
        private readonly List<Vector2> uv = new();
        private readonly List<int> indices = new();
        private readonly List<Vector2> shifts = new();
        private readonly List<int> partIndices = new();
        private readonly List<Vector3> partVertices = new();
        private readonly List<Vector2> partUV = new();
        private readonly int[] samples = new int[SpectrumStageGeometry.SocketCount / 2];
        private readonly SortedList<float, Vector3> nearArc = new(112);
        private readonly SortedList<float, Vector3> farArc = new(112);
        internal Vector3 Lens { get; private set; }

        // 用灯芯的通道坐标沿真实模型插值，档位变动和幕布形变都不依赖另一套手填坐标。
        internal Vector3 Aim(bool far, float turn)
        {
            var arc = (far ? farArc : nearArc).Values;
            float t = far ? Mathf.Lerp(.449f, .589f, turn) : Mathf.Lerp(.453f, .617f, turn);
            float f = t * (arc.Count - 1);
            int lower = (int)f;
            return Vector3.Lerp(arc[lower], arc[lower + 1], f - lower);
        }

        internal bool Assemble(
            Mesh target,
            Mesh[] layers,
            int tier,
            float proximity,
            Vector3[] sockets = null
        ) => AssemblePanels(target, layers, tier, proximity, sockets, null);

        internal bool AssembleFrame(
            Mesh target,
            Mesh[] layers,
            int tier,
            float proximity,
            Mesh additionalShell
        ) => AssemblePanels(target, layers, tier, proximity, null, additionalShell);

        private bool AssemblePanels(
            Mesh target,
            Mesh[] layers,
            int tier,
            float proximity,
            Vector3[] sockets,
            Mesh additionalShell
        )
        {
            bool illuminated = sockets != null;
            int lensCount = 0;
            if (illuminated)
            {
                System.Array.Clear(samples, 0, samples.Length);
                System.Array.Clear(sockets, 0, sockets.Length);
                nearArc.Clear();
                farArc.Clear();
                Lens = Vector3.zero;
            }
            positions.Clear();
            uv.Clear();
            indices.Clear();
            int halfVertices = 0,
                halfIndices = 0;
            for (int i = 0; i <= tier; i++)
            {
                var m = layers[i];
                if (m == null || !m.isReadable || !m.HasVertexAttribute(VertexAttribute.TexCoord1))
                    return false;
                halfVertices += m.vertexCount;
                halfIndices += (int)m.GetIndexCount(0);
            }
            positions.Capacity = Mathf.Max(positions.Capacity, 2 * halfVertices);
            uv.Capacity = Mathf.Max(uv.Capacity, 2 * halfVertices);
            indices.Capacity = Mathf.Max(indices.Capacity, 2 * halfIndices);
            for (int i = 0; i <= tier; i++)
            {
                var m = layers[i];
                int start = positions.Count;
                m.GetVertices(partVertices);
                m.GetUVs(0, partUV);
                m.GetUVs(1, shifts);
                m.GetTriangles(partIndices, 0);
                if (partVertices.Count != partUV.Count || partVertices.Count != shifts.Count)
                    return false;
                for (int j = 0; j < partVertices.Count; j++)
                {
                    // FBX 导入时绕竖轴转了半圈。第二套 UV 是近幕布位置相对默认位置的米数 / 32。
                    var p = partVertices[j];
                    var d = shifts[j] * (32f * proximity);
                    var position = new Vector3(-p.x + d.x, p.y + d.y, -p.z);
                    positions.Add(position);
                    var coord = partUV[j];
                    uv.Add(new Vector2(coord.x * .5f + (illuminated ? .5f : 0f), coord.y * .5f));
                    if (!illuminated)
                        continue;
                    // 喷口取自模型内标定的发光面，换档和移动幕布后仍与装配体对齐。
                    int channel = Mathf.FloorToInt(
                        coord.x * (SpectrumStageGeometry.PaletteWidth / 2)
                    );
                    int socket = channel - SpectrumStageGeometry.NearPort;
                    if (i == 0 && channel == SpectrumStageGeometry.Wing + 3 && coord.y > .9f)
                    {
                        Lens += position;
                        lensCount++;
                    }
                    if (
                        i == 0
                        && channel >= SpectrumStageGeometry.Crown
                        && channel < SpectrumStageGeometry.Deck
                        && coord.y > .86f
                    )
                    {
                        uv[uv.Count - 1] = SpectrumRail.ArcUV(
                            coord.x * (SpectrumStageGeometry.PaletteWidth / 2) - .5f
                        );
                        var track = channel < SpectrumStageGeometry.Horizon ? nearArc : farArc;
                        if (!track.TryGetValue(coord.x, out var v) || position.z < v.z)
                            track[coord.x] = position;
                    }
                    // 只取灯芯。光晕、压圈与装饰灯不参与计算，切换细节等级不会让光源偏移。
                    if ((uint)socket < samples.Length && coord.y > .7f)
                    {
                        sockets[socket * 2 + 1] += position;
                        samples[socket]++;
                    }
                }
                for (int j = 0; j < partIndices.Count; j++)
                    indices.Add(start + partIndices[j]);
            }
            // 另一侧的光源读取色表左半边。反向绕序保证内外表面和侧移时的遮挡一致。
            for (int i = 0; i < halfVertices; i++)
            {
                var p = positions[i];
                positions.Add(new Vector3(-p.x, p.y, p.z));
                var coord = uv[i];
                uv.Add(
                    coord.y > .5f
                        ? new Vector2(coord.x, coord.y - 1f / SpectrumStageGeometry.PaletteHeight)
                        : new Vector2(coord.x - (illuminated ? .5f : 0f), coord.y)
                );
            }
            for (int i = halfIndices - 1; i >= 0; i--)
                indices.Add(indices[i] + halfVertices);
            if (illuminated)
            {
                if (nearArc.Count < 2 || farArc.Count < 2 || lensCount == 0)
                    return false;
                Lens /= lensCount;
                int pairs = SpectrumStageGeometry.FirstFan / 2 + tier + 2;
                for (int i = 0; i < pairs; i++)
                {
                    if (samples[i] == 0)
                        return false;
                    var p = sockets[i * 2 + 1] /= samples[i];
                    sockets[i * 2] = new Vector3(-p.x, p.y, p.z);
                }
            }
            // 新弧翼已含双侧和最终色表坐标，只附加一次，也不参与上面的锚点扫描。
            if (additionalShell != null)
                AppendOverture(additionalShell, proximity);
            WriteMesh(target);
            if (!illuminated)
                target.RecalculateNormals();
            return true;
        }

        internal void AssembleOvertureLights(Mesh target, Mesh mesh, float proximity)
        {
            positions.Clear();
            uv.Clear();
            indices.Clear();
            AppendOverture(mesh, proximity);
            WriteMesh(target);
        }

        private void AppendOverture(Mesh mesh, float proximity)
        {
            mesh.GetVertices(partVertices);
            mesh.GetUVs(0, partUV);
            mesh.GetUVs(1, shifts);
            mesh.GetTriangles(partIndices, 0);
            int start = positions.Count;
            for (int i = 0; i < partVertices.Count; i++)
            {
                var p = partVertices[i];
                var d = shifts[i] * (32f * proximity);
                positions.Add(new Vector3(-p.x + d.x, p.y + d.y, -p.z));
                uv.Add(partUV[i]);
            }
            for (int i = 0; i < partIndices.Count; i++)
                indices.Add(start + partIndices[i]);
        }

        private void WriteMesh(Mesh target)
        {
            target.Clear();
            target.indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            target.SetVertices(positions);
            target.SetUVs(0, uv);
            target.SetTriangles(indices, 0);
        }
    }
}
