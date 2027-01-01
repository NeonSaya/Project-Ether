using System.Collections.Generic;
using OsuVR.Storyboard.Data;
using OsuVR.Storyboard.Engine;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;
using UnityEngine.Video;

namespace OsuVR.Storyboard
{
    /// <summary>
    /// 更新时按谱面时钟求值，在 LateUpdate 将可见实例按声明顺序提交。
    /// 背景或视频先作底图，整张合成结果再交给幕布和动态舞台。
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class StoryboardRenderer : MonoBehaviour
    {
        public static StoryboardRenderer Instance { get; private set; }

        // ---- osu! 标准画布 ----
        const int CanvasWidth = 640;
        const int CanvasHeight = 480;
        const int RT_Width = 1920;
        const int RT_Height = 1080;

        // ---- 隔离坐标 ----
        static readonly Vector3 IsolatedPosition = new Vector3(0, -1000f, 0);

        // ---- GPU 实例化参数 ----
        const int InitialInstanceCapacity = 8192;
        const int InstanceDataStride = 96; // sizeof(SpriteInstanceData) 的字节数

        const float SBQuadZ = 0f;

        // =========================================================
        //  GPU 实例数据结构 (与 SBInstanced.shader 精确对齐)
        // =========================================================

        [System.Runtime.InteropServices.StructLayout(
            System.Runtime.InteropServices.LayoutKind.Sequential
        )]
        struct SpriteInstanceData
        {
            public Matrix4x4 objectToWorld; // 64 字节
            public Vector4 color; // 16 字节
            public Vector4 params0; // 原纹理索引、混合方式、数组层、批次纹理键
        } // 合计: 96 字节

        // SpriteInputData 已移至 SBFlatData.cs (OsuVR.Storyboard.Engine 命名空间)

        // =========================================================
        //  Burst Job: 并行矩阵计算和视口剔除
        // =========================================================

        [BurstCompile]
        struct BuildInstanceJob : IJobParallelFor
        {
            [ReadOnly]
            public NativeArray<SpriteInputData> Inputs;

            [ReadOnly]
            public NativeArray<float2> OriginOffsets;

            [ReadOnly]
            public NativeArray<int4> TextureDimensions;

            [WriteOnly]
            public NativeArray<SpriteInstanceData> Output;

            public int CanvasW,
                CanvasH;
            public float IsolatedY;
            public int InputCount;
            public float HalfWidth;

            public void Execute(int i)
            {
                if (i >= InputCount)
                {
                    Output[i] = default;
                    return;
                }

                var input = Inputs[i];

                // 与 lazer/stable 的旧版行为一致: alpha 大于 1 时回绕取余,
                // SB 作者会利用这一点刻意做出闪烁效果。
                float alpha = input.Alpha;
                if (alpha > 1f)
                    alpha = math.fmod(alpha, 1f);
                if (alpha <= 0f || input.TexIndex < 0)
                {
                    Output[i] = default;
                    return;
                }

                // 矩阵构建 (纯 Burst 数学)
                float x = input.X - CanvasW * 0.5f;
                float y = -(input.Y - CanvasH * 0.5f) + IsolatedY;

                if ((uint)input.TexIndex >= (uint)TextureDimensions.Length)
                {
                    Output[i] = default;
                    return;
                }
                var texture = TextureDimensions[input.TexIndex];
                float scaleX = texture.x * input.ScaleX * (input.FlipH != 0 ? -1f : 1f);
                float scaleY = texture.y * input.ScaleY * (input.FlipV != 0 ? -1f : 1f);

                int originIdx = input.OriginIndex;
                if ((uint)originIdx >= (uint)OriginOffsets.Length)
                    originIdx = 1;
                float2 pivot = OriginOffsets[originIdx];

                // AdjustOrigin: 翻转与负缩放取异或, 为真时反转对应的 pivot 分量
                if ((input.FlipH != 0) ^ (input.VectorScaleX < 0))
                    pivot.x = -pivot.x;
                if ((input.FlipV != 0) ^ (input.VectorScaleY < 0))
                    pivot.y = -pivot.y;

                Matrix4x4 m = Matrix4x4.identity;

                if (input.Rotation == 0f)
                {
                    // 快速路径: 无旋转
                    m.m00 = scaleX;
                    m.m11 = scaleY;
                    m.m03 = x - pivot.x * scaleX;
                    m.m13 = y - pivot.y * scaleY;
                }
                else
                {
                    float cosR = math.cos(-input.Rotation);
                    float sinR = math.sin(-input.Rotation);
                    float px = pivot.x * scaleX;
                    float py = pivot.y * scaleY;
                    m.m00 = scaleX * cosR;
                    m.m01 = -scaleY * sinR;
                    m.m03 = x - (px * cosR - py * sinR);
                    m.m10 = scaleX * sinR;
                    m.m11 = scaleY * cosR;
                    m.m13 = y - (px * sinR + py * cosR);
                }

                m.m23 = SBQuadZ;

                // 旋转、翻转和锚点均已计入矩阵。仅排除完全在视口外的矩形，保留边界余量。
                if (
                    scaleX == 0f
                    || scaleY == 0f
                    || math.abs(m.m03) > HalfWidth + .5f * (math.abs(m.m00) + math.abs(m.m01)) + 1f
                    || math.abs(m.m13)
                        > CanvasH * .5f + .5f * (math.abs(m.m10) + math.abs(m.m11)) + 1f
                )
                {
                    Output[i] = default;
                    return;
                }

                Output[i] = new SpriteInstanceData
                {
                    objectToWorld = m,
                    color = new float4(input.R, input.G, input.B, alpha),
                    params0 = new float4(
                        input.TexIndex,
                        input.Additive != 0 ? 1f : 0f,
                        texture.w,
                        texture.z
                    ),
                };
            }
        }

        // 只在已完成矩阵构建的数组内向前压紧，不按纹理重排。透明空位不再打断相邻批次。
        [BurstCompile]
        struct PrepareDrawsJob : IJob
        {
            public NativeArray<SpriteInstanceData> Instances;

            [ReadOnly]
            public NativeArray<byte> Opaque;

            [WriteOnly]
            public NativeArray<int4> Ranges;

            [WriteOnly]
            public NativeArray<int3> Summary;
            public int Count;
            public float HalfWidth;

            public void Execute()
            {
                int write = 0,
                    ranges = 0,
                    covered = 0;
                int4 run = default;
                for (int i = 0; i < Count; i++)
                {
                    var q = Instances[i];
                    if (!(q.color.w > 0))
                        continue;
                    int key = (int)q.params0.w;
                    int blend = q.params0.y > .5f ? 1 : 0;
                    // 只信任逐像素确认过的不透明贴图。半透明、旋转及加色层仍按原序混合。
                    if (blend == 0 && q.color.w == 1f && Opaque[(int)q.params0.x] != 0)
                    {
                        var m = q.objectToWorld;
                        if (
                            m.m01 == 0
                            && m.m10 == 0
                            && math.abs(m.m00) * .5f - math.abs(m.m03) >= HalfWidth
                            && math.abs(m.m11) * .5f - math.abs(m.m13) >= CanvasHeight * .5f
                        )
                        {
                            covered = 1;
                            write = ranges = 0;
                            run = default;
                        }
                    }
                    if (run.y == 0 || key != run.z || blend != run.w)
                    {
                        if (run.y != 0)
                            Ranges[ranges++] = run;
                        run = new int4(write, 0, key, blend);
                    }
                    if (write != i)
                        Instances[write] = q;
                    run.y++;
                    write++;
                }
                if (run.y != 0)
                    Ranges[ranges++] = run;
                Summary[0] = new int3(write, ranges, covered);
            }
        }

        Camera renderCamera;
        RenderTexture renderTexture;
        RenderTexture rasterSurface;

        // renderTexture 当前内容是否为图顶位于 UV V=0 的直接光栅布局。
        bool directRasterLayout;
        bool topOrigin;

        // 外部截图可能持续持有纹理，本曲余下时间保持正向输出。
        bool requireUprightTexture;

#if UNITY_EDITOR
        // 仅用于编辑器回归：0 跟随运行平台，1 强制直绘路径，-1 强制旧路翻转合成。
        internal int directRasterOverrideForTests = 0;
        internal long DirectRasterFrameCount { get; private set; }
        internal long LegacyFlipBlitCount { get; private set; }
#endif
        Texture underlayTexture;
        bool underlayEncoded;
        GameObject isolatedRoot;

        // ---- 引擎 (DOD 扁平化管线) ----
        SBFlatTimelineData _flatTimeline;
        SBTriggerRuntime triggerRuntime;

        enum PendingTriggerKind : byte
        {
            Named,
            HitSound,
            HitSamples,
        }

        struct PendingTrigger
        {
            public PendingTriggerKind Kind;
            public string Name;
            public double Time;
            public SampleSet Normal;
            public SampleSet Addition;
            public HitSoundType Sounds;
            public int CustomIndex;
            public List<HitSampleInfo> Samples;
        }

        readonly List<PendingTrigger> pendingTriggers = new List<PendingTrigger>(16);

        // ---- 视频 (VideoPlayer 直接解码到 RenderTexture) ----
        VideoPlayer videoPlayer;
        RenderTexture videoRT;
        bool hasVideo;
        int videoOffsetMs;

        // 普通/宽屏都以 (320,240) 为中心，禁止额外 X 平移。
        float _sbXOffset = 0f;

        // 音乐时间冻结检测（暂停时视频同步暂停，防止视频继续播放又被 drift seek 反复回跳）
        double _lastMusicTimeMs = -1;
        float _musicFrozenTimer = 0f;
        bool _videoSeekPending;
        bool _videoSpeedConfigured;
        bool _videoReachedEnd;
        float _nextVideoDriftSeekTime;

        // ---- 原尺寸纹理 ----
        readonly List<Texture2D> storyboardTextures = new List<Texture2D>();
        readonly SBSpriteBatches textureBatches = new SBSpriteBatches();
        SBTextureStream textureStream;
        Texture2D borrowedBackground;
        bool[] opaque;
        int opacityRevision;
        Dictionary<string, int> textureIndexMap;
        Vector2Int[] textureDimensions;
        bool isWidescreen;

        // ---- GPU 缓冲区 ----
        ComputeBuffer instanceBuffer;

        // ---- 共享资源 ----
        Material storyboardMaterial;
        CommandBuffer drawCommands;
        Mesh quadMesh;

        // ---- 状态 ----
        bool isRendering;

        internal double LatestEventTimeMs { get; private set; }
        internal double DeclaredEventTimeMs { get; private set; }
        bool canStopRendering;

        // 时钟相同且没有新触发、视频帧、换源或跳转时，保留已合成的 RT。
        bool framePending;
        double frameTime;
        double presentedTime = double.NaN;
        float VisibleHalfWidth =>
            isWidescreen ? CanvasHeight * .5f * RT_Width / RT_Height : CanvasWidth * .5f;

        // ---- Origin 偏移缓存 ----
        static readonly Vector2[] OriginOffsets = new Vector2[]
        {
            new Vector2(-0.5f, 0.5f), // [0] TopLeft（左上）
            new Vector2(0.0f, 0.0f), // [1] Centre（中心）
            new Vector2(-0.5f, 0.0f), // [2] CentreLeft（中左）
            new Vector2(0.5f, 0.5f), // [3] TopRight（右上）
            new Vector2(0.0f, -0.5f), // [4] BottomCentre（下中）
            new Vector2(0.0f, 0.5f), // [5] TopCentre（上中）
            new Vector2(-0.5f, 0.5f), // [6] Custom（自定义）→ 回退到 TopLeft（左上）
            new Vector2(0.5f, 0.0f), // [7] CentreRight（中右）
            new Vector2(-0.5f, -0.5f), // [8] BottomLeft（左下）
            new Vector2(0.5f, -0.5f), // [9] BottomRight（右下）
        };

        // =========================================================
        //  Job System 状态
        // =========================================================

        NativeArray<SpriteInputData> _jobInputs;
        NativeArray<SpriteInstanceData> _jobOutput;
        NativeArray<float2> _jobOriginOffsets;
        NativeArray<int4> _jobTextureDimensions;
        NativeArray<byte> _jobOpaque;
        NativeArray<int4> drawRanges;
        NativeArray<int3> drawSummary;
        int _jobActiveCount;
        bool _jobScheduled;
        JobHandle _jobHandle;
        int instanceCapacity;
        MaterialPropertyBlock drawProperties;
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int InstanceOffsetId = Shader.PropertyToID("_InstanceOffset");
        static readonly int TextureArrayId = Shader.PropertyToID("_SBTextureArray");
        static readonly int TexelSizeId = Shader.PropertyToID("_MainTex_TexelSize");
        static readonly int ViewProjectionId = Shader.PropertyToID("_StoryboardVP");

        // =========================================================
        //  生命周期
        // =========================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void AutoInitialize()
        {
            if (Instance == null)
            {
                var go = new GameObject("[StoryboardRenderer]");
                go.AddComponent<StoryboardRenderer>();
            }
        }

        void Awake()
        {
            if (Instance != null)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (Application.isPlaying)
                DontDestroyOnLoad(gameObject);

            drawProperties = new MaterialPropertyBlock();
            drawCommands = new CommandBuffer { name = "Storyboard ordered composition" };

            // Job System Persistent 预分配 (约束 2: 绝对禁止每帧 New/Dispose)
            InitializeJobSystem();
        }

        void InitializeJobSystem()
        {
            drawSummary = new NativeArray<int3>(1, Allocator.Persistent);

            // Origin offsets: 静态只读, Persistent
            _jobOriginOffsets = new NativeArray<float2>(OriginOffsets.Length, Allocator.Persistent);
            for (int i = 0; i < OriginOffsets.Length; i++)
                _jobOriginOffsets[i] = new float2(OriginOffsets[i].x, OriginOffsets[i].y);

            _jobScheduled = false;
        }

        void DisposeJobSystem()
        {
            CompleteJobs();
            ReleaseInstanceBuffers();
            if (_jobOriginOffsets.IsCreated)
                _jobOriginOffsets.Dispose();
            if (drawSummary.IsCreated)
                drawSummary.Dispose();
        }

        // =========================================================
        //  公开 API
        // =========================================================

        public void LoadStoryboard(
            SBStoryboard storyboard,
            string beatmapFolder,
            bool widescreen = false,
            string backgroundPath = null
        )
        {
            UnloadAll();
            requireUprightTexture = false;

            if (storyboard == null || storyboard.TotalElementCount == 0)
            {
                Debug.Log("[SBRenderer] Storyboard 为空，跳过加载");
                return;
            }

            SBDebugLog.Begin();
            try
            {
                SBDebugLog.Mem("LoadStoryboard 开始");
                SBDebugLog.Log($"元素数={storyboard.TotalElementCount}");

                // 宽屏 SB 不做坐标偏移：osu! 宽屏语义是「可见范围向两侧扩展到 ±107」，
                // 坐标原点仍在 640 游玩区左上角（320 仍为中心）。真实谱面验证：作者坐标按 640 空间书写，
                // 偏移 -107 会导致 SB 整体左移、与背景图错位（图层错位回归的根因）。
                _sbXOffset = 0f;
                isWidescreen = widescreen;

                EnsureCameraSetup();
                CacheRhythmGameManager();

                BuildTextures(storyboard, beatmapFolder);
                SBDebugLog.Mem("纹理加载完成");
                EnsureSBMaterial();

                // DOD 管线: 扁平化所有 SB 数据到 NativeArray
                _flatTimeline = SBTimelineFlattener.Flatten(
                    storyboard,
                    textureIndexMap,
                    textureDimensions
                );
                var lifetime = SBVisualLifetime.Analyze(storyboard, _flatTimeline, textureStream);
                LatestEventTimeMs = lifetime.LastVisibleMs;
                DeclaredEventTimeMs = lifetime.DeclaredEndMs;
                canStopRendering = lifetime.CanStopRendering;
                _flatTimeline.InitializeFrameIndex(lifetime.EndTimes);
                textureStream?.InitializeForPlayback(_flatTimeline, lifetime.EndTimes);
                UpdateNativeTextureDimensions();
                triggerRuntime = new SBTriggerRuntime(storyboard);
                SBDebugLog.Mem($"DOD 扁平化完成: {_flatTimeline.SpriteCount} sprites");

                EnsureInstanceCapacity(_flatTimeline.PeakSpriteCount);

                isRendering = true;

                // 当 Background 图层引用的正是该背景资源时, lazer 会替换预览背景图,
                // 即使该元素带有淡入命令、或出现时间晚得多也一样。
                string backgroundKey = NormalizeStoryboardPath(backgroundPath);
                if (backgroundKey.Length > 0)
                    foreach (var element in storyboard.Layers[(int)SBLayer.Background])
                        if (NormalizeStoryboardPath(element.ImagePath) == backgroundKey)
                        {
                            HolographicScreenManager.Instance?.HideBackgroundForSB();
                            break;
                        }

                SBDebugLog.Log(
                    $"[SBRenderer] 加载完成: {storyboard.TotalElementCount} 元素, {storyboardTextures.Count} 纹理"
                );
            }
            catch
            {
                UnloadStoryboard();
                throw;
            }
            finally
            {
                SBDebugLog.End();
            }
        }

        public void LoadVideo(string videoPath, int videoOffset)
        {
            if (string.IsNullOrEmpty(videoPath))
                return;

            UnloadVideo();
            hasVideo = true;
            isRendering = true; // 视频时间同步需要 Update 循环
            videoOffsetMs = videoOffset;

            // 纯视频模式也必须缓存 RhythmGameManager:
            // 否则 GetCurrentMusicTime 回退到 Time.time (游戏启动时间而非音乐时间),
            // targetVideoTime 远超视频长度 → SyncVideoTime 永远 Pause → 视频黑屏
            CacheRhythmGameManager();

            CreateVideoPlayer(videoPath);

            Debug.Log(
                $"[SBRenderer] 已加载视频: {System.IO.Path.GetFileName(videoPath)}, offset={videoOffset}ms"
            );
        }

        public void LoadVideoAndStoryboard(
            string videoPath,
            int videoOffset,
            SBStoryboard storyboard,
            string beatmapFolder,
            bool widescreen = false,
            string backgroundPath = null
        )
        {
            LoadStoryboard(storyboard, beatmapFolder, widescreen, backgroundPath);
            LoadVideo(videoPath, videoOffset);
        }

        public void UnloadStoryboard()
        {
            isRendering = false;
            LatestEventTimeMs = 0d;
            DeclaredEventTimeMs = 0d;
            canStopRendering = false;

            DiscardFrame();

            // 释放 DOD 扁平化数据
            if (_flatTimeline.Sprites.IsCreated)
                _flatTimeline.Dispose();
            _flatTimeline = default;
            underlayTexture = null;
            triggerRuntime = null;
            pendingTriggers.Clear();
            _jobActiveCount = 0;
            drawCommands?.Clear();
            drawProperties?.Clear();
            ClearRenderTexture();
            SetRasterLayout(false);
            // 截图或回退合成才需要的中间纹理，支持直绘的平台不跨曲占用显存。
            if (rasterSurface != null && SupportsDirectRaster())
                ReleaseRasterSurface();
            if (instanceCapacity > InitialInstanceCapacity)
                ReleaseInstanceBuffers();

            textureStream?.Dispose();
            textureStream = null;
            textureBatches.Dispose();
            foreach (var texture in storyboardTextures)
                if (texture != null && !ReferenceEquals(texture, borrowedBackground))
                    ReleaseObject(texture);
            storyboardTextures.Clear();
            borrowedBackground = null;
            opaque = null;
            textureDimensions = null;
            textureIndexMap?.Clear();
            if (_jobTextureDimensions.IsCreated)
                _jobTextureDimensions.Dispose();
            if (_jobOpaque.IsCreated)
                _jobOpaque.Dispose();

            if (storyboardMaterial != null)
            {
                ReleaseObject(storyboardMaterial);
                storyboardMaterial = null;
            }
        }

        public void UnloadVideo()
        {
            hasVideo = false;
            videoOffsetMs = 0;
            _lastMusicTimeMs = -1;
            _musicFrozenTimer = 0;
            _videoSeekPending = false;
            _videoSpeedConfigured = false;
            _videoReachedEnd = false;
            _nextVideoDriftSeekTime = 0;

            if (videoPlayer != null)
            {
                videoPlayer.Stop();
                ReleaseObject(videoPlayer.gameObject);
                videoPlayer = null;
            }

            if (videoRT != null)
            {
                videoRT.Release();
                ReleaseObject(videoRT);
                videoRT = null;
            }
        }

        public void UnloadAll()
        {
            UnloadStoryboard();
            UnloadVideo();
            cachedRGM = null;
        }

        public void ResetForRetry()
        {
            DiscardFrame();
            if (ShouldPresent())
                textureStream?.Seek(0d);
            else
                textureStream?.Suspend();
            pendingTriggers.Clear();
            SBTriggerRuntime.ClearHistory(ref _flatTimeline);
            _jobActiveCount = 0;
            drawCommands?.Clear();
            ClearRenderTexture();

            _lastMusicTimeMs = -1;
            _musicFrozenTimer = 0f;
            _videoSeekPending = false;
            _videoReachedEnd = false;
            _nextVideoDriftSeekTime = 0;
            if (videoPlayer != null)
            {
                if (videoPlayer.isPlaying)
                    videoPlayer.Pause();
                if (videoPlayer.isPrepared && hasVideo)
                    SeekVideoTime(0);
            }
            if (videoRT != null)
            {
                var previous = RenderTexture.active;
                RenderTexture.active = videoRT;
                GL.Clear(false, true, Color.clear);
                RenderTexture.active = previous;
            }
        }

        /// <summary>
        /// 前奏跳过后直接求目标帧，并让已准备或稍后准备的视频执行一次精确跳转。
        /// </summary>
        public void SeekToMusicTime(double musicTimeMs)
        {
            if (!isRendering)
                return;
            DiscardFrame();
            if (ShouldPresent())
                textureStream?.Seek(musicTimeMs);
            else
                textureStream?.Suspend();
            _lastMusicTimeMs = -1;
            _musicFrozenTimer = 0f;
            _videoSeekPending = true;
            if (hasVideo && videoPlayer != null && videoPlayer.isPrepared)
                SyncVideoTime(musicTimeMs);
            ProcessPendingTriggers();
            if (renderCamera != null && ShouldPresent())
                ScheduleStoryboardFrame(musicTimeMs);
        }

        void QueueTrigger(PendingTrigger trigger)
        {
            if (isRendering && triggerRuntime != null && triggerRuntime.HasTriggers)
                pendingTriggers.Add(trigger);
        }

        void ProcessPendingTriggers()
        {
            if (pendingTriggers.Count == 0 || triggerRuntime == null)
                return;
            DiscardFrame();

            for (int i = 0; i < pendingTriggers.Count; i++)
            {
                var trigger = pendingTriggers[i];
                switch (trigger.Kind)
                {
                    case PendingTriggerKind.Named:
                        triggerRuntime.FireNamed(ref _flatTimeline, trigger.Name, trigger.Time);
                        break;
                    case PendingTriggerKind.HitSound:
                        triggerRuntime.FireHitSound(
                            ref _flatTimeline,
                            trigger.Time,
                            trigger.Normal,
                            trigger.Addition,
                            trigger.Sounds,
                            trigger.CustomIndex
                        );
                        break;
                    case PendingTriggerKind.HitSamples:
                        triggerRuntime.FireHitSamples(
                            ref _flatTimeline,
                            trigger.Time,
                            trigger.Samples
                        );
                        break;
                }
            }
            pendingTriggers.Clear();
            SBTriggerRuntime.CompactInvalidated(ref _flatTimeline);
        }

        public void NotifyTrigger(string name, double time)
        {
            QueueTrigger(
                new PendingTrigger
                {
                    Kind = PendingTriggerKind.Named,
                    Name = name,
                    Time = time,
                }
            );
        }

        public void NotifyHitSound(
            SampleSet normal,
            SampleSet addition,
            HitSoundType sounds,
            int customIndex
        )
        {
            QueueTrigger(
                new PendingTrigger
                {
                    Kind = PendingTriggerKind.HitSound,
                    Time = GetCurrentMusicTime(),
                    Normal = normal,
                    Addition = addition,
                    Sounds = sounds,
                    CustomIndex = customIndex,
                }
            );
        }

        public void NotifyHitSamples(List<HitSampleInfo> samples)
        {
            QueueTrigger(
                new PendingTrigger
                {
                    Kind = PendingTriggerKind.HitSamples,
                    Time = GetCurrentMusicTime(),
                    Samples = samples,
                }
            );
        }

        public void SetUnderlay(Texture texture, bool encoded)
        {
            if (texture != underlayTexture || encoded != underlayEncoded)
                presentedTime = double.NaN;
            underlayTexture = texture;
            underlayEncoded = encoded;
        }

        internal void DetachBackground(Texture2D background)
        {
            if (ReferenceEquals(borrowedBackground, background))
                UnloadStoryboard();
            else if (ReferenceEquals(underlayTexture, background))
                SetUnderlay(null, false);
        }

        // 幕布可直接读取光栅结果。外部调用者始终拿到同一张正向纹理。
        internal RenderTexture GetOverlaySurface() => renderTexture;

        /// <summary>返回正向画面。调用后会保持本曲后续输出的朝向，供持续取帧。</summary>
        public RenderTexture GetRenderTexture()
        {
            requireUprightTexture = true;
            if (!directRasterLayout)
                return renderTexture;

            // 只转换已显示的画面，不提前完成等待 LateUpdate 的下一帧。
            if (!TryRestoreDisplayOrientation())
            {
                // 纹理刚丢失时不能把清空的结果记作已呈现，暂停同刻也要重画。
                presentedTime = double.NaN;
                ClearRenderTexture();
            }
            SetRasterLayout(false);
            return renderTexture;
        }

        bool TryRestoreDisplayOrientation()
        {
            if (renderTexture == null || !renderTexture.IsCreated())
                return false;
            var previous = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            var filter = renderTexture.filterMode;
            try
            {
                if (!EnsureRasterSurface())
                    return false;
                renderTexture.filterMode = FilterMode.Point;
                GL.sRGBWrite = false;
                Graphics.Blit(renderTexture, rasterSurface, new Vector2(1, -1), new Vector2(0, 1));
                Graphics.Blit(rasterSurface, renderTexture);
                return true;
            }
            catch (UnityException e)
            {
                Debug.LogWarning($"[SBRenderer] 无法恢复截图纹理，下一帧将重新合成。{e.Message}");
                return false;
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = srgb;
                renderTexture.filterMode = filter;
            }
        }

        public RenderTexture GetVideoRenderTexture() => videoRT;

        void CompleteJobs()
        {
            if (!_jobScheduled)
                return;
            _jobHandle.Complete();
            _jobScheduled = false;
        }

        void DiscardFrame()
        {
            CompleteJobs();
            framePending = false;
            presentedTime = double.NaN;
        }

        static bool ShouldPresent()
        {
            var settings = SettingsManager.Instance?.Settings;
            return settings == null
                || (
                    settings.enableStoryboard
                    && settings.enableStoryboardPlayback
                    && settings.storyboardScreenAlpha > 0f
                );
        }

        // 回到前台时，系统可能已经重建空白纹理。保留待绘制帧和触发历史，只让同刻缓存失效。
        void OnApplicationPause(bool paused)
        {
            if (!paused)
                InvalidateResumedFrame();
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused)
                InvalidateResumedFrame();
        }

