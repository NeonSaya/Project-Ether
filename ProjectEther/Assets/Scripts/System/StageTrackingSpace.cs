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

        Transform offset;
        Transform head;
        Vector3 eye;
        XRInputSubsystem source;
        bool waiting;
        bool originChanged;
        double previousTime;
        Pose previousPose;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession() => referenceDevice = null;

        void Awake()
        {
            var rig = GetComponent<XROrigin>();
            head = rig.Camera.transform;
            offset = rig.CameraFloorOffsetObject.transform;
            eye = offset.localPosition;
            // Core Utils 在 Device 模式下会在每个新 Rig 的 Start 请求系统重置。
            // 只接管该组件的原点初始化；三个 TrackedPoseDriver 仍由输入系统驱动。
            rig.enabled = false;
        }

        void OnEnable()
        {
            var inputs = new List<XRInputSubsystem>();
            SubsystemManager.GetSubsystems(inputs);
            foreach (var input in inputs)
            {
                if (!input.running)
                    continue;
                source = input;
                source.trackingOriginUpdated += OnOriginChanged;
                break;
            }
            InputSystem.onDeviceChange += OnDeviceChange;
            if (referenceDevice != null && referenceDevice.added)
            {
                ApplyReference();
                if (source == null || source.GetTrackingOriginMode() == referenceMode)
                    return;
            }
            WaitForTracking();
        }

        void OnDisable()
        {
            if (source != null)
                source.trackingOriginUpdated -= OnOriginChanged;
            source = null;
            InputSystem.onDeviceChange -= OnDeviceChange;
            StopWaiting();
        }

        void OnDeviceChange(UnityEngine.InputSystem.InputDevice device, InputDeviceChange change)
        {
            if (device == referenceDevice && change == InputDeviceChange.Removed)
            {
                referenceDevice = null;
                WaitForTracking();
            }
        }

        void OnOriginChanged(XRInputSubsystem input)
        {
            if (referenceDevice == null || originChanged)
                return;
            // 通知可能早于新的头显样本。同一空间的重复通知不能吃掉正常的探身。
            previousTime = referenceDevice.lastUpdateTime;
            previousPose = new Pose(head.localPosition, head.localRotation);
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
            waiting = originChanged = false;
        }

        void ReadPose()
        {
            var hmd = InputSystem.GetDevice<XRHMD>();
            if (
                hmd == null
                || !hmd.isTracked.isPressed
                || ((InputTrackingState)hmd.trackingState.ReadValue() & FullPose) != FullPose
                || (originChanged && hmd.lastUpdateTime <= previousTime)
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
            if (
                originChanged
                && mode == referenceMode
                && Vector3.Distance(previousPose.position, position) < .05f
                && Quaternion.Angle(previousPose.rotation, rotation) < 5f
            )
            {
                StopWaiting();
                return;
            }

            referenceDevice = hmd;
            referenceMode = mode;
            reference = new Pose(position, Quaternion.Inverse(Quaternion.LookRotation(forward)));
            ApplyReference();
            StopWaiting();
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
