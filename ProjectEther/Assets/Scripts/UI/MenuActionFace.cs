using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>确认按钮的右上角斜切面，由原 Button 驱动颜色反馈。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class MenuActionFace : Image
    {
        internal const float CornerCut = 12f;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            if (rect.width <= 0 || rect.height <= 0)
                return;

            float cut = Mathf.Min(CornerCut, Mathf.Min(rect.width, rect.height) * 0.5f);
            mesh.AddVert(new Vector2(rect.xMin, rect.yMin), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin, rect.yMax), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax - cut, rect.yMax), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, rect.yMax - cut), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, rect.yMin), color, Vector2.zero);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
            mesh.AddTriangle(0, 3, 4);
        }
    }
}
