using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using InputTrackingState = UnityEngine.XR.InputTrackingState;

namespace OsuVR
{
    internal sealed class DeleteConfirmButton : Button
    {
        // 在按钮平面上使用实际米数，避免 Canvas 缩放或像素密度改变门槛。
        private const float ExitMargin = .016f;
        private const float MoveDistanceSquared = .012f * .012f;
        private const float TurnCosine = .9999619f; // 射线离开平面时，约半度的转向才计为移动。
        internal static readonly object LegacyMouseSource = new object();
        private static readonly List<(RayController Owner, object Device)> Removed =
            new List<(RayController, object)>();
        private static readonly List<DeleteConfirmButton> Visible = new List<DeleteConfirmButton>();
        private static readonly ConditionalWeakTable<TrackedDevice, TrackingObservation> Tracking =
            new ConditionalWeakTable<TrackedDevice, TrackingObservation>();
        private static long trackingRevision;

        private readonly Dictionary<(RayController Owner, object Device), HandAim> hands =
            new Dictionary<(RayController, object), HandAim>();
        private Matrix4x4 buttonToWorld;
        private Matrix4x4 worldToButton;
        private Rect localBounds;
        private bool hasGeometry;
        private Plane plane;
        private Rect clearBounds;
        private Vector2 metersPerUnit;
        private bool focused = true;
        private bool paused;
        private bool shown;

        private struct HandAim
        {
            internal Transform Source;
            internal Transform Reference;
            internal Matrix4x4 ReferenceToWorld;
            internal Ray Witness;
            internal bool HasExited;
            internal long TrackingRevision;
            internal bool TrackingLost;
        }

        private sealed class TrackingObservation
        {
            private int current;
            private int reported;
            internal long Revision { get; private set; }
            internal bool Lost => (reported & ~current) != 0;

            internal void Read(TrackedDevice device)
            {
                const int pose = (int)(InputTrackingState.Position | InputTrackingState.Rotation);
                const int tracked = 1 << 2;
                int signals = (device.trackingState?.ReadValue() ?? 0) & pose;
                if (device.isTracked?.isPressed == true)
                    signals |= tracked;

                if (signals == current)
                    return;

                current = signals;
                // 只要求设备曾实际报告过的信号。只报旋转或始终不报的设备继续可用。
                reported |= signals;
                Revision = ++trackingRevision;
            }
        }

        internal static bool HasVisibleConfirmation => Visible.Count != 0;

        internal void BeginConfirmation()
        {
            if (Visible.Contains(this))
                return;

            shown = true;
            if (!RefreshGeometry())
                return;

            if (Visible.Count == 0)
                InputSystem.onDeviceChange += OnDeviceChange;
            Visible.Add(this);
            CaptureHands();
        }

        private bool RefreshGeometry()
        {
            var rect = (RectTransform)transform;
            var localToWorld = rect.localToWorldMatrix;
            var bounds = rect.rect;
            if (hasGeometry && buttonToWorld.Equals(localToWorld) && localBounds.Equals(bounds))
                return true;

            // 窗口被重排时，旧世界平面上的见证全部失效。
            hands.Clear();
            buttonToWorld = localToWorld;
            localBounds = bounds;
            worldToButton = rect.worldToLocalMatrix;
            plane = new Plane(rect.forward, rect.position);
            metersPerUnit = new Vector2(
                localToWorld.MultiplyVector(Vector3.right).magnitude,
                localToWorld.MultiplyVector(Vector3.up).magnitude
            );
            clearBounds = bounds;
            hasGeometry =
                metersPerUnit.x > 0f
                && metersPerUnit.y > 0f
                && bounds.width > 0f
                && bounds.height > 0f;
            if (!hasGeometry)
                return false;

            clearBounds.xMin -= ExitMargin / metersPerUnit.x;
            clearBounds.xMax += ExitMargin / metersPerUnit.x;
            clearBounds.yMin -= ExitMargin / metersPerUnit.y;
            clearBounds.yMax += ExitMargin / metersPerUnit.y;
            return true;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (shown)
                BeginConfirmation();
        }

        private void CaptureHands()
        {
            hands.Clear();
            if (!focused || paused || !RefreshGeometry())
                return;

            // 按实际射线记录两手，不依赖开窗时的命中图元或悬停事件。
            foreach (
                var owner in FindObjectsByType<RayController>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None
                )
            )
            {
                var source = owner.visualRay;
                if (owner.gameObject.activeInHierarchy && source != null)
                    RecordSources(owner, new Ray(source.position, source.forward));
            }
        }

        protected override void OnDisable()
        {
            hands.Clear();
            if (Visible.Remove(this) && Visible.Count == 0)
                InputSystem.onDeviceChange -= OnDeviceChange;
            base.OnDisable();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            focused = hasFocus;
            if (Visible.Contains(this))
                CaptureHands();
        }

        private void OnApplicationPause(bool isPaused)
        {
            paused = isPaused;
            if (Visible.Contains(this))
                CaptureHands();
        }

        private static void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (
                change != InputDeviceChange.Added
                && change != InputDeviceChange.Removed
                && change != InputDeviceChange.Disconnected
                && change != InputDeviceChange.Disabled
                && change != InputDeviceChange.Reconnected
                && change != InputDeviceChange.Enabled
                && change != InputDeviceChange.UsageChanged
                && change != InputDeviceChange.ConfigurationChanged
            )
                return;

