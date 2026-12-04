using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>监听原生控件的反馈事件，按钮行为仍由各页面持有。</summary>
    internal sealed class MenuControlSound
        : MonoBehaviour,
            IPointerEnterHandler,
            IPointerExitHandler,
            IPointerClickHandler,
            ISubmitHandler
    {
        // TMP_Dropdown 会克隆选项模板，引用和音效配置要随实例复制。
        [SerializeField]
        private Selectable control;

        [SerializeField]
        private MenuCue pointerCue;

        [SerializeField]
        private string key;

        [SerializeField]
        private AudioClip hover;

        [SerializeField]
        private AudioClip click;

        [SerializeField]
        private bool followToggleState;

        [SerializeField]
        private bool optionKey;

        [SerializeField]
        private RectTransform visual;

        private MenuCue buttonCue;
        private HashSet<PointerEventData> hovering;
        private Coroutine visualMotion;
        private Vector3 visualRestScale;
        private float pressedUntil;

        internal static MenuControlSound Watch(
            Selectable control,
            string key = null,
            AudioClip hoverClip = null
        )
        {
            var feedback =
                control.GetComponent<MenuControlSound>()
                ?? control.gameObject.AddComponent<MenuControlSound>();
            feedback.control = control;
            feedback.key = key ?? $"{control.transform.parent?.name}/{control.name}";
            feedback.hover = hoverClip;
            if (control is Button && control is not MainMenuButton && feedback.visual == null)
                feedback.SetVisual(
                    control.GetComponentInChildren<TextMeshProUGUI>(true)?.rectTransform
                );
            return feedback;
        }

        internal void SetVisual(RectTransform target)
        {
            if (visual == target)
                return;
            visual = target;
            if (visual != null)
                visualRestScale = visual.localScale;
        }

        internal static void Button(
            Button button,
            MenuCue cue,
            string key = null,
            AudioClip hoverClip = null,
            AudioClip clickClip = null
        )
        {
            if (button == null)
                return;
            var feedback = Watch(button, key, hoverClip);
            feedback.buttonCue = cue;
            feedback.click = clickClip;
            button.onClick.RemoveListener(feedback.PlayButton);
            if (cue != MenuCue.None)
                button.onClick.AddListener(feedback.PlayButton);
        }

        internal static void Toggle(
            Toggle toggle,
            string key,
            AudioClip hoverClip,
            AudioClip clickClip
        )
        {
            var feedback = Watch(toggle, key, hoverClip);
            feedback.pointerCue = MenuCue.Select;
            feedback.followToggleState = true;
            feedback.click = clickClip;
        }

        internal static void Dropdown(
            TMP_Dropdown dropdown,
            string key,
            AudioClip hoverClip,
            AudioClip clickClip
        )
        {
            var feedback = Watch(dropdown, key, hoverClip);
            feedback.pointerCue = MenuCue.Open;
            feedback.click = clickClip;
            var item = dropdown.itemText?.GetComponentInParent<Toggle>(true);
            if (item == null)
                return;

            var option = Watch(item, key, hoverClip);
            option.optionKey = true;
            option.pointerCue = MenuCue.Select;
            option.click = clickClip;
        }

        internal static void Input(TMP_InputField input) => Watch(input).pointerCue = MenuCue.Open;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!CanPlay())
                return;
            hovering ??= new HashSet<PointerEventData>();
            if (hovering.Add(eventData) && hovering.Count == 1)
            {
                MenuSounds.Play(MenuCue.Focus, SoundKey(), hover);
                UpdateVisual();
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (hovering?.Remove(eventData) == true && hovering.Count == 0)
                UpdateVisual();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;
            PlayPointer();
            PulseVisual();
        }

        public void OnSubmit(BaseEventData eventData)
        {
            PlayPointer();
            PulseVisual();
        }

        private void OnDisable()
        {
            hovering?.Clear();
            if (visualMotion != null)
                StopCoroutine(visualMotion);
            visualMotion = null;
            pressedUntil = 0f;
            if (visual != null)
                visual.localScale = visualRestScale;
        }

        private void PulseVisual()
        {
            if (visual == null || !CanPlay())
                return;
            pressedUntil = Time.unscaledTime + 0.085f;
            UpdateVisual();
        }

        private void UpdateVisual()
        {
            if (visual != null && visualMotion == null && isActiveAndEnabled)
                visualMotion = StartCoroutine(AnimateVisual());
        }

        private IEnumerator AnimateVisual()
        {
            // 射线点击同帧抬起时也给一次短促反馈。缩放只作用于不参与布局的图文。
            do
            {
                yield return null;
                if (visual == null)
                    break;
                bool pressed = CanPlay() && Time.unscaledTime < pressedUntil;
                float scale =
                    pressed ? 0.95f
                    : CanPlay() && hovering?.Count > 0 ? 1.025f
                    : 1f;
                Vector3 target = visualRestScale * scale;
                visual.localScale = Vector3.MoveTowards(
                    visual.localScale,
                    target,
                    Time.unscaledDeltaTime * (pressed ? 2.8f : 1.4f)
                );
                if (!pressed && visual.localScale == target)
                {
                    visual.localScale = target;
                    break;
                }
            } while (true);
            visualMotion = null;
        }

        private void PlayButton()
        {
            if (CanPlay())
                MenuSounds.Play(buttonCue, SoundKey(), click);
        }

        private void PlayPointer()
        {
            if (pointerCue == MenuCue.None || !CanPlay())
                return;
            var cue =
                followToggleState && control is Toggle toggle && !toggle.isOn
                    ? MenuCue.Deselect
                    : pointerCue;
            MenuSounds.Play(cue, SoundKey(), click);
        }

        private string SoundKey() => optionKey ? $"{key}/{transform.GetSiblingIndex()}" : key;

        private bool CanPlay() =>
            isActiveAndEnabled
            && control != null
            && control.isActiveAndEnabled
            && control.IsInteractable();
    }
}
