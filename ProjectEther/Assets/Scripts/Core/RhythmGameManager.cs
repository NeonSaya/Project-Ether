using System.Collections;
using System.Collections.Generic;
using System.IO;
using OsuVR.Storyboard;
using OsuVR.Storyboard.Data;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace OsuVR
{
    /// <summary>
    /// 节奏游戏管理器：控制游戏循环和音符生成（支持HitCircle、Slider、Spinner）
    /// </summary>
    public class RhythmGameManager : MonoBehaviour
    {
        [Header("全局材质补丁")]
        [Tooltip("拖入你做好的 Mat_Note_Glow，所有 Note 都会强制换成这个")]
        public Material globalGlowMaterial;

        [Header("谱面配置")]
        [Tooltip("osu谱面文件名（.osu文件）")]
        public string osuFileName = "map.osu";

        [Header("音乐配置")]
        [Tooltip("用于播放音乐的AudioSource")]
        public AudioSource musicSource;

        [Tooltip("音乐文件（会赋值给musicSource的clip）")]
        public AudioClip musicClip;
        private const int AudioLoadTimeoutSeconds = 30;
        private BeatmapAudioRequest songRequest;
        private bool preparingAudio;

        [Header("音符预制体")]
        [Tooltip("打击圈预制体")]
        public GameObject hitCirclePrefab;

        [Tooltip("滑条预制体")]
        public GameObject sliderPrefab;

        [Tooltip("转盘预制体")]
        public GameObject spinnerPrefab;

        [Header("音符配置")]
        [Tooltip("音符飞行速度（米/秒）")]
        public float noteSpeed = 5.0f;

        [Tooltip("音符提前生成时间（毫秒）")] //自动计算
        public float spawnOffsetMs = 1000f;

        [Tooltip("音符生命周期（秒），超过此时间未击打则自动销毁")]
        public float noteLifetime = 3.0f;

        [Header("游戏设置")]
        [Header("AutoPlay 设置")]
        [Tooltip("开启后，游戏将由 AI 自动游玩")]
        public bool useAutoPlay = false;

        [Tooltip("指向场景中的 AutoPlayManager 脚本")]
        public AutoPlayManager autoPlayManager;

        [Tooltip("准备时间缓冲（秒），音乐开始前给玩家的准备时间")]
        public float preparationTime = 2.0f;

        [Tooltip("是否自动开始游戏")]
        public bool autoStart = true;

        [Header("系统引用")]
        [Tooltip("拖入挂载了 ScoreManager 脚本的物体")]
        public ScoreManager scoreManager; // <--- 新增这个

        [Header("暂停菜单设置")]
        [Tooltip("VR暂停菜单Prefab（推荐使用）")]
        public GameObject pauseMenuPrefab;

        [Tooltip("如果不想用Prefab，可以拖入场景中的VRPauseMenu实例")]
        public VRPauseMenu pauseMenuInstance;

        // 内部引用
        private InputAction cancelInputAction;
        private VRPauseMenu currentPauseMenu; // 当前激活的暂停菜单实例
        private bool isUsingPrefab = false; // 是否使用Prefab模式

        [Header("游戏状态")]
        [Tooltip("当前音乐时间（毫秒）")]
        public double currentMusicTimeMs = 0;

        [Tooltip("游戏是否正在进行")]
        public bool isPlaying = false;

        [Tooltip("音乐是否正在播放")]
        public bool isMusicPlaying = false;

        [Tooltip("倒计时时间（秒），负数表示游戏未开始")]
        public double countdownTime = 0;

        [Tooltip("游戏是否已结束")]
        public bool isGameEnded = false;

        // 判定结束后谱面时钟继续推进。完成转场请求时才置 isGameEnded。
        public bool IsInOutro { get; private set; }
        internal double OutroStartTimeMs { get; private set; }
        private double outroEndMs;
        private BeatmapSamplePlayer fileSamples;
        private const double ResultsDelayMs = 1000d;
        private const double MinimumOutroSkipMs = 1000d;

        [Header("调试信息")]
        [SerializeField]
        private int totalNotes = 0;

        [SerializeField]
        private int spawnedNotes = 0;

        [SerializeField]
        private int activeNotes = 0;

        [SerializeField]
        private double dspStartTime = 0;

        [SerializeField]
        private double gameStartDspTime = 0;

        private PerformanceClock performanceClock;
        private bool performanceHasFocus;
        private bool performanceApplicationPaused;

        private double pauseStartDspTime = 0; // 暂停时的 DSP 时间

        // 恢复倒计时结束前仍处于暂停；不要把开局缓冲期当作暂停。
        public bool IsPaused => pauseStartDspTime > 0;

        [Header("校准设置")]
        [Tooltip("全局偏移 (毫秒)：调整音画同步。正数表示Note出现得更晚，负数表示Note出现得更早")]
        public float universalOffsetMs = 0f;

        // 固有音频系统延迟补偿 (Unity DSP缓冲区 + 音频驱动 + VR音频管线)
        // 这个值使得用户设置0ms时音符就能对齐节拍
        private const double INHERENT_AUDIO_LATENCY_MS = 63.3;

        private double audioSystemLatency = 0;

        private List<HitObject> hitObjects = new List<HitObject>();
        private int nextNoteIndex = 0;
        private Beatmap currentBeatmap;
        private string currentBeatmapPath;
        private System.Threading.Tasks.Task<string> scoreFile;
        private string playerName;
        private string playedBeatmapPath;
        private bool returningAfterLoadFailure;
        private Dictionary<HitObject, GameObject> activeNoteObjects =
            new Dictionary<HitObject, GameObject>();

        /// <summary>音符列表只读视图（供 AutoPlayManager 等外部系统访问，替代反射私有字段）</summary>
        public IReadOnlyList<HitObject> HitObjects => hitObjects;

        /// <summary>当前活跃音符对象的只读视图（供 AutoPlayManager 使用，替代反射）</summary>
        public IReadOnlyDictionary<HitObject, GameObject> ActiveNoteObjects => activeNoteObjects;

        private double bufferStartDspTime = 0;

        /// <summary>是否处于开局缓冲期，其中后半段主音乐已经开始。</summary>
        public bool isBufferPhase => !isPlaying && !IsPaused && bufferStartDspTime > 0;

        // PlayScheduled 可能在出声前就报告 isPlaying，同时检查已到播放时刻。
        private bool CanPauseGame =>
            isPlaying
            || (
                isBufferPhase
                && musicSource != null
                && musicSource.isPlaying
                && AudioSettings.dspTime >= dspStartTime
            );

        private int currentRenderBaseline = 0;

        private ModEffectsApplier modEffects;
        private float speedMultiplier = 1f;
        internal float PlaybackSpeed => speedMultiplier;
        private bool introSkipped;

        // =========================================================
        //  Phase 3: SoA 扁平化数据
        // =========================================================

        // 音符核心数据 (SoA 设计, Allocator.Persistent)
        NativeArray<double> _noteSpawnTimes; // 每个音符的 spawn 时间
        NativeArray<double> _noteStartTimes; // 每个音符的 StartTime
        bool _noteDataInitialized = false;

        // 静态计算公式
        public static double CalculateTimePreempt(float ar)
        {
            // 限制 AR 在 0 到 10 之间
            ar = Mathf.Clamp(ar, 0f, 10f);

            if (ar < 5)
            {
                // AR 0 时为 1800ms，AR 5 时为 1200ms
                return 1200 + 120 * (5 - ar);
            }
            else
            {
                // AR 5 时为 1200ms，AR 10 时为 450ms
                return 1200 - 150 * (ar - 5);
            }
        }

        /// <summary>
        /// 初始化游戏
        /// </summary>
        void Start()
        {
            PlayTimeFocusFeature.FocusChanged += RefreshPerformanceClock;
            Debug.Log($"开始初始化节奏游戏管理器...");

            AudioSettings.GetDSPBufferSize(out int bufferLength, out _);
            // 单次缓冲区的长度 / 采样率 = 延迟秒数
            // 通常 Unity 默认是 Best Latency，但也可能有 20-50ms
            audioSystemLatency = (double)bufferLength / AudioSettings.outputSampleRate;

            Debug.Log($"[Sync] 音频系统硬件延迟: {audioSystemLatency * 1000:F2} ms");

            // 检查必要组件
            if (hitCirclePrefab == null)
            {
                Debug.LogError("打击圈预制体未分配！");
            }

            if (sliderPrefab == null)
            {
                Debug.LogWarning("滑条预制体未分配，滑条将不会被生成。");
            }

            if (spinnerPrefab == null)
            {
                Debug.LogWarning("转盘预制体未分配，转盘将不会被生成。");
            }

            // 初始化AudioSource
            InitializeAudioSource();

            // 从SettingsManager加载音频偏移设置
            if (SettingsManager.Instance != null && SettingsManager.Instance.Settings != null)
            {
                universalOffsetMs = SettingsManager.Instance.Settings.audioOffsetMs;
                Debug.Log($"[Settings] Loaded audio offset: {universalOffsetMs}ms");
            }

            /// 获取选歌数据（如果有）
            string selectedPath = null;
            if (GameContext.Instance != null)
            {
                selectedPath = GameContext.Instance.SelectedBeatmapPath;
                Debug.Log($"[Context] GameContext 存在，存储路径: '{selectedPath}'");
            }
            else
            {
                Debug.LogWarning(
                    "[Context] GameContext 为空！(你是直接运行的 GameScene 吗？请从 MenuScene 开始)"
                );
            }

            // 根据选歌数据加载谱面
            if (!string.IsNullOrEmpty(selectedPath))
            {
                Debug.Log("[RhythmGameManager] 检测到选歌数据，尝试加载选定谱面...");
                LoadBeatmapFromPath(selectedPath);
            }
            else
            {
                Debug.Log("[RhythmGameManager] 无选歌数据，加载默认/测试谱面...");
                LoadBeatmap(); // 加载 Inspector 里的 osuFileName
                if (autoStart)
                    Invoke("StartGame", 1.0f);
            }

            // 初始化暂停菜单
            InitializePauseMenu();

            // 初始化暂停菜单输入
            InitializePauseInput();
        }

        /// <summary>
        /// 初始化AudioSource (修复了 VR 音频设置)
        /// </summary>
        private void InitializeAudioSource()
        {
            if (musicSource == null)
                musicSource = GetComponent<AudioSource>();
            // 场景把 AudioSource 配在玩法管理器上。仅音乐需要跨场景，提前使用独立子物体。
            if (musicSource == null || musicSource.gameObject == gameObject)
                musicSource = MusicManager.CreateMusicSource(transform, musicSource);

            // 设置AudioSource属性
            musicSource.playOnAwake = false;
            musicSource.loop = false;

            // 修复: VR游戏中必须关闭多普勒效应，否则当你摇头或快速移动时，音乐音调会变怪
            musicSource.dopplerLevel = 0;
            musicSource.reverbZoneMix = 0; // 通常也不需要混响

            // 如果有分配音乐文件，设置clip
            if (musicClip != null)
            {
                musicSource.clip = musicClip;
            }

            SettingsManager.Instance?.ApplyMusicVolume(musicSource);
            Debug.Log($"AudioSource初始化完成，当前clip: {musicSource.clip?.name ?? "null"}");
        }

        /// <summary>
        /// 每帧更新游戏状态
        /// </summary>
        void Update()
        {
            // 检查空格键开始游戏（调试功能）
            if (Input.GetKeyDown(KeyCode.Space) && !isPlaying && !IsPaused)
            {
                Debug.Log("空格键按下，开始游戏！");
                StartGame();
            }

            // 更新当前时间
            UpdateCurrentTime();

            // 如果游戏未开始但是处于缓冲期，更新倒计时
            if (isBufferPhase)
            {
                UpdateCountdown();
            }

            // 游戏进行中或缓冲期内都要生成音符（缓冲期生成早期音符的缩圈）
            if (!isGameEnded && (isPlaying || isBufferPhase))
            {
                fileSamples?.Advance(currentMusicTimeMs, speedMultiplier);
                if (!IsInOutro)
                    SpawnNotes();
                CheckGameEnd();
            }
        }

        /// <summary>
        /// 全部物件判完后，等待启用的故事板结束。视频和背景跟随播放，不延长尾奏。
        /// </summary>
        private void CheckGameEnd()
        {
            if (!isPlaying || nextNoteIndex < hitObjects.Count || activeNotes != 0)
                return;

            if (!IsInOutro)
            {
                performanceClock.Freeze(AudioSettings.dspTime);
                IsInOutro = true;
                OutroStartTimeMs = outroEndMs = currentMusicTimeMs;
                var settings = SettingsManager.Instance?.Settings;
                if (
                    settings == null
                    || (settings.enableStoryboard && settings.enableStoryboardPlayback)
                )
                {
                    outroEndMs = System.Math.Max(outroEndMs, GetStoryboardOutroEndMs());
                    outroEndMs = System.Math.Max(outroEndMs, fileSamples?.LastEventMs ?? 0d);
                }

                // 与暂停共用交还逻辑，让玩家能用真实手柄点跳过。重试会重新接管。
                if (useAutoPlay && autoPlayManager != null)
                    autoPlayManager.OnGamePaused();
            }

            if (currentMusicTimeMs >= outroEndMs + ResultsDelayMs)
                ShowResults();
        }

        private double GetStoryboardOutroEndMs()
        {
            var renderer = StoryboardRenderer.Instance;
            if (renderer == null)
                return 0d;

            double visibleEnd = renderer.LatestEventTimeMs;
            double declaredEnd = renderer.DeclaredEventTimeMs;
            if (declaredEnd <= visibleEnd)
                return visibleEnd;

            // 只有已证明永久透明的尾段才缩短等待。保留原有音乐尾声，不把普通谱或视频延长到歌曲结束。
            var clip = musicSource != null ? musicSource.clip : musicClip;
            if (clip == null || clip.frequency <= 0 || clip.samples <= 0)
                return visibleEnd;

            // 与 UpdateCurrentTime 使用同一谱面时钟。音频样本已经在原曲时间轴上，无需再换算倍速。
            double audioEnd =
                clip.samples * 1000d / clip.frequency
                - universalOffsetMs
                - INHERENT_AUDIO_LATENCY_MS;
            return System.Math.Max(visibleEnd, System.Math.Min(declaredEnd, audioEnd));
        }

        public bool TryGetOutroSkipTarget(out double targetTimeMs)
        {
            targetTimeMs = outroEndMs - MinimumOutroSkipMs;
            return IsInOutro && isPlaying && !isGameEnded && GetCurrentMusicTimeMs() < targetTimeMs;
        }

        public bool TrySkipOutro()
        {
            if (!TryGetOutroSkipTarget(out _))
                return false;
            ShowResults();
            return true;
        }

        private void ShowResults()
        {
            if (isGameEnded)
                return;
            isGameEnded = true;
            IsInOutro = false;

            // 跳过只推进页面，不跳转音轨。幕布随场景卸载，避免淡出前闪黑。
            if (musicSource != null && musicSource.isPlaying && MusicManager.Instance != null)
            {
                MusicManager.Instance.SetAudioSource(musicSource);
                MusicManager.Instance.SetPersist(true);
            }

            if (scoreManager != null && currentBeatmap != null)
            {
                scoreManager.SetBeatmapInfo(
                    currentBeatmap.Metadata?.Title,
                    currentBeatmap.Metadata?.TitleUnicode,
                    currentBeatmap.Metadata?.Artist,
                    currentBeatmap.Metadata?.ArtistUnicode,
                    currentBeatmap.Metadata?.Version,
                    currentBeatmap.Metadata?.Creator
                );

                ResultData result = scoreManager.GetResultData();
                if (!useAutoPlay)
                {
                    result.playTime = (float)performanceClock.Seconds;
                    if (scoreFile != null)
                        result.localScore = LocalScoreStore.Current.Record(
                            scoreFile,
                            playerName,
                            result
                        );
                }

                // 保存到全局上下文 (用于结算场景显示和重试)
                if (GameContext.Instance != null)
                {
                    GameContext.Instance.LastResult = result;
                    GameContext.Instance.CurrentBeatmapPath = currentBeatmapPath;

                    // 跳转到结算场景
                    if (VRSceneTransitionManager.Instance != null)
                    {
                        VRSceneTransitionManager.Instance.TransitionToScene(
                            GameContext.Instance.ResultSceneName
                        );
                    }
                    else
                    {
                        // 过渡管理器缺失时直接切场景，避免卡死在游戏场景
                        Debug.LogWarning(
                            "[RhythmGame] VRSceneTransitionManager 未找到，直接加载结算场景"
                        );
                        SceneManager.LoadScene(GameContext.Instance.ResultSceneName);
                    }
                }
                else
                {
                    Debug.LogWarning("[RhythmGame] GameContext 未找到，无法跳转到结算场景");
                    Debug.Log(
                        $"[Result] 分数: {result.finalScore}, 准确率: {result.accuracy * 100:F2}%, 最大连击: {result.maxCombo}, 评级: {result.rank}"
                    );
                }
            }
        }

        /// <summary>
        /// 更新当前时间
        /// </summary>
        private void UpdateCurrentTime()
        {
            if (!isPlaying)
            {
                // 暂停时冻结时间，不要覆盖 currentMusicTimeMs
                if (pauseStartDspTime > 0)
                    return;

                // 游戏未开始，计算倒计时时间
                if (bufferStartDspTime > 0)
                {
                    double currentDspTime = AudioSettings.dspTime;
                    performanceClock.ReachScheduledStart(currentDspTime);
                    // 预约播放会提前报告 isPlaying，等音乐真正开始后才记入最近游玩。
                    if (
                        playedBeatmapPath == null
                        && currentDspTime >= dspStartTime
                        && musicSource != null
                        && musicSource.isPlaying
                    )
                        playedBeatmapPath = currentBeatmapPath;
                    double elapsedBufferTime = currentDspTime - bufferStartDspTime;

                    // 倒计时 = 缓冲总时长(2倍准备时间 + spawnOffset) - 已过时间
                    double bufferDuration =
                        System.Math.Max(preparationTime * 2.0, 1.0)
                        + ((spawnOffsetMs / 1000.0) / speedMultiplier);
                    countdownTime = bufferDuration - elapsedBufferTime;

                    // 修复: 乘上 speedMultiplier 让游戏时间与加速的音乐匹配
                    // 同时应用固有延迟补偿和用户偏移
                    currentMusicTimeMs =
                        (((currentDspTime - dspStartTime) * 1000.0) * speedMultiplier)
                        - universalOffsetMs
                        - INHERENT_AUDIO_LATENCY_MS;
                }
                else
                {
                    countdownTime = 0;
                    currentMusicTimeMs = -spawnOffsetMs;
                }
            }
            else
            {
                // 游戏已开始，使用DSP时间计算精确的音乐时间
                if (dspStartTime > 0 || introSkipped)
                {
                    double currentDspTime = AudioSettings.dspTime;

                    // 修复: 乘上 speedMultiplier 让游戏时间与加速的音乐匹配
                    // 同时应用固有延迟补偿和用户偏移
                    currentMusicTimeMs =
                        (((currentDspTime - dspStartTime) * 1000.0) * speedMultiplier)
                        - universalOffsetMs
                        - INHERENT_AUDIO_LATENCY_MS;

                    // 检查音乐是否应该开始但还未开始
                    if (!isMusicPlaying && currentMusicTimeMs >= 0)
                    {
                        isMusicPlaying = true;
                        Debug.Log($"音乐开始播放！当前时间: {currentMusicTimeMs:F2}ms");
                    }
                }
            }
        }

        /// <summary>
        /// 更新倒计时显示
        /// </summary>
        private void UpdateCountdown()
        {
            // 这里可以添加倒计时UI更新逻辑
            // 例如：if (countdownTime > 0 && countdownTime <= 3) 显示"3, 2, 1..."

            // 检查是否需要开始游戏（缓冲期结束）
            if (countdownTime <= 0 && !isPlaying)
            {
                StartGamePlay();
            }
        }

        /// <summary>
        /// 开始游戏（设置音乐播放计划）
        /// </summary>
        public void StartGame()
        {
            if (returningAfterLoadFailure || preparingAudio)
                return;
            if (hitObjects == null || hitObjects.Count == 0)
            {
                Debug.LogError("无法开始游戏：没有加载到音符数据！");
                return;
            }

            if (musicSource == null || musicSource.clip == null)
            {
                Debug.LogError("无法开始游戏：AudioSource或音乐文件未设置！");
                return;
            }

            // 注入音频可视化系统（确保在所有检查之后）
            if (AudioVisualizationManager.Instance != null)
            {
                AudioVisualizationManager.Instance.SetTargetAudioSource(musicSource);
            }

            if (scoreManager != null)
            {
                scoreManager.Initialize(hitObjects);
                Debug.Log($"[RhythmGame] 分数系统已初始化");
            }
            else
            {
                Debug.LogWarning("[RhythmGame] ⚠️ ScoreManager 未赋值！分数将不会计算。");
            }

            if (JudgementVisualizer.Instance != null)
            {
                Debug.Log("[RhythmGame] 正在预热判定特效...");
                JudgementVisualizer.Instance.Prewarm();
            }
            Debug.Log("开始游戏设置...");

            // 重置游戏状态
            ResetGameState();
            playerName = LocalScoreStore.Nickname;

            // 计算DSP开始时间
            // dspStartTime = 当前DSP时间 + 准备时间 + spawnOffset（转换为秒）
            // 这样音乐会在准备时间 + spawnOffset秒后开始播放
            double currentDspTime = AudioSettings.dspTime;

            // 缓冲时间 = 2倍准备时间，确保早期音符的缩圈有足够可见时间
            double startTimeBuffer = System.Math.Max(preparationTime * 2.0, 1.0);
            dspStartTime = currentDspTime + startTimeBuffer;

            // 记录缓冲期开始时间（用于倒计时）
            bufferStartDspTime = currentDspTime;

            // 设置音乐变速 (DT/HT)
            musicSource.pitch = speedMultiplier;
            // 设置音乐在未来某个精确时刻播放
            musicSource.PlayScheduled(dspStartTime);

            // 计算游戏开始DSP时间（音乐开始前spawnOffset毫秒）
            gameStartDspTime = dspStartTime - (spawnOffsetMs / 1000.0);

            // 设置缓冲期状态（还未正式开始游戏）
            isPlaying = false; // 注意：这里先设置为false，等缓冲期结束再设为true
            isMusicPlaying = false;
            UpdatePerformanceClock(currentDspTime);

            Debug.Log($"游戏计划设置完成:");
            Debug.Log($"当前DSP时间: {currentDspTime:F3}s");
            Debug.Log(
                $"音乐开始时间: {dspStartTime:F3}s (当前时间 + {preparationTime + spawnOffsetMs / 1000.0:F3}s)"
            );
            Debug.Log($"游戏开始时间: {gameStartDspTime:F3}s (音乐开始前 {spawnOffsetMs}ms)");
            Debug.Log($"准备时间: {preparationTime}s, 音符提前时间: {spawnOffsetMs}ms");

            // 清理现有的音符（确保开始前没有残留音符）
            ClearAllNotes();

            // 缓冲期就启用 AutoPlay，让手柄提前 1s+ 移动到首个音符位置
            if (useAutoPlay && autoPlayManager != null)
            {
                autoPlayManager.enabled = true;
                Debug.Log("<color=cyan>[AutoPlay] AI 已接管控制权（缓冲期）</color>");
            }
        }

        /// <summary>
        /// 前奏跳到首个物件开始出现前一秒，保留 lazer 的至少两秒准备余量。
        /// </summary>
        public bool TryGetIntroSkipTarget(out double targetTimeMs)
        {
            targetTimeMs = 0;
            if (
                introSkipped
                || isGameEnded
                || IsPaused
                || (!isPlaying && !isBufferPhase)
                || hitObjects == null
                || hitObjects.Count == 0
                || nextNoteIndex != 0
                || activeNoteObjects.Count != 0
                || musicSource == null
                || musicSource.clip == null
                || musicSource.clip.loadState != AudioDataLoadState.Loaded
                || speedMultiplier <= 0f
            )
                return false;

            var first = hitObjects[0];
            double target = first.StartTime - System.Math.Max(2000.0, first.TimePreempt) - 1000.0;
            double audioTimeMs = target + universalOffsetMs + INHERENT_AUDIO_LATENCY_MS;
            if (
                double.IsNaN(target)
                || double.IsInfinity(target)
                || target <= 0
                || GetCurrentMusicTimeMs() >= target
                || audioTimeMs < 0
                || audioTimeMs >= musicSource.clip.length * 1000.0
            )
                return false;

            targetTimeMs = target;
            return true;
        }

        /// <summary>
        /// 仅向前跳过尚未生成任何音符的前奏；不重置计分、物件游标或背景板资源。
        /// </summary>
        public bool TrySkipIntro()
        {
            if (!TryGetIntroSkipTarget(out double targetTimeMs))
                return false;

            var clip = musicSource.clip;
            double audioTimeMs = targetTimeMs + universalOffsetMs + INHERENT_AUDIO_LATENCY_MS;
            int sample = (int)System.Math.Ceiling(audioTimeMs * clip.frequency / 1000.0);
            if (sample < 0 || sample >= clip.samples)
                return false;

            // Stop 取消尚未到时的 PlayScheduled，避免跳过后旧计划再次从头播放。
            musicSource.Stop();
            musicSource.pitch = speedMultiplier;
            musicSource.timeSamples = sample;
            musicSource.Play();
            double now = AudioSettings.dspTime;
            double audioSeconds = (double)sample / clip.frequency;
            dspStartTime = now - audioSeconds / speedMultiplier;
            gameStartDspTime = dspStartTime - spawnOffsetMs / (1000.0 * speedMultiplier);
            currentMusicTimeMs =
                audioSeconds * 1000.0 - universalOffsetMs - INHERENT_AUDIO_LATENCY_MS;
            bufferStartDspTime = 0;
            countdownTime = 0;
            isPlaying = true;
            isMusicPlaying = true;
            introSkipped = true;
            UpdatePerformanceClock(now);
            playedBeatmapPath = currentBeatmapPath;
            EtherealEnvironment.Instance?.ResetBeatTiming(this);
            StoryboardRenderer.Instance?.SeekToMusicTime(currentMusicTimeMs);
            fileSamples?.Seek(currentMusicTimeMs);
            return true;
        }

        /// <summary>
        /// 从指定绝对路径加载谱面（供 UI 选歌使用）
        /// </summary>
        /// <param name="absoluteOsuFilePath">.osu 文件的完整路径</param>
        public void LoadBeatmapFromPath(string absoluteOsuFilePath)
        {
            if (returningAfterLoadFailure)
                return;
            Debug.Log($"正在从路径加载谱面: {absoluteOsuFilePath}");

            // 0. 停止之前的游戏状态
            performanceClock = default;
            CancelInvoke(nameof(StartGame));
            StopAllCoroutines();
            preparingAudio = false;
            songRequest?.Dispose();
            songRequest = null;
            if (isPlaying || isBufferPhase)
                ClearAllNotes();
            isPlaying = false;
            isMusicPlaying = false;
            bufferStartDspTime = 0;
            if (musicSource != null)
                musicSource.Stop();

            // 1. 解析谱面
            if (!File.Exists(absoluteOsuFilePath))
            {
                Debug.LogWarning($"[Load] 谱面文件不存在: {absoluteOsuFilePath}");
                ReturnToSongSelectionWithToast("ui_beatmap_missing");
                return;
            }

            try
            {
                currentBeatmap = OsuParser.Parse(absoluteOsuFilePath);
                currentBeatmapPath = absoluteOsuFilePath;

                hitObjects = currentBeatmap.HitObjects;
                totalNotes = hitObjects.Count;
                if (totalNotes == 0)
                {
                    Debug.LogWarning($"[Load] 谱面没有可游玩的物件: {absoluteOsuFilePath}");
                    ReturnToSongSelectionWithToast("ui_beatmap_empty");
                    return;
                }

                string beatmapFolder = Path.GetDirectoryName(absoluteOsuFilePath);

                ApplyModEffects();
                scoreFile = useAutoPlay
                    ? null
                    : LocalScoreStore.Current.Identify(absoluteOsuFilePath);

                if (currentBeatmap.ComboColors == null || currentBeatmap.ComboColors.Count == 0)
                {
                    currentBeatmap.ComboColors = new List<Color>
                    {
                        new Color(1f, 0.4f, 0.4f),
                        new Color(0.4f, 0.6f, 1f),
                        new Color(0.4f, 1f, 0.4f),
                        new Color(1f, 0.8f, 0.4f),
                    };
                }

                if (currentBeatmap != null && currentBeatmap.Difficulty != null)
                {
                    float effectiveAR =
                        modEffects != null
                            ? modEffects.GetModifiedAR(currentBeatmap.Difficulty.ApproachRate)
                            : currentBeatmap.Difficulty.ApproachRate;
                    spawnOffsetMs = (float)CalculateTimePreempt(effectiveAR);
                    Debug.Log(
                        $"[AR System] Loaded AR: {currentBeatmap.Difficulty.ApproachRate}, Modified AR: {effectiveAR}, TimePreempt: {spawnOffsetMs}ms"
                    );
                }

                foreach (var obj in hitObjects)
                {
                    obj.TimePreempt = spawnOffsetMs;
                }

                // HR Mod: Y轴镜像翻转 (修复选歌界面进入时未应用HR镜像的问题)
                if (modEffects != null && modEffects.IsHardRock)
                {
                    ApplyHardRockMirror();
                }

                Debug.Log($"[RhythmGameManager] 谱面数据解析成功: {currentBeatmap.Metadata.Title}");

                // --- 全息幕布：嗅探 → 解析 → 渲染 → 投影 ---
                var mediaScan = MediaAssetScanner.Scan(currentBeatmap, absoluteOsuFilePath);
                List<SBSample> storyboardSamples = null;

                if (
                    mediaScan.HasVideo
                    || mediaScan.HasStoryboard
                    || !string.IsNullOrEmpty(mediaScan.BackgroundPath)
                )
                {
                    // 1. 搭建幕布 (始终加载背景图)
                    HolographicScreenManager.Instance?.Setup(mediaScan);

                    // 2. 故事板播放开关：开启时才解析和渲染 SB/视频
                    bool sbPlaybackEnabled =
                        SettingsManager.Instance == null
                        || SettingsManager.Instance.Settings == null
                        || SettingsManager.Instance.Settings.enableStoryboardPlayback;

                    bool hasInlineSB = currentBeatmap.Events.StoryboardLines.Count > 0;
                    bool hasOsbFile = !string.IsNullOrEmpty(mediaScan.OsbPath);
                    SBStoryboard sbData = null;

                    if (sbPlaybackEnabled && mediaScan.HasStoryboard)
                    {
                        // 分别解析 .osb 和 .osu 内联 SB，然后合并
                        SBStoryboard osbData = null;
                        SBStoryboard inlineData = null;

                        if (hasOsbFile)
                        {
                            osbData = StoryboardParser.ParseFile(mediaScan.OsbPath);
                            SBDebugLog.Log(
                                $"[RhythmGame] .osb 解析完成: {osbData?.TotalElementCount ?? 0} 元素, inline SB 行数={currentBeatmap.Events.StoryboardLines.Count}"
                            );
                        }

                        if (hasInlineSB)
                            inlineData = StoryboardParser.Parse(
                                currentBeatmap.Events.StoryboardLines,
                                currentBeatmap.Events.Variables
                            );

                        // 合并: .osb 为共享素材，.osu 为难度专属
                        if (osbData != null && inlineData != null)
                        {
                            sbData = inlineData;
                            sbData.Samples.AddRange(osbData.Samples);
                            for (int i = 0; i < 5; i++)
                            {
                                foreach (var elem in osbData.Layers[i])
                                    sbData.Layers[i].Add(elem);
                            }
                            SBDebugLog.Log(
                                $"[RhythmGame] 合并后: {sbData.TotalElementCount} 元素 (.osb={osbData.TotalElementCount}, inline={inlineData.TotalElementCount})"
                            );
                        }
                        else
                        {
                            sbData = osbData ?? inlineData;
                        }
                    }

                    if (SettingsManager.Instance?.Settings?.enableStoryboard != false)
                        storyboardSamples = sbData?.Samples;
                    var renderer = StoryboardRenderer.Instance;
                    bool widescreen = currentBeatmap.General.WidescreenStoryboard;

                    // 3. 三种复合模式加载
                    if (renderer != null)
                    {
                        bool hasValidSB = sbData != null && sbData.TotalElementCount > 0;
                        // 故事板播放开关同时门控 SB 与视频（与本开关注释意图一致：开启时才解析和渲染 SB/视频）
                        string videoPath =
                            (sbPlaybackEnabled && mediaScan.HasVideo) ? mediaScan.VideoPath : null;

                        if (!sbPlaybackEnabled)
                        {
                            // 播放关闭：卸载上一首残留的 SB/视频，防止旧内容经 GetRenderTexture 注入幕布继续显示
                            renderer.UnloadAll();
                        }
                        else if (hasValidSB && !string.IsNullOrEmpty(videoPath))
                        {
                            // 复合模式: Video + Storyboard
                            renderer.LoadVideoAndStoryboard(
                                videoPath,
                                mediaScan.VideoOffset,
                                sbData,
                                beatmapFolder,
                                widescreen,
                                currentBeatmap.Events.BackgroundFilename
                            );
                        }
                        else if (hasValidSB)
                        {
                            // 纯 Storyboard
                            renderer.LoadStoryboard(
                                sbData,
                                beatmapFolder,
                                widescreen,
                                currentBeatmap.Events.BackgroundFilename
                            );
                        }
                        else if (!string.IsNullOrEmpty(videoPath))
                        {
                            renderer.UnloadAll();
                            renderer.LoadVideo(videoPath, mediaScan.VideoOffset);
                        }
                        else
                            renderer.UnloadAll();

                        // 4. 光纤对接：视频 RT 和 SB RT 分别注入幕布
                        var videoRT = renderer.GetVideoRenderTexture();
                        if (videoRT != null)
                            HolographicScreenManager.Instance?.SetVideoTexture(videoRT);

                        var sbRT = renderer.GetRenderTexture();
                        if (hasValidSB && sbPlaybackEnabled && sbRT != null)
                            HolographicScreenManager.Instance?.SetRenderTexture(sbRT);
                    }
                }
                else
                {
                    HolographicScreenManager.Instance?.Hide();
                }

                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.LoadBeatmapSamples(
                        beatmapFolder,
                        storyboardSamples,
                        hitObjects
                    );
                    fileSamples = AudioManager.Instance.FileSamples;
                }

                // Phase 3: SoA 扁平化 + Burst 预计算 (在所有谱面处理完成后)
                InitializeNoteData();

                StartCoroutine(LoadAudioClip(currentBeatmap.General.AudioFilename));
            }
            catch (InvalidDataException e)
            {
                Debug.LogWarning($"[Load] 无法展开滑条: {e.Message}");
                ReturnToSongSelectionWithToast("ui_slider_invalid");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Load] 谱面加载失败: {e.Message}\n{e.StackTrace}");
                ReturnToSongSelectionWithToast("ui_beatmap_load_failed");
            }
        }

        /// <summary>
        /// 等待入场转场完成后返回选歌，沿用 GameContext 中保存的浏览状态。
        /// </summary>
        private void ReturnToSongSelectionWithToast(string localizationKey)
        {
            if (returningAfterLoadFailure)
                return;
            returningAfterLoadFailure = true;
            StartCoroutine(ReturnAfterSceneTransition(localizationKey));
        }

        private IEnumerator ReturnAfterSceneTransition(string localizationKey)
        {
            var transition = VRSceneTransitionManager.Instance;
            while (transition != null && transition.IsTransitioning)
                yield return null;

            // 若其间已离开演奏场景，旧请求不应覆盖正在显示的页面。
            if (SceneManager.GetActiveScene() != gameObject.scene)
            {
                returningAfterLoadFailure = false;
                yield break;
            }

            VRToast.Show(LocalizationManager.GetText(localizationKey), Color.red, 5f);
            string songSelectScene =
                GameContext.Instance != null
                    ? GameContext.Instance.SongSelectSceneName
                    : "SongSelectScene";
            if (transition != null)
                transition.TransitionToScene(songSelectScene);
            else
                SceneManager.LoadScene(songSelectScene);
        }

        /// <summary>
        /// 协程：动态加载本地音频文件
        /// </summary>
        private IEnumerator LoadAudioClip(string audioFileName)
        {
            preparingAudio = true;
            // 大小写回退、Xing 临时副本和音效预载共用真实时间上限，不受谱面时钟影响。
            double deadline = Time.realtimeSinceStartupAsDouble + AudioLoadTimeoutSeconds;
            string beatmapFolder = Path.GetDirectoryName(currentBeatmapPath ?? audioFileName);
            string audioPath = null;
            AudioClip clip = null;
            foreach (
                string candidate in BeatmapAssetPath.EnumerateCandidates(
                    beatmapFolder,
                    audioFileName
                )
            )
            {
                string audioError;
                using (
                    songRequest = new BeatmapAudioRequest(
                        candidate,
                        AudioType.UNKNOWN,
                        AudioLoadTimeoutSeconds
                    )
                )
                {
                    while (!songRequest.TryFinish(out clip))
                    {
                        if (Time.realtimeSinceStartupAsDouble >= deadline)
                            break;
                        yield return null;
                    }
                    audioError = songRequest.Error;
                }
                songRequest = null;
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                {
                    if (clip != null)
                        Destroy(clip);
                    ReturnToSongSelectionWithToast("ui_audio_timeout");
                    yield break;
                }
                if (clip != null)
                {
                    try
                    {
                        if (!clip.LoadAudioData())
                            audioError = "解码后没有可用的音频数据";
                    }
                    catch (System.Exception e)
                    {
                        audioError = e.Message;
                    }
                }
                if (audioError == null)
                {
                    audioPath = candidate;
                    Debug.Log($"[Audio] 已加载音频: {candidate}");
                    break;
                }

                if (clip != null)
                    Destroy(clip);
                clip = null;

                // 只有路径不存在时才查找大小写变体，保留文件存在但解码失败的提示。
                if (!File.Exists(candidate))
                    continue;

                Debug.LogWarning($"[Audio] 无法加载 {candidate}: {audioError}");
                ReturnToSongSelectionWithToast("ui_audio_load_failed");
                yield break;
            }

            if (clip == null)
            {
                Debug.LogWarning($"[Load] 找不到谱面音频: {audioFileName}");
                ReturnToSongSelectionWithToast("ui_audio_missing");
                yield break;
            }

            // 必须设置 name，否则 Unity 有时会报错
            clip.name = Path.GetFileName(audioPath);
            musicSource.clip = clip;
            musicClip = clip;

            // 注入音频可视化系统
            if (AudioVisualizationManager.Instance != null)
            {
                AudioVisualizationManager.Instance.SetTargetAudioSource(musicSource);
            }

            Debug.Log("[Audio] 正在预热音频引擎...");

            musicSource.pitch = speedMultiplier;
            Debug.Log($"[Mod] 音频速度设置为: {speedMultiplier}x");

            musicSource.volume = 0;
            musicSource.Play();

            yield return null;
            yield return null;

            musicSource.Stop();
            musicSource.time = 0;
            musicSource.volume = 1;
            SettingsManager.Instance?.ApplyMusicVolume(musicSource);

            // 外部音效与主音轨并行加载。预约 DSP 起点前保证首个事件已经可用。
            var audio = AudioManager.Instance;
            while (audio != null && audio.FileSamples == fileSamples && audio.LoadingBeatmapSamples)
            {
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                {
                    audio.UnloadBeatmapSamples();
                    fileSamples = null;
                    ReturnToSongSelectionWithToast("ui_audio_timeout");
                    yield break;
                }
                yield return null;
            }
            preparingAudio = false;
            Debug.Log($"[Audio] 预热完成: {clip.name} ({clip.length:F1}s)");

            StartGame();
        }

        private void ApplyModEffects()
        {
            if (GameContext.Instance != null && GameContext.Instance.SelectedMods != null)
            {
                modEffects = new ModEffectsApplier(GameContext.Instance.SelectedMods);
                speedMultiplier = modEffects.SpeedMultiplier;

                if (scoreManager != null)
                {
                    scoreManager.SetModsFromSelection(GameContext.Instance.SelectedMods);
                }

                useAutoPlay = modEffects.IsAutoPlay;

                // 初始化 FL Mod 视觉效果
                if (modEffects.IsFlashlight)
                {
                    var flEffect = gameObject.GetComponent<FlashlightEffect>();
                    if (flEffect == null)
                    {
                        flEffect = gameObject.AddComponent<FlashlightEffect>();
                    }
                    flEffect.Initialize(this);
                }

                Debug.Log($"[Mod] 已应用 Mod 效果: {modEffects.GetModString()}");
                Debug.Log(
                    $"[Mod] 速度倍率: {speedMultiplier}x, 分数倍率: {modEffects.ScoreMultiplier}x"
                );
                Debug.Log($"[Mod] AutoPlay: {useAutoPlay}");
            }
            else
            {
                modEffects = null;
                speedMultiplier = 1f;
                if (scoreManager != null)
                {
                    scoreManager.SetModsFromSelection(null);
                }
            }
        }

        public ModEffectsApplier GetModEffects()
        {
            return modEffects;
        }

        public Beatmap GetCurrentBeatmap()
        {
            return currentBeatmap;
        }

        /// <summary>
        /// HR Mod: Y轴镜像翻转所有物件位置
        /// </summary>
        private void ApplyHardRockMirror()
        {
            if (hitObjects == null)
                return;

            const float OSU_HEIGHT = 384f;
            const float CENTER_Y = OSU_HEIGHT / 2f;

            foreach (var obj in hitObjects)
            {
                // 1. 翻转头部坐标 (头部是绝对坐标，用 384 - y 是对的)
                Vector2 pos = obj.Position;
                pos.y = 2f * CENTER_Y - pos.y;
                obj.Position = pos;

                // 2. 翻转滑条控制点
                if (obj is SliderObject slider)
                {
                    // 起点是绝对坐标，控制点和已采样的轨迹都是相对偏移。共享同一列表时只翻一次。
                    MirrorOffsets(slider.ControlPoints);
                    if (!ReferenceEquals(slider.PathPoints, slider.ControlPoints))
                        MirrorOffsets(slider.PathPoints);
                }
            }

            static void MirrorOffsets(List<Vector2> points)
            {
                if (points == null)
                    return;
                for (int i = 0; i < points.Count; i++)
                {
                    Vector2 p = points[i];
                    points[i] = new Vector2(p.x, -p.y);
                }
            }
        }

        /// <summary>获取当前谱面应用 Mod 后的 CS。</summary>
        public float GetCurrentCS()
        {
            if (currentBeatmap == null || currentBeatmap.Difficulty == null)
                return 5f;

            float baseCS = currentBeatmap.Difficulty.CircleSize;
            return modEffects != null ? modEffects.GetModifiedCS(baseCS) : baseCS;
        }

        /// <summary>
        /// OD 绑定的判定窗口（毫秒）：350 - 12.5 × OD（OD Clamp 在 0~10）。
        /// 用于悬停命中注册和圆圈、滑条头的毫秒误差分档。
        /// 基准 OD8 = 250ms（与历史固定窗口一致）；OD10 = 225ms（收紧但保持宽松不过难）；OD0 = 350ms（放宽但计分 300 档 ±70ms 不至于无挑战）。
        /// 对应档位：300 = ±0.2W，100 = ±0.4W，50 = ±W（见 JudgementConfig.ScoreFromHitOffset）。
        /// 提前窗固定 -13ms（AutoPlay -16ms）不随 OD 变化；速度 Mod（DT/HT）不影响判定窗口。
        /// 公式实现见 JudgementConfig（独立程序集，带单元测试）。
        /// </summary>
        public static double GetJudgementWindowMs(float od) => JudgementConfig.GetWindowMs(od);

        /// <summary>
        /// 当前谱面的判定窗口（随 OD 变化）；未加载谱面时回退 250ms（与历史固定窗口行为一致）。
        /// </summary>
        public double JudgementWindowMs =>
            (currentBeatmap != null && currentBeatmap.Difficulty != null)
                ? GetJudgementWindowMs(currentBeatmap.Difficulty.OverallDifficulty)
                : 250.0;

        /// <summary>
        /// 缓冲期结束，正式开始游戏
        /// </summary>
        private void StartGamePlay()
        {
            if (isPlaying || IsPaused)
                return;

            Debug.Log("缓冲期结束，正式开始游戏！");

            isPlaying = true;
            bufferStartDspTime = 0; // 清除缓冲期开始时间
            UpdatePerformanceClock(AudioSettings.dspTime);

            // 注意: 不重置 nextNoteIndex！缓冲期已正确推进了它。
            // 重置会导致早期生成的音符被重复生成并被误判为 miss。

            // AutoPlay 在缓冲期就启用，让手柄提前移动到首个音符位置
            if (useAutoPlay && autoPlayManager != null)
            {
                autoPlayManager.enabled = true;
            }

            Debug.Log($"游戏正式开始，总音符数: {totalNotes}");
        }

        /// <summary>
        /// 重置游戏状态
        /// </summary>
        private void ResetGameState()
        {
            nextNoteIndex = 0;
            currentMusicTimeMs = 0;
            isPlaying = false;
            isMusicPlaying = false;
            isGameEnded = false;
            IsInOutro = false;
            OutroStartTimeMs = outroEndMs = 0d;
            pauseStartDspTime = 0;
            introSkipped = false;
            performanceClock = default;
            performanceHasFocus = Application.isFocused;
            EtherealEnvironment.Instance?.ResetBeatTiming(this);

            // 倒计时 = 缓冲总时长(2倍准备时间 + spawnOffset)
            countdownTime =
                System.Math.Max(preparationTime * 2.0, 1.0)
                + ((spawnOffsetMs / 1000.0) / speedMultiplier);

            spawnedNotes = 0;
            activeNotes = 0;
        }

        // =========================================================
        //  Phase 3: SoA 扁平化
        // =========================================================

        void InitializeNoteData()
        {
            // 先释放旧数据
            DisposeNoteData();

            if (hitObjects == null || hitObjects.Count == 0)
                return;

            int count = hitObjects.Count;

            // 1. 创建 SoA NativeArray (Allocator.Persistent)
            _noteSpawnTimes = new NativeArray<double>(count, Allocator.Persistent);
            _noteStartTimes = new NativeArray<double>(count, Allocator.Persistent);

            // 2. 填充生成时间与开始时间（主线程访问 OOP 数据）
            for (int i = 0; i < count; i++)
            {
                var obj = hitObjects[i];
                _noteSpawnTimes[i] = obj.StartTime - obj.TimePreempt;
                _noteStartTimes[i] = obj.StartTime;
            }

            _noteDataInitialized = true;
            Debug.Log($"[Phase3] NoteData 初始化完成: {count} 音符");
        }

        void DisposeNoteData()
        {
            if (_noteSpawnTimes.IsCreated)
                _noteSpawnTimes.Dispose();
            if (_noteStartTimes.IsCreated)
                _noteStartTimes.Dispose();
            _noteDataInitialized = false;
        }

        /// <summary>
        /// 暂停游戏
        /// </summary>
        public void PauseGame()
        {
            if (!CanPauseGame)
                return;

            // 输入可能先于 Update 到达，先采样本次暂停所用的谱面时钟。
            UpdateCurrentTime();
            pauseStartDspTime = AudioSettings.dspTime;
            performanceClock.Freeze(pauseStartDspTime);
            isPlaying = false;

            if (musicSource != null && musicSource.isPlaying)
            {
                musicSource.Pause();
            }

            fileSamples?.SetPaused(true);
            // 同步清掉旧射线状态，快速暂停/恢复也不能跨暂停累计判定。
            foreach (var noteObject in activeNoteObjects.Values)
            {
                if (noteObject == null)
                    continue;
                noteObject.GetComponent<NoteController>()?.OnRayExit();
                noteObject.GetComponent<SliderController>()?.OnGamePaused();
                noteObject.GetComponent<SpinnerController>()?.OnGamePaused();
            }
            AudioManager.Instance?.StopAllSliderLoops();
            AudioManager.Instance?.UpdateSpinnerLoop(false, 0f);
            HapticManager.Instance?.PlayContinuous(true, 0f);
            HapticManager.Instance?.PlayContinuous(false, 0f);

            // Auto 模式暂停时：把手柄还给玩家，让玩家能操作暂停菜单
            if (useAutoPlay && autoPlayManager != null)
            {
                autoPlayManager.OnGamePaused();
            }

            Debug.Log("游戏已暂停");
        }

        /// <summary>
        /// 恢复游戏
        /// </summary>
        public void ResumeGame()
        {
            if (!IsPaused)
                return;

            // 谱面和开局缓冲使用同一个暂停时长，恢复后各自从原位置继续。
            double pauseDuration = AudioSettings.dspTime - pauseStartDspTime;
            dspStartTime += pauseDuration;
            gameStartDspTime += pauseDuration;
            if (bufferStartDspTime > 0)
                bufferStartDspTime += pauseDuration;
            pauseStartDspTime = 0;
            isPlaying = bufferStartDspTime <= 0;

            // Auto 模式恢复时：重新接管手柄
            if (useAutoPlay && autoPlayManager != null)
            {
                autoPlayManager.OnGameResumed();
            }

            if (musicSource != null)
                musicSource.UnPause();
            fileSamples?.SetPaused(false);
            UpdatePerformanceClock(AudioSettings.dspTime);

            Debug.Log("游戏已恢复");
        }

        /// <summary>
        /// 重新开始游戏
        /// </summary>
        public void RestartGame()
        {
            StopGame();
            StoryboardRenderer.Instance?.ResetForRetry();
            fileSamples?.Seek(double.NegativeInfinity);

            // Auto 模式重试：重置 AutoPlayManager 状态
            if (useAutoPlay && autoPlayManager != null)
            {
                autoPlayManager.ResetForRetry();
            }

            StartGame();
            Debug.Log("游戏已重新开始");
        }

        /// <summary>
        /// 初始化暂停菜单UI
        /// </summary>
        private void InitializePauseMenu()
        {
            // 优先使用Prefab模式
            if (pauseMenuPrefab != null)
            {
                isUsingPrefab = true;
                Debug.Log("[RhythmGameManager] 使用VR暂停菜单Prefab模式");
                return;
            }

            // 其次使用实例模式
            if (pauseMenuInstance != null)
            {
                isUsingPrefab = false;
                currentPauseMenu = pauseMenuInstance;
                Debug.Log("[RhythmGameManager] 使用场景中的VR暂停菜单实例");
                return;
            }

            // 尝试查找场景中已有的暂停菜单
            var existingPauseMenu = FindFirstObjectByType<VRPauseMenu>();
            if (existingPauseMenu != null)
            {
                isUsingPrefab = false;
                currentPauseMenu = existingPauseMenu;
                Debug.Log("[RhythmGameManager] 找到场景中的VR暂停菜单");
                return;
            }

            Debug.LogWarning(
                "[RhythmGameManager] 未设置暂停菜单Prefab或实例，暂停功能将降级为基本暂停/恢复"
            );
        }

        /// <summary>
        /// 初始化暂停菜单输入
        /// </summary>
        private void InitializePauseInput()
        {
            cancelInputAction = new InputAction("Pause", InputActionType.Button);
            // 绑定实体面键 X/A，避免把仅提供 Select 的 OpenXR 手柄的选择键当成暂停。
            cancelInputAction.AddBinding("<XRController>{LeftHand}/primaryButton");
            cancelInputAction.AddBinding("<XRController>{RightHand}/primaryButton");
            cancelInputAction.AddBinding("<XRController>{LeftHand}/{MenuButton}");
            cancelInputAction.AddBinding("<XRController>{RightHand}/{MenuButton}");
            cancelInputAction.AddBinding("<XRController>{RightHand}/optionsButton");
            // Oculus XR 将左手 Menu 暴露为 start；键盘仍可用 Escape。
            cancelInputAction.AddBinding("<XRController>{LeftHand}/start");
            cancelInputAction.AddBinding("<Keyboard>/escape");
            cancelInputAction.performed += OnCancelAction;
            cancelInputAction.Enable();
            Debug.Log("[RhythmGameManager] 已绑定暂停输入 (X/A、Menu/Options、Escape)");
        }

        /// <summary>
        /// 处理菜单按钮按下
        /// </summary>
        private void OnCancelAction(InputAction.CallbackContext context)
        {
            if (context.phase == InputActionPhase.Performed)
            {
                HandlePauseToggle();
            }
        }

        /// <summary>
        /// 切换暂停状态
        /// </summary>
        private void HandlePauseToggle()
        {
            if (isGameEnded || returningAfterLoadFailure || (!CanPauseGame && !IsPaused))
                return;

            // 使用Prefab模式
            if (isUsingPrefab)
            {
                if (currentPauseMenu != null && currentPauseMenu.IsPaused())
                {
                    // 已在暂停状态：按键等价于点击“继续”按钮，走3秒倒计时流程
                    // （倒计时进行中 RequestContinue 内部会忽略重复按键）
                    currentPauseMenu.RequestContinue();
                }
                else
                {
                    // 复用已隐藏的旧实例，避免每次暂停都 Instantiate 出新菜单造成实例累积
                    if (currentPauseMenu != null)
                    {
                        currentPauseMenu.ShowPauseMenu();
                    }
                    else if (pauseMenuPrefab != null)
                    {
                        GameObject pauseMenuObj = Instantiate(pauseMenuPrefab);
                        // 确保在场景根层级
                        pauseMenuObj.transform.SetParent(null);
                        currentPauseMenu = pauseMenuObj.GetComponent<VRPauseMenu>();
                        if (currentPauseMenu != null)
                        {
                            currentPauseMenu.ShowPauseMenu();
                        }
                        else
                        {
                            PauseGame();
                        }
                    }
                    else
                    {
                        PauseGame();
                    }
                }
            }
            // 使用实例模式
            else if (currentPauseMenu != null)
            {
                if (currentPauseMenu.IsPaused())
                {
                    // 已在暂停状态：与 Prefab 模式一致，走“继续”按钮的倒计时流程
                    currentPauseMenu.RequestContinue();
                }
                else
                {
                    // 显示暂停菜单
                    currentPauseMenu.ShowPauseMenu();
                }
            }
            else
            {
                // 没有暂停菜单时直接切换，开局缓冲与正式演奏共用此入口。
                if (IsPaused)
                    ResumeGame();
                else
                    PauseGame();
            }
        }

        /// <summary>
        /// 加载osu谱面文件
        /// </summary>
        /// <summary>
        /// 加载osu谱面文件
        /// </summary>
        private void LoadBeatmap()
        {
            Debug.Log($"开始加载谱面文件: {osuFileName}");

            // 1. 修正路径：指向 Assets/Songs
            string filePath = System.IO.Path.Combine(BeatmapImporter.SongsDirectory, osuFileName);

            // 检查文件是否存在
            if (!System.IO.File.Exists(filePath))
            {
                Debug.LogError($"谱面文件不存在: {filePath}");
                // 如果没有文件，创建测试数据
                CreateTestBeatmap(new Beatmap());
                return;
            }

            try
            {
                // 使用新的 OsuParser.Parse 静态方法解析整个文件
                currentBeatmap = OsuParser.Parse(filePath);

                // 获取 HitObjects 列表用于游戏逻辑
                hitObjects = currentBeatmap.HitObjects;
                totalNotes = hitObjects.Count;

                // 统计不同类型的音符数量
                int hitCircleCount = 0;
                int sliderCount = 0;
                int spinnerCount = 0;

                // 如果谱面没有定义 ComboColors，则使用默认颜色
                if (currentBeatmap.ComboColors == null || currentBeatmap.ComboColors.Count == 0)
                {
                    currentBeatmap.ComboColors = new List<Color>
                    {
                        new Color(1f, 0.4f, 0.4f), // 红
                        new Color(0.4f, 0.6f, 1f), // 蓝
                        new Color(0.4f, 1f, 0.4f), // 绿
                        new Color(1f, 0.8f, 0.4f), // 黄
                    };
                }
                // 统计音符类型
                foreach (var obj in hitObjects)
                {
                    if (obj is HitCircle)
                        hitCircleCount++;
                    else if (obj is SliderObject)
                        sliderCount++;
                    else if (obj is SpinnerObject)
                        spinnerCount++;
                }
                // 根据谱面中的AR设置计算spawnOffsetMs
                if (currentBeatmap != null && currentBeatmap.Difficulty != null)
                {
                    float baseAR = currentBeatmap.Difficulty.ApproachRate;
                    float modifiedAR =
                        modEffects != null ? modEffects.GetModifiedAR(baseAR) : baseAR;
                    spawnOffsetMs = (float)CalculateTimePreempt(modifiedAR);

                    Debug.Log(
                        $"[AR System] Base AR: {baseAR}, Modified AR: {modifiedAR}, TimePreempt: {spawnOffsetMs}ms"
                    );
                }
                // [新增/核心修复] 2. 立即将 AR 时间应用到所有音符
                // 这样 SpawnNotes 里的 (StartTime - TimePreempt) 才能算出正确的生成时间
                foreach (var obj in hitObjects)
                {
                    obj.TimePreempt = spawnOffsetMs;
                }

                // HR Mod: Y轴镜像翻转
                if (modEffects != null && modEffects.IsHardRock)
                {
                    ApplyHardRockMirror();
                }

                Debug.Log(
                    $"[RhythmGameManager] 谱面加载完成: {currentBeatmap.Metadata.Title} - {currentBeatmap.Metadata.Version}"
                );
                Debug.Log($"  Audio: {currentBeatmap.General.AudioFilename}");
                Debug.Log(
                    $"  CS:{currentBeatmap.Difficulty.CircleSize} AR:{currentBeatmap.Difficulty.ApproachRate}"
                );
                Debug.Log(
                    $"  总音符: {totalNotes} (圈:{hitCircleCount}, 滑:{sliderCount}, 转:{spinnerCount})"
                );

                // Phase 3: SoA 扁平化 + Burst 预计算
                InitializeNoteData();
            }
            catch (InvalidDataException e)
            {
                Debug.LogWarning($"[Load] 无法展开滑条: {e.Message}");
                ReturnToSongSelectionWithToast("ui_slider_invalid");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"解析失败: {e.Message}\n{e.StackTrace}");
                // 出错时回退到测试谱面
                CreateTestBeatmap(new Beatmap());
            }
        }

        /// <summary>
        /// 创建测试谱面数据
        /// </summary>
        private void CreateTestBeatmap(Beatmap beatmap)
        {
            Debug.Log("创建测试谱面数据...");

            beatmap.Metadata.Title = "Test Beatmap";
            beatmap.Metadata.Artist = "Unity Developer";
            beatmap.Metadata.Version = "Debug Difficulty";
            beatmap.Difficulty.ApproachRate = 9;
            currentBeatmap = beatmap;

            // 创建打击圈
            beatmap.HitObjects.Add(new HitCircle(1000, new Vector2(256, 192), true, 0));
            beatmap.HitObjects.Add(new HitCircle(2000, new Vector2(50, 50), false, 0));
            beatmap.HitObjects.Add(new HitCircle(3000, new Vector2(462, 334), false, 0));

            // 创建滑条（简单直线）
            List<Vector2> sliderPoints = new List<Vector2> { Vector2.zero, new Vector2(256, 192) };

            beatmap.HitObjects.Add(
                new SliderObject(
                    startTime: 4000,
                    position: new Vector2(128, 96),
                    curveType: CurveType.Linear, // 补上缺失的曲线类型
                    controlPoints: sliderPoints, // 必须是 List<Vector2>
                    repeatCount: 1,
                    pixelLength: 100,
                    isNewCombo: true, // bool (布尔)
                    comboOffset: 0 // int (整型)
                )
            );

            // 创建转盘
            beatmap.HitObjects.Add(new SpinnerObject(7000, 10000, true));

            hitObjects = new List<HitObject>(beatmap.HitObjects);
            totalNotes = hitObjects.Count;

            // 修复: 解析失败回退到测试谱面时，若上一张谱面已建立 SoA 数组，
            // 旧数组长度与新 hitObjects 不一致，SpawnNotes 的二分搜索会读到脏数据/越界。
            // 重建（内部会先 Dispose 旧数据）保证数组与 hitObjects 严格同步。
            InitializeNoteData();

            Debug.Log($"测试谱面创建完成，共 {totalNotes} 个音符");
        }

        /// <summary>
        /// 生成音符
        /// </summary>
        private void SpawnNotes()
        {
            if (
                (!isPlaying && !isBufferPhase)
                || hitObjects == null
                || nextNoteIndex >= hitObjects.Count
            )
                return;

            // 机制1: 全局基准线与防下穿机制
            if (activeNotes == 0)
            {
                currentRenderBaseline = nextNoteIndex;
            }
            else if (nextNoteIndex - currentRenderBaseline > 80)
            {
                currentRenderBaseline = nextNoteIndex;
            }

            // =========================================================
            //  Phase 3: 极速时间轴扫描 (Binary Search O(log N))
            //  替代 while 线性扫描, 瞬间框定当前帧需要生成的音符索引区间
            // =========================================================

            double currentTime = currentMusicTimeMs;

            // 防御: SoA 数组必须与 hitObjects 严格等长才可信，长度不符时回退到 OOP 数据
            bool useSoA =
                _noteDataInitialized
                && _noteSpawnTimes.IsCreated
                && _noteSpawnTimes.Length == hitObjects.Count;

            // 先找生成上界，再统一处理区间内的过期和有效物件，避免长物件挡住后续漏判。
            int upperBound;
            if (useSoA)
            {
                // 手动二分搜索: 找到第一个 spawnTime > currentTime 的索引
                int lo = nextNoteIndex,
                    hi = hitObjects.Count;
                while (lo < hi)
                {
                    int mid = (lo + hi) >> 1;
                    if (_noteSpawnTimes[mid] <= currentTime)
                        lo = mid + 1;
                    else
                        hi = mid;
                }
                upperBound = lo;
            }
            else
            {
                // Fallback: 线性扫描 (数据未初始化时)
                upperBound = nextNoteIndex;
                while (upperBound < hitObjects.Count)
                {
                    double st =
                        hitObjects[upperBound].StartTime - hitObjects[upperBound].TimePreempt;
                    if (currentTime < st)
                        break;
                    upperBound++;
                }
            }

            // 3. 批量生成就绪音符
            while (nextNoteIndex < upperBound)
            {
                HitObject hitObject = hitObjects[nextNoteIndex];

                double startTime = useSoA ? _noteStartTimes[nextNoteIndex] : hitObject.StartTime;
                // 起点窗口已过时，尚未结束的滑条和转盘仍需进入正常游玩流程。
                if (
                    currentTime > startTime + JudgementWindowMs
                    && currentTime
                        > (hitObject is SliderObject slider ? slider.EndTime : hitObject.EndTime)
                )
                {
                    if (scoreManager != null)
                        scoreManager.RegisterExpired(hitObject);
                }
                else
                {
                    int safeRenderIndex = nextNoteIndex - currentRenderBaseline;
                    SpawnNoteByType(hitObject, safeRenderIndex, nextNoteIndex);
                }

                nextNoteIndex++;
                spawnedNotes++;
            }
        }

        private void SpawnNoteByType(HitObject hitObject, int renderIndex, int noteIndex)
        {
            // 1. 获取对象池管理器
            var poolMgr = NotePoolManager.Instance;
            if (poolMgr == null)
            {
                Debug.LogError("PoolManager 没挂载！");
                return;
            }

            GameObject noteObject = null;

            // 2. 颜色计算
            Color comboColor = Color.white;
            if (
                currentBeatmap != null
                && currentBeatmap.ComboColors != null
                && currentBeatmap.ComboColors.Count > 0
            )
            {
                comboColor = currentBeatmap.ComboColors[
                    hitObject.ComboIndex % currentBeatmap.ComboColors.Count
                ];
            }

            // 3. CS 计算
            float currentCS = GetCurrentCS();

            // 3.5 下一个音符位置
            Vector3? nextNoteWorldPos = null;
            if (noteIndex + 1 < hitObjects.Count)
            {
                nextNoteWorldPos = CoordinateMapper.MapToWorld(hitObjects[noteIndex + 1].Position);
            }

            // 4. 从池中获取对象 & 初始化
            // ------------------------------------------------------
            if (hitObject is HitCircle)
            {
                noteObject = poolMgr.CirclePool.Get();
                // 🛑 【核心修复】如果池子给了个已销毁的坏对象，手动生成一个新的
                if (noteObject == null)
                    noteObject = Instantiate(poolMgr.hitCirclePrefab);

                // 确保它是激活的
                if (!noteObject.activeSelf)
                    noteObject.SetActive(true);

                PatchNoteVisuals(noteObject);
                var controller = noteObject.GetComponent<NoteController>();
                if (controller != null)
                {
                    Vector3 targetPosition = CoordinateMapper.MapToWorld(hitObject.Position);
                    controller.Initialize(
                        hitObject,
                        targetPosition,
                        noteSpeed,
                        currentCS,
                        comboColor,
                        this,
                        poolMgr.CirclePool,
                        renderIndex,
                        nextNoteWorldPos
                    );
                }
            }
            else if (hitObject is SliderObject)
            {
                noteObject = poolMgr.SliderPool.Get();
                // 🛑 【核心修复】
                if (noteObject == null)
                    noteObject = Instantiate(poolMgr.sliderPrefab);

                if (!noteObject.activeSelf)
                    noteObject.SetActive(true);
                var controller = noteObject.GetComponent<SliderController>();

                // 修复: 原代码在 null 检查之前就访问 controller.sharedMaterial，
                // 池中对象缺少 SliderController 时会直接 NRE
                if (controller != null)
                {
                    if (globalGlowMaterial != null)
                    {
                        controller.sharedMaterial = globalGlowMaterial;

                        // 还要确保当前的 MeshRenderer 也换了 (如果是复用对象)
                        PatchMaterial(noteObject);
                    }

                    controller.Initialize(
                        (SliderObject)hitObject,
                        currentCS,
                        comboColor,
                        this,
                        poolMgr.SliderPool,
                        poolMgr.TickPool,
                        renderIndex,
                        nextNoteWorldPos
                    );
                }
            }
            else if (hitObject is SpinnerObject)
            {
                noteObject = poolMgr.SpinnerPool.Get();
                // 🛑 【核心修复】
                if (noteObject == null)
                    noteObject = Instantiate(poolMgr.spinnerPrefab);

                if (!noteObject.activeSelf)
                    noteObject.SetActive(true);

                Vector3 worldCenter = CoordinateMapper.MapToWorld(new Vector2(256, 192));

                noteObject.transform.position = worldCenter;
                float od =
                    (currentBeatmap != null && currentBeatmap.Difficulty != null)
                        ? currentBeatmap.Difficulty.OverallDifficulty
                        : 5f;
                var controller = noteObject.GetComponent<SpinnerController>();
                if (controller != null)
                {
                    controller.Initialize(
                        (SpinnerObject)hitObject,
                        this,
                        poolMgr.SpinnerPool,
                        worldCenter,
                        od
                    );
                }
            }
            else
            {
                return;
            }

            // 5. 设置名称 (方便调试，不再 Instantiate 所以要手动改名)
            if (noteObject != null)
            {
#if UNITY_EDITOR
                noteObject.name = $"{hitObject.GetType().Name}_{hitObject.StartTime}ms"; // 仅编辑器内命名（构建包省掉字符串插值+反射的 GC）
#endif

                // 6. 添加到活动列表
                activeNoteObjects[hitObject] = noteObject;
                activeNotes = activeNoteObjects.Count;
            }
            // 物件的销毁现在完全由 Controller 在 Update/OnHit/OnMiss 中通过 Pool.Release() 接管
        }

        /// <summary>
        /// 清理所有活动音符 (对象池版)
        /// </summary>
        private void ClearAllNotes()
        {
            var poolMgr = NotePoolManager.Instance;

            // 遍历所有当前活动的音符
            foreach (var kvp in activeNoteObjects)
            {
                HitObject hitObject = kvp.Key;
                GameObject obj = kvp.Value;

                if (obj != null && obj.activeInHierarchy)
                {
                    // 根据 HitObject 的类型，归还到正确的池子
                    if (poolMgr != null)
                    {
                        if (hitObject is HitCircle)
                        {
                            poolMgr.CirclePool.Release(obj);
                        }
                        else if (hitObject is SliderObject)
                        {
                            poolMgr.SliderPool.Release(obj);
                        }
                        else if (hitObject is SpinnerObject)
                        {
                            poolMgr.SpinnerPool.Release(obj);
                        }
                        else
                        {
                            // 未知类型，直接 Disable (兜底)
                            obj.SetActive(false);
                        }
                    }
                    else
                    {
                        // 如果池管理器没了（比如退出游戏时），直接销毁
                        Destroy(obj);
                    }
                }
            }

            activeNoteObjects.Clear();
            activeNotes = 0;
        }

        /// <summary>
        /// 获取游戏进度百分比
        /// </summary>
        public float GetProgress()
        {
            if (hitObjects == null || hitObjects.Count == 0)
                return 0f;

            return (float)nextNoteIndex / hitObjects.Count;
        }

        /// <summary>
        /// 当音符被击打时调用
        /// </summary>
        public void OnNoteHit(HitObject hitObject, double timeDiff) =>
            CompleteHitObject(hitObject, timeDiff, true);

        internal void OnSliderCompleted(SliderObject slider, float completion, bool tailHit) =>
            CompleteHitObject(slider, completion, tailHit);

        private void CompleteHitObject(HitObject hitObject, double timeDiff, bool registerHit)
        {
            // TryGetValue 单次哈希查找，替代 ContainsKey + 索引器的双次查找
            if (activeNoteObjects.TryGetValue(hitObject, out GameObject noteObject))
            {
                activeNoteObjects.Remove(hitObject);
                activeNotes = activeNoteObjects.Count;
                // 视觉反馈
                // 1. 确定判定位置 (使用物体位置)
                Vector3 hitPos = noteObject != null ? noteObject.transform.position : Vector3.zero;
                // 2. 确定颜色
                Color comboColor =
                    (
                        currentBeatmap != null
                        && currentBeatmap.ComboColors != null
                        && currentBeatmap.ComboColors.Count > 0
                    )
                        ? currentBeatmap.ComboColors[
                            hitObject.ComboIndex % currentBeatmap.ComboColors.Count
                        ]
                        : Color.white;

                if (scoreManager != null)
                {
                    // 圆圈传入毫秒误差，滑条和转盘传入完成度。
                    int scoreValue =
                        hitObject is SliderObject || hitObject is SpinnerObject
                            ? CalculateScoreFromAccuracy(timeDiff)
                            : JudgementConfig.ScoreFromHitOffset(timeDiff, JudgementWindowMs);
                    if (registerHit)
                        scoreManager.RegisterHit(scoreValue);

                    // HitObjectHit 触发不应依赖 ScoreManager 绑定；判定成功即通知 Storyboard
                    if (scoreValue > 0)
                        StoryboardRenderer.Instance?.NotifyTrigger(
                            "HitObjectHit",
                            currentMusicTimeMs
                        );

                    if (JudgementVisualizer.Instance != null && !(hitObject is SliderObject))
                    {
                        if (
                            currentBeatmap != null
                            && currentBeatmap.ComboColors != null
                            && currentBeatmap.ComboColors.Count > 0
                        )
                        {
                            comboColor = currentBeatmap.ComboColors[
                                hitObject.ComboIndex % currentBeatmap.ComboColors.Count
                            ];
                        }

                        // 显示判定！
                        JudgementVisualizer.Instance.ShowJudgement(hitPos, scoreValue, comboColor);
                    }
                }
#if UNITY_EDITOR
                Debug.Log(
                    hitObject is HitCircle
                        ? $"圆圈误差: {timeDiff:F1}ms"
                        : $"长物件完成度: {timeDiff:F2}"
                );
#endif
            }
        }

        /// <summary>
        /// 当音符错过时调用
        /// </summary>
        public void OnNoteMiss(HitObject hitObject)
        {
            if (activeNoteObjects.TryGetValue(hitObject, out GameObject obj))
            {
                // 1. 移除对象
                activeNoteObjects.Remove(hitObject);
                activeNotes = activeNoteObjects.Count;
                Vector3 missPos = obj != null ? obj.transform.position : Vector3.zero;

                // 2. 只有在这里才通知 ScoreManager 记 Miss
                if (scoreManager != null && !(hitObject is SliderObject))
                {
                    scoreManager.RegisterMiss(300);
                }
                // 3. 显示 Miss 判定
                if (JudgementVisualizer.Instance != null && !(hitObject is SliderObject))
                {
                    JudgementVisualizer.Instance.ShowJudgement(missPos, 0, Color.red);
                }
            }
            else
            {
                // 如果列表里没有，说明已经被打中了(Hit)，或者是重复调用
                // 这种情况下，什么都不做！绝对不能判 Miss！
                Debug.LogWarning("拦截了一次无效的 Miss 判定 (对象已不在活动列表)");
            }
        }

        /// <summary>
        /// 滑条或转盘完成度（1.0 为完美，0.0 为未完成）转为 300/100/50/0。
        /// 实现见 JudgementConfig.ScoreFromAccuracy（独立程序集，带单元测试）。
        /// </summary>
        public static int CalculateScoreFromAccuracy(double accuracy01) =>
            JudgementConfig.ScoreFromAccuracy(accuracy01);

        /// <summary>
        /// 获取格式化时间字符串
        /// </summary>
        public string GetFormattedTime()
        {
            if (countdownTime > 0)
            {
                // 倒计时阶段
                if (countdownTime > 3)
                {
                    return $"准备中... {countdownTime:F1}";
                }
                else
                {
                    return $"{(int)Mathf.Ceil((float)countdownTime)}";
                }
            }
            else if (currentMusicTimeMs < 0)
            {
                // 游戏开始前的负时间
                return $"{currentMusicTimeMs:F0}";
            }
            else
            {
                // 音乐播放中
                int minutes = (int)(currentMusicTimeMs / 60000);
                int seconds = (int)((currentMusicTimeMs % 60000) / 1000);
                int milliseconds = (int)(currentMusicTimeMs % 1000);
                return $"{minutes:00}:{seconds:00}.{milliseconds:000}";
            }
        }

