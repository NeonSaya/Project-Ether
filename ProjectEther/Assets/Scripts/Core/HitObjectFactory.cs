using System.Collections.Generic;
using UnityEngine;

namespace OsuVR
{
    /// <summary>
    /// HitObject 工厂类：纯代码生成 Note、滑条头、Tick、跟随球等游戏对象
    ///
    /// 核心设计原则：
    /// 1. 零 Prefab 依赖 - 所有对象通过代码动态构建
    /// 2. 静态缓存 - Mesh、Material、Texture 只创建一次，全游戏复用
    /// 3. 内存安全 - 避免运行时材质泄漏，支持 Cleanup 清理
    ///
    /// 生成的对象结构：
    /// - HitCircle: Sphere(根) + Body + SolidBody + ApproachCircle + Halo + NoteController
    /// - SliderHead: Sphere(根) + Body + ApproachCircle + Halo + ApproachCircleScaler
    /// - SliderTick: Quad(面片) + Material(材质)
    /// - FollowBall: Sphere(球体) + SphereCollider(球形碰撞体)
    /// </summary>
    public static class HitObjectFactory
    {
        public const string FollowBallRingName = "FollowBall_ComboRing";
        public const float FollowBallRingInnerRatio = 1.05f;
        public const float FollowBallRingOuterRatio = 1.23f;
        public const float FollowBallRingHdrGain = 1.15f;
        public static readonly Color SliderTickColor = new Color(0.94f, 0.86f, 1f, 1f);

        private const int TickCircleSegments = 24;
        private const int FollowBallRingSegments = 48;
        private const int FollowBallRingTexWidth = 4;
        private const int FollowBallRingTexHeight = 64;
        private const float FollowBallRingInnerZeroV = 0.05f;
        private const float FollowBallRingInnerPeakV = 0.24f;
        private const float FollowBallRingOuterPeakV = 0.39f;
        private const float FollowBallRingOuterZeroV = 0.96f;
        private const float FollowBallRingPeakAlpha = 0.95f;
        private const int DefaultTickRenderQueue = 3903;
        private const int DefaultFollowRingRenderQueue = 3907;

        private static bool isInitialized = false;

        #region 缓存资源

        // 外部传入的材质引用（可选）
        private static Material cachedApproachMaterial;

        // 程序化生成的光晕材质（全局唯一）
        private static Material cachedHaloMaterial;

        // 程序化生成的缩圈材质（使用置顶 Shader）
        private static Material cachedApproachCircleMaterial;

        // 基础 Mesh 缓存
        private static Mesh cachedQuadMesh;
        private static Mesh cachedSphereMesh;
        private static Mesh cachedTickCircleMesh;
        private static Mesh cachedFollowRingMesh;

        // 按 renderQueue 缓存 Tick 与跟随球外环共享材质，避免池内每实例克隆
        private static readonly Dictionary<int, Material> cachedTickMaterials =
            new Dictionary<int, Material>();
        private static readonly Dictionary<int, Material> cachedFollowRingMaterials =
            new Dictionary<int, Material>();

        // 程序化生成的纹理
        private static Texture2D cachedGlowTexture;
        private static Texture2D cachedApproachTexture;
        private static Texture2D cachedBodyTexture; // 实心圆形贴图

        private static Texture2D cachedSolidTexture; // 【新增】实心圆贴图
        private static Texture2D cachedFollowRingTexture; // 共享窄幅径向渐变纹理（沿 V 方向羽化）
        #endregion

        #region 初始化

        /// <summary>
        /// 初始化工厂，创建所有缓存资源
        /// 应在游戏启动时调用一次
        /// </summary>
        /// <param name="bodyMaterial">Note 主体材质（可选）</param>
        /// <param name="overlayMaterial">覆盖层材质（可选）</param>
        /// <param name="approachMaterial">缩圈材质（可选）</param>
        /// <param name="glowMaterial">发光材质（可选）</param>
        public static void Initialize(
            Material bodyMaterial = null,
            Material overlayMaterial = null,
            Material approachMaterial = null,
            Material glowMaterial = null
        )
        {
            if (isInitialized)
                return;

            try
            {
                if (cachedSolidTexture == null)
                    cachedSolidTexture = CreateSolidCircleTexture();

                // Tick 改用共享浅紫圆点材质，不再保存外部 bodyMaterial 供 Tick 克隆
                cachedApproachMaterial = approachMaterial;

                CreateCachedMeshes();
                CreateCachedTextures();
                CreateCachedHaloMaterial();
                CreateCachedApproachCircleMaterial();
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[HitObjectFactory] 初始化部分失败 (非致命): {e.Message}");
            }

            isInitialized = true;
            Debug.Log("[HitObjectFactory] 初始化完成 - 纯代码生成模式");
        }

