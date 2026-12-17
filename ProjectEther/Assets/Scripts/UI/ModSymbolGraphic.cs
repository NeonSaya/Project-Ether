using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>用同一线宽绘制七个原创 Mod 标记，沿用现有的卡片命中。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class ModSymbolGraphic : MaskableGraphic
    {
        private static readonly Vector2[][] HardRock =
        {
            Path(2, 19, 8, 10, 12, 15, 17, 5, 23, 19),
            Path(14, 11, 17, 13, 20, 11),
        };
        private static readonly Vector2[][] Easy =
        {
            Path(2, 15, 5, 15, 8, 12, 12, 10, 16, 11, 20, 15, 23, 15),
            Path(7, 19, 17, 19),
        };
        private static readonly Vector2[][] Auto =
        {
            Path(13, 3, 19, 5, 22, 10, 21, 15, 18, 18),
            Path(11, 21, 5, 19, 2, 14, 3, 9, 6, 6),
            Path(12, 8, 16, 12, 12, 16, 8, 12, 12, 8),
        };
        private static readonly Vector2[][] DoubleTime =
        {
            Path(4, 6, 10, 12, 4, 18),
            Path(12, 6, 18, 12, 12, 18),
        };
        private static readonly Vector2[][] HalfTime =
        {
            Path(5, 4, 19, 4),
            Path(5, 20, 19, 20),
            Path(7, 4, 8, 8, 16, 16, 17, 20),
            Path(17, 4, 16, 8, 8, 16, 7, 20),
        };
        private static readonly Vector2[][] Hidden =
        {
            Path(2, 12, 6, 8, 10, 7, 15, 7, 22, 12, 18, 15),
            Path(2, 12, 6, 16, 10, 17),
            Path(5, 20, 19, 4),
        };
        private static readonly Vector2[][] Flashlight =
        {
            Path(3, 9, 7, 9, 7, 15, 3, 15, 3, 9),
            Path(7, 9, 20, 4, 22, 8),
            Path(7, 15, 20, 20, 22, 16),
            Path(11, 12, 21, 12),
        };

        private ModType mod;

        internal void SetMod(ModType type)
        {
            mod = type;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var paths = mod switch
            {
                ModType.HardRock => HardRock,
                ModType.Easy => Easy,
                ModType.Auto => Auto,
                ModType.DoubleTime => DoubleTime,
                ModType.HalfTime => HalfTime,
                ModType.Hidden => Hidden,
                ModType.Flashlight => Flashlight,
                _ => null,
            };
            Rect rect = GetPixelAdjustedRect();
            if (paths == null || rect.width <= 0 || rect.height <= 0)
                return;

            float scale = Mathf.Min(rect.width, rect.height) / 24f;
            var origin = rect.center + new Vector2(-12, 12) * scale;
            foreach (var path in paths)
            {
                for (int i = 1; i < path.Length; i++)
                {
                    var a = origin + new Vector2(path[i - 1].x, -path[i - 1].y) * scale;
                    var b = origin + new Vector2(path[i].x, -path[i].y) * scale;
                    var direction = (b - a).normalized;
                    var edge = new Vector2(-direction.y, direction.x) * (0.54f * scale);
                    int vertex = mesh.currentVertCount;
                    mesh.AddVert(a - edge, color, Vector2.zero);
                    mesh.AddVert(a + edge, color, Vector2.zero);
                    mesh.AddVert(b + edge, color, Vector2.zero);
                    mesh.AddVert(b - edge, color, Vector2.zero);
                    mesh.AddTriangle(vertex, vertex + 1, vertex + 2);
                    mesh.AddTriangle(vertex, vertex + 2, vertex + 3);
                }
            }
        }

        private static Vector2[] Path(params float[] coordinates)
        {
            var path = new Vector2[coordinates.Length / 2];
            for (int i = 0; i < path.Length; i++)
                path[i] = new Vector2(coordinates[2 * i], coordinates[2 * i + 1]);
            return path;
        }
    }
}
