using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>热区保持不动。只在长曲名持续悬停时建立裁剪框，双手都离开后复原。</summary>
    internal sealed class SongTitleScroll : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private TextMeshProUGUI title;
        private SongItemView row;
        private HashSet<PointerEventData> pointers;
        private RectMask2D clip;
        private Coroutine motion;
        private bool autoSize;
        private float size;

        internal void Bind(TextMeshProUGUI label, SongItemView owner = null)
        {
            title = label;
            row = owner;
        }

        public void OnPointerEnter(PointerEventData data)
        {
            pointers ??= new HashSet<PointerEventData>();
            if (!pointers.Add(data) || pointers.Count != 1)
                return;
            if (row != null)
                row.SetHovered(true);
            if (title != null && title.isTextTruncated)
                motion = StartCoroutine(Scroll());
        }

        public void OnPointerExit(PointerEventData data)
        {
            if (pointers?.Remove(data) == true && pointers.Count == 0)
                ResetHover();
        }

        private void OnDisable()
        {
            if (pointers == null || pointers.Count == 0)
                return;
            pointers.Clear();
            ResetHover();
        }

        private void ResetHover()
        {
            if (row != null)
                row.SetHovered(false);
            if (motion != null)
                StopCoroutine(motion);
            motion = null;
            RestoreTitle();
        }

        private void RestoreTitle()
        {
            if (clip == null || !clip.enabled || title == null)
                return;
            title.rectTransform.anchoredPosition = Vector2.zero;
            title.rectTransform.sizeDelta = Vector2.zero;
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.fontSize = size;
            title.enableAutoSizing = autoSize;
            clip.enabled = false;
        }

        private IEnumerator Scroll()
        {
            string original = title.text;
            yield return new WaitForSecondsRealtime(.55f);
            if (title == null || title.text != original || !title.isTextTruncated)
            {
                motion = null;
                yield break;
            }

            var rect = title.rectTransform;
            if (clip == null)
            {
                var frame = SongSelectionStyle.Rect(rect.parent, "TitleClip", 0, 0, 0, 0);
                frame.SetSiblingIndex(rect.GetSiblingIndex());
                frame.anchorMin = rect.anchorMin;
                frame.anchorMax = rect.anchorMax;
                frame.anchoredPosition = rect.anchoredPosition;
                frame.sizeDelta = rect.sizeDelta;
                clip = frame.gameObject.AddComponent<RectMask2D>();
                rect.SetParent(frame, false);
                MenuPageStyle.Stretch(rect);
                rect.pivot = new Vector2(0, 1);
            }
            clip.enabled = true;
            autoSize = title.enableAutoSizing;
            size = autoSize ? title.fontSizeMax : title.fontSize;
            title.enableAutoSizing = false;
            title.fontSize = autoSize ? title.fontSizeMin : size;
            title.overflowMode = TextOverflowModes.Overflow;
            title.ForceMeshUpdate();
            // 移动的是展开后的文字，视口始终覆盖原热区，超长标题滚到末尾也不会整行被剔除。
            float travel = Mathf.Max(0, title.preferredWidth - rect.rect.width);
            rect.sizeDelta = new Vector2(travel, 0);
            float offset = 0;
            while (offset < travel && title.text == original)
            {
                offset = Mathf.Min(
                    travel,
                    offset + title.fontSize * 2.4f * Mathf.Min(.05f, Time.unscaledDeltaTime)
                );
                rect.anchoredPosition = new Vector2(-offset, 0);
                yield return null;
            }
            float until = Time.unscaledTime + 1.2f;
            while (Time.unscaledTime < until && title.text == original)
                yield return null;
            RestoreTitle();
            motion = null;
        }
    }
}
