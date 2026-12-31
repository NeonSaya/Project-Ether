using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit;

namespace OsuVR
{
    /// <summary>
    /// 自动演奏管理器：实现 AI 自动游玩功能，支持拟人化手部动作
    /// 双手分配谱面任务，按音乐时间在待机、接球和跟随之间过渡。
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class AutoPlayManager : MonoBehaviour
    {
        [Header("核心引用")]
        [Tooltip("节奏游戏管理器，用于获取音符列表和游戏时间")]
        public RhythmGameManager gameManager;

        [Tooltip("左手射线控制器")]
        public RayController leftRay;

        [Tooltip("右手射线控制器")]
        public RayController rightRay;

        private Camera _cachedMainCam;

        [Header("拟人化参数 (Lazy Relax Style)")]
        [Tooltip("模拟头部高度（米），用于计算肩膀位置")]
        public float simulatedHeadHeight = 0.0f;

        [Tooltip("手臂基础伸展长度（米），打击和出张时会继续前伸")]
        public float armExtension = 0.25f;

        /// <summary>
        /// 自动手控制器：封装单只手的所有状态和行为
        /// </summary>
        private class AutoHand
        {
            public RayController controller;
            public Transform transform;
            public Transform originalParent;

            // 保存用户原始设置，暂停时恢复给玩家
            public RayController.ControlMode userMode;
            public float userVerticalOffset;
            public Vector3 userDirectOffset;

            public Queue<HitObject> taskQueue = new Queue<HitObject>();
            public HitObject currentTask;

            public Vector3 taskSourceAim;
            public Vector3 taskTargetAim;
            public double taskApproachDuration;

            public Vector3 lastValidAimPos;
            public double lastHitEndTime;
            public Vector3 restAnchor;

            public bool isControlled;
            public readonly List<MonoBehaviour> suspendedDrivers = new List<MonoBehaviour>(8);

            public HashSet<HitObject> triggeredNotes = new HashSet<HitObject>();

            /// <summary>被拒绝触发时计数的目标（与 attemptCount 配套，只跟踪当前任务，不随局面增长）。</summary>
            public HitObject attemptTask;
            public int attemptCount;
        }

        private AutoHand leftHand;
        private AutoHand rightHand;

        private HitObject lastAssignedNote;
        private AutoHand lastAssignedHand;

        private List<HitObject> _allNotes;
        private int _noteStartIndex = 0;
        private HashSet<HitObject> _assignedNotes = new HashSet<HitObject>();

        private IReadOnlyDictionary<HitObject, GameObject> _activeObjectsRef;
        private GameObject _tempRoot;

        // 滑条 GameObject -> 渲染器数组缓存。
        // GetComponentsInChildren 每帧每滑条调用开销大（分配 + 遍历层级），
        // 以滑条根 childCount 为签名：followBall 等子物体动态挂载时自动失效重取
        private struct RendererCacheEntry
        {
            public Renderer[] renderers;
            public int childCount;
        }

        private readonly Dictionary<GameObject, RendererCacheEntry> _sliderRendererCache =
            new Dictionary<GameObject, RendererCacheEntry>();

        /// <summary>
        /// 检查指定的 RayController 是否正被 AutoPlay 控制。
        /// AutoPlay 激活时，controller 的 directOffset / verticalOffset / currentMode 由 AI 管理，
        /// 外部设置应用应跳过这些 controller，避免覆盖 AI 的零偏移 Direct1to1 模式。
        /// </summary>
        public bool IsControlling(RayController ray)
        {
            if (ray == null || !isActiveAndEnabled || isPaused)
                return false;
            return (leftHand != null && leftHand.isControlled && leftHand.controller == ray)
                || (rightHand != null && rightHand.isControlled && rightHand.controller == ray);
        }

        // 射线的 Start 或切场景回调可能晚于接管。保留新读到的校准值，交还手柄时再使用。
        internal bool TryStorePlayerOffset(RayController ray, Vector3 offset)
        {
            if (!IsControlling(ray))
                return false;

            var hand = leftHand != null && leftHand.controller == ray ? leftHand : rightHand;
            hand.userDirectOffset = offset;
            return true;
        }

        private static bool HasNullRenderer(Renderer[] renderers)
        {
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] == null)
                    return true;
            return false;
        }

        private Renderer[] GetSliderRenderers(GameObject obj)
        {
            if (obj == null)
                return null;

            if (
                _sliderRendererCache.TryGetValue(obj, out var entry)
                && entry.childCount == obj.transform.childCount
                && !HasNullRenderer(entry.renderers)
            )
                return entry.renderers;

            entry.renderers = obj.GetComponentsInChildren<Renderer>(true);
            entry.childCount = obj.transform.childCount;
            _sliderRendererCache[obj] = entry;
            return entry.renderers;
        }

        /// <summary>
        /// 初始化双手控制器和音符列表引用
        /// </summary>
        void Start()
        {
            if (gameManager == null)
                return;

            _cachedMainCam = Camera.main;

            // 直接访问公开只读视图（IL2CPP managed stripping 下反射私有字段不可靠）
            _activeObjectsRef = gameManager.ActiveNoteObjects;

            leftHand = InitHand(leftRay, false);
            rightHand = InitHand(rightRay, true);
        }

        /// <summary>
        /// 重试时重置 AutoPlayManager 状态：清空任务队列、已触发判定、重置进度索引
        /// </summary>
        public void ResetForRetry()
        {
            if (leftHand != null)
            {
                leftHand.taskQueue.Clear();
                leftHand.currentTask = null;
                leftHand.triggeredNotes.Clear();
                leftHand.attemptTask = null;
                leftHand.attemptCount = 0;
                leftHand.lastHitEndTime = 0;
                leftHand.lastValidAimPos = Vector3.zero;
                leftHand.restAnchor = Vector3.zero;
            }
            if (rightHand != null)
            {
                rightHand.taskQueue.Clear();
                rightHand.currentTask = null;
                rightHand.triggeredNotes.Clear();
                rightHand.attemptTask = null;
                rightHand.attemptCount = 0;
                rightHand.lastHitEndTime = 0;
                rightHand.lastValidAimPos = Vector3.zero;
                rightHand.restAnchor = Vector3.zero;
            }
            _allNotes = null;
            _noteStartIndex = 0;
            _assignedNotes.Clear();
            _sliderRendererCache.Clear();
            lastAssignedNote = null;
            lastAssignedHand = null;

            // 重新获取 hitObjects（谱面可能已重新加载）
            if (gameManager != null)
            {
                var currentNotes = gameManager.HitObjects;
                if (currentNotes != null)
                {
                    _allNotes = currentNotes.OrderBy(n => n.StartTime).ToList();
                    _noteStartIndex = 0;
                    _assignedNotes.Clear();
                }
                _activeObjectsRef = gameManager.ActiveNoteObjects;
            }

            // 确保 Auto 模式已接管（重试后立即接管）
            isPaused = false;
            TakeOverHand(leftHand);
            TakeOverHand(rightHand);

            Debug.Log("[AutoPlayManager] 重试状态已重置");
        }

        /// <summary>
        /// 初始化单只手的控制器：禁用 XR 追踪组件，切换到直接控制模式
        /// </summary>
        /// <param name="ray">射线控制器</param>
        /// <param name="isRight">是否为右手</param>
        /// <returns>初始化后的 AutoHand 对象</returns>
        private AutoHand InitHand(RayController ray, bool isRight)
        {
            if (ray == null)
                return null;

            ray.isRightHand = isRight;
            var hand = new AutoHand { controller = ray, transform = ray.transform };
            TakeOverHand(hand, keepWorldPose: true);
            ray.gameObject.SetActive(true);
            return hand;
        }

        /// <summary>
        /// 禁用时恢复手柄原始状态：还原父子关系，重新启用 XR 追踪组件
        /// </summary>
        void OnDisable()
        {
            RestoreHand(leftHand);
            RestoreHand(rightHand);
            // 不销毁 _tempRoot，重试时可能需要重新使用
        }

        /// <summary>
        /// 恢复单只手的原始状态
        /// </summary>
        private static void RestoreHand(AutoHand hand)
        {
            if (hand == null || !hand.isControlled || hand.transform == null)
                return;

            hand.isControlled = false;
            if (hand.originalParent != null)
            {
                hand.transform.SetParent(hand.originalParent, true);
                hand.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            else if (ReferenceEquals(hand.originalParent, null))
                hand.transform.SetParent(null, true);
            if (hand.controller != null)
            {
                hand.controller.currentMode = hand.userMode;
                hand.controller.verticalOffset = hand.userVerticalOffset;
                hand.controller.directOffset = hand.userDirectOffset;
            }

            // 只恢复这次接管前正在工作的追踪组件。
            foreach (var driver in hand.suspendedDrivers)
                if (driver != null)
                    driver.enabled = true;
            hand.suspendedDrivers.Clear();
        }

        private bool isPaused = false;
        private Vector3 leftPausePosition;
        private Quaternion leftPauseRotation;
        private Vector3 rightPausePosition;
        private Quaternion rightPauseRotation;

        /// <summary>
        /// 临时恢复手柄控制：暂停时让玩家能操作暂停菜单
        /// 恢复 XR 追踪组件，把手柄还给原始父级
        /// 保持射线偏转方向和正常游玩一致，方便玩家操作
        /// </summary>
        public void OnGamePaused()
        {
            if (isPaused)
                return;
            isPaused = true;

            // 保存暂停时 Auto 空间的手柄位置，恢复时用这些位置避免 miss
            if (leftHand != null && leftHand.transform != null)
            {
                leftPausePosition = leftHand.transform.position;
                leftPauseRotation = leftHand.transform.rotation;
            }
            if (rightHand != null && rightHand.transform != null)
            {
                rightPausePosition = rightHand.transform.position;
                rightPauseRotation = rightHand.transform.rotation;
            }

            RestoreHand(leftHand);
            RestoreHand(rightHand);
            Debug.Log("[AutoPlayManager] 暂停 → 手柄已还给玩家");
        }

        /// <summary>
        /// 重新接管手柄：恢复游戏时重新禁用 XR 追踪，切换到 Auto 模式
        /// 立即将手柄设回暂停时的位置，防止 3 秒倒计时期间 miss
        /// </summary>
        public void OnGameResumed()
        {
            if (!isPaused || (gameManager != null && gameManager.IsInOutro))
                return;
            isPaused = false;
            ResumeHand(leftHand, leftPausePosition, leftPauseRotation);
            ResumeHand(rightHand, rightPausePosition, rightPauseRotation);
            Debug.Log("[AutoPlayManager] 恢复 → 手柄已重新接管，位置已还原到暂停时");
        }

        private void ResumeHand(AutoHand hand, Vector3 position, Quaternion rotation)
        {
            if (hand == null || hand.transform == null || hand.controller == null)
                return;

            TakeOverHand(hand);
            hand.transform.SetPositionAndRotation(position, rotation);
        }

        private void TakeOverHand(AutoHand hand, bool keepWorldPose = false)
        {
            if (hand == null || hand.transform == null || hand.controller == null)
                return;

            // 重试可能发生在接管期间，此时必须保留第一次接管前的状态。
            // 从暂停恢复时则重新读取玩家在菜单里调过的偏移。
            var ray = hand.controller;
            if (!hand.isControlled)
            {
                hand.isControlled = true;
                hand.originalParent = hand.transform.parent;
                hand.userMode = ray.currentMode;
                hand.userVerticalOffset = ray.verticalOffset;
                hand.userDirectOffset = ray.directOffset;

                // 兼容使用旧版 XRI 控制器的预制体，只接管正在驱动位姿的组件。
                var drivers = hand.suspendedDrivers;
                ray.GetComponents(drivers);
                drivers.RemoveAll(driver =>
                    !(driver is TrackedPoseDriver || driver is ActionBasedController)
                    || !driver.enabled
                );
                foreach (var driver in drivers)
                    driver.enabled = false;
            }

            if (_tempRoot == null)
                _tempRoot = new GameObject("[AutoPlay_Temp_Hands]");
            hand.transform.SetParent(_tempRoot.transform, keepWorldPose);
            ray.currentMode = RayController.ControlMode.Direct1to1;
            ray.verticalOffset = 0f;
            ray.directOffset = Vector3.zero;
        }

        void Update()
        {
            if (isPaused)
                return;

            if (_cachedMainCam == null)
                _cachedMainCam = Camera.main;
            if (
                _cachedMainCam != null
                && _cachedMainCam.transform.localPosition.y < 0.1f
                && simulatedHeadHeight > 0.01f
            )
                _cachedMainCam.transform.localPosition = new Vector3(0, simulatedHeadHeight, 0);

            if (gameManager == null)
                return;
            // 游戏进行中或缓冲期内都要更新手柄（缓冲期内提前移动到首个音符位置）
            if (!gameManager.isPlaying && !gameManager.isBufferPhase)
                return;

            // 检查手柄是否有效（重试时可能被 OnDisable 还原导致 transform 无效）
            if (leftHand != null && (leftHand.transform == null || leftHand.transform.Equals(null)))
                return;
            if (
                rightHand != null
                && (rightHand.transform == null || rightHand.transform.Equals(null))
            )
                return;

            double time = gameManager.currentMusicTimeMs;

            AssignTasks(time);
            if (_allNotes == null || _allNotes.Count == 0)
                return;

            UpdateHandMotion(leftHand, time);
            UpdateHandMotion(rightHand, time);
        }

        /// <summary>
        /// 获取肩膀位置：基于头部位置计算左右肩膀的空间坐标
        /// </summary>
        private Vector3 GetShoulderPos(AutoHand hand)
        {
            Vector3 headPos = _cachedMainCam
                ? _cachedMainCam.transform.position
                : new Vector3(0, simulatedHeadHeight, 0);
            float sign = hand.controller.isRightHand ? 1f : -1f;
            return headPos + new Vector3(sign * 0.2f, -0.25f, 0.0f);
        }

        private static Vector2 HomePosition(bool right) => new Vector2(right ? 400f : 112f, 236f);

        /// <summary>
        /// 短间隔留在上一拍附近，空闲时逐渐收回本侧，另一只手的任务不改变待机姿势。
        /// </summary>
        private static Vector3 GetHoverPose(AutoHand hand, double time)
        {
            bool right = hand.controller.isRightHand;
            float phase = (float)(time * 0.0015) + (right ? 1.7f : 0f);
            var home = CoordinateMapper.MapToWorld(
                HomePosition(right)
                    + new Vector2(10f * Mathf.Sin(phase), 12f * Mathf.Cos(phase * 1.3f))
            );
            if (hand.restAnchor == Vector3.zero)
                return home;

            float t = (float)(time - hand.lastHitEndTime - 90) / 540f;
            return Vector3.Lerp(hand.restAnchor, home, Mathf.SmoothStep(0f, 1f, t));
        }

        /// <summary>
        /// 大跨度的摆臂略带弧度，赶拍和小幅连打走短路径。两端收敛到实际落点。
        /// </summary>
        private static Vector3 Approach(AutoHand hand, double remaining)
        {
            Vector3 target = hand.taskTargetAim;
            float t = Mathf.SmoothStep(0f, 1f, 1f - (float)(remaining / hand.taskApproachDuration));
            Vector3 aim = Vector3.Lerp(hand.taskSourceAim, target, t);
            Vector3 delta = target - hand.taskSourceAim;
            float swing =
                Mathf.InverseLerp(0.15f, 0.85f, delta.magnitude)
                * Mathf.InverseLerp(80f, 320f, (float)hand.taskApproachDuration);
            float arc = 4f * t * (1f - t) * swing;
            aim.y += arc * Mathf.Min(0.06f, Mathf.Abs(delta.x) * 0.07f);
            aim.x += arc * (hand.controller.isRightHand ? 1f : -1f) * Mathf.Abs(delta.y) * 0.035f;
            return aim;
        }

        private void UpdateHandMotion(AutoHand hand, double time)
        {
            if (hand == null || hand.transform == null)
                return;
            CheckTask(hand, time);

            var task = hand.currentTask;
            double remaining = task == null ? 0 : task.StartTime - time;
            Vector3 aim;
            if (task == null || remaining > hand.taskApproachDuration)
                aim = GetHoverPose(hand, time);
            else if (remaining > 0)
                aim = Approach(hand, remaining);
            else
                aim = GetAimTarget(hand, time);

            hand.lastValidAimPos = aim;

            // 出张时向前伸臂并轻转手腕。沿瞄准方向伸缩，保持射线落点不变。
            float side = hand.controller.isRightHand ? 1f : -1f;
            float cross = Mathf.SmoothStep(0f, 1f, -side * aim.x / 0.6f);
            float strike = task == null ? 0f : Mathf.SmoothStep(1f, 0f, (float)remaining / 90f);
            if (hand.restAnchor != Vector3.zero)
            {
                float release = Mathf.SmoothStep(
                    1f,
                    0f,
                    (float)(time - hand.lastHitEndTime) / 120f
                );
                strike = Mathf.Max(strike, release);
            }

            Vector3 shoulder = GetShoulderPos(hand);
            Vector3 direction = (aim - shoulder).normalized;
            float extension = armExtension + 0.05f * strike + 0.055f * cross;
            Quaternion rotation =
                Quaternion.LookRotation(direction)
                * Quaternion.AngleAxis(side * cross * 9f, Vector3.forward);
            hand.transform.SetPositionAndRotation(shoulder + direction * extension, rotation);

            TryTriggerHit(hand, time);
        }

        /// <summary>
        /// 直接触发判定：在精确时间点调用音符的 OnHit 方法
        /// 判定逻辑：
        /// - 0ms 判定：到达或超过判定时间就立即触发
        /// - 允许最多 16ms 提前（约一帧），确保 AutoPlay 总是精确判定
        /// - 使用 HashSet 防止重复触发同一音符
        /// </summary>
        private void TryTriggerHit(AutoHand hand, double time)
        {
            if (hand.currentTask == null)
                return;

            double timeUntilHit = hand.currentTask.StartTime - time;

            // 0ms 判定：到达或超过判定时间就触发（允许最多 16ms 提前，约一帧）
            // 这样确保 AutoPlay 总是精确判定，不会提前太多
            if (timeUntilHit <= 16 && timeUntilHit >= -100)
            {
                // 检查是否已经触发过
                if (hand.triggeredNotes == null)
                    hand.triggeredNotes = new HashSet<HitObject>();
                if (hand.triggeredNotes.Contains(hand.currentTask))
                    return;

                // 获取活跃对象
                if (
                    _activeObjectsRef == null
                    || !_activeObjectsRef.TryGetValue(hand.currentTask, out GameObject obj)
                    || obj == null
                )
                    return;

                bool isRightHand = hand.controller.isRightHand;

                // HitCircle：直接调用 OnHit
                if (hand.currentTask is HitCircle)
                {
                    var noteCtrl = obj.GetComponent<NoteController>();
                    if (noteCtrl != null && !noteCtrl.hasBeenHit && noteCtrl.isActive)
                    {
                        noteCtrl.OnHit(0, isRightHand); // 0 = 完美判定
                        // 只有真的判中才登记为已触发；被拒时留到下一帧重试（判定窗口内）
                        if (noteCtrl.hasBeenHit)
                            MarkTriggered(hand);
                        else
                            RegisterFailedAttempt(hand);
                    }
                }
                // Slider：直接调用 TryHitHead
                else if (hand.currentTask is SliderObject)
                {
                    var sliderCtrl = obj.GetComponent<SliderController>();
                    if (sliderCtrl != null && !sliderCtrl.IsHeadHit)
                    {
                        // 使用本帧手柄射线的世界瞄点，沿用滑条头的距离、时序与去重检查。
                        sliderCtrl.TryHitHead(isRightHand, hand.lastValidAimPos);
                        // IsHeadHit 在「判中」和「超时锁定」两种情况下都会置位，两者都不该再重试
                        if (sliderCtrl.IsHeadHit)
                            MarkTriggered(hand);
                        else
                            RegisterFailedAttempt(hand);
                    }
                }
            }
        }

        /// <summary>判定被拒的尝试上限：到顶就登记为已触发，避免在窗口内无意义地反复尝试。窗口约 [-100ms, +16ms]，60fps 下至多 7 帧。</summary>
        const int MaxTriggerAttempts = 8;

        static void MarkTriggered(AutoHand hand)
        {
            hand.triggeredNotes.Add(hand.currentTask);
            hand.attemptTask = null;
            hand.attemptCount = 0;
        }

        static void RegisterFailedAttempt(AutoHand hand)
        {
            if (!ReferenceEquals(hand.attemptTask, hand.currentTask))
            {
                hand.attemptTask = hand.currentTask;
                hand.attemptCount = 0;
            }
            hand.attemptCount++;
            // 到顶就放弃这个音符，避免在窗口内反复空试（它随后会自然判 Miss）
            if (hand.attemptCount >= MaxTriggerAttempts)
                MarkTriggered(hand);
        }

        private static Vector3 SpinnerAim(AutoHand hand, double time)
        {
            Vector3 center = CoordinateMapper.MapToWorld(new Vector2(256, 192));
            float angle = (float)(time * 0.05);
            if (hand.controller.isRightHand)
                angle += Mathf.PI;
            return center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * 0.2f;
        }

        private Vector3 GetAimTarget(AutoHand hand, double time)
        {
            if (hand.currentTask is SpinnerObject)
                return SpinnerAim(hand, time);

            if (hand.currentTask is SliderObject s)
            {
                if (
                    _activeObjectsRef != null
                    && _activeObjectsRef.TryGetValue(s, out GameObject obj)
                    && obj != null
                )
                {
                    var renderers = GetSliderRenderers(obj);
                    foreach (var r in renderers)
                    {
                        if (
                            r.name.Contains("Ball")
                            || r.name.Contains("Sphere")
                            || r.gameObject.name.Contains("FollowBall")
                        )
                        {
                            return r.transform.position;
                        }
                    }
                }

                // 跟随球暂时不可用时，首帧对准滑条头，回收时停在最后有效点。
                if (time > s.StartTime + 25 && hand.lastValidAimPos != Vector3.zero)
                    return hand.lastValidAimPos;
            }

            return CoordinateMapper.MapToWorld(hand.currentTask.Position);
        }

        /// <summary>
        /// 任务检查：判断当前任务是否完成，完成后从队列取出下一个任务
        /// </summary>
        private void CheckTask(AutoHand hand, double time)
        {
            if (hand.currentTask != null)
            {
                bool done = false;
                if (hand.currentTask is HitCircle circle && time > circle.StartTime + 20)
                {
                    // 跳帧可能跨过收手点。退任务前仍按原窗口尝试，不能越过实时 OD 晚击线。
                    if (
                        !hand.triggeredNotes.Contains(circle)
                        && gameManager.GetCurrentMusicTimeMs()
                            <= circle.StartTime + gameManager.JudgementWindowMs
                    )
                    {
                        TryTriggerHit(hand, time);
                        if (hand.triggeredNotes.Contains(circle))
                            hand.lastValidAimPos = hand.taskTargetAim;
                    }
                    done = true;
                }
                else if (hand.currentTask is SliderObject s && time > s.EndTime + 25)
                    done = true;
                else if (hand.currentTask is SpinnerObject sp && time > sp.EndTime)
                    done = true;

                if (done)
                {
                    hand.lastHitEndTime = time;
                    hand.restAnchor = hand.lastValidAimPos;
                    hand.currentTask = null;
                }
            }

            if (hand.currentTask == null && hand.taskQueue.Count > 0)
            {
                var task = hand.taskQueue.Dequeue();
                hand.currentTask = task;
                hand.taskTargetAim =
                    task is SpinnerObject
                        ? SpinnerAim(hand, task.StartTime)
                        : CoordinateMapper.MapToWorld(task.Position);

                // 按预计待机位到目标的距离提前起手。近点稍等，远点早出，连打只用本手实际剩余的时间。
                Vector3 from = GetHoverPose(hand, System.Math.Max(time, task.StartTime - 300));
                float distance = Vector3.Distance(from, hand.taskTargetAim);
                float lead = Mathf.Lerp(180f, 500f, Mathf.InverseLerp(0.2f, 1f, distance));
                hand.taskApproachDuration = Mathf.Clamp((float)(task.StartTime - time), 1f, lead);
                hand.taskSourceAim = GetHoverPose(hand, task.StartTime - hand.taskApproachDuration);
            }
        }

        /// <summary>
        /// 读谱分配：扫描未分配的音符，智能分配给左右手
        /// - 使用 _noteStartIndex 跳过已结束的旧段落
        /// - 防重复分配：使用 HashSet 记录已分配的音符
        /// - Spinner 双手处理：转盘需要双手同时参与
        /// </summary>
        private void AssignTasks(double currentTime)
        {
            if (gameManager == null)
                return;

            var currentNotes = gameManager.HitObjects;
            if (currentNotes == null)
                return;

            if (_allNotes == null || _allNotes.Count != currentNotes.Count)
            {
                _allNotes = currentNotes.OrderBy(n => n.StartTime).ToList();
                _noteStartIndex = 0;
                _assignedNotes.Clear();

                // 谱面重置时，清空已触发判定的音符记录
                if (leftHand != null && leftHand.triggeredNotes != null)
                    leftHand.triggeredNotes.Clear();
                if (rightHand != null && rightHand.triggeredNotes != null)
                    rightHand.triggeredNotes.Clear();
            }
            if (_allNotes.Count == 0)
                return;

            while (
                _noteStartIndex < _allNotes.Count
                && GetTaskEndTime(_allNotes[_noteStartIndex]) < currentTime - 1000
            )
            {
                _noteStartIndex++;
            }

            int assignedCount = 0;
            for (int i = _noteStartIndex; i < _allNotes.Count; i++)
            {
                var note = _allNotes[i];
                if (note.StartTime > currentTime + 2000)
                    break;

                // 只为预读窗口内尚未分配的音符安排任务。
                if (note.StartTime >= currentTime - 20 && !_assignedNotes.Contains(note))
                {
                    if (note is SpinnerObject)
                    {
                        leftHand.taskQueue.Enqueue(note);
                        rightHand.taskQueue.Enqueue(note);
                        _assignedNotes.Add(note);
                        lastAssignedNote = note;
                        lastAssignedHand = null;
                    }
                    else
                    {
                        AutoHand targetHand = ChooseHandPro(
                            note,
                            i + 1 < _allNotes.Count ? _allNotes[i + 1] : null
                        );
                        if (targetHand != null)
                        {
                            targetHand.taskQueue.Enqueue(note);
                            _assignedNotes.Add(note);
                            lastAssignedNote = note;
                            lastAssignedHand = targetHand;
                        }
                    }

                    assignedCount++;
                    if (assignedCount >= 10)
                        break;
                }
            }
        }

        /// <summary>
        /// 看两手排到哪一拍，再比较接球的代价。滑条占手到真实尾拍，转盘后重新按侧起手。
        /// </summary>
        private AutoHand ChooseHandPro(HitObject note, HitObject next)
        {
            var left = LastTask(leftHand);
            var right = LastTask(rightHand);
            double leftEnd = left == null ? double.NegativeInfinity : GetTaskEndTime(left);
            double rightEnd = right == null ? double.NegativeInfinity : GetTaskEndTime(right);
            if (leftEnd > note.StartTime || rightEnd > note.StartTime)
                return leftEnd <= rightEnd ? leftHand : rightHand;

            if (lastAssignedHand == null || note.StartTime - GetTaskEndTime(lastAssignedNote) > 800)
                return note.Position.x < 256f ? leftHand : rightHand;

            // 原地连打与滑条尾堆叠继续用原手，跨中线本身不触发换手。
            if (Vector2.Distance(lastAssignedNote.EndPosition, note.Position) < 40f)
                return lastAssignedHand;

            float leftCost = ReachCost(left, false, note, next, note.StartTime - leftEnd);
            float rightCost = ReachCost(right, true, note, next, note.StartTime - rightEnd);
            return leftCost < rightCost ? leftHand : rightHand;
        }

        private float ReachCost(
            HitObject previous,
            bool right,
            HitObject note,
            HitObject next,
            double gap
        )
        {
            // 用谱面距离估计负担。休息越久，起点越靠近本侧待机位。
            Vector2 home = HomePosition(right);
            Vector2 from =
                previous == null || previous is SpinnerObject
                    ? home
                    : Vector2.Lerp(
                        previous.EndPosition,
                        home,
                        Mathf.InverseLerp(180f, 700f, (float)gap)
                    );
            float distance = Vector2.Distance(from, note.Position);
            float urgency = Mathf.InverseLerp(300f, 60f, (float)gap);
            float reach = (note.Position.x - 256f) * (right ? -1f : 1f);
            float cost =
                distance * Mathf.Lerp(0.8f, 1.6f, urgency) + Mathf.Max(0f, reach - 24f) * 0.85f;

            if (previous == lastAssignedNote)
            {
                // 同组短串顺势带过中线。若下一拍马上折回原处，留原手等回拍。
                float carry = note.ComboIndex == previous.ComboIndex ? 80f : 40f;
                cost -= carry * Mathf.InverseLerp(180f, 60f, distance);
                if (
                    next != null
                    && !(next is SpinnerObject)
                    && next.StartTime - GetTaskEndTime(previous) < 400
                    && distance > 140f
                    && Vector2.Distance(previous.EndPosition, next.Position) < 80f
                )
                    cost += 80f;
            }
            return cost;
        }

        private static HitObject LastTask(AutoHand hand)
        {
            HitObject last = hand.currentTask;
            foreach (var task in hand.taskQueue)
            {
                if (last == null || GetTaskEndTime(task) >= GetTaskEndTime(last))
                    last = task;
            }
            return last;
        }

        /// <summary>
        /// 获取任务的结束时间：Slider 返回 EndTime，Spinner 返回 EndTime，其他返回 StartTime
        /// </summary>
        private static double GetTaskEndTime(HitObject task)
        {
            if (task is SliderObject s)
                return s.EndTime;
            if (task is SpinnerObject sp)
                return sp.EndTime;
            return task.StartTime;
        }
    }
}