        /// <summary>
        /// 创建并缓存基础 Mesh（Quad 和 Sphere）
        /// 避免每次创建对象时调用 CreatePrimitive
        /// </summary>
        private static void CreateCachedMeshes()
        {
            // 缓存 Quad Mesh（用于 2D 面片：Body、ApproachCircle、Halo）
            if (cachedQuadMesh == null)
            {
                GameObject tempQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                cachedQuadMesh = tempQuad.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(tempQuad);
            }

            // 缓存 Sphere Mesh（用于 3D 球体：HitCircle 根物体、FollowBall）
            if (cachedSphereMesh == null)
            {
                GameObject tempSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                cachedSphereMesh = tempSphere.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(tempSphere);
            }

            if (cachedTickCircleMesh == null)
                cachedTickCircleMesh = CreateTickCircleMesh();

            if (cachedFollowRingMesh == null)
                cachedFollowRingMesh = CreateFollowRingMesh();
        }

        /// <summary>
        /// 生成直径为 1 的 24 边同向三角扇（XY 平面，法线朝 -Z），供所有 Tick 静态共用。
        /// </summary>
        private static Mesh CreateTickCircleMesh()
        {
            const float radius = 0.5f;
            var mesh = new Mesh { name = "SliderTick_Circle24" };
            var vertices = new Vector3[TickCircleSegments + 1];
            var normals = new Vector3[TickCircleSegments + 1];
            var uvs = new Vector2[TickCircleSegments + 1];
            var triangles = new int[TickCircleSegments * 3];

            vertices[0] = Vector3.zero;
            normals[0] = Vector3.back;
            uvs[0] = new Vector2(0.5f, 0.5f);

            for (int i = 0; i < TickCircleSegments; i++)
            {
                float angle = (i / (float)TickCircleSegments) * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                int vIdx = i + 1;
                vertices[vIdx] = new Vector3(cos * radius, sin * radius, 0f);
                normals[vIdx] = Vector3.back;
                uvs[vIdx] = new Vector2(0.5f + cos * 0.5f, 0.5f + sin * 0.5f);

                int nextIdx = ((i + 1) % TickCircleSegments) + 1;
                int tIdx = i * 3;
                // 与 SliderMeshGenerator.AddCircle 同向，确保正面朝向相机 (-Z)
                triangles[tIdx] = 0;
                triangles[tIdx + 1] = nextIdx;
                triangles[tIdx + 2] = vIdx;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 生成跟随球外围窄圆环（球半径为 0.5，内外径按比例缩放，法线朝 -Z）。
        /// </summary>
        private static Mesh CreateFollowRingMesh()
        {
            float innerRadius = 0.5f * FollowBallRingInnerRatio;
            float outerRadius = 0.5f * FollowBallRingOuterRatio;
            var mesh = new Mesh { name = "FollowBall_ComboRingMesh" };
            int vertexCount = FollowBallRingSegments * 2;
            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var uvs = new Vector2[vertexCount];
            var triangles = new int[FollowBallRingSegments * 6];

            for (int i = 0; i < FollowBallRingSegments; i++)
            {
                float u = i / (float)FollowBallRingSegments;
                float angle = u * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                int i0 = i * 2;
                int o0 = i0 + 1;
                vertices[i0] = new Vector3(cos * innerRadius, sin * innerRadius, 0f);
                vertices[o0] = new Vector3(cos * outerRadius, sin * outerRadius, 0f);
                normals[i0] = Vector3.back;
                normals[o0] = Vector3.back;
                uvs[i0] = new Vector2(u, 0f);
                uvs[o0] = new Vector2(u, 1f);

                int next = (i + 1) % FollowBallRingSegments;
                int i1 = next * 2;
                int o1 = i1 + 1;
                int tIdx = i * 6;
                // XY 平面逆时针递增角度时，(i0, i1, o0) 与 (o0, i1, o1) 法线朝向 -Z
                triangles[tIdx] = i0;
                triangles[tIdx + 1] = i1;
                triangles[tIdx + 2] = o0;
                triangles[tIdx + 3] = o0;
                triangles[tIdx + 4] = i1;
                triangles[tIdx + 5] = o1;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 创建并缓存程序化纹理
        /// </summary>
        private static void CreateCachedTextures()
        {
            if (cachedGlowTexture == null)
            {
                cachedGlowTexture = CreateGlowTexture();
            }

            if (cachedApproachTexture == null)
            {
                cachedApproachTexture = CreateApproachTexture();
            }

            if (cachedBodyTexture == null)
            {
                cachedBodyTexture = CreateBodyTexture();
            }

            if (cachedFollowRingTexture == null)
            {
                cachedFollowRingTexture = CreateFollowRingTexture();
            }
        }

        /// <summary>
        /// 创建光晕材质（全局唯一）
        /// 使用 Additive 混合模式，实现柔和的发光效果
        /// </summary>
        private static void CreateCachedHaloMaterial()
        {
            if (cachedHaloMaterial == null)
            {
                Shader shader = Shader.Find("Mobile/Particles/Additive");
                if (shader == null)
                    shader = Shader.Find("Legacy Shaders/Particles/Additive");
                if (shader == null)
                    shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null)
                    shader = Shader.Find("Standard");
                if (shader == null)
                {
                    Debug.LogError("[HitObjectFactory] 所有 Halo Shader 均不可用!");
                    return;
                }

                cachedHaloMaterial = new Material(shader);
                cachedHaloMaterial.mainTexture = cachedGlowTexture;

                // HDR 白色发光：RGB 乘以 2.5 实现更强的 Bloom 效果
                Color whiteGlow = new Color(2.5f, 2.5f, 2.5f, 0.85f);
                if (cachedHaloMaterial.HasProperty("_TintColor"))
                    cachedHaloMaterial.SetColor("_TintColor", whiteGlow);
                else if (cachedHaloMaterial.HasProperty("_BaseColor"))
                    cachedHaloMaterial.SetColor("_BaseColor", whiteGlow);
                else
                    cachedHaloMaterial.SetColor("_Color", whiteGlow);
            }
        }

        /// <summary>
        /// 创建缩圈材质（全局唯一）
        /// 使用 Osu/ApproachCircle_SmartDepth Shader，确保缩圈始终置顶显示
        ///
        /// Shader 特性：
        /// - Queue = Transparent+10：比普通透明物体更晚渲染
        /// - Offset -1, -1：解决 Z-Fighting，确保在滑条之上
        /// - ZTest LEqual：正常深度测试，但配合 Offset 实现置顶
        /// </summary>
        private static void CreateCachedApproachCircleMaterial()
        {
            if (cachedApproachCircleMaterial == null)
            {
                // 使用专用的置顶 Shader
                Shader shader = Shader.Find("Osu/ApproachCircle_SmartDepth");
                if (shader == null)
                    shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null)
                    shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                    shader = Shader.Find("Standard");
                if (shader == null)
                {
                    Debug.LogError("[HitObjectFactory] 所有 ApproachCircle Shader 均不可用!");
                    return;
                }

                cachedApproachCircleMaterial = new Material(shader);
                cachedApproachCircleMaterial.mainTexture = cachedApproachTexture;
                if (cachedApproachCircleMaterial.HasProperty("_BaseColor"))
                    cachedApproachCircleMaterial.SetColor("_BaseColor", Color.white);
                else
                    cachedApproachCircleMaterial.color = Color.white;
            }
        }

        #endregion

        #region 程序化纹理生成

        /// <summary>
        /// 生成空心光环纹理（用于 Note 和滑条头的光晕效果）
        ///
        /// 数学原理：
        /// - 内部 (r < 0.72): 完全透明，避免遮挡 Note 主体
        /// - 过渡区 (0.72 ~ 0.80): SmoothStep 平滑淡入
        /// - 外部 (0.80 ~ 1.0): 三次方衰减，模拟真实光照散落
        ///
        /// 这种三次方衰减让光晕紧贴边缘很亮，远处很柔，不会像"边框"
        /// </summary>
        private static Texture2D CreateGlowTexture()
        {
            int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] colors = new Color[size * size];
            Vector2 center = new Vector2(size / 2f, size / 2f);
            float maxRadius = size / 2f;

            // 光环参数：控制发光的形状和范围
            float startRadius = 0.72f; // 内边界：Note 边缘稍内
            float peakRadius = 0.80f; // 峰值位置：Note 物理边缘（最亮）
            float endRadius = 1.0f; // 外边界：光晕扩散范围

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center);
                    float r = dist / maxRadius;
                    float alpha = 0f;

                    if (r < startRadius)
                    {
                        // 内部完全透明
                        alpha = 0f;
                    }
                    else if (r < peakRadius)
                    {
                        // 过渡区：SmoothStep 平滑淡入
                        float t = (r - startRadius) / (peakRadius - startRadius);
                        alpha = t * t * (3f - 2f * t);
                    }
                    else
                    {
                        // 外部：三次方衰减（模拟真实光照）
                        float t = (r - peakRadius) / (endRadius - peakRadius);
                        float linear = 1f - Mathf.Clamp01(t);
                        alpha = linear * linear * linear;
                    }

                    // 整体透明度调整
                    alpha *= 0.8f;
                    colors[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(colors);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// 【新增】生成绝对实心的圆形纹理
        /// 拒绝柔和，拒绝中心透明，就要一个大实心圆饼
        /// </summary>
        private static Texture2D CreateSolidCircleTexture()
        {
            int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] colors = new Color[size * size];
            Vector2 center = new Vector2(size / 2f, size / 2f);
            float maxRadius = size / 2f;

            // 半径控制：留一点边距防止贴图采样越界
            float circleRadius = 0.90f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center);
                    float r = dist / maxRadius;

                    float alpha = 0f;

                    if (r <= circleRadius)
                    {
                        // 内部完全不透明 (Alpha = 1)
                        alpha = 1f;

                        // 边缘稍微做一点点平滑 (0.05的宽度)，避免锯齿太难看，但整体还是硬的
                        float edgeWidth = 0.05f;
                        if (r > circleRadius - edgeWidth)
                        {
                            float t = (r - (circleRadius - edgeWidth)) / edgeWidth;
                            alpha = 1f - t;
                        }
                    }

                    // 颜色设为白色，Alpha 根据上面计算
                    colors[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(colors);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// 生成缩圈纹理（Approach Circle）
        ///
        /// 缩圈是一个从外向内收缩的圆环，用于指示打击时机
        /// 纹理设计：内边缘清晰，外边缘柔和淡出，带发光效果
        /// </summary>
        private static Texture2D CreateApproachTexture()
        {
            int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] colors = new Color[size * size];
            Vector2 center = new Vector2(size / 2f, size / 2f);
            float maxRadius = size / 2f;

            // 圆环参数
            float innerRadius = 0.82f; // 内边界：圆环内侧
            float peakRadius = 0.88f; // 峰值位置（最亮）
            float outerRadius = 1.0f; // 外边界：圆环外侧

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center);
                    float r = dist / maxRadius;

                    float alpha = 0f;
                    if (r >= innerRadius && r <= outerRadius)
                    {
                        if (r < peakRadius)
                        {
                            // 内侧：平滑淡入
                            float t = (r - innerRadius) / (peakRadius - innerRadius);
                            alpha = t * t * (3f - 2f * t); // SmoothStep (平滑插值)
                        }
                        else
                        {
                            // 外侧：柔和发光淡出
                            float t = (r - peakRadius) / (outerRadius - peakRadius);
                            float linear = 1f - Mathf.Clamp01(t);
                            alpha = linear * linear * linear; // 三次方衰减
                        }
                    }

                    colors[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(colors);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// 生成实心圆形纹理（用于 Note 主体）
        ///
        /// 纹理设计：中心实心，边缘柔和淡出
        /// </summary>
        private static Texture2D CreateBodyTexture()
        {
            int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] colors = new Color[size * size];
            Vector2 center = new Vector2(size / 2f, size / 2f);
            float maxRadius = size / 2f;

            // 圆形参数
            float solidRadius = 0.75f; // 实心区域
            float fadeStart = 0.75f; // 淡出开始
            float fadeEnd = 0.92f; // 淡出结束

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center);
                    float r = dist / maxRadius;

                    float alpha = 0f;
                    if (r < solidRadius)
                    {
                        // 实心区域
                        alpha = 1f;
                    }
                    else if (r < fadeEnd)
                    {
                        // 柔和淡出
                        float t = (r - fadeStart) / (fadeEnd - fadeStart);
                        float linear = 1f - Mathf.Clamp01(t);
                        alpha = linear * linear * linear; // 三次方衰减
                    }

                    colors[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(colors);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// 生成跟随球外圆环共享径向渐变纹理（沿 V 从内缘 0 映射到外缘 1）。
        /// 内外边界留零透明度安全边，中间亮芯较原硬边略粗，外缘用混合衰减模拟柔和光学光晕。
        /// </summary>
        private static Texture2D CreateFollowRingTexture()
        {
            var tex = new Texture2D(
                FollowBallRingTexWidth,
                FollowBallRingTexHeight,
                TextureFormat.RGBA32,
                false,
                true
            )
            {
                name = "FollowBall_ComboRingTex",
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 0,
            };

            var colors = new Color[FollowBallRingTexWidth * FollowBallRingTexHeight];
            for (int y = 0; y < FollowBallRingTexHeight; y++)
            {
                float v = (y + 0.5f) / FollowBallRingTexHeight;
                float alpha = EvaluateFollowRingAlpha(v);
                var rowColor = new Color(1f, 1f, 1f, alpha);
                int rowStart = y * FollowBallRingTexWidth;
                for (int x = 0; x < FollowBallRingTexWidth; x++)
                    colors[rowStart + x] = rowColor;
            }

            tex.SetPixels(colors);
            tex.Apply(false, false);
            return tex;
        }

        private static float EvaluateFollowRingAlpha(float v)
        {
            if (v <= FollowBallRingInnerZeroV || v >= FollowBallRingOuterZeroV)
                return 0f;

            if (v < FollowBallRingInnerPeakV)
            {
                float t =
                    (v - FollowBallRingInnerZeroV)
                    / (FollowBallRingInnerPeakV - FollowBallRingInnerZeroV);
                return FollowBallRingPeakAlpha * (t * t * (3f - 2f * t));
            }

            if (v <= FollowBallRingOuterPeakV)
                return FollowBallRingPeakAlpha;

            float fadeT =
                (v - FollowBallRingOuterPeakV)
                / (FollowBallRingOuterZeroV - FollowBallRingOuterPeakV);
            float u = 1f - Mathf.Clamp01(fadeT);
            return FollowBallRingPeakAlpha * (0.72f * u * u * u + 0.28f * u * u);
        }

        #endregion

        #region 公共工厂方法

        /// <summary>
        /// 创建完整的 HitCircle 对象
        ///
        /// 结构层次：
        /// HitCircle_Procedural (根)
        /// ├── Sphere Mesh (主球体碰撞)
        /// ├── NoteController(音符控制器) + SphereCollider(球形碰撞体)
        /// ├── Body (Quad) - 主贴图层
        /// ├── SolidBody (Quad) - 实心层
        /// ├── ApproachCircle (Quad) - 缩圈
        /// └── Halo_Glow (Quad) - 光晕效果
        /// </summary>
        public static GameObject CreateHitCircle()
        {
            EnsureInitialized();

            GameObject root = new GameObject("HitCircle_Procedural");

            // 【核心修改】
            // 1. (可选) 保留原有的 Body 作为底部的光晕/辉光
            CreateBodyLayer(root);

            // 2. 【新增】叠加一个绝对实心的圆层！
            // 这就是你要的"再加一个圆形的贴图贴上去"
            CreateSolidLayer(root);

            CreateApproachCircle(root);
            CreateHalo(root);
            AddNoteController(root);
            AddCollider(root);

            root.layer = 6;

            return root;
        }

        private static void CreateSolidLayer(GameObject parent)
        {
            GameObject solidObj = new GameObject("SolidBody"); // 改个名字，方便你在Inspector里找
            solidObj.transform.SetParent(parent.transform);
            solidObj.transform.localPosition = Vector3.zero;
            solidObj.transform.localRotation = Quaternion.identity;
            solidObj.transform.localScale = Vector3.one; // 大小设为1

            var mf = solidObj.AddComponent<MeshFilter>();
            mf.sharedMesh = cachedQuadMesh;

            var mr = solidObj.AddComponent<MeshRenderer>();

            // ▼▼▼▼▼ 核心：材质设置 ▼▼▼▼▼

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader)
                shader = Shader.Find("Unlit/Transparent");
            if (!shader)
                shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader)
                shader = Shader.Find("Standard");
            if (!shader)
            {
                Debug.LogError("[HitObjectFactory] SolidLayer Shader 不可用!");
                return;
            }

            Material mat = new Material(shader);
            RuntimeMaterialTracker.GetOrAdd(parent).Track(mat); // 登记销毁，防显存泄漏

            // 2. 赋予刚才生成的"大实心圆"贴图
            if (cachedSolidTexture == null)
                cachedSolidTexture = CreateSolidCircleTexture();
            mat.mainTexture = cachedSolidTexture;
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", cachedSolidTexture);
            mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);

