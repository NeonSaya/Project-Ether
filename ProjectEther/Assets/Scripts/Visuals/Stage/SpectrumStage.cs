using OsuVR.Storyboard;
using UnityEngine;
using static OsuVR.SpectrumStageGeometry;

namespace OsuVR
{
    /// <summary>频谱侧台。由 ClubGrid 驱动，灯光与骨架共用一张分区色表。</summary>
    internal sealed class SpectrumStage
    {
        private readonly ClubGridStage owner;
        private readonly StageProjectors projectors;
        private readonly StageAccents accents = new StageAccents();
        private readonly StageHitLights left = new();
        private readonly StageHitLights right = new();
        private readonly SpectrumRail rail = new();
        private readonly Vector3[] sockets = new Vector3[SocketCount];
        private readonly Color32[] palette = new Color32[PaletteWidth * PaletteHeight];
        private readonly StageLightSweep sweep;
        private readonly ReflectionProbe reflection;
        private readonly Mesh frame;
        private readonly Mesh lights;
        private readonly Renderer frameRenderer;
        private readonly Renderer lightRenderer;
        private readonly Texture2D colors;
        private int tier = -1;
        private readonly SpectrumStageGeometry geometry = new();
        private float proximity;
        private bool ready;
        private float bodyEnergy;
        private bool visible;
        private bool changed;
        private float kiaiLevel;
        private float previousTime;
        private int revision;

        internal SpectrumStage(
            ClubGridStage owner,
            StageProjectors projectors,
            MeshFilter frame,
            MeshFilter lights,
            MeshFilter beams,
            ReflectionProbe probe,
            Texture2D colors
        )
        {
            this.owner = owner;
            this.projectors = projectors;
            this.frame = frame.sharedMesh;
            this.lights = lights.sharedMesh;
            this.colors = colors;
            sweep = new StageLightSweep(beams);
            reflection = probe;
            frameRenderer = frame.GetComponent<Renderer>();
            lightRenderer = lights.GetComponent<Renderer>();
            frameRenderer.enabled = lightRenderer.enabled = false;
            // 以截面的曲率分配明暗、柔和金属反光和内侧暗槽。
            SetColor(0, new Color32(7, 6, 16, 255));
            SetColor(1, new Color32(14, 12, 27, 255));
            SetColor(2, new Color32(19, 25, 42, 255));
            SetColor(3, new Color32(33, 44, 64, 255));
            SetColor(4, new Color32(49, 62, 87, 255));
            SetColor(5, new Color32(78, 91, 112, 255));
            SetColor(6, new Color32(104, 123, 149, 255));
            SetColor(7, new Color32(153, 166, 198, 255));
        }

        private Color accentColor = Color.white;
        private Color rose;
        private float activity;
        private float attackDuration = 1.6f;

        internal void Hide()
        {
            accents.Reset();
            sweep.Hide();
            projectors.Hide();
            if (reflection != null)
                reflection.enabled = false;
            visible = false;
            kiaiLevel = 0f;
            if (frameRenderer != null)
                frameRenderer.enabled = false;
            if (lightRenderer != null)
                lightRenderer.enabled = false;
        }

