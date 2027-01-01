using System.Collections.Generic;
using UnityEngine;

namespace OsuVR
{
    /// <summary>
    /// 大厅与演奏舞台共用星幕、灯组和地平面。演奏时由频谱驱动双弧和直线灯槽。
    /// </summary>
    [ExecuteAlways]
    public class ClubGridStage : StageVariantBase
    {
        [Header("地面网格")]
        public float gridSize = 14f;
        public float gridStep = 1f;
        public float gridLineWidth = 0.02f;
        public bool showOuterGrid = true;
        public float outerGridSize = 26f;
        public float outerGridLineWidth = 0.03f;
        public bool showCeilingGrid = true;
        public float ceilingHeight = 6f;

        [Header("地平线光幕")]
        [Tooltip("地平线光幕（近处那一层）。默认关闭")]
        public bool showHorizon = false;
        public float horizonRadius = 15f;
        public float horizonHeight = 8f;

        [Range(60f, 340f)]
        public float horizonArc = 240f;
        public bool showSecondHorizon = false;
        public float secondHorizonRadius = 21f;
        public float secondHorizonHeight = 12f;

        [Header("悬浮光环")]
        [Range(0, 8)]
        public int ringCount = 0;
        public float ringThickness = 0.06f;
        public float ringDepth = 8.5f;
        public float ringBaseHeight = 3.0f;
        public float ringHeightSpan = 4.6f;

        [Range(0.3f, 1.2f)]
        public float ringInnerScale = 0.42f;

        [Range(1f, 1.8f)]
        public float ringOuterScale = 1.25f;
        public float ringSpinSpeed = 10f;

        [Header("天光柱")]
        public bool showSkyBeam = true;
        public float skyBeamRadius = 1.9f;
        public float skyBeamHeight = 12f;
        public float skyBeamZ = 15f;
        public float skyBeamBaseRadius = 4.5f;

        [Header("整体布局")]
        [Tooltip("光环的推远倍数")]
        public float ringScale = 5f;

        [Tooltip("天光柱的推远倍数")]
        public float beamScale = 2f;

        [Tooltip("其余元素（网格/地平线）的距离倍数，默认 1 保持不变")]
        public float layoutScale = 1f;

        [Tooltip("整体不透明度（乘到所有灯光亮度上）")]
        [Range(0.05f, 1f)]
        public float opacity = 0.45f;

        [Header("音乐动态")]
        [Tooltip("地面与顶棚网格的节拍动态倍率，不改变静态底亮度")]
        [Range(0f, 6f)]
        public float pulseVisibility = 6f;

        [Tooltip("中间光柱的 AudioLink 频谱增益，适配真实音频较小的频谱量级")]
        [Range(0f, 12f)]
        public float audioVisibility = 3f;

        [Header("微尘")]
        public bool showSparkles = true;
        public int sparkleCount = 900;
        public float sparkleBaseRate = 60f;

        Material _matGrid;
        Material _matOuterGrid;
        Material _matHorizon;
        Material _matHorizon2;
        Material _matRing;
        Material _matSky;
        Material _matSkyBase;
        Material _matSkyGlow;
        Material _matSparkles;
        readonly List<Transform> _rings = new List<Transform>();
        readonly List<float> _ringBaseY = new List<float>();
        ParticleSystem _sparkles;
        ParticleSystem.EmissionModule _sparkleEmission;
        float _sparkleRateBase;
        private SpectrumStage spectrumStage;
        private EtherAtrium atrium;
        private Texture2D atriumPalette;
        private Texture2D stagePalette;
        private Material sky;
#if UNITY_ANDROID || UNITY_EDITOR
        private MeshRenderer skyRenderer;
        private MeshFilter skyFilter;
        private Mesh skyMesh;
        private Texture2D skyTexture;
        private Shader skyShader;
        private static readonly int SkyMapId = Shader.PropertyToID("_BaseMap");

        // 只认本舞台实际创建的整球和贴图。材质、网格或贴图被替换时保留原有星云绘制。
        internal MeshRenderer OpaqueSky
        {
            get
            {
                if (
                    !isActiveAndEnabled
                    || !skyRenderer
                    || !skyFilter
                    || !skyMesh
                    || !skyTexture
                    || skyFilter.sharedMesh != skyMesh
                    || !sky
                    || sky.shader != skyShader
                    || skyRenderer.sharedMaterial != sky
                    || sky.GetTexture(SkyMapId) != skyTexture
                )
                    return null;
                return skyRenderer;
            }
        }
#endif
        private GameObject performance;
        private int dustRevision;

