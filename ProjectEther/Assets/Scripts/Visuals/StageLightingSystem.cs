using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OsuVR
{
    /// <summary>
    /// 为各舞台变体汇总一次环境频谱、谱面时间和本帧实际播放的击打音效。
    /// 默认侧台沿用环境的频谱坐标，显示时接替原点列。
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class StageLightingSystem : MonoBehaviour
    {
        public static StageLightingSystem Instance { get; private set; }

        /// <summary>所有舞台风格共用的只读输入；音乐时间已经包含速度 Mod。</summary>
        public struct StageResponse
        {
            public float Beat,
                Low,
                Mid,
                High,
                HitFlash,
                LevelMultiplier,
                AnimationTime;
            public long BeatIndex;
            internal float KiaiElapsed,
                PlaybackSpeed;
            internal int TimelineRevision;
            internal EtherealEnvironment Spectrum;
            internal float MeasurePhase,
                PhrasePhase,
                BeatSeconds,
                Rest,
                Activity;
            internal Color Accent;
            internal AudioManager.HitFrame Hits;
            internal StageTones Tones;
            internal StageScore Score;
            internal StageScore.Phrase Music;
            internal StageScore.Motion Motion;
            internal float Arrangement;

            // 黑幕淡出时舞台已可见，节拍和击打仍需等到谱面时钟启动。
            internal bool IsOpening;
            internal bool OnStage => InGameplay || IsOpening;
            public bool InGameplay,
                IsPaused,
                IsKiai;
        }

        public StageResponse Response { get; private set; }
        internal AtriumCues Atrium { get; } = new();

        /// <summary>全局舞台风格。BuiltinStage 为照 Beat Saber 做的极简舞台（平台 + 背墙 + 灯条），
        /// 其余三个为可插拔风格变体，复用同一套程序化几何与辉光材质。</summary>
        /// <summary>灯光模式。参考 Beat Saber 的 MenuLightsPreset / LightColorGroupEffect / OneTimeLightColorEffect 那一族：
        /// 常亮、呼吸、整场脉冲、左右交替、以及 Kiai 才爆发的两段式。</summary>
        public enum LightingPattern
        {
            Steady,
            Breathe,
            Pulse,
            Alternate,
            KiaiBurst,
            Reactive, // 游戏内默认：AudioLink 频谱 + BPM 节拍 + Kiai 三层叠加
        }

        public enum StageStyle
        {
            BuiltinStage,
            NeonPillars,
            LaserFan,
            ClubGrid,
        }

        [Header("开关")]
        public bool enableStage = true;

        [Header("灯光模式")]
        public LightingPattern pattern = LightingPattern.Reactive;

        [Header("风格")]
        public StageStyle style = StageStyle.ClubGrid;

        [Header("舞台尺寸")]
        [Tooltip("远处灯环的分段数")]
        [Range(0, 32)]
        public int stripCount = 10;

        [Tooltip("左右暗色建筑体块的偏移距离")]
        public float platformRadius = 18f;

        [Tooltip("远处灯环半径（BS 里在 150m 外）")]
        public float wallRadius = 55f;

        [Tooltip("背后灯柱高度（BS 的 BoxLight 是 50m）")]
        public float wallHeight = 45f;
        public float lightWidth = 0.16f;

        [Header("节拍")]
        [Tooltip("没有外部推送时按这个 BPM 自己跑脉冲")]
        public float bpm = 128f;

        [Tooltip("脉冲衰减时间常数，越小越干脆")]
        public float pulseDecay = 0.22f;

        [Tooltip("勾上后只认 SetBeat() 推来的值（游戏侧驱动）")]
        public bool externalBeat = false;

        [Header("融合")]
        [Tooltip("颜色跟随 EtherealEnvironment 当前的背景色（只读它的公有字段，不改它）")]
        public bool followEnvironmentColors = true;

        [Tooltip("把背景色提亮成灯光色的倍率")]
        public float environmentColorBoost = 2.4f;

        [Header("模式")]
        [Tooltip("菜单/结算：柔和常亮，不做节拍闪")]
        public bool steadyOutsideGameplay = true;

        [Tooltip("常亮时的亮度")]
        [Range(0f, 2f)]
        public float steadyIntensity = 0.55f;

        [Header("游玩响应（AudioLink / 节拍）")]
        [Tooltip("游玩时按 AudioLink 频段驱动灯光")]
        public bool audioLinkReactive = true;

        [Range(0f, 3f)]
        public float spectrumResponse = 1.4f;

        [Tooltip("瞬态增益：声音突然变响时额外提亮，让画面更跟手")]
        [Range(0f, 4f)]
        public float spectrumTransient = 2.2f;

        [Tooltip("低/中/高频段索引（EtherealEnvironment 有 8 段）")]
        public int lowBand = 0;
        public int midBand = 3;
        public int highBand = 5;

        [Range(0f, 1f)]
        public float beatResponse = 0.35f;

        [Range(1f, 2f)]
        public float kiaiBoost = 1.5f;

        [Header("osu 手感反馈（很小）")]
        [Tooltip("连击变化时给灯柱/车道线一点点亮，不进入读谱区")]
        [Range(0f, 1f)]
        public float hitFlashGain = 0.45f;
        public float hitFlashDecay = 7f;

        [Header("灯光事件（对应 Beat Saber 的 On/Off/Flash/Fade/Transition/Strobe）")]
        [Tooltip("颜色切换的平滑速度，越小越像 Fade 事件")]
        [Range(0.5f, 12f)]
        public float colorFadeSpeed = 3f;

        [Tooltip("Kiai 段的频闪频率（Hz），0 = 不闪")]
        [Range(0f, 12f)]
        public float strobeHz = 3.5f;

        [Tooltip("频闪深度 0~1")]
        [Range(0f, 1f)]
        public float strobeDepth = 0.22f;

        [Header("灯光")]
        [ColorUsage(false, true)]
        public Color colorA = new Color(0.18f, 0.85f, 1.15f);

        [ColorUsage(false, true)]
        public Color colorB = new Color(1.05f, 0.28f, 0.78f);

        [Range(0f, 2f)]
        public float intensity = 0.5f;

        EnvironmentLightRig _rig;
        GameObject _styleRoot;
        bool _built;
        float _externalBeat;
        bool _externalKiai;
        float _hitFlash;
        int _lastCombo = -1;
        long _lastScore = -1;
        float _spectrumLevel;
        float _lowLevel;
        float _prevSpectrum;
        float _specTransient;
        Color _fadeA = Color.white;
        Color _fadeB = Color.white;
        bool _fadeInit;
        RhythmGameManager _gameManager;
        ScoreManager _lastScoreManager;
        Beatmap _lastBeatmap;
        private StageScore score;
        private AudioClip analyzedClip;
        private float musicBlend;
        double _lastMusicTime;
        bool _hasHitSample;

        /// <summary>由游戏侧推节拍（0~1），配合 externalBeat 使用。</summary>
        public void SetBeat(float value)
        {
            _externalBeat = Mathf.Clamp01(value);
        }

        /// <summary>由游戏侧推 Kiai 状态。</summary>
        public void SetKiai(bool active)
        {
            _externalKiai = active;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void AutoInitialize()
        {
            if (Instance != null)
                return;

            GameObject go = new GameObject("[StageLighting]");
            go.AddComponent<StageLightingSystem>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.activeSceneChanged += Atrium.Enter;
            Atrium.Enter(default, SceneManager.GetActiveScene());
            BindGameManager();

            BuildRig();
        }

        private void OnDisable() => ReleaseScore();

        private void ReleaseScore()
        {
            score?.Dispose();
            score = null;
            analyzedClip = null;
            musicBlend = 0f;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.activeSceneChanged -= Atrium.Enter;
            if (_rig != null)
            {
                _rig.Dispose();
                _rig = null;
            }

            if (_styleRoot != null)
            {
                Destroy(_styleRoot);
                _styleRoot = null;
            }

            _built = false;

            if (Instance == this)
                Instance = null;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            BindGameManager();
        }

        void BindGameManager()
        {
            // 仅在场景装载时查找；实际计分组件可在该管理器的 Start 中稍后接线。
            _gameManager = FindFirstObjectByType<RhythmGameManager>();
            ReleaseScore();
            _hasHitSample = false;
            _hitFlash = 0f;
            _prevSpectrum = 0f;
            _specTransient = 0f;
            Response = default;
        }

        static long GetBeatIndex(
            Beatmap map,
            double musicTimeMs,
            out float measurePhase,
            out float phrasePhase,
            out float beatSeconds
        )
        {
            measurePhase = 0f;
            phrasePhase = 0f;
            beatSeconds = .5f;
            var timing = map?.ControlPoints?.Timing;
            if (timing == null || timing.Count == 0)
                return 0;

            int low = 0;
            int high = timing.Count - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (timing[middle].Time <= musicTimeMs + 1e-6)
                    low = middle;
                else
                    high = middle - 1;
            }
            var point = timing[low];
            if (
                point.MsPerBeat < .001
                || double.IsNaN(point.MsPerBeat)
                || double.IsInfinity(point.MsPerBeat)
            )
                return 0;
            // 红线切换后重新计拍；直接求目标位置，不在跳过前奏或 Retry 时补发旧拍。
            double offset = musicTimeMs - point.Time;
            double beat = Math.Abs(offset) < 1e-6 ? 0 : offset / point.MsPerBeat;
            double bars = beat / Math.Max(1, point.TimeSignature);
            measurePhase = (float)(bars - Math.Floor(bars));
            // 快歌用四小节，慢歌用两小节，让底光在数秒内完整地起落一次。
            double phrases =
                bars / (point.MsPerBeat * Math.Max(1, point.TimeSignature) < 1550d ? 4d : 2d);
            phrasePhase = (float)(phrases - Math.Floor(phrases));
            beatSeconds = Mathf.Clamp((float)(point.MsPerBeat * .001), .18f, 1.5f);
            return (long)Math.Floor(beat);
        }

        // 提前看一个短乐句，只数起点；手密的段落自动让出中央对比度。
        private static int CountBefore(List<HitObject> notes, double time)
        {
            int lo = 0,
                hi = notes.Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (notes[mid].StartTime < time)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            return lo;
        }

        private static void ReadPhrase(Beatmap map, double time, ref StageResponse r)
        {
            r.Accent = Color.white;
            if (map == null || !r.OnStage)
                return;
            r.BeatIndex = GetBeatIndex(
                map,
                time,
                out r.MeasurePhase,
                out r.PhrasePhase,
                out r.BeatSeconds
            );
            var rest = BreakOverlayController.FindBreak(map.Events?.Breaks, time);
            if (rest != null)
            {
                float inside = (float)Math.Min(time - rest.StartTime, rest.EndTime - time);
                r.Rest = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(inside / 420f));
            }
            var notes = map.HitObjects;
            if (notes == null || notes.Count == 0)
                return;
            double window = Mathf.Clamp(r.BeatSeconds * 3000f, 900f, 2000f);
            int first = CountBefore(notes, time - window * .25);
            int count = CountBefore(notes, time + window * .75) - first;
            r.Activity = Mathf.InverseLerp(2f, 8f, (float)(count * 1000d / window));
            if (map.ComboColors?.Count > 0)
            {
                var note = notes[Math.Min(first, notes.Count - 1)];
                int index = Math.Max(0, note.ComboIndex) % map.ComboColors.Count;
                r.Accent = map.ComboColors[index];
            }
        }

        private void PrepareScore(EtherealEnvironment env)
        {
            if (
                style != StageStyle.ClubGrid
                || !enableStage
                || _gameManager == null
                || env == null
                || env.CurrentPhase != EtherealEnvironment.GamePhase.Playing
            )
            {
                if (score != null)
                    ReleaseScore();
                return;
            }

            var profile = StageProfile.Current;
            var clip = _gameManager.musicClip;
            if (!profile.Active || !clip || _gameManager.isGameEnded)
            {
                // 本曲已完成的编排只占托管内存，关闭后可直接复用。未读完的频谱缓冲立即释放。
                if (
                    score != null
                    && (!score.Ready || !clip || clip != analyzedClip || _gameManager.isGameEnded)
                )
                    ReleaseScore();
                return;
            }
            if (_gameManager.IsPaused)
                return;
            if (analyzedClip != clip)
            {
                ReleaseScore();
                analyzedClip = clip;
                score = new StageScore(clip);
            }
            if (!score.Ready)
            {
                score.Advance(
                    _gameManager.isBufferPhase
                        ? (profile.Standalone ? 6 : 12)
                        : (profile.Standalone ? 2 : 5)
                );
                return;
            }
            musicBlend = Mathf.MoveTowards(musicBlend, 1f, Time.unscaledDeltaTime * 1.2f);
        }

        void SampleResponse(EtherealEnvironment env)
        {
            bool inGameScene =
                env != null
                && env.CurrentPhase == EtherealEnvironment.GamePhase.Playing
                && _gameManager != null
                && !_gameManager.isGameEnded;
            bool concert =
                inGameScene && style == StageStyle.ClubGrid && StageProfile.Current.Active;
            // 演出收尾时记下最后一帧的双侧舞台色，留给结算远景。
            if (
                Response.InGameplay
                && _gameManager != null
                && _gameManager.isGameEnded
                && enableStage
                && _built
                && style == StageStyle.ClubGrid
            )
                Atrium.Carry(Response.Tones);
            double musicTime = _gameManager != null ? _gameManager.currentMusicTimeMs : 0d;
            // 缓冲末段已经出声，isPlaying 要等首批缩圈的预留时间结束才置位。
            bool inGameplay =
                inGameScene
                && (
                    _gameManager.isPlaying
                    || _gameManager.IsPaused
                    || (concert && _gameManager.isBufferPhase && musicTime > 0d)
                );
            bool opening = concert && !inGameplay;
            // 加载、静音预热与预约倒计时共用第零拍的姿态，避免时钟重置时灯头跳转。
            if (opening)
                musicTime = 0d;
            bool paused = inGameplay && _gameManager.IsPaused;
            var map = _gameManager != null ? _gameManager.GetCurrentBeatmap() : null;
            var scoreManager = _gameManager != null ? _gameManager.scoreManager : null;
            int combo = scoreManager != null ? scoreManager.GetCurrentCombo() : 0;
            long points = scoreManager != null ? scoreManager.GetCurrentScore() : 0;
            bool reset =
                !_hasHitSample
                || !inGameplay
                || !Response.InGameplay
                || Response.IsPaused
                || map != _lastBeatmap
                || scoreManager != _lastScoreManager
                || musicTime < _lastMusicTime;

            if (paused && Response.InGameplay && map == _lastBeatmap)
            {
                var frozen = Response;
                frozen.IsPaused = true;
                frozen.HitFlash = 0f;
                frozen.Hits = default;
                Response = frozen;
                _hitFlash = 0f;
            }
            else
            {
                if (reset || paused)
                    _hitFlash = 0f;
                else if (points > _lastScore)
                    _hitFlash = 1f;
                else if (_lastCombo > 0 && combo < _lastCombo)
                    _hitFlash = 0.55f;
                else
                    _hitFlash = Mathf.Max(
                        0f,
                        _hitFlash - Time.unscaledDeltaTime * Mathf.Max(0.5f, hitFlashDecay)
                    );

                bool reactive = inGameplay || !steadyOutsideGameplay;
                bool kiai =
                    reactive && (externalBeat ? _externalKiai : env != null && env.IsKiaiActive);
                float beat = 0f;
                if (reactive)
                {
                    if (externalBeat)
                        beat = _externalBeat;
                    else if (env != null)
                        beat = env.StageBeatPulse;
                    else
                    {
                        float sinceBeat = Time.realtimeSinceStartup % (60f / Mathf.Max(1f, bpm));
                        beat = Mathf.Exp(-sinceBeat / Mathf.Max(0.01f, pulseDecay));
                    }
                }
                var sample = new StageResponse
                {
                    Beat = Mathf.Clamp01(beat),
                    Low =
                        reactive && audioLinkReactive && env != null
                            ? env.GetSpectrumBand(lowBand)
                            : 0f,
                    Mid =
                        reactive && audioLinkReactive && env != null
                            ? env.GetSpectrumBand(midBand)
                            : 0f,
                    High =
                        reactive && audioLinkReactive && env != null
                            ? env.GetSpectrumBand(highBand)
                            : 0f,
                    AnimationTime =
                        inGameplay || opening
                            ? (float)(musicTime / 1000d)
                            : Time.realtimeSinceStartup,
                    InGameplay = inGameplay,
                    IsOpening = opening,
                    IsPaused = paused,
                    IsKiai = kiai,
                    KiaiElapsed = kiai && env != null ? env.KiaiElapsed : 0f,
                    PlaybackSpeed = inGameplay ? _gameManager.PlaybackSpeed : 1f,
                    TimelineRevision = env != null ? env.TimelineRevision : 0,
                    Tones = env != null ? env.Tones : default,
                    Spectrum = reactive && audioLinkReactive ? env : null,
                    HitFlash = _hitFlash * hitFlashGain,
                    Hits =
                        inGameplay && !paused && AudioManager.Instance != null
                            ? AudioManager.Instance.CurrentHits
                            : default,
                    LevelMultiplier =
                        !reactive ? steadyIntensity
                        : kiai ? kiaiBoost
                        : 1f,
                };
                ReadPhrase(map, musicTime, ref sample);
                if (concert)
                {
                    if (inGameplay)
                        sample.Motion = StageScore.Gesture(map, musicTime);
                    if (
                        score != null
                        && score.Ready
                        && musicBlend > 0f
                        && analyzedClip == _gameManager.musicClip
                    )
                    {
                        sample.Score = score;
                        sample.Arrangement = musicBlend;
                        sample.Music = score.At(musicTime);
                    }
                }
                Response = sample;
            }

            _lowLevel = Response.Low;
            float spectrum =
                (Response.Low * 0.55f + Response.Mid * 0.30f + Response.High * 0.15f)
                * spectrumResponse;
            _specTransient =
                reset || paused ? 0f : Mathf.Max(0f, spectrum - _prevSpectrum) * spectrumTransient;
            _spectrumLevel = Mathf.Clamp(spectrum, 0f, 2f);
            _prevSpectrum = spectrum;
            _lastScore = points;
            _lastCombo = combo;
            _lastBeatmap = map;
            _lastScoreManager = scoreManager;
            _lastMusicTime = musicTime;
            _hasHitSample = inGameplay;
        }

        /// <summary>
        /// 是否处于结算黑幕转场期间，并返回已钳制的 Curtain 进度；仅在 isGameEnded 且转场进行中为 true。
        /// </summary>
        internal bool TryGetOutroCurtain(out float curtain)
        {
            curtain = 0f;
            if (_gameManager == null || !_gameManager.isGameEnded)
                return false;
            var transition = VRSceneTransitionManager.Instance;
            if (transition == null || !transition.IsTransitioning)
                return false;
            curtain = Mathf.Clamp01(transition.Curtain);
            return true;
        }

        /// <summary>运行时切换舞台风格（会重建几何）。</summary>
        public void SetStyle(StageStyle newStyle)
        {
            style = newStyle;
            Rebuild();
        }

        /// <summary>按当前参数重建舞台。</summary>
        public void Rebuild()
        {
            if (_rig != null)
            {
                _rig.Dispose();
                _rig = null;
            }
            if (_styleRoot != null)
            {
                Destroy(_styleRoot);
                _styleRoot = null;
            }
            _built = false;
            BuildRig();
        }

        void BuildRig()
        {
            if (!enableStage)
                return;

            if (_rig == null)
                _rig = new EnvironmentLightRig();

            if (style == StageStyle.BuiltinStage)
            {
                _rig.Build(
                    transform,
                    stripCount,
                    platformRadius,
                    wallHeight,
                    wallRadius,
                    lightWidth,
                    colorA,
                    colorB
                );
                _built = true;
                return;
            }

            // 可插拔风格：一个节拍驱动器 + 一个变体，几何与材质复用同一套工具
            GameObject go = new GameObject("Style_" + style);
            go.transform.SetParent(transform, false);
            _styleRoot = go;

            StageBeatDriver driver = go.AddComponent<StageBeatDriver>();
            driver.useEnvironmentBeat = true;
            driver.animateInEditor = false;

            StageVariantBase variant = null;
            switch (style)
            {
                case StageStyle.NeonPillars:
                    variant = go.AddComponent<NeonPillarStage>();
                    break;
                case StageStyle.LaserFan:
                    variant = go.AddComponent<LaserFanStage>();
                    break;
                case StageStyle.ClubGrid:
                    variant = go.AddComponent<ClubGridStage>();
                    break;
            }

            if (variant != null)
            {
                variant.glowScale = Mathf.Max(0.5f, intensity * 1.5f);
                variant.showPlatform = false;
                variant.showHorizonGlow = false;
            }

            _built = true;
        }

        void Update()
        {
            EtherealEnvironment env = EtherealEnvironment.Instance;
            PrepareScore(env);
            SampleResponse(env);
            if (!_built)
            {
                if (enableStage)
                    BuildRig();
                return;
            }

            if (style != StageStyle.BuiltinStage)
                return; // 变体在本帧稍后读取同一份输入。

            float beat = Response.Beat;
            bool kiai = Response.IsKiai;
            float level =
                steadyOutsideGameplay && !Response.InGameplay
                    ? steadyIntensity
                    : (intensity * (0.75f + _spectrumLevel) + beat * beatResponse)
                        * Response.LevelMultiplier;

            // ---- 按模式算出四路亮度 ----
            float t = Response.AnimationTime;
            long beatIndex = Response.BeatIndex;
            bool oddBeat = beatIndex % 2 == 1;
            float baseLevel = Mathf.Max(0f, level);
            float breathe = 0.85f + Mathf.Sin(t * 0.55f) * 0.15f;

            float lightLevel;
            float haloLevel;
            float groupALevel;
            float groupBLevel;

            switch (pattern)
            {
                case LightingPattern.Steady:
                    lightLevel = baseLevel;
                    haloLevel = baseLevel * 0.12f;
                    groupALevel = baseLevel * 0.7f;
                    groupBLevel = baseLevel * 0.7f;
                    break;

                case LightingPattern.Breathe:
                    lightLevel = baseLevel * breathe;
                    haloLevel = baseLevel * 0.12f * breathe;
                    groupALevel = baseLevel * 0.7f * breathe;
                    groupBLevel = baseLevel * 0.7f * breathe;
                    break;

                case LightingPattern.Pulse:
                    lightLevel = baseLevel * (1f + beat * 0.5f);
                    haloLevel = baseLevel * (0.12f + beat * 0.06f);
                    groupALevel = baseLevel * (0.7f + beat * 0.6f);
                    groupBLevel = baseLevel * (0.7f + beat * 0.6f);
                    break;

                case LightingPattern.Alternate:
                    lightLevel = baseLevel * (1f + beat * 0.25f);
                    haloLevel = baseLevel * 0.12f;
                    groupALevel = baseLevel * (0.5f + (oddBeat ? beat * 0.9f : 0f));
                    groupBLevel = baseLevel * (0.5f + (oddBeat ? 0f : beat * 0.9f));
                    break;

                case LightingPattern.Reactive:
                {
                    // AudioLink 频谱打底（画面随低频起伏），BPM 只做轻微推波，Kiai 整体抬升
                    float spec = _spectrumLevel + _specTransient; // 频谱 + 瞬态：AudioLink 是主驱动
                    float specSlow = spec * 0.75f + _lowLevel * 0.45f;
                    float kiaiLift = 1f; // 共享输入已应用一次 Kiai 增益。

                    // 三重叠加：AudioLink(主) + BPM(轻推) + 判定(在下方 judgeBoost 里加)
                    lightLevel = baseLevel * (0.46f + specSlow * 0.95f + beat * 0.05f) * kiaiLift;
                    haloLevel = baseLevel * (0.05f + specSlow * 0.16f) * kiaiLift;
                    groupALevel =
                        baseLevel
                        * (0.34f + specSlow * 1.0f + (oddBeat ? beat * 0.06f : 0f))
                        * kiaiLift;
                    groupBLevel =
                        baseLevel
                        * (0.34f + specSlow * 1.0f + (oddBeat ? 0f : beat * 0.06f))
                        * kiaiLift;
                    break;
                }

                default: // KiaiBurst
                    bool burst = kiai;
                    lightLevel = baseLevel * (burst ? 1.5f : 0.85f);
                    haloLevel = baseLevel * (burst ? 0.2f : 0.1f);
                    groupALevel = baseLevel * (burst ? 1.4f + beat * 0.5f : 0.55f);
                    groupBLevel = baseLevel * (burst ? 1.4f + beat * 0.5f : 0.55f);
                    break;
            }

            // Strobe 事件：只在 Kiai 段生效，幅度很小
            if (kiai && strobeHz > 0.01f && strobeDepth > 0.001f)
            {
                float strobe = 1f + Mathf.Sin(t * strobeHz * Mathf.PI * 2f) * strobeDepth;
                lightLevel *= strobe;
                groupALevel *= strobe;
                groupBLevel *= strobe;
            }

            // 命中反馈只加在灯柱/车道线与两组灯上，幅度很小
            // BPM 闪 + 判定闪叠加（判定的权重更低，整体不刺眼）
            float judgeBoost = _hitFlash * hitFlashGain;
            lightLevel += judgeBoost * (0.10f + beat * 0.04f);
            groupALevel += judgeBoost * (0.07f + beat * 0.03f);
            groupBLevel += judgeBoost * (0.07f + beat * 0.03f);

            Color useA = colorA;
            Color useB = colorB;
            if (followEnvironmentColors)
            {
                if (env != null)
                {
                    // 直接取环境当前阶段的背景色做灯色，保证同一套色相
                    string sceneName = UnityEngine
                        .SceneManagement.SceneManager.GetActiveScene()
                        .name;
                    Color bg = env.menuBackgroundColor;
                    if (sceneName.Contains("Game"))
                        bg = env.gameBackgroundColor;
                    else if (sceneName.Contains("Result"))
                        bg = env.resultBackgroundColor;

                    useA = Color.Lerp(bg * environmentColorBoost, colorA, 0.45f);
                    useB = Color.Lerp(bg * environmentColorBoost, colorB, 0.65f);
                }
            }

            // Fade 事件：颜色平滑过渡（第一帧直接对齐，避免从白色渐变）
            if (!_fadeInit)
            {
                _fadeA = useA;
                _fadeB = useB;
                _fadeInit = true;
            }
            else
            {
                float k = 1f - Mathf.Exp(-colorFadeSpeed * Time.unscaledDeltaTime);
                _fadeA = Color.Lerp(_fadeA, useA, k);
                _fadeB = Color.Lerp(_fadeB, useB, k);
            }

            _rig.Apply(lightLevel, haloLevel, groupALevel, groupBLevel, _fadeA, _fadeB);
        }
    }
}