        void InvalidateResumedFrame()
        {
            if (isRendering && SupportsDirectRaster())
                presentedTime = double.NaN;
        }

        void Update()
        {
            // 只有 Fail 图层时没有精灵，仍需合成底图及视频失败后的回退画面。
            if (!isRendering)
                return;
            double musicTime = GetCurrentMusicTime();
            // 暂停、隐藏时仍处理触发与视频时钟，恢复显示时不能丢失历史或沿用旧画面。
            ProcessPendingTriggers();
            if (hasVideo && videoPlayer != null && videoPlayer.isPrepared)
                SyncVideoTime(musicTime);
            if (renderCamera == null || storyboardMaterial == null)
                return;
            if (!ShouldPresent())
            {
                DiscardFrame();
                textureStream?.Suspend();
                return;
            }

            if (framePending && musicTime == frameTime)
                return;
            if (
                !framePending
                && !hasVideo
                && !(underlayTexture is RenderTexture)
                && renderTexture.IsCreated()
                && (directRasterLayout || rasterSurface == null || rasterSurface.IsCreated())
                && (
                    musicTime == presentedTime
                    || (
                        canStopRendering
                        && musicTime >= LatestEventTimeMs
                        && presentedTime >= LatestEventTimeMs
                    )
                )
            )
            {
                if (canStopRendering && musicTime >= LatestEventTimeMs)
                    textureStream?.Trim(musicTime);
                return;
            }
            ScheduleStoryboardFrame(musicTime);
        }

