using System.Collections;
using System.Collections.Generic;
using System.IO;
using OsuVR.Storyboard.Data;
using UnityEngine;

namespace OsuVR
{
    /// <summary>
    /// 音频管理器：处理打击音效、滑条音效、转盘音效
    /// 对齐 osu!lazer 的音效系统
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        // 只记录已送到音源的采样。分侧采用谱面位置，不改变实际音量和声像。
        internal struct HitLevels
        {
            internal float Normal,
                Whistle,
                Clap,
                Finish,
                Tick;

            internal void Add(HitSoundType type, float volume)
            {
                switch (type)
                {
                    case HitSoundType.Whistle:
                        Whistle = Mathf.Max(Whistle, volume);
                        break;
                    case HitSoundType.Clap:
                        Clap = Mathf.Max(Clap, volume);
                        break;
                    case HitSoundType.Finish:
                        Finish = Mathf.Max(Finish, volume);
                        break;
                    case HitSoundType.Normal:
                        Normal = Mathf.Max(Normal, volume);
                        break;
                    default:
                        Tick = Mathf.Max(Tick, volume);
                        break;
                }
            }
        }

        internal struct HitFrame
        {
            internal HitLevels Left,
                Right;
        }

        private HitFrame hits;
        private int hitFrame = -1;
        internal HitFrame CurrentHits => hitFrame == Time.frameCount ? hits : default;

        private void RecordHit(HitSoundType type, SampleSet set, float volume, float x)
        {
            if (volume <= 0f)
                return;
            int frame = Time.frameCount;
            if (hitFrame != frame)
            {
                hits = default;
                hitFrame = frame;
            }
            float timbre =
                set == SampleSet.Soft ? .82f
                : set == SampleSet.Drum ? 1.14f
                : 1f;
            float level = Mathf.Clamp01(Mathf.Sqrt(volume) * timbre);
            float pan = Mathf.Clamp((x - 256f) / 192f, -1f, 1f);
            hits.Left.Add(type, level * (1f - .82f * Mathf.Max(0f, pan)));
            hits.Right.Add(type, level * (1f + .82f * Mathf.Min(0f, pan)));
        }

        // =========================================================
        // 配置
        // =========================================================
        [Header("配置")]
        public SkinConfig defaultSkin;

        [Range(0, 1)]
        public float masterVolume = 1.0f;

        [Range(0, 1)]
        public float musicVolume = 0.8f;

        [Range(0, 1)]
        public float sfxVolume = 1.0f;

        // =========================================================
        // 运行时状态
        // =========================================================
        [Header("运行时")]
        private Dictionary<string, AudioClip> beatmapSkinCache =
            new Dictionary<string, AudioClip>();
        private AudioSource sliderLoopSource;
        private AudioSource spinnerLoopSource;
        private readonly HashSet<SliderController> sliderLoopOwners =
            new HashSet<SliderController>();
        private readonly List<AudioSource> oneShotPool = new List<AudioSource>();
        private int nextBusyOneShotSource;
        private double audioSystemLatency = 0;

        // =========================================================
        // 生命周期
        // =========================================================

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

            // Inspector 未配置时给默认皮肤兜底，避免第一次击打就 NRE
            if (defaultSkin == null)
            {
                defaultSkin = ScriptableObject.CreateInstance<SkinConfig>();
                Debug.LogWarning("[AudioManager] 未配置 SkinConfig，使用默认值兜底");
            }

