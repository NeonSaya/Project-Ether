using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR; // 引用底层 XR 库

namespace OsuVR
{
    /// <summary>
    /// 震动管理器 (终极免拖拽版)
    /// 直接通过 Unity 底层 InputDevices API 发送指令，无需引用 Controller GameObject
    /// </summary>
    public class HapticManager : MonoBehaviour
    {
        public static HapticManager Instance { get; private set; }

        [Header("配置引用")]
        [Tooltip("请将创建的 HapticProfile 配置文件拖入此处")]
        public HapticProfile profile;

        [Header("Runtime Settings")]
        private bool hapticsEnabled = true;
        private float hapticIntensityMultiplier = 1.0f;
        private readonly float[] impactUntil = new float[2];

        // 缓存设备列表，避免每帧 GC (垃圾回收)
        private List<InputDevice> devices = new List<InputDevice>();

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);

                // Inspector 未配置时给默认配置兜底，避免第一次击打就 NRE
                if (profile == null)
                {
                    profile = ScriptableObject.CreateInstance<HapticProfile>();
                    Debug.LogWarning("[HapticManager] 未配置 HapticProfile，使用默认值兜底");
                }

                // 通常在进入打歌场景时才创建，需要主动补应用启动时已加载的设置。
                SettingsManager.Instance?.ApplyVRSettings();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        // =========================================================
        // 核心底层方法
        // =========================================================

#if UNITY_EDITOR
        // 编辑器可在设备边界截取脉冲，检查手别、强度和时长，避免向真实手柄发送测试震动。
        internal System.Action<XRNode, float, float> ImpulseOutput { get; set; }

        // 坐姿 Auto 触感预览（仅编辑器 Play 会话实例字段，退出 Play 即销毁）：0=现行，1=全停，2=仅 Finish 0.25 倍轻震
        internal int editorAutoHapticMode = 0;

        // 由预览入口一次性绑定的按手接管查询，避免每击查找 AutoPlayManager
        internal System.Func<XRNode, bool> editorAutoTakeoverQuery = null;

        private bool AllowEditorAutoHaptic(XRNode node, bool finishHit, ref float intensity)
        {
            // 强度 0 的停振信号与手打/交还手一律放行；仅在 Auto 真接管手上按档位过滤
            if (
                !Application.isPlaying
                || editorAutoHapticMode == 0
                || intensity <= 0f
                || editorAutoTakeoverQuery == null
                || !editorAutoTakeoverQuery(node)
            )
                return true;
            if (editorAutoHapticMode != 2 || !finishHit)
                return false;
            intensity *= 0.25f;
            return true;
        }
#endif

        /// <summary>
        /// 向指定节点 (左手/右手) 发送震动指令
        /// </summary>
        private void SendHaptic(
            XRNode node,
            float intensity,
            float duration,
            bool continuous = false,
            bool finishHit = false
        )
        {
            if (!hapticsEnabled)
                return;

            intensity *= hapticIntensityMultiplier;
#if UNITY_EDITOR
            if (!AllowEditorAutoHaptic(node, finishHit, ref intensity))
                return;
#endif
            // 同一手的滑动、旋转微震不得冲掉刚发出的击打、Tick 或奖励。停振始终立即生效。
            int hand = node == XRNode.RightHand ? 1 : 0;
            if (intensity <= 0f)
                impactUntil[hand] = 0f;
            else if (!continuous)
                impactUntil[hand] = Time.unscaledTime + duration;
            else if (Time.unscaledTime < impactUntil[hand])
                return;

#if UNITY_EDITOR
            if (ImpulseOutput != null)
            {
                ImpulseOutput(node, intensity, duration);
                return;
            }
#endif
            InputDevices.GetDevicesAtXRNode(node, devices);

            foreach (var device in devices)
                SendImpulse(device, intensity, duration);
        }

        internal static void PlayPreviewHaptic(
            bool isRightHand,
            float intensity,
            System.Action<XRNode, float, float> output = null
        )
        {
            if (intensity <= 0f)
                return;

            const float duration = 0.08f;
            var node = isRightHand ? XRNode.RightHand : XRNode.LeftHand;
#if UNITY_EDITOR
            if (output != null)
            {
                output(node, intensity, duration);
                return;
            }
#endif
            SendImpulse(InputDevices.GetDeviceAtXRNode(node), intensity, duration);
        }

