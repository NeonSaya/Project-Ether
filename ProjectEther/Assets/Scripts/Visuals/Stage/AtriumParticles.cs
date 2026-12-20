using Effekseer;
using UnityEngine;
using UnityEngine.SceneManagement;
using static OsuVR.AtriumCues;

namespace OsuVR
{
    /// <summary>远景浮尘、从侧舱升起的细光和评级时的短促喷发。只持有大厅自己的特效。</summary>
    internal sealed class AtriumParticles
    {
        private readonly ParticleSystem dust;
        private readonly ParticleSystemRenderer renderer;
        private readonly System.Random random = new(18377);

        // 0 也是合法句柄，未启动的槽不能用 default(EffekseerHandle) 表示。
        private struct Plume
        {
            internal EffekseerHandle? Handle;
            internal Vector3 Edge;
            internal Color Tint;
            internal Color32 Applied;
        }

        private readonly Plume[] columns = new Plume[4];
        private readonly Plume[] finale = new Plume[2];
        private RectTransform panel;
        private readonly ParticleSystem.Particle[] initial = new ParticleSystem.Particle[1480];
        private EffekseerEffectAsset drift;
        private EffekseerEffectAsset plume;
        private int quality = -1;
        private float density;
        private int capacity;
        private float emission;
        private float radius;
        private float depth;
        private bool revealed;
        private Page lastPage;

        internal AtriumParticles(GameObject root)
        {
            dust = root.AddComponent<ParticleSystem>();
            dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = dust.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startSpeed = 0f;
            main.maxParticles = initial.Length;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var driftMotion = dust.velocityOverLifetime;
            driftMotion.enabled = true;
            driftMotion.space = ParticleSystemSimulationSpace.Local;
            driftMotion.orbitalZ = .039f;
            var rate = dust.emission;
            rate.enabled = false;
            var shape = dust.shape;
            shape.enabled = false;
            renderer = root.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            var fade = dust.colorOverLifetime;
            fade.enabled = true;
            fade.color = new ParticleSystem.MinMaxGradient(
                new Gradient
                {
                    alphaKeys = new[]
                    {
                        new GradientAlphaKey(0, 0),
                        new GradientAlphaKey(1, .23f),
                        new GradientAlphaKey(.92f, .62f),
                        new GradientAlphaKey(0, 1),
                    },
                }
            );
        }

        private static void Stop(Plume[] group, int start = 0)
        {
            for (int i = start; i < group.Length; i++)
            {
                if (EffekseerSystem.IsValid && group[i].Handle is { } h && h.exists)
                    h.Stop();
                group[i] = default;
            }
        }

        internal void Hide()
        {
            if (quality < 0)
                return;
            Stop(columns);
            Stop(finale);
            panel = null;
            if (dust != null)
            {
                dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                renderer.enabled = false;
            }
            quality = -1;
            emission = 0f;
        }