        void ScheduleStoryboardFrame(double musicTime)
        {
            CompleteJobs();
            if (storyboardMaterial == null || renderTexture == null)
                return;
            framePending = false;
            try
            {
                PrepareFrame(musicTime);
                framePending = true;
            }
            catch
            {
                DiscardFrame();
                throw;
            }
        }

        void PrepareFrame(double musicTime)
        {
            frameTime = musicTime;
            _jobActiveCount = 0;
            // 没有可提交精灵也必须在下一次合成时清空旧画面并保留底图。
            if (
                storyboardTextures.Count == 0
                || (
                    canStopRendering
                    && musicTime >= LatestEventTimeMs
                    && DeclaredEventTimeMs > LatestEventTimeMs
                )
            )
            {
                textureStream?.Trim(musicTime);
                return;
            }
            textureStream?.Advance(musicTime);
            _jobActiveCount = _flatTimeline.PrepareFrame(musicTime);
            if (_jobActiveCount == 0)
                return;
            EnsureInstanceCapacity(_jobActiveCount);
            if (textureStream != null && textureStream.Revision != opacityRevision)
                UpdateOpacity();

            _jobHandle = _flatTimeline.ScheduleEvaluation(
                musicTime,
                _sbXOffset,
                _jobInputs,
                _jobActiveCount
            );
            _jobScheduled = true;
            var buildJob = new BuildInstanceJob
            {
                Inputs = _jobInputs,
                OriginOffsets = _jobOriginOffsets,
                TextureDimensions = _jobTextureDimensions,
                Output = _jobOutput,
                CanvasW = CanvasWidth,
                CanvasH = CanvasHeight,
                HalfWidth = VisibleHalfWidth,
                IsolatedY = 0f,
                InputCount = _jobActiveCount,
            };
            _jobHandle = buildJob.Schedule(_jobActiveCount, 256, _jobHandle);
            if (_jobActiveCount > 128)
                _jobHandle = PrepareDraws().Schedule(_jobHandle);
        }

