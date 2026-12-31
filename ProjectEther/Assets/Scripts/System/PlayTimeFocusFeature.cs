using System;
using UnityEngine;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.NativeTypes;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.XR.OpenXR.Features;
#endif

namespace OsuVR
{
    /// <summary>PC VR 的头显输入焦点与桌面镜像窗口的焦点相互独立。</summary>
#if UNITY_EDITOR
    [OpenXRFeature(
        UiName = "Play Time Focus",
        BuildTargetGroups = new[] { BuildTargetGroup.Standalone },
        Company = "Nyaon",
        Version = "1.0.0",
        FeatureId = "com.nyaon.projectether.playtimefocus"
    )]
#endif
    public sealed class PlayTimeFocusFeature : OpenXRFeature
    {
        // 未创建过会话时沿用应用焦点。会话断开后保持停表，直到新会话取得焦点。
        internal static bool? HasFocus { get; private set; }
        internal static event Action FocusChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            HasFocus = null;
            FocusChanged = null;
        }

        protected override void OnSessionCreate(ulong xrSession) => SetFocus(false);

        protected override void OnSessionStateChange(int oldState, int newState) =>
            SetFocus((XrSessionState)newState == XrSessionState.Focused);

        protected override void OnSessionEnd(ulong xrSession) => SetFocus(false);

        protected override void OnSessionDestroy(ulong xrSession) => SetFocus(false);

        protected override void OnInstanceLossPending(ulong xrInstance) => SetFocus(false);

        private static void SetFocus(bool focused)
        {
            if (HasFocus == focused)
                return;
            HasFocus = focused;
            FocusChanged?.Invoke();
        }
    }
}