#if UNITY_EDITOR
        /// <summary>
        /// 在编辑器中显示调试按钮和信息
        /// </summary>
        void OnGUI()
        {
            if (!Application.isPlaying)
                return;

            GUILayout.BeginArea(new Rect(10, 10, 350, 500));

            GUILayout.Label("=== 节奏游戏调试 (多类型音符) ===");

            // 显示谱面元数据
            if (currentBeatmap != null && currentBeatmap.Metadata != null)
            {
                GUILayout.Space(5);
                GUILayout.Label($"曲名: {currentBeatmap.Metadata.Title}");
                GUILayout.Label($"艺术家: {currentBeatmap.Metadata.Artist}");
                GUILayout.Label(
                    $"难度: {currentBeatmap.Metadata.Version} (by {currentBeatmap.Metadata.Creator})"
                );
                GUILayout.Label(
                    $"参数: CS:{currentBeatmap.Difficulty.CircleSize} AR:{currentBeatmap.Difficulty.ApproachRate} OD:{currentBeatmap.Difficulty.OverallDifficulty} HP:{currentBeatmap.Difficulty.HPDrainRate}"
                );
                GUILayout.Label(
                    $"BPM点: {currentBeatmap.ControlPoints?.Timing?.Count ?? 0} | 滑条倍率: {currentBeatmap.Difficulty.SliderMultiplier}"
                );
                GUILayout.Space(5);
            }

            GUILayout.Label(
                $"游戏状态: {(isPlaying ? "进行中" : (bufferStartDspTime > 0 ? "准备中" : "未开始"))}"
            );
            GUILayout.Label($"音乐状态: {(isMusicPlaying ? "播放中" : "未播放")}");
            GUILayout.Label($"当前时间: {GetFormattedTime()}");
            GUILayout.Label($"DSP开始时间: {dspStartTime:F3}s");
            GUILayout.Label($"音符: {spawnedNotes}/{totalNotes} 已生成");
            GUILayout.Label($"活动音符: {activeNotes}");
            GUILayout.Label($"进度: {GetProgress():P0}");

            if (countdownTime > 0)
            {
                GUILayout.Label($"倒计时: {countdownTime:F2}s");
            }

            GUILayout.Space(10);

            if (!isPlaying && bufferStartDspTime == 0 && GUILayout.Button("开始游戏 (空格键)"))
            {
                StartGame();
            }

            if (bufferStartDspTime > 0 && !isPlaying && GUILayout.Button("跳过准备"))
            {
                StartGamePlay();
            }

            if (isPlaying && GUILayout.Button("暂停游戏"))
            {
                PauseGame();
            }

            if (!isPlaying && nextNoteIndex > 0 && GUILayout.Button("恢复游戏"))
            {
                ResumeGame();
            }

            if (isPlaying && GUILayout.Button("停止游戏"))
            {
                StopGame();
            }

            GUILayout.Space(10);
            GUILayout.Label("控制说明:");
            GUILayout.Label("• 空格键: 开始游戏");
            GUILayout.Label("• P: 暂停/恢复 (需自行实现)");

            GUILayout.EndArea();
        }