        PrepareDrawsJob PrepareDraws() =>
            new PrepareDrawsJob
            {
                Instances = _jobOutput,
                Count = _jobActiveCount,
                Opaque = _jobOpaque,
                Ranges = drawRanges,
                Summary = drawSummary,
                HalfWidth = VisibleHalfWidth,
            };

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 捕获始终按请求的精确时刻重新求值，独立于用户的幕布显隐和暂停缓存。
        public void RenderAtTime(double milliseconds)
        {
            if (!isRendering)
                return;
            requireUprightTexture = true;
            ProcessPendingTriggers();
            ScheduleStoryboardFrame(milliseconds);
            FinishFrame();
        }
#endif

        void LateUpdate()
        {
            if (!isRendering || !framePending)
                return;
            if (!ShouldPresent())
            {
                DiscardFrame();
                textureStream?.Suspend();
                return;
            }
            FinishFrame();
        }

        void FinishFrame()
        {
            CompleteJobs();
            if (!framePending)
                return;
            framePending = false;
            // 纹理重建后提交仍可能失败，只有成功绘制的帧才可在暂停或尾奏时复用。
            presentedTime = double.NaN;
            if (_jobActiveCount <= 128)
                PrepareDraws().Execute();
            if (RenderInstances())
                presentedTime = frameTime;
        }

