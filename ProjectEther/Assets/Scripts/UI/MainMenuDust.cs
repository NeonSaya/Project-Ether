using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>主菜单附近的一小层低亮浮尘，整层共用一个 UI 网格。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class MainMenuDust : MaskableGraphic
    {
        private struct Mote
        {
            public Vector2 anchor;
            public float phase;
            public float speed;
            public float radius;
            public byte opacity;
        }

        private static readonly Vector3[] Rim =
        {
            Vector3.up,
            new(0.707f, 0.707f),
            Vector3.right,
            new(0.707f, -0.707f),
            Vector3.down,
            new(-0.707f, -0.707f),
            Vector3.left,
            new(-0.707f, 0.707f),
        };

        private readonly Mote[] motes = new Mote[18];
        private float nextRefresh;

        protected override void Awake()
        {
            base.Awake();
            // 使用局部随机序列，避免改变粒子位置以外的游戏随机状态。
            var random = new System.Random(7357);
            for (int i = 0; i < motes.Length; i++)
            {
                motes[i] = new Mote
                {
                    anchor = new Vector2((float)random.NextDouble(), (float)random.NextDouble()),
                    phase = (float)random.NextDouble() * (2f * Mathf.PI),
                    speed = 0.17f + (float)random.NextDouble() * 0.25f,
                    radius = 0.85f + (float)random.NextDouble() * 1.25f,
                    opacity = (byte)random.Next(15, 40),
                };
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh)
                return;

            nextRefresh = Time.unscaledTime + 1f / 30f;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect area = rectTransform.rect;
            float time = Time.unscaledTime;
            var softEdge = new Color32(160, 139, 175, 0);

            foreach (var mote in motes)
            {
                float phase = time * mote.speed + mote.phase;
                var center = new Vector3(
                    area.xMin + area.width * mote.anchor.x + Mathf.Cos(phase) * 7f,
                    area.yMin + area.height * mote.anchor.y + Mathf.Sin(phase * 0.81f) * 5f,
                    0
                );
                int first = mesh.currentVertCount;
                mesh.AddVert(center, new Color32(160, 139, 175, mote.opacity), Vector2.zero);
                foreach (var direction in Rim)
                    mesh.AddVert(center + direction * mote.radius, softEdge, Vector2.zero);
                for (int i = 0; i < Rim.Length; i++)
                    mesh.AddTriangle(first, first + i + 1, first + (i + 1) % Rim.Length + 1);
            }
        }
    }
}
