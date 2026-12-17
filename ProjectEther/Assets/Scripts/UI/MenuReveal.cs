using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>只驱动显示层，入场期间保留控件的热区和原事件。</summary>
    internal sealed class MenuReveal : MonoBehaviour
    {
        private CanvasGroup group;
        private RectTransform line;
        private Vector3 lineScale;
        private float delay;
        private float duration;
        private Coroutine reveal;

        internal static MenuReveal Fade(Transform panel, float delay = 0f, float duration = 0.24f)
        {
            var motion =
                panel.GetComponent<MenuReveal>() ?? panel.gameObject.AddComponent<MenuReveal>();
            motion.group =
                panel.GetComponent<CanvasGroup>() ?? panel.gameObject.AddComponent<CanvasGroup>();
            motion.delay = delay;
            motion.duration = duration;
            motion.Play();
            return motion;
        }

        internal static void Trace(Image rule, float delay = 0.06f)
        {
            var motion = rule.gameObject.AddComponent<MenuReveal>();
            motion.line = rule.rectTransform;
            motion.lineScale = motion.line.localScale;
            motion.delay = delay;
            motion.duration = 0.26f;
            motion.Play();
        }

        internal static float EaseOut(float progress)
        {
            float remaining = 1f - Mathf.Clamp01(progress);
            return 1f - remaining * remaining * remaining;
        }

        internal void Play()
        {
            if (!isActiveAndEnabled || (group == null && line == null))
                return;

            if (reveal != null)
                StopCoroutine(reveal);
            reveal = StartCoroutine(Animate());
        }

        private void OnEnable() => Play();

        private void OnDisable()
        {
            if (reveal != null)
                StopCoroutine(reveal);
            reveal = null;
            SetProgress(1f);
        }

        private IEnumerator Animate()
        {
            SetProgress(0f);
            float start = Time.unscaledTime + delay;
            while (Time.unscaledTime < start + duration)
            {
                SetProgress(EaseOut((Time.unscaledTime - start) / duration));
                yield return null;
            }
            SetProgress(1f);
            reveal = null;
        }

        private void SetProgress(float progress)
        {
            if (group != null)
                group.alpha = Mathf.Lerp(0.25f, 1f, progress);
            if (line != null)
                line.localScale = new Vector3(
                    lineScale.x * Mathf.Lerp(0.12f, 1f, progress),
                    lineScale.y,
                    lineScale.z
                );
        }
    }
}
