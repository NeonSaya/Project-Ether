using OsuVR.Storyboard;
using UnityEngine;
using UnityEngine.Rendering;

namespace OsuVR
{
    /// <summary>从整张幕布取样，在水平面上投出柔和倒影。关闭、换曲、重试均不保留旧帧。</summary>
    internal sealed class StageScreenLight
    {
        private readonly Renderer surface;
        private readonly Vector4[] corners = new Vector4[4];
        private readonly System.Action<AsyncGPUReadbackRequest> receive;
        private Material material;
        private ComputeShader filter;
        private int kernel,
            revision;
        private bool pending,
            hasColor,
            bound,
            paused;
        private readonly bool fallback;
        private float opacity;
        private Color targetLeft,
            targetRight;
        private Vector3 boundCenter;
        private float boundIntensity;
        internal bool Reflecting => image != null && current != null;
        internal bool Available => material != null;
        private RenderTexture current,
            next,
            reading,
            retired;
        private Texture image;
        private float nextFrame,
            nextColor,
            lightLevel,
            motion;
        private Color left,
            right;
        private int generation,
            requested;

        internal StageScreenLight(Renderer surface, Shader shader)
        {
            this.surface = surface;
            receive = OnReadback;
            surface.enabled = false;
            if (!shader || !shader.isSupported)
            {
                // 不支持映光时仍保留连续地面，不能退回相互覆盖的两套网格。
                fallback = true;
                material = NeonStageKit.CreateAlphaMaterial(
                    new Color(.014f, .023f, .05f, .74f),
                    NeonStageKit.FadeUp,
                    "StageGlassFallback"
                );
                material.renderQueue = 2870;
                surface.sharedMaterial = material;
                return;
            }
            material = new Material(shader)
            {
                name = "StageGlass",
                hideFlags = HideFlags.DontSave,
                renderQueue = 2870,
            };
            surface.sharedMaterial = material;
            if (
                !SystemInfo.supportsComputeShaders
                || !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGB32)
            )
                return;
            filter = Resources.Load<ComputeShader>("Stage/ScreenWash");
            if (filter && filter.HasKernel("Reduce"))
                kernel = filter.FindKernel("Reduce");
            else
                filter = null;
        }

        private static RenderTexture Allocate(int width)
        {
            var desc = new RenderTextureDescriptor(
                width,
                2 * width / 3,
                RenderTextureFormat.ARGB32,
                0
            )
            {
                enableRandomWrite = true,
                msaaSamples = 1,
                sRGB = false,
            };
            var tex = RenderTexture.GetTemporary(desc);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            // 临时 RT 首次分配可能尚未建出 GPU 资源，需在初始化时建一次，避免备用缓冲在交换前一直触发重置。
            if (!tex.IsCreated())
                tex.Create();
            return tex;
        }

        internal void Hide()
        {
            if (surface)
                surface.enabled = false;
            ClearImage();
        }

        private void ClearImage()
        {
            if (image == null && !current && !next)
                return;
            Invalidate();
            image = null;
            opacity = 0;
            if (material)
            {
                material.SetFloat("_VAL_Valid", 0);
                material.SetTexture("_VAL_CookieTex", null);
            }
            Release(current);
            Release(next);
            current = next = null;
        }

        private void Release(RenderTexture map)
        {
            if (!map)
                return;
            if (pending && map == reading)
                retired = map;
            else
                RenderTexture.ReleaseTemporary(map);
        }

        internal void Dispose()
        {
            Hide();
            if (material)
                Object.Destroy(material);
            material = null;
        }

        private void Invalidate()
        {
            ++generation;
            bound = false;
            nextFrame = nextColor = 0;
            hasColor = false;
            left = right = targetLeft = targetRight = default;
            lightLevel = motion = 0;
        }