        internal bool IsDirectRasterSurface(Texture texture) =>
            directRasterLayout && ReferenceEquals(texture, renderTexture);

        void SetRasterLayout(bool direct)
        {
            if (directRasterLayout == direct)
                return;
            directRasterLayout = direct;
            var screen = HolographicScreenManager.Instance;
            if (screen != null)
                screen.SyncStoryboardSurfaceLayout();
        }

        bool CanRenderDirectToScreen()
        {
            if (!topOrigin || requireUprightTexture || !SupportsDirectRaster())
                return false;
            var screen = HolographicScreenManager.Instance;
            return screen != null && screen.IsStoryboardSurfaceBound(renderTexture);
        }

        static bool IsDirectRasterRuntimePlatform(RuntimePlatform platform) =>
            platform == RuntimePlatform.Android
            || platform == RuntimePlatform.WindowsPlayer
            || platform == RuntimePlatform.WindowsEditor;

        bool SupportsDirectRaster()
        {
#if UNITY_EDITOR
            if (directRasterOverrideForTests > 0)
                return true;
            if (directRasterOverrideForTests < 0)
                return false;
#endif
            return IsDirectRasterRuntimePlatform(Application.platform);
        }

        bool EnsureRasterSurface()
        {
            if (rasterSurface == null)
            {
                rasterSurface = new RenderTexture(renderTexture.descriptor)
                {
                    name = "Storyboard display raster",
                    filterMode = FilterMode.Point,
                };
            }
            return rasterSurface.IsCreated() || rasterSurface.Create();
        }

