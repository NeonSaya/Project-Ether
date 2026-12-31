using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using OculusPerformance = Unity.XR.Oculus.Performance;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
#endif

namespace OsuVR
{
    public class FrameRateUnlocker : MonoBehaviour
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        const int GWL_STYLE = -16;
        const int WS_MAXIMIZEBOX = 0x00010000;
        const int WS_THICKFRAME = 0x00040000; // 可拖拽缩放边框

        static void MakeWindowResizable()
        {
            IntPtr hwnd = GetActiveWindow();
            if (hwnd == IntPtr.Zero)
                return;
            int style = GetWindowLong(hwnd, GWL_STYLE);
            style |= WS_THICKFRAME | WS_MAXIMIZEBOX;
            SetWindowLong(hwnd, GWL_STYLE, style);
        }
#endif

        private static FrameRateUnlocker instance;
        private Coroutine check;
        private bool started;
        private bool paused;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private IEnumerator Start()
        {
            if (instance != this)
                yield break;

            started = true;
            QualitySettings.maxQueuedFrames = 1;
            ApplyFramePolicy();

            if (
                Application.platform == RuntimePlatform.WindowsPlayer
                || Application.platform == RuntimePlatform.WindowsEditor
            )
            {
                Screen.fullScreenMode = FullScreenMode.Windowed;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                yield return null;
                MakeWindowResizable();
#endif
            }
        }

        // 切档时 Unity 会重新载入画质档内的垂直同步设置。四档都让 XR 运行时调度每一帧。
        internal static void ApplyFramePolicy()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            OnDemandRendering.renderFrameInterval = 1;
            OnSessionReady();
        }

        private void OnApplicationPause(bool isPaused)
        {
            paused = isPaused;
            if (isPaused)
                CancelCheck();
            else if (started)
                ApplyFramePolicy();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused && started && !paused)
                ApplyFramePolicy();
        }

        private void OnEnable()
        {
            if (started)
                ScheduleCheck();
        }

        private void OnDisable() => CancelCheck();

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        private void CancelCheck()
        {
            if (check == null)
                return;
            StopCoroutine(check);
            check = null;
        }

        internal static void OnSessionReady()
        {
            if (instance != null)
                instance.ScheduleCheck();
        }

        private void ScheduleCheck()
        {
            if (
                !started
                || paused
                || !isActiveAndEnabled
                || Application.platform != RuntimePlatform.Android
            )
                return;

            // 启动、切场和摘戴可能连续发出通知。只保留最后一次，等显示子系统就绪。
            CancelCheck();
            check = StartCoroutine(RefreshDisplay());
        }

        // 运行时给出的顺序不固定。原样使用小数频率，不取整，也不改写 SDK 的缓存数组。
        internal static float HighestRate(float[] available, float below)
        {
            float best = 0;
            if (available != null)
                foreach (float rate in available)
                    if (rate > best && rate < below)
                        best = rate;
            return best;
        }

        private IEnumerator RefreshDisplay()
        {
            var wait = new WaitForSecondsRealtime(0.5f);
            for (int attempt = 0; attempt < 16; attempt++)
            {
                yield return wait;
                var settings = XRGeneralSettings.Instance;
                var manager = settings != null ? settings.Manager : null;
                var loader = manager != null ? manager.activeLoader : null;
                if (loader == null)
                    continue;
                var display = loader.GetLoadedSubsystem<XRDisplaySubsystem>();
                if (display == null || !display.running)
                    continue;

                var rates = new DisplayRates(loader, display);
                float[] available = rates.Available();
                float highest = HighestRate(available, float.PositiveInfinity);
                if (highest <= 0)
                {
                    if (attempt == 15)
                        Debug.LogWarning(
                            $"[FrameRate] {loader.name} 无可用频率列表，读回 {rates.Current():F2} Hz"
                        );
                    continue;
                }

                float current = rates.Current();
                Debug.Log(
                    $"[FrameRate] {loader.name} 可用 [{string.Join(", ", available)}] Hz，当前 {current:F2} Hz"
                );
                for (float target = highest; target > 0; target = HighestRate(available, target))
                {
                    // 已在最高档时不重复请求，拒绝后的备选也不得把当前刷新率降下来。
                    if (current >= target - 0.1f)
                        break;
                    if (!rates.Request(target))
                    {
                        Debug.LogWarning($"[FrameRate] 运行时拒绝 {target:F2} Hz");
                        current = rates.Current();
                        if (current <= 0)
                            break;
                        continue;
                    }

                    Debug.Log($"[FrameRate] 已请求 {target:F2} Hz，等待读回");
                    // 请求成功只表示运行时收到了请求。实际切换可能要等几帧。
                    for (int poll = 0; poll < 5; poll++)
                    {
                        yield return wait;
                        if (manager == null || manager.activeLoader != loader || !display.running)
                            break;
                        current = rates.Current();
                        if (current >= target - 0.1f)
                            break;
                    }
                    if (current <= 0 || current >= target - 0.1f)
                        break;
                    if (manager == null || manager.activeLoader != loader || !display.running)
                        break;
                    Debug.LogWarning($"[FrameRate] {target:F2} Hz 未生效，读回 {current:F2} Hz");
                }

                if (manager == null || manager.activeLoader != loader || !display.running)
                    continue;
                if (current >= highest - 0.1f)
                    Debug.Log($"[FrameRate] 已确认最高刷新率 {current:F2} Hz");
                else
                    Debug.LogWarning(
                        $"[FrameRate] 最高 {highest:F2} Hz，实际 {current:F2} Hz（0 表示暂不可读）"
                    );
                check = null;
                yield break;
            }
            Debug.LogWarning("[FrameRate] 未取得头显支持的刷新率，继续使用运行时设置");
            check = null;
        }

        // Quest 及由 OVRPort 转换的 PICO 包优先走实际加载的 Oculus XR。
        // 仅在 Unity OpenXR 接管时使用该会话自己的扩展，不跨加载器传递句柄。
        private readonly struct DisplayRates
        {
            private readonly XRDisplaySubsystem display;
            private readonly bool oculus;
            private readonly DisplayRefreshRateFeature openXR;

            internal DisplayRates(XRLoader loader, XRDisplaySubsystem display)
            {
                this.display = display;
                oculus = loader is Unity.XR.Oculus.OculusLoader;
                openXR =
                    loader is OpenXRLoader
                        ? OpenXRSettings.Instance.GetFeature<DisplayRefreshRateFeature>()
                        : null;
            }

            internal float[] Available()
            {
                if (oculus)
                    return OculusPerformance.TryGetAvailableDisplayRefreshRates(out var rates)
                        ? rates
                        : null;
                return openXR != null ? openXR.Available : null;
            }

            internal bool Request(float rate) =>
                oculus
                    ? OculusPerformance.TrySetDisplayRefreshRate(rate)
                    : openXR != null && openXR.Request(rate);

            internal float Current()
            {
                float rate = 0;
                if (oculus && OculusPerformance.TryGetDisplayRefreshRate(out rate) && Valid(rate))
                    return rate;
                if (openXR != null)
                {
                    rate = openXR.Current();
                    if (Valid(rate))
                        return rate;
                }
                return display.TryGetDisplayRefreshRate(out rate) && Valid(rate) ? rate : 0f;
            }

            private static bool Valid(float rate) => rate > 0f && !float.IsInfinity(rate);
        }
    }
}