        // 地板衬在零高度的平台下方一层，足以分离深度精度造成的共面闪烁。
        private static readonly Vector3 GlassOffset = Vector3.down * SpectrumStageGeometry.Inlay;

        protected override void ClearStage()
        {
            atrium?.Hide();
            atrium = null;
            DestroySafe(atriumPalette);
            atriumPalette = null;
            spectrumStage?.Dispose();
            spectrumStage = null;
            sky = null;
#if UNITY_ANDROID || UNITY_EDITOR
            skyRenderer = null;
            skyFilter = null;
            skyMesh = null;
            skyTexture = null;
            skyShader = null;
#endif
            performance = null;
            DestroySafe(stagePalette);
            stagePalette = null;
            base.ClearStage();
        }

        private void BuildSpectrumStage()
        {
            var skyMap = Resources.Load<Texture2D>("Stage/EtherSky");
            if (skyMap != null)
            {
                sky = NewGlow(Color.white, false, skyMap, "EtherSky");
                var dome = AddMesh(
                    "EtherSky",
                    NewMesh(EtherSky.Create()),
                    sky,
                    new Vector3(0f, 2.46f, 0f),
                    Quaternion.identity
                );
#if UNITY_ANDROID || UNITY_EDITOR
                if (sky.shader.name == "Universal Render Pipeline/Unlit")
                {
                    skyRenderer = dome.GetComponent<MeshRenderer>();
                    skyFilter = dome.GetComponent<MeshFilter>();
                    skyMesh = skyFilter.sharedMesh;
                    skyTexture = skyMap;
                    skyShader = sky.shader;
                }
#endif
                performance = AddEmpty("Performance", Vector3.zero, Quaternion.identity);
            }
            stagePalette = new Texture2D(
                SpectrumStageGeometry.PaletteWidth,
                SpectrumStageGeometry.PaletteHeight,
                TextureFormat.RGBA32,
                false
            )
            {
                name = "SpectrumStage_Palette",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            var mirror = Resources.Load<Cubemap>("Stage/Nocturne");
            var probe = AddEmpty("StageReflection", new Vector3(0, 12, 20), Quaternion.identity)
                .AddComponent<ReflectionProbe>();
            probe.enabled = false;
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom;
            probe.customBakedTexture = mirror;
            probe.size = new Vector3(155, 88, 138);
            probe.blendDistance = 0f;
            probe.intensity = .56f;
            probe.cullingMask = 0;
            var lit = mirror != null ? Shader.Find("Universal Render Pipeline/Lit") : null;
            MeshFilter Part(
                string name,
                bool glow,
                bool shaft = false,
                bool hall = false,
                Texture2D map = null
            )
            {
                var mesh = NewMesh(new Mesh { name = name, hideFlags = HideFlags.DontSave });
                var palette =
                    map != null ? map
                    : hall ? atriumPalette
                    : stagePalette;
                var material = NewGlow(Color.white, glow, palette, name);
                if (!glow && lit != null)
                {
                    material.shader = lit;
                    material.SetTexture("_BaseMap", palette);
                    material.SetFloat("_Metallic", hall ? .842f : .70f);
                    material.SetFloat("_Smoothness", hall ? .721f : .765f);
                }
                material.SetColor(
                    "_BaseColor",
                    glow ? new Color(2.55f, 2.55f, 2.55f, 1f) : new Color(.46f, .53f, .65f, 1)
                );
                if (glow)
                {
                    material.SetFloat("_Blend", 2f);
                    // 光束和频谱光迹置于动态幕布之前，避免覆盖歌词和视频。
                    material.SetFloat("_QueueOffset", shaft || hall ? -120f : 20f);
                    material.renderQueue = shaft || hall ? 2880 : 3020;
                    material.SetInt(
                        "_Cull",
                        (int)(
                            shaft
                                ? UnityEngine.Rendering.CullMode.Off
                                : UnityEngine.Rendering.CullMode.Back
                        )
                    );
                }
                var go = AddMesh(name, mesh, material, Vector3.zero, Quaternion.identity);
                if (!glow)
                    go.layer = StageProjectors.StageLayer;
                if (!glow && lit != null)
                    go.GetComponent<MeshRenderer>().reflectionProbeUsage = UnityEngine
                        .Rendering
                        .ReflectionProbeUsage
                        .Simple;
                return go.GetComponent<MeshFilter>();
            }
            var projectors = new StageProjectors();
            var airShader = Resources.Load<Shader>("Stage/StageAir");
            MeshFilter air = null;
            if (airShader != null && airShader.isSupported)
            {
                air = Part("StageAir", true, true);
                var airMaterial = air.GetComponent<Renderer>().sharedMaterial;
                airMaterial.shader = airShader;
                airMaterial.renderQueue = 2880;
            }
            for (int i = 0; i < StageProjectors.MaxLights; i++)
                projectors.Mount(i, AddEmpty("StageSpot_" + i, Vector3.zero, Quaternion.identity));
            spectrumStage = new SpectrumStage(
                this,
                projectors,
                Part("SpectrumFrame", false),
                Part("SpectrumLights", true),
                Part("SpectrumShafts", true, true),
                air,
                Part("DistantLights", true, true),
                Part("OpeningLights", true, true),
                AddMesh(
                        "ScreenReflection",
                        NewMesh(EtherSky.CreateGlass()),
                        null,
                        GlassOffset,
                        Quaternion.identity
                    )
                    .GetComponent<Renderer>(),
                probe,
                stagePalette
            );
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null && unlit.isSupported)
            {
                var overture = OvertureRig.Load();
                if (overture != null)
                {
                    overture.Attach(Part("OvertureLights", true, true, map: overture.Palette));
                    spectrumStage.AttachOverture(overture);
                }
            }
            if (sky != null)
            {
                atriumPalette = new Texture2D(
                    AtriumModel.Columns,
                    AtriumModel.Rows,
                    TextureFormat.RGBA32,
                    false
                )
                {
                    name = "Atrium_Palette",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.DontSave,
                };
                var eclipse = AddMesh(
                    "Eclipse",
                    null,
                    NewGlow(new Color(.024f, .018f, .052f), false, null, "Eclipse"),
                    Vector3.zero,
                    Quaternion.identity
                );
                var glassMaterial = NewAlpha(
                    new Color(.014f, .023f, .05f, .60f),
                    NeonStageKit.FadeUp,
                    "AtriumGlass"
                );
                glassMaterial.SetFloat("_QueueOffset", -10f);
                var glass = AddMesh(
                    "AtriumGlass",
                    NewMesh(EtherSky.CreateGlass()),
                    glassMaterial,
                    GlassOffset,
                    Quaternion.identity
                );
                atrium = new EtherAtrium(
                    Part("AtriumFrame", false, hall: true),
                    Part("AtriumLines", true, hall: true),
                    eclipse.GetComponent<MeshFilter>(),
                    glass.GetComponent<Renderer>(),
                    projectors,
                    probe,
                    atriumPalette,
                    new AtriumParticles(AddEmpty("AtriumDust", Vector3.zero, Quaternion.identity)),
                    NewMesh(new Mesh { name = "AtriumProjection", hideFlags = HideFlags.DontSave })
                );
            }
        }

#if UNITY_EDITOR
        internal void SetOvertureVisibleForCapture(bool show) =>
            spectrumStage?.SetOvertureVisibleForCapture(show);
#endif