        internal bool Apply(StageLightingSystem system, float density)
        {
            var env = EtherealEnvironment.Instance;
            if (
                system == null
                || env == null
                || env.CurrentPhase != EtherealEnvironment.GamePhase.Playing
            )
            {
                if (visible)
                    Hide();
                return false;
            }
            var settings = SettingsManager.Instance?.Settings;
            int quality = Mathf.Clamp(settings?.qualityLevel ?? 1, 0, 3);
            var screen = HolographicScreenManager.Instance;
            float position = screen != null ? screen.GetStageProximity() : 0f;
            if (quality != tier || !Mathf.Approximately(position, proximity))
            {
                tier = quality;
                proximity = position;
                ready = geometry.Build(tier, proximity, frame, lights, sockets);
                accents.Prepare(tier);
                if (!ready)
                    Hide();
            }
            if (!ready)
                return false;

            var r = system.Response;
            if (
                !visible
                || !r.InGameplay
                || r.TimelineRevision != revision
                || r.AnimationTime < previousTime
            )
            {
                kiaiLevel = 0f;
                revision = r.TimelineRevision;
                activity = r.Activity;
                accentColor = r.Accent;
                bodyEnergy = 0f;
                left.Reset();
                right.Reset();
                rail.Advance(r.Spectrum, 0, true);
            }
            else if (!r.IsPaused)
            {
                float dt = Mathf.Max(0f, r.AnimationTime - previousTime);
                left.Advance(r.Hits.Left, dt);
                right.Advance(r.Hits.Right, dt);
                rail.Advance(r.Spectrum, dt, false);
                activity = Mathf.Lerp(activity, r.Activity, 1f - Mathf.Exp(-4f * dt));
                float band = (r.Low * .43f + r.Mid * .35f + r.High * .22f);
                bodyEnergy = Mathf.Lerp(
                    bodyEnergy,
                    Mathf.Sqrt(band),
                    1f - Mathf.Exp(-(band > bodyEnergy * bodyEnergy ? 4f : 1.5f) * dt)
                );
                accentColor = Color.Lerp(accentColor, r.Accent, 1f - Mathf.Exp(-1.8f * dt));
                if (!r.IsKiai || r.KiaiElapsed < .08f)
                    attackDuration = Mathf.Clamp(r.BeatSeconds * 4f, 1.1f, 2.6f);
                kiaiLevel = Mathf.MoveTowards(
                    kiaiLevel,
                    r.IsKiai ? 1f : 0f,
                    dt * (r.IsKiai ? 2.5f : 1.4f)
                );
            }
            previousTime = r.AnimationTime;

            // 动态幕布优先，单独压低侧台，不调整幕布、原有光柱或打击亮度。
            float strength = screen != null && screen.HasMovingImage ? .64f : 1f;
            float gain =
                strength
                * (1f - .54f * r.Rest)
                * (1f - .23f * activity)
                * Mathf.Clamp01(owner.opacity / .45f)
                * Mathf.Clamp(owner.glowScale / .75f, 0f, 1.5f);
            var eye = owner.transform.InverseTransformPoint(env.ListenerPosition);
            sweep.Apply(tier, proximity, r.PhrasePhase, kiaiLevel, eye, sockets, geometry.Mounts);
            Illuminate(r, gain);
            env.BindStageRail();
            reflection.intensity = (.27f + .45f * bodyEnergy + .15f * kiaiLevel) * strength;
            if (changed || (r.InGameplay && !r.IsPaused))
            {
                rail.Write(palette);
                colors.SetPixels32(palette);
                colors.Apply(false, false);
                changed = false;
            }
            if (!visible)
            {
                reflection.enabled = reflection.customBakedTexture != null;
                frameRenderer.enabled = lightRenderer.enabled = true;
                visible = true;
            }
            return accents.Update(
                r,
                tier,
                density,
                gain,
                accentColor,
                sockets,
                geometry.Mounts.Lens,
                owner.transform
            );
        }