        bool RenderInstances()
        {
            if (renderTexture == null || storyboardMaterial == null)
                return false;
            if (!renderTexture.IsCreated() && !renderTexture.Create())
                return false;
            bool direct = CanRenderDirectToScreen();
            bool flip = topOrigin && !direct;
            if (flip && !EnsureRasterSurface())
                return false;
            var summary = drawSummary[0];
            drawCommands.Clear();
            drawCommands.SetRenderTarget(flip ? rasterSurface : renderTexture);
            drawCommands.SetViewport(new Rect(0, 0, renderTexture.width, renderTexture.height));
            drawCommands.ClearRenderTarget(false, true, Color.black);
            if (summary.x > 0)
                instanceBuffer.SetData(_jobOutput, 0, 0, summary.x);
            storyboardMaterial.SetBuffer("_InstanceData", instanceBuffer);
            // 在顶点变换前抵消隔离用的平移, 避免过大的世界坐标
            // 在半像素边界处被取整。
            var view = renderCamera.worldToCameraMatrix * Matrix4x4.Translate(IsolatedPosition);
            var vp = GL.GetGPUProjectionMatrix(renderCamera.projectionMatrix, false) * view;
            // 普通谱的左右遮罩外仍显示底图，只有宽屏才允许整层略去。
            if (underlayTexture != null && (!isWidescreen || summary.z == 0))
            {
                drawProperties.Clear();
                drawProperties.SetTexture(MainTexId, underlayTexture);
                drawProperties.SetFloat("_UnderlayEncoded", underlayEncoded ? 1 : 0);
                drawCommands.DrawMesh(
                    quadMesh,
                    Matrix4x4.identity,
                    storyboardMaterial,
                    0,
                    2,
                    drawProperties
                );
            }
            if (!isWidescreen)
            {
                float width = renderTexture.height * (4f / 3f);
                drawCommands.EnableScissorRect(
                    new Rect((renderTexture.width - width) * 0.5f, 0, width, renderTexture.height)
                );
            }
            for (int i = 0; i < summary.y; i++)
            {
                var range = drawRanges[i];
                int key = range.z;
                Texture source;
                if (key < 0)
                    source = textureBatches.Page(key);
                else
                    source =
                        textureStream != null ? textureStream.Get(key) : storyboardTextures[key];
                if (source == null)
                    continue;
                drawProperties.Clear();
                drawProperties.SetTexture(key < 0 ? TextureArrayId : MainTexId, source);
                drawProperties.SetVector(
                    TexelSizeId,
                    new Vector4(1f / source.width, 1f / source.height, source.width, source.height)
                );
                drawProperties.SetInt(InstanceOffsetId, range.x);
                drawProperties.SetMatrix(ViewProjectionId, vp);
                drawCommands.DrawMeshInstancedProcedural(
                    quadMesh,
                    0,
                    storyboardMaterial,
                    key < 0 ? range.w + 3 : range.w,
                    range.y,
                    drawProperties
                );
            }
            if (!isWidescreen)
                drawCommands.DisableScissorRect();
            // 翻转几何会改变半像素处的边缘归属。直接显示时只翻转幕布与映光的取样方向。
            if (flip)
            {
                drawCommands.Blit(
                    rasterSurface,
                    renderTexture,
                    new Vector2(1, -1),
                    new Vector2(0, 1)
                );
#if UNITY_EDITOR
                LegacyFlipBlitCount++;
#endif
            }
            // 显式的命令顺序绕过 URP 的透明排序与 LightMode 选择。
            var previousTarget = RenderTexture.active;
            bool previousSRGB = GL.sRGBWrite;
            try
            {
                GL.sRGBWrite = false;
                Graphics.ExecuteCommandBuffer(drawCommands);
            }
            finally
            {
                RenderTexture.active = previousTarget;
                GL.sRGBWrite = previousSRGB;
            }
            SetRasterLayout(direct);
#if UNITY_EDITOR
            if (direct)
                DirectRasterFrameCount++;
#endif
            return true;
        }

        void ClearRenderTexture()
        {
            if (renderTexture == null)
                return;
            var previous = RenderTexture.active;
            RenderTexture.active = renderTexture;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = previous;
        }

        void EnsureInstanceCapacity(int required)
        {
            required = Mathf.Max(InitialInstanceCapacity, required);
            if (required <= instanceCapacity)
                return;
            CompleteJobs();
            // 所有新缓冲都就绪后再替换。扩容失败不影响后续曲目的原有容量。
            int capacity = Mathf.NextPowerOfTwo(required);
            NativeArray<int4> ranges = default;
            NativeArray<SpriteInputData> inputs = default;
            NativeArray<SpriteInstanceData> output = default;
            ComputeBuffer buffer;
            try
            {
                ranges = new NativeArray<int4>(capacity, Allocator.Persistent);
                inputs = new NativeArray<SpriteInputData>(capacity, Allocator.Persistent);
                output = new NativeArray<SpriteInstanceData>(capacity, Allocator.Persistent);
                buffer = new ComputeBuffer(capacity, InstanceDataStride);
            }
            catch
            {
                if (ranges.IsCreated)
                    ranges.Dispose();
                if (inputs.IsCreated)
                    inputs.Dispose();
                if (output.IsCreated)
                    output.Dispose();
                throw;
            }
            ReleaseInstanceBuffers();
            instanceCapacity = capacity;
            drawRanges = ranges;
            _jobInputs = inputs;
            _jobOutput = output;
            instanceBuffer = buffer;
        }

        void ReleaseInstanceBuffers()
        {
            if (drawRanges.IsCreated)
                drawRanges.Dispose();
            if (_jobInputs.IsCreated)
                _jobInputs.Dispose();
            if (_jobOutput.IsCreated)
                _jobOutput.Dispose();
            instanceBuffer?.Release();
            instanceBuffer = null;
            instanceCapacity = 0;
        }

        void UpdateOpacity()
        {
            for (int i = 0; i < opaque.Length; i++)
                _jobOpaque[i] = opaque[i] ? (byte)1 : (byte)0;
            opacityRevision = textureStream?.Revision ?? 0;
        }

        void UpdateNativeTextureDimensions()
        {
            int count = textureDimensions.Length;
            _jobTextureDimensions = new NativeArray<int4>(count, Allocator.Persistent);
            _jobOpaque = new NativeArray<byte>(count, Allocator.Persistent);
            for (int i = 0; i < count; i++)
                _jobTextureDimensions[i] = new int4(
                    textureDimensions[i].x,
                    textureDimensions[i].y,
                    i,
                    0
                );
            UpdateOpacity();
            if (textureStream == null)
                textureBatches.Group(
                    _flatTimeline,
                    storyboardTextures,
                    storyboardMaterial,
                    _jobTextureDimensions
                );
        }

        // =========================================================
        //  视频渲染 (Graphics.DrawMesh, 无 GameObject)
        // =========================================================