        protected override void Build()
        {
            _matGrid = NewGlow(ColorC, true, null, "ClubGrid");
            _matOuterGrid = NewGlow(ColorB, true, null, "ClubGridOuter");
            _matHorizon = NewGlow(ColorA, true, NeonStageKit.FadeHorizon, "HorizonGlow");
            _matHorizon2 = NewGlow(ColorC, true, NeonStageKit.FadeHorizon, "HorizonGlowFar");
            _matRing = NewGlow(ColorB, true, NeonStageKit.FadeUp, "ClubRing");
            _matSky = NewGlow(ColorC, true, NeonStageKit.FadeUp, "SkyBeam");
            _matSkyBase = NewGlow(ColorC, true, NeonStageKit.Radial, "SkyBeamBase");
            _matSkyGlow = NewHaloMaterial(ColorC, "SkyBeamGlow");

            float s = Mathf.Max(1f, layoutScale);

            if (Application.isPlaying && Driver != null && Driver.useEnvironmentBeat)
                BuildSpectrumStage();

            BuildPlatform();

            Mesh gridMesh = NewMesh(
                NeonStageKit.CreateFlatGrid(
                    gridSize * s,
                    gridSize * s,
                    gridStep * s,
                    gridLineWidth * s,
                    SpectrumStageGeometry.Inlay
                )
            );
            var baseRoot = performance != null ? performance.transform : transform;
            bool legacyFloor = spectrumStage == null || !spectrumStage.HasGlass;
            if (legacyFloor)
                AddMesh(
                    "FloorGrid",
                    gridMesh,
                    _matGrid,
                    Vector3.zero,
                    Quaternion.identity,
                    baseRoot
                );

            if (showOuterGrid && legacyFloor)
            {
                Mesh outerGrid = NewMesh(
                    NeonStageKit.CreateFlatGrid(
                        outerGridSize * s,
                        outerGridSize * s,
                        gridStep * 2f * s,
                        outerGridLineWidth * s,
                        SpectrumStageGeometry.Inlay
                    )
                );
                AddMesh(
                    "FloorGridOuter",
                    outerGrid,
                    _matOuterGrid,
                    Vector3.zero,
                    Quaternion.identity,
                    baseRoot
                );
            }

            if (showCeilingGrid)
            {
                AddMesh(
                    "CeilingGrid",
                    gridMesh,
                    _matGrid,
                    new Vector3(0f, ceilingHeight * s, 0f),
                    Quaternion.identity,
                    baseRoot
                );
            }

            if (showHorizon)
            {
                AddMesh(
                    "HorizonGlow",
                    NewMesh(
                        NeonStageKit.CreateArcWall(
                            horizonRadius * s,
                            horizonHeight * s,
                            horizonArc,
                            64,
                            0f
                        )
                    ),
                    _matHorizon,
                    Vector3.zero,
                    Quaternion.identity
                );
            }

            if (showSecondHorizon)
            {
                AddMesh(
                    "HorizonGlowFar",
                    NewMesh(
                        NeonStageKit.CreateArcWall(
                            secondHorizonRadius * s,
                            secondHorizonHeight * s,
                            horizonArc * 0.8f,
                            64,
                            0f
                        )
                    ),
                    _matHorizon2,
                    Vector3.zero,
                    Quaternion.identity
                );
            }

            _rings.Clear();
            _ringBaseY.Clear();
            if (ringCount > 0)
            {
                for (int i = 0; i < ringCount; i++)
                {
                    float t = ringCount > 1 ? (float)i / (ringCount - 1) : 0.5f;
                    float scale = Mathf.Lerp(ringInnerScale, ringOuterScale, t);
                    float rs = Mathf.Max(1f, ringScale);
                    float radius = 5.6f * scale * s * rs;
                    Mesh ringMesh = NewMesh(
                        NeonStageKit.CreateTorus(radius, ringThickness * s * rs, 56, 8)
                    );
                    float y = (ringBaseHeight + ringHeightSpan * t) * s * rs;
                    float z = (ringDepth + (t - 0.5f) * 3.5f) * s * rs;
                    Transform ring = AddMesh(
                        "ClubRing_" + i,
                        ringMesh,
                        _matRing,
                        new Vector3(0f, y, z),
                        Quaternion.Euler(0f, 0f, (i % 2 == 0 ? 1f : -1f) * 12f)
                    ).transform;
                    _rings.Add(ring);
                    _ringBaseY.Add(y);
                }
            }

            float bs = Mathf.Max(1f, beamScale);

            // 频谱舞台接管时与旧地面网格一同退场，避免中轴灰柱冲淡黑场。
            if (showSkyBeam && legacyFloor)
            {
                AddMesh(
                    "SkyBeam",
                    NewMesh(
                        NeonStageKit.CreateColumn(
                            skyBeamRadius * s * bs,
                            skyBeamRadius * 0.55f * s * bs,
                            skyBeamHeight * s * bs,
                            16
                        )
                    ),
                    _matSky,
                    new Vector3(0f, 0f, skyBeamZ * s * bs),
                    Quaternion.identity,
                    baseRoot
                );

                AddHalo(
                    "SkyBeamGlow",
                    skyBeamRadius * 8f * s * bs,
                    skyBeamHeight * 1.05f * s * bs,
                    _matSkyGlow,
                    new Vector3(0f, skyBeamHeight * 0.5f * s * bs, skyBeamZ * s * bs),
                    baseRoot
                );

                AddMesh(
                    "SkyBeamBase",
                    NewMesh(NeonStageKit.CreateDisc(skyBeamBaseRadius * s * bs, 48)),
                    _matSkyBase,
                    new Vector3(0f, 0.02f * s, skyBeamZ * s * bs),
                    Quaternion.Euler(-90f, 0f, 0f),
                    baseRoot
                );
            }

            if (showSparkles)
            {
                GameObject go = AddEmpty(
                    "Sparkles",
                    new Vector3(0f, 1.2f, 4f),
                    Quaternion.identity,
                    baseRoot
                );
                ParticleSystem ps = go.AddComponent<ParticleSystem>();

                var main = ps.main;
                main.loop = true;
                main.playOnAwake = true;
                main.maxParticles = Mathf.Max(64, sparkleCount);
                main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 12f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.1f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.8f));
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(20f, 7f, 20f);