        private void Illuminate(in StageLightingSystem.StageResponse r, float gain)
        {
            var tones = r.Tones.Active ? r.Tones : new StageTones(0f, 0f, 0f);
            var cool = Color.Lerp(tones.Left, accentColor, .13f);
            var distant = Color.Lerp(tones.Air, accentColor, .16f);
            rose = Color.Lerp(tones.Right, accentColor, .12f);
            projectors.Apply(
                tier,
                sockets,
                proximity,
                r.PhrasePhase,
                kiaiLevel,
                bodyEnergy,
                cool,
                rose,
                gain,
                left,
                right,
                geometry.Mounts.Lens,
                sweep.Targets
            );
            float breath = .5f - .5f * Mathf.Cos(2 * Mathf.PI * r.PhrasePhase);
            float energy = .34f * bodyEnergy + .15f * breath;
            float travel = r.IsKiai ? r.KiaiElapsed / attackDuration : 2f;
            for (int i = 0; i < Zones; i++)
            {
                float t = i / (float)(Zones - 1);
                int first = i * SpectrumRail.Count / Zones;
                int end = (i + 1) * SpectrumRail.Count / Zones;
                float local = r.Spectrum != null ? r.Spectrum.GetRailEnergy(first, end) : 0f;
                float hitL = left.At(t);
                float hitR = right.At(t);
                float wave = .5f + .5f * Mathf.Cos(2f * Mathf.PI * (r.MeasurePhase - t));
                wave *= wave;
                var tint = Color.Lerp(cool, distant, Mathf.SmoothStep(0f, 1f, t));
                // 灯槽复用当地频谱，击打时从近端向外送出一小段亮波。
                SetLight(
                    Rail + i,
                    tint,
                    gain * (.18f + local * .54f + wave * .095f),
                    gain * (hitL * .69f + left.Tick * .22f),
                    gain * (hitR * .69f + right.Tick * .22f)
                );
                SetLight(
                    Wing + i,
                    tint,
                    gain
                        * (
                            .27f
                            + local * .23f
                            + energy * .69f
                            + wave * .08f
                            + Pulse(travel - .28f * t) * .23f
                        ),
                    gain * (left.Clap * .37f + hitL * .38f),
                    gain * (right.Clap * .37f + hitR * .38f)
                );
                float beam = .32f + .125f * r.High + .165f * r.Mid + .035f * r.Beat + energy * .72f;
                float lift = .19f * kiaiLevel;
                SetLight(
                    Crown + i,
                    Color.Lerp(cool, Color.white, .18f * t),
                    gain
                        * (beam + .12f * wave + lift + Pulse(travel - .2f - t * .44f) * .55f)
                        * (1f - .38f * t),
                    gain
                        * (
                            .15f * left.Whistle
                            + hitL * (.23f + .59f * left.Whistle)
                            + .23f * left.Finish
                        ),
                    gain
                        * (
                            .15f * right.Whistle
                            + hitR * (.23f + .59f * right.Whistle)
                            + .23f * right.Finish
                        )
                );
                SetLight(
                    Horizon + i,
                    Color.Lerp(distant, cool, wave * .24f),
                    gain
                        * (beam + .1f * (1f - wave) + lift + Pulse(travel - .43f - t * .52f) * .57f)
                        * (1f - .38f * t),
                    gain * (.57f * hitL * left.Clap + .62f * left.Finish),
                    gain * (.57f * hitR * right.Clap + .62f * right.Finish)
                );
            }
            SetLight(Deck, distant, gain * (.23f + .06f * r.Beat + .43f * energy));
            SetLight(
                NearPort,
                cool,
                gain * (.34f + .2f * bodyEnergy + .39f * Pulse(travel)),
                gain * (.59f * left.Body + .52f * left.Clap),
                gain * (.59f * right.Body + .52f * right.Clap)
            );
            SetLight(
                FarPort,
                distant,
                gain * (.31f + .15f * bodyEnergy + .46f * Pulse(travel - .25f)),
                gain * .6f * left.Finish,
                gain * .6f * right.Finish
            );
            for (int i = 0; i < tier + 2; i++)
            {
                // 分组依次展开，主歌保留暗位，Kiai 让远近两组依次接棒。
                float u = .5f + .5f * Mathf.Cos((r.MeasurePhase - i * .224f) * 2f * Mathf.PI);
                float lead = Pulse(travel - i * .13f);
                float strength =
                    .13f
                    + .31f * energy
                    + .09f * r.Beat
                    + .28f * u * u
                    + .23f * kiaiLevel
                    + .34f * lead;
                float position = SpectrumRail.Progress(sockets[FirstFan + i * 2].z);
                SetLight(
                    Fan + i,
                    Color.Lerp(cool, distant, (i % 3) * .31f),
                    gain * strength,
                    gain * (.58f * left.At(position) + .32f * left.Finish),
                    gain * (.58f * right.At(position) + .32f * right.Finish)
                );
            }
        }

        private static float Pulse(float phase)
        {
            return phase > 0f && phase < .3f ? Mathf.Sin(phase * Mathf.PI / .3f) : 0f;
        }

        private void SetLight(
            int index,
            Color tint,
            float level,
            float leftHit = 0f,
            float rightHit = 0f
        )
        {
            var warm = Color.Lerp(tint, rose, index < Horizon ? .78f : .56f);
            // 重音短暂提亮灯芯，外沿保留各自的冷暖色，不把两侧一起洗白。
            tint = Color.Lerp(tint, Color.white, leftHit * .64f) * Mathf.Min(.95f, level + leftHit);
            warm =
                Color.Lerp(warm, Color.white, rightHit * .64f) * Mathf.Min(.95f, level + rightHit);
            warm.a = 1;
            SetColor(index + PaletteWidth / 2, warm);
            tint.a = 1;
            SetColor(index, tint);
        }

        private void SetColor(int index, Color32 color)
        {
            var prev = palette[index + PaletteWidth * (RampRows - 1)];
            if (prev.r == color.r && prev.g == color.g && prev.b == color.b && prev.a == color.a)
                return;
            for (int row = 0; row < RampRows; row++)
            {
                float t = Mathf.Min(1f, row / 13.5f);
                // 低亮度同时衰减颜色与覆盖率，防止 8 位透明度的第一阶出现可见硬边。
                var shade = color;
                if (t < .46f)
                {
                    float k = Mathf.Sqrt(t / .46f);
                    shade.r = (byte)(color.r * k);
                    shade.g = (byte)(color.g * k);
                    shade.b = (byte)(color.b * k);
                }
                shade.a = (byte)Mathf.RoundToInt(t * t * Mathf.Max(.46f, t) * 255f);
                palette[index + PaletteWidth * row] = shade;
            }
            changed = true;
        }
    }
}
