using UnityEngine;

namespace OsuVR
{
    /// <summary>
    /// Flashlight (FL) Mod 视觉效果控制器
    /// 创建一个位于摄像机前方的遮罩，根据左右手射线的朝向，在游戏平面上打出"手电筒"区域
    /// </summary>
    public class FlashlightEffect : MonoBehaviour
    {
        private Material flashlightMat;
        private GameObject maskQuad;
        private RayController leftRay;
        private RayController rightRay;
        private RhythmGameManager rhythmGameManager;
        private float _findRayCooldown;

        // 默认平面Z坐标，对应 CoordinateMapper 中的 TargetDistance
        private const float DefaultPlaneZ = 2.0f;

        // 休息时间光线动画参数
        private const float BreakRadiusMultiplier = 5.0f;
        private const float BreakTransitionDuration = 0.5f;
        private const float BaseRadius = 0.5f;
        private const float BaseFeather = 0.2f;

        // 当前动画状态
        private float currentRadiusMultiplier = 1.0f;
        private float targetRadiusMultiplier = 1.0f;
        private float transitionProgress = 1.0f;
        private BreakPeriod currentBreak = null;
        private bool isInBreak = false;

        public void Initialize(RhythmGameManager manager)
        {
            rhythmGameManager = manager;

            // 如果没开启 FL，则不需要初始化
            if (
                manager == null
                || manager.GetModEffects() == null
                || !manager.GetModEffects().IsFlashlight
            )
            {
                this.enabled = false;
                return;
            }

            Shader shader = Shader.Find("OsuVR/FlashlightMask");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError("[FlashlightEffect] 所有 Shader 均不可用!");
                this.enabled = false;
                return;
            }

            flashlightMat = new Material(shader);

            // 调整遮罩颜色，避免纯黑死黑
            // osu! 原版在较低 combo 时会有环境微光
            // 这里用 0.99 的 alpha 使得背景不会完全黑死，隐约能感觉到一点空间
            flashlightMat.SetColor("_Color", new Color(0.0f, 0.0f, 0.0f, 0.99f));

            // 设置手电筒的半径和边缘羽化
            // 稍微调大一点点让体验在 VR 里不至于太挣扎
            flashlightMat.SetFloat("_Radius", BaseRadius);
            flashlightMat.SetFloat("_Feather", BaseFeather);
            flashlightMat.SetFloat("_PlaneZ", DefaultPlaneZ);

            // 获取摄像机
            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                Debug.LogError("Main Camera not found for Flashlight effect!");
                this.enabled = false;
                return;
            }

            EnsureHudVisibility();

            // 创建遮罩 Quad
            maskQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            maskQuad.name = "FlashlightMask";

            // 移除不需要的碰撞体
            Destroy(maskQuad.GetComponent<Collider>());

            // 将其附着在摄像机上
            maskQuad.transform.SetParent(mainCam.transform);

            // 放置在摄像机正前方非常近的位置 (0.1米)，并缩放以覆盖整个视野
            maskQuad.transform.localPosition = new Vector3(0, 0, 0.1f);
            maskQuad.transform.localRotation = Quaternion.identity;
            maskQuad.transform.localScale = new Vector3(10f, 10f, 1f); // 足够大以覆盖周边视野