            foreach (var button in Visible)
            {
                // 设备事件少见，只清除变化来源的见证。
                foreach (var key in button.hands.Keys)
                    if (
                        key.Device == device
                        || (device is Mouse && key.Device == LegacyMouseSource)
                    )
                        Removed.Add(key);
                button.RemoveAims();
            }
        }

        internal static void ForgetAim(RayController owner)
        {
            foreach (var button in Visible)
            {
                foreach (var key in button.hands.Keys)
                    if (key.Owner == owner)
                        Removed.Add(key);
                button.RemoveAims();
            }
        }

        private void RemoveAims()
        {
            foreach (var key in Removed)
                hands.Remove(key);
            Removed.Clear();
        }

        internal static void ObserveAim(RayController owner, Ray ray)
        {
            foreach (var button in Visible)
                if (button.focused && !button.paused && button.RefreshGeometry())
                    button.RecordSources(owner, ray);
        }

        private void RecordSources(RayController owner, Ray ray)
        {
            var source = owner.visualRay;
            var controls = owner.DeleteAimControls;
            long mouseRevision = 0;
            bool mouseTrackingLost = false;
            for (int i = 0; i < controls.Count; i++)
            {
                var device = controls[i].device;
                if (!device.added || !device.enabled)
                    continue;

                TrackingObservation tracking = null;
                if (device is TrackedDevice tracked)
                {
                    tracking = Tracking.GetValue(tracked, _ => new TrackingObservation());
                    tracking.Read(tracked);
                }

                long revision = tracking?.Revision ?? 0;
                bool lost = tracking?.Lost == true;
                Record(owner, source, device, ray, revision, lost);
                // 鼠标用本 RayController 的射线。另一只手的追踪变化不参与。
                if (revision > mouseRevision)
                    mouseRevision = revision;
                mouseTrackingLost |= lost;
            }

            var mouse = owner.GetDeleteMouseSource();
            if (mouse != null)
                Record(owner, source, mouse, ray, mouseRevision, mouseTrackingLost);
        }

        private void Record(
            RayController owner,
            Transform source,
            object device,
            Ray ray,
            long revision,
            bool trackingLost
        )
        {
            var key = (owner, device);
            // 两手的 RayController 直接位于 Camera Offset，追踪原点改写不计作手部动作。
            var reference = owner.transform.parent;
            var referenceToWorld =
                reference != null ? reference.localToWorldMatrix : Matrix4x4.identity;
            if (
                !hands.TryGetValue(key, out var state)
                || state.Source != source
                || state.TrackingRevision != revision
                || state.TrackingLost != trackingLost
                || state.Reference != reference
                || !state.ReferenceToWorld.Equals(referenceToWorld)
            )
            {
                state = new HandAim
                {
                    Source = source,
                    Reference = reference,
                    ReferenceToWorld = referenceToWorld,
                    Witness = ray,
                    TrackingRevision = revision,
                    TrackingLost = trackingLost,
                    HasExited = !trackingLost && IsClearlyOutside(ray),
                };
                hands[key] = state;
            }
            else if (
                !trackingLost
                && !state.HasExited
                && IsClearlyOutside(ray)
                && HasMoved(state.Witness, ray)
            )
            {
                state.HasExited = true;
                state.Witness = ray;
                hands[key] = state;
            }
        }

        private bool TryProject(Ray ray, out Vector2 point)
        {
            point = default;
            if (!plane.Raycast(ray, out float distance))
                return false;

            var local = worldToButton.MultiplyPoint3x4(ray.GetPoint(distance));
            point = new Vector2(local.x, local.y);
            return true;
        }

        private bool IsClearlyOutside(Ray ray) =>
            !TryProject(ray, out var point) || !clearBounds.Contains(point);

        private bool HasMoved(Ray baseline, Ray current)
        {
            if (TryProject(baseline, out var first) && TryProject(current, out var last))
                return Vector2.Scale(last - first, metersPerUnit).sqrMagnitude
                    >= MoveDistanceSquared;

            return (current.origin - baseline.origin).sqrMagnitude >= MoveDistanceSquared
                || Vector3.Dot(baseline.direction, current.direction) < TurnCosine;
        }

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (
                !focused
                || paused
                || !isActiveAndEnabled
                || !IsInteractable()
                || !Visible.Contains(this)
                || eventData
                    is not RayPointerEventData
                    {
                        Controller: { } owner,
                        DeletePressSource: { } device,
                        button: PointerEventData.InputButton.Left,
                    }
                || owner == null
                || owner.visualRay == null
                || !RefreshGeometry()
            )
                return;

            var source = owner.visualRay;
            var ray = new Ray(source.position, source.forward);
            RecordSources(owner, ray);
            // uGUI 已命中当前按钮。追踪恢复后的首个样本只用于重建基准。
            if (
                hands.TryGetValue((owner, device), out var state)
                && !state.TrackingLost
                && state.HasExited
                && HasMoved(state.Witness, ray)
            )
                base.OnPointerClick(eventData);
        }

        // 键盘和焦点导航不携带手柄射线，不能绕过移动确认。
        public override void OnSubmit(BaseEventData eventData) { }
    }
}