        void CreateVideoPlayer(string videoPath)
        {
            var vpGo = new GameObject("[SB_VideoPlayer]");
            vpGo.transform.SetParent(transform);

            string normalizedPath = videoPath.Replace('\\', '/');
            // Windows MediaFoundation 对 file:// URL 的 %XX 编码不解码 (Unity 已知问题),
            // 会把编码后的字符串当文件路径直接打开 → "empty file"。
            // 正确做法: 直接传裸绝对路径 (不加 file:/// 前缀, 不做 URL 编码),
            // MediaFoundation/ExoPlayer 均将裸路径当本地文件打开, 空格/括号/日文均安全。
            string url = normalizedPath;

            // 创建 videoRT, 由 VideoPlayer 直接解码写入 (内部完成 YUV→RGB 转换, 跨平台稳定)
            videoRT = new RenderTexture(RT_Width, RT_Height, 0, RenderTextureFormat.ARGB32);
            videoRT.Create();

            videoPlayer = vpGo.AddComponent<VideoPlayer>();
            videoPlayer.source = VideoSource.Url;
            videoPlayer.url = url;
            videoPlayer.playOnAwake = false;
            videoPlayer.isLooping = false; // osu! 视频只播放一次, 不循环 (末帧冻结)
            videoPlayer.skipOnDrop = true;
            videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            videoPlayer.targetTexture = videoRT;

            videoPlayer.errorReceived += FallBackToBackground;
            videoPlayer.loopPointReached += vp =>
            {
                if (vp == videoPlayer)
                    _videoReachedEnd = true;
            };

            videoPlayer.prepareCompleted += (vp) =>
            {
                // 不在此自动 Play: 由 SyncVideoTime 根据音乐时间接管启停, 避免视频早于音乐开播
                Debug.Log(
                    $"[SBRenderer] 视频准备完成: {vp.width}x{vp.height}, 时长={vp.length:F1}s"
                );
            };

            videoPlayer.Prepare();
            Debug.Log(
                $"[SBRenderer] VideoPlayer 已创建: {url}, RT={videoRT.width}x{videoRT.height}"
            );
        }

        void FallBackToBackground(VideoPlayer player, string reason)
        {
            if (!hasVideo || player != videoPlayer)
                return;

            hasVideo = false;
            if (player.isPlaying)
                player.Pause();
            Debug.LogWarning($"[SBRenderer] {reason}，回退显示谱面背景");
            HolographicScreenManager.Instance?.OnVideoLoadFailed();
        }

        bool ConfigureVideoSpeed()
        {
            _videoSpeedConfigured = true;
            float speed = cachedRGM != null ? cachedRGM.PlaybackSpeed : 1f;
            if (Mathf.Approximately(speed, 1f))
                return true;

            try
            {
                if (videoPlayer.canSetPlaybackSpeed)
                {
                    videoPlayer.playbackSpeed = speed;
                    if (hasVideo && Mathf.Approximately(videoPlayer.playbackSpeed, speed))
                        return true;
                }
            }
            catch (System.Exception e)
            {
                FallBackToBackground(videoPlayer, $"视频设置倍速失败: {e.Message}");
                return false;
            }

            FallBackToBackground(videoPlayer, $"视频解码器不支持 {speed:F2} 倍速");
            return false;
        }

        // 跳转只改变解码目标。舞台要等解码器实际走到目标附近，不能把尚未替换的旧画面再次映到地板。
        internal bool HasStageVideoFrame(double songSeconds)
        {
            if (!hasVideo || videoPlayer == null)
                return true;
            double target = songSeconds - videoOffsetMs * .001;
            if (target < 0)
                return true;
            if (!videoPlayer.isPrepared || _videoSeekPending || videoPlayer.frame < 0)
                return false;
            if (videoPlayer.length > 0)
                target = math.min(target, videoPlayer.length);
            // 与视频播放的漂移容差一致，低帧率素材额外允许一帧时差。
            double tolerance =
                videoPlayer.frameRate > 0 ? math.max(.3, 1.0 / videoPlayer.frameRate) : .3;
            return math.abs(videoPlayer.time - target) <= tolerance;
        }

        void SeekVideoTime(double time)
        {
            if (!videoPlayer.canSetTime)
                return;

            // seek 是异步的，先让解码器出帧，再根据偏差决定是否需要下一次校正。
            _nextVideoDriftSeekTime = Time.unscaledTime + 0.5f;
            videoPlayer.time = time;
        }

        void SyncVideoTime(double musicTimeMs)
        {
            if (!_videoSpeedConfigured && !ConfigureVideoSpeed())
                return;

            // 音乐时间冻结检测（暂停）：冻结超过 0.15s 就同步暂停视频，
            // 否则视频继续播放、每 0.3s 被 drift seek 回跳，暂停期反复跳帧
            bool timeFrozen =
                _lastMusicTimeMs >= 0 && math.abs(musicTimeMs - _lastMusicTimeMs) < 0.01;
            _lastMusicTimeMs = musicTimeMs;
            _musicFrozenTimer = timeFrozen ? _musicFrozenTimer + Time.unscaledDeltaTime : 0f;
            if ((cachedRGM != null && cachedRGM.IsPaused) || _musicFrozenTimer > 0.15f)
            {
                if (videoPlayer.isPlaying)
                    videoPlayer.Pause();
                return;
            }

            // osu! 语义: 视频在 map 时间到达 offset 时开始播放 → videoTime = mapTime - offset
            double targetVideoTime = (musicTimeMs - videoOffsetMs) / 1000.0;

            if (targetVideoTime < 0)
            {
                if (videoPlayer.isPlaying)
                    videoPlayer.Pause();
                if (_videoSeekPending)
                    SeekVideoTime(0);
                _videoSeekPending = false;
                return;
            }

            // osu! 视频只播放一次: 超出视频时长后停在末帧 (不 seek, 避免 MediaFoundation 报错)
            double videoLength = videoPlayer.length;
            if (videoLength > 0 && targetVideoTime >= videoLength)
            {
                if (videoPlayer.isPlaying)
                    videoPlayer.Pause();
                // 显式跳过可能直接越过整个视频，不能把前奏的旧帧留到末尾。
                if (_videoSeekPending)
                    SeekVideoTime(math.max(0, videoLength - 0.05));
                _videoSeekPending = false;
                return;
            }

            if (_videoReachedEnd && !_videoSeekPending)
                return;
            _videoReachedEnd = false;

            if (!videoPlayer.isPlaying)
                videoPlayer.Play();

            // 阈值 0.3s: skipOnDrop 下 videoPlayer.time 有抖动, 过小阈值会导致频繁 seek 卡顿
            double drift = videoPlayer.time - targetVideoTime;
            if (
                _videoSeekPending
                || (Time.unscaledTime >= _nextVideoDriftSeekTime && math.abs(drift) > 0.3)
            )
            {
                SeekVideoTime(
                    videoLength > 0
                        ? math.clamp(targetVideoTime, 0, math.max(0, videoLength - 0.05))
                        : math.max(0, targetVideoTime)
                );
            }
            _videoSeekPending = false;
        }

        // =========================================================
        //  纹理数组打包
        // =========================================================

