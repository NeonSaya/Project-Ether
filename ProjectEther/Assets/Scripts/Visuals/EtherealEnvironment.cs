using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OsuVR
{
    /// <summary>
    /// 以太虚空环境生成器 (VR音游版)
    /// 100% 纯代码生成，零资产依赖
    ///
    /// 层级：
    /// - A. 星云 (Nebula)      — 远景大色块，打破死黑背景
    /// - B. 星尘 (Stardust)    — 背景微粒，营造深空感
    /// - C. 流星 (FallingStar) — 菜单/选歌界面的飘落粒子（Beat Saber 风格）
    /// - D. 光斑 (Bokeh)       — 柔和飘浮光点
    /// - E. 晶体 (Crystal)     — 舞台点缀
    ///
    /// 场景感知：
    /// - MainMenu / SongSelect：流星雨增多，光斑加大，空灵梦幻
    /// - GameScene：流星减少，粒子让位给打歌，音频律动主导
    /// - ResultScene：恢复宁静，缓慢庆祝感
    /// </summary>
    public class EtherealEnvironment : MonoBehaviour
    {
        public static EtherealEnvironment Instance { get; private set; }

        public enum EnvironmentState
        {
            Idle, // 梦幻深蓝紫 → 粉紫 → 樱花粉
            Combo, // 青蓝 → 翠 → 薄荷绿
            Kiai, // 晨曦金 → 玫瑰橙 → 白金
        }

        public enum GamePhase
        {
            Menu, // 主菜单 / 选歌
            Playing, // 打歌中
            Result, // 结算
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void AutoInitialize()
        {
            if (Instance == null)
            {
                GameObject go = new GameObject("[EtherealEnvironment]");
                go.AddComponent<EtherealEnvironment>();
            }
        }

        [Header("舞台背景设置")]
        public Color menuBackgroundColor = new Color(0.08f, 0.04f, 0.14f);
        public Color gameBackgroundColor = new Color(0.03f, 0.01f, 0.05f);
        public Color resultBackgroundColor = new Color(0.06f, 0.04f, 0.10f);

        [Header("背景星云层")]
        public int nebulaCount = 10;
        public float nebulaMaxRadius = 40f;
        public float nebulaMinSize = 12f;
        public float nebulaMaxSize = 35f;

        [Range(0.01f, 0.3f)]
        public float nebulaAlpha = 0.12f;

        [Header("星尘层")]
        public float stardustRadius = 60f;
        public int stardustMaxParticles = 25000;
        public int stardustRate = 2500;
        public float stardustMinLifetime = 18f;
        public float stardustMaxLifetime = 30f;
        public float stardustSize = 0.05f;

        [Range(0.05f, 0.4f)]
        public float stardustAlpha = 0.18f;

        [Header("光斑层")]
        public float bokehRadius = 35f;
        public int bokehMaxParticles = 400;
        public int bokehRateMenu = 25;
        public int bokehRateGame = 12;
        public float bokehMinSize = 0.08f;
        public float bokehMaxSizeMenu = 0.35f;
        public float bokehMaxSizeGame = 0.25f;
        public float bokehFloatSpeed = 0.25f;

        [Header("流星层 (菜单/选歌装饰)")]
        public int fallingStarMaxParticles = 500;
        public float fallingStarRadius = 35f;
        public float fallingStarHeight = 25f;
        public float fallingStarFallSpeed = 1.0f;
        public float fallingStarMinSize = 0.03f;
        public float fallingStarMaxSize = 0.12f;

        [Range(0.1f, 1f)]
        public float fallingStarAlpha = 0.5f;

        [Header("晶体层")]
        public int crystalsMaxParticles = 40;
        public float crystalsRadius = 25f;
        public float crystalsSize = 0.12f;

        [Header("环状光带 (菜单环绕装饰)")]
        public int ringParticleCount = 200;
        public float ringRadius = 8f;
        public float ringHeight = 2f;
        public float ringRotSpeed = 0.3f;
        public float ringParticleAlpha = 0.35f;

        [Header("极光丝带层 (菜单装饰)")]
        public int auroraMaxParticles = 8;
        public int auroraEmissionRate = 3;
        public float auroraMinSizeX = 7.5f;
        public float auroraMaxSizeX = 30f;
        public float auroraMinSizeY = 0.3f;
        public float auroraMaxSizeY = 0.8f;

        [Range(0.01f, 0.15f)]
        public float auroraAlpha = 0.07f;

        [Header("脉冲波纹层 (节拍驱动)")]
        public int pulseRingMaxParticles = 20;
        public int pulseBurstCountMenu = 8;
        public int pulseBurstCountGame = 3;
        public int pulseBurstCountResult = 5;
        public float pulseRingAlpha = 0.25f;

        [Header("上升气泡层 (菜单装饰)")]
        public int bubbleMaxParticles = 100;
        public int bubbleEmissionRate = 10;
        public float bubbleMinSize = 0.2f;
        public float bubbleMaxSize = 0.8f;

        [Range(0.05f, 0.3f)]
        public float bubbleAlpha = 0.15f;
        public float bubbleRiseSpeed = 0.4f;

        [Header("音频响应")]
        [SerializeField]
        private float audioResponseSmooth = 10f;

        [SerializeField]
        private float bassBrightnessGain = 1.2f;

        [SerializeField]
        private float bassSizeKick = 2.5f;

        [SerializeField]
        private float trebleHueShift = 0.3f;

        [Header("频谱精细响应 (AudioLink 8频段)")]
        [Tooltip("将128频谱压缩为8频段，用于粒子分组响应")]
        [SerializeField]
        private int spectrumBands = 8;

        [Tooltip("频谱平滑速度（越大响应越快，推荐30-50）")]
        [SerializeField]
        private float spectrumSmoothSpeed = 40f;

        [Tooltip("即时响应模式：快速响应但保留少量平滑")]
        [SerializeField]
        private bool instantResponseMode = false;

        [Tooltip("即时模式平滑因子（0-1，越小越平滑，推荐0.85）")]
        [SerializeField]
        private float instantSmoothFactor = 0.25f;

        [Header("镜面地板")]
        [Tooltip("地板大小(正方形边长)")]
        [SerializeField]
        private float mirrorFloorSize = 5f;

        [Tooltip("地板透明度")]
        [Range(0.05f, 0.5f)]
        [SerializeField]
        private float mirrorFloorAlpha = 0.15f;

        [Tooltip("地板反射强度")]
        [Range(0.1f, 1f)]
        [SerializeField]
        private float mirrorReflectivity = 0.3f;

        [Header("两侧频谱粒子 (地板两侧引导线)")]
        [Tooltip("每侧频谱条数量")]
        [SerializeField]
        private int spectrumBarCount = SpectrumRail.Count;

        [Tooltip("频谱条最大高度")]
        [SerializeField]
        private float spectrumBarHeightMax = 20.0f;

        [Tooltip("透明度")]
        [SerializeField]
        private float spectrumBarAlpha = 0.5f;

        [Tooltip("频谱条基础宽度")]
        [SerializeField]
        private float spectrumBarWidth = 0.08f;

        [Tooltip("频谱增益倍数（放大AudioLink数据）")]
        [SerializeField]
        private float spectrumGain = 2.0f;

        [Tooltip("频谱非线性放大指数（<1增强低值，>1增强高值）")]
        [SerializeField]
        private float spectrumPower = 0.7f;

        [Tooltip("频谱最小阈值（低于此值不显示）")]
        [SerializeField]
        private float spectrumMinThreshold = 0.005f;

        [Tooltip("低频额外增强倍数")]
        [SerializeField]
        private float spectrumBassBoost = 2.5f;

        [Tooltip("低频区域占比（前N%为低频）")]
        [SerializeField]
        private float spectrumBassRatio = 0.25f;

        [Tooltip("Kiai闪烁强度")]
        [SerializeField]
        private float spectrumKiaiFlashIntensity = 0.8f;

        [Tooltip("频谱分布偏移（正值让高频往左/前移，负值让低频往左/前移）")]
        [SerializeField]
        private float spectrumDistributionShift = 0.35f;

        [Header("节拍驱动")]
        [Tooltip("节拍时晶体/星尘的亮度脉冲峰值")]
        [SerializeField]
        private float beatBrightnessPeak = 1.5f;

        [Tooltip("节拍亮度脉冲衰减速度")]
        [SerializeField]
        private float beatBrightnessDecay = 8f;

        [Tooltip("节拍提前量（秒）")]
        [SerializeField]
        private float beatAnticipation = 0.015f;

        [Tooltip("Kiai 时节拍脉冲倍率")]
        [SerializeField]
        private float kiaiBeatMultiplier = 1.5f;

        // 色彩映射
        private Gradient gradientIdle;
        private Gradient gradientCombo;
        private Gradient gradientKiai;

        // 贴图和材质
        private Texture2D glowTexture;
        private Texture2D spectrumTexture; // 频谱专用高清贴图
        private Texture2D bokehTexture;
        private Texture2D nebulaTexture;
        private Material particleMaterial;
        private Material bokehMaterial;
        private Material crystalMaterial;
        private Material nebulaMaterial;
        private Material fallingStarMaterial;
        private Material ringMaterial;
        private Material auroraMaterial;
        private Material pulseMaterial;
        private Material bubbleMaterial;

        // 镜面地板
        private GameObject mirrorFloorObj;
        private GameObject fpsDisplay;
        private bool fpsRequested;
        private bool fpsPositionPending;
        private Material mirrorFloorMaterial;
        private Material mirrorFallbackMaterial; // URP Lit 不可用时的兜底材质

        // 粒子系统
        private ParticleSystem stardustPS;
        private ParticleSystem bokehPS;
        private ParticleSystem crystalsPS;
        private ParticleSystem nebulaPS;
#if UNITY_ANDROID || UNITY_EDITOR
        private ParticleSystemRenderer nebulaRenderer;
        private ClubGridStage nebulaSkyOwner;
        private bool nebulaSkyRequested;
        private bool nebulaSkyActive;
        private bool nebulaForceOffBeforeSky;
        private ParticleSystemCullingMode nebulaCullingModeBeforeSky;
#endif
        private ParticleSystem fallingStarPS;
        private ParticleSystem ringPS;
        private ParticleSystem auroraPS;
        private ParticleSystem pulseRingPS;
        private ParticleSystem bubblePS;

        // 两侧频谱粒子系统
        private ParticleSystem spectrumLeftPS;
        private ParticleSystem spectrumRightPS;
        private Material spectrumBarMaterial;
        private bool stageRailRequested;
        private bool stageRailActive;
        private bool atriumRequested;
        private bool atriumActive;
        private bool stageGlassRequested;
        private bool mirrorCovered;
        private ParticleSystem[] ambientLayers;

        // AudioLink 频谱数据
        private float[] spectrumBandValues; // 8频段值
        private float[] spectrumBandSmoothed; // 平滑后的值
        private float[] spectrumBarHeights; // 两侧共用的逐点频谱
        private float[] spectrumBarHeightsSmoothed; // 平滑后的高度
        private bool audioLinkAvailable = false;

        // AudioLink 反射缓存（避免每帧查找）
        private System.Type audioLinkCachedType;
        private MonoBehaviour audioLinkCachedInstance;
        private System.Reflection.MethodInfo audioLinkGetDataMethod;

        // 反射委托化：CreateDelegate 之后按普通委托调用，零装箱零 object[] 分配
        // （原来每帧 ~512 次 MethodInfo.Invoke：8频段×16bin + 128柱×3点插值，~28KB/帧 GC）
        private System.Func<Vector2, Vector4> _audioLinkGetData;
        private readonly float[] _audioLinkBins = new float[128];
        private float _audioLinkNoDataTimer = 0f;
        private System.Reflection.MethodInfo audioLinkIsAvailableMethod;

        // 流星层 speedModifier 缓存
        private float currentFallingStarSpeedMod = 1f;

        // 基准值
        private int baseStardustMaxParticles;
        private int baseStardustRate;
        private int baseBokehMaxParticles;
        private int baseCrystalsMaxParticles;
        private int baseFallingStarMaxParticles;
        private int baseFallingStarRate;

        // 状态
        private float currentParticleDensity = 1.0f;
        private float currentHueOffset = 0f;
        private float currentBrightness = 1f;
        private GamePhase currentPhase = GamePhase.Menu;

        // 缓存
        private ParticleSystem.Particle[] crystalBuffer;
        private int crystalBufferCapacity = 0;
        private float currentBokehSpeedModifier = 1f;
        private Color currentBackgroundColor;

        // 音频响应 Gradient 缓存（避免每帧 GC）
        private Gradient cachedStardustGrad;
        private GradientColorKey[] cachedStardustColorKeys;
        private GradientAlphaKey[] cachedStardustAlphaKeys;

        // BPM 精准节拍驱动
        private double nextBeatTimeMs = -1;
        private double currentMsPerBeat = 500; // 默认 120BPM
        private int currentTimingPointIndex = -1;
        private Beatmap cachedBeatmapRef;
        private Camera _cachedCam;
        private RhythmGameManager rhythmGameManager;
        private float beatBrightnessPulse = 0f; // 节拍亮度脉冲值
        private float stageBeatBrightnessPulse;
        private double lastBeatMusicTimeMs = double.NaN;
        private bool isKiaiActive = false;
        internal float KiaiElapsed { get; private set; }
        internal int TimelineRevision { get; private set; }
        internal StageTones Tones { get; private set; }
        private float performanceHue = -1f;

        /// <summary>当前节拍脉冲（只读）。舞台灯等外部系统复用它，避免各算一套。</summary>
        public float BeatPulse
        {
            get { return beatBrightnessPulse; }
        }

        /// <summary>供舞台使用的独立基础节拍，不受 Kiai 边界或环境倍率影响。</summary>
        public float StageBeatPulse
        {
            get { return Mathf.Clamp01(stageBeatBrightnessPulse); }
        }

        /// <summary>开局、Retry 或显式跳转后丢弃旧调度，下次更新直接定位目标拍。</summary>
        public void ResetBeatTiming(RhythmGameManager manager)
        {
            TimelineRevision++;
            ClearSpectrumSamples();
            // 开局与重试在缓冲前重置，跳过前奏时已经在播放。独立轮换，不消耗全局随机序列。
            if (
                currentPhase == GamePhase.Playing
                && manager != null
                && !manager.isPlaying
                && !manager.IsPaused
            )
            {
                performanceHue =
                    performanceHue < 0f
                        ? (System.Environment.TickCount & 65535) / 65536f
                        : Mathf.Repeat(performanceHue + .381966f, 1f);
                Tones = new StageTones(performanceHue, 0f, 0f);
            }
            rhythmGameManager = manager;
            cachedBeatmapRef = null;
            currentTimingPointIndex = -1;
            nextBeatTimeMs = -1;
            lastBeatMusicTimeMs = double.NaN;
            stageBeatBrightnessPulse = 0f;
            beatBrightnessPulse = 0f;
        }

        /// <summary>当前是否处于 Kiai 段（只读）。</summary>
        public bool IsKiaiActive
        {
            get { return isKiaiActive; }
        }

        /// <summary>取某个频段的平滑值（只读，0~1）。舞台灯等外部系统复用它。</summary>
        public float GetSpectrumBand(int index)
        {
            if (spectrumBandSmoothed == null || index < 0 || index >= spectrumBandSmoothed.Length)
                return 0f;
            return spectrumBandSmoothed[index];
        }

        // 灯槽直接复用低频增益和非线性重映射之后的采样，避免两次放大。
        internal float GetRailEnergy(int first, int end)
        {
            if (spectrumBarHeightsSmoothed == null)
                return 0f;
            int count = spectrumBarHeightsSmoothed.Length;
            first = Mathf.Clamp(first * count / SpectrumRail.Count, 0, count);
            end = Mathf.Clamp(end * count / SpectrumRail.Count, 0, count);
            if (end <= first)
                return 0f;
            float sum = 0f;
            for (int i = first; i < end; i++)
                sum += spectrumBarHeightsSmoothed[i];
            return Mathf.Sqrt(sum / (end - first));
        }

        /// <summary>频段数量（只读）。</summary>
        public int SpectrumBandCount
        {
            get { return spectrumBandSmoothed != null ? spectrumBandSmoothed.Length : 0; }
        }

        /// <summary>当前阶段（只读）。</summary>
        public GamePhase CurrentPhase
        {
            get { return currentPhase; }
        }

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else
            {
                Destroy(gameObject);
                return;
            }

            // 初始化频谱数组
            spectrumBandValues = new float[spectrumBands];
            spectrumBandSmoothed = new float[spectrumBands];
            spectrumBarHeights = new float[spectrumBarCount];
            spectrumBarHeightsSmoothed = new float[spectrumBarCount];

            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;

            InitializeGradients();
            SetupCamera();
            GenerateResources();

            CreateMirrorFloor();
            SetFpsVisible(
                SettingsManager.Instance != null
                    ? SettingsManager.Instance.Settings.showFps
                    : PlayerPrefs.GetInt("Settings_ShowFps", 0) == 1
            );
            CreateNebulaLayer();
            CreateStardustLayer();
            CreateFallingStarLayer();
            CreateBokehLayer();
            CreateCrystalsLayer();
            CreateRingLayer();
            CreateAuroraLayer();
            CreatePulseRingLayer();
            CreateBubbleLayer();
            ambientLayers = new[]
            {
                nebulaPS,
                stardustPS,
                fallingStarPS,
                bokehPS,
                crystalsPS,
                ringPS,
                auroraPS,
                pulseRingPS,
                bubblePS,
            };
            CreateSpectrumBarsLayer();

            SetEnvironmentState(EnvironmentState.Idle);
            ApplyPhase(GamePhase.Menu);

            // 延迟查找 RhythmGameManager（可能尚未初始化）
            Invoke(nameof(FindRhythmGameManager), 1f);
            // AudioLink检测在场景切换时自动执行，无需在Awake中调用
        }

        private void CheckAudioLinkAvailability()
        {
            // 只在GamePhase.Playing时需要AudioLink，其他场景不需要频谱
            if (currentPhase != GamePhase.Playing)
            {
                audioLinkAvailable = false;
                audioLinkCachedInstance = null;
                return;
            }

            // 检查AudioLink是否可用（注意：AudioLink类在AudioLink命名空间中）
            if (audioLinkCachedType == null)
            {
                audioLinkCachedType = System.Type.GetType("AudioLink.AudioLink, AudioLink");
            }

            if (audioLinkCachedType != null)
            {
                // 如果实例已缓存，使用缓存；否则查找新实例
                if (audioLinkCachedInstance == null)
                {
                    audioLinkCachedInstance =
                        FindAnyObjectByType(audioLinkCachedType) as MonoBehaviour;
                    // 场景重载后 AudioLink 是全新实例；旧委托仍绑定已销毁实例，
                    // 其 GetDataAtPixel 只会返回冻结的旧 audioData 数组（频谱卡死根因），必须重建
                    _audioLinkGetData = null;
                }

                if (audioLinkCachedInstance != null)
                {
                    // 缓存反射方法（只缓存一次）
                    if (audioLinkGetDataMethod == null)
                    {
                        audioLinkGetDataMethod = audioLinkCachedType.GetMethod(
                            "GetDataAtPixel",
                            new System.Type[] { typeof(Vector2) }
                        );
                    }
                    if (_audioLinkGetData == null && audioLinkGetDataMethod != null)
                    {
                        try
                        {
                            _audioLinkGetData = (System.Func<Vector2, Vector4>)
                                System.Delegate.CreateDelegate(
                                    typeof(System.Func<Vector2, Vector4>),
                                    audioLinkCachedInstance,
                                    audioLinkGetDataMethod
                                );
                        }
                        catch (System.Exception e)
                        {
                            Debug.LogWarning(
                                $"[EtherealEnvironment] AudioLink 委托创建失败，禁用 AudioLink 通道: {e.Message}"
                            );
                            audioLinkAvailable = false;
                            audioLinkCachedInstance = null;
                        }
                    }
                    if (audioLinkIsAvailableMethod == null)
                    {
                        audioLinkIsAvailableMethod = audioLinkCachedType.GetMethod(
                            "AudioDataIsAvailable",
                            System.Reflection.BindingFlags.Public
                                | System.Reflection.BindingFlags.Instance
                        );
                    }

                    // 关键修复：启用 audioDataToggle 以允许 GPU Readback
                    // AudioLink 默认 audioDataToggle = false，导致 GetDataAtPixel() 返回空数据
                    var audioDataToggleField = audioLinkCachedType.GetField(
                        "audioDataToggle",
                        System.Reflection.BindingFlags.Public
                            | System.Reflection.BindingFlags.NonPublic
                            | System.Reflection.BindingFlags.Instance
                    );
                    if (audioDataToggleField != null)
                    {
                        bool currentValue = (bool)
                            audioDataToggleField.GetValue(audioLinkCachedInstance);
                        if (!currentValue)
                        {
                            // 尝试调用 EnableReadback() 方法
                            var enableReadbackMethod = audioLinkCachedType.GetMethod(
                                "EnableReadback",
                                System.Reflection.BindingFlags.Public
                                    | System.Reflection.BindingFlags.Instance
                            );
                            if (enableReadbackMethod != null)
                            {
                                enableReadbackMethod.Invoke(audioLinkCachedInstance, null);
                                Debug.Log(
                                    "[EtherealEnvironment] 已启用 AudioLink 数据回读 (EnableReadback)"
                                );
                            }
                            else
                            {
                                // 直接设置字段
                                audioDataToggleField.SetValue(audioLinkCachedInstance, true);
                                Debug.Log(
                                    "[EtherealEnvironment] 已启用 AudioLink 数据回读 (直接设置 audioDataToggle)"
                                );
                            }
                        }
                    }

                    // 优化延迟：降低fade参数实现即时响应
                    // fadeLength 控制线性衰减拖尾，fadeExpFalloff 控制指数衰减
                    var fadeLengthField = audioLinkCachedType.GetField(
                        "fadeLength",
                        System.Reflection.BindingFlags.Public
                            | System.Reflection.BindingFlags.Instance
                    );
                    var fadeExpFalloffField = audioLinkCachedType.GetField(
                        "fadeExpFalloff",
                        System.Reflection.BindingFlags.Public
                            | System.Reflection.BindingFlags.Instance
                    );
                    if (fadeLengthField != null)
                    {
                        fadeLengthField.SetValue(audioLinkCachedInstance, 0.05f); // 从默认0.25降到0.05，大幅减少拖尾
                    }
                    if (fadeExpFalloffField != null)
                    {
                        fadeExpFalloffField.SetValue(audioLinkCachedInstance, 0.9f); // 更快的指数衰减
                    }
                    Debug.Log("[EtherealEnvironment] 已优化 AudioLink fade 参数，实现即时响应");

                    // 检查 AudioDataIsAvailable() 方法确认数据可用
                    if (audioLinkIsAvailableMethod != null)
                    {
                        bool dataAvailable = (bool)
                            audioLinkIsAvailableMethod.Invoke(audioLinkCachedInstance, null);
                        if (dataAvailable)
                        {
                            audioLinkAvailable = true;
                            Debug.Log("[EtherealEnvironment] AudioLink 数据已可用，频谱功能启用");
                        }
                        else
                        {
                            Debug.LogWarning(
                                "[EtherealEnvironment] ⚠️ AudioLink 数据回读尚未就绪，可能在下一帧生效"
                            );
                            // 仍然标记为可用，下一帧应该能工作
                            audioLinkAvailable = true;
                        }
                    }
                    else
                    {
                        audioLinkAvailable = true;
                        Debug.Log("[EtherealEnvironment] AudioLink 已检测到，频谱数据可用");
                    }
                    return;
                }
                else
                {
                    // AudioLink包存在但场景中没有AudioLink实例
                    audioLinkCachedInstance = null;
                    Debug.LogWarning("[EtherealEnvironment] ⚠️ AudioLink包已安装但场景中无实例！");
                    Debug.LogWarning(
                        "[EtherealEnvironment] 请在GameScene中添加AudioLink预制体：Packages/com.llealloo.audiolink/Runtime/Prefabs/AudioLink.prefab"
                    );
                }
            }

            audioLinkAvailable = false;
            audioLinkCachedInstance = null;
            Debug.Log(
                "[EtherealEnvironment] 使用 AudioVisualizationManager 三频段数据作为fallback"
            );
        }

        private void FindRhythmGameManager()
        {
            if (currentPhase != GamePhase.Playing)
                return;

            rhythmGameManager = FindFirstObjectByType<RhythmGameManager>();
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SetupCamera();
            if (fpsRequested)
                PositionFpsDisplay();
            DetectPhase(scene);
            // 每次加载场景时重新检测AudioLink（因为AudioLink预制体可能只在特定场景存在）
            CheckAudioLinkAvailability();
            // RhythmGameManager 是 GameScene 场景对象，Awake 时的一次性查找在完整流程下必为 null，
            // 进 GameScene 后延迟重找，否则节拍/Kiai 环境响应全程失效
            if (currentPhase == GamePhase.Playing)
            {
                CancelInvoke(nameof(FindRhythmGameManager));
                Invoke(nameof(FindRhythmGameManager), 1f);
            }
        }

        void OnActiveSceneChanged(Scene oldScene, Scene newScene)
        {
            DetectPhase(newScene);
            // 场景切换时重新检测AudioLink
            CheckAudioLinkAvailability();
        }

#if UNITY_ANDROID || UNITY_EDITOR
        void OnEnable()
        {
            if (StageProfile.Current.Standalone)
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeSkyRender;
        }

        void OnDisable()
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeforeSkyRender;
            RestoreNebulaSkyCover();
        }
#endif

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;

            // 释放运行时生成的材质与贴图（此前仅进程退出才回收）
            Destroy(nebulaMaterial);
            Destroy(particleMaterial);
            Destroy(fallingStarMaterial);
            Destroy(bokehMaterial);
            Destroy(crystalMaterial);
            Destroy(ringMaterial);
            Destroy(auroraMaterial);
            Destroy(pulseMaterial);
            Destroy(bubbleMaterial);
            Destroy(mirrorFloorMaterial);
            Destroy(spectrumBarMaterial);
            Destroy(mirrorFallbackMaterial);

            Destroy(glowTexture);
            Destroy(spectrumTexture);
            Destroy(bokehTexture);
            Destroy(nebulaTexture);

            _nearbyOriginals.Clear();
        }

        void DetectPhase(Scene scene)
        {
            string name = scene.name;
            if (name.Contains("Game") && !name.Contains("Test"))
                ApplyPhase(GamePhase.Playing);
            else if (name.Contains("Result"))
                ApplyPhase(GamePhase.Result);
            else
                ApplyPhase(GamePhase.Menu);
        }

        /// <summary>
        /// 根据 GamePhase 切换整体氛围：
        /// - Menu：流星活跃、光斑大而密、背景紫罗兰
        /// - Playing：流星减少、粒子让位、背景更深
        /// - Result：恢复柔和、轻微庆祝
        /// </summary>
        void ApplyPhase(GamePhase phase)
        {
#if UNITY_ANDROID || UNITY_EDITOR
            RestoreNebulaSkyCover();
#endif
            // 切换到非 Playing 阶段时，重置频谱状态（防止结算场景频谱残留）
            if (currentPhase == GamePhase.Playing && phase != GamePhase.Playing)
            {
                // 退场后不再持有旧玩法组件及其解码音轨。
                CancelInvoke(nameof(FindRhythmGameManager));
                rhythmGameManager = null;
                cachedBeatmapRef = null;
                Tones = default;
                ResetSpectrumState();
            }

            currentPhase = phase;

            // 背景色平滑切换
            switch (phase)
            {
                case GamePhase.Menu:
                    currentBackgroundColor = menuBackgroundColor;
                    break;
                case GamePhase.Playing:
                    currentBackgroundColor = gameBackgroundColor;
                    break;
                case GamePhase.Result:
                    currentBackgroundColor = resultBackgroundColor;
                    break;
            }

            SetupCamera();

            // 流星层：菜单时全量，游戏中大幅减少，结算中等
            if (fallingStarPS != null)
            {
                var main = fallingStarPS.main;
                var emission = fallingStarPS.emission;
                switch (phase)
                {
                    case GamePhase.Menu:
                        main.maxParticles = baseFallingStarMaxParticles;
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(baseFallingStarRate);
                        break;
                    case GamePhase.Playing:
                        main.maxParticles = Mathf.RoundToInt(baseFallingStarMaxParticles * 0.15f);
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(
                            Mathf.RoundToInt(baseFallingStarRate * 0.1f)
                        );
                        break;
                    case GamePhase.Result:
                        main.maxParticles = Mathf.RoundToInt(baseFallingStarMaxParticles * 0.5f);
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(
                            Mathf.RoundToInt(baseFallingStarRate * 0.4f)
                        );
                        break;
                }
            }

            // 光斑层：菜单更大更密
            if (bokehPS != null)
            {
                var main = bokehPS.main;
                var emission = bokehPS.emission;
                switch (phase)
                {
                    case GamePhase.Menu:
                        main.maxParticles = baseBokehMaxParticles;
                        main.startSize = new ParticleSystem.MinMaxCurve(
                            bokehMinSize,
                            bokehMaxSizeMenu
                        );
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(bokehRateMenu);
                        break;
                    case GamePhase.Playing:
                        main.maxParticles = Mathf.RoundToInt(baseBokehMaxParticles * 0.6f);
                        main.startSize = new ParticleSystem.MinMaxCurve(
                            bokehMinSize,
                            bokehMaxSizeGame
                        );
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(bokehRateGame);
                        break;
                    case GamePhase.Result:
                        main.maxParticles = Mathf.RoundToInt(baseBokehMaxParticles * 0.8f);
                        main.startSize = new ParticleSystem.MinMaxCurve(
                            bokehMinSize,
                            bokehMaxSizeMenu * 0.8f
                        );
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(
                            Mathf.RoundToInt(bokehRateMenu * 0.6f)
                        );
                        break;
                }
            }

            // 环状光带：菜单全量，游戏中极少量，结算中等
            if (ringPS != null)
            {
                var main = ringPS.main;
                var emission = ringPS.emission;
                switch (phase)
                {
                    case GamePhase.Menu:
                        main.maxParticles = ringParticleCount;
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(
                            Mathf.RoundToInt(ringParticleCount / 8f)
                        );
                        break;
                    case GamePhase.Playing:
                        main.maxParticles = Mathf.RoundToInt(ringParticleCount * 0.1f);
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(
                            Mathf.RoundToInt(ringParticleCount / 40f)
                        );
                        break;
                    case GamePhase.Result:
                        main.maxParticles = Mathf.RoundToInt(ringParticleCount * 0.5f);
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(
                            Mathf.RoundToInt(ringParticleCount / 16f)
                        );
                        break;
                }
            }

            // 极光丝带：菜单全量，游戏中完全禁用，结算少量
            if (auroraPS != null)
            {
                var main = auroraPS.main;
                var emission = auroraPS.emission;
                switch (phase)
                {
                    case GamePhase.Menu:
                        main.maxParticles = auroraMaxParticles;
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(auroraEmissionRate);
                        break;
                    case GamePhase.Playing:
                        main.maxParticles = 0;
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(0);
                        break;
                    case GamePhase.Result:
                        main.maxParticles = Mathf.RoundToInt(auroraMaxParticles * 0.3f);
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(1);
                        break;
                }
            }

            // 脉冲波纹：跨 Phase 存在，数量不同（由 burst 驱动）
            if (pulseRingPS != null)
            {
                var main = pulseRingPS.main;
                switch (phase)
                {
                    case GamePhase.Menu:
                        main.maxParticles = pulseRingMaxParticles;
                        break;
                    case GamePhase.Playing:
                        main.maxParticles = pulseBurstCountGame;
                        break;
                    case GamePhase.Result:
                        main.maxParticles = Mathf.RoundToInt(pulseRingMaxParticles * 0.6f);
                        break;
                }
            }

            // 上升气泡：菜单全量，游戏中完全禁用，结算少量
            if (bubblePS != null)
            {
                var main = bubblePS.main;
                var emission = bubblePS.emission;
                switch (phase)
                {
                    case GamePhase.Menu:
                        main.maxParticles = bubbleMaxParticles;
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(bubbleEmissionRate);
                        break;
                    case GamePhase.Playing:
                        main.maxParticles = 0;
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(0);
                        break;
                    case GamePhase.Result:
                        main.maxParticles = Mathf.RoundToInt(bubbleMaxParticles * 0.4f);
                        emission.rateOverTime = new ParticleSystem.MinMaxCurve(4);
                        break;
                }
            }
        }

        void InitializeGradients()
        {
            // 初始化星尘音频响应 Gradient 缓存
            cachedStardustColorKeys = new GradientColorKey[]
            {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(Color.white, 1f),
            };
            cachedStardustAlphaKeys = new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(stardustAlpha, 0.15f),
                new GradientAlphaKey(stardustAlpha * 0.8f, 0.85f),
                new GradientAlphaKey(0f, 1f),
            };
            cachedStardustGrad = new Gradient();
            cachedStardustGrad.SetKeys(cachedStardustColorKeys, cachedStardustAlphaKeys);

            gradientIdle = CreateGradient3(
                new Color(0.2f, 0.1f, 0.7f),
                new Color(0.6f, 0.2f, 0.8f),
                new Color(1.0f, 0.4f, 0.7f),
                stardustAlpha
            );

            gradientCombo = CreateGradient3(
                new Color(0.05f, 0.5f, 0.9f),
                new Color(0.1f, 0.8f, 0.7f),
                new Color(0.2f, 1.0f, 0.8f),
                stardustAlpha
            );

            gradientKiai = CreateGradient3(
                new Color(1.0f, 0.7f, 0.15f),
                new Color(1.0f, 0.5f, 0.3f),
                new Color(1.0f, 0.9f, 0.75f),
                stardustAlpha * 1.8f
            );
        }

        Gradient CreateGradient3(Color a, Color b, Color c, float alpha)
        {
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(a, 0f),
                    new GradientColorKey(b, 0.5f),
                    new GradientColorKey(c, 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(alpha, 0f),
                    new GradientAlphaKey(alpha * 1.2f, 0.5f),
                    new GradientAlphaKey(alpha, 1f),
                }
            );
            return g;
        }

        void SetupCamera()
        {
            _cachedCam = Camera.main;
            if (_cachedCam != null)
            {
                _cachedCam.clearFlags = CameraClearFlags.SolidColor;
                _cachedCam.backgroundColor = currentBackgroundColor;
            }
        }

        void GenerateResources()
        {
            // 辉光贴图（提升分辨率）
            int glowSize = 256;
            glowTexture = new Texture2D(glowSize, glowSize, TextureFormat.RGBA32, false);
            glowTexture.filterMode = FilterMode.Bilinear; // 平滑过滤
            float center = glowSize * 0.5f;
            for (int y = 0; y < glowSize; y++)
            {
                for (int x = 0; x < glowSize; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                    float nd = Mathf.Clamp01(dist / center);
                    float core = Mathf.Pow(1f - nd, 6f);
                    float glow = Mathf.Pow(1f - nd, 2.2f) * 0.35f;
                    float alpha = Mathf.Clamp01(core + glow);
                    float coreRatio = core / (alpha + 0.001f);
                    glowTexture.SetPixel(
                        x,
                        y,
                        new Color(
                            Mathf.Lerp(0.7f, 1f, coreRatio),
                            Mathf.Lerp(0.8f, 1f, coreRatio),
                            1f,
                            alpha
                        )
                    );
                }
            }
            glowTexture.Apply();

            // 频谱专用条形贴图（带RGB发光渐变，增加立体感）
            // 使用非正方形贴图：宽度窄，高度大
            int spectrumWidth = 64;
            int spectrumHeight = 256;
            spectrumTexture = new Texture2D(
                spectrumWidth,
                spectrumHeight,
                TextureFormat.RGBA32,
                false
            );
            spectrumTexture.filterMode = FilterMode.Bilinear;
            float halfWidth = spectrumWidth * 0.5f;

            for (int y = 0; y < spectrumHeight; y++)
            {
                // 垂直方向：底部到顶部的亮度渐变
                float verticalPos = (float)y / spectrumHeight;
                float verticalBrightness = Mathf.Pow(1f - verticalPos, 2f);

                for (int x = 0; x < spectrumWidth; x++)
                {
                    // 水平方向：中心亮边缘暗，模拟圆柱体截面
                    float horizontalDist = Mathf.Abs(x - halfWidth) / halfWidth;
                    // 核心发光区（高亮度）
                    float coreGlow = Mathf.Pow(1f - horizontalDist, 6f);
                    // 外层辉光（RGB发散）
                    float outerGlow = Mathf.Pow(1f - horizontalDist, 2f) * 0.4f;
                    // 边缘RGB光晕（增强立体感）
                    float edgeGlow = Mathf.Exp(-Mathf.Pow((horizontalDist - 0.6f) * 3f, 2f)) * 0.3f;

                    float alpha = coreGlow + outerGlow + edgeGlow;
                    float coreRatio = coreGlow / (alpha + 0.001f);

                    // RGB发光：中心偏白，边缘偏暖色/冷色（立体感）
                    // 水平位置影响色温：中心白色，左边缘偏暖橙，右边缘偏冷青
                    float hueShift = (x - halfWidth) / halfWidth; // -1到1
                    float r = Mathf.Lerp(0.8f, 1f, coreRatio) + hueShift * 0.15f; // 右侧偏青（r减少）
                    float g = Mathf.Lerp(0.9f, 1f, coreRatio) - Mathf.Abs(hueShift) * 0.1f;
                    float b = 1f - hueShift * 0.15f; // 左侧偏橙（b减少）

                    spectrumTexture.SetPixel(
                        x,
                        y,
                        new Color(
                            Mathf.Clamp01(r),
                            Mathf.Clamp01(g),
                            Mathf.Clamp01(b),
                            Mathf.Clamp01(alpha * (0.6f + verticalBrightness * 0.4f))
                        )
                    );
                }
            }
            spectrumTexture.Apply();

            // Bokeh 贴图（提升分辨率）
            int bokehSize = 256;
            bokehTexture = new Texture2D(bokehSize, bokehSize, TextureFormat.RGBA32, false);
            float bCenter = bokehSize * 0.5f;
            for (int y = 0; y < bokehSize; y++)
            {
                for (int x = 0; x < bokehSize; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(bCenter, bCenter));
                    float nd = Mathf.Clamp01(dist / bCenter);
                    float disk = Mathf.Pow(1f - nd, 1.5f);
                    float ring = Mathf.Exp(-Mathf.Pow((nd - 0.7f) * 5f, 2f)) * 0.2f;
                    bokehTexture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(disk + ring)));
                }
            }
            bokehTexture.Apply();

            // 星云贴图
            int nebulaSize = 128;
            nebulaTexture = new Texture2D(nebulaSize, nebulaSize, TextureFormat.RGBA32, false);
            float nCenter = nebulaSize * 0.5f;
            for (int y = 0; y < nebulaSize; y++)
            {
                for (int x = 0; x < nebulaSize; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(nCenter, nCenter));
                    float nd = Mathf.Clamp01(dist / nCenter);
                    nebulaTexture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(1f - nd, 1.2f)));
                }
            }
            nebulaTexture.Apply();

            Shader additiveShader =
                Shader.Find("Mobile/Particles/Additive")
                ?? Shader.Find("Legacy Shaders/Particles/Additive")
                ?? Shader.Find("Particles/Standard Unlit");

            if (additiveShader == null)
            {
                Debug.LogError("[EtherealEnvironment] 未找到可用粒子 Shader！");
                return;
            }

            nebulaMaterial = new Material(additiveShader)
            {
                enableInstancing = true,
                renderQueue = 1999,
            };
            nebulaMaterial.SetTexture("_MainTex", nebulaTexture);

            particleMaterial = new Material(additiveShader)
            {
                enableInstancing = true,
                renderQueue = 2000,
            };
            particleMaterial.SetTexture("_MainTex", glowTexture);

            fallingStarMaterial = new Material(additiveShader)
            {
                enableInstancing = true,
                renderQueue = 2000,
            };
            fallingStarMaterial.SetTexture("_MainTex", glowTexture);

            bokehMaterial = new Material(additiveShader)
            {
                enableInstancing = true,
                renderQueue = 2001,
            };
            bokehMaterial.SetTexture("_MainTex", bokehTexture);

            crystalMaterial = new Material(additiveShader)
            {
                enableInstancing = true,
                renderQueue = 2002,
            };
            crystalMaterial.SetTexture("_MainTex", glowTexture);

            ringMaterial = new Material(additiveShader)
            {
                enableInstancing = true,
                renderQueue = 2003,
            };
            ringMaterial.SetTexture("_MainTex", glowTexture);

            auroraMaterial = new Material(additiveShader)
            {
                enableInstancing = true,
                renderQueue = 1998,
            };
            auroraMaterial.SetTexture("_MainTex", nebulaTexture);

            pulseMaterial = new Material(additiveShader)
            {
                enableInstancing = true,
                renderQueue = 2004,
            };
            pulseMaterial.SetTexture("_MainTex", glowTexture);

            bubbleMaterial = new Material(additiveShader)
            {
                enableInstancing = true,
                renderQueue = 2001,
            };
            bubbleMaterial.SetTexture("_MainTex", glowTexture);

            // 镜面地板材质（URP Lit — 深邃空灵镜面）
            Shader mirrorShader = Shader.Find("Universal Render Pipeline/Lit");
            if (mirrorShader != null)
            {
                mirrorFloorMaterial = new Material(mirrorShader);
                // 透明模式
                mirrorFloorMaterial.SetFloat("_Surface", 1.0f); // 透明模式（Transparent）
                mirrorFloorMaterial.SetFloat("_Blend", 0.0f); // Alpha 混合模式
                mirrorFloorMaterial.SetInt(
                    "_SrcBlend",
                    (int)UnityEngine.Rendering.BlendMode.SrcAlpha
                );
                mirrorFloorMaterial.SetInt(
                    "_DstBlend",
                    (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha
                );
                mirrorFloorMaterial.SetInt("_ZWrite", 0);
                mirrorFloorMaterial.renderQueue = 3000;

                // 深邃空灵镜面效果
                mirrorFloorMaterial.SetColor(
                    "_BaseColor",
                    new Color(0.02f, 0.02f, 0.03f, mirrorFloorAlpha)
                );
                mirrorFloorMaterial.SetFloat("_Metallic", 0.8f);
                mirrorFloorMaterial.SetFloat("_Smoothness", 0.95f);

                // 发光（极微弱自发光，增强空灵感）
                mirrorFloorMaterial.EnableKeyword("_EMISSION");
                mirrorFloorMaterial.SetColor("_EmissionColor", new Color(0.01f, 0.015f, 0.02f, 1f));
            }
        }

        // ---- 镜面地板 ----
        void CreateMirrorFloor()
        {
            mirrorFloorObj = new GameObject("MirrorFloor");
            mirrorFloorObj.transform.SetParent(transform);
            mirrorFloorObj.transform.localPosition = Vector3.zero;
            mirrorFloorObj.transform.localRotation = Quaternion.identity; // 旋转 0,0,0

            // 创建网格
            MeshFilter mf = mirrorFloorObj.AddComponent<MeshFilter>();
            Mesh mesh = new Mesh();

            // 5m正方形地板（水平放置在地面 Y=0）
            float halfSize = mirrorFloorSize * 0.5f;
            Vector3[] vertices = new Vector3[]
            {
                new Vector3(-halfSize, 0, -halfSize),
                new Vector3(halfSize, 0, -halfSize),
                new Vector3(halfSize, 0, halfSize),
                new Vector3(-halfSize, 0, halfSize),
            };
            int[] triangles = new int[] { 0, 2, 1, 0, 3, 2 };
            Vector2[] uv = new Vector2[]
            {
                new Vector2(0, 0),
                new Vector2(1, 0),
                new Vector2(1, 1),
                new Vector2(0, 1),
            };

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.uv = uv;
            mesh.RecalculateNormals();
            mf.mesh = mesh;

            // 添加渲染器
            MeshRenderer mr = mirrorFloorObj.AddComponent<MeshRenderer>();
            if (mirrorFloorMaterial != null)
            {
                mr.material = mirrorFloorMaterial;
            }
            else
            {
                var fallbackShader = Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
                if (fallbackShader != null)
                {
                    mirrorFallbackMaterial = new Material(fallbackShader);
                    mirrorFallbackMaterial.color = new Color(0.6f, 0.7f, 0.8f, mirrorFloorAlpha);
                    mr.material = mirrorFallbackMaterial;
                }
            }

            // 确保地板在正确位置接收阴影
            mr.receiveShadows = true;
        }

        public void SetFpsVisible(bool visible)
        {
            // 画质选项也会重新应用此设置，已显示的面板留在原来的世界位置。
            if (fpsRequested == visible && fpsDisplay != null)
                return;
            if (visible && fpsDisplay == null && mirrorFloorObj != null)
            {
                var prefab = Resources.Load<GameObject>("GraphyFloorDisplay");
                if (prefab == null)
                {
                    Debug.LogError("[EtherealEnvironment] GraphyFloorDisplay prefab is missing.");
                    return;
                }

                fpsDisplay = Instantiate(prefab, mirrorFloorObj.transform, false);
                fpsDisplay.name = "Graphy Performance Monitor";
                fpsDisplay.transform.localScale = Vector3.one * 0.0015f;
                fpsDisplay.transform.localPosition = new Vector3(0f, 1.2f, 2f);
                fpsDisplay.transform.localRotation = Quaternion.Euler(60f, 0f, 0f);
            }

            fpsRequested = visible;
            if (visible)
                PositionFpsDisplay();
            else
            {
                fpsPositionPending = false;
                if (fpsDisplay != null)
                    fpsDisplay.SetActive(false);
            }
        }

        private void PositionFpsDisplay()
        {
            if (fpsDisplay == null)
                return;
            if (_cachedCam == null)
                _cachedCam = Camera.main;

            // sceneLoaded 早于新 Rig 的首份头姿。跟踪就绪前不显示临时眼位上的面板。
            var tracking =
                _cachedCam != null ? _cachedCam.GetComponentInParent<StageTrackingSpace>() : null;
            fpsPositionPending = _cachedCam == null || (tracking != null && tracking.AwaitingPose);
            if (fpsPositionPending)
            {
                fpsDisplay.SetActive(false);
                return;
            }

            // 保留原先的前下方布局；1.75m 是头显到面板中心的世界距离，
            // 而不是父节点的 local Z。打开时定位，不随转头晃动。
            Vector3 playerPosition = _cachedCam.transform.position;
            Vector3 direction =
                mirrorFloorObj.transform.TransformPoint(new Vector3(0f, 1f, 2f)) - playerPosition;
            if (direction.sqrMagnitude < 0.0001f)
                direction = mirrorFloorObj.transform.forward;
            fpsDisplay.transform.position = playerPosition + direction.normalized * 1.75f;
            fpsDisplay.SetActive(true);
        }

        // ---- 星云层 ----
        void CreateNebulaLayer()
        {
            GameObject go = new GameObject("LayerA_NebulaClouds");
            go.transform.SetParent(transform);

            nebulaPS = go.AddComponent<ParticleSystem>();
            var main = nebulaPS.main;
            main.maxParticles = nebulaCount;
            main.startLifetime = new ParticleSystem.MinMaxCurve(30f, 50f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.005f, 0.02f);
            main.startSize = new ParticleSystem.MinMaxCurve(nebulaMinSize, nebulaMaxSize);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.35f, 0.1f, 0.65f, nebulaAlpha),
                new Color(0.15f, 0.25f, 0.85f, nebulaAlpha)
            );
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var shape = nebulaPS.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = nebulaMaxRadius;
            shape.radiusThickness = 1f;

            var emission = nebulaPS.emission;
            emission.rateOverTime = 1;

            var noise = nebulaPS.noise;
            noise.enabled = true;
            noise.strength = 0.02f;
            noise.frequency = 0.05f;
            noise.scrollSpeed = 0.02f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var colorOL = nebulaPS.colorOverLifetime;
            colorOL.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(nebulaAlpha * 1.5f, 0.15f),
                    new GradientAlphaKey(nebulaAlpha * 1.2f, 0.85f),
                    new GradientAlphaKey(0f, 1f),
                }
            );
            colorOL.color = g;

            var renderer = nebulaPS.GetComponent<ParticleSystemRenderer>();
