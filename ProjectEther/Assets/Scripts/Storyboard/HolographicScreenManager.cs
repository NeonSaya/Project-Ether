using UnityEngine;
using UnityEngine.Rendering;

namespace OsuVR.Storyboard
{
    /// <summary>
    /// 全息幕布管理器：在玩家正前方动态生成带有边缘羽化的半透明屏幕。
    /// 纯代码驱动，不依赖 Prefab。遵循 EtherealEnvironment 的 Singleton 模式。
    /// 支持通过设置面板调整距离、透明度和开关。
    ///
    /// 背景/视频保留独立加载与回退；播放 SB 时先合成完整画面，再统一应用视频式透明度。
    /// 场景对象:
    ///   - 底层: 静态背景图 (screenMaterial) — 仅在无视频且有背景图时显示
    ///   - 中层: 视频 (videoOverlayMaterial) — 有视频时覆盖背景, 与背景互斥
    ///   - 顶层: SB Overlay (overlayMaterial) — 显示背景/视频/SB 合成后的完整画面
    /// </summary>
    public class HolographicScreenManager : MonoBehaviour
    {
        public static HolographicScreenManager Instance { get; private set; }

        // --- 幕布默认参数 ---
        const float ScreenWidth = 12f;
        const float ScreenHeight = 8f;
        const float DefaultScreenZ = 12.5f;
        const float ScreenY = 2.5f;
        const float EdgeFadeWidth = 0.15f;

        // --- 层间 Z 偏移 (避免共面, 配合分层 renderQueue 保证绘制顺序) ---
        const float VideoZOffset = -0.01f; // 视频层在背景层前方
        const float SBZOffset = -0.02f; // SB 层在视频层前方

        // --- 弯曲参数 ---
        const float CurveRadius = 50f;
        const int CurveSegments = 32;

        // --- 底层: 静态背景图 ---
        GameObject screenObject;
        MeshRenderer screenRenderer;
        MeshFilter screenFilter;
        Material screenMaterial;
        Texture2D edgeFadeTexture;
        Texture2D backgroundTexture;
        internal Texture2D LoadedBackground => _hasContent ? backgroundTexture : null;
        internal string LoadedBackgroundPath { get; private set; }

        // --- 中层: 视频 Overlay ---
        GameObject videoOverlayObject;
        MeshRenderer videoOverlayRenderer;
        Material videoOverlayMaterial;

        // --- 顶层: SB Overlay ---
        GameObject overlayObject;
        MeshRenderer overlayRenderer;
        Material overlayMaterial;

        bool _hasContent;
        bool _hasVideo;
        bool _hideBackgroundForSB;
        bool _hasStoryboardTexture;

        // 舞台只读实际可见的动态画面，视频回退到静态图后应能恢复正常演出。
        internal bool HasMovingImage =>
            (overlayObject != null && overlayObject.activeInHierarchy)
            || (videoOverlayObject != null && videoOverlayObject.activeInHierarchy);

        // 舞台只读最终显示层。已有 SB 合成时绝不再次混入视频和背景。
        // flipY 为真表示该 SB 合成图图顶位于 V=0（直接光栅布局），映光取样需同步反转 Y。
        internal Texture GetStageImage(
            out Vector3 center,
            out float opacity,
            out bool storyboard,
            out bool flipY
        )
        {
            center = default;
            opacity = 0;
            storyboard = false;
            flipY = false;
            if (!_hasContent || !IsStoryboardEnabled())
                return null;

            float alpha = Mathf.Clamp01(GetScreenAlpha());
            opacity = alpha * alpha;
            if (opacity <= 0)
                return null;
            if (overlayObject != null && overlayObject.activeInHierarchy)
            {
                center = overlayObject.transform.position;
                storyboard = true;
                var tex = overlayMaterial.mainTexture;
                var sbRenderer = StoryboardRenderer.Instance;
                flipY = sbRenderer != null && sbRenderer.IsDirectRasterSurface(tex);
                return tex;
            }
            if (videoOverlayObject != null && videoOverlayObject.activeInHierarchy)
            {
                center = videoOverlayObject.transform.position;
                return videoOverlayMaterial.mainTexture;
            }
            if (screenObject == null || !screenObject.activeInHierarchy)
                return null;
            center = screenObject.transform.position;
            return backgroundTexture;
        }