        internal void Apply(
            EtherealEnvironment env,
            AtriumCues cues,
            AtriumModel model,
            int tier,
            float gain,
            Color left,
            Color right
        )
        {
            float amount = env.GetParticleDensity();
            if (amount <= 0 || gain <= 0)
            {
                Hide();
                return;
            }
            if (lastPage != cues.Current || quality != tier)
            {
                Hide();
                lastPage = cues.Current;
                if (tier >= 2)
                    panel = FindPanel();
                quality = tier;
                var crest = model.Socket(AtriumModel.Crest, 1);
                radius = new Vector2(crest.x, crest.y).magnitude;
                depth = crest.z;
                density = -1f;
                renderer.sharedMaterial = env.StardustMaterial;
                renderer.enabled = renderer.sharedMaterial != null;
                dust.Play();
                if (tier >= 2 && drift == null)
                    drift = Resources.Load<EffekseerEffectAsset>("Stage/HaloDrift");
                if (tier >= 2 && lastPage == Page.Result && plume == null)
                    plume = Resources.Load<EffekseerEffectAsset>("Stage/ArcCascade");
                revealed = cues.RankAge > .13f;
            }

            if (!Mathf.Approximately(density, amount))
            {
                // 拖动密度时只补足或裁掉差额。保留已经升起的浮尘和侧灯，不重新查找画布。
                if (density > .4f && amount <= .4f)
                {
                    Stop(columns, 2);
                }
                density = amount;
                capacity = Mathf.RoundToInt((456f + tier * 316f) * amount);
                if (lastPage == Page.Settings || lastPage == Page.Credits)
                    capacity = capacity * 4 / 5;
                if (renderer.enabled)
                {
                    int count = dust.GetParticles(initial);
                    for (int i = count; i < capacity; i++)
                    {
                        var p = Create(left, right, gain);
                        p.remainingLifetime = p.startLifetime * (.04f + .96f * Random01());
                        initial[i] = p;
                    }
                    dust.SetParticles(initial, capacity);
                }
            }

            float speed = .74f + cues.Energy * 1.03f;
            if (cues.RankAge >= 0f)
                speed += 1.65f * Mathf.Exp(-1.7f * cues.RankAge);
            var main = dust.main;
            main.simulationSpeed = speed;
            emission += Mathf.Min(.08f, Time.deltaTime) * speed * capacity / 10f;
            while (emission >= 1f)
            {
                if (renderer.enabled && dust.particleCount < capacity)
                    dust.Emit(
                        new ParticleSystem.EmitParams { particle = Create(left, right, gain) },
                        1
                    );
                emission -= 1;
            }

            if (quality < 2 || !EffekseerSystem.IsValid)
                return;
            // 连续发射，单粒寿命由特效工程限制。换页、降档或关闭粒子时才回收句柄。
            int limit = quality == 3 && amount > .4f ? 4 : 2;
            for (int i = 0; i < limit && drift != null; i++)
            {
                int side = i & 1;
                bool upper = i >= 2;
                var color = Color.Lerp(side == 0 ? left : right, Color.white, upper ? .5f : .27f);
                color.a = Mathf.Clamp01(gain * (upper ? .91f : 1.29f) + cues.Energy * .22f);
                if (columns[i].Handle is { } live && live.exists)
                {
                    columns[i].Tint = color;
                    continue;
                }
                var position = model.Socket(upper ? AtriumModel.Crest : AtriumModel.Lens, side);
                float sign = side == 0 ? -1f : 1f;
                if (upper)
                {
                    position += new Vector3(sign * 1.65f, 1.18f, -3.6f);
                }
                else
                {
                    float offset = lastPage switch
                    {
                        Page.Home => .696f,
                        Page.Showroom => .862f,
                        Page.Library => .922f,
                        Page.Result => .892f,
                        _ => .825f,
                    };
                    position.z *= lastPage == Page.Library ? 1.977f : 1.65f;
                    position.x = sign * position.z * offset;
                    position.y = .62f;
                }
                float scale = upper ? 1.86f : 1.18f;
                Play(
                    columns,
                    i,
                    drift,
                    position,
                    color,
                    Vector3.one * scale,
                    .92f,
                    new Vector3(.907f, .63f, .212f)
                );
            }

            if (!revealed && cues.RankAge >= 0 && cues.RankAge < .2f && plume != null)
            {
                revealed = true;
                var tint = Color.Lerp(cues.RankColor, Color.white, .41f);
                tint.a = Mathf.Clamp01(gain);
                for (int side = 0; side < 2; side++)
                {
                    // 从圆环下段向上发射，保留结算卡两翼的水平余量。
                    const float angle = .285f;
                    var point = new Vector3(
                        (side == 0 ? -1 : 1) * radius * Mathf.Cos(angle),
                        radius * Mathf.Sin(angle),
                        depth - .86f
                    );
                    Play(
                        finale,
                        side,
                        plume,
                        point,
                        tint,
                        new Vector3(.93f, 2.14f, .58f),
                        .76f,
                        new Vector3(2.73f, 1.4f, 1.16f)
                    );
                }
            }
            if (panel != null)
            {
                var eye = env.ListenerPosition;
                Attenuate(columns, eye);
                Attenuate(finale, eye);
            }
        }

        // 只在进入页面时取场景自己的主画布。转场遮罩和地面性能面板都在常驻场景。
        private static RectTransform FindPanel()
        {
            var scene = SceneManager.GetActiveScene();
            RectTransform chosen = null;
            float widest = 0;
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (
                    !canvas.isRootCanvas
                    || !canvas.enabled
                    || canvas.renderMode != RenderMode.WorldSpace
                    || canvas.gameObject.scene != scene
                )
                    continue;
                var rect = (RectTransform)canvas.transform;
                float width = rect.rect.width * rect.lossyScale.x;
                if (width <= widest)
                    continue;
                chosen = rect;
                widest = width;
            }
            return chosen;
        }