#if UNITY_ANDROID || UNITY_EDITOR
            nebulaRenderer = renderer;
#endif
            renderer.material = nebulaMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.enableGPUInstancing = true;
        }

        // ---- 星尘层 ----
        void CreateStardustLayer()
        {
            GameObject go = new GameObject("LayerB_DreamyStardust");
            go.transform.SetParent(transform);

            baseStardustMaxParticles = stardustMaxParticles;
            baseStardustRate = stardustRate;

            stardustPS = go.AddComponent<ParticleSystem>();
            var main = stardustPS.main;
            main.maxParticles = stardustMaxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(
                stardustMinLifetime,
                stardustMaxLifetime
            );
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.05f);
            main.startSize = stardustSize;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var shape = stardustPS.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = stardustRadius;

            var emission = stardustPS.emission;
            emission.rateOverTime = stardustRate;

            var noise = stardustPS.noise;
            noise.enabled = true;
            noise.strength = 0.04f;
            noise.frequency = 0.15f;
            noise.scrollSpeed = 0.08f;
            noise.quality = ParticleSystemNoiseQuality.Medium;

            var colorOL = stardustPS.colorOverLifetime;
            colorOL.enabled = true;
            Gradient stardustGrad = new Gradient();
            stardustGrad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(stardustAlpha, 0.15f),
                    new GradientAlphaKey(stardustAlpha * 0.8f, 0.85f),
                    new GradientAlphaKey(0f, 1f),
                }
            );
            colorOL.color = stardustGrad;

            var renderer = stardustPS.GetComponent<ParticleSystemRenderer>();
            renderer.material = particleMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.enableGPUInstancing = true;
        }

        // ---- 流星层（Beat Saber 风格的飘落粒子）----
        void CreateFallingStarLayer()
        {
            GameObject go = new GameObject("LayerC_FallingStars");
            go.transform.SetParent(transform);

            baseFallingStarMaxParticles = fallingStarMaxParticles;
            baseFallingStarRate = Mathf.RoundToInt(fallingStarMaxParticles / 10f); // 约10s填满

            fallingStarPS = go.AddComponent<ParticleSystem>();
            var main = fallingStarPS.main;
            main.maxParticles = fallingStarMaxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 10f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(fallingStarMinSize, fallingStarMaxSize);
            // 冷暖双色星尘，高饱和高亮度确保在深紫背景上可见
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.5f, 0.7f, 1.0f, fallingStarAlpha),
                new Color(0.9f, 0.4f, 1.0f, fallingStarAlpha * 0.7f)
            );
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            // 盒形发射：从头顶向下散布
            var shape = fallingStarPS.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(fallingStarRadius * 2f, 1f, fallingStarRadius * 2f);
            shape.position = new Vector3(0f, fallingStarHeight, 0f);

            var emission = fallingStarPS.emission;
            emission.rateOverTime = baseFallingStarRate;

            // 向下飘落 + 微弱横向飘动
            var velocity = fallingStarPS.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = new ParticleSystem.MinMaxCurve(
                -fallingStarFallSpeed * 0.7f,
                -fallingStarFallSpeed
            );
            velocity.x = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            velocity.space = ParticleSystemSimulationSpace.World;

            // 轻微重力感：粒子越往下越快（使用 ForceOverLifetime 替代不存在的 gravityOverLifetime）
            var gravity = fallingStarPS.forceOverLifetime;
            gravity.enabled = true;
            gravity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            gravity.y = new ParticleSystem.MinMaxCurve(-0.15f, -0.05f);
            gravity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            // 轻柔漂移
            var noise = fallingStarPS.noise;
            noise.enabled = true;
            noise.strength = 0.06f;
            noise.frequency = 0.1f;
            noise.scrollSpeed = 0.05f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            // 淡入淡出，峰值 alpha 足够高
            var colorOL = fallingStarPS.colorOverLifetime;
            colorOL.enabled = true;
            Gradient fallGrad = new Gradient();
            fallGrad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(fallingStarAlpha, 0.1f),
                    new GradientAlphaKey(fallingStarAlpha * 0.8f, 0.7f),
                    new GradientAlphaKey(0f, 1f),
                }
            );
            colorOL.color = fallGrad;

            // 尾巴拉长感（size随lifetime略增再减）
            var sizeOL = fallingStarPS.sizeOverLifetime;
            sizeOL.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(new Keyframe(0f, 0.3f, 0f, 3f));
            sizeCurve.AddKey(new Keyframe(0.1f, 1f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(0.6f, 0.8f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(1f, 0.1f, -1f, 0f));
            sizeOL.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var renderer = fallingStarPS.GetComponent<ParticleSystemRenderer>();
            renderer.material = fallingStarMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.enableGPUInstancing = true;
        }

        // ---- 光斑层 ----
        void CreateBokehLayer()
        {
            GameObject go = new GameObject("LayerD_FloatingBokeh");
            go.transform.SetParent(transform);

            baseBokehMaxParticles = bokehMaxParticles;

            bokehPS = go.AddComponent<ParticleSystem>();
            var main = bokehPS.main;
            main.maxParticles = bokehMaxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 18f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0f);
            main.startSize = new ParticleSystem.MinMaxCurve(bokehMinSize, bokehMaxSizeMenu);
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var shape = bokehPS.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(bokehRadius * 2f, 35f, bokehRadius * 2f);

            var emission = bokehPS.emission;
            emission.rateOverTime = bokehRateMenu;

            var velocity = bokehPS.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = new ParticleSystem.MinMaxCurve(bokehFloatSpeed * 0.4f, bokehFloatSpeed);
            velocity.x = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
            velocity.space = ParticleSystemSimulationSpace.World;

            var noise = bokehPS.noise;
            noise.enabled = true;
            noise.strength = 0.08f;
            noise.frequency = 0.12f;
            noise.scrollSpeed = 0.05f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var colorOL = bokehPS.colorOverLifetime;
            colorOL.enabled = true;
            Gradient alphaGrad = new Gradient();
            alphaGrad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.35f, 0.2f),
                    new GradientAlphaKey(0.3f, 0.6f),
                    new GradientAlphaKey(0f, 1f),
                }
            );
            colorOL.color = alphaGrad;

            var sizeOL = bokehPS.sizeOverLifetime;
            sizeOL.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(new Keyframe(0f, 0.3f, 0f, 2f));
            sizeCurve.AddKey(new Keyframe(0.2f, 1f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(0.7f, 0.9f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(1f, 0.1f, -1f, 0f));
            sizeOL.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var renderer = bokehPS.GetComponent<ParticleSystemRenderer>();
            renderer.material = bokehMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.enableGPUInstancing = true;
        }

        // ---- 晶体层 ----
        void CreateCrystalsLayer()
        {
            GameObject go = new GameObject("LayerE_SlowCrystals");
            go.transform.SetParent(transform);

            baseCrystalsMaxParticles = crystalsMaxParticles;

            crystalsPS = go.AddComponent<ParticleSystem>();
            var main = crystalsPS.main;
            main.maxParticles = crystalsMaxParticles;
            main.startLifetime = 25f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
            main.startSize = new ParticleSystem.MinMaxCurve(
                crystalsSize * 0.8f,
                crystalsSize * 1.2f
            );
            main.startRotation3D = true;

            var shape = crystalsPS.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = crystalsRadius;

            var emission = crystalsPS.emission;
            emission.rateOverTime = 3;

            var rotOL = crystalsPS.rotationOverLifetime;
            rotOL.enabled = true;
            rotOL.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            rotOL.y = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            rotOL.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);

            var colorOL = crystalsPS.colorOverLifetime;
            colorOL.enabled = true;
            Gradient crystalGrad = new Gradient();
            crystalGrad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.25f, 0.15f),
                    new GradientAlphaKey(0.2f, 0.85f),
                    new GradientAlphaKey(0f, 1f),
                }
            );
            colorOL.color = crystalGrad;

            var sizeOL = crystalsPS.sizeOverLifetime;
            sizeOL.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(new Keyframe(0f, 0.4f, 0f, 1.5f));
            sizeCurve.AddKey(new Keyframe(0.2f, 1f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(0.8f, 0.8f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(1f, 0.2f, -1f, 0f));
            sizeOL.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var renderer = crystalsPS.GetComponent<ParticleSystemRenderer>();
            renderer.material = crystalMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.enableGPUInstancing = true;
        }

        // ---- 环状光带层（Beat Saber 风格的环绕粒子）----
        void CreateRingLayer()
        {
            GameObject go = new GameObject("LayerF_RingAura");
            go.transform.SetParent(transform);

            ringPS = go.AddComponent<ParticleSystem>();
            var main = ringPS.main;
            main.maxParticles = ringParticleCount;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 12f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            // 蓝紫色高亮
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.4f, 0.6f, 1.0f, ringParticleAlpha),
                new Color(0.7f, 0.3f, 1.0f, ringParticleAlpha * 0.8f)
            );
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            // 环形发射：在玩家周围的水平圆环上
            var shape = ringPS.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = ringRadius;
            shape.radiusThickness = 0.3f;
            shape.arc = 360f;
            // 圆环平面水平放置
            shape.rotation = new Vector3(90f, 0f, 0f);
            shape.position = new Vector3(0f, ringHeight, 0f);

            var emission = ringPS.emission;
            emission.rateOverTime = Mathf.RoundToInt(ringParticleCount / 8f);

            // 缓慢旋转：让环上的粒子绕圆心缓慢漂流
            var velocity = ringPS.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.orbitalY = new ParticleSystem.MinMaxCurve(
                ringRotSpeed * 0.9f,
                ringRotSpeed * 1.1f
            );
            velocity.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.space = ParticleSystemSimulationSpace.Local;

            // 轻微上下浮动
            var noise = ringPS.noise;
            noise.enabled = true;
            noise.strength = 0.03f;
            noise.frequency = 0.1f;
            noise.scrollSpeed = 0.03f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            // 淡入淡出
            var colorOL = ringPS.colorOverLifetime;
            colorOL.enabled = true;
            Gradient ringGrad = new Gradient();
            ringGrad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(ringParticleAlpha, 0.15f),
                    new GradientAlphaKey(ringParticleAlpha * 0.7f, 0.85f),
                    new GradientAlphaKey(0f, 1f),
                }
            );
            colorOL.color = ringGrad;

            // 呼吸 size
            var sizeOL = ringPS.sizeOverLifetime;
            sizeOL.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(new Keyframe(0f, 0.3f, 0f, 2f));
            sizeCurve.AddKey(new Keyframe(0.15f, 1f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(0.7f, 0.8f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(1f, 0.2f, -1f, 0f));
            sizeOL.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var renderer = ringPS.GetComponent<ParticleSystemRenderer>();
            renderer.material = ringMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.enableGPUInstancing = true;
        }

        // ---- 极光丝带层（水平飘动的梦幻光带）----
        void CreateAuroraLayer()
        {
            GameObject go = new GameObject("LayerG_AuroraRibbons");
            go.transform.SetParent(transform);

            auroraPS = go.AddComponent<ParticleSystem>();
            var main = auroraPS.main;
            main.maxParticles = auroraMaxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(20f, 40f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.03f);
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(auroraMinSizeX, auroraMaxSizeX);
            main.startSizeY = new ParticleSystem.MinMaxCurve(auroraMinSizeY, auroraMaxSizeY);
            main.startSizeZ = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.3f, 0.5f, 1.0f, auroraAlpha),
                new Color(0.6f, 0.2f, 1.0f, auroraAlpha * 1.1f)
            );
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            // 水平层分布
            var shape = auroraPS.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(60f, 4f, 60f);
            shape.position = new Vector3(0f, 8f, 0f);

            var emission = auroraPS.emission;
            emission.rateOverTime = auroraEmissionRate;

            // 极慢水平漂移（全部 RandomBetweenTwoConstants）
            var velocity = auroraPS.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.3f, -0.1f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            velocity.space = ParticleSystemSimulationSpace.World;

            // 低频大幅飘动
            var noise = auroraPS.noise;
            noise.enabled = true;
            noise.strength = 0.5f;
            noise.frequency = 0.03f;
            noise.scrollSpeed = 0.02f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            // 缓慢渐变 size
            var sizeOL = auroraPS.sizeOverLifetime;
            sizeOL.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(new Keyframe(0f, 0.3f, 0f, 1f));
            sizeCurve.AddKey(new Keyframe(0.2f, 0.7f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(0.5f, 1f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(0.8f, 0.7f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(1f, 0.3f, -1f, 0f));
            sizeOL.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            // 淡入淡出
            var colorOL = auroraPS.colorOverLifetime;
            colorOL.enabled = true;
            Gradient auroraGrad = new Gradient();
            auroraGrad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(auroraAlpha * 1.5f, 0.15f),
                    new GradientAlphaKey(auroraAlpha * 1.2f, 0.85f),
                    new GradientAlphaKey(0f, 1f),
                }
            );
            colorOL.color = auroraGrad;

            var auroraRenderer = auroraPS.GetComponent<ParticleSystemRenderer>();
            auroraRenderer.material = auroraMaterial;
            auroraRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            auroraRenderer.enableGPUInstancing = true;
        }

        // ---- 脉冲波纹层（节拍驱动环形波纹）----
        void CreatePulseRingLayer()
        {
            GameObject go = new GameObject("LayerH_PulseRings");
            go.transform.SetParent(transform);

            pulseRingPS = go.AddComponent<ParticleSystem>();
            var main = pulseRingPS.main;
            main.maxParticles = pulseRingMaxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0f);
            main.startSize = new ParticleSystem.MinMaxCurve(1f, 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.5f, 0.7f, 1.0f, pulseRingAlpha),
                new Color(0.7f, 0.4f, 1.0f, pulseRingAlpha * 0.8f)
            );
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            // 从中心点发射
            var shape = pulseRingPS.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 1f;
            shape.radiusThickness = 0f;
            shape.arc = 360f;
            shape.rotation = new Vector3(90f, 0f, 0f);

            // 不用 rateOverTime，由代码 burst 驱动
            var emission = pulseRingPS.emission;
            emission.rateOverTime = 0;

            // 快速扩散（全部 RandomBetweenTwoConstants）
            var velocity = pulseRingPS.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
            velocity.speedModifier = new ParticleSystem.MinMaxCurve(1f, 1f);
            velocity.space = ParticleSystemSimulationSpace.World;

            // 从小圈快速扩展到大圈
            var sizeOL = pulseRingPS.sizeOverLifetime;
            sizeOL.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(new Keyframe(0f, 0.5f, 4f, 4f));
            sizeCurve.AddKey(new Keyframe(0.3f, 2f, 1f, 1f));
            sizeCurve.AddKey(new Keyframe(1f, 4f, 0.5f, 0f));
            sizeOL.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            // alpha 快速衰减
            var colorOL = pulseRingPS.colorOverLifetime;
            colorOL.enabled = true;
            Gradient pulseGrad = new Gradient();
            pulseGrad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(pulseRingAlpha, 0f),
                    new GradientAlphaKey(pulseRingAlpha * 0.5f, 0.3f),
                    new GradientAlphaKey(pulseRingAlpha * 0.15f, 0.7f),
                    new GradientAlphaKey(0f, 1f),
                }
            );
            colorOL.color = pulseGrad;

            var pulseRenderer = pulseRingPS.GetComponent<ParticleSystemRenderer>();
            pulseRenderer.material = pulseMaterial;
            pulseRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            pulseRenderer.enableGPUInstancing = true;
        }

        // ---- 上升气泡层（从下方缓缓上升的半透明光球）----
        void CreateBubbleLayer()
        {
            GameObject go = new GameObject("LayerI_RisingBubbles");
            go.transform.SetParent(transform);

            bubblePS = go.AddComponent<ParticleSystem>();
            var main = bubblePS.main;
            main.maxParticles = bubbleMaxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(bubbleMinSize, bubbleMaxSize);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.4f, 0.6f, 1.0f, bubbleAlpha),
                new Color(0.6f, 0.3f, 1.0f, bubbleAlpha * 0.7f)
            );
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            // 从下方发射
            var shape = bubblePS.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(50f, 1f, 50f);
            shape.position = new Vector3(0f, -15f, 0f);

            var emission = bubblePS.emission;
            emission.rateOverTime = bubbleEmissionRate;

            // 缓慢上升 + 微弱漂移（全部 RandomBetweenTwoConstants）
            var velocity = bubblePS.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = new ParticleSystem.MinMaxCurve(
                bubbleRiseSpeed * 0.7f,
                bubbleRiseSpeed * 1.3f
            );
            velocity.x = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
            velocity.space = ParticleSystemSimulationSpace.World;

            // 轻微摇摆
            var noise = bubblePS.noise;
            noise.enabled = true;
            noise.strength = 0.1f;
            noise.frequency = 0.08f;
            noise.scrollSpeed = 0.04f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            // 先膨胀再缩小
            var sizeOL = bubblePS.sizeOverLifetime;
            sizeOL.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(new Keyframe(0f, 0.3f, 0f, 2f));
            sizeCurve.AddKey(new Keyframe(0.2f, 1f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(0.6f, 0.85f, 0f, 0f));
            sizeCurve.AddKey(new Keyframe(1f, 0.2f, -1f, 0f));
            sizeOL.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            // 淡入淡出
            var colorOL = bubblePS.colorOverLifetime;
            colorOL.enabled = true;
            Gradient bubbleGrad = new Gradient();
            bubbleGrad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(bubbleAlpha, 0.15f),
                    new GradientAlphaKey(bubbleAlpha * 0.8f, 0.8f),
                    new GradientAlphaKey(0f, 1f),
                }
            );
            colorOL.color = bubbleGrad;

            var bubbleRenderer = bubblePS.GetComponent<ParticleSystemRenderer>();
            bubbleRenderer.material = bubbleMaterial;
            bubbleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            bubbleRenderer.enableGPUInstancing = true;
        }

        // ---- 两侧频谱粒子层（地板左右两侧引导线，Y-Z平面）----
        void CreateSpectrumBarsLayer()
        {
            // 创建频谱材质
            Shader additiveShader =
                Shader.Find("Mobile/Particles/Additive")
                ?? Shader.Find("Legacy Shaders/Particles/Additive")
                ?? Shader.Find("Particles/Standard Unlit");

            if (additiveShader != null)
            {
                spectrumBarMaterial = new Material(additiveShader)
                {
                    enableInstancing = true,
                    renderQueue = 2005,
                };
                spectrumBarMaterial.SetTexture("_MainTex", spectrumTexture); // 使用高清频谱贴图
            }

            GameObject leftGO = new GameObject("LayerK_SpectrumBars_Left");
            SpectrumRail.Place(leftGO.transform, transform, -1);

            spectrumLeftPS = leftGO.AddComponent<ParticleSystem>();
            SetupSpectrumParticleSystem(spectrumLeftPS);

            GameObject rightGO = new GameObject("LayerK_SpectrumBars_Right");
            SpectrumRail.Place(rightGO.transform, transform, 1);

            spectrumRightPS = rightGO.AddComponent<ParticleSystem>();
            SetupSpectrumParticleSystem(spectrumRightPS);
        }

        private void SetupSpectrumParticleSystem(ParticleSystem ps)
        {
            var main = ps.main;
            main.maxParticles = spectrumBarCount;
            main.startLifetime = 100f; // 长生命周期
            main.startSpeed = 0f;
            // 固定粒子大小，不做3D拉伸
            main.startSize3D = false;
            main.startSize = spectrumBarWidth;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.playOnAwake = true;
            main.loop = true;
            main.startColor = new Color(1f, 1f, 1f, spectrumBarAlpha);

            // 使用Box形状，粒子沿Z轴分布
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            // 沿Z轴延伸（X=0, Y=高度变化, Z=延伸范围）
            shape.scale = new Vector3(0.01f, 0.01f, 0.01f);
            shape.position = Vector3.zero;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = spectrumBarCount;

            var noise = ps.noise;
            noise.enabled = false;

            var colorOL = ps.colorOverLifetime;
            colorOL.enabled = false;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (spectrumBarMaterial != null)
                renderer.material = spectrumBarMaterial;
            else
                renderer.material = particleMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.enableGPUInstancing = true;
        }

        // ---- 两侧频谱粒子更新 ----
        internal void BindStageRail() => stageRailRequested = true;

        internal void BindStageGlass() => stageGlassRequested = true;

        internal Material StardustMaterial => particleMaterial;

        // 只在本帧确实绘制大厅时接管环境。切换风格、关闭组件或资源缺失时自动交还。
        internal void BindAtrium()
        {
            atriumRequested = true;
            BindStageRail();
        }

        internal Vector3 ListenerPosition =>
            _cachedCam != null ? _cachedCam.transform.position : new Vector3(0, 2.46f, 0);

        // 大厅与打歌舞台共用地平面。关闭旧效果时仍保留地面性能面板和射线。
        private void LateUpdate()
        {
            if (fpsPositionPending)
                PositionFpsDisplay();
            if (atriumActive != atriumRequested)
            {
                atriumActive = atriumRequested;
                foreach (var layer in ambientLayers)
                    if (layer != null)
                        layer.gameObject.SetActive(!atriumActive);
            }
            bool covered = atriumActive || stageGlassRequested;
            if (mirrorCovered != covered && mirrorFloorObj != null)
            {
                // 性能面板仍挂在原物体上，只交还或接管地面绘制。
                mirrorCovered = covered;
                mirrorFloorObj.GetComponent<MeshRenderer>().forceRenderingOff = covered;
            }
            stageGlassRequested = false;
            atriumRequested = false;
            if (stageRailActive != stageRailRequested)
            {
                stageRailActive = stageRailRequested;
                if (spectrumLeftPS != null)
                    spectrumLeftPS.GetComponent<ParticleSystemRenderer>().forceRenderingOff =
                        stageRailActive;
                if (spectrumRightPS != null)
                    spectrumRightPS.GetComponent<ParticleSystemRenderer>().forceRenderingOff =
                        stageRailActive;
            }
            if (!stageRailActive)
                UpdateSpectrumBars();
            stageRailRequested = false;
#if UNITY_ANDROID || UNITY_EDITOR
            if (nebulaSkyRequested || nebulaSkyActive)
                UpdateNebulaSkyCover(StageProfile.Current.Standalone);
#endif
        }

