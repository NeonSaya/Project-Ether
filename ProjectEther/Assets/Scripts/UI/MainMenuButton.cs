using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OsuVR
{
    /// <summary>主菜单按钮的局部反馈，同时保留 uGUI 的导航和点击处理。</summary>
    internal sealed class MainMenuButton : Button
    {
        internal const float ConfirmationDuration = 0.14f;

        private readonly HashSet<PointerEventData> hoverPointers = new();
        private PointerEventData pressPointer;
        private Func<bool> canActivate;
        private Action onHover;
        private RectTransform visuals;
        private RectTransform focusContent;
        private Vector2 contentRestPosition;
        private CanvasGroup visualsGroup;
        private SelectionState feedbackState;
        private float entrance = 1f;
        private float focus;
        private float pressure;
        private float confirmationAt = -1f;

        internal bool IsHovered => hoverPointers.Count != 0;

        internal void ConfigureFeedback(
            RectTransform visuals,
            RectTransform focusContent,
            Image accent,
            Color color,
            Func<bool> canActivate,
            Action onHover
        )
        {
            this.canActivate = canActivate;
            this.onHover = onHover;
            this.visuals = visuals;
            this.focusContent = focusContent;
            contentRestPosition = focusContent.anchoredPosition;
            visualsGroup = visuals.gameObject.AddComponent<CanvasGroup>();
            visualsGroup.blocksRaycasts = false;
            targetGraphic = accent;
            var palette = colors;
            palette.normalColor = color;
            palette.highlightedColor = Color.Lerp(color, Color.white, 0.52f);
            palette.selectedColor = palette.highlightedColor;
            palette.pressedColor = Color.white;
            palette.disabledColor = Color.Lerp(color, new Color(0.45f, 0.45f, 0.45f, 0.6f), 0.55f);
            palette.fadeDuration = 0.085f;
            colors = palette;
        }

        internal void SetEntrance(float progress)
        {
            entrance = progress;
            visualsGroup.alpha = Mathf.Lerp(0.55f, 1f, progress);
        }

        internal void PlayConfirmation()
        {
            confirmationAt = Time.unscaledTime;
            // 射线短按可能同帧松开，独立保留这一拍的确认色和位移。
            base.DoStateTransition(SelectionState.Pressed, true);
            UpdatePose(confirmationAt);
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            bool firstPointer = hoverPointers.Add(eventData) && hoverPointers.Count == 1;
            base.OnPointerEnter(eventData);
            if (firstPointer && IsInteractable() && canActivate?.Invoke() == true)
                onHover?.Invoke();
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            hoverPointers.Remove(eventData);
            base.OnPointerExit(eventData);
        }

        public override void OnPointerDown(PointerEventData eventData)
        {
            if (
                pressPointer != null
                || eventData.button != PointerEventData.InputButton.Left
                || canActivate?.Invoke() != true
                || !IsInteractable()
            )
            {
                eventData.eligibleForClick = false;
                return;
            }

            pressPointer = eventData;
            base.OnPointerDown(eventData);
        }

        public override void OnPointerUp(PointerEventData eventData)
        {
            // 被拦下的另一只手松开时，不清除先按住的那只手的状态。
            if (pressPointer != eventData)
                return;

            pressPointer = null;
            base.OnPointerUp(eventData);
        }

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (
                (pressPointer == null || pressPointer == eventData)
                && canActivate?.Invoke() == true
            )
                base.OnPointerClick(eventData);
        }

        public override void OnSubmit(BaseEventData eventData)
        {
            if (canActivate?.Invoke() == true)
                base.OnSubmit(eventData);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            // 左右射线各持有自己的 PointerEventData。任意一束仍停留时保持高亮。
            if (state == SelectionState.Normal && hoverPointers.Count != 0)
                state = SelectionState.Highlighted;

            feedbackState = state;
            base.DoStateTransition(
                confirmationAt >= 0f && state != SelectionState.Disabled
                    ? SelectionState.Pressed
                    : state,
                instant
            );
        }

        protected override void InstantClearState()
        {
            base.InstantClearState();
            if (!isActiveAndEnabled)
                hoverPointers.Clear();

            feedbackState =
                hoverPointers.Count != 0 ? SelectionState.Highlighted : SelectionState.Normal;
            if (pressPointer != null)
                pressPointer.eligibleForClick = false;
            pressPointer = null;
            focus = hoverPointers.Count != 0 ? 1f : 0f;
            pressure = 0f;
            confirmationAt = -1f;
            UpdatePose(Time.unscaledTime);
            if (isActiveAndEnabled)
                base.DoStateTransition(feedbackState, true);
        }

        private void LateUpdate()
        {
            float now = Time.unscaledTime;
            if (confirmationAt >= 0f && now - confirmationAt >= ConfirmationDuration)
            {
                confirmationAt = -1f;
                base.DoStateTransition(feedbackState, false);
            }

            bool focused =
                feedbackState
                is SelectionState.Highlighted
                    or SelectionState.Selected
                    or SelectionState.Pressed;
            focus = Mathf.MoveTowards(focus, focused ? 1f : 0f, Time.unscaledDeltaTime / 0.12f);
            pressure = Mathf.MoveTowards(
                pressure,
                feedbackState == SelectionState.Pressed ? 1f : 0f,
                Time.unscaledDeltaTime / 0.065f
            );
            UpdatePose(now);
        }

        private void UpdatePose(float now)
        {
            if (visuals == null)
                return;

            float squeeze = pressure * 0.026f;
            if (confirmationAt >= 0f)
            {
                float t = Mathf.Clamp01((now - confirmationAt) / ConfirmationDuration);
                squeeze = Mathf.Lerp(squeeze, 0.045f, (1f - t) * (1f - t));
            }

            float hovered = Mathf.SmoothStep(0f, 1f, focus);
            var offset = contentRestPosition + new Vector2(4f, 1f) * hovered;
            var scale = Vector3.one * (1f - squeeze - 0.025f * (1f - entrance));
            if (focusContent.anchoredPosition != offset)
                focusContent.anchoredPosition = offset;
            if (visuals.localScale != scale)
                visuals.localScale = scale;
        }
    }
}