        internal Vector3 StageWidth => transform.TransformVector(Vector3.right * ScreenWidth);
        internal Vector3 StageHeight => transform.TransformVector(Vector3.up * ScreenHeight);
        internal float StageOpacity =>
            IsStoryboardEnabled()
                ? Mathf.Clamp01(GetScreenAlpha()) * Mathf.Clamp01(GetScreenAlpha())
                : 0f;

        // 模型有默认和近距两套姿态。按幕布视角插值，面板固定在世界中，不跟随头部转动。
        internal float GetStageProximity()
        {
            float halfWidth = ScreenWidth * 0.5f;
            float sag =
                CurveRadius
                - Mathf.Sqrt(CurveRadius * CurveRadius - halfWidth * halfWidth)
                - SBZOffset;
            float distance = IsStoryboardEnabled() ? GetScreenDistance() : DefaultScreenZ;
            return Mathf.InverseLerp(
                1f / (DefaultScreenZ - sag),
                1f / (7.5f - sag),
                1f / Mathf.Max(1f, distance - sag)
            );
        }

        // =========================================================
        //  生命周期
        // =========================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void AutoInitialize()
        {
            if (Instance == null)
            {
                var go = new GameObject("[HolographicScreenManager]");
                go.AddComponent<HolographicScreenManager>();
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
            DontDestroyOnLoad(gameObject);
        }

        // =========================================================
        //  公开 API
        // =========================================================

        /// <summary>
        /// 搭建幕布: 加载静态背景图到底层
        /// </summary>
        public void Setup(MediaAssetScanner.ScanResult scan)
        {
            // 只重置内容绑定; 保留幕布的全部几何参数与设置。
            _hideBackgroundForSB = false;
            _hasStoryboardTexture = false;
            boundStoryboardRt = null;
            if (overlayObject != null)
                overlayObject.SetActive(false);
            ReleaseBackground();

            // 始终加载背景图 (即使有视频): 作为视频加载失败的回退, 避免纯黑屏
            // ApplyVisibility 仍保证 视频/背景 互斥显示, 不影响正确情况下的渲染
            if (!string.IsNullOrEmpty(scan.BackgroundPath))
            {
                EnsureScreenCreated();
                LoadBackgroundTexture(scan.BackgroundPath);
            }

            _hasVideo = scan.HasVideo;
            _hasContent =
                scan.HasVideo || scan.HasStoryboard || !string.IsNullOrEmpty(scan.BackgroundPath);
            ApplySettings();
            ApplyVisibility();

            Debug.Log(
                $"[HolographicScreen] 已搭建 (Video={scan.HasVideo}, SB={scan.HasStoryboard}, BG={!string.IsNullOrEmpty(scan.BackgroundPath)})"
            );
        }

        public void Hide()
        {
            _hasContent = false;
            _hasStoryboardTexture = false;
            boundStoryboardRt = null;
            _hasVideo = false;
            _hideBackgroundForSB = false;
            if (screenObject != null)
                screenObject.SetActive(false);
            if (videoOverlayObject != null)
                videoOverlayObject.SetActive(false);
            if (overlayObject != null)
                overlayObject.SetActive(false);
            ReleaseBackground();
            SyncStoryboardSurfaceLayout();
        }

        // 真实 SB 屏幕正在显示该渲染器自身的合成 RT，才允许切换直接光栅布局。
        internal bool IsStoryboardSurfaceBound(RenderTexture rt)
        {
            return _hasContent
                && _hasStoryboardTexture
                && ReferenceEquals(boundStoryboardRt, rt)
                && overlayObject != null
                && overlayObject.activeInHierarchy;
        }

        // 直接光栅布局绑定本幕布时用 SB 独享的反向 UV 网格；位置、三角形和羽化贴图不变，稳态不重写。
        internal void SyncStoryboardSurfaceLayout()
        {
            if (overlayFilter == null)
                return;
            Mesh desired = GetOrCreateCurvedMesh();
            var sbRenderer = StoryboardRenderer.Instance;
            if (
                boundStoryboardRt != null
                && sbRenderer != null
                && sbRenderer.IsDirectRasterSurface(boundStoryboardRt)
            )
            {
                if (_overlayDirectMesh == null)
                    _overlayDirectMesh = CreateCurvedMesh(
                        ScreenWidth,
                        ScreenHeight,
                        CurveRadius,
                        CurveSegments,
                        true
                    );
                desired = _overlayDirectMesh;
            }
            if (overlayFilter.sharedMesh != desired)
                overlayFilter.sharedMesh = desired;
        }

        /// <summary>
        /// 视频加载/解码失败时调用: 关闭视频层, 回退显示背景图 (避免纯黑屏)
        /// </summary>
        public void OnVideoLoadFailed()
        {
            _hasVideo = false;
            if (videoOverlayObject != null)
                videoOverlayObject.SetActive(false);
            ApplyVisibility(); // _hasVideo=false → 走正常 bg 显示分支
        }

        /// <summary>
        /// SB Background 层有全不透明 sprite 时, 隐藏谱面背景图
        /// 让 SB Background 层的 sprite 直接替代背景, 避免 alpha 混合导致的穿透
        /// </summary>
        public void HideBackgroundForSB()
        {
            _hideBackgroundForSB = true;
            if (screenObject != null)
                screenObject.SetActive(false);
        }

        /// <summary>
        /// 将 SB 的 RenderTexture 设置到顶层 Overlay (独立于 BG/视频)
        /// </summary>
        public void SetRenderTexture(RenderTexture rt)
        {
            EnsureEdgeFadeTexture();
            if (rt == null)
                return;

            // 背景板/故事板播放任一关闭时，不显示 SB Overlay（防止绕过 Setup/ApplyVisibility 的隐藏）

            // 确保 Overlay 层存在
            EnsureOverlayCreated();
            _hasStoryboardTexture = true;
            boundStoryboardRt = rt;

            if (overlayMaterial != null)
            {
                overlayMaterial.mainTexture = rt;
                overlayObject.SetActive(true);

                // 同步距离 (保留 SB 层 Z 偏移) + 屏幕透明度
                float z = GetScreenDistance() + SBZOffset;
                var pos = overlayObject.transform.localPosition;
                pos.z = z;
                overlayObject.transform.localPosition = pos;

                overlayMaterial.SetFloat("_ScreenAlpha", GetScreenAlpha());
            }

            _hasContent = true;
            ApplySettings();
            ApplyVisibility();
        }

        public void SetVideoTexture(Texture videoTexture)
        {
            if (videoTexture == null)
            {
                Debug.LogWarning("[HolographicScreen] SetVideoTexture: videoTexture is null!");
                return;
            }

            // 背景板/故事板播放任一关闭时，不注入视频层（否则取消勾选后视频仍会显示）

            EnsureEdgeFadeTexture();
            EnsureVideoOverlayCreated();

            if (videoOverlayMaterial != null)
            {
                videoOverlayMaterial.mainTexture = videoTexture;
                Debug.Log(
                    $"[HolographicScreen] 视频纹理已注入: {videoTexture.name}, size={videoTexture.width}x{videoTexture.height}"
                );

                // 同步距离 (保留视频层 Z 偏移)
                float z = GetScreenDistance() + VideoZOffset;
                var pos = videoOverlayObject.transform.localPosition;
                pos.z = z;
                videoOverlayObject.transform.localPosition = pos;

                float va = GetScreenAlpha();
                videoOverlayMaterial.color = new Color(va, va, va, va);
            }

            _hasVideo = true;
            _hasContent = true;
            ApplySettings();
            ApplyVisibility(); // 会自动隐藏背景层, 显示视频层
        }

        public void OnSettingsChanged()
        {
            if (_hasContent)
            {
                ApplySettings();
                ApplyVisibility();
            }
        }

        // =========================================================
        //  设置读取
        // =========================================================

        bool IsStoryboardEnabled()
        {
            if (SettingsManager.Instance != null && SettingsManager.Instance.Settings != null)
                return SettingsManager.Instance.Settings.enableStoryboard;
            return true;
        }

        bool IsStoryboardPlaybackEnabled()
        {
            if (SettingsManager.Instance != null && SettingsManager.Instance.Settings != null)
                return SettingsManager.Instance.Settings.enableStoryboardPlayback;
            return true;
        }

        float GetScreenDistance()
        {
            if (SettingsManager.Instance != null && SettingsManager.Instance.Settings != null)
                return SettingsManager.Instance.Settings.storyboardScreenDistance;
            return DefaultScreenZ;
        }

        float GetScreenAlpha()
        {
            if (SettingsManager.Instance != null && SettingsManager.Instance.Settings != null)
                return SettingsManager.Instance.Settings.storyboardScreenAlpha;
            return 0.5f;
        }

        // =========================================================
        //  内部实现
        // =========================================================

        void ApplyVisibility()
        {
            // 背景板关闭：幕布整体隐藏（背景/视频/SB Overlay 全灭），覆盖所有显示分支
            if (!IsStoryboardEnabled() || GetScreenAlpha() <= 0f)
            {
                if (screenObject != null)
                    screenObject.SetActive(false);
                if (videoOverlayObject != null)
                    videoOverlayObject.SetActive(false);
                if (overlayObject != null)
                    overlayObject.SetActive(false);
                return;
            }

            // 故事板播放关闭：SB Overlay 与视频层隐藏，仅保留静态背景图
            if (!IsStoryboardPlaybackEnabled())
            {
                if (videoOverlayObject != null)
                    videoOverlayObject.SetActive(false);
                if (overlayObject != null)
                    overlayObject.SetActive(false);
                if (screenObject != null)
                    screenObject.SetActive(_hasContent && backgroundTexture != null);
                return;
            }

            if (overlayObject != null)
                overlayObject.SetActive(_hasContent && _hasStoryboardTexture);
            if (_hasContent && _hasStoryboardTexture && overlayMaterial != null)
            {
                Texture underlay = _hasVideo
                    ? videoOverlayMaterial?.mainTexture
                    : (_hideBackgroundForSB ? null : backgroundTexture);
                StoryboardRenderer.Instance?.SetUnderlay(underlay, !_hasVideo);
                // 在原有的幕布调暗/边缘羽化之前, 先合成编码色。
                if (screenObject != null)
                    screenObject.SetActive(false);
                if (videoOverlayObject != null)
                    videoOverlayObject.SetActive(false);
                SyncStoryboardSurfaceLayout();
                return;
            }

            // BG 与视频互斥: 有视频时隐藏背景, 视频覆盖背景
            if (_hasVideo)
            {
                if (screenObject != null)
                    screenObject.SetActive(false);
                if (videoOverlayObject != null)
                    videoOverlayObject.SetActive(true);
            }
            else if (_hideBackgroundForSB)
            {
                // SB Background 层有全不透明 sprite, 背景图由 SB 替代
                if (screenObject != null)
                    screenObject.SetActive(false);
                if (videoOverlayObject != null)
                    videoOverlayObject.SetActive(false);
            }
            else
            {
                if (screenObject != null)
                    screenObject.SetActive(_hasContent && backgroundTexture != null);
                if (videoOverlayObject != null)
                    videoOverlayObject.SetActive(false);
            }
            // SB Overlay 独立, 不受 BG/视频互斥影响
            SyncStoryboardSurfaceLayout();
        }

        void ApplySettings()
        {
            float alpha = GetScreenAlpha();
            float baseZ = GetScreenDistance();

            // 背景层: 位置 + 亮度/透明度 (screenObject 可能不存在, 如有视频无背景图)
            if (screenObject != null)
            {
                var pos = screenObject.transform.localPosition;
                pos.z = baseZ;
                screenObject.transform.localPosition = pos;

                if (screenMaterial != null)
                    screenMaterial.color = new Color(alpha, alpha, alpha, alpha);
            }

            // 视频 Overlay: 位置 (保留 Z 偏移) + 亮度/透明度
            if (videoOverlayObject != null)
            {
                var vpos = videoOverlayObject.transform.localPosition;
                vpos.z = baseZ + VideoZOffset;
                videoOverlayObject.transform.localPosition = vpos;

                if (videoOverlayMaterial != null)
                    videoOverlayMaterial.color = new Color(alpha, alpha, alpha, alpha);
            }

            // SB Overlay: 位置 (保留 Z 偏移) + 屏幕透明度 (通过 shader 参数, 不污染 sprite alpha)
            if (overlayObject != null)
            {
                var opos = overlayObject.transform.localPosition;
                opos.z = baseZ + SBZOffset;
                overlayObject.transform.localPosition = opos;

                if (overlayMaterial != null)
                    overlayMaterial.SetFloat("_ScreenAlpha", alpha);
            }
        }

        MeshFilter overlayFilter;
        Mesh _sharedCurvedMesh;
        Mesh _overlayDirectMesh;
        RenderTexture boundStoryboardRt;

        Mesh GetOrCreateCurvedMesh()
        {
            if (_sharedCurvedMesh == null)
                _sharedCurvedMesh = CreateCurvedMesh(
                    ScreenWidth,
                    ScreenHeight,
                    CurveRadius,
                    CurveSegments
                );
            return _sharedCurvedMesh;
        }

        void EnsureEdgeFadeTexture()
        {
            if (edgeFadeTexture == null)
                edgeFadeTexture = CreateEdgeFadeTexture(512, 512, EdgeFadeWidth);
        }

        void EnsureScreenCreated()
        {
            if (screenObject != null)
                return;

            // 1. 创建底层 GameObject (静态背景图)
            screenObject = new GameObject("[HolographicScreen]");
            screenObject.transform.SetParent(transform);
            screenObject.transform.localPosition = new Vector3(0, ScreenY, GetScreenDistance());
            screenObject.transform.localRotation = Quaternion.identity;

            // 2. 程序化生成弯曲 Mesh
            screenFilter = screenObject.AddComponent<MeshFilter>();
            screenFilter.mesh = GetOrCreateCurvedMesh();

            // 3. 创建背景材质 (支持透明, 跟随不透明度设置)
            Shader shader = Shader.Find("OsuVR/HolographicScreen");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError("[HolographicScreen] 所有 Shader 均不可用!");
                return;
            }
            screenMaterial = new Material(shader);
            screenMaterial.renderQueue = (int)RenderQueue.Transparent - 100;

            // 确保材质支持透明 (自定义 shader 可能不需要, 但 fallback 必须设置)
            if (screenMaterial.HasProperty("_Surface"))
                screenMaterial.SetFloat("_Surface", 1); // Transparent（透明）
            if (screenMaterial.HasProperty("_Blend"))
                screenMaterial.SetFloat("_Blend", 0); // Alpha（Alpha 混合）
            if (screenMaterial.HasProperty("_SrcBlend"))
                screenMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (screenMaterial.HasProperty("_DstBlend"))
                screenMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (screenMaterial.HasProperty("_ZWrite"))
                screenMaterial.SetInt("_ZWrite", 0);

            // 背景层: 亮度和透明度同步跟随设置面板的不透明度
            float initAlpha = GetScreenAlpha();
            screenMaterial.color = new Color(initAlpha, initAlpha, initAlpha, initAlpha);

            EnsureEdgeFadeTexture();
            screenMaterial.mainTexture = edgeFadeTexture;

            // 4. 设置渲染器
            screenRenderer = screenObject.AddComponent<MeshRenderer>();
            screenRenderer.sharedMaterial = screenMaterial;
            screenRenderer.shadowCastingMode = ShadowCastingMode.Off;
            screenRenderer.receiveShadows = false;
        }

