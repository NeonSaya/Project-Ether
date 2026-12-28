using UnityEngine;
using static OsuVR.AtriumCues;
using static OsuVR.AtriumModel;

namespace OsuVR
{
    /// <summary>主菜单和曲库所在的环形大厅。发光槽、镜像和聚光灯共用模型的灯位及左右配色。</summary>
    internal sealed class EtherAtrium
    {
        private readonly AtriumModel model;
        private readonly StageProjectors projectors;
        private readonly ReflectionProbe mirror;
        private readonly Texture stageReflection;
        private readonly Cubemap atriumReflection;
        private readonly Texture2D palette;
        private readonly AtriumParticles particles;
        private Color left,
            right;
        private float clock;
        private bool dirty;
        private readonly Color32[] pixels = new Color32[Columns * Rows];
        private bool visible;
        internal Color SkyColor { get; private set; }

        internal EtherAtrium(
            MeshFilter shell,
            MeshFilter lamps,
            MeshFilter horizon,
            Renderer glass,
            StageProjectors projectors,
            ReflectionProbe mirror,
            Texture2D palette,
            AtriumParticles particles,
            Mesh shafts
        )
        {
            model = new AtriumModel(shell, lamps, horizon, glass, shafts);
            this.projectors = projectors;
            this.mirror = mirror;
            stageReflection = mirror.customBakedTexture;
            atriumReflection = Resources.Load<Cubemap>("Stage/AtriumLight");
            this.palette = palette;
            this.particles = particles;
            for (int side = 0; side < Columns; side += Columns / 2)
            {
                Paint(side, new Color32(4, 6, 13, 255));
                Paint(side + 1, new Color32(10, 13, 25, 255));
                Paint(side + 2, new Color32(19, 27, 45, 255));
                Paint(side + 3, new Color32(35, 46, 67, 255));
                Paint(side + 4, new Color32(54, 68, 93, 255));
                Paint(side + 5, new Color32(78, 90, 116, 255));
                Paint(side + 6, new Color32(111, 126, 152, 255));
                Paint(side + 7, new Color32(155, 173, 199, 255));
            }
        }

        internal void Hide()
        {
            if (!visible)
                return;
            visible = false;
            particles.Hide();
            model.SetVisible(false);
            projectors.Hide();
            if (mirror != null)
            {
                mirror.enabled = false;
                mirror.customBakedTexture = stageReflection;
            }
        }

        internal bool Apply(EtherealEnvironment environment, AtriumCues cues, float gain)
        {
            int quality = Mathf.Clamp(SettingsManager.Instance?.Settings.qualityLevel ?? 1, 0, 3);
            if (!model.Build(quality, cues.Current))
            {
                Hide();
                return false;
            }
            environment.BindAtrium();
            cues.Listen();
            var (cool, warm, intensity, speed) = cues.Current switch
            {
                Page.Showroom => (new Color(.28f, .92f, 1f), new Color(.72f, .86f, 1f), .82f, .62f),
                Page.Library => (new Color(.29f, .75f, 1f), new Color(.88f, .47f, 1f), .81f, .78f),
                Page.Settings => (
                    new Color(.29f, .96f, .97f),
                    new Color(.42f, .69f, 1f),
                    .69f,
                    .37f
                ),
                Page.Credits => (new Color(.58f, .63f, 1f), new Color(1f, .68f, .485f), .75f, .41f),
                Page.Result => (new Color(.36f, .78f, 1f), new Color(1f, .53f, .71f), .93f, .69f),
                _ => (new Color(.27f, .854f, 1f), new Color(1f, .55f, .81f), .93f, .84f),
            };
            float dt = Mathf.Min(.08f, Time.unscaledDeltaTime);
            float reveal = cues.RankAge;
            if (reveal >= 0f)
            {
                var medal = Color.Lerp(cues.RankColor, Color.white, .34f);
                cool = Color.Lerp(cool, medal, .53f);
                warm = Color.Lerp(warm, medal, .92f);
            }
            float blend = visible ? 1f - Mathf.Exp(-dt * 4.6f) : 1f;
            left = Color.Lerp(left, cool, blend);
            right = Color.Lerp(right, warm, blend);
            clock += dt * (speed + .54f * cues.Energy);
            float pulse = .5f + .5f * Mathf.Sin(clock * .71f);
            var sky = cues.Current switch
            {
                Page.Library => new Color(.284f, .255f, .41f),
                Page.Credits => new Color(.386f, .288f, .337f),
                Page.Showroom or Page.Settings => new Color(.226f, .304f, .352f),
                Page.Result => Color.Lerp(
                    new Color(.278f, .256f, .33f),
                    new Color(.372f, .321f, .309f),
                    warm.g
                ),
                _ => new Color(.304f, .313f, .395f),
            };
            sky *= .947f + .045f * pulse + .09f * cues.Energy;
            sky.a = 1f;
            SkyColor = Color.Lerp(SkyColor, sky, blend);
            gain *= intensity;
            Illuminate(0, left, cues, gain);
            Illuminate(Columns / 2, right, cues, gain);
            if (dirty)
            {
                palette.SetPixels32(pixels);
                palette.Apply(false, false);
                dirty = false;
            }
            float finish = reveal < 0 ? 0f : Mathf.Exp(-1.8f * reveal);
            projectors.Illuminate(
                model,
                quality,
                left,
                right,
                (.64f + .29f * pulse + .94f * cues.Energy + .83f * finish) * gain
            );
            particles.Apply(environment, cues, model, quality, gain, left, right);
            if (!visible)
            {
                if (atriumReflection != null)
                    mirror.customBakedTexture = atriumReflection;
                mirror.enabled = mirror.customBakedTexture != null;
                mirror.intensity = .32f;
                model.SetVisible(true);
                visible = true;
            }
            return true;
        }

