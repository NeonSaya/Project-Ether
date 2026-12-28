using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>长歌单保留足够大的手柄拖拽区域，滚动范围仍由 ScrollRect 计算。</summary>
    internal sealed class PlaylistScrollRect : ScrollRect
    {
        // 布局重建和内容滚动都会让 uGUI 按可见比例覆写滑块大小。
        public override void Rebuild(CanvasUpdate executing)
        {
            base.Rebuild(executing);
            if (executing == CanvasUpdate.PostLayout)
                KeepHandleReachable();
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            KeepHandleReachable();
        }

        private void KeepHandleReachable()
        {
            if (
                verticalScrollbar == null
                || !verticalScrollbar.gameObject.activeInHierarchy
                || verticalScrollbar.handleRect == null
                || verticalScrollbar.handleRect.parent == null
            )
                return;
            float height = ((RectTransform)verticalScrollbar.handleRect.parent).rect.height;
            if (height > 36f && verticalScrollbar.size * height < 36f)
                verticalScrollbar.size = 36f / height;
        }
    }
}