        /// <summary>
        /// 创建视频 Overlay 层
        /// 位于背景图之上、SB Overlay 之下
        /// </summary>
        void EnsureVideoOverlayCreated()
        {
            if (videoOverlayObject != null)
                return;

            videoOverlayObject = new GameObject("[HolographicScreen_VideoOverlay]");
            videoOverlayObject.transform.SetParent(transform);
            videoOverlayObject.transform.localPosition = new Vector3(
                0,
                ScreenY,
                GetScreenDistance() + VideoZOffset
            );
            videoOverlayObject.transform.localRotation = Quaternion.identity;

            var filter = videoOverlayObject.AddComponent<MeshFilter>();
            filter.mesh = GetOrCreateCurvedMesh();

            Shader videoShader = Shader.Find("OsuVR/SBVideoOverlay");
            if (videoShader == null)
                videoShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (videoShader == null)
            {
                Debug.LogError("[HolographicScreen] SBVideoOverlay Shader 不可用!");
                return;
            }
            videoOverlayMaterial = new Material(videoShader);
            // 幕布层统一先于默认 UI (3000) 绘制，避免远处幕布覆盖分数与性能面板。
            // 保留内部顺序: 背景 2900 → 视频 2901 → SB 2902。
            videoOverlayMaterial.renderQueue = (int)RenderQueue.Transparent - 99;

            if (edgeFadeTexture != null)
                videoOverlayMaterial.SetTexture("_EdgeFadeTex", edgeFadeTexture);

            float vAlpha = GetScreenAlpha();
            videoOverlayMaterial.color = new Color(vAlpha, vAlpha, vAlpha, vAlpha);

            videoOverlayRenderer = videoOverlayObject.AddComponent<MeshRenderer>();
            videoOverlayRenderer.sharedMaterial = videoOverlayMaterial;
            videoOverlayRenderer.shadowCastingMode = ShadowCastingMode.Off;
            videoOverlayRenderer.receiveShadows = false;

            videoOverlayObject.SetActive(false);

            Debug.Log(
                $"[HolographicScreen] 视频 Overlay 已创建: shader={videoShader.name}, queue={videoOverlayMaterial.renderQueue}, edgeFadeTex={edgeFadeTexture != null}"
            );
        }

