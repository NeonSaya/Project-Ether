using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace OsuVR
{
    [RequireComponent(typeof(Collider))]
    public class SpinnerController : MonoBehaviour
    {
        [Header("数据引用")]
        public SpinnerObject spinnerData;

        [Header("视觉组件 - 核心")]
        public Transform discRotating;
        public Transform approachCircle;
        public GameObject warningObject;
        public Image meterImage;
        public TextMeshProUGUI bonusText;
        public Transform trackerRing;
        private TrailRenderer ringTrail;

        [Header("判定参数")]
        [Tooltip("旋转灵敏度倍率 (值越大，画一圈算的角度越多)")]
        public float rotationMultiplier = 1.1f; // 稍微降低一点，因为现在画小圈更容易了

        [Tooltip("转盘整体大小倍率")]
        public float scaleSize = 0.5f;

        [Tooltip("转速要求倍率：每秒需要转多少圈 (默认 5 圈)")]
        public float rotationsPerSecond = 5f;

        [Header("手感参数")]
        [Tooltip("虚拟圆心跟随速度：越小越容忍大范围移动，越大要求画圈更圆 (建议 2-5)")]
        public float centerFollowSpeed = 3.0f;

        [Tooltip("最小画圈半径：如果画的圈太小(原地抖动)，不计入旋转")]
        public float minDrawingRadius = 0.05f;

        [Tooltip("视觉平滑系数")]
        public float visualSmoothing = 20f;

        // --- 状态变量 ---
        public bool IsActive { get; private set; } = true;
        public float CurrentRPM { get; private set; } = 0f;
        public float Progress { get; private set; } = 0f;

        public bool isHovered = false;
        private RhythmGameManager gameManager;
        private float totalRotationAngle = 0f;
        private float currentVisualRotation = 0f;
        private float targetVisualRotation = 0f;
        private float angleRequirement = 0f;

        private static readonly Color MeterColor = new Color32(234, 176, 203, 255);
        private static readonly Color PrepareColor = new Color32(247, 214, 232, 255);
        private static readonly Color SpinColor = new Color32(145, 236, 226, 255);

        // 开转尺寸沿用旧版的 4 倍缩圈，收尾留在进度环外缘。
        private const float TimerStartScale = 4f;
        private const float TimerEndScale = 1.18f;

        private Image cueImage;
        private CanvasGroup cueGroup;
        private LocalizedText cueLabel;
        private TextMeshProUGUI cueText;
        private TMP_FontAsset cueFont;
        private Material cueOutline;
        private bool cueStarted;
        private double cueFadeTime;

        // RPM 计算
        private float leftRotation;
        private float rightRotation;
        private float fullSpeedRpm = 380f;

        // Bonus (奖励)
        private int bonusCount = 0;

        private IObjectPool<GameObject> myPool;

        // 指环对象池
        private Queue<Transform> ringPool = new Queue<Transform>();

        // 记录: <手柄, (上一帧角度, 上次时间, 虚拟圆心位置)>
        private Dictionary<RayController, HandState> handStates =
            new Dictionary<RayController, HandState>();

        // 定义一个结构体来存状态，比Tuple清晰
        private class HandState
        {
            public float lastAngle;
            public float lastTime;
            public Vector2 virtualCenter; // 这一只手的动态圆心
            public bool isInitialized;
            public Transform ringInstance;
            public TrailRenderer trail; // 是否刚进入
        }

        // 记录最大允许旋转角度（分数上限）
        private float maxPossibleRotation = 0f;

        // 下一次获得 Bonus 的阈值
        private float nextBonusThreshold = 0f;

        public void Initialize(
            SpinnerObject data,
            RhythmGameManager manager,
            IObjectPool<GameObject> pool,
            Vector3 fixPosition,
            float od
        )
        {
            BoxCollider boxCol = GetComponent<BoxCollider>();
            this.spinnerData = data;
            this.gameManager = manager;
            this.myPool = pool;

            transform.position = fixPosition;
            transform.rotation = Quaternion.LookRotation(
                transform.position - Camera.main.transform.position
            );
            transform.localScale = Vector3.one * scaleSize;

            // -------------------------------------------------------------
            // 🔥 [核心修改] Lazer 转盘算法
            // -------------------------------------------------------------

            // 1. 计算持续时间 (秒)
            float duration = (float)(data.EndTime - data.StartTime) / 1000f;

            // 2. 根据 OD 计算理论最大转速 (RPM)
            fullSpeedRpm = CalculateMaxRPM(od);

            // 3. 计算分数上限 (Max Angle)
            // 公式：最大总角度 = 持续时间 * (RPM / 60) * 360
            this.maxPossibleRotation = duration * (fullSpeedRpm / 60f) * 360f;

            // 4. 计算 "通关" (Hit 300) 所需的角度
            // 在 osu! 中，通关通常比满分容易得多。
            // 一般通关只需要达到最大值的 60% ~ 75% 即可 (这里设为 70%)
            this.angleRequirement = this.maxPossibleRotation * 0.7f;

            // [VR 特供修正]
            // 考虑到 VR 里抡胳膊比鼠标画圈累，我们可以加一个 "VR 难度系数"
            // 如果觉得太累，把这个系数调低 (比如 0.8f)
            float vrDifficultyFactor = 1.2f;
            this.maxPossibleRotation *= vrDifficultyFactor;
            this.angleRequirement *= vrDifficultyFactor;

            // 保底机制：极短的转盘至少要转 1 圈
            this.angleRequirement = Mathf.Max(this.angleRequirement, 360f);

            // 5. 初始化 Bonus
            // 只有转过了 angleRequirement 才能开始拿 Bonus
            // Bonus 每转一圈 (360度) 给一次
            this.nextBonusThreshold = this.angleRequirement + 360f;

            // -------------------------------------------------------------

            // 重置状态
            IsActive = true;
            CurrentRPM = 0f;
            Progress = 0f;
            totalRotationAngle = 0f;
            currentVisualRotation = 0f;
            targetVisualRotation = 0f;
            bonusCount = 0;
            ResetRotationInput();

            RecycleHandTrails();

            if (boxCol == null)
            {
                // 销毁旧的 (如 SphereCollider)
                Collider oldCol = GetComponent<Collider>();
                if (oldCol != null)
                    Destroy(oldCol);

                // 添加新的 BoxCollider
                boxCol = gameObject.AddComponent<BoxCollider>();
            }
            boxCol.size = new Vector3(20f, 20f, 0.01f);
            boxCol.isTrigger = true;
            PhysicsUtil.EnsureKinematicRigidbody(gameObject); // 移动碰撞体补 kinematic RB

            // UI 重置
            if (meterImage)
            {
                meterImage.fillAmount = 0f;
                meterImage.color = MeterColor;
            }
            if (discRotating)
                discRotating.localRotation = Quaternion.identity;
            ResetCue();
            UpdatePresentation(
                gameManager != null
                    ? gameManager.GetCurrentMusicTimeMs()
                    : data.StartTime - data.TimePreempt
            );
            if (bonusText)
            {
                bonusText.gameObject.SetActive(false);
                bonusText.text = "";
                if (MainMenuStyle.DisplayFont != null)
                {
                    bonusText.font = MainMenuStyle.DisplayFont;
                    bonusText.fontStyle = FontStyles.Normal;
                }
            }
            if (trackerRing)
            {
                // 尝试获取组件 (如果还没获取过)
                if (ringTrail == null)
                    ringTrail = trackerRing.GetComponent<TrailRenderer>();

                // 确保初始状态是关闭且干净的
                if (ringTrail != null)
                {
                    ringTrail.Clear(); // 清除旧轨迹
                    ringTrail.emitting = false; // 停止发射
                }
                trackerRing.gameObject.SetActive(false);
            }
        }

        void Update()
        {
            if (!IsActive || gameManager == null)
                return;
            if (gameManager.IsPaused)
            {
                OnGamePaused();
                return;
            }

            double currentTime = gameManager.GetCurrentMusicTimeMs();

            if (currentTime > spinnerData.EndTime)
            {
                FinishSpinner();
                return;
            }

            UpdatePresentation(currentTime);
            if (currentTime < spinnerData.StartTime)
                return;

            CleanUpInactiveHands();

            // 视觉平滑
            currentVisualRotation = Mathf.Lerp(
                currentVisualRotation,
                targetVisualRotation,
                Time.deltaTime * visualSmoothing
            );
            if (discRotating)
            {
                discRotating.localEulerAngles = new Vector3(0, 0, -currentVisualRotation);
            }

            // RPM 计算
            float rotation = leftRotation + rightRotation;
            if (Time.deltaTime > 0f)
            {
                float instantaneousRPM = rotation / (6f * Time.deltaTime);
                CurrentRPM = Mathf.Lerp(CurrentRPM, instantaneousRPM, Time.deltaTime * 5f);
            }

            if (meterImage && angleRequirement > 0)
            {
                Progress = totalRotationAngle / angleRequirement;
                meterImage.fillAmount = Mathf.Clamp01(Progress);
                if (Progress >= 1f)
                    meterImage.color = MainMenuStyle.Cyan;
            }

            // 总转速决定循环声，持续震动只发给本帧通过角度过滤的手。
            bool spinning = CurrentRPM > 50f;
            float intensity = Mathf.Clamp01(Progress);
            if (AudioManager.Instance != null)
                AudioManager.Instance.UpdateSpinnerLoop(spinning, intensity);
            var haptics = HapticManager.Instance;
            if (spinning && haptics != null && rotation > 0f)
            {
                // 保留进度带来的渐强，加速时提前增加少量反馈。双手按有效转角分担强度。
                float speed = Mathf.InverseLerp(50f, fullSpeedRpm, CurrentRPM);
                float level = Mathf.Lerp(intensity, speed, 0.35f);
                var profile = haptics.profile;
                float Strength(float angle) =>
                    Mathf.Lerp(
                        profile.SpinnerMinIntensity,
                        profile.SpinnerMaxIntensity,
                        level * Mathf.Sqrt(angle / rotation)
                    );
                if (leftRotation > 0f)
                    haptics.PlayContinuous(false, Strength(leftRotation));
                if (rightRotation > 0f)
                    haptics.PlayContinuous(true, Strength(rightRotation));
            }
            ResetRotationInput();

            // 奖励判定
            if (totalRotationAngle >= nextBonusThreshold)
            {
                AddBonus();
            }

            if (bonusText && bonusText.gameObject.activeSelf)
            {
                bonusText.transform.localScale = Vector3.Lerp(
                    bonusText.transform.localScale,
                    Vector3.one,
                    Time.deltaTime * 5f
                );
            }
        }

        private void ResetCue()
        {
            if (!warningObject)
                return;

            warningObject.SetActive(true);
            if (cueImage == null && warningObject.TryGetComponent(out cueImage))
            {
                cueGroup = warningObject.AddComponent<CanvasGroup>();
                cueGroup.blocksRaycasts = false;
                cueText = SongSelectionStyle.Label(
                    warningObject.transform,
                    "SpinnerInstruction",
                    MainMenuStyle.DisplayFont ?? MenuPageStyle.Font,
                    47,
                    TextAlignmentOptions.Center
                );
                cueText.fontStyle = FontStyles.Bold;
                var rect = cueText.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
                rect.anchoredPosition = new Vector2(0, -124);
                rect.sizeDelta = new Vector2(410, 90);
                cueLabel = cueText.gameObject.AddComponent<LocalizedText>();
            }

            cueStarted = false;
            cueFadeTime = double.PositiveInfinity;
            if (cueImage != null)
                SetCue(false);
        }

        private void SetCue(bool started)
        {
            cueStarted = started;
            cueImage.color = cueText.color = started ? SpinColor : PrepareColor;
            cueLabel.SetKey(started ? "ui_spinner_spin" : "ui_spinner_prepare");
        }

        private void OnDestroy()
        {
            if (cueOutline != null)
                Destroy(cueOutline);
        }

        private void UpdatePresentation(double musicTime)
        {
            double elapsed = musicTime - spinnerData.StartTime;
            if (approachCircle)
            {
                // 预备阶段保持最大尺寸，到开转时才随谱面时间收拢。
                float scale = TimerStartScale;
                if (elapsed > 0)
                {
                    double duration = spinnerData.EndTime - spinnerData.StartTime;
                    float progress = duration > 0 ? (float)(elapsed / duration) : 1f;
                    scale = Mathf.Lerp(TimerStartScale, TimerEndScale, progress);
                }
                approachCircle.localScale = new Vector3(scale, scale, 1f);
            }

            if (cueGroup == null || !warningObject.activeSelf)
                return;

            bool started = elapsed >= 0;
            if (cueStarted != started)
                SetCue(started);

            // 本地化切换字体时重建字形描边，其余帧复用。
            if (cueFont != cueText.font)
            {
                cueFont = cueText.font;
                if (cueOutline != null)
                    Destroy(cueOutline);
                cueOutline = GameplayUiStyle.OutlineHint(cueText);
            }

            if (!started)
            {
                float arrival = MenuReveal.EaseOut(
                    (float)(elapsed + spinnerData.TimePreempt) / 150f
                );
                cueGroup.alpha = Mathf.Lerp(0.76f, 1f, arrival);
                cueImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.91f, 1f, arrival);
                return;
            }

            // 转动明确之后才撤提示，避免一抖就看不见“画圈旋转”。
            if (
                totalRotationAngle >= 45f
                && elapsed >= 210f
                && double.IsPositiveInfinity(cueFadeTime)
            )
                cueFadeTime = musicTime;

            float fade = Mathf.Clamp01((float)(musicTime - cueFadeTime) / 130f);
            cueGroup.alpha = 1f - MenuReveal.EaseOut(fade);
            cueImage.rectTransform.localScale =
                Vector3.one * Mathf.Lerp(1.07f, 1f, MenuReveal.EaseOut((float)elapsed / 170f));
            if (fade >= 1f)
                warningObject.SetActive(false);
        }

        // =================================================================================
        // 🔥 核心旋转逻辑 (任意位置画圈版)
        // =================================================================================
        public void UpdateRotation(Vector3 hitPoint, RayController source)
        {
            if (!IsActive || (gameManager != null && gameManager.IsPaused))
                return;
            if (gameManager != null && spinnerData != null)
            {
                double time = gameManager.GetCurrentMusicTimeMs();
                if (time < spinnerData.StartTime || time > spinnerData.EndTime)
                    return;
            }

            // 1. 转为本地坐标 (Z轴由HitPoint决定，这里只取XY平面)
            Vector3 localPoint3D = transform.InverseTransformPoint(hitPoint);
            Vector2 currentPos = new Vector2(localPoint3D.x, localPoint3D.y);
            float currentTime = Time.time;

            // 2. 获取或初始化状态 (如果是新进来的手)
            if (!handStates.ContainsKey(source))
            {
                // 克隆指环视觉
                Transform newRing = null;
                TrailRenderer newTrail = null;

                // 只有当模板存在时才克隆
                if (trackerRing)
                {
                    // 优先从池里拿一个，如果没有才实例化新对象
                    if (ringPool.Count > 0)
                    {
                        newRing = ringPool.Dequeue();
                    }
                    else
                    {
                        newRing = Instantiate(trackerRing, transform);
                    }

                    newTrail = newRing.GetComponent<TrailRenderer>();
                    newRing.SetPositionAndRotation(
                        hitPoint - transform.forward * 0.01f,
                        transform.rotation
                    );
                    newRing.gameObject.SetActive(true);
                    if (newTrail != null)
                    {
                        newTrail.Clear(); // 清除旧数据
                        newTrail.emitting = true; // 开始发射
                        newTrail.startWidth = 0.010f;
                        newTrail.endWidth = 0f; // 结束宽度 (尖尾)
                        newTrail.time = 0.15f;
                    }
                }

                // 初始化并存入状态
                handStates[source] = new HandState
                {
                    lastTime = currentTime,
                    lastAngle = 0f, // 初始角度暂定0，反正第一帧不计算Delta
                    virtualCenter = currentPos, // 刚进来时，圆心就是当前点
                    isInitialized = false,
                    ringInstance = newRing, // 绑定视觉
                    trail = newTrail,
                };
            }

            // 获取当前手的状态
            HandState state = handStates[source];

            // 3. 🔥 [动态圆心逻辑]
            // 圆心会缓慢跟随手柄当前位置。
            // 如果你画圈，currentPos 始终围着 virtualCenter 转。
            // 如果你平移，virtualCenter 会跟过去。
            state.virtualCenter = Vector2.Lerp(
                state.virtualCenter,
                currentPos,
                Time.deltaTime * centerFollowSpeed
            );

            // 4. 计算相对于 "虚拟圆心" 的角度
            // 这样无论你在转盘的哪个角落画圈，只要你在绕着你的虚拟圆心转，就算数
            Vector2 direction = currentPos - state.virtualCenter;

            // [防抖] 如果画的半径太小 (比如只是手抖)，不计算角度，防止数值乱跳
            if (direction.magnitude < minDrawingRadius)
            {
                return;
            }

            // 计算角度 (Atan2 返回 -180 到 180)
            float currentAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

            // 5. 更新指环 (视觉反馈在击打点)
            if (state.ringInstance != null)
            {
                state.ringInstance.position = hitPoint;
                state.ringInstance.position -= transform.forward * 0.01f; // 防穿模，稍微浮起来
                state.ringInstance.rotation = transform.rotation;
            }

            // 6. 计算增量
            if (state.isInitialized && currentTime > state.lastTime)
            {
                float delta = currentAngle - state.lastAngle;

                // 处理 ±180 度跨越突变
                if (delta > 180f)
                    delta -= 360f;
                if (delta < -180f)
                    delta += 360f;

                // [限制] 物理过滤：防止追踪丢帧导致的瞬间180度跳变
                if (Mathf.Abs(delta) < 120f && Mathf.Abs(delta) > 0.01f)
                {
                    // 速度越快(delta越大)，加分越多
                    float validRotation = Mathf.Abs(delta) * rotationMultiplier;

                    totalRotationAngle += validRotation;
                    targetVisualRotation += validRotation;
                    if (source.isRightHand)
                        rightRotation += validRotation;
                    else
                        leftRotation += validRotation;
                }
            }
            else
            {
                state.isInitialized = true; // 第一帧只记录，不计算
            }

            // 7. 更新状态供下一帧使用
            state.lastAngle = currentAngle;
            state.lastTime = currentTime;
        }

        private void ResetRotationInput()
        {
            leftRotation = rightRotation = 0f;
        }

        public void OnGamePaused()
        {
            // 保留已累计角度，只丢弃暂停前的输入轨迹和瞬时转速。
            RecycleHandTrails();
            isHovered = false;
            ResetRotationInput();
            CurrentRPM = 0f;
            AudioManager.Instance?.UpdateSpinnerLoop(false, 0f);
        }

        private void RecycleHandTrails()
        {
            foreach (var state in handStates.Values)
            {
                if (state.trail != null)
                {
                    state.trail.emitting = false;
                    state.trail.Clear();
                }
                if (state.ringInstance != null)
                {
                    state.ringInstance.gameObject.SetActive(false);
                    ringPool.Enqueue(state.ringInstance);
                }
            }
            handStates.Clear();
        }

        private void CleanUpInactiveHands()
        {
            float currentTime = Time.time;
            List<RayController> toRemove = null;

            foreach (var kvp in handStates)
            {
                // 超时判断
                if (currentTime - kvp.Value.lastTime > 0.1f)
                {
                    if (toRemove == null)
                        toRemove = new List<RayController>();
                    toRemove.Add(kvp.Key);
                }
            }

            if (toRemove != null)
            {
                foreach (var hand in toRemove)
                {
                    var state = handStates[hand];
                    if (state.ringInstance != null)
                    {
                        if (state.trail != null)
                        {
                            state.trail.emitting = false;
                            state.trail.Clear();
                        }

                        state.ringInstance.gameObject.SetActive(false);
                        ringPool.Enqueue(state.ringInstance);
                    }
                    handStates.Remove(hand);
                }
            }

            if (handStates.Count == 0 && trackerRing && trackerRing.gameObject.activeSelf)
            {
                if (ringTrail != null)
                {
                    ringTrail.emitting = false;
                    ringTrail.Clear();
                }
                trackerRing.gameObject.SetActive(false);
            }
        }

        // 计算 RPM 的辅助函数
        float CalculateMaxRPM(float od)
        {
            if (od < 5)
                return 250f + (od * 26f); // (380-250)/5 = 26
            return 380f + ((od - 5f) * 10f); // (430-380)/5 = 10
        }

        private void AddBonus()
        {
            // 1. 推进阈值，确保下一圈还能触发
            nextBonusThreshold += 360f;

            // 2. 震动反馈 (始终保留，保持手感)
            if (HapticManager.Instance != null)
            {
                HapticManager.Instance.PlayHapticBoth(0.4f, 0.05f);
            }

            // 3. 判断是否已达到分数上限
            bool isCapped = totalRotationAngle > maxPossibleRotation;

            // 4. 更新 UI 和 分数
            if (isCapped)
            {
                // --- 达到上限状态 ---
                if (bonusText)
                {
                    bonusText.gameObject.SetActive(true);
                    bonusText.text = LocalizationManager.GetText("ui_max");
                    bonusText.color = MainMenuStyle.Amber;
                    bonusText.transform.localScale = Vector3.one * 1.11f;
                }
            }
            else
            {
                // --- 正常加分状态 ---
                bonusCount++;
                if (bonusText)
                {
                    bonusText.gameObject.SetActive(true);
                    bonusText.text = (bonusCount * 50).ToString();
                    bonusText.color = MainMenuStyle.Foreground;
                    bonusText.transform.localScale = Vector3.one * 1.11f;
                }

                // 加分
                if (gameManager != null && gameManager.scoreManager != null)
                {
                    gameManager.scoreManager.RegisterBonus(50);
                }
            }
        }

        private void FinishSpinner()
        {
            bool wasActive = IsActive;
            IsActive = false;
            if (angleRequirement > 0)
                Progress = totalRotationAngle / angleRequirement;
            else
                Progress = 1.0f;

            if (AudioManager.Instance != null)
                AudioManager.Instance.UpdateSpinnerLoop(false, 0);
            if (HapticManager.Instance != null)
            {
                HapticManager.Instance.PlayContinuous(true, 0f);
                HapticManager.Instance.PlayContinuous(false, 0f);
            }
            // 音量 = TimingPoint音量 × 样本倍率
            float vol = (spinnerData.TimingPointVolume / 100f) * (spinnerData.SampleVolume / 100f);
            // 转盘完成由双手共享，视觉反馈只在首次结束且命中成功时发送。
            if (wasActive && Progress > 0.5f && gameManager != null && !gameManager.IsPaused)
            {
                RayHitFeedback.NotifyHit(false, discRotating != null ? discRotating : transform);
                RayHitFeedback.NotifyHit(true, discRotating != null ? discRotating : transform);
            }
            // 判定逻辑
            if (Progress >= 1.0f)
            {
                if (AudioManager.Instance != null)
                    AudioManager.Instance.PlayHitSound(spinnerData);

                if (HapticManager.Instance != null)
                    // 双手震动，因为转盘通常很激烈
                    HapticManager.Instance.PlayHitHapticBoth((int)spinnerData.HitSound, vol);

                if (CodeOnlyVFX.Instance != null)
                {
                    CodeOnlyVFX.Instance.PlaySpinnerClear(transform.position);
                }

                gameManager.OnNoteHit(spinnerData, 1.0f);
            }
            else if (Progress > 0.8f)
                gameManager.OnNoteHit(spinnerData, 0.7f);
            else if (Progress > 0.5f)
                gameManager.OnNoteHit(spinnerData, 0.3f);
            else
                gameManager.OnNoteMiss(spinnerData);

            RecycleHandTrails();
            if (myPool != null)
                myPool.Release(gameObject);
            else
                Destroy(gameObject);
        }
    }
}
