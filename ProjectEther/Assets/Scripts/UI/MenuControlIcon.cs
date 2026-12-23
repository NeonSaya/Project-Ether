using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    internal enum MenuSymbol
    {
        Enter,
        Return,
        Up,
        Down,
        Skip,
        Ascending,
        Descending,
        Manual,
        Close,
        Add,
        Favorite,
        Favorited,
        Dot,
    }

    /// <summary>菜单和游玩浮窗共用的线形图标。始终保留按钮本身的射线热区。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class MenuControlIcon : MaskableGraphic
    {
        private MenuSymbol symbol;
        private Vector2 center;
        private float unit;

        internal static MenuControlIcon Create(
            Transform parent,
            MenuSymbol shape,
            Color tint,
            float size = 20,
            float x = 0,
            float y = 0
        )
        {
            var rect = SongSelectionStyle.Rect(parent, "ControlIcon", 0, 0, size, size);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, y);
            var icon = rect.gameObject.AddComponent<MenuControlIcon>();
            icon.raycastTarget = false;
            icon.color = tint;
            icon.SetSymbol(shape);
            return icon;
        }

        internal static MenuControlIcon Beside(Button button, MenuSymbol shape, bool left = false)
        {
            var icon = Create(button.transform, shape, MainMenuStyle.Cyan, 18, left ? 17 : -17);
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(
                left ? 0 : 1,
                .5f
            );
            var text = button.GetComponentInChildren<TextMeshProUGUI>(true);
            text.margin = new Vector4(left ? 21 : 0, 0, left ? 0 : 21, 0);
            return icon;
        }

        internal void SetSymbol(MenuSymbol value)
        {
            if (symbol == value)
                return;
            symbol = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var bounds = GetPixelAdjustedRect();
            center = bounds.center;
            unit = Mathf.Min(bounds.width, bounds.height) / 20;
            if (unit <= 0)
                return;
            switch (symbol)
            {
                case MenuSymbol.Enter:
                case MenuSymbol.Return:
                    int sign = symbol == MenuSymbol.Enter ? 1 : -1;
                    Line(mesh, -8 * sign, 0, 6 * sign, 0);
                    Bend(mesh, sign, 5.5f, 7 * sign, 0, sign, -5.5f);
                    break;
                case MenuSymbol.Skip:
                    Bend(mesh, -7, 6, -1, 0, -7, -6);
                    Bend(mesh, 1, 6, 7, 0, 1, -6);
                    break;
                case MenuSymbol.Up:
                case MenuSymbol.Down:
                    int dir = symbol == MenuSymbol.Up ? 1 : -1;
                    Bend(mesh, -6, -3 * dir, 0, 3 * dir, 6, -3 * dir);
                    break;
                case MenuSymbol.Ascending:
                case MenuSymbol.Descending:
                    int d = symbol == MenuSymbol.Ascending ? 1 : -1;
                    for (int i = 0; i < 3; i++)
                        Line(mesh, -8, d * (5 - i * 5), -5 + i * 2, d * (5 - i * 5));
                    Line(mesh, 5, -7 * d, 5, 6 * d);
                    Bend(mesh, 1, 3 * d, 5, 7 * d, 9, 3 * d);
                    break;
                case MenuSymbol.Manual:
                    for (int i = -1; i <= 1; i++)
                    {
                        Line(mesh, -8, i * 5, -6, i * 5);
                        Line(mesh, -3, i * 5, 8, i * 5);
                    }
                    break;
                case MenuSymbol.Close:
                    Line(mesh, -5, -5, 5, 5);
                    Line(mesh, -5, 5, 5, -5);
                    break;
                case MenuSymbol.Add:
                    Line(mesh, -6, 0, 6, 0);
                    Line(mesh, 0, -6, 0, 6);
                    break;
                case MenuSymbol.Favorite:
                case MenuSymbol.Favorited:
                    Star(mesh, symbol == MenuSymbol.Favorited);
                    break;
                case MenuSymbol.Dot:
                    for (int i = 0; i < 12; i++)
                        Vertex(mesh, Point(i, 12, 4));
                    for (int i = 1; i < 11; i++)
                        mesh.AddTriangle(0, i, i + 1);
                    break;
            }
        }

        private void Vertex(VertexHelper mesh, Vector2 offset) =>
            mesh.AddVert(center + offset * unit, color, Vector2.zero);

        private void Line(VertexHelper mesh, float x1, float y1, float x2, float y2)
        {
            var a = new Vector2(x1, y1);
            var b = new Vector2(x2, y2);
            var normal = Vector2.Perpendicular((b - a).normalized);
            int start = mesh.currentVertCount;
            Vertex(mesh, a + normal);
            Vertex(mesh, b + normal);
            Vertex(mesh, b - normal);
            Vertex(mesh, a - normal);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }

        private void Bend(
            VertexHelper mesh,
            float x1,
            float y1,
            float x2,
            float y2,
            float x3,
            float y3
        )
        {
            // 两段共用折点，斜接处不会出现缺口。
            var a = new Vector2(x1, y1);
            var b = new Vector2(x2, y2);
            var c = new Vector2(x3, y3);
            var first = Vector2.Perpendicular((b - a).normalized);
            var last = Vector2.Perpendicular((c - b).normalized);
            var middle = (first + last) / (1f + Vector2.Dot(first, last));
            int i = mesh.currentVertCount;
            Vertex(mesh, a + first);
            Vertex(mesh, a - first);
            Vertex(mesh, b + middle);
            Vertex(mesh, b - middle);
            Vertex(mesh, c + last);
            Vertex(mesh, c - last);
            for (int j = i; j < i + 4; j += 2)
            {
                mesh.AddTriangle(j, j + 2, j + 1);
                mesh.AddTriangle(j + 1, j + 2, j + 3);
            }
        }

        private static Vector2 Point(int i, int count, float radius)
        {
            float angle = i * (2 * Mathf.PI / count);
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
        }

        private void Star(VertexHelper mesh, bool filled)
        {
            // 五角轮廓共用尖角，收藏时填实。
            for (int i = 0; i < 10; i++)
                Vertex(mesh, Point(i, 10, i % 2 == 0 ? 9.6f : 5f));
            if (filled)
                Vertex(mesh, Vector2.zero);
            else
                for (int i = 0; i < 10; i++)
                    Vertex(mesh, Point(i, 10, i % 2 == 0 ? 6.1f : 3.15f));
            for (int i = 0; i < 10; i++)
            {
                int next = (i + 1) % 10;
                mesh.AddTriangle(i, next, filled ? 10 : i + 10);
                if (!filled)
                    mesh.AddTriangle(next, next + 10, i + 10);
            }
        }
    }
}