            // 应用材质
            MeshRenderer renderer = maskQuad.GetComponent<MeshRenderer>();
            renderer.material = flashlightMat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            // 寻找左右手射线控制器
            FindRayControllers();
        }

        private void EnsureHudVisibility()
        {
            // World Space Canvas 默认与遮罩同排序；提高颜色亮度仍会被覆盖。
            // 只把游戏 HUD 排到遮罩之后，仍低于暂停菜单、Toast 和场景过渡。
            LiftHudCanvas(rhythmGameManager.scoreManager?.boardController?.GetComponent<Canvas>());

            foreach (
                var overlay in FindObjectsByType<BreakOverlayController>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None
                )
            )
                LiftHudCanvas(overlay.GetComponent<Canvas>());

            foreach (
                var overlay in FindObjectsByType<IntroSkipOverlay>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None
                )
            )
                LiftHudCanvas(overlay.GetComponent<Canvas>());
        }

        private void LiftHudCanvas(Canvas canvas)
        {
            if (canvas == null || canvas.gameObject.scene != rhythmGameManager.gameObject.scene)
                return;
            canvas.sortingOrder = Mathf.Max(canvas.sortingOrder, 10);
        }

        private void FindRayControllers()
        {
            // 同一侧存在多支射线时，沿用原有的实例顺序。
            var rays = FindObjectsByType<RayController>(FindObjectsSortMode.InstanceID);
            foreach (var r in rays)
            {
                if (r.isRightHand)
                    rightRay = r;
                else
                    leftRay = r;
            }
        }

        void Update()
        {
            if (flashlightMat == null)
                return;

            UpdateBreakState();

            UpdateRadiusAnimation();

            // 如果射线中途丢失，限频重试（避免每帧查找手柄）
            if (leftRay == null || rightRay == null)
            {
                _findRayCooldown -= Time.deltaTime;
                if (_findRayCooldown <= 0f)
                {
                    FindRayControllers();
                    _findRayCooldown = 1f; // 每秒重试一次
                }
            }

            // 传递左手射线信息
            if (leftRay != null && leftRay.visualRay != null)
            {
                flashlightMat.SetVector("_LeftRayOrigin", leftRay.visualRay.position);
                flashlightMat.SetVector("_LeftRayDir", leftRay.visualRay.forward);
            }
            else
            {
                // 如果没有找到左手，将其方向设为后方，这样就不会在屏幕上画出光圈
                flashlightMat.SetVector("_LeftRayDir", Vector3.back);
            }

            // 传递右手射线信息
            if (rightRay != null && rightRay.visualRay != null)
            {
                flashlightMat.SetVector("_RightRayOrigin", rightRay.visualRay.position);
                flashlightMat.SetVector("_RightRayDir", rightRay.visualRay.forward);
            }
            else
            {
                // 如果没有找到右手，将其方向设为后方
                flashlightMat.SetVector("_RightRayDir", Vector3.back);
            }
        }

        private void UpdateBreakState()
        {
            if (rhythmGameManager == null)
                return;

            // 歌曲结束时，与休息模式一样放大视野
            if (rhythmGameManager.IsInOutro || rhythmGameManager.isGameEnded)
            {
                if (!isInBreak)
                {
                    isInBreak = true;
                    targetRadiusMultiplier = BreakRadiusMultiplier;
                    transitionProgress = 0f;
                }
                return;
            }

            double currentTimeMs = rhythmGameManager.currentMusicTimeMs;
            var beatmap = rhythmGameManager.GetCurrentBeatmap();
            if (beatmap == null || beatmap.Events == null || beatmap.Events.Breaks == null)
                return;

            bool foundBreak = false;
            foreach (var breakPeriod in beatmap.Events.Breaks)
            {
                if (currentTimeMs >= breakPeriod.StartTime && currentTimeMs <= breakPeriod.EndTime)
                {
                    if (!isInBreak || currentBreak != breakPeriod)
                    {
                        currentBreak = breakPeriod;
                        isInBreak = true;
                        targetRadiusMultiplier = BreakRadiusMultiplier;
                        transitionProgress = 0f;
                    }
                    foundBreak = true;
                    break;
                }
            }

            if (!foundBreak && isInBreak)
            {
                isInBreak = false;
                currentBreak = null;
                targetRadiusMultiplier = 1.0f;
                transitionProgress = 0f;
            }
        }

        private void UpdateRadiusAnimation()
        {
            if (transitionProgress >= 1.0f)
                return;

            transitionProgress += Time.deltaTime / BreakTransitionDuration;
            transitionProgress = Mathf.Clamp01(transitionProgress);

            float smoothProgress = Mathf.SmoothStep(0f, 1f, transitionProgress);

            float startMultiplier = isInBreak ? 1.0f : BreakRadiusMultiplier;
            currentRadiusMultiplier = Mathf.Lerp(
                startMultiplier,
                targetRadiusMultiplier,
                smoothProgress
            );

            float newRadius = BaseRadius * currentRadiusMultiplier;
            flashlightMat.SetFloat("_Radius", newRadius);

            float newFeather = BaseFeather * currentRadiusMultiplier;
            flashlightMat.SetFloat("_Feather", newFeather);
        }

        void OnDestroy()
        {
            // 清理动态创建的对象
            if (maskQuad != null)
            {
                Destroy(maskQuad);
            }
            if (flashlightMat != null)
            {
                Destroy(flashlightMat);
            }
        }
    }
}
