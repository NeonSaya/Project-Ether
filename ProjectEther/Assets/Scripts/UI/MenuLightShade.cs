using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>随开放式菜单一起投影，侧移时也能压住字后的远处灯线。边缘渐隐，无碰撞与射线目标。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class MenuLightShade : MaskableGraphic
    {
        private const float Feather = 85;
        private static readonly float[] Opacity =
        {
            0,
            .12f,
            .50f,
            .88f,
            1f,
            1f,
            .88f,
            .50f,
            .12f,
            0,
        };

        internal static void Place(RectTransform parent, float inset)
        {
            var bounds = parent.rect.size;
            var pad = Feather - inset;
            var surface = MenuPageStyle.Rect(
                parent,
                "MenuLightShade",
                -pad,
                -pad,
                bounds.x + 2 * pad,
                bounds.y + 2 * pad
            );
            var shade = surface.gameObject.AddComponent<MenuLightShade>();
            shade.raycastTarget = false;
            // 留出一层远景，侧移时仍能沿着面板背后的灯轨看到另一侧。
            shade.color = new Color32(6, 6, 13, 209);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            int n = Opacity.Length;
            float Position(int i, float min, float max) =>
                i < n / 2 ? min + Feather * .25f * i : max - Feather * .25f * (n - 1 - i);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    var c = color;
                    c.a *= Opacity[x] * Opacity[y];
                    vh.AddVert(
                        new Vector3(Position(x, r.xMin, r.xMax), Position(y, r.yMin, r.yMax)),
                        c,
                        Vector2.zero
                    );
                    if (x == 0 || y == 0)
                        continue;
                    int a = y * n + x;
                    vh.AddTriangle(a - n - 1, a - 1, a);
                    vh.AddTriangle(a - n - 1, a, a - n);
                }
            }
        }
    }
}
