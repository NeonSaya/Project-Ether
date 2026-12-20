using UnityEngine;
using static OsuVR.AtriumModel;

namespace OsuVR
{
    /// <summary>与实时投光同轴的细束及外围散射。按换档或切页后的灯口重建，合入原有灯槽批次。</summary>
    internal static class AtriumBeams
    {
        private static readonly float[] Along = { 0, .045f, .19f, .55f, .835f, 1f };
        private const int Sides = 12;

        internal static void Build(AtriumModel model, int quality, Mesh mesh)
        {
            mesh.Clear();
            if (quality < 2)
                return;
            int columns = (quality - 1) * 4;
            var vertices = new Vector3[columns * Sides * Along.Length];
            var uv = new Vector2[vertices.Length];
            var indices = new int[columns * Sides * (Along.Length - 1) * 6];
            int index = 0,
                vertex = 0;
            for (int side = 0; side < 2; side++)
            {
                for (int beam = 0; beam < quality - 1; beam++)
                {
                    var start = model.Socket(Near + beam, side);
                    start.y += .013f;
                    var axis = model.Socket(Shoulder + beam, side) - start;
                    var u = Vector3.Cross(axis, Vector3.up * 2.46f - start).normalized;
                    var v = Vector3.Cross(axis.normalized, u);
                    // 锥体在金属内沿前收束，余下的亮度由真实受光面承担。
                    axis -= axis.normalized * .92f;
                    for (int halo = 0; halo < 2; halo++)
                    {
                        for (int i = 0; i < Along.Length; i++)
                        {
                            float t = Along[i];
                            float radius = halo == 0 ? .0135f + .029f * t : .061f + .248f * t;
                            float strength = (1f - .37f * t) * (halo == 0 ? .778f : .294f);
                            if (i == Along.Length - 1)
                                strength = 0;
                            for (int j = 0; j < Sides; j++)
                            {
                                float angle = j * (2 * Mathf.PI / Sides);
                                float s = Mathf.Sin(angle);
                                var p = start + axis * t + radius * (u * Mathf.Cos(angle) + v * s);
                                p.y = Mathf.Max(p.y, start.y);
                                vertices[vertex] = p;
                                uv[vertex] = new Vector2(
                                    (48.5f + beam + side * (Columns / 2)) / Columns,
                                    (.5f + strength * Mathf.Abs(s) * (Rows - 1)) / Rows
                                );
                                if (i > 0)
                                {
                                    int next = j + 1 == Sides ? vertex + 1 - Sides : vertex + 1;
                                    indices[index++] = vertex - Sides;
                                    indices[index++] = next - Sides;
                                    indices[index++] = vertex;
                                    indices[index++] = vertex;
                                    indices[index++] = next - Sides;
                                    indices[index++] = next;
                                }
                                vertex++;
                            }
                        }
                    }
                }
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = indices;
        }
    }
}
