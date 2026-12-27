using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

namespace OsuVR
{
    /// <summary>六个场景各自创建 Rig，但同一次游玩的原点只取一次。</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(XROrigin))]
    public sealed class StageTrackingSpace : MonoBehaviour
    {
        const InputTrackingState FullPose =
            InputTrackingState.Position | InputTrackingState.Rotation;
        static XRHMD referenceDevice;
        static Pose reference;
        static TrackingOriginModeFlags referenceMode;

        // 原点通知可能发生在切场前，新的姿态样本却由下一个 Rig 接收。
        static bool originChanged;
        static double previousTime;
        static Pose previousPose;

        Transform offset;
        Vector3 eye;
        readonly List<XRInputSubsystem> inputs = new List<XRInputSubsystem>();
        XRInputSubsystem source;
        double nextSourceCheck;
        bool waiting;

        // 无头显的编辑器直接使用场景相机。
        internal bool AwaitingPose =>
            waiting && (source != null || InputSystem.GetDevice<XRHMD>() != null);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession()
        {
            referenceDevice = null;
            originChanged = false;
        }

        void Awake()
        {
            var rig = GetComponent<XROrigin>();
            offset = rig.CameraFloorOffsetObject.transform;
            eye = offset.localPosition;
            // Core Utils 在 Device 模式下会在每个新 Rig 的 Start 请求系统重置。
            // 只接管该组件的原点初始化；三个 TrackedPoseDriver 仍由输入系统驱动。
            rig.enabled = false;
        }

        void OnEnable()
        {
            RefreshSource();
            InputSystem.onDeviceChange += OnDeviceChange;
            if (referenceDevice != null && referenceDevice.added)
                ApplyReference();
            else
                ResetSession();

            // 复用参考的 Rig 也要等一次输入更新，不能把预制体的初始相机位置当作眼位。
            WaitForTracking();
        }

        // 部分设备先创建 Rig，运行时稍后才启动或在唤醒时替换。即使已经读到头姿也要补订阅。
        void Update()
        {
            if (Time.realtimeSinceStartupAsDouble >= nextSourceCheck)
                RefreshSource();
        }

        void RefreshSource()
        {
            nextSourceCheck = Time.realtimeSinceStartupAsDouble + 0.5;
            if (source != null && source.running)
                return;

            if (source != null)
                source.trackingOriginUpdated -= OnOriginChanged;
            source = null;
            inputs.Clear();
            SubsystemManager.GetSubsystems(inputs);
            foreach (var input in inputs)
            {
                if (!input.running)
                    continue;
                source = input;
                source.trackingOriginUpdated += OnOriginChanged;
                // 重新核对原点模式，沿用同一设备、同一模式已有的站位。
                WaitForTracking();
                break;
            }
        }

        void OnDisable()
        {
            if (source != null)
                source.trackingOriginUpdated -= OnOriginChanged;
            source = null;
            inputs.Clear();
            InputSystem.onDeviceChange -= OnDeviceChange;
            StopWaiting();
        }

        void OnDeviceChange(UnityEngine.InputSystem.InputDevice device, InputDeviceChange change)
        {
            if (
                device == referenceDevice
                && change is InputDeviceChange.Removed or InputDeviceChange.Disconnected
            )
            {
                ResetSession();
                nextSourceCheck = 0;
                WaitForTracking();
            }
        }

        void OnOriginChanged(XRInputSubsystem input)
        {
            if (referenceDevice == null || originChanged)
                return;
            // 通知可能早于新的头显样本。同一空间的重复通知不能吃掉正常的探身。
            previousTime = referenceDevice.lastUpdateTime;
            previousPose = new Pose(
                referenceDevice.centerEyePosition.ReadValue(),
                referenceDevice.centerEyeRotation.ReadValue()
            );
            originChanged = true;
            WaitForTracking();
        }

        void WaitForTracking()
        {
            if (waiting)
                return;
            waiting = true;
            InputSystem.onAfterUpdate += ReadPose;
        }

        void StopWaiting()
        {
            InputSystem.onAfterUpdate -= ReadPose;
            waiting = false;
        }

        void ReadPose()
        {
            var hmd = InputSystem.GetDevice<XRHMD>();
            if (
                hmd == null
                || !hmd.isTracked.isPressed
                || ((InputTrackingState)hmd.trackingState.ReadValue() & FullPose) != FullPose
                || (originChanged && hmd == referenceDevice && hmd.lastUpdateTime <= previousTime)
            )
                return;

            var position = hmd.centerEyePosition.ReadValue();
            var rotation = hmd.centerEyeRotation.ReadValue();
            if (
                !float.IsFinite(position.sqrMagnitude)
                || !(Mathf.Abs(Quaternion.Dot(rotation, rotation) - 1f) < .01f)
            )
                return;
            var forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < .01f)
                return;

            var mode = source?.GetTrackingOriginMode() ?? TrackingOriginModeFlags.Unknown;
            bool reuse = hmd == referenceDevice && (source == null || mode == referenceMode);
            bool keepReference =
                reuse
                && (
                    !originChanged
                    || (
                        Vector3.Distance(previousPose.position, position) < .05f
                        && Quaternion.Angle(previousPose.rotation, rotation) < 5f
                    )
                );
            originChanged = false;
            StopWaiting();
            if (keepReference)
                return;

            referenceDevice = hmd;
            referenceMode = mode;
            reference = new Pose(position, Quaternion.Inverse(Quaternion.LookRotation(forward)));
            ApplyReference();
        }

        void ApplyReference()
        {
            // 头和双手共用刚体变换。相对位移保持一比一，俯仰和侧倾不参与校准。
            offset.SetLocalPositionAndRotation(
                eye - reference.rotation * reference.position,
                reference.rotation
            );
        }
    }
}
