using System;
using System.Runtime.InteropServices;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.NativeTypes;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.XR.OpenXR.Features;
#endif

namespace OsuVR
{
    /// <summary>仅在一体机使用 Unity OpenXR 加载器时协商刷新率。</summary>
#if UNITY_EDITOR
    [OpenXRFeature(
        UiName = "Display Refresh Rate",
        BuildTargetGroups = new[] { BuildTargetGroup.Android },
        Company = "Nyaon",
        Version = "1.0.0",
        FeatureId = "com.nyaon.projectether.refreshrate",
        OpenxrExtensionStrings = "XR_FB_display_refresh_rate"
    )]
#endif
    public sealed class DisplayRefreshRateFeature : OpenXRFeature
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetProc(ulong instance, string name, out IntPtr function);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int EnumerateRates(
            ulong session,
            uint capacity,
            out uint count,
            IntPtr rates
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetRate(ulong session, out float rate);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int SetRate(ulong session, float rate);

        private EnumerateRates enumerate;
        private GetRate get;
        private SetRate set;
        private ulong session;
        private float[] available;

        protected override bool OnInstanceCreate(ulong xrInstance)
        {
            if (!OpenXRRuntime.IsExtensionEnabled("XR_FB_display_refresh_rate"))
                return false;

            IntPtr address = xrGetInstanceProcAddr;
            if (address == IntPtr.Zero)
                return false;
            var resolve = Marshal.GetDelegateForFunctionPointer<GetProc>(address);
            if (
                resolve(xrInstance, "xrEnumerateDisplayRefreshRatesFB", out var list) != 0
                || resolve(xrInstance, "xrGetDisplayRefreshRateFB", out var read) != 0
                || resolve(xrInstance, "xrRequestDisplayRefreshRateFB", out var write) != 0
                || list == IntPtr.Zero
                || read == IntPtr.Zero
                || write == IntPtr.Zero
            )
                return false;

            enumerate = Marshal.GetDelegateForFunctionPointer<EnumerateRates>(list);
            get = Marshal.GetDelegateForFunctionPointer<GetRate>(read);
            set = Marshal.GetDelegateForFunctionPointer<SetRate>(write);
            return true;
        }

        protected override void OnSessionBegin(ulong xrSession)
        {
            session = xrSession;
            available = null;
            FrameRateUnlocker.OnSessionReady();
        }

        protected override void OnSessionStateChange(int oldState, int newState)
        {
            if ((XrSessionState)newState == XrSessionState.Focused)
                FrameRateUnlocker.OnSessionReady();
        }

        protected override void OnSessionEnd(ulong xrSession) => ClearSession();

        protected override void OnSessionDestroy(ulong xrSession) => ClearSession();

        protected override void OnInstanceDestroy(ulong xrInstance)
        {
            ClearSession();
            enumerate = null;
            get = null;
            set = null;
        }

        private void ClearSession()
        {
            session = 0;
            available = null;
        }

        internal float[] Available
        {
            get
            {
                if (session == 0 || enumerate == null)
                    return null;
                if (available != null)
                    return available;
                if (
                    enumerate(session, 0, out var count, IntPtr.Zero) != 0
                    || count == 0
                    || count > 256
                )
                    return null;

                var buffer = Marshal.AllocHGlobal((int)count * sizeof(float));
                try
                {
                    if (
                        enumerate(session, count, out var size, buffer) != 0
                        || size == 0
                        || size > count
                    )
                        return null;
                    var result = new float[size];
                    Marshal.Copy(buffer, result, 0, result.Length);
                    available = result;
                    return result;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
        }

        internal float Current() =>
            session != 0 && get != null && get(session, out var rate) == 0 ? rate : 0f;

        internal bool Request(float rate) => session != 0 && set != null && set(session, rate) == 0;
    }
}
