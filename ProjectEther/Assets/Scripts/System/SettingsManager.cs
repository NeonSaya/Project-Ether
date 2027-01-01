using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace OsuVR
{
    public class SettingsManager : MonoBehaviour
    {
        public static SettingsManager Instance { get; private set; }

        [Header("Settings Asset")]
        [SerializeField]
        private GameSettings settings;

        [Header("Audio Mixer")]
        [SerializeField]
        private AudioMixer audioMixer;

        public GameSettings Settings => settings;

        // 高与超高共享 High Fidelity 管线，AA、渲染比例和粒子密度仍由四档预设决定。
        private static readonly int[] UNITY_QUALITY_LEVELS = { 0, 1, 2, 2 };
        private const int RendererWithoutSsao = 1;
        private readonly Dictionary<int, RenderPipelineAsset> originalPipelines = new();
        private readonly Dictionary<int, UniversalRenderPipelineAsset> runtimePipelines = new();
        private int initialQualityLevel;
        private UniversalRenderPipelineAsset concertPipeline;
        private UniversalAdditionalCameraData desktopGameCamera;

        private const string PREF_KEY_AUDIO_OFFSET = "Settings_AudioOffset";
        private const string PREF_KEY_MASTER_VOLUME = "Settings_MasterVolume";
        private const string PREF_KEY_MUSIC_VOLUME = "Settings_MusicVolume";
        private const string PREF_KEY_SFX_VOLUME = "Settings_SFXVolume";
        private const string PREF_KEY_QUALITY_LEVEL = "Settings_QualityLevel";
        private const string PREF_KEY_VSYNC = "Settings_VSync";
        private const string PREF_KEY_SHOW_FPS = "Settings_ShowFps";
        private const string PREF_KEY_AA = "Settings_AA";
        private const string PREF_KEY_PARTICLE_DENSITY = "Settings_ParticleDensity";
        private const string PREF_KEY_RENDER_SCALE = "Settings_RenderScale";
        private const string PREF_KEY_HAPTICS = "Settings_Haptics";
        private const string PREF_KEY_HAPTIC_INTENSITY = "Settings_HapticIntensity";
        private const string PREF_KEY_HEIGHT_OFFSET = "Settings_HeightOffset";
        private const string PREF_KEY_LEFT_CTRL_Z = "Settings_LeftCtrlZ";
        private const string PREF_KEY_RIGHT_CTRL_Z = "Settings_RightCtrlZ";
        private const string PREF_KEY_LEFT_CTRL_Y = "Settings_LeftCtrlY";
        private const string PREF_KEY_RIGHT_CTRL_Y = "Settings_RightCtrlY";
        private const string PREF_KEY_CTRL_ROT = "Settings_CtrlRot";
        private const string PREF_KEY_SHOW_ACCURACY = "Settings_ShowAccuracy";
        private const string PREF_KEY_DISPLAY_ORIGINAL_LANG = "Settings_DisplayOriginalLang";
        private const string PREF_KEY_ENABLE_STORYBOARD = "Settings_EnableStoryboard";
        private const string PREF_KEY_ENABLE_SB_PLAYBACK = "Settings_EnableSBPlayback";
        private const string PREF_KEY_SB_SCREEN_DISTANCE = "Settings_SBScreenDistance";
        private const string PREF_KEY_SB_SCREEN_ALPHA = "Settings_SBScreenAlpha";
        private const string StageKey = "Settings_DynamicStage";
        private const string SceneryKey = "Settings_StageScenery";
        private const string ReflectionsKey = "Settings_StageReflections";
        private const string StageParticlesKey = "Settings_StageParticles";
        private const string SoftLightingKey = "Settings_SoftStageLighting";

        // =========================================================
        // 跨平台画质预设
        // =========================================================

        public struct GraphicsPreset
        {
            public int quality;
            public int aa;
            public float renderScale;
            public float particleDensity;

            public GraphicsPreset(int quality, int aa, float renderScale, float particleDensity)
            {
                this.quality = quality;
                this.aa = aa;
                this.renderScale = renderScale;
                this.particleDensity = particleDensity;
            }

            internal void CopyTo(GameSettings target)
            {
                target.qualityLevel = quality;
                target.antiAliasing = aa;
                target.renderScale = renderScale;
                target.particleDensity = particleDensity;
            }
        }

        /// <summary>
        /// PC VR 预设。切档后仍可单独调整抗锯齿、渲染比例和粒子密度。
        /// </summary>
        private static readonly GraphicsPreset[] PC_PRESETS =
        {
            new GraphicsPreset(0, 0, 0.80f, 0.50f), // 低画质
            new GraphicsPreset(1, 4, 0.90f, 0.80f), // 中画质（首次运行）
            new GraphicsPreset(2, 4, 1.00f, 1.00f), // 高画质
            new GraphicsPreset(3, 8, 1.00f, 1.00f), // 超高画质
        };

        /// <summary>
        /// 一体机共用四档。PICO 4 Ultra 实测 57%～59%、66%～69% 和 74% 会提交超出眼纹理宽度的区域。
        /// </summary>
        private static readonly GraphicsPreset[] STANDALONE_PRESETS =
        {
            new GraphicsPreset(0, 2, 0.50f, 0.25f), // 低画质
            new GraphicsPreset(1, 2, 0.60f, 0.38f), // 中画质（首次运行与重置）
            new GraphicsPreset(2, 4, 0.65f, 0.51f), // 高画质
            new GraphicsPreset(3, 4, 0.75f, 0.64f), // 超高画质
        };

        private static GraphicsPreset[] PresetsFor(RuntimePlatform platform) =>
            platform == RuntimePlatform.Android ? STANDALONE_PRESETS : PC_PRESETS;

        public GraphicsPreset[] GetPlatformPresets() => PresetsFor(Application.platform);

        // 一体机只提供档位选择。旧存档里的独立参数可能来自重置时写入的桌面默认值。
        private static GraphicsPreset LoadGraphicsPreset(RuntimePlatform platform, int level)
        {
            var presets = PresetsFor(platform);
            var preset = presets[Mathf.Clamp(level, 0, presets.Length - 1)];
            if (platform != RuntimePlatform.Android && PlayerPrefs.HasKey(PREF_KEY_QUALITY_LEVEL))
            {
                preset.aa = PlayerPrefs.GetInt(PREF_KEY_AA, 4);
                preset.renderScale = PlayerPrefs.GetFloat(PREF_KEY_RENDER_SCALE, 1.0f);
                preset.particleDensity = PlayerPrefs.GetFloat(PREF_KEY_PARTICLE_DENSITY, 1.0f);
            }
            return preset;
        }

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                initialQualityLevel = QualitySettings.GetQualityLevel();
                SceneManager.sceneLoaded += OnSceneLoaded;
                InitializeSettings();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void InitializeSettings()
        {
            // 运行时设置不直接写回 Inspector 引用的源资产。
            settings =
                settings != null
                    ? settings.Clone()
                    : ScriptableObject.CreateInstance<GameSettings>();

            LoadSettings();
            ApplyAllSettings();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 场景内消费者已完成 Awake，补上启动时尚未存在的音频、震动与环境组件。
            ApplyAllSettings();
        }

        private void OnDestroy()
        {
            if (Instance != this)
                return;

            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (desktopGameCamera != null)
                desktopGameCamera.SetRenderer(-1);
            int currentQuality = QualitySettings.GetQualityLevel();
            foreach (var pair in runtimePipelines)
            {
                var current = QualitySettings.GetRenderPipelineAssetAt(pair.Key);
                if (current == pair.Value || (concertPipeline && current == concertPipeline))
                {
                    QualitySettings.SetQualityLevel(pair.Key, false);
                    QualitySettings.renderPipeline = originalPipelines[pair.Key];
                }
                Destroy(pair.Value);
            }
            QualitySettings.SetQualityLevel(
                runtimePipelines.Count > 0 ? initialQualityLevel : currentQuality,
                false
            );
            if (concertPipeline)
                Destroy(concertPipeline);
            runtimePipelines.Clear();
            originalPipelines.Clear();
            Destroy(settings);
            Instance = null;
        }

        #region Load/Save

        public void LoadSettings()
        {
            settings.audioOffsetMs = PlayerPrefs.GetFloat(PREF_KEY_AUDIO_OFFSET, 0f);
            settings.masterVolume = PlayerPrefs.GetFloat(PREF_KEY_MASTER_VOLUME, 1.0f);
            settings.musicVolume = PlayerPrefs.GetFloat(PREF_KEY_MUSIC_VOLUME, 0.8f);
            settings.sfxVolume = PlayerPrefs.GetFloat(PREF_KEY_SFX_VOLUME, 1.0f);
            settings.enableVSync = PlayerPrefs.GetInt(PREF_KEY_VSYNC, 0) == 1;
            settings.showFps = PlayerPrefs.GetInt(PREF_KEY_SHOW_FPS, 0) == 1;

            int level = PlayerPrefs.GetInt(PREF_KEY_QUALITY_LEVEL, 1);
            LoadGraphicsPreset(Application.platform, level).CopyTo(settings);
            if (!PlayerPrefs.HasKey(PREF_KEY_QUALITY_LEVEL))
                Debug.Log(
                    $"[SettingsManager] First run: applied platform defaults (Quality={settings.qualityLevel}, AA={settings.antiAliasing}, RS={settings.renderScale:F2}, PD={settings.particleDensity:F2})"
                );
            settings.enableHaptics = PlayerPrefs.GetInt(PREF_KEY_HAPTICS, 1) == 1;
            settings.hapticIntensity = PlayerPrefs.GetFloat(PREF_KEY_HAPTIC_INTENSITY, 0.8f);
            settings.playerHeightOffset = PlayerPrefs.GetFloat(PREF_KEY_HEIGHT_OFFSET, 0f);
            settings.leftControllerZOffset = PlayerPrefs.GetFloat(PREF_KEY_LEFT_CTRL_Z, 0f);
            settings.rightControllerZOffset = PlayerPrefs.GetFloat(PREF_KEY_RIGHT_CTRL_Z, 0f);
            settings.leftControllerYOffset = PlayerPrefs.GetFloat(PREF_KEY_LEFT_CTRL_Y, 0f);
            settings.rightControllerYOffset = PlayerPrefs.GetFloat(PREF_KEY_RIGHT_CTRL_Y, 0f);
            settings.controllerRotationOffset = PlayerPrefs.GetFloat(PREF_KEY_CTRL_ROT, 0f);
            settings.showAccuracy = PlayerPrefs.GetInt(PREF_KEY_SHOW_ACCURACY, 1) == 1;
            settings.displayOriginalLanguage =
                PlayerPrefs.GetInt(PREF_KEY_DISPLAY_ORIGINAL_LANG, 0) == 1;
            settings.enableStoryboard = PlayerPrefs.GetInt(PREF_KEY_ENABLE_STORYBOARD, 1) == 1;
            settings.enableStoryboardPlayback =
                PlayerPrefs.GetInt(PREF_KEY_ENABLE_SB_PLAYBACK, 1) == 1;
            settings.storyboardScreenDistance = PlayerPrefs.GetFloat(
                PREF_KEY_SB_SCREEN_DISTANCE,
                12.5f
            );
            settings.storyboardScreenAlpha = PlayerPrefs.GetFloat(PREF_KEY_SB_SCREEN_ALPHA, 0.5f);
            settings.dynamicStage = PlayerPrefs.GetInt(StageKey, 1) == 1;
            settings.stageScenery = PlayerPrefs.GetInt(SceneryKey, 1) == 1;
            settings.stageReflections = PlayerPrefs.GetInt(ReflectionsKey, 1) == 1;
            settings.stageParticles = PlayerPrefs.GetInt(StageParticlesKey, 1) == 1;
            settings.softStageLighting = PlayerPrefs.GetInt(SoftLightingKey, 0) == 1;

            Debug.Log("[SettingsManager] Settings loaded from PlayerPrefs");
        }

        public void SaveSettings()
        {
            PlayerPrefs.SetFloat(PREF_KEY_AUDIO_OFFSET, settings.audioOffsetMs);
            PlayerPrefs.SetFloat(PREF_KEY_MASTER_VOLUME, settings.masterVolume);
            PlayerPrefs.SetFloat(PREF_KEY_MUSIC_VOLUME, settings.musicVolume);
            PlayerPrefs.SetFloat(PREF_KEY_SFX_VOLUME, settings.sfxVolume);
            PlayerPrefs.SetInt(PREF_KEY_QUALITY_LEVEL, settings.qualityLevel);
            PlayerPrefs.SetInt(PREF_KEY_VSYNC, settings.enableVSync ? 1 : 0);
            PlayerPrefs.SetInt(PREF_KEY_SHOW_FPS, settings.showFps ? 1 : 0);
            PlayerPrefs.SetInt(PREF_KEY_AA, settings.antiAliasing);
            PlayerPrefs.SetFloat(PREF_KEY_PARTICLE_DENSITY, settings.particleDensity);
            PlayerPrefs.SetFloat(PREF_KEY_RENDER_SCALE, settings.renderScale);
            PlayerPrefs.SetInt(PREF_KEY_HAPTICS, settings.enableHaptics ? 1 : 0);
            PlayerPrefs.SetFloat(PREF_KEY_HAPTIC_INTENSITY, settings.hapticIntensity);
            PlayerPrefs.SetFloat(PREF_KEY_HEIGHT_OFFSET, settings.playerHeightOffset);
            PlayerPrefs.SetFloat(PREF_KEY_LEFT_CTRL_Z, settings.leftControllerZOffset);
            PlayerPrefs.SetFloat(PREF_KEY_RIGHT_CTRL_Z, settings.rightControllerZOffset);
            PlayerPrefs.SetFloat(PREF_KEY_LEFT_CTRL_Y, settings.leftControllerYOffset);
            PlayerPrefs.SetFloat(PREF_KEY_RIGHT_CTRL_Y, settings.rightControllerYOffset);
            PlayerPrefs.SetFloat(PREF_KEY_CTRL_ROT, settings.controllerRotationOffset);
            PlayerPrefs.SetInt(PREF_KEY_SHOW_ACCURACY, settings.showAccuracy ? 1 : 0);
            PlayerPrefs.SetInt(
                PREF_KEY_DISPLAY_ORIGINAL_LANG,
                settings.displayOriginalLanguage ? 1 : 0
            );
            PlayerPrefs.SetInt(PREF_KEY_ENABLE_STORYBOARD, settings.enableStoryboard ? 1 : 0);
            PlayerPrefs.SetInt(
                PREF_KEY_ENABLE_SB_PLAYBACK,
                settings.enableStoryboardPlayback ? 1 : 0
            );
            PlayerPrefs.SetFloat(PREF_KEY_SB_SCREEN_DISTANCE, settings.storyboardScreenDistance);
            PlayerPrefs.SetFloat(PREF_KEY_SB_SCREEN_ALPHA, settings.storyboardScreenAlpha);
            PlayerPrefs.SetInt(StageKey, settings.dynamicStage ? 1 : 0);
            PlayerPrefs.SetInt(SceneryKey, settings.stageScenery ? 1 : 0);
            PlayerPrefs.SetInt(ReflectionsKey, settings.stageReflections ? 1 : 0);
            PlayerPrefs.SetInt(StageParticlesKey, settings.stageParticles ? 1 : 0);
            PlayerPrefs.SetInt(SoftLightingKey, settings.softStageLighting ? 1 : 0);

            PlayerPrefs.Save();
            Debug.Log("[SettingsManager] Settings saved to PlayerPrefs");
        }

        public void ResetToDefaults()
        {
            settings.ResetToDefaults();
            if (Application.platform == RuntimePlatform.Android)
                LoadGraphicsPreset(Application.platform, settings.qualityLevel).CopyTo(settings);
            SaveSettings();
            ApplyAllSettings();
            Debug.Log("[SettingsManager] Settings reset to defaults");
        }

        #endregion

        #region Apply Settings

        public void ApplyAllSettings()
        {
            ApplyAudioSettings();
            ApplyGraphicsSettings();
            ApplyVRSettings();
            ApplyControllerOffsets();
            ApplyStoryboardSettings();
        }

        public void ApplyAudioSettings()
        {
            if (audioMixer != null)
            {
                float masterDb = LinearToDecibel(settings.masterVolume);
                float musicDb = LinearToDecibel(settings.musicVolume);
                float sfxDb = LinearToDecibel(settings.sfxVolume);

                audioMixer.SetFloat("MasterVolume", masterDb);
                audioMixer.SetFloat("MusicVolume", musicDb);
                audioMixer.SetFloat("SFXVolume", sfxDb);
            }

            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.SetMasterVolume(settings.masterVolume);
                AudioManager.Instance.SetSFXVolume(settings.sfxVolume);
            }

            foreach (var game in FindObjectsByType<RhythmGameManager>(FindObjectsSortMode.None))
                ApplyMusicVolume(game.musicSource);
            if (MusicManager.Instance != null)
                ApplyMusicVolume(MusicManager.Instance.GetAudioSource());
        }

        /// <summary>没有路由到当前 Mixer 的主音乐音源，直接应用主音量和音乐音量。</summary>
        public void ApplyMusicVolume(AudioSource source)
        {
            if (source == null || settings == null)
                return;
            bool routed =
                audioMixer != null
                && source.outputAudioMixerGroup != null
                && source.outputAudioMixerGroup.audioMixer == audioMixer;
            source.volume = routed
                ? 1f
                : Mathf.Clamp01(settings.masterVolume) * Mathf.Clamp01(settings.musicVolume);
        }

        public void ApplyGraphicsSettings() => ApplyGraphicsProfile(Application.platform);

        private void ApplyGraphicsProfile(RuntimePlatform platform)
        {
            settings.qualityLevel = Mathf.Clamp(
                settings.qualityLevel,
                0,
                UNITY_QUALITY_LEVELS.Length - 1
            );
            int unityQuality = Mathf.Clamp(
                UNITY_QUALITY_LEVELS[settings.qualityLevel],
                0,
                QualitySettings.names.Length - 1
            );
            // 切场和高、超高互切时管线档位可能相同，避免重复应用昂贵的质量设置。
            if (QualitySettings.GetQualityLevel() != unityQuality)
                QualitySettings.SetQualityLevel(unityQuality, true);
            FrameRateUnlocker.ApplyFramePolicy();

            int aaValue =
                settings.antiAliasing >= 8 ? 8
                : settings.antiAliasing >= 4 ? 4
                : settings.antiAliasing >= 2 ? 2
                : 1;
            QualitySettings.antiAliasing = aaValue == 1 ? 0 : aaValue;

            var urpAsset = GetRuntimePipeline(unityQuality);
            if (urpAsset != null)
            {
                bool onStage =
                    SceneManager.GetActiveScene().name
                    == (GameContext.Instance?.GameSceneName ?? "GameScene");
                // PC 低中档仅在打歌时借用带附加灯和 Effekseer 的管线，保留玩家的全局档位。
                if (settings.dynamicStage && platform != RuntimePlatform.Android && onStage)
                    urpAsset = ForStage(urpAsset, unityQuality);
                if (QualitySettings.renderPipeline != urpAsset)
                    QualitySettings.renderPipeline = urpAsset;
                urpAsset.msaaSampleCount = aaValue;
                urpAsset.renderScale = Mathf.Clamp(settings.renderScale, 0.5f, 1.0f);

                // 一体机中、高、超高档只切换到不含 SSAO 的渲染器，保留各档灯光、分辨率和抗锯齿。
                if (platform == RuntimePlatform.Android)
                {
                    var camera = Camera.main;
                    if (
                        camera != null
                        && camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)
                    )
                        data.SetRenderer(unityQuality == 0 ? -1 : RendererWithoutSsao);
                }
                else
                {
                    // Windows 仅在演奏时省下 SSAO。低档借用舞台管线后才有第二个渲染器。
                    bool windows =
                        platform == RuntimePlatform.WindowsPlayer
                        || platform == RuntimePlatform.WindowsEditor;
                    bool useStageRenderer =
                        windows && onStage && (unityQuality != 0 || urpAsset == concertPipeline);
                    ApplyDesktopGameRenderer(urpAsset, useStageRenderer);
                }
            }

            if (EtherealEnvironment.Instance != null)
            {
                EtherealEnvironment.Instance.SetParticleDensity(settings.particleDensity);
                EtherealEnvironment.Instance.SetFpsVisible(settings.showFps);
            }

            Debug.Log(
                $"[SettingsManager] Graphics: Q={settings.qualityLevel}, AA={settings.antiAliasing}, RS={settings.renderScale:F2}, PD={settings.particleDensity:F2}, targetFrameRate={Application.targetFrameRate}"
            );
        }

        private UniversalRenderPipelineAsset ForStage(
            UniversalRenderPipelineAsset normal,
            int level
        )
        {
            int high = UNITY_QUALITY_LEVELS[3];
            if (level >= high || high >= QualitySettings.names.Length)
                return normal;
            if (!concertPipeline)
            {
                var source =
                    QualitySettings.GetRenderPipelineAssetAt(high) as UniversalRenderPipelineAsset;
                if (!source)
                    return normal;
                concertPipeline = Instantiate(source);
                concertPipeline.name = source.name + " (Stage)";
                concertPipeline.hideFlags = HideFlags.DontSave;
            }
            concertPipeline.shadowDistance = normal.supportsMainLightShadows
                ? normal.shadowDistance
                : 0f;
            concertPipeline.shadowCascadeCount = normal.shadowCascadeCount;
            concertPipeline.colorGradingLutSize = normal.colorGradingLutSize;
            return concertPipeline;
        }

        private void ApplyDesktopGameRenderer(
            UniversalRenderPipelineAsset pipeline,
            bool useStageRenderer
        )
        {
            // 只接管使用默认渲染器的主相机。换相机或离开演奏时恢复原默认值。
            UniversalAdditionalCameraData target = null;
            var camera = useStageRenderer ? Camera.main : null;
            if (camera != null)
                camera.TryGetComponent(out target);

            // 已销毁的 Unity 对象也会与 null 相等，仍要释放其托管引用。
            if (ReferenceEquals(desktopGameCamera, target))
                return;
            if (desktopGameCamera != null)
                desktopGameCamera.SetRenderer(-1);
            desktopGameCamera = null;
            if (target == null || target.scriptableRenderer != pipeline.GetRenderer(-1))
                return;

            target.SetRenderer(RendererWithoutSsao);
            desktopGameCamera = target;
        }

        private UniversalRenderPipelineAsset GetRuntimePipeline(int unityQuality)
        {
            if (!Application.isPlaying)
                return null;
            if (runtimePipelines.TryGetValue(unityQuality, out var runtime))
                return runtime;

            var original = QualitySettings.renderPipeline;
            var source =
                (original != null ? original : GraphicsSettings.defaultRenderPipeline)
                as UniversalRenderPipelineAsset;
            if (source == null)
                return null;

            runtime = Instantiate(source);
            // 一体机高、超高档共用运行时管线，在创建渲染器前设定缓冲区保存策略。
            if (Application.platform == RuntimePlatform.Android && unityQuality == 2)
                runtime.storeActionsOptimization = StoreActionsOptimization.Discard;
            runtime.name = source.name + " (Runtime)";
            runtime.hideFlags = HideFlags.DontSave;
            originalPipelines.Add(unityQuality, original);
            runtimePipelines.Add(unityQuality, runtime);
            QualitySettings.renderPipeline = runtime;
            return runtime;
        }

        public void ApplyVRSettings()
        {
            if (HapticManager.Instance != null)
            {
                HapticManager.Instance.SetEnabled(settings.enableHaptics);
                HapticManager.Instance.SetIntensity(settings.hapticIntensity);
            }

            Debug.Log($"[SettingsManager] VR settings applied: Haptics={settings.enableHaptics}");
        }

        public void ApplyControllerOffsets()
        {
            // AutoPlay 模式下跳过被 AI 控制的 controller，避免覆盖零偏移 Direct1to1 模式
            var rgm = FindFirstObjectByType<RhythmGameManager>();
            var autoPlay = rgm != null ? rgm.autoPlayManager : null;

            var rayControllers = FindObjectsByType<RayController>(FindObjectsSortMode.None);
            foreach (var rc in rayControllers)
            {
                if (autoPlay != null && autoPlay.IsControlling(rc))
                    continue;

                if (rc.isRightHand)
                {
                    rc.directOffset = new Vector3(
                        settings.controllerRotationOffset,
                        settings.rightControllerYOffset,
                        settings.rightControllerZOffset
                    );
                }
                else
                {
                    rc.directOffset = new Vector3(
                        settings.controllerRotationOffset,
                        settings.leftControllerYOffset,
                        settings.leftControllerZOffset
                    );
                }
            }
            Debug.Log(
                $"[SettingsManager] Controller offsets applied: Rot={settings.controllerRotationOffset}°, L_Z={settings.leftControllerZOffset}, L_Y={settings.leftControllerYOffset}, R_Z={settings.rightControllerZOffset}, R_Y={settings.rightControllerYOffset}"
            );
        }

        public void ApplyStoryboardSettings()
        {
            if (OsuVR.Storyboard.HolographicScreenManager.Instance != null)
            {
                OsuVR.Storyboard.HolographicScreenManager.Instance.OnSettingsChanged();
            }
            Debug.Log(
                $"[SettingsManager] Storyboard applied: Enable={settings.enableStoryboard}, Playback={settings.enableStoryboardPlayback}, Distance={settings.storyboardScreenDistance:F1}m, Alpha={settings.storyboardScreenAlpha:F2}"
            );
        }

        #endregion

        #region Helper Methods

        private float LinearToDecibel(float linear)
        {
            if (linear <= 0.0001f)
                return -80f;
            return 20f * Mathf.Log10(linear);
        }

        #endregion

        #region Runtime Setters

        public void SetAudioOffset(float offsetMs)
        {
            settings.audioOffsetMs = Mathf.Clamp(offsetMs, -200f, 200f);
            SaveSettings();
        }

        public void SetMasterVolume(float volume)
        {
            settings.masterVolume = Mathf.Clamp01(volume);
            ApplyAudioSettings();
            SaveSettings();
        }

        public void SetMusicVolume(float volume)
        {
            settings.musicVolume = Mathf.Clamp01(volume);
            ApplyAudioSettings();
            SaveSettings();
        }

        public void SetSFXVolume(float volume)
        {
            settings.sfxVolume = Mathf.Clamp01(volume);
            ApplyAudioSettings();
            SaveSettings();
        }

        public void SetQualityLevel(int level)
        {
            // 应用该平台对应档位的完整预设（AA/RenderScale/Particle 联动）
            var presets = GetPlatformPresets();
            int idx = Mathf.Clamp(level, 0, presets.Length - 1);
            ApplyPreset(presets[idx]);
        }

        public void SetShowFps(bool visible)
        {
            settings.showFps = visible;
            EtherealEnvironment.Instance?.SetFpsVisible(visible);
            SaveSettings();
        }

        public void SetAntiAliasing(int aa)
        {
            settings.antiAliasing = aa;
            ApplyGraphicsSettings();
            SaveSettings();
        }

        public void SetParticleDensity(float density)
        {
            settings.particleDensity = Mathf.Clamp01(density);
            if (EtherealEnvironment.Instance != null)
            {
                EtherealEnvironment.Instance.SetParticleDensity(density);
            }
            SaveSettings();
        }

        public void SetRenderScale(float scale)
        {
            settings.renderScale = Mathf.Clamp(scale, 0.5f, 1.0f);
            ApplyGraphicsSettings();
            SaveSettings();
        }

        /// <summary>
        /// 一次性应用画质预设的所有参数（Quality/AA/RenderScale/ParticleDensity）
        /// </summary>
        public void ApplyPreset(GraphicsPreset preset)
        {
            preset.CopyTo(settings);
            ApplyGraphicsSettings();
            SaveSettings();
        }

        public void SetHapticsEnabled(bool enabled)
        {
            settings.enableHaptics = enabled;
            ApplyVRSettings();
            SaveSettings();
        }

        public void SetHapticIntensity(float intensity)
        {
            settings.hapticIntensity = Mathf.Clamp01(intensity);
            ApplyVRSettings();
            SaveSettings();
        }

        public void SetControllerOffsets(
            float leftZ,
            float rightZ,
            float leftY,
            float rightY,
            float rotation
        )
        {
            settings.leftControllerZOffset = leftZ;
            settings.rightControllerZOffset = rightZ;
            settings.leftControllerYOffset = leftY;
            settings.rightControllerYOffset = rightY;
            settings.controllerRotationOffset = rotation;
            ApplyControllerOffsets();
            SaveSettings();
        }

        #endregion
    }
}