#if UNITY_ANDROID || UNITY_EDITOR
        // 舞台每帧报到。天球消失、换场或相机不再被完整覆盖时，星云立即恢复绘制。
        internal void BindNebulaSky(ClubGridStage owner)
        {
            nebulaSkyOwner = owner;
            nebulaSkyRequested = owner != null;
        }

        // 相机只要有一次不满足条件，就恢复原绘制，等下次舞台报到后再决定。
        private void BeforeSkyRender(
            UnityEngine.Rendering.ScriptableRenderContext context,
            Camera camera
        )
        {
            if (nebulaSkyActive && (camera != _cachedCam || !CanSkipNebulaForSky()))
                RestoreNebulaSkyCover();
        }

        private void UpdateNebulaSkyCover(bool standalone)
        {
            if (!standalone || !nebulaSkyRequested || !CanSkipNebulaForSky())
            {
                RestoreNebulaSkyCover();
                return;
            }

            nebulaSkyRequested = false;
            if (nebulaSkyActive)
                return;

            // 只跳过这层的绘制。保持粒子继续模拟，避免天空消失后星云突然跳动。
            var main = nebulaPS.main;
            nebulaCullingModeBeforeSky = main.cullingMode;
            nebulaForceOffBeforeSky = nebulaRenderer.forceRenderingOff;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            nebulaRenderer.forceRenderingOff = true;
            nebulaSkyActive = true;
        }

        private bool CanSkipNebulaForSky()
        {
            MeshRenderer sky = nebulaSkyOwner != null ? nebulaSkyOwner.OpaqueSky : null;
            ParticleSystemRenderer neb = nebulaRenderer;
            Camera cam = _cachedCam;
            if (
                sky == null
                || !sky.enabled
                || !sky.gameObject.activeInHierarchy
                || sky.forceRenderingOff
                || neb == null
                || !neb.enabled
                || !neb.gameObject.activeInHierarchy
                || nebulaPS == null
                || atriumActive
                || currentPhase != GamePhase.Playing
                || cam == null
                || !cam.isActiveAndEnabled
                || !cam.CompareTag("MainCamera")
                || cam.orthographic
                || cam.targetTexture != null
                || Camera.allCamerasCount != 1
            )
                return false;

            Material skyMat = sky.sharedMaterial;
            if (
                skyMat == null
                || nebulaMaterial == null
                || !ReferenceEquals(neb.sharedMaterial, nebulaMaterial)
                || skyMat.renderQueue < 2000
                || skyMat.renderQueue >= 2500
                || skyMat.renderQueue <= nebulaMaterial.renderQueue
                || !skyMat.HasProperty("_Surface")
                || skyMat.GetFloat("_Surface") != 0f
                || skyMat.GetFloat("_Cull") == (float)UnityEngine.Rendering.CullMode.Front
                || skyMat.GetFloat("_ZWrite") != 1f
                || skyMat.GetFloat("_AlphaClip") != 0f
                || skyMat.GetFloat("_SrcBlend") != (float)UnityEngine.Rendering.BlendMode.One
                || skyMat.GetFloat("_DstBlend") != (float)UnityEngine.Rendering.BlendMode.Zero
                || (cam.cullingMask & (1 << sky.gameObject.layer)) == 0
            )
                return false;

            Transform st = sky.transform;
            Vector3 scale = st.lossyScale;
            float minScale = Mathf.Min(scale.x, Mathf.Min(scale.y, scale.z));
            float maxScale = Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
            if (!(minScale > 0f))
                return false;

            Vector3 camPos = cam.transform.position;
            float camDist = Vector3.Distance(camPos, st.position);
            // 自建天球半径为 188 米，给三角面、双眼间距和头部移动留出余量。
            float inside = 170f * minScale - camDist;
            float outside = camDist + 188f * maxScale + 5f;
            bool stereo = cam.stereoEnabled;
            if (
                !(
                    inside > 2f
                    && cam.nearClipPlane > 0
                    && cam.nearClipPlane * 4f < inside
                    && cam.farClipPlane > outside
                )
            )
                return false;

            // 自定义投影、相机剔除矩阵和逐层剔除都能截断天空。避免读取会分配数组的 layerCullDistances。
            if (
                !cam.TryGetCullingParameters(stereo, out var cull)
                || cull.cullingPlaneCount != 6
                || !(cull.GetLayerCullingDistance(sky.gameObject.layer) > outside)
                || !(cull.GetCullingPlane(5).GetDistanceToPoint(st.position) > outside - camDist)
            )
                return false;
            if (!stereo)
                return EnclosesSky(cam.projectionMatrix, inside, outside);
            return EnclosesSky(
                    cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left),
                    inside,
                    outside
                )
                && EnclosesSky(
                    cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right),
                    inside,
                    outside
                );
        }

        private static bool EnclosesSky(Matrix4x4 projection, float inside, float outside)
        {
            if (
                projection.m32 != -1f
                || projection.m33 != 0f
                || projection.m20 != 0
                || projection.m21 != 0
            )
                return false;
            var p = projection.decomposeProjection;
            float x = Mathf.Max(Mathf.Abs(p.left), Mathf.Abs(p.right));
            float y = Mathf.Max(Mathf.Abs(p.bottom), Mathf.Abs(p.top));
            return p.zFar > outside
                && p.zNear > 0f
                && x * x + y * y + p.zNear * p.zNear < inside * inside;
        }

        private void RestoreNebulaSkyCover()
        {
            nebulaSkyRequested = false;
            nebulaSkyOwner = null;
            if (!nebulaSkyActive)
                return;
            nebulaSkyActive = false;
            if (nebulaRenderer != null && nebulaRenderer.forceRenderingOff)
                nebulaRenderer.forceRenderingOff = nebulaForceOffBeforeSky;
            if (nebulaPS != null)
            {
                var main = nebulaPS.main;
                if (main.cullingMode == ParticleSystemCullingMode.AlwaysSimulate)
                    main.cullingMode = nebulaCullingModeBeforeSky;
            }
        }
