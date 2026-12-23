using UnityEngine;

namespace OsuVR
{
    /// <summary>星幕固定在世界坐标，视差留给近处的灯架和粒子。球面接缝在玩家身后。</summary>
    internal static class EtherSky
    {
        // 地面由近处的暗镜面渐隐到天际，在背面或侧方也没有方形网格的断边。
        internal static Mesh CreateGlass()
        {
            const int n = 64;
            var vertices = new Vector3[1 + 2 * n];
            var uv = new Vector2[vertices.Length];
            var indices = new int[9 * n];
            int p = 0;
            for (int i = 0; i < n; i++)
            {
                var a = i * (Mathf.PI * 2f / n);
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                int u = 1 + i,
                    v = 1 + (i + 1) % n;
                vertices[u] = d * 61f;
                vertices[u + n] = d * 181f;
                uv[u + n] = Vector2.up;
                indices[p++] = 0;
                indices[p++] = v;
                indices[p++] = u;
                indices[p++] = u;
                indices[p++] = v;
                indices[p++] = u + n;
                indices[p++] = u + n;
                indices[p++] = v;
                indices[p++] = v + n;
            }
            var glass = new Mesh
            {
                name = "AtriumGlass",
                hideFlags = HideFlags.DontSave,
                vertices = vertices,
                uv = uv,
                triangles = indices,
            };
            glass.RecalculateNormals();
            glass.UploadMeshData(true);
            return glass;
        }

        internal static Mesh Create()
        {
            const int longitude = 80;
            const int latitude = 40;
            const int stride = longitude + 1;
            var vertices = new Vector3[stride * (latitude + 1)];
            var uv = new Vector2[vertices.Length];
            var indices = new int[longitude * latitude * 6];
            int next = 0;
            for (int j = 0; j <= latitude; j++)
            {
                float v = j / (float)latitude;
                float angle = (v - .5f) * Mathf.PI;
                float radius = Mathf.Cos(angle);
                for (int i = 0; i <= longitude; i++)
                {
                    float u = i / (float)longitude;
                    float azimuth = (u - .5f) * (2 * Mathf.PI);
                    int p = j * stride + i;
                    vertices[p] =
                        new Vector3(
                            Mathf.Sin(azimuth) * radius,
                            Mathf.Sin(angle),
                            Mathf.Cos(azimuth) * radius
                        ) * 188f;
                    uv[p] = new Vector2(u, v);
                    if (i == longitude || j == latitude)
                        continue;
                    indices[next++] = p;
                    indices[next++] = p + stride;
                    indices[next++] = p + 1;
                    indices[next++] = p + 1;
                    indices[next++] = p + stride;
                    indices[next++] = p + stride + 1;
                }
            }
            var mesh = new Mesh
            {
                name = "EtherSky",
                hideFlags = HideFlags.DontSave,
                vertices = vertices,
                uv = uv,
                triangles = indices,
            };
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