#endif

        /// <summary>
        /// 停止游戏
        /// </summary>
        private void StopGame()
        {
            performanceClock = default;
            isPlaying = false;
            isMusicPlaying = false;
            bufferStartDspTime = 0;
            pauseStartDspTime = 0;

            if (musicSource != null)
            {
                musicSource.Stop();
                musicSource.time = 0; // 显式重置播放位置，确保重试时从头开始
            }

            if (autoPlayManager != null)
            {
                autoPlayManager.enabled = false;
            }

            ClearAllNotes();
            AudioManager.Instance?.StopAllSliderLoops();

            Debug.Log("游戏已停止");
        }

        // 把文件操作留到离开演奏场景或应用转入后台。
        private void SavePlayedSong()
        {
            if (playedBeatmapPath != null && SongHistoryStore.Open().Record(playedBeatmapPath))
                playedBeatmapPath = null;
        }

        private void OnApplicationPause(bool paused)
        {
            performanceApplicationPaused = paused;
            UpdatePerformanceClock(AudioSettings.dspTime);
            if (paused)
                SavePlayedSong();
        }

        private void OnApplicationFocus(bool focused)
        {
            performanceHasFocus = focused;
            RefreshPerformanceClock();
        }

        private void RefreshPerformanceClock() => UpdatePerformanceClock(AudioSettings.dspTime);

        private void UpdatePerformanceClock(double now)
        {
            if (
                (isPlaying || isBufferPhase)
                && !IsPaused
                && !IsInOutro
                && !isGameEnded
                && !useAutoPlay
                && (PlayTimeFocusFeature.HasFocus ?? performanceHasFocus)
                && !performanceApplicationPaused
            )
                performanceClock.Resume(now, introSkipped ? now : dspStartTime);
            else
                performanceClock.Freeze(now);
        }

        // 与判定时钟分开累计 DSP 实秒。倍速影响演奏完成的时刻，无须再乘除倍率。
        private struct PerformanceClock
        {
            private double? scheduledStart;
            private double? segmentStart;
            internal double Seconds { get; private set; }

            internal void Resume(double now, double audioStart)
            {
                if (segmentStart.HasValue)
                    return;

                if (now < audioStart)
                {
                    scheduledStart ??= audioStart;
                    return;
                }

                ReachScheduledStart(now);
                // 主动跳时可在原预约到期前开始，本次只从跳时时刻累计。
                segmentStart ??= now;
                scheduledStart = null;
            }

            internal void ReachScheduledStart(double now)
            {
                // 已交给 PlayScheduled 的音轨在 DSP 到点才进入有效演奏。
                if (!scheduledStart.HasValue || now < scheduledStart.Value)
                    return;

                segmentStart = scheduledStart;
                scheduledStart = null;
            }

            internal void Freeze(double now)
            {
                // 焦点或暂停事件可能在 DSP 到点后的首帧 Update 之前抵达。
                ReachScheduledStart(now);
                scheduledStart = null;
                if (!segmentStart.HasValue)
                    return;

                Seconds += System.Math.Max(0d, now - segmentStart.Value);
                segmentStart = null;
            }
        }

        /// <summary>
        /// 当组件被销毁时清理资源
        /// </summary>
        void OnDestroy()
        {
            PlayTimeFocusFeature.FocusChanged -= RefreshPerformanceClock;
            songRequest?.Dispose();
            songRequest = null;
            SavePlayedSong();
            if (AudioManager.Instance != null && AudioManager.Instance.FileSamples == fileSamples)
                AudioManager.Instance.UnloadBeatmapSamples();
            // Phase 3: 释放 SoA NativeArray
            DisposeNoteData();

            // 隐藏全息幕布并释放 Storyboard 渲染资源
            HolographicScreenManager.Instance?.Hide();
            StoryboardRenderer.Instance?.UnloadAll();

            // 清理Cancel输入动作
            if (cancelInputAction != null)
            {
                cancelInputAction.performed -= OnCancelAction;
                cancelInputAction.Disable();
                cancelInputAction.Dispose();
            }

            ClearAllNotes();

            if (musicSource != null && musicSource != MusicManager.Instance?.GetAudioSource())
                musicSource.Stop();
        }

        /// <summary>
        /// 获取当前音乐时间（毫秒） - 供所有Controller和StoryboardRenderer使用
        /// </summary>
        public double GetCurrentMusicTimeMs()
        {
            // 暂停时冻结在最后有效时间，SB 精灵停在当前帧
            if (pauseStartDspTime > 0)
            {
                return currentMusicTimeMs;
            }

            // 未开始且不在缓冲期
            if (!isPlaying && bufferStartDspTime <= 0)
            {
                return -spawnOffsetMs;
            }

            if (dspStartTime > 0 || introSkipped)
            {
                double currentDspTime = AudioSettings.dspTime;
                return (((currentDspTime - dspStartTime) * 1000.0) * speedMultiplier)
                    - universalOffsetMs
                    - INHERENT_AUDIO_LATENCY_MS;
            }

            return 0;
        }

        public static float CalculateVROsuSize(float cs)
        {
            // 1. 调整 CS 范围：将 osu! 的 CS 范围 (2-7) 映射到 (0-5)
            float adjustedCS = cs - 2f;

            // 2. 标准 osu! 比例换算
            float rawScale = (1.0f - 0.7f * (adjustedCS - 5f) / 5f);

            // 3. VR 物理尺寸补正 (保留你觉得舒服的参数)
            // 基准值 0.11f (11cm) * 1.15 倍
            float baseWorldSize = 0.11f * 1.15f;

            float finalSize = rawScale * baseWorldSize;

            // 4. 照顾 VR 下限
            // 无论 CS 多高，物件直径不能低于 7cm
            return Mathf.Max(finalSize, 0.07f);
        }

        /// <summary>
        /// 材质补丁：强行把物体换成发光材质 (已修复暴力替换导致的白块Bug)
        /// </summary>
        private void PatchMaterial(GameObject obj)
        {
            if (globalGlowMaterial == null || obj == null)
                return;

            // 1. 尝试获取 MeshRenderer (替换滑条本体)
            MeshRenderer mr = obj.GetComponent<MeshRenderer>();
            if (mr != null && mr.sharedMaterial != globalGlowMaterial)
            {
                mr.sharedMaterial = globalGlowMaterial;
            }

            // 2. 不要用 GetComponentsInChildren(true) 暴力替换
            // 因为 SliderBorder 是由代码动态生成的子物体，我们精准查找到它并替换即可，放过 Tick。
            Transform border = obj.transform.Find("SliderBorder");
            if (border != null)
            {
                Renderer borderRenderer = border.GetComponent<Renderer>();
                if (borderRenderer != null)
                    borderRenderer.sharedMaterial = globalGlowMaterial;
            }
        }

        /// <summary>
        /// 精确材质补丁：只替换 Body 和 Overlay，放过缩圈
        /// </summary>
        private void PatchNoteVisuals(GameObject noteRoot)
        {
            if (globalGlowMaterial == null || noteRoot == null)
                return;

            // 1. 尝试查找名为 "Body" 的子物体
            Transform bodyTrans = noteRoot.transform.Find("Body");
            if (bodyTrans != null)
            {
                MeshRenderer mr = bodyTrans.GetComponent<MeshRenderer>();
                if (mr != null)
                    mr.sharedMaterial = globalGlowMaterial;
            }
            else
            {
                // 如果找不到 "Body" 子物体，可能根物体本身就是 Body
                // 检查根物体是否有 Renderer，且不是 Slider (Slider是动态生成的)
                MeshRenderer rootMr = noteRoot.GetComponent<MeshRenderer>();
                if (rootMr != null)
                    rootMr.sharedMaterial = globalGlowMaterial;
            }

            // 2. 尝试查找名为 "Overlay" 的子物体
            Transform overlayTrans = noteRoot.transform.Find("Overlay");
            if (overlayTrans != null)
            {
                MeshRenderer mr = overlayTrans.GetComponent<MeshRenderer>();
                if (mr != null)
                    mr.sharedMaterial = globalGlowMaterial;
            }

            // 3. 缩圈 (ApproachCircle) 和 文字 (Text)
            // 因为我们没去查找它们，所以它们会保持原样！安全！
        }
    }
}
