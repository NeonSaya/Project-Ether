using UnityEngine;
using UnityEngine.Rendering;

namespace OsuVR
{
    /// <summary>大厅装配。Blender 按画质输出增量层，首层的五对光学面给出灯口和弧面投影位置。</summary>
    internal sealed class AtriumModel
    {
        internal const int Columns = 128;
        internal const int Rows = 16;
        internal const int Lens = 56;
        internal const int Near = 57;
        internal const int Far = 58;
        internal const int Shoulder = 59;
        internal const int Crest = 60;

        private readonly Mesh[] body = new Mesh[8];
        private readonly Mesh[] lines = new Mesh[8];
        private readonly Mesh shafts;
        private readonly Vector3[] sockets = new Vector3[Crest - Lens + 1];
        private readonly MeshFilter shell;
        private readonly MeshFilter lamps;
        private readonly Renderer panels;
        private readonly Renderer lights;
        private readonly Renderer eclipse;
        private readonly Renderer glass;
        private int tier = -1;
        private readonly bool ready;
        private float scale;

        internal AtriumModel(
            MeshFilter shell,
            MeshFilter lamps,
            MeshFilter horizon,
            Renderer glass,
            Mesh shafts
        )
        {
            this.shell = shell;
            this.lamps = lamps;
            panels = shell.GetComponent<Renderer>();
            lights = lamps.GetComponent<Renderer>();
            this.glass = glass;
            this.shafts = shafts;
            eclipse = horizon.GetComponent<Renderer>();
            horizon.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            SetVisible(false);
            foreach (var mesh in Resources.LoadAll<Mesh>("Stage/EtherAtrium"))
            {
                var name = mesh.name;
                if (name == "Eclipse")
                    horizon.sharedMesh = mesh;
                if (name.Length != 6 || name[5] < '0' || name[5] > '3')
                    continue;
                int i = name[5] - '0';
                switch (name.Substring(0, 5))
                {
                    case "Shell":
                        body[2 * i] = mesh;
                        break;
                    case "Crown":
                        body[2 * i + 1] = mesh;
                        break;
                    case "Light":
                        lines[2 * i] = mesh;
                        break;
                    case "Trace":
                        lines[2 * i + 1] = mesh;
                        break;
                }
            }
            ready = ReadSockets() && body[0] != null && body[1] != null;
            if (!ready)
                Debug.LogWarning("[Atrium] 未找到大厅灯位，保留基础环境。");
        }

        internal void SetVisible(bool value)
        {
            if (panels != null)
                panels.enabled = value;
            if (lights != null)
                lights.enabled = value;
            if (eclipse != null)
                eclipse.enabled = value;
            if (glass != null)
                glass.enabled = value;
        }

        internal Vector3 Socket(int channel, int side)
        {
            var p = sockets[channel - Lens];
            if (channel >= Shoulder)
            {
                p.x *= scale;
                p.y *= scale;
            }
            if (side == 0)
                p.x = -p.x;
            return p;
        }

        // 和 EtherStage 一样，FBX 导入后需绕竖轴转半圈。只读取右半边的原始光芯。
        private static readonly Matrix4x4 ToStage = Matrix4x4.Scale(new Vector3(-1, 1, -1));

        private bool ReadSockets()
        {
            var bounds = new Bounds[sockets.Length];
            var found = new bool[sockets.Length];
            for (int k = 0; k < 2; k++)
            {
                var mesh = lines[k];
                if (mesh == null || !mesh.isReadable)
                    return false;
                var uv = mesh.uv;
                var vertices = mesh.vertices;
                for (int i = 0; i < uv.Length; i++)
                {
                    int id = Mathf.FloorToInt(uv[i].x * Columns) - Columns / 2 - Lens;
                    if ((uint)id >= sockets.Length || uv[i].y < .9f)
                        continue;
                    var p = ToStage.MultiplyPoint3x4(vertices[i]);
                    if (!found[id])
                        bounds[id].center = p;
                    bounds[id].Encapsulate(p);
                    found[id] = true;
                }
            }
            for (int i = 0; i < sockets.Length; i++)
            {
                if (!found[i])
                    return false;
                sockets[i] = bounds[i].center;
            }
            return true;
        }

        // 固定地台和竖直圆环交替存放。仅改变圆环的半径，宽页面仍保留相同的地平线和眼位。
        internal bool Build(int quality, AtriumCues.Page page)
        {
            float radius = page switch
            {
                AtriumCues.Page.Home or AtriumCues.Page.Showroom => 1.112f,
                AtriumCues.Page.Result => 1.243f,
                AtriumCues.Page.Library => 1.167f,
                _ => 1.206f,
            };
            if (!ready || (tier == quality && scale == radius))
                return ready;
            scale = radius;
            var ring = Matrix4x4.Scale(new Vector3(-radius, radius, -1f));
            AtriumBeams.Build(this, quality, shafts);
            bool Assemble(Mesh output, Mesh[] source)
            {
                int layers = (quality + 1) * 2,
                    count = 0;
                for (int i = 0; i < layers; i++)
                    if (source[i] != null)
                        count++;
                bool beam = source == lines && shafts.vertexCount != 0;
                var parts = new CombineInstance[count + (beam ? 1 : 0)];
                int total = 0,
                    j = 0;
                for (int i = 0; i < layers; i++)
                {
                    if (source[i] == null)
                        continue;
                    if (!source[i].isReadable)
                        return false;
                    parts[j].mesh = source[i];
                    parts[j++].transform = (i & 1) == 0 ? ToStage : ring;
                    total += source[i].vertexCount;
                }
                if (beam)
                {
                    parts[j].mesh = shafts;
                    parts[j].transform = Matrix4x4.identity;
                    total += shafts.vertexCount;
                }
                output.Clear();
                output.indexFormat = total < 65535 ? IndexFormat.UInt16 : IndexFormat.UInt32;
                output.CombineMeshes(parts);
                return true;
            }
            if (!Assemble(shell.sharedMesh, body) || !Assemble(lamps.sharedMesh, lines))
            {
                tier = -1;
                return false;
            }
            tier = quality;
            return true;
        }
    }
}