        /// <summary>
        /// 创建 SB Overlay 层
        /// 位于视频 Overlay 之上, 稍微前移避免 Z-Fighting
        /// </summary>
        void EnsureOverlayCreated()
        {
            if (overlayObject != null)
                return;

            // 1. 创建 Overlay GameObject
            overlayObject = new GameObject("[HolographicScreen_Overlay]");
            overlayObject.transform.SetParent(transform);
            overlayObject.transform.localPosition = new Vector3(
                0,
                ScreenY,
                GetScreenDistance() + SBZOffset
            ); // 视频层前方
            overlayObject.transform.localRotation = Quaternion.identity;

            // 2. 共享弯曲 Mesh
            overlayFilter = overlayObject.AddComponent<MeshFilter>();
            overlayFilter.sharedMesh = GetOrCreateCurvedMesh();

            // 3. Overlay 材质: SB RenderTexture × 边缘羽化纹理
            Shader overlayShader = Shader.Find("OsuVR/SBOverlay");
            if (overlayShader == null)
                overlayShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (overlayShader == null)
                overlayShader = Shader.Find("Standard");
            if (overlayShader == null)
            {
                Debug.LogError("[HolographicScreen] SBOverlay Shader 不可用!");
                return;
            }
            overlayMaterial = new Material(overlayShader);
            overlayMaterial.renderQueue = (int)RenderQueue.Transparent - 98;

            // 传入边缘羽化纹理
            if (edgeFadeTexture != null)
                overlayMaterial.SetTexture("_EdgeFadeTex", edgeFadeTexture);

            // SB overlay: _Color.a=1.0 (不影响 sprite alpha), 屏幕透明度通过 _ScreenAlpha 控制
            overlayMaterial.color = Color.white;
            overlayMaterial.SetFloat("_ScreenAlpha", GetScreenAlpha());

            // 4. 设置渲染器
            overlayRenderer = overlayObject.AddComponent<MeshRenderer>();
            overlayRenderer.sharedMaterial = overlayMaterial;
            overlayRenderer.shadowCastingMode = ShadowCastingMode.Off;
            overlayRenderer.receiveShadows = false;

            // 默认隐藏 (等 SetRenderTexture 调用时才激活)
            overlayObject.SetActive(false);

            Debug.Log("[HolographicScreen] Overlay 层已创建");
        }