        private static void SendImpulse(InputDevice device, float intensity, float duration)
        {
            if (
                device.isValid
                && device.TryGetHapticCapabilities(out var capabilities)
                && capabilities.supportsImpulse
            )
                device.SendHapticImpulse(0, intensity, duration);
        }

        // =========================================================
        // 单手震动接口 (供 NoteController 等调用)
        // =========================================================

        /// <summary>
        /// 根据 Osu 音效类型触发单手震动
        /// </summary>
        /// <param name="volume">0.0 ~ 1.0 的音量倍率</param>
        public void PlayHitHaptic(bool isRightHand, int hitSoundType, float volume)
        {
            // 1. 获取基础配置（按 HitSound Finish 标志判定终结音）
            HapticProfile.HapticData data = profile.NormalHit;
            bool finishHit = (hitSoundType & (int)HitSoundType.Finish) != 0;
            if (finishHit)
                data = profile.FinishHit;
            else if ((hitSoundType & 8) > 0)
                data = profile.ClapHit;
            else if ((hitSoundType & 2) > 0)
                data = profile.WhistleHit;

            // 2. 根据音量计算最终强度 (音量越小震动越弱，但不仅是线性，可以用平方让小声音更柔和)
            float finalIntensity = data.intensity * Mathf.Clamp01(volume);

            // 设定一个最小震动阈值，避免有声音却没震动 (可选)
            if (volume > 0.05f && finalIntensity < 0.1f)
                finalIntensity = 0.1f;

            // 3. 发送
            XRNode node = isRightHand ? XRNode.RightHand : XRNode.LeftHand;
            SendHaptic(node, finalIntensity, data.duration, finishHit: finishHit);
        }

        /// <summary>
        /// 播放滑条 Tick 震动
        /// </summary>
        /// <param name="volume">0.0 ~ 1.0 的音量倍率 (来自谱面 SampleVolume)</param>
        public void PlaySliderTick(bool isRightHand, float volume = 1.0f)
        {
            XRNode node = isRightHand ? XRNode.RightHand : XRNode.LeftHand;
            float finalIntensity = profile.SliderTick.intensity * Mathf.Clamp01(volume);
            SendHaptic(node, finalIntensity, profile.SliderTick.duration);
        }

        /// <summary>
        /// 持续微震 (用于 Slider 滑动 和 Spinner)
        /// 建议在 Update 中每帧调用
        /// </summary>
        public void PlayContinuous(bool isRightHand, float intensity)
        {
            XRNode node = isRightHand ? XRNode.RightHand : XRNode.LeftHand;
            // 持续震动其实是每帧发送一个极短的脉冲 (0.1s 是为了覆盖帧间隔)
            SendHaptic(node, intensity, 0.1f, continuous: true);
        }

        // =========================================================
        // 双手震动接口 (爽快感增强)
        // =========================================================

        /// <summary>
        /// 双手同时震动 (自定义强度)
        /// </summary>
        public void PlayHapticBoth(float intensity, float duration)
        {
            SendHaptic(XRNode.LeftHand, intensity, duration);
            SendHaptic(XRNode.RightHand, intensity, duration);
        }

        public void PlayHitHapticBoth(int hitSoundType, float volume)
        {
            HapticProfile.HapticData data = profile.NormalHit;

            bool finishHit = (hitSoundType & (int)HitSoundType.Finish) != 0;
            if (finishHit)
                data = profile.FinishHit;
            else if ((hitSoundType & 8) > 0)
                data = profile.ClapHit;
            else if ((hitSoundType & 2) > 0)
                data = profile.WhistleHit;

            float finalIntensity = data.intensity * Mathf.Clamp01(volume);

            if (volume > 0.05f && finalIntensity < 0.1f)
                finalIntensity = 0.1f;

            // 与原 PlayHapticBoth 同为左右各发一次，逐手传入 Finish 标志让预览按接管手分别过滤
            SendHaptic(XRNode.LeftHand, finalIntensity, data.duration, finishHit: finishHit);
            SendHaptic(XRNode.RightHand, finalIntensity, data.duration, finishHit: finishHit);
        }

        // =========================================================
        // 设置系统对接
        // =========================================================

        public void SetEnabled(bool enabled)
        {
            hapticsEnabled = enabled;
        }

        public void SetIntensity(float intensity)
        {
            hapticIntensityMultiplier = Mathf.Clamp01(intensity);
        }
    }
}