                _sparkleEmission = ps.emission;
                _sparkleEmission.enabled = true;
                _sparkleRateBase = sparkleBaseRate;
                _sparkleEmission.rateOverTime = sparkleBaseRate;

                ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
                _matSparkles = NewGlow(ColorC, true, NeonStageKit.Radial, "SparkleMat");
                psr.sharedMaterial = _matSparkles;
                psr.renderMode = ParticleSystemRenderMode.Billboard;
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;
                _sparkles = ps;
            }
        }

        protected override void ApplyBeat(float beat, float low, float high, long beatIndex)
        {
            float now = AnimationTime;
            float a = Mathf.Clamp01(opacity); // 整体透明度：越低越淡
            float pulse = Mathf.Max(0f, pulseVisibility);
            float audio = Mathf.Clamp01((low * 0.75f + high * 0.25f) * audioVisibility);
            float sourceLevel = 1f;
            var driver = Driver;
            var system = StageLightingSystem.Instance;
            var environment = EtherealEnvironment.Instance;
            if (atrium != null && environment != null)
            {
                bool playing = environment.CurrentPhase == EtherealEnvironment.GamePhase.Playing;
                if (!playing && performance.activeSelf)
                    spectrumStage.Hide();
                if (playing)
                    atrium.Hide();
#if UNITY_ANDROID || UNITY_EDITOR
                if (playing && skyRenderer != null)
                    environment.BindNebulaSky(this);
#endif
                bool hall =
                    !playing
                    && system != null
                    && atrium.Apply(
                        environment,
                        system.Atrium,
                        Mathf.Clamp01(opacity / .45f) * Mathf.Clamp(glowScale / .75f, 0f, 1.5f)
                    );
                if (performance.activeSelf == hall)
                    performance.SetActive(!hall);
                var night = new Color(.083f, .065f, .114f);
                if (playing && environment.Tones.Active && !overrideColors)
                    night = Color.Lerp(night, environment.Tones.Air * .116f, .24f);
                night.a = 1f;
                sky.SetColor("_BaseColor", hall ? atrium.SkyColor : night);
                if (hall)
                    return;
            }
            if (
                driver != null
                && driver.useEnvironmentBeat
                && !driver.manualPreview
                && system != null
                && system.steadyOutsideGameplay
                && !system.Response.OnStage
            )
                sourceLevel = system.steadyIntensity;

            // 两路材质不经过共享的命中/Kiai 倍率，保持“网格跟节拍、光柱跟频谱”。
            Color baseColor = ColorC;
            Color signalColor = NeonStageKit.Scale(baseColor, glowScale * sourceLevel);
            Color outerColor = NeonStageKit.Scale(ColorB, glowScale * sourceLevel);
            var tones = system != null ? system.Response.Tones : default;
            var profile = StageProfile.Current;
            if (profile.Active && system != null && system.Response.OnStage)
            {
                var show = system.Response;
                float level = Mathf.Lerp(.58f, 1.04f, show.Music.Reach);
                float soft = profile.Soft ? .66f : 1f;
                pulse *= soft * Mathf.Lerp(1f, level, show.Arrangement);
                audio =
                    Mathf.Lerp(
                        audio,
                        audio * .55f + .21f * show.Music.Bass + .10f * show.Motion.Spin,
                        show.Arrangement
                    ) * soft;
            }
            if (spectrumStage != null && tones.Active && !overrideColors)
            {
                signalColor = Color.Lerp(
                    signalColor,
                    NeonStageKit.Scale(tones.Air, signalColor.maxColorComponent),
                    .72f
                );
                outerColor = Color.Lerp(
                    outerColor,
                    NeonStageKit.Scale(tones.Right, outerColor.maxColorComponent),
                    .66f
                );
            }

            // 远景接管后让顶棚退到细线之后，保留纵深参照。旧版共用网格的地面维持原亮度。
            float ceiling =
                profile.Scenery && system != null && spectrumStage != null && spectrumStage.HasGlass
                    ? 1f - .66f * system.Response.Arrangement
                    : 1f;
            NeonStageKit.SetMaterialLevel(
                _matGrid,
                signalColor,
                (idleLevel * 0.35f + beat * 0.15f * pulse) * a * ceiling
            );
            NeonStageKit.SetMaterialLevel(
                _matOuterGrid,
                outerColor,
                (idleLevel * 0.22f + beat * 0.05f * pulse) * a
            );
            NeonStageKit.SetMaterialLevel(
                _matHorizon,
                GlowA,
                (idleLevel * 0.7f + beat * beatGain * 0.5f + low * 0.2f) * a
            );
            NeonStageKit.SetMaterialLevel(
                _matHorizon2,
                GlowC,
                (idleLevel * 0.3f + beat * beatGain * 0.2f) * a
            );
            NeonStageKit.SetMaterialLevel(
                _matRing,
                GlowB,
                (idleLevel * 0.55f + beat * beatGain * 0.55f) * a
            );
            // 中间光柱、光晕和底座仅响应实际频谱，不叠加节拍与判定闪光。
            NeonStageKit.SetMaterialLevel(
                _matSkyGlow,
                signalColor,
                (idleLevel * 0.35f + audio * 0.9f) * a
            );
            NeonStageKit.SetMaterialLevel(
                _matSky,
                signalColor,
                (idleLevel * 0.3f + audio * 0.75f) * a
            );
            NeonStageKit.SetMaterialLevel(
                _matSkyBase,
                signalColor,
                (idleLevel * 0.35f + audio * accentGain) * a
            );

            float density =
                EtherealEnvironment.Instance != null
                    ? Mathf.Clamp01(EtherealEnvironment.Instance.GetParticleDensity())
                    : 1f;
            if (!profile.Particles)
                density = 0f;
            bool accent = spectrumStage != null && spectrumStage.Apply(system, density, profile);
            // 灯槽喷发时短暂减少新生微尘，保留在场粒子的自然消退。
            if (_sparkles != null)
            {
                bool paused = system != null && system.Response.IsPaused;
                if (system != null && dustRevision != system.Response.TimelineRevision)
                {
                    dustRevision = system.Response.TimelineRevision;
                    if (profile.Active)
                        _sparkles.Clear(false);
                }
                if (density <= 0f)
                {
                    if (!_sparkles.isStopped || _sparkles.particleCount > 0)
                        _sparkles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
                else if (paused)
                {
                    if (_sparkles.isPlaying)
                        _sparkles.Pause(false);
                }
                else if (!_sparkles.isPlaying && _sparkles.gameObject.activeInHierarchy)
                    _sparkles.Play(false);
                NeonStageKit.SetMaterialLevel(
                    _matSparkles,
                    tones.Active && !overrideColors
                        ? Color.Lerp(baseColor, tones.Air * baseColor.maxColorComponent, .64f)
                        : baseColor,
                    glowScale
                );
                _sparkleEmission.rateOverTime =
                    _sparkleRateBase * density * (0.55f + low * 0.9f) * (accent ? 0.5f : 1f);
            }

            for (int i = 0; i < _rings.Count; i++)
            {
                if (_rings[i] == null)
                    continue;
                float spin = now * ringSpinSpeed * (i % 2 == 0 ? 1f : -1f);
                float bob = Mathf.Sin(now * 0.35f + i * 1.7f) * 0.18f;
                Vector3 p = _rings[i].localPosition;
                _rings[i].localRotation = Quaternion.Euler(
                    0f,
                    0f,
                    spin + (i % 2 == 0 ? 12f : -12f)
                );
                _rings[i].localPosition = new Vector3(p.x, _ringBaseY[i] + bob, p.z);
            }
        }
    }
}