        // =========================================================
        //  Mesh / Texture 生成
        // =========================================================

        static Mesh CreateCurvedMesh(
            float width,
            float height,
            float radius,
            int segments,
            bool flipV = false
        )
        {
            var mesh = new Mesh();
            mesh.name = "HolographicScreen_Curved";

            float hw = width * 0.5f;
            float hh = height * 0.5f;

            int vertCountX = segments + 1;
            int vertCountY = 2;
            int vertCount = vertCountX * vertCountY;

            var vertices = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];

            for (int yi = 0; yi < vertCountY; yi++)
            {
                float v = yi;
                float y = Mathf.Lerp(-hh, hh, v);

                for (int xi = 0; xi < vertCountX; xi++)
                {
                    float u = (float)xi / segments;
                    float x = Mathf.Lerp(-hw, hw, u);
                    float z = -(x * x) / (2f * radius);

                    int idx = yi * vertCountX + xi;
                    vertices[idx] = new Vector3(x, y, z);
                    uvs[idx] = new Vector2(u, flipV ? 1f - v : v);
                }
            }

            int triCount = segments * 2 * 3;
            var triangles = new int[triCount];
            int ti = 0;

            for (int xi = 0; xi < segments; xi++)
            {
                int bl = 0 * vertCountX + xi;
                int tl = 1 * vertCountX + xi;
                int br = bl + 1;
                int tr = tl + 1;

                triangles[ti++] = bl;
                triangles[ti++] = tl;
                triangles[ti++] = tr;

                triangles[ti++] = bl;
                triangles[ti++] = tr;
                triangles[ti++] = br;
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Texture2D CreateEdgeFadeTexture(int w, int h, float fadeWidth)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var colors = new Color[w * h];

            for (int y = 0; y < h; y++)
            {
                float ny = (float)y / (h - 1);
                float dy = Mathf.Abs(ny - 0.5f) * 2f;
                float fy = Smoothstep01(1f, 1f - fadeWidth, dy);

                for (int x = 0; x < w; x++)
                {
                    float nx = (float)x / (w - 1);
                    float dx = Mathf.Abs(nx - 0.5f) * 2f;
                    float fx = Smoothstep01(1f, 1f - fadeWidth, dx);

                    colors[y * w + x] = new Color(1f, 1f, 1f, fx * fy);
                }
            }

            tex.SetPixels(colors);
            tex.Apply();
            return tex;
        }