        private void Illuminate(int start, Color tint, AtriumCues cues, float gain)
        {
            var air = new Color(.55f, .5f, .98f);
            var rim = Color.Lerp(tint, Color.white, .48f);
            var neutral = new Color(.88f, .93f, 1f);
            float wave = .5f + .5f * Mathf.Sin(.79f * clock + start);
            void Level(int i, Color color, float scale)
            {
                color *= Mathf.Clamp01(scale * gain);
                color.a = 1;
                Paint(start + i, color);
            }
            // 开演时近拱脚先于黑幕轻收；结算时远景弧脚暂留本侧舞台色。
            float foot = 1f - .42f * Mathf.SmoothStep(0f, 1f, cues.Departure * 1.8f);
            float echo = .24f * cues.Afterglow;
            var stage = cues.CarryColor(start == 0 ? 0 : 1);
            // 8–23 为弧架，24–39 为依次向外的十六片共鸣板。
            for (int i = 0; i < 16; i++)
            {
                float u = i / 15f;
                float shimmer = .5f + .5f * Mathf.Cos(6.28f * u - .85f * clock);
                float band = cues.Bands[i];
                float crest = cues.RankAge * 1.07f - u;
                float roll = cues.RankAge < 0 ? 0 : Mathf.Exp(-crest * crest * 24);
                var arc = Color.Lerp(tint, neutral, .20f + .8f * Mathf.SmoothStep(0, 1, u));
                if (echo > 0f && i < 4)
                {
                    var mixed = Color.Lerp(arc, stage, echo * (1f - i * .25f));
                    arc =
                        mixed * (arc.maxColorComponent / Mathf.Max(.001f, mixed.maxColorComponent));
                }
                Level(8 + i, arc, .41f + .135f * shimmer + .27f * band + .48f * roll);
                Level(
                    24 + i,
                    Color.Lerp(air, tint, .4f + .6f * u),
                    .27f + .107f * shimmer + .61f * band + .31f * roll
                );
            }
            Level(40, air, .41f);
            Level(41, rim, .34f + .21f * cues.Energy);
            Level(42, air, .39f);
            Level(43, Color.Lerp(air, tint, .38f), .22f);
            Level(44, tint, .46f + wave * .06f);
            Level(45, rim, .56f * foot);
            Level(46, Color.Lerp(air, neutral, .45f), .35f);
            Level(47, air, .35f);
            Level(48, rim, foot * (.42f + .11f * wave + .17f * cues.Energy));
            Level(
                49,
                Color.Lerp(tint, neutral, .28f),
                foot * (.44f - .095f * wave + .21f * cues.Energy)
            );
            Level(50, Color.Lerp(tint, air, .266f), .38f + .064f * wave + .124f * cues.Energy);
            Level(51, neutral, .342f);
            Level(52, neutral, .67f + .15f * wave);
            Level(54, Color.Lerp(air, neutral, .65f), .44f);
            Level(55, neutral, .45f);
            for (int i = Lens; i <= Crest; i++)
                Level(i, rim, (i <= Far ? foot : 1f) * (.51f + .14f * wave + .32f * cues.Energy));
            for (int i = 0; i < 3; i++)
                Level(
                    61 + i,
                    Color.Lerp(tint, air, i * .5f),
                    .39f + .11f * wave * (1 - i * .5f) + .16f * cues.Energy
                );
        }

        private void Paint(int id, Color32 color)
        {
            var previous = pixels[id + (Rows - 1) * Columns];
            if (
                previous.a == 255
                && previous.r == color.r
                && previous.g == color.g
                && previous.b == color.b
            )
                return;
            dirty = true;
            for (int y = 0; y < Rows; y++)
            {
                float v = y / (Rows - 1f);
                var c = color;
                if (v < .46f)
                {
                    float falloff = Mathf.Sqrt(v / .46f);
                    c.r = (byte)(color.r * falloff);
                    c.g = (byte)(color.g * falloff);
                    c.b = (byte)(color.b * falloff);
                }
                c.a = (byte)Mathf.RoundToInt(v * v * Mathf.Max(.46f, v) * 255f);
                pixels[id + y * Columns] = c;
            }
        }
    }
}