        internal void Update(
            HolographicScreenManager screen,
            in StageProfile style,
            in StageLightingSystem.StageResponse response
        )
        {
            if (!material)
                return;
            surface.enabled = true;
            if (fallback)
                return;

            if (response.IsPaused && !paused)
                ++generation;
            paused = response.IsPaused;
            // 进场即可映出当前静态背景。视频与 SB 仍要等谱面时钟及有效合成帧，避免重试时映出旧画面。
            if (
                !style.Reflections
                || !response.OnStage
                || !screen
                || !filter
                || (response.IsOpening && screen.HasMovingImage)
            )
                ClearImage();
            else
                Sample(screen, style, response.TimelineRevision, response.AnimationTime);

            if (paused)
                return;
            float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime * (style.Soft ? 3.1f : 6f));
            left = Color.Lerp(left, targetLeft, blend);
            right = Color.Lerp(right, targetRight, blend);
            var tones = response.Tones.Active ? response.Tones : new StageTones(.2f, 0, 0);
            material.SetColor("_DeckLeft", Tint(tones.Left, false, opacity));
            material.SetColor("_DeckRight", Tint(tones.Right, true, opacity));
            float energy = style.Active ? response.Music.Reach : 0;
            float gain = style.Soft ? .62f : 1f;
            material.SetVector(
                "_DeckDrive",
                new Vector4(
                    (.47f + .36f * energy + .16f * response.Low) * gain,
                    (.68f + energy) * gain,
                    0,
                    0
                )
            );
        }

        private void Sample(
            HolographicScreenManager screen,
            in StageProfile style,
            int timeline,
            float songSeconds
        )
        {
            var source = screen.GetStageImage(
                out var center,
                out var amount,
                out bool storyboard,
                out bool flipY
            );
            if (!source || (source is RenderTexture rt && !rt.IsCreated()))
            {
                ClearImage();
                return;
            }

            bool dynamicImage = screen.HasMovingImage;
            if (image != source || revision != timeline)
            {
                ClearImage();
                if (
                    dynamicImage
                    && StoryboardRenderer.Instance != null
                    && !StoryboardRenderer.Instance.HasStageVideoFrame(songSeconds)
                )
                    return;
                image = source;
                revision = timeline;
                // SB 在 LateUpdate 完成合成，跳转当帧画面仍可能属于上一个时间点。
                if (dynamicImage)
                    return;
            }
            opacity = amount;
            if (paused)
                return;

            int columns = style.LightColumns;
            int rows = 2 * columns / 3;
            bool reset =
                !current
                || !current.IsCreated()
                || !next
                || !next.IsCreated()
                || current.width != columns
                || current.height != rows
                || next.width != columns
                || next.height != rows;
            if (reset)
            {
                Release(current);
                Release(next);
                Invalidate();
                current = Allocate(columns);
                next = Allocate(columns);
                if (!current.IsCreated() || !next.IsCreated())
                {
                    ClearImage();
                    return;
                }
            }
            float now = Time.unscaledTime;
            if (reset || (dynamicImage && now >= nextFrame))
            {
                float interval = 1f / style.SamplesPerSecond;
                nextFrame = now + interval;
                filter.SetTexture(kernel, "Source", source);
                filter.SetTexture(
                    kernel,
                    "Previous",
                    reset ? (Texture)Texture2D.blackTexture : current
                );
                filter.SetTexture(kernel, "Wash", next);
                float mix = reset ? 1f : 1f - Mathf.Exp(-interval * (style.Soft ? 3.7f : 7.5f));
                filter.SetVector(
                    "Layout",
                    new Vector4(
                        1f / next.width,
                        1f / next.height,
                        storyboard ? 2
                            : dynamicImage ? 0
                            : 1,
                        mix
                    )
                );
                filter.SetFloat("SourceFlipY", flipY ? 1f : 0f);
                filter.Dispatch(kernel, next.width, next.height, 1);
                (current, next) = (next, current);
                material.SetTexture("_VAL_CookieTex", current);
            }
            if (
                !pending
                && (!hasColor || dynamicImage)
                && now >= nextColor
                && SystemInfo.supportsAsyncGPUReadback
            )
            {
                nextColor = now + (style.Standalone ? .42f : .21f);
                requested = generation;
                reading = current;
                pending = true;
                AsyncGPUReadback.Request(current, 0, TextureFormat.RGBA32, receive);
            }
            Bind(screen, center, amount, style.Soft);
        }

        private void Bind(HolographicScreenManager screen, Vector3 center, float opacity, bool soft)
        {
            float intensity = Mathf.Min(1.05f, opacity * 2.36f) * (soft ? .54f : 1f);
            if (bound && center == boundCenter && Mathf.Approximately(boundIntensity, intensity))
                return;
            bound = true;
            boundCenter = center;
            boundIntensity = intensity;
            var across = screen.StageWidth;
            var height = screen.StageHeight;
            var a = across * .5f;
            var b = height * .5f;
            corners[0] = center + a - b;
            corners[1] = center - a - b;
            corners[2] = center - a + b;
            corners[3] = center + a + b;
            var x = across / across.sqrMagnitude;
            var y = height / height.sqrMagnitude;
            var uv = Matrix4x4.identity;
            uv.SetRow(0, new Vector4(x.x, x.y, x.z, .5f - Vector3.Dot(x, center)));
            uv.SetRow(1, new Vector4(y.x, y.y, y.z, .5f - Vector3.Dot(y, center)));
            material.SetVectorArray("_VAL_Positions", corners);
            material.SetMatrix("_VAL_CookieWorldToUV", uv);
            material.SetFloat("_VAL_CookieMipCount", 1);
            material.SetFloat("_VAL_Intensity", intensity);
            material.SetFloat("_VAL_Valid", 1);
        }

        // 异步结果只控制光色，绝不作为节拍时钟。换画面时作废旧请求，不阻塞渲染线程。
        private void OnReadback(AsyncGPUReadbackRequest result)
        {
            pending = false;
            reading = null;
            if (retired)
            {
                RenderTexture.ReleaseTemporary(retired);
                retired = null;
            }
            if (requested != generation || paused || result.hasError || !current)
                return;
            var pixels = result.GetData<Color32>();
            int width = current.width;
            if (pixels.Length < width * current.height)
                return;
            Vector3 a = default,
                b = default;
            for (int i = 0; i < pixels.Length; ++i)
            {
                var c = pixels[i];
                var rgb = new Vector3(c.r, c.g, c.b);
                if (i % width < width / 2)
                    a += rgb;
                else
                    b += rgb;
            }
            a /= 255f * current.height * (width / 2);
            b /= 255f * current.height * (width - width / 2);
            var avg = (a + b) * .5f;
            float level = .2126f * avg.x + .7152f * avg.y + .0722f * avg.z;
            motion = hasColor ? Mathf.Clamp01(Mathf.Abs(level - lightLevel) * 4f) : 0;
            float follow = hasColor ? .36f * (1f - motion) : 1f;
            lightLevel = level;
            targetLeft = Color.Lerp(targetLeft, new Color(a.x, a.y, a.z), follow);
            targetRight = Color.Lerp(targetRight, new Color(b.x, b.y, b.z), follow);
            hasColor = true;
        }

        internal float Adapt(bool moving, float opacity)
        {
            if (!moving || opacity <= 0)
                return 1f;
            if (!hasColor)
                return Mathf.Lerp(1f, .64f, Mathf.Clamp01(opacity * 4f));
            // 黑场保留黑场，剪辑和亮场降低外侧对比；静止暗镜头允许灯架接棒。
            float visible = Mathf.SmoothStep(0, 1, Mathf.Clamp01(lightLevel / .046f));
            float gain =
                Mathf.Lerp(.23f, .89f, visible)
                - .28f * Mathf.Clamp01(lightLevel * 1.7f)
                - .2f * motion;
            return Mathf.Lerp(1f, Mathf.Clamp(gain, .17f, .9f), Mathf.Clamp01(opacity * 4));
        }

        // 只读已有取样。黑场、亮场、剪辑和尚未取样的动态幕布都不追加退让。
        internal float Calm(bool moving, float opacity)
        {
            if (!moving || opacity <= 0)
                return 1f;
            if (!hasColor)
                return 0f;
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.046f, .09f, lightLevel))
                * (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, .6f, lightLevel)))
                * (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.05f, .2f, motion)));
        }

        internal Color Tint(Color baseColor, bool isRight, float opacity)
        {
            if (!hasColor)
                return baseColor;
            Color source = isRight ? right : left;
            float m = source.maxColorComponent;
            if (m <= .01f)
                return baseColor;
            var tint = source / m;
            tint.a = 1f;
            return Color.Lerp(
                baseColor,
                tint,
                .34f * Mathf.Clamp01(opacity * 3.5f) * Mathf.Clamp01(m * 6)
            );
        }
    }
}