            InitializeAudioSources();
        }

        private void OnDestroy()
        {
            // 重进场景时会销毁多余实例，只有当前实例负责释放其加载的文件。
            if (Instance != this)
                return;
            Instance = null;
            UnloadBeatmapSamples();
        }

        private void InitializeAudioSources()
        {
            AudioSettings.GetDSPBufferSize(out int bufferLength, out _);
            audioSystemLatency = (double)bufferLength / AudioSettings.outputSampleRate;
            Debug.Log($"[Audio] 系统 DSP 缓冲时长: {audioSystemLatency * 1000:F2} ms");

            for (int i = 0; i < 20; i++)
            {
                var go = new GameObject("SFX_OneShot_" + i);
                go.transform.SetParent(transform);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0;
                src.volume = 1f;
                oneShotPool.Add(src);
            }

            var slideGo = new GameObject("SFX_SliderLoop");
            slideGo.transform.SetParent(transform);
            sliderLoopSource = slideGo.AddComponent<AudioSource>();
            sliderLoopSource.loop = true;
            sliderLoopSource.playOnAwake = false;
            sliderLoopSource.spatialBlend = 0;

            var spinGo = new GameObject("SFX_SpinnerLoop");
            spinGo.transform.SetParent(transform);
            spinnerLoopSource = spinGo.AddComponent<AudioSource>();
            spinnerLoopSource.loop = true;
            spinnerLoopSource.playOnAwake = false;
            spinnerLoopSource.spatialBlend = 0;
        }

        // =========================================================
        // 1. 加载谱面自定义音效
        // =========================================================

        /// <summary>
        /// 加载谱面文件夹中的自定义音效
        /// </summary>
        public void LoadBeatmapSamples(
            string mapFolderPath,
            List<SBSample> events = null,
            IReadOnlyList<HitObject> objects = null
        )
        {
            UnloadBeatmapSamples();
            FileSamples = BeatmapSamplePlayer.Create(this, events, objects);
            if (FileSamples != null)
                _loadFilesCoroutine = StartCoroutine(FileSamples.Load(mapFolderPath));
            _loadSamplesCoroutine = StartCoroutine(LoadSamplesRoutine(mapFolderPath));
        }

        internal BeatmapSamplePlayer FileSamples { get; private set; }

        internal void UnloadBeatmapSamples()
        {
            foreach (var clip in beatmapSkinCache.Values)
            {
                if (clip != null)
                    Destroy(clip);
            }
            beatmapSkinCache.Clear();

            // 停掉上一谱面的加载协程，防止快速切歌时旧协程把上谱 clip 写进刚清空的新缓存
            if (_loadSamplesCoroutine != null)
            {
                StopCoroutine(_loadSamplesCoroutine);
                _loadSamplesCoroutine = null;
            }
            if (_loadFilesCoroutine != null)
            {
                StopCoroutine(_loadFilesCoroutine);
                _loadFilesCoroutine = null;
            }
            skinRequest?.Dispose();
            skinRequest = null;
            loadingSkin = false;
            FileSamples?.Clear();
            FileSamples = null;
        }

        private Coroutine _loadSamplesCoroutine;
        private Coroutine _loadFilesCoroutine;
        private BeatmapAudioRequest skinRequest;
        private bool loadingSkin;
        internal bool LoadingBeatmapSamples => loadingSkin || FileSamples?.IsLoading == true;

        private IEnumerator LoadSamplesRoutine(string folder)
        {
            loadingSkin = true;
            try
            {
                string[] files;
                try
                {
                    files = Directory.GetFiles(folder);
                }
                catch (System.Exception e)
                    when (e is IOException || e is System.UnauthorizedAccessException)
                {
                    Debug.LogWarning($"[Audio] 无法读取谱面音效目录，使用默认音效: {e.Message}");
                    yield break;
                }

                foreach (var filePath in files)
                {
                    if (!filePath.EndsWith(".wav", System.StringComparison.OrdinalIgnoreCase))
                        continue;
                    string fileName = Path.GetFileNameWithoutExtension(filePath).ToLowerInvariant();
                    // 文件名样本已由 FileSamples 单独加载，这里只等待皮肤键可能使用的 WAV。
                    if (
                        !fileName.StartsWith("normal-", System.StringComparison.Ordinal)
                        && !fileName.StartsWith("soft-", System.StringComparison.Ordinal)
                        && !fileName.StartsWith("drum-", System.StringComparison.Ordinal)
                    )
                        continue;
                    if (!fileName.Contains("-hit") && !fileName.Contains("-slider"))
                        continue;

                    AudioClip clip;
                    using (skinRequest = new BeatmapAudioRequest(filePath, AudioType.WAV, 10))
                    {
                        while (!skinRequest.TryFinish(out clip))
                            yield return null;
                        // 空 WAV 是明确的静音键，其他加载失败仍走默认音效。
                        if (clip == null && !skinRequest.DecodedEmpty)
                            continue;
                    }

                    if (clip != null)
                        clip.name = fileName;
                    if (
                        beatmapSkinCache.TryGetValue(fileName, out var previous)
                        && previous != null
                    )
                        Destroy(previous);
                    beatmapSkinCache[fileName] = clip;
                }
                Debug.Log($"[Audio] 加载了 {beatmapSkinCache.Count} 个自定义音效");
            }
            finally
            {
                skinRequest = null;
                loadingSkin = false;
            }
        }

        // =========================================================
        // 2. 核心播放逻辑 - 普通 HitObject
        // =========================================================

        /// <summary>
        /// 播放打击音效 (HitCircle / SliderHead)
        /// 音量 = TimingPointVolume × (SampleVolume / 100)
        /// </summary>
        public void PlayHitSound(HitObject hitObject)
        {
            PlayLayeredSamples(hitObject, hitObject.Position.x);
        }

        private void PlayLayeredSamples(HitObject hitObject, float x)
        {
            HitSoundType soundType = hitObject.HitSound;
            if (soundType == HitSoundType.None)
            {
                soundType = HitSoundType.Normal;
            }

            // 最终音量 = TimingPoint音量 × 样本倍率
            float finalVolume =
                (hitObject.TimingPointVolume / 100f) * (hitObject.SampleVolume / 100f);

            SampleSet set = hitObject.SampleSet;
            if (set == SampleSet.None)
                set = SampleSet.Normal;

            SampleSet additionSet = hitObject.AdditionSet;
            if (additionSet == SampleSet.None)
                additionSet = set;

            int customIndex = hitObject.CustomIndex;

            OsuVR.Storyboard.StoryboardRenderer.Instance?.NotifyHitSound(
                set,
                additionSet,
                soundType,
                customIndex
            );

            if (!TryPlayFile(hitObject.AudioFilename, set, finalVolume, x))
                PlaySpecificSample(set, HitSoundType.Normal, customIndex, finalVolume, x);

            // 叠加附加音效 (使用 AdditionSet)
            if ((soundType & HitSoundType.Whistle) != 0)
                PlaySpecificSample(additionSet, HitSoundType.Whistle, customIndex, finalVolume, x);
            if ((soundType & HitSoundType.Finish) != 0)
                PlaySpecificSample(additionSet, HitSoundType.Finish, customIndex, finalVolume, x);
            if ((soundType & HitSoundType.Clap) != 0)
                PlaySpecificSample(additionSet, HitSoundType.Clap, customIndex, finalVolume, x);
        }

        // =========================================================
        // 3. 滑条节点音效 (osu!lazer 标准)
        // =========================================================

        /// <summary>
        /// 播放滑条节点音效
        /// osu! 中每个滑条节点都有独立的音效配置
        /// 音量 = TimingPointVolume × (SampleVolume / 100)
        /// </summary>
        /// <param name="slider">滑条对象</param>
        /// <param name="nodeIndex">节点索引 (0=Head, 1+=Repeat/Tail)</param>
        public void PlaySliderNodeSound(SliderObject slider, int nodeIndex)
        {
            if (slider == null)
                return;

            // 获取节点音效列表
            List<HitSampleInfo> nodeSamples = null;
            if (slider.NodeSamples != null && nodeIndex < slider.NodeSamples.Count)
            {
                nodeSamples = slider.NodeSamples[nodeIndex];
            }

            // 路径点相对起点，节点奇偶决定在路径的哪一端发声。
            float x = slider.Position.x;
            if ((Mathf.Min(nodeIndex, slider.SpanCount) & 1) != 0 && slider.PathPoints?.Count > 0)
                x += slider.PathPoints[slider.PathPoints.Count - 1].x;

            // 如果有节点音效配置，使用节点的配置
            if (nodeSamples != null && nodeSamples.Count > 0)
            {
                float volume = (slider.TimingPointVolume / 100f) * (slider.SampleVolume / 100f);
                PlayNodeSamples(nodeSamples, volume, x);
            }
            else
            {
                PlayLayeredSamples(slider, x);
            }
        }

        /// <summary>
        /// 播放节点音效列表 (从 NodeSamples 解析)
        /// </summary>
        private void PlayNodeSamples(List<HitSampleInfo> samples, float volume, float x)
        {
            OsuVR.Storyboard.StoryboardRenderer.Instance?.NotifyHitSamples(samples);
            foreach (var sample in samples)
            {
                if (sample is FileHitSampleInfo file)
                {
                    float vol = file.Volume > 0 ? file.Volume / 100f : volume;
                    var set = ConvertBankToSampleSet(file.Bank);
                    if (!TryPlayFile(file.Filename, set, vol, x))
                        PlaySpecificSample(set, HitSoundType.Normal, file.CustomSampleBank, vol, x);
                }
                else if (sample is BankHitSampleInfo bankSample)
                {
                    SampleSet set = ConvertBankToSampleSet(bankSample.Bank);
                    HitSoundType type = ConvertNameToHitSoundType(bankSample.Name);

                    float vol = bankSample.Volume > 0 ? bankSample.Volume / 100f : volume;

                    PlaySpecificSample(set, type, bankSample.CustomSampleBank, vol, x);
                }
            }
        }

        /// <summary>
        /// 将 SampleBank 转换为 SampleSet
        /// </summary>
        private SampleSet ConvertBankToSampleSet(SampleBank bank)
        {
            return bank switch
            {
                SampleBank.Soft => SampleSet.Soft,
                SampleBank.Drum => SampleSet.Drum,
                _ => SampleSet.Normal,
            };
        }

        /// <summary>
        /// 将音效名称转换为 HitSoundType
        /// </summary>
        private HitSoundType ConvertNameToHitSoundType(string name)
        {
            if (string.IsNullOrEmpty(name))
                return HitSoundType.Normal;

            if (name.Contains("whistle"))
                return HitSoundType.Whistle;
            if (name.Contains("finish"))
                return HitSoundType.Finish;
            if (name.Contains("clap"))
                return HitSoundType.Clap;

            return HitSoundType.Normal;
        }

        // =========================================================
        // 4. 滑条滑动音效
        // =========================================================

        /// <summary>
        /// 播放滑条 Tick 音效
        /// </summary>
        /// <param name="volume">已计算好的最终音量 (TimingPointVolume × SampleVolume / 100)</param>
        public void PlaySliderTick(SampleSet set, int index, float volume)
        {
            float finalVol = volume * masterVolume * sfxVolume;
            AudioClip clip = GetClip(set, HitSoundType.Normal, index, false, true);
            if (clip)
            {
                PlayOneShot(clip, finalVol);
                RecordHit(HitSoundType.None, set, finalVol, 256f);
            }
        }

        /// <summary>登记正在跟踪的滑条；共享循环音源只在最后一条退出时停止。</summary>
        public void StartSliderLoop(SliderController owner, SampleSet set, int index)
        {
            if (owner == null || sliderLoopOwners.Contains(owner))
                return;

            AudioClip clip = GetClip(set, HitSoundType.Normal, index, true, false);
            if (clip == null)
                return;
            sliderLoopOwners.Add(owner);
            if (sliderLoopSource.isPlaying)
                return;
            sliderLoopSource.clip = clip;
            sliderLoopSource.volume = 0.5f * masterVolume * sfxVolume;
            sliderLoopSource.Play();
        }

        public void StopSliderLoop(SliderController owner)
        {
            if (
                !ReferenceEquals(owner, null)
                && sliderLoopOwners.Remove(owner)
                && sliderLoopOwners.Count == 0
            )
                sliderLoopSource.Stop();
        }

        public void StopAllSliderLoops()
        {
            sliderLoopOwners.Clear();
            sliderLoopSource.Stop();
        }

        // =========================================================
        // 5. 转盘音效
        // =========================================================

        /// <summary>
        /// 更新转盘循环音效
        /// </summary>
        public void UpdateSpinnerLoop(bool isSpinning, float intensity)
        {
            if (isSpinning)
            {
                if (!spinnerLoopSource.isPlaying && defaultSkin.soft_sliderslide)
                {
                    spinnerLoopSource.clip = defaultSkin.soft_sliderslide;
                    spinnerLoopSource.Play();
                }

                spinnerLoopSource.volume = Mathf.Clamp01(intensity) * masterVolume * sfxVolume;
                spinnerLoopSource.pitch = 1.0f + (intensity * 0.2f);
            }
            else
            {
                spinnerLoopSource.Stop();
            }
        }

        // =========================================================
        // 6. 底层播放工具
        // =========================================================

        private bool TryPlayFile(string name, SampleSet set, float volume, float x)
        {
            if (
                string.IsNullOrEmpty(name)
                || FileSamples == null
                || !FileSamples.TryGetClip(name, out var clip)
            )
                return false;
            float level = Mathf.Clamp01(volume) * masterVolume * sfxVolume;
            PlayOneShot(clip, level);
            RecordHit(HitSoundType.Normal, set, level, x);
            return true;
        }

        private void PlaySpecificSample(
            SampleSet set,
            HitSoundType type,
            int index,
            float volume,
            float x
        )
        {
            AudioClip clip = GetClip(set, type, index);
            if (clip != null)
            {
                // 应用谱面音量 × 主音量 × 音效音量
                float level = volume * masterVolume * sfxVolume;
                PlayOneShot(clip, level);
                RecordHit(type, set, level, x);
            }
        }

        /// <summary>
        /// 查找音频文件
        /// </summary>
        private AudioClip GetClip(
            SampleSet set,
            HitSoundType type,
            int index,
            bool isSlide = false,
            bool isTick = false
        )
        {
            // key 空间有限（皮肤集×音效类型×编号×slide/tick），预缓存拼接结果，击打热路径零分配
            string searchKey = GetSearchKey(set, type, index, isSlide, isTick);

            // 从自定义缓存找
            if (beatmapSkinCache.TryGetValue(searchKey, out AudioClip customClip))
            {
                return customClip;
            }

            // 回退查找（去编号基础 key = index 1 的 key）
            if (index > 1)
            {
                string fallbackKey = GetSearchKey(set, type, 1, isSlide, isTick);
                if (beatmapSkinCache.TryGetValue(fallbackKey, out AudioClip fallbackClip))
                    return fallbackClip;
            }

            // 从默认皮肤找
            return defaultSkin.GetDefaultClip(set, type, isSlide, isTick);
        }

        private readonly Dictionary<
            (SampleSet, HitSoundType, int, bool, bool),
            string
        > _searchKeyCache = new();

        private string GetSearchKey(
            SampleSet set,
            HitSoundType type,
            int index,
            bool isSlide,
            bool isTick
        )
        {
            if (index < 0)
                index = 0; // 负值视为无编号（与旧逻辑 indexStr 为空一致），同时避免负数哈希位污染
            // 完整编号参与缓存身份，避免相隔 1024 的样本共用缓存槽。
            var h = (set, type, index, isSlide, isTick);
            if (!_searchKeyCache.TryGetValue(h, out string key))
            {
                string prefix = set.ToString().ToLowerInvariant();
                string middle = "hit";
                string suffix = type.ToString().ToLowerInvariant();

                if (isSlide)
                {
                    middle = "slider";
                    suffix = "slide";
                }
                else if (isTick)
                {
                    middle = "slider";
                    suffix = "tick";
                }
                else if (type == HitSoundType.Normal)
                    suffix = "normal";

                string indexStr = (index > 1) ? index.ToString() : "";
                key = $"{prefix}-{middle}{suffix}{indexStr}";
                _searchKeyCache[h] = key;
            }
            return key;
        }

        private void PlayOneShot(AudioClip clip, float vol)
        {
            AudioSource src = null;
            for (int i = 0; i < oneShotPool.Count; i++)
            {
                if (!oneShotPool[i].isPlaying)
                {
                    src = oneShotPool[i];
                    break;
                }
            }
            if (src == null)
            {
                // PlayOneShot 可在同一 AudioSource 上叠加，不必在命中热路径创建物体。
                src = oneShotPool[nextBusyOneShotSource];
                nextBusyOneShotSource = (nextBusyOneShotSource + 1) % oneShotPool.Count;
            }
            src.PlayOneShot(clip, vol);
        }

        // =========================================================
        // 设置系统对接
        // =========================================================

        public void SetMasterVolume(float volume)
        {
            masterVolume = Mathf.Clamp01(volume);
        }

        public void SetSFXVolume(float volume)
        {
            sfxVolume = Mathf.Clamp01(volume);
        }
    }
}