            // 3. 强制设置为 Alpha 混合模式 (实心遮挡)
            // 针对 URP/Unlit 的设置
            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1.0f); // Transparent (透明模式)
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 0.0f); // Alpha (不是 Additive!)
            if (mat.HasProperty("_SrcBlend"))
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);

            // 关闭深度写入，防止遮挡问题
            mat.SetInt("_ZWrite", 0);

            // 颜色设为纯白，等待 NoteController 染色
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", Color.white);
            else
                mat.color = Color.white;

            mr.material = mat;

            solidObj.layer = 6;
        }

        /// <summary>
        /// 创建滑条头对象
        ///
        /// 与 HitCircle 的区别：
        /// - 无 Overlay 层
        /// - 使用 ApproachCircleScaler 而非 NoteController
        /// - 碰撞体更大（radius = 0.8）
        /// </summary>
        public static GameObject CreateSliderHead()
        {
            EnsureInitialized();

            GameObject root = new GameObject("SliderHead_Procedural");

            // 2. 【核心修改】创建实心层
            CreateSolidLayer(root);

            // 默认是 1.0，改成 1.1 可以消除与光晕之间的黑边，让视觉上看起来更饱满
            Transform solidTr = root.transform.Find("SolidBody");
            if (solidTr != null)
            {
                solidTr.localScale = Vector3.one * 1.01f;
            }

            // 4. 创建其他组件
            // 注意：不要再调用 CreateBodyLayer(root) 了，它会产生多余的半透明黑底
            CreateApproachCircle(root);
            CreateHalo(root);
            AddApproachCircleScaler(root);
            AddCollider(root, trigger: true, radius: 0.8f);

            root.layer = 6;

            return root;
        }

        /// <summary>
        /// 创建滑条 Tick 小点
        /// 使用共享的 24 边浅紫圆点网格与按队列缓存的透明材质，避免逐实例分配
        /// </summary>
        public static GameObject CreateSliderTick()
        {
            EnsureInitialized();

            GameObject tick = new GameObject("SliderTick_Procedural");

            var mf = tick.AddComponent<MeshFilter>();
            mf.sharedMesh = GetSliderTickMesh();

            var mr = tick.AddComponent<MeshRenderer>();
            var tickMat = GetTickMaterial(DefaultTickRenderQueue);
            if (tickMat != null)
                mr.sharedMaterial = tickMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            tick.layer = 6;

            return tick;
        }

        /// <summary>
        /// 创建跟随球对象
        /// 玩家在滑条上滑动时显示的跟踪球（保留原球体并附着不接射线的外圆环装饰）
        /// </summary>
        public static GameObject CreateFollowBall()
        {
            EnsureInitialized();

            GameObject ball = new GameObject("FollowBall_Procedural");

            var mf = ball.AddComponent<MeshFilter>();
            mf.sharedMesh = cachedSphereMesh;

            var mr = ball.AddComponent<MeshRenderer>();
            var ballMat = CreateFollowBallMaterial();
            RuntimeMaterialTracker.GetOrAdd(ball).Track(ballMat);
            mr.material = ballMat;

            var sc = ball.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.5f;
            PhysicsUtil.EnsureKinematicRigidbody(ball); // 移动碰撞体补 kinematic RB，避免 PhysX broadphase 每帧重建

            ball.layer = 6;

            var ring = EnsureFollowBallRing(ball);
            if (ring != null)
                ring.SetActive(false);

            return ball;
        }

        /// <summary>
        /// 确保跟随球下存在唯一的 Combo 色外圆环装饰（兼容预制体备用路径，不加碰撞体）。
        /// </summary>
        public static GameObject EnsureFollowBallRing(GameObject ball)
        {
            if (ball == null)
                return null;

            Transform existing = ball.transform.Find(FollowBallRingName);
            GameObject ring = existing != null ? existing.gameObject : null;
            if (ring == null)
            {
                ring = new GameObject(FollowBallRingName);
                ring.transform.SetParent(ball.transform, false);
                // 装饰层保持 Default，避免进入音符射线层 (layer 6)
                ring.layer = 0;
            }

            ring.transform.localPosition = Vector3.zero;
            ring.transform.localRotation = Quaternion.identity;
            ring.transform.localScale = Vector3.one;

            var mf = ring.GetComponent<MeshFilter>();
            if (mf == null)
                mf = ring.AddComponent<MeshFilter>();
            mf.sharedMesh = GetFollowRingMesh();

            var mr = ring.GetComponent<MeshRenderer>();
            if (mr == null)
                mr = ring.AddComponent<MeshRenderer>();
            if (mr.sharedMaterial == null)
            {
                var ringMat = GetFollowRingMaterial(DefaultFollowRingRenderQueue);
                if (ringMat != null)
                    mr.sharedMaterial = ringMat;
            }
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            return ring;
        }

        #endregion

        #region 私有构建方法

        private static void EnsureInitialized()
        {
            if (!isInitialized)
            {
                Initialize();
            }
        }

        /// <summary>
        /// 创建 Body 层（主贴图层）
        /// 位于根物体下，显示 Note 的主体颜色（实心圆形）
        /// </summary>
        private static void CreateBodyLayer(GameObject parent)
        {
            GameObject body = new GameObject("Body");
            body.transform.SetParent(parent.transform);
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            body.transform.localScale = Vector3.one;

            var mf = body.AddComponent<MeshFilter>();
            mf.sharedMesh = cachedQuadMesh;

            var mr = body.AddComponent<MeshRenderer>();
            // 始终使用默认 Body 材质（确保透明支持）
            var bodyMat = CreateDefaultBodyMaterial();
            RuntimeMaterialTracker.GetOrAdd(parent).Track(bodyMat);
            mr.material = bodyMat;

            body.layer = 6;
        }

        /// <summary>
        /// 创建缩圈
        /// 纯 2D 平面模式：与 Note 主体在同一 Z 平面
        /// 初始缩放 1.5 倍，缩圈会随时间收缩到 Note 大小，指示打击时机
        /// 使用置顶 Shader 确保缩圈始终在滑条之上显示
        /// </summary>
        private static void CreateApproachCircle(GameObject parent)
        {
            GameObject approach = new GameObject("ApproachCircle");
            approach.transform.SetParent(parent.transform);
            approach.transform.localPosition = Vector3.zero;
            approach.transform.localRotation = Quaternion.identity;
            approach.transform.localScale = Vector3.one * 1.5f;

            var mf = approach.AddComponent<MeshFilter>();
            mf.sharedMesh = cachedQuadMesh;

            var mr = approach.AddComponent<MeshRenderer>();

            // 优先级：外部材质 > 置顶 Shader 材质 > 默认材质
            if (cachedApproachMaterial != null)
            {
                var approachClone = new Material(cachedApproachMaterial);
                RuntimeMaterialTracker.GetOrAdd(parent).Track(approachClone);
                mr.material = approachClone;
                mr.material.mainTexture = cachedApproachTexture;
            }
            else if (cachedApproachCircleMaterial != null)
            {
                mr.material = cachedApproachCircleMaterial;
            }
            else
            {
                var approachMat = CreateDefaultApproachMaterial();
                RuntimeMaterialTracker.GetOrAdd(parent).Track(approachMat);
                mr.material = approachMat;
            }

            approach.layer = 6;
        }

        /// <summary>
        /// 创建光晕效果
        /// 纯 2D 平面模式：与 Body 在同一 Z 平面
        /// 缩放 1.25 倍，使用程序化生成的空心光环纹理，实现边缘柔和的发光
        /// </summary>
        private static void CreateHalo(GameObject parent)
        {
            GameObject halo = new GameObject("Halo_Glow");
            halo.transform.SetParent(parent.transform);
            halo.transform.localPosition = Vector3.zero;
            halo.transform.localRotation = Quaternion.identity;
            halo.transform.localScale = Vector3.one * 1.25f;

            var mf = halo.AddComponent<MeshFilter>();
            mf.sharedMesh = cachedQuadMesh;

            var mr = halo.AddComponent<MeshRenderer>();
            mr.material = cachedHaloMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            halo.layer = 6;
        }

        /// <summary>
        /// 添加 NoteController 组件
        /// 并关联 ApproachCircle 引用
        /// </summary>
        private static void AddNoteController(GameObject go)
        {
            var nc = go.AddComponent<NoteController>();
            Transform approachTr = go.transform.Find("ApproachCircle");
            if (approachTr != null)
            {
                nc.approachCircle = approachTr;
                nc.approachCircleObject = approachTr;
            }
        }

        /// <summary>
        /// 添加 ApproachCircleScaler 组件
        /// 用于滑条头的缩圈动画
        /// </summary>
        private static void AddApproachCircleScaler(GameObject go)
        {
            var scaler = go.AddComponent<ApproachCircleScaler>();
            Transform approachTr = go.transform.Find("ApproachCircle");
            if (approachTr != null)
            {
                scaler.targetTransform = approachTr;
            }
        }

        /// <summary>
        /// 添加球形碰撞体
        /// </summary>
        private static void AddCollider(GameObject go, bool trigger = true, float radius = 0.5f)
        {
            var sc = go.AddComponent<SphereCollider>();
            sc.isTrigger = trigger;
            sc.radius = radius;
            PhysicsUtil.EnsureKinematicRigidbody(go); // 移动碰撞体补 kinematic RB，避免 PhysX broadphase 每帧重建
        }

        #endregion

        #region 默认材质创建

        private static Material CreateDefaultBodyMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
                shader = Shader.Find("Mobile/Particles/Alpha Blended");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError("[HitObjectFactory] Body Shader 不可用!");
                return null;
            }

            var mat = new Material(shader);

            // 设置贴图（兼容不同 Shader 的属性名）
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", cachedBodyTexture);
            if (mat.HasProperty("_MainTex"))
                mat.SetTexture("_MainTex", cachedBodyTexture);
            mat.mainTexture = cachedBodyTexture;

            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", Color.white);
            else
                mat.color = Color.white;

            // 如果是 URP/Unlit，需要设置透明模式
            if (mat.HasProperty("_Surface"))
            {
                mat.SetInt("_Surface", 1); // 1 = Transparent (透明模式)
                mat.SetInt("_Blend", 0); // 0 = Alpha 混合
            }
            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
            }

            return mat;
        }

        private static Material CreateDefaultApproachMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
                shader = Shader.Find("Mobile/Particles/Alpha Blended");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError("[HitObjectFactory] Approach Shader 不可用!");
                return null;
            }

            var mat = new Material(shader);
            mat.mainTexture = cachedApproachTexture;
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", Color.white);
            else
                mat.color = Color.white;

            // 如果是 URP/Unlit，需要设置透明模式
            if (mat.HasProperty("_Surface"))
            {
                mat.SetInt("_Surface", 1); // 1 = Transparent (透明模式)
                mat.SetInt("_Blend", 0); // 0 = Alpha 混合
            }
            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
            }

            return mat;
        }

        private static Material GetOrCreateSharedUnlitMaterial(
            Dictionary<int, Material> cache,
            Color baseColor,
            int renderQueue,
            string debugLabel,
            Texture2D mainTexture = null
        )
        {
            if (cache.TryGetValue(renderQueue, out var cached) && cached != null)
                return cached;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError($"[HitObjectFactory] {debugLabel} Shader 不可用!");
                return null;
            }

            var mat = new Material(shader);
            ConfigureTransparentUnlitMaterial(mat, baseColor, renderQueue, mainTexture);
            cache[renderQueue] = mat;
            return mat;
        }

        private static void ConfigureTransparentUnlitMaterial(
            Material mat,
            Color baseColor,
            int renderQueue,
            Texture2D mainTexture = null
        )
        {
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1.0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.DisableKeyword("_ALPHAMODULATE_ON");
                mat.SetOverrideTag("RenderType", "Transparent");
            }
            else if (mat.HasProperty("_Mode"))
            {
                // Built-in Standard 兜底设为 Fade 模式
                mat.SetFloat("_Mode", 2.0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            }

            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 0.0f);
            if (mat.HasProperty("_Cull"))
                mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            if (mat.HasProperty("_SrcBlend"))
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha"))
                mat.SetInt("_SrcBlendAlpha", (int)UnityEngine.Rendering.BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha"))
                mat.SetInt("_DstBlendAlpha", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite"))
                mat.SetInt("_ZWrite", 0);

            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", baseColor);
            if (mainTexture != null)
            {
                if (mat.HasProperty("_BaseMap"))
                    mat.SetTexture("_BaseMap", mainTexture);
                if (mat.HasProperty("_MainTex"))
                    mat.SetTexture("_MainTex", mainTexture);
                mat.mainTexture = mainTexture;
            }
            mat.renderQueue = renderQueue;
        }

        private static void DestroyRuntimeObject(Object value)
        {
            if (value == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(value);
            else
                Object.DestroyImmediate(value);
        }

        private static void DestroyMaterialCache(Dictionary<int, Material> cache)
        {
            foreach (var pair in cache)
                DestroyRuntimeObject(pair.Value);
            cache.Clear();
        }

        private static Material CreateFollowBallMaterial()
        {
            Shader shader = Shader.Find("Mobile/Particles/Additive");
            if (shader == null)
                shader = Shader.Find("Legacy Shaders/Particles/Additive");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError("[HitObjectFactory] FollowBall Shader 不可用!");
                return null;
            }

            var mat = new Material(shader);

            // HDR 发光白球：亮度适中
            Color whiteGlow = new Color(2.5f, 2.5f, 2.5f, 1.0f);
            if (mat.HasProperty("_TintColor"))
                mat.SetColor("_TintColor", whiteGlow);
            else if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", whiteGlow);
            else
                mat.SetColor("_Color", whiteGlow);

            return mat;
        }

        #endregion

        #region 公共访问器

        /// <summary>
        /// 获取光晕材质（用于滑条头动态生成光晕）
        /// </summary>
        public static Material GetHaloMaterial()
        {
            EnsureInitialized();
            return cachedHaloMaterial;
        }

        /// <summary>
        /// 获取缓存的 Quad Mesh
        /// </summary>
        public static Mesh GetQuadMesh()
        {
            EnsureInitialized();
            return cachedQuadMesh;
        }

        /// <summary>
        /// 获取缓存的滑条 Tick 圆点 Mesh（直径 1，24 边同向三角扇）。
        /// </summary>
        public static Mesh GetSliderTickMesh()
        {
            EnsureInitialized();
            if (cachedTickCircleMesh == null)
                cachedTickCircleMesh = CreateTickCircleMesh();
            return cachedTickCircleMesh;
        }

        /// <summary>
        /// 按渲染队列获取共享的浅紫 Tick 透明材质。
        /// </summary>
        public static Material GetTickMaterial(int renderQueue)
        {
            EnsureInitialized();
            return GetOrCreateSharedUnlitMaterial(
                cachedTickMaterials,
                SliderTickColor,
                renderQueue,
                "Tick"
            );
        }

        /// <summary>
        /// 获取缓存的跟随球外圆环 Mesh。
        /// </summary>
        public static Mesh GetFollowRingMesh()
        {
            EnsureInitialized();
            if (cachedFollowRingMesh == null)
                cachedFollowRingMesh = CreateFollowRingMesh();
            return cachedFollowRingMesh;
        }

        /// <summary>
        /// 获取缓存的跟随球外圆环共享径向渐变纹理。
        /// </summary>
        public static Texture2D GetFollowRingTexture()
        {
            EnsureInitialized();
            if (cachedFollowRingTexture == null)
                cachedFollowRingTexture = CreateFollowRingTexture();
            return cachedFollowRingTexture;
        }

        /// <summary>
        /// 按渲染队列获取共享的跟随球外圆环透明材质（实际 Combo 色通过 MPB 写入）。
        /// </summary>
        public static Material GetFollowRingMaterial(int renderQueue)
        {
            EnsureInitialized();
            return GetOrCreateSharedUnlitMaterial(
                cachedFollowRingMaterials,
                Color.white,
                renderQueue,
                "FollowBallRing",
                GetFollowRingTexture()
            );
        }

        #endregion

        #region 清理

        /// <summary>
        /// 清理所有缓存资源
        /// 应在场景卸载或游戏退出时调用
        /// </summary>
        public static void Cleanup()
        {
            // 清理程序化生成的纹理
            if (cachedGlowTexture != null)
            {
                Object.Destroy(cachedGlowTexture);
                cachedGlowTexture = null;
            }

            if (cachedApproachTexture != null)
            {
                Object.Destroy(cachedApproachTexture);
                cachedApproachTexture = null;
            }

            // 清理程序化生成的材质
            if (cachedHaloMaterial != null)
            {
                Object.Destroy(cachedHaloMaterial);
                cachedHaloMaterial = null;
            }

            if (cachedApproachCircleMaterial != null)
            {
                Object.Destroy(cachedApproachCircleMaterial);
                cachedApproachCircleMaterial = null;
            }
            if (cachedSolidTexture != null)
            {
                Object.Destroy(cachedSolidTexture);
                cachedSolidTexture = null;
            }

            if (cachedBodyTexture != null)
            {
                Object.Destroy(cachedBodyTexture);
                cachedBodyTexture = null;
            }

            if (cachedFollowRingTexture != null)
            {
                DestroyRuntimeObject(cachedFollowRingTexture);
                cachedFollowRingTexture = null;
            }

            if (cachedTickCircleMesh != null)
            {
                DestroyRuntimeObject(cachedTickCircleMesh);
                cachedTickCircleMesh = null;
            }

            if (cachedFollowRingMesh != null)
            {
                DestroyRuntimeObject(cachedFollowRingMesh);
                cachedFollowRingMesh = null;
            }

            DestroyMaterialCache(cachedTickMaterials);
            DestroyMaterialCache(cachedFollowRingMaterials);
            isInitialized = false;
        }

        #endregion
    }
}