        // Effekseer 在透明界面后提交。把粒子可达的最内侧、最低点投到实际面板上，
        // 为两眼留出额外余量；侧移时只有将要越过文字的一簇退场。
        private void Attenuate(Plume[] group, Vector3 eye)
        {
            var bounds = panel.rect;
            var center = panel.TransformPoint(bounds.center);
            float depth = center.z - eye.z;
            var size = Vector2.Scale(bounds.size, panel.lossyScale) * .5f;
            if (lastPage == Page.Home)
                size *= .80f;
            else if (lastPage == Page.Showroom)
                size *= .935f;
            else if (lastPage == Page.Result)
                size *= .85f;
            for (int i = 0; i < group.Length; i++)
            {
                ref var item = ref group[i];
                if (item.Handle is not { } h)
                    continue;
                var delta = item.Edge - eye;
                var hit = eye + delta * (depth / Mathf.Max(.01f, delta.z)) - center;
                float gap = Mathf.Max((i % 2 == 0 ? -hit.x : hit.x) - size.x, hit.y - size.y);
                float fade = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.041f, .112f, gap));
                var tint = item.Tint;
                tint.a *= fade * Mathf.Sqrt(density);
                Color32 rgba = tint;
                var last = item.Applied;
                if (rgba.r == last.r && rgba.g == last.g && rgba.b == last.b && rgba.a == last.a)
                    continue;
                if (!h.exists)
                {
                    item = default;
                    continue;
                }
                item.Applied = rgba;
                h.SetAllColor(tint);
            }
        }

        private void Play(
            Plume[] group,
            int slot,
            EffekseerEffectAsset effect,
            Vector3 p,
            Color color,
            Vector3 scale,
            float speed,
            Vector3 margin
        )
        {
            if (group[slot].Handle is { } current && current.exists)
                current.Stop();
            var handle = EffekseerSystem.PlayEffect(effect, dust.transform.TransformPoint(p));
            if (!handle.enabled)
                return;
            handle.SetAllColor(color);
            handle.SetScale(scale);
            handle.speed = speed;
            var inner =
                p
                + Vector3.Scale(
                    new Vector3(slot % 2 == 0 ? margin.x : -margin.x, -margin.y, margin.z),
                    scale
                );
            group[slot] = new Plume
            {
                Handle = handle,
                Tint = color,
                Edge = dust.transform.TransformPoint(inner),
                Applied = color,
            };
        }

        private float Random01() => (float)random.NextDouble();

        private ParticleSystem.Particle Create(Color left, Color right, float gain)
        {
            // 轨道上有疏密不同的两圈亮点，和弧架共用半径、圆心和相位方向。
            // 后方保留较远的慢速浮尘，近处只在文字外侧和上沿发射。
            Vector3 p,
                velocity;
            float size;
            float layer = Random01();
            if (layer < .5f)
            {
                float a = Random01() * 2f * Mathf.PI;
                float width = (Random01() + Random01() - 1f) * .092f;
                float r = radius * ((Random01() < .77f ? .974f : 1.20f) + width);
                p = new Vector3(
                    r * Mathf.Cos(a),
                    r * Mathf.Sin(a),
                    depth - (.62f + Random01() * 1.76f)
                );
                velocity = Vector3.zero;
                size = depth * (.009f + .022f * Random01());
            }
            else if (layer < .75f)
            {
                float z = Mathf.Lerp(7f, 25f, Random01());
                float x =
                    lastPage == Page.Home ? .49f
                    : lastPage == Page.Library ? .795f
                    : .695f;
                p = new Vector3(
                    (x + Random01() * .346f) * z * (Random01() < .5f ? -1 : 1),
                    .54f + Random01() * z * .81f,
                    z
                );
                velocity = Vector3.up * (.13f + .27f * Random01());
                size = (.009f + .021f * Random01()) * z;
            }
            else
            {
                float theta = Mathf.Lerp(.84f, Mathf.PI * 2f - .84f, Random01());
                float r = 6.1f + Random01() * 22f;
                p = new Vector3(
                    Mathf.Sin(theta) * r,
                    1.6f + Random01() * 15f,
                    Mathf.Cos(theta) * r
                );
                velocity = Vector3.up * (.13f + .19f * Random01());
                size = (.005f + .016f * Random01()) * r;
            }
            var color = Color.Lerp(p.x < 0 ? left : right, Color.white, .18f + .69f * Random01());
            color.a = Mathf.Clamp01(gain * (.56f + .71f * Random01())) * (p.y < 0 ? .56f : 1);
            float life = 8 + 4 * Random01();
            return new ParticleSystem.Particle
            {
                position = p,
                velocity = velocity,
                startColor = color,
                startSize = size,
                startLifetime = life,
                remainingLifetime = life,
                randomSeed = (uint)random.Next(1, int.MaxValue),
            };
        }
    }
}