        static float Smoothstep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        void LoadBackgroundTexture(string path)
        {
            backgroundTexture = StoryboardRenderer.LoadTexture(path);
            if (backgroundTexture != null)
            {
                LoadedBackgroundPath = path;
                screenMaterial.mainTexture = backgroundTexture;
            }
        }

        void ReleaseBackground()
        {
            if (backgroundTexture == null)
                return;
            // 同一原图可同时用作回退背景和 SB 精灵，销毁前先结束借用。
            StoryboardRenderer.Instance?.DetachBackground(backgroundTexture);
            if (screenMaterial != null)
                screenMaterial.mainTexture = null;
            SBTextureDecoder.Release(backgroundTexture);
            backgroundTexture = null;
            LoadedBackgroundPath = null;
        }

        void OnDestroy()
        {
            ReleaseBackground();
            if (screenMaterial != null)
                Destroy(screenMaterial);
            if (videoOverlayMaterial != null)
                Destroy(videoOverlayMaterial);
            if (overlayMaterial != null)
                Destroy(overlayMaterial);
            if (edgeFadeTexture != null)
                Destroy(edgeFadeTexture);
            if (_sharedCurvedMesh != null)
                Destroy(_sharedCurvedMesh);
            if (_overlayDirectMesh != null)
                Destroy(_overlayDirectMesh);
            if (Instance == this)
                Instance = null;
        }
    }
}