        void BuildTextures(SBStoryboard storyboard, string beatmapFolder)
        {
            textureIndexMap = new Dictionary<string, int>();
            textureDimensions = System.Array.Empty<Vector2Int>();
            storyboardTextures.Clear();

            var paths = new List<string>();
            var pathSet = new HashSet<string>();
            foreach (var element in storyboard.GetAllElementsInRenderOrder())
            {
                if (string.IsNullOrEmpty(element.ImagePath))
                    continue;
                int frameCount = element is SBStoryboardAnimation animation
                    ? animation.FrameCount
                    : 1;
                for (int frame = 0; frame < frameCount; frame++)
                {
                    string relativePath = element is SBStoryboardAnimation animated
                        ? animated.BuildFramePath(frame)
                        : element.ImagePath;
                    string key = NormalizeStoryboardPath(relativePath);
                    if (!string.IsNullOrEmpty(key) && pathSet.Add(key))
                        paths.Add(relativePath);
                }
            }

            var screen = HolographicScreenManager.Instance;
            borrowedBackground = screen?.LoadedBackground;
            textureStream = SBTextureStream.Load(
                paths,
                beatmapFolder,
                storyboardTextures,
                textureIndexMap,
                out textureDimensions,
                out opaque,
                screen?.LoadedBackgroundPath,
                borrowedBackground
            );
        }

        static string NormalizeStoryboardPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return string.Empty;
            return path.Replace('\\', '/').Trim().Trim('"').ToLowerInvariant();
        }

        internal static string ResolveStoryboardAssetPath(
            string beatmapFolder,
            string relativePath
        ) => BeatmapAssetPath.ResolveMediaFile(beatmapFolder, relativePath);

        internal static Texture2D LoadTexture(string path) => SBTextureStream.LoadTexture(path);

        // =========================================================
        //  共享资源创建
        // =========================================================

        void EnsureSBMaterial()
        {
            if (storyboardMaterial != null)
                return;
            var shader = Shader.Find("OsuVR/SBInstanced");
            if (shader == null || !shader.isSupported)
                throw new System.NotSupportedException(
                    "Storyboard shader is unavailable on this graphics backend"
                );
            storyboardMaterial = new Material(shader) { enableInstancing = true };
        }

        Mesh EnsureQuadMesh()
        {
            if (quadMesh != null)
                return quadMesh;

            quadMesh = new Mesh();
            quadMesh.name = "SB_InstancedQuad";

            quadMesh.vertices = new Vector3[]
            {
                new Vector3(-0.5f, -0.5f, 0),
                new Vector3(-0.5f, 0.5f, 0),
                new Vector3(0.5f, 0.5f, 0),
                new Vector3(0.5f, -0.5f, 0),
            };
            quadMesh.uv = new Vector2[]
            {
                new Vector2(0, 0),
                new Vector2(0, 1),
                new Vector2(1, 1),
                new Vector2(1, 0),
            };
            quadMesh.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
            quadMesh.RecalculateNormals();

            return quadMesh;
        }

        // =========================================================
        //  相机和渲染管线搭建
        // =========================================================

        void EnsureCameraSetup()
        {
            if (renderCamera != null)
            {
                renderCamera.aspect = RT_Width / (float)RT_Height;
                return;
            }

            EnsureQuadMesh();

            isolatedRoot = new GameObject("[SB_IsolatedRoot]");
            isolatedRoot.transform.SetParent(transform);
            isolatedRoot.transform.position = IsolatedPosition;

            var camGo = new GameObject("[SB_Camera]");
            camGo.transform.SetParent(isolatedRoot.transform);
            camGo.transform.localPosition = new Vector3(0, 0, -10);

            renderCamera = camGo.AddComponent<Camera>();
            renderCamera.orthographic = true;
            renderCamera.orthographicSize = CanvasHeight * 0.5f;
            renderCamera.aspect = RT_Width / (float)RT_Height;
            renderCamera.nearClipPlane = -100f;
            renderCamera.farClipPlane = 100f;
            renderCamera.cullingMask = 0;
            renderCamera.clearFlags = CameraClearFlags.SolidColor;
            renderCamera.backgroundColor = new Color(0f, 0f, 0f, 0f); // 透明黑: 预乘管线要求 rgb 也为 0
            renderCamera.stereoTargetEye = StereoTargetEyeMask.None;

            renderTexture = new RenderTexture(
                RT_Width,
                RT_Height,
                0,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear
            );
            renderTexture.name = "Storyboard encoded RGB";
            renderTexture.wrapMode = TextureWrapMode.Clamp;
            renderTexture.filterMode = FilterMode.Bilinear;
            renderTexture.antiAliasing = 1;
            renderTexture.Create();
            topOrigin = SystemInfo.graphicsUVStartsAtTop;
            // 支持直绘的平台按需创建中间翻转纹理，非目标平台沿用旧路预分配。
            if (topOrigin && !SupportsDirectRaster())
                EnsureRasterSurface();
            renderCamera.targetTexture = renderTexture;
            renderCamera.enabled = false; // 有序合成器使用同一套投影矩阵。
            ClearRenderTexture();

            // 后处理: 确保模糊/bloom等效果烘焙进 SB RenderTexture
            var ppLayer = camGo.AddComponent<PostProcessLayer>();
            ppLayer.volumeTrigger = camGo.transform;
            ppLayer.volumeLayer = ~0; // 检测所有 Volume
            ppLayer.antialiasingMode = PostProcessLayer.Antialiasing.None;
        }

        // =========================================================
        //  音乐时间获取
        // =========================================================

        RhythmGameManager cachedRGM;

        void CacheRhythmGameManager()
        {
            if (cachedRGM == null)
                cachedRGM = FindFirstObjectByType<RhythmGameManager>();
        }

        double GetCurrentMusicTime()
        {
            // 惰性重查: 场景切换后缓存可能失效 (Unity 假 null), 确保视频/SB 时间基准正确
            if (cachedRGM == null)
                cachedRGM = FindFirstObjectByType<RhythmGameManager>();
            if (cachedRGM != null)
                return cachedRGM.currentMusicTimeMs;
            return Time.time * 1000.0;
        }

        // =========================================================
        //  清理
        // =========================================================

        internal static void ReleaseObject(UnityEngine.Object value)
        {
            if (value == null)
                return;
            if (Application.isPlaying)
                Destroy(value);
            else
                DestroyImmediate(value);
        }

        void ReleaseRasterSurface()
        {
            if (rasterSurface == null)
                return;
            rasterSurface.Release();
            ReleaseObject(rasterSurface);
            rasterSurface = null;
        }

        void OnDestroy()
        {
            UnloadAll();

            DisposeJobSystem();

            drawCommands?.Release();

            if (renderTexture != null)
            {
                renderTexture.Release();
                ReleaseObject(renderTexture);
            }

            ReleaseRasterSurface();
            if (quadMesh != null)
                ReleaseObject(quadMesh);

            if (Instance == this)
                Instance = null;
        }
    }
}
