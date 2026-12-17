using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>音频偏移滑条的细线从零点延伸，交互仍由 Slider 处理。</summary>
    internal sealed class AudioOffsetSlider : Slider
    {
        private Image offsetFill;
        private RectTransform zeroTick;

        internal void SetCenteredTrack(Image fill, RectTransform tick)
        {
            offsetFill = fill;
            zeroTick = tick;
            UpdateCenteredTrack();
        }

        protected override void Set(float input, bool sendCallback = true)
        {
            base.Set(input, sendCallback);
            // 微调和重置使用 SetValueWithoutNotify，同样经过这里。
            UpdateCenteredTrack();
        }

        private void UpdateCenteredTrack()
        {
            if (offsetFill == null)
                return;

            float zero = Mathf.InverseLerp(minValue, maxValue, 0f);
            float current = normalizedValue;
            zeroTick.anchorMin = zeroTick.anchorMax = new Vector2(zero, 0.5f);
            var range = offsetFill.rectTransform;
            range.anchorMin = new Vector2(Mathf.Min(zero, current), 0.5f);
            range.anchorMax = new Vector2(Mathf.Max(zero, current), 0.5f);
            offsetFill.color = value < 0f ? MainMenuStyle.Rose : MainMenuStyle.Cyan;
        }
    }
}