#endif

        private void UpdateSpectrumBars()
        {
            if (spectrumLeftPS == null || spectrumRightPS == null)
                return;

            // 使用ParticleSystem.Particle数组更新位置、大小和颜色
            UpdateSpectrumParticles(spectrumLeftPS);
            UpdateSpectrumParticles(spectrumRightPS);
        }

        private ParticleSystem.Particle[] spectrumParticleBuffer;
        private int spectrumParticleBufferCapacity = 0;

        private void UpdateSpectrumParticles(ParticleSystem ps)
        {
            int count = ps.particleCount;
            if (count == 0)
                return;

            EnsureSpectrumParticleBuffer(count);
            count = ps.GetParticles(spectrumParticleBuffer);

            bool modified = false;
            // Kiai节拍闪烁：复用beatBrightnessPulse
            float flashBoost = 1f;
            if (isKiaiActive && beatBrightnessPulse > 0.1f)
            {
                flashBoost = 1f + beatBrightnessPulse * spectrumKiaiFlashIntensity;
            }

            for (int bar = 0; bar < spectrumBarCount && bar < count; bar++)
            {
                float z = bar * SpectrumRail.Spacing;
                float signal = spectrumBarHeightsSmoothed[bar];
                float height = signal * spectrumBarHeightMax * (isKiaiActive ? .65f : .5f);
                spectrumParticleBuffer[bar].position = new Vector3(0f, height, z);

                // 颜色：每个粒子独立颜色，基于位置渐变
                float huePosition = (float)bar / spectrumBarCount;
                Color color = SpectrumPositionToColor(huePosition, spectrumBarHeightsSmoothed[bar]);
                color.r = Mathf.Min(1f, color.r * 1.3f);
                color.g = Mathf.Min(1f, color.g * 1.3f);
                color.b = Mathf.Min(1f, color.b * 1.3f);
                if (flashBoost > 1f)
                {
                    color.r = Mathf.Min(1f, color.r * flashBoost);
                    color.g = Mathf.Min(1f, color.g * flashBoost);
                    color.b = Mathf.Min(1f, color.b * flashBoost);
                }
                color.a =
                    spectrumBarAlpha * (0.7f + spectrumBarHeightsSmoothed[bar] * 0.3f) * flashBoost;
                spectrumParticleBuffer[bar].startColor = color;

                modified = true;
            }

            if (modified)
            {
                ps.SetParticles(spectrumParticleBuffer, count);
            }
        }

        private void EnsureSpectrumParticleBuffer(int count)
        {
            if (spectrumParticleBuffer == null || spectrumParticleBufferCapacity < count)
            {
                spectrumParticleBufferCapacity = Mathf.Max(count + 32, 256);
                spectrumParticleBuffer = new ParticleSystem.Particle[
                    spectrumParticleBufferCapacity
                ];
            }
        }

        // =========================================================
        // 状态切换
        // =========================================================

        public void SetEnvironmentState(EnvironmentState state)
        {
            Gradient targetGradient = gradientIdle;
            float targetSpeedMultiplier = 1f;

            switch (state)
            {
                case EnvironmentState.Idle:
                    targetGradient = gradientIdle;
                    targetSpeedMultiplier = 1f;
                    break;
                case EnvironmentState.Combo:
                    targetGradient = gradientCombo;
                    targetSpeedMultiplier = 1.15f;
                    break;
                case EnvironmentState.Kiai:
                    targetGradient = gradientKiai;
                    targetSpeedMultiplier = 1.6f;
                    break;
            }

            var mainStardust = stardustPS.main;
            mainStardust.startColor = new ParticleSystem.MinMaxGradient(targetGradient);

            var mainBokeh = bokehPS.main;
            mainBokeh.startColor = new ParticleSystem.MinMaxGradient(targetGradient);
            var velocityBokeh = bokehPS.velocityOverLifetime;
            velocityBokeh.speedModifier = new ParticleSystem.MinMaxCurve(targetSpeedMultiplier);
            currentBokehSpeedModifier = targetSpeedMultiplier;

            var mainCrystals = crystalsPS.main;
            mainCrystals.startColor = new ParticleSystem.MinMaxGradient(targetGradient);

            // 流星层也变色
            if (fallingStarPS != null)
            {
                var mainFall = fallingStarPS.main;
                Color fallStart = targetGradient.Evaluate(0f);
                Color fallEnd = targetGradient.Evaluate(1f);
                fallStart.a = 0.5f;
                fallEnd.a = 0.35f;
                mainFall.startColor = new ParticleSystem.MinMaxGradient(fallStart, fallEnd);
            }

            // 星云层变色
            if (nebulaPS != null)
            {
                var mainNebula = nebulaPS.main;
                Color nebulaStart = targetGradient.Evaluate(0f);
                Color nebulaEnd = targetGradient.Evaluate(1f);
                nebulaStart.a = nebulaAlpha;
                nebulaEnd.a = nebulaAlpha;
                mainNebula.startColor = new ParticleSystem.MinMaxGradient(nebulaStart, nebulaEnd);
            }

            // 环状光带变色
            if (ringPS != null)
            {
                var mainRing = ringPS.main;
                Color ringStart = targetGradient.Evaluate(0.3f);
                Color ringEnd = targetGradient.Evaluate(0.7f);
                ringStart.a = ringParticleAlpha;
                ringEnd.a = ringParticleAlpha * 0.8f;
                mainRing.startColor = new ParticleSystem.MinMaxGradient(ringStart, ringEnd);
            }

            // 极光丝带变色
            if (auroraPS != null)
            {
                var mainAurora = auroraPS.main;
                Color auroraStart = targetGradient.Evaluate(0.2f);
                Color auroraEnd = targetGradient.Evaluate(0.8f);
                auroraStart.a = auroraAlpha;
                auroraEnd.a = auroraAlpha * 1.1f;
                mainAurora.startColor = new ParticleSystem.MinMaxGradient(auroraStart, auroraEnd);
            }

            // 脉冲波纹变色
            if (pulseRingPS != null)
            {
                var mainPulse = pulseRingPS.main;
                Color pulseStart = targetGradient.Evaluate(0.4f);
                Color pulseEnd = targetGradient.Evaluate(0.6f);
                pulseStart.a = pulseRingAlpha;
                pulseEnd.a = pulseRingAlpha * 0.8f;
                mainPulse.startColor = new ParticleSystem.MinMaxGradient(pulseStart, pulseEnd);
            }

            // 上升气泡变色
            if (bubblePS != null)
            {
                var mainBubble = bubblePS.main;
                Color bubbleStart = targetGradient.Evaluate(0.1f);
                Color bubbleEnd = targetGradient.Evaluate(0.9f);
                bubbleStart.a = bubbleAlpha;
                bubbleEnd.a = bubbleAlpha * 0.7f;
                mainBubble.startColor = new ParticleSystem.MinMaxGradient(bubbleStart, bubbleEnd);
            }
        }

        public void TriggerKickEvent()
        {
            if (crystalsPS == null)
                return;

            int count = crystalsPS.particleCount;
            if (count == 0)
                return;

            EnsureCrystalBuffer(count);
            count = crystalsPS.GetParticles(crystalBuffer);

            for (int i = 0; i < count; i++)
            {
                crystalBuffer[i].startSize = crystalsSize * bassSizeKick;
            }
            crystalsPS.SetParticles(crystalBuffer, count);
        }

        private void EnsureCrystalBuffer(int count)
        {
            if (crystalBuffer == null || crystalBufferCapacity < count)
            {
                crystalBufferCapacity = Mathf.Max(count + 8, 32);
                crystalBuffer = new ParticleSystem.Particle[crystalBufferCapacity];
            }
        }

        private int _frameCounter;

        void Update()
        {
            if (atriumActive && currentPhase != GamePhase.Playing)
            {
                UpdateBackgroundColor();
                return;
            }
            // 暂停时保留舞台所用的同一帧频谱和 Kiai，避免音乐停下后灯槽与点列分离。
            if (
                currentPhase == GamePhase.Playing
                && rhythmGameManager != null
                && rhythmGameManager.IsPaused
            )
            {
                if (++_frameCounter % 3 == 0)
                    ReduceNearbyParticles();
                return;
            }
            UpdateKiaiState();
            if (
                currentPhase == GamePhase.Playing
                && rhythmGameManager != null
                && performanceHue >= 0f
            )
            {
                float seconds = Mathf.Max(0f, (float)(rhythmGameManager.currentMusicTimeMs * .001));
                var lights = StageLightingSystem.Instance;
                Tones = new StageTones(
                    performanceHue,
                    seconds,
                    lights != null ? lights.Response.PhrasePhase : 0f
                );
                if (lights != null && StageProfile.Current.Active)
                {
                    var previous = lights.Response;
                    Tones = Tones.Arrange(
                        previous.Score,
                        previous.Arrangement,
                        previous.Music.Reach
                    );
                }
            }
            UpdateBeatTiming();
            UpdateBeatPulseDecay();
            UpdateSpectrumFromAudioLink(); // 频谱数据更新
            UpdateAudioResponse(); // 已包含晶体频谱响应
            UpdateBackgroundColor();

            // 降低近距离粒子密度：每3帧执行一次（~26k粒子遍历开销大）
            if (++_frameCounter % 3 == 0)
            {
                ReduceNearbyParticles();
            }
        }

        // =========================================================
        // 近距离粒子优化（0.5m内降低密度50%）
        // =========================================================

        private ParticleSystem.Particle[] nearbyParticleBuffer;
        private int nearbyParticleBufferCapacity = 0;

        // 近头粒子原始尺寸/颜色记录（防止复利缩小：按原始值计算，离开范围恢复）
        private struct NearbyParticleOriginal
        {
            public float Size;
            public Color Color;
        }

        private readonly Dictionary<
            ParticleSystem,
            Dictionary<uint, NearbyParticleOriginal>
        > _nearbyOriginals =
            new Dictionary<ParticleSystem, Dictionary<uint, NearbyParticleOriginal>>();
        private readonly HashSet<uint> _nearbyActiveSeeds = new HashSet<uint>();
        private readonly List<uint> _nearbyStaleSeeds = new List<uint>();

        /// <summary>
        /// 降低0.5m内粒子的大小和透明度，确保不影响读谱
        /// </summary>
        private void ReduceNearbyParticles()
        {
            if (_cachedCam == null)
                _cachedCam = Camera.main;
            if (_cachedCam == null)
                return;

            Vector3 playerPos = _cachedCam.transform.position;
            float nearbyRadius = 0.5f;
            float reduceFactor = 0.5f; // 降低50%

            // 处理星尘粒子
            ReduceParticlesInRange(stardustPS, playerPos, nearbyRadius, reduceFactor);

            // 处理光斑粒子
            ReduceParticlesInRange(bokehPS, playerPos, nearbyRadius, reduceFactor);

            // 处理流星粒子
            ReduceParticlesInRange(fallingStarPS, playerPos, nearbyRadius, reduceFactor);

            // 处理晶体粒子
            ReduceParticlesInRange(crystalsPS, playerPos, nearbyRadius, reduceFactor);
        }

        private void ReduceParticlesInRange(
            ParticleSystem ps,
            Vector3 center,
            float radius,
            float reduceFactor
        )
        {
            if (ps == null)
                return;

            int count = ps.particleCount;
            _nearbyOriginals.TryGetValue(ps, out var originals);
            if (count == 0)
            {
                originals?.Clear();
                return;
            }

            if (originals == null)
            {
                originals = new Dictionary<uint, NearbyParticleOriginal>();
                _nearbyOriginals[ps] = originals;
            }

            EnsureNearbyParticleBuffer(count);
            count = ps.GetParticles(nearbyParticleBuffer);

            bool modified = false;
            float radiusSqr = radius * radius;
            // 每个系统只查一次模拟空间。世界空间的星尘不需要逐粒跨到引擎侧读取属性。
            bool world = ps.main.simulationSpace == ParticleSystemSimulationSpace.World;
            var local = world ? null : ps.transform;
            _nearbyActiveSeeds.Clear();

            for (int i = 0; i < count; i++)
            {
                ref var particle = ref nearbyParticleBuffer[i];
                Vector3 particlePos = world
                    ? particle.position
                    : local.TransformPoint(particle.position);

                float distSqr = (particlePos - center).sqrMagnitude;

                if (distSqr < radiusSqr)
                {
                    // 只登记正在衰减的粒子。远处粒子无需进入集合。
                    uint seed = particle.randomSeed;
                    _nearbyActiveSeeds.Add(seed);
                    // 在近距离范围内，按"原始值 × factor"计算（而非连乘），防止复利缩小到消失
                    float dist = Mathf.Sqrt(distSqr);
                    float t = dist / radius; // 0到1，0表示在中心
                    float factor = Mathf.Lerp(reduceFactor, 1f, t); // 越近越小

                    if (!originals.TryGetValue(seed, out var orig))
                    {
                        orig = new NearbyParticleOriginal
                        {
                            Size = particle.startSize,
                            Color = particle.startColor,
                        };
                        originals[seed] = orig;
                    }

                    particle.startSize = orig.Size * factor;
                    Color color = orig.Color;
                    color.a = orig.Color.a * factor;
                    particle.startColor = color;
                    modified = true;
                }
                else if (
                    originals.Count != 0
                    && originals.TryGetValue(particle.randomSeed, out var orig)
                )
                {
                    // 离开范围：恢复原始大小与颜色
                    particle.startSize = orig.Size;
                    particle.startColor = orig.Color;
                    originals.Remove(particle.randomSeed);
                    modified = true;
                }
            }

            // 清理已死亡粒子的残留记录（当前存活集合中不存在的 seed）
            if (originals.Count > 0)
            {
                _nearbyStaleSeeds.Clear();
                foreach (uint k in originals.Keys)
                    if (!_nearbyActiveSeeds.Contains(k))
                        _nearbyStaleSeeds.Add(k);
                for (int i = 0; i < _nearbyStaleSeeds.Count; i++)
                    originals.Remove(_nearbyStaleSeeds[i]);
            }

            if (modified)
            {
                ps.SetParticles(nearbyParticleBuffer, count);
            }
        }

        private void EnsureNearbyParticleBuffer(int count)
        {
            if (nearbyParticleBuffer == null || nearbyParticleBufferCapacity < count)
            {
                nearbyParticleBufferCapacity = Mathf.Max(count + 32, 256);
                nearbyParticleBuffer = new ParticleSystem.Particle[nearbyParticleBufferCapacity];
            }
        }

        // =========================================================
        // AudioLink 频谱数据获取
        // =========================================================

        /// <summary>
        /// 对频谱数据应用增益和非线性放大，使视觉效果更明显
        /// </summary>
        private float ApplySpectrumGain(float rawValue)
        {
            // 低于阈值时返回0，避免噪音显示
            if (rawValue < spectrumMinThreshold)
                return 0f;

            // 应用增益
            float amplified = rawValue * spectrumGain;

            // 非线性放大（幂函数）- spectrumPower < 1 会增强低值部分
            amplified = Mathf.Pow(Mathf.Clamp01(amplified), 1f / spectrumPower);

            return Mathf.Clamp01(amplified);
        }

        /// <summary>
        /// 对频谱数据应用增益，并根据位置增强低频
        /// </summary>
        private float ApplySpectrumGainWithBassBoost(float rawValue, float position)
        {
            float baseValue = ApplySpectrumGain(rawValue);

            // 低频区域额外增强
            if (position < spectrumBassRatio)
            {
                float bassFactor = 1f + spectrumBassBoost * (1f - position / spectrumBassRatio);
                baseValue *= bassFactor;
            }

            return Mathf.Clamp01(baseValue);
        }

        /// <summary>
        /// 重置所有频谱数据和全局 Shader 变量（阶段切换时调用）
        /// </summary>
        private void ResetSpectrumState()
        {
            ClearSpectrumSamples();
            Shader.SetGlobalFloat("_Global_Audio_Bass", 0f);
            Shader.SetGlobalFloat("_Global_Audio_Mid", 0f);
            Shader.SetGlobalFloat("_Global_Audio_Treble", 0f);

            SetEnvironmentState(EnvironmentState.Idle);
        }

        private void ClearSpectrumSamples()
        {
            isKiaiActive = false;
            KiaiElapsed = 0f;
            if (spectrumBandValues != null)
                System.Array.Clear(spectrumBandValues, 0, spectrumBandValues.Length);
            if (spectrumBandSmoothed != null)
                System.Array.Clear(spectrumBandSmoothed, 0, spectrumBandSmoothed.Length);
            if (spectrumBarHeights != null)
                System.Array.Clear(spectrumBarHeights, 0, spectrumBarHeights.Length);
            if (spectrumBarHeightsSmoothed != null)
                System.Array.Clear(
                    spectrumBarHeightsSmoothed,
                    0,
                    spectrumBarHeightsSmoothed.Length
                );
        }

        /// <summary>
        /// 从AudioLink获取完整频谱数据，压缩为8频段
        /// 如果AudioLink不可用，则从AudioVisualizationManager获取三频段并扩展
        /// </summary>
        private void UpdateSpectrumFromAudioLink()
        {
            // 非游戏阶段：跳过频谱更新。全局音频变量统一由 AudioVisualizationManager 维护，
            // 这里不再每帧清零——两个 DontDestroyOnLoad 单例抢写同一组全局变量，胜负取决于未定义
            // 的脚本执行顺序（结算页音乐会触发数据闪烁）。仅当 AVM 不存在时兜底清零。
            if (currentPhase != GamePhase.Playing)
            {
                if (AudioVisualizationManager.Instance == null)
                {
                    Shader.SetGlobalFloat("_Global_Audio_Bass", 0f);
                    Shader.SetGlobalFloat("_Global_Audio_Mid", 0f);
                    Shader.SetGlobalFloat("_Global_Audio_Treble", 0f);
                }
                return;
            }

            float dt = Time.deltaTime;
            // 即时响应模式：使用更高的平滑因子（接近1），几乎无延迟
            float smoothFactor = instantResponseMode
                ? instantSmoothFactor
                : (1f - Mathf.Exp(-spectrumSmoothSpeed * dt));

            if (
                audioLinkAvailable && (audioLinkCachedInstance == null || _audioLinkGetData == null)
            )
                audioLinkAvailable = false;
            if (audioLinkAvailable)
            {
                // 使用缓存的反射信息
                try
                {
                    // 先检查数据是否可用（AudioDataIsAvailable）
                    if (audioLinkIsAvailableMethod != null)
                    {
                        bool dataAvailable = (bool)
                            audioLinkIsAvailableMethod.Invoke(audioLinkCachedInstance, null);
                        if (!dataAvailable)
                        {
                            // 数据不可用：给 1 秒宽限（readback 启动延迟），超时降级到 AVM 三频段，
                            // 防止频谱永久冻结（原来无超时，dataAvailable 永假时频谱卡死）
                            _audioLinkNoDataTimer += dt;
                            if (_audioLinkNoDataTimer > 1f)
                            {
                                audioLinkAvailable = false;
                                audioLinkCachedInstance = null;
                                Debug.LogWarning(
                                    "[EtherealEnvironment] AudioLink 数据持续不可用，降级到 AVM 三频段"
                                );
                            }
                            return;
                        }
                        _audioLinkNoDataTimer = 0f;
                    }

                    if (_audioLinkGetData != null)
                    {
                        // ALPASS_DFT 位置 = uint2(0,4)，128x2 频谱数据
                        // 一次性取全部 128 bin 到缓存（普通委托调用，零装箱），8频段与128柱共用同一份数据
                        for (int bin = 0; bin < 128; bin++)
                            _audioLinkBins[bin] = _audioLinkGetData(new Vector2(bin, 4)).x;

                        // 压缩为8频段：每频段取16个bin的平均值
                        for (int band = 0; band < spectrumBands; band++)
                        {
                            int startBin = band * 16;
                            float sum = 0f;
                            int validCount = 0;

                            for (int bin = startBin; bin < startBin + 16 && bin < 128; bin++)
                            {
                                // DFT数据在 y=4 和 y=5 两行（来自上方统一缓存，数值与原反射逐点取数完全一致）
                                sum += _audioLinkBins[bin];
                                validCount++;
                            }

                            spectrumBandValues[band] = validCount > 0 ? sum / validCount : 0f;
                            // 应用增益和非线性放大
                            spectrumBandValues[band] = ApplySpectrumGain(spectrumBandValues[band]);
                            spectrumBandSmoothed[band] = Mathf.Lerp(
                                spectrumBandSmoothed[band],
                                spectrumBandValues[band],
                                smoothFactor
                            );
                        }

                        // 同时更新频谱高度（连续曲线映射，无区域断层）
                        for (int bar = 0; bar < spectrumBarCount; bar++)
                        {
                            float linearPosition = (float)bar / spectrumBarCount;

                            // 使用连续曲线函数映射粒子位置到bin位置
                            // 曲线设计：低频区域占5%粒子但映射到16bins，高频区域占50%粒子映射到约37bins
                            // 这样整体是连续曲线，没有边界跳跃
                            float binFloat;

                            // 分段连续曲线，每个段内部是平滑的，段与段之间值连续
                            // 关键：确保边界值相等（如 position=0.05 时，bin=15.0 和 bin=16.0 要连续）
                            if (linearPosition < 0.05f)
                            {
                                // 低频段：0-5%粒子 → bin 0-15，使用平滑曲线
                                float t = linearPosition / 0.05f;
                                // 使用二次曲线让过渡更自然
                                binFloat = 16f * Mathf.Pow(t, 0.8f); // t=1时bin=16，与下一段起始对齐
                            }
                            else if (linearPosition < 0.175f)
                            {
                                // 中低频段：5%-17.5%粒子 → bin 16-35
                                float t = (linearPosition - 0.05f) / 0.125f;
                                // 使用三次曲线平滑过渡
                                float curveT = t * t * (3f - 2f * t); // 平滑插值（smoothstep）
                                binFloat = 16f + 20f * curveT; // 结束时bin=36
                            }
                            else if (linearPosition < 0.425f)
                            {
                                // 中频段：17.5%-42.5%粒子 → bin 36-60
                                float t = (linearPosition - 0.175f) / 0.25f;
                                float curveT = t * t * (3f - 2f * t);
                                binFloat = 36f + 25f * curveT; // 结束时bin=61
                            }
                            else if (linearPosition < 0.75f)
                            {
                                // 中高频段：42.5%-75%粒子 → bin 61-90
                                float t = (linearPosition - 0.425f) / 0.325f;
                                float curveT = t * t * (3f - 2f * t);
                                binFloat = 61f + 30f * curveT; // 结束时bin=91
                            }
                            else
                            {
                                // 高频段：75%-100%粒子 → bin 91-127
                                float t = (linearPosition - 0.75f) / 0.25f;
                                float curveT = t * t * (3f - 2f * t);
                                binFloat = 91f + 37f * curveT; // 结束时bin=128（取127）
                            }

                            binFloat = Mathf.Clamp(binFloat, 0f, 127f);

                            // bassPosition 用于低频增强，线性变化
                            float bassPosition = linearPosition; // 0-1线性，后面会用于判断是否在低频区

                            // 多点采样插值：采样3个相邻bin做平滑曲线插值
                            int binCenter = Mathf.Clamp((int)binFloat, 0, 127);
                            int binLeft = Mathf.Max(binCenter - 1, 0);
                            int binRight = Mathf.Min(binCenter + 1, 127);
                            float interpT = binFloat - binCenter;

                            // 获取三个bin的数据（统一缓存）
                            float valueLeft = _audioLinkBins[binLeft];
                            float valueCenter = _audioLinkBins[binCenter];
                            float valueRight = _audioLinkBins[binRight];

                            // 使用二次插值（Catmull-Rom简化版）获得更平滑曲线
                            float rawValue;
                            if (interpT <= 0.5f)
                            {
                                // 左半部分：从center向left插值，但考虑right的影响
                                float t = interpT + 0.5f; // 0-1
                                rawValue = Mathf.Lerp(valueCenter, valueLeft, t);
                                // 加入平滑曲线修正
                                float interpSmooth = 0.5f * (1f - Mathf.Cos(t * Mathf.PI));
                                rawValue = Mathf.Lerp(
                                    Mathf.Lerp(valueCenter, valueLeft, t),
                                    rawValue,
                                    interpSmooth
                                );
                            }
                            else
                            {
                                // 右半部分：从center向right插值
                                float t = interpT - 0.5f; // 0-0.5
                                rawValue = Mathf.Lerp(valueCenter, valueRight, t * 2f);
                                float interpSmooth = 0.5f * (1f - Mathf.Cos(t * 2f * Mathf.PI));
                                rawValue = Mathf.Lerp(
                                    Mathf.Lerp(valueCenter, valueRight, t * 2f),
                                    rawValue,
                                    interpSmooth
                                );
                            }

                            spectrumBarHeights[bar] = ApplySpectrumGainWithBassBoost(
                                rawValue,
                                bassPosition
                            );
                            spectrumBarHeightsSmoothed[bar] = Mathf.Lerp(
                                spectrumBarHeightsSmoothed[bar],
                                spectrumBarHeights[bar],
                                smoothFactor
                            );
                        }
                    }
                }
                catch (System.Exception e)
                {
                    // 反射失败，回退到三频段
                    audioLinkAvailable = false;
                    audioLinkCachedInstance = null;
                    Debug.LogWarning($"[EtherealEnvironment] AudioLink反射失败: {e.Message}");
                }
            }

            // 如果AudioLink不可用，使用AudioVisualizationManager的三频段
            if (!audioLinkAvailable)
            {
                var audioManager = AudioVisualizationManager.Instance;
                if (audioManager == null)
                {
                    System.Array.Clear(spectrumBandSmoothed, 0, spectrumBandSmoothed.Length);
                    System.Array.Clear(
                        spectrumBarHeightsSmoothed,
                        0,
                        spectrumBarHeightsSmoothed.Length
                    );
                }
                else
                {
                    // 获取三频段数据，应用增益处理并增强低频
                    float bass = ApplySpectrumGain(audioManager.Bass);
                    float mid = ApplySpectrumGain(audioManager.Mid);
                    float treble = ApplySpectrumGain(audioManager.Treble);
                    // 降级时同步更新舞台和晶体读取的频段，避免沿用 AudioLink 的最后一帧。
                    for (int i = 0; i < spectrumBandSmoothed.Length; i++)
                    {
                        float target =
                            i < 2 ? bass
                            : i < 5 ? mid
                            : treble;
                        spectrumBandSmoothed[i] = Mathf.Lerp(
                            spectrumBandSmoothed[i],
                            target,
                            smoothFactor
                        );
                    }
                    bass *= 1f + spectrumBassBoost;

                    // 5区域分配：低频5%，中低频12.5%，中频25%，中高频32.5%，高频25%
                    for (int bar = 0; bar < spectrumBarCount; bar++)
                    {
                        float position = (float)bar / spectrumBarCount;
                        float baseHeight;

                        if (position < 0.05f)
                        {
                            // 低频 5%：纯Bass
                            baseHeight = bass;
                        }
                        else if (position < 0.175f)
                        {
                            // 中低频 12.5%：Bass → Mid 过渡
                            float t = (position - 0.05f) / 0.125f;
                            baseHeight = Mathf.Lerp(bass * 0.95f, bass * 0.7f + mid * 0.3f, t);
                        }
                        else if (position < 0.425f)
                        {
                            // 中频 25%：Mid主导
                            float t = (position - 0.175f) / 0.25f;
                            float midStart = bass * 0.7f + mid * 0.3f;
                            float midEnd = mid * 0.9f + treble * 0.1f;
                            baseHeight = Mathf.Lerp(midStart, midEnd, t);
                        }
                        else if (position < 0.75f)
                        {
                            // 中高频 32.5%：Mid → Treble 过渡
                            float t = (position - 0.425f) / 0.325f;
                            float midHighStart = mid * 0.9f + treble * 0.1f;
                            float midHighEnd = mid * 0.4f + treble * 0.6f;
                            baseHeight = Mathf.Lerp(midHighStart, midHighEnd, t);
                        }
                        else
                        {
                            // 高频 25%：Treble主导
                            float t = (position - 0.75f) / 0.25f;
                            float highStart = mid * 0.4f + treble * 0.6f;
                            float highEnd = treble;
                            baseHeight = Mathf.Lerp(highStart, highEnd, t);
                        }

                        spectrumBarHeightsSmoothed[bar] = Mathf.Clamp01(baseHeight);
                    }
                }
            }
        }

        // =========================================================
        // AudioLink HSV to RGB 颜色映射 (简化版)
        // =========================================================

        /// <summary>
        /// 将频段索引映射为颜色 (Bass暖色→Treble亮色)
        /// </summary>
        private Color SpectrumBandToColor(int band, float intensity)
        {
            float hue = band / (float)spectrumBands;
            hue = Mathf.Lerp(0.0f, 0.75f, hue);

            float saturation = 0.8f + intensity * 0.2f;
            float value = 0.6f + intensity * 0.4f;

            float c = value * saturation;
            float x = c * (1 - Mathf.Abs((hue * 6) % 2 - 1));
            float m = value - c;

            float r = 0,
                g = 0,
                b = 0;
            int hIndex = Mathf.FloorToInt(hue * 6) % 6;

            switch (hIndex)
            {
                case 0:
                    r = c;
                    g = x;
                    b = 0;
                    break;
                case 1:
                    r = x;
                    g = c;
                    b = 0;
                    break;
                case 2:
                    r = 0;
                    g = c;
                    b = x;
                    break;
                case 3:
                    r = 0;
                    g = x;
                    b = c;
                    break;
                case 4:
                    r = x;
                    g = 0;
                    b = c;
                    break;
                case 5:
                    r = c;
                    g = 0;
                    b = x;
                    break;
            }

            return new Color(r + m, g + m, b + m, spectrumBarAlpha * intensity);
        }

        /// <summary>
        /// 根据粒子位置渐变颜色（低频暖色→高频冷色），带RGB发光和立体感
        /// </summary>
        private Color SpectrumPositionToColor(float position, float intensity)
        {
            // position: 0-1，0为低频(近端)，1为高频(远端)
            // 颜色范围：红橙(0) → 黄绿(0.25) → 青蓝(0.5) → 蓝紫(0.75) → 白(1)
            float hue = Mathf.Lerp(0.0f, 0.85f, position);

            // 发光效果：高强度时颜色更亮、更白（立体感）
            float glowFactor = Mathf.Pow(intensity, 0.5f); // 发光强度
            float saturation = 0.85f - position * 0.15f - glowFactor * 0.3f; // 高强度时降低饱和度（偏白发光）
            saturation = Mathf.Max(0.3f, saturation); // 最低饱和度
            float value = 0.7f + intensity * 0.4f + glowFactor * 0.2f; // 高强度时更亮

            float c = value * saturation;
            float x = c * (1 - Mathf.Abs((hue * 6) % 2 - 1));
            float m = value - c;

            float r = 0,
                g = 0,
                b = 0;
            int hIndex = Mathf.FloorToInt(hue * 6) % 6;

            switch (hIndex)
            {
                case 0:
                    r = c;
                    g = x;
                    b = 0;
                    break;
                case 1:
                    r = x;
                    g = c;
                    b = 0;
                    break;
                case 2:
                    r = 0;
                    g = c;
                    b = x;
                    break;
                case 3:
                    r = 0;
                    g = x;
                    b = c;
                    break;
                case 4:
                    r = x;
                    g = 0;
                    b = c;
                    break;
                case 5:
                    r = c;
                    g = 0;
                    b = x;
                    break;
            }

            // 添加RGB发光层：高强度时整体亮度提升
            float glowAdd = glowFactor * 0.3f;
            r = Mathf.Clamp01(r + m + glowAdd);
            g = Mathf.Clamp01(g + m + glowAdd);
            b = Mathf.Clamp01(b + m + glowAdd);

            return new Color(r, g, b, spectrumBarAlpha);
        }

        // =========================================================
        // BPM 精准节拍驱动
        // =========================================================

        private void UpdateBeatTiming()
        {
            if (rhythmGameManager == null || !rhythmGameManager.isPlaying)
            {
                if (rhythmGameManager == null || !rhythmGameManager.IsPaused)
                    stageBeatBrightnessPulse = 0f;
                return;
            }

            double currentTimeMs = rhythmGameManager.currentMusicTimeMs;
            Beatmap beatmap = rhythmGameManager.GetCurrentBeatmap();

            if (
                beatmap == null
                || beatmap.ControlPoints == null
                || beatmap.ControlPoints.Timing.Count == 0
            )
            {
                stageBeatBrightnessPulse = 0f;
                lastBeatMusicTimeMs = double.NaN;
                return;
            }

            var timingPoints = beatmap.ControlPoints.Timing;
            double anticipatedTime = currentTimeMs + beatAnticipation * 1000.0;
            int tpIndex = FindTimingPointIndex(timingPoints, anticipatedTime);
            var tp = timingPoints[tpIndex];
            if (
                double.IsNaN(currentTimeMs)
                || double.IsInfinity(currentTimeMs)
                || double.IsNaN(tp.Time)
                || double.IsInfinity(tp.Time)
                || tp.MsPerBeat <= 0
                || double.IsNaN(tp.MsPerBeat)
                || double.IsInfinity(tp.MsPerBeat)
            )
            {
                stageBeatBrightnessPulse = 0f;
                return;
            }

            bool timelineReset =
                beatmap != cachedBeatmapRef
                || double.IsNaN(lastBeatMusicTimeMs)
                || currentTimeMs < lastBeatMusicTimeMs;
            bool timingPointChanged = tpIndex != currentTimingPointIndex;
            bool synchronize = timelineReset || timingPointChanged;
            cachedBeatmapRef = beatmap;
            currentTimingPointIndex = tpIndex;
            currentMsPerBeat = tp.MsPerBeat;
            lastBeatMusicTimeMs = currentTimeMs;

            // 第一条红线之前不虚构拍点；负时间的真实红线仍可正常触发。
            if (anticipatedTime < tp.Time)
            {
                nextBeatTimeMs = tp.Time;
                stageBeatBrightnessPulse = 0f;
                if (synchronize)
                    beatBrightnessPulse = 0f;
                return;
            }

            double beatNumber = Math.Floor((anticipatedTime - tp.Time) / currentMsPerBeat);
            double latestBeat = tp.Time + beatNumber * currentMsPerBeat;
            // 正常跨红线仍触发新红线的第一拍，只有显式重定位才跳过历史事件。
            bool trigger = !timelineReset && (timingPointChanged || latestBeat >= nextBeatTimeMs);
            nextBeatTimeMs = latestBeat + currentMsPerBeat;

            // 按音乐年龄定位包络；除以实际播放速度，保持原来按墙钟衰减的手感。
            float rate =
                rhythmGameManager.musicSource != null
                    ? Mathf.Max(0.01f, Mathf.Abs(rhythmGameManager.musicSource.pitch))
                    : 1f;
            double ageSeconds = Math.Max(0d, currentTimeMs - latestBeat) / (1000d * rate);
            stageBeatBrightnessPulse =
                beatBrightnessPeak * Mathf.Exp(-(float)ageSeconds * beatBrightnessDecay);
            if (synchronize || trigger)
                beatBrightnessPulse =
                    stageBeatBrightnessPulse * (isKiaiActive ? kiaiBeatMultiplier : 1f);

            // 掉帧最多触发一次最新拍的视觉事件，不逐帧补发历史拍。
            if (trigger)
            {
                // 晶体踢打
                TriggerKickEvent();

                // 脉冲波纹 burst
                if (pulseRingPS != null)
                {
                    // burst 数量在 Playing 时由 maxParticles 限制
                    int burstCount = isKiaiActive ? pulseBurstCountMenu : pulseBurstCountGame;
                    if (currentPhase == GamePhase.Menu)
                        burstCount = pulseBurstCountMenu;
                    else if (currentPhase == GamePhase.Result)
                        burstCount = pulseBurstCountResult;
                    pulseRingPS.Emit(burstCount);
                }
            }
        }

        private static int FindTimingPointIndex(
            System.Collections.Generic.List<TimingPoint> timingPoints,
            double time
        )
        {
            int lo = 0,
                hi = timingPoints.Count - 1;
            int result = 0;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (timingPoints[mid].Time <= time)
                {
                    result = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }
            return result;
        }

        private void UpdateBeatPulseDecay()
        {
            if (beatBrightnessPulse > 0.01f)
            {
                beatBrightnessPulse *= Mathf.Exp(-beatBrightnessDecay * Time.deltaTime);
            }
            else
            {
                beatBrightnessPulse = 0f;
            }
        }

        private void UpdateKiaiState()
        {
            isKiaiActive = false;
            KiaiElapsed = 0f;

            if (rhythmGameManager == null || !rhythmGameManager.isPlaying)
                return;

            double currentTimeMs = rhythmGameManager.currentMusicTimeMs;
            Beatmap beatmap = rhythmGameManager.GetCurrentBeatmap();
            if (beatmap == null || beatmap.ControlPoints == null)
                return;

            var kiaiPeriods = beatmap.ControlPoints.KiaiPeriods;
            foreach (var kiaiPeriod in kiaiPeriods)
            {
                if (currentTimeMs >= kiaiPeriod.StartTime && currentTimeMs <= kiaiPeriod.EndTime)
                {
                    isKiaiActive = true;
                    KiaiElapsed = (float)((currentTimeMs - kiaiPeriod.StartTime) / 1000d);
                    break;
                }
            }
        }

        /// <summary>
        /// 背景色平滑过渡
        /// </summary>
        private void UpdateBackgroundColor()
        {
            if (_cachedCam == null)
                _cachedCam = Camera.main;
            if (_cachedCam == null)
                return;

            Color current = _cachedCam.backgroundColor;
            var target = currentBackgroundColor;
            if (Tones.Active)
            {
                target = Color.Lerp(
                    target,
                    Tones.Air * gameBackgroundColor.maxColorComponent,
                    .46f
                );
                target.a = currentBackgroundColor.a;
            }
            if (current != target)
            {
                _cachedCam.backgroundColor = Color.Lerp(current, target, Time.deltaTime * 3f);
            }
        }

        private void UpdateAudioResponse()
        {
            var audioManager = AudioVisualizationManager.Instance;
            if (audioManager == null)
                return;

            float dt = Time.deltaTime;
            float lerpFactor = 1f - Mathf.Exp(-audioResponseSmooth * dt);

            // 使用8频段数据（如果可用）或三频段数据；数组长度按序列化 spectrumBands 分配，需防越界
            float Band(int i) =>
                (spectrumBandSmoothed != null && i < spectrumBandSmoothed.Length)
                    ? spectrumBandSmoothed[i]
                    : 0f;
            float bass = Band(0) + Band(1); // 频段 0-1：低频（Bass）
            float lowMid = Band(2) + Band(3); // 频段 2-3：中低频（LowMid）
            float highMid = Band(4) + Band(5); // 频段 4-5：中高频（HighMid）
            float treble = Band(6) + Band(7); // 频段 6-7：高频（Treble）

            // 如果AudioLink不可用，使用AudioVisualizationManager的数据
            if (!audioLinkAvailable)
            {
                bass = audioManager.Bass;
                lowMid = audioManager.Mid * 0.8f;
                highMid = audioManager.Mid * 0.6f;
                treble = audioManager.Treble;
            }

            // Kiai增强系数
            float kiaiMult = isKiaiActive ? 1.5f : 1f;

            // Bass → 星尘亮度脉冲 + BPM 节拍脉冲叠加
            float targetBrightness = 0.3f + bass * bassBrightnessGain * kiaiMult;
            targetBrightness += beatBrightnessPulse;

            currentBrightness = Mathf.Lerp(currentBrightness, targetBrightness, lerpFactor);

            var stardustColorOL = stardustPS.colorOverLifetime;
            float a = currentBrightness * stardustAlpha;
            cachedStardustColorKeys[0].color = Tones.Active
                ? Color.Lerp(Color.white, Tones.Left, .42f)
                : Color.white;
            cachedStardustColorKeys[1].color = Tones.Active
                ? Color.Lerp(Color.white, Tones.Right, .42f)
                : Color.white;
            cachedStardustAlphaKeys[0].alpha = 0f;
            cachedStardustAlphaKeys[1].alpha = a;
            cachedStardustAlphaKeys[2].alpha = a * 0.8f;
            cachedStardustAlphaKeys[3].alpha = 0f;
            cachedStardustGrad.SetKeys(cachedStardustColorKeys, cachedStardustAlphaKeys);
            stardustColorOL.color = cachedStardustGrad;

            // Bass + LowMid → 光斑加速
            float targetSpeed = 1f + (bass + lowMid * 0.3f) * 0.5f * kiaiMult;
            targetSpeed += beatBrightnessPulse * 0.3f;
            currentBokehSpeedModifier = Mathf.Lerp(
                currentBokehSpeedModifier,
                targetSpeed,
                lerpFactor
            );
            var bokehVel = bokehPS.velocityOverLifetime;
            bokehVel.speedModifier = new ParticleSystem.MinMaxCurve(currentBokehSpeedModifier);

            // Treble → 色相偏移（更精细：使用各频段相位不同）
            // Bass频段偏移慢，Treble频段偏移快
            currentHueOffset += (treble * 0.4f + highMid * 0.2f) * trebleHueShift * dt * kiaiMult;
            if (currentHueOffset > 1f)
                currentHueOffset -= 1f;

            // Mid → 星尘 noise 增强
            var stardustNoise = stardustPS.noise;
            float currentNoise = stardustNoise.strength.constant;
            float targetNoiseStrength = 0.04f + (lowMid + highMid) * 0.08f * kiaiMult;
            stardustNoise.strength = new ParticleSystem.MinMaxCurve(
                Mathf.Lerp(currentNoise, targetNoiseStrength, lerpFactor)
            );

            // Bass → 流星速度脉冲
            if (fallingStarPS != null)
            {
                float fallSpeedBoost = 1f + bass * 0.8f * kiaiMult;
                currentFallingStarSpeedMod = Mathf.Lerp(
                    currentFallingStarSpeedMod,
                    fallSpeedBoost,
                    lerpFactor
                );
                var fallVel = fallingStarPS.velocityOverLifetime;
                fallVel.speedModifier = new ParticleSystem.MinMaxCurve(currentFallingStarSpeedMod);
            }

            // 晶体层：根据频段分组闪烁（使用8频段数据）
            UpdateCrystalSpectrumResponse();
        }

        // 晶体频谱响应：不同频段的晶体在不同节拍闪烁
        private void UpdateCrystalSpectrumResponse()
        {
            if (crystalsPS == null)
                return;

            int count = crystalsPS.particleCount;
            if (count == 0)
                return;

            EnsureCrystalBuffer(count);
            count = crystalsPS.GetParticles(crystalBuffer);
            bool modified = false;

            // Kiai增强
            float kiaiMult = isKiaiActive ? 1.3f : 1f;

            for (int i = 0; i < count; i++)
            {
                // 根据粒子随机种子分配频段
                uint seed = crystalBuffer[i].randomSeed;
                int band = (int)(seed % spectrumBands);

                float bandIntensity = spectrumBandSmoothed[band] * kiaiMult;

                // 节拍脉冲叠加
                if (beatBrightnessPulse > 0.1f)
                {
                    bandIntensity += beatBrightnessPulse * 0.5f;
                }

                // 频段对应的颜色
                Color bandColor = SpectrumBandToColor(band, bandIntensity);
                if (Tones.Active)
                    bandColor = Color.Lerp(
                        bandColor,
                        Tones.Air * bandColor.maxColorComponent,
                        .18f
                    );
                bandColor.a = 0.35f + bandIntensity * 0.3f;

                Color32 nextColor = bandColor;
                Color32 currentColor = crystalBuffer[i].startColor;
                if (
                    currentColor.r != nextColor.r
                    || currentColor.g != nextColor.g
                    || currentColor.b != nextColor.b
                    || currentColor.a != nextColor.a
                )
                {
                    crystalBuffer[i].startColor = nextColor;
                    modified = true;
                }

                // Bass频段的晶体在节拍时放大
                if (band < 2 && beatBrightnessPulse > 0.5f)
                {
                    crystalBuffer[i].startSize = crystalsSize * bassSizeKick;
                    modified = true;
                }

                // 大小自然衰减
                float size = crystalBuffer[i].startSize;
                if (size > crystalsSize * 1.05f)
                {
                    crystalBuffer[i].startSize = Mathf.Max(
                        crystalsSize,
                        size - Time.deltaTime * 0.4f
                    );
                    modified = true;
                }
            }

            if (modified)
                crystalsPS.SetParticles(crystalBuffer, count);
        }

        private void ApplyParticleLimit(ParticleSystem system, int fullCount)
        {
            if (system == null)
                return;

            int limit = Mathf.RoundToInt(fullCount * currentParticleDensity);
            var main = system.main;
            main.maxParticles = limit;
            // 降档后已有粒子可能还会存活数十秒。只截去超出预算的部分，保留其余粒子的运动和寿命。
            if (system.particleCount <= limit)
                return;
            if (limit == 0)
            {
                system.Clear(false);
                return;
            }
            EnsureNearbyParticleBuffer(limit);
            int count = system.GetParticles(nearbyParticleBuffer, limit);
            system.SetParticles(nearbyParticleBuffer, count);
        }

        public void SetParticleDensity(float density)
        {
            currentParticleDensity = Mathf.Clamp01(density);
            ApplyParticleLimit(stardustPS, baseStardustMaxParticles);
            ApplyParticleLimit(bokehPS, baseBokehMaxParticles);
            ApplyParticleLimit(crystalsPS, baseCrystalsMaxParticles);

            if (stardustPS != null)
            {
                var emission = stardustPS.emission;
                emission.rateOverTime = new ParticleSystem.MinMaxCurve(
                    Mathf.RoundToInt(baseStardustRate * currentParticleDensity)
                );
            }
        }

        public float GetParticleDensity() => currentParticleDensity;
    }
}
