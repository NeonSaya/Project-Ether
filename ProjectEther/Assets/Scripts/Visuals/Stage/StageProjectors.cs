using UnityEngine;

namespace OsuVR
{
    /// <summary>实际照亮暗镜面和金属的窄角灯，仅投向舞台所在的 TransparentFX 层。</summary>
    internal sealed class StageProjectors
    {
        internal const int MaxLights = 6;
        internal const int StageLayer = 1;

        private readonly Light[] spots = new Light[MaxLights];
        private bool inAtrium;
        internal StageBeamPalette Beams { get; set; }
        internal StageChoreography Motion { get; set; }

        internal void Mount(int index, GameObject mount)
        {
            var lamp = mount.AddComponent<Light>();
            lamp.enabled = false;
            lamp.type = LightType.Spot;
            // 运行时添加的灯直接用实时光照，玩家运行库不提供编辑器烘焙模式的写入接口。
            lamp.shadows = LightShadows.None;
            lamp.cullingMask = 1 << StageLayer;
            lamp.bounceIntensity = 0f;
            lamp.renderMode = LightRenderMode.ForcePixel;
            SetCone(lamp, index, false);
            spots[index] = lamp;
        }

        private static void SetCone(Light lamp, int index, bool hall)
        {
            lamp.spotAngle =
                index < 2 ? 24f
                : hall ? 5f
                : 6.4f;
            lamp.innerSpotAngle = lamp.spotAngle * .33f;
            lamp.range = 14f;
        }

        internal void Hide()
        {
            if (inAtrium)
                SetRig(false);
            foreach (var lamp in spots)
                if (lamp != null)
                    lamp.enabled = false;
        }

        // 大厅和游玩共用同一组灯。还原锥角和照距后再把控制权交回打歌舞台。
        private void SetRig(bool hall)
        {
            inAtrium = hall;
            for (int i = 0; i < spots.Length; i++)
            {
                var lamp = spots[i];
                if (lamp == null)
                    continue;
                SetCone(lamp, i, hall);
            }
        }

        internal void Illuminate(
            AtriumModel model,
            int quality,
            Color left,
            Color right,
            float gain
        )
        {
            if (!inAtrium)
                SetRig(true);
            for (int i = 0; i < spots.Length; i++)
            {
                var lamp = spots[i];
                if (i >= quality * 2 || gain <= 0f)
                {
                    lamp.enabled = false;
                    continue;
                }
                int side = i & 1;
                var source = model.Socket(AtriumModel.Lens + i / 2, side);
                // 入射角以正常眼高和地面镜像确定。移动头部时，高光随观察角变化。
                var target =
                    i < 2
                        ? new Vector3(source.x, 0f, source.z) * (2.46f / (2.46f + source.y))
                        : model.Socket(i < 4 ? AtriumModel.Shoulder : AtriumModel.Crest, side);
                var direction = target - source;
                lamp.transform.SetLocalPositionAndRotation(
                    source,
                    Quaternion.LookRotation(direction)
                );
                lamp.range = direction.magnitude * 1.48f;
                lamp.intensity = direction.sqrMagnitude * gain * (i < 2 ? .156f : 12f);
                lamp.color = side == 0 ? left : right;
                lamp.enabled = true;
            }
        }

        // 低档管线禁用额外灯，中档仅支持两盏。高与超高共享管线，按玩家预设区分灯组。
        internal void Apply(
            int quality,
            Vector3[] sockets,
            float proximity,
            float phase,
            float kiai,
            float energy,
            Color left,
            Color right,
            float gain,
            StageHitLights leftHits,
            StageHitLights rightHits,
            Vector3 lens,
            Vector3[] targets
        )
        {
            int budget = quality * 2;
            for (int i = 0; i < spots.Length; i++)
            {
                var lamp = spots[i];
                if (i >= budget || gain <= 0)
                {
                    lamp.enabled = false;
                    continue;
                }
                bool isLeft = (i & 1) == 0;
                float sign = isLeft ? -1f : 1f;
                int side = i & 1;
                float wave = Motion?.Deck(side, phase) ?? 0;
                var color = isLeft ? left : right;
                var hits = isLeft ? leftHits : rightHits;
                Vector3 origin,
                    focus;
                float power;
                if (i < 2)
                {
                    // 从环核下方掠过地台，入射方向跟随该侧的乐句。
                    origin = new Vector3(sign * (lens.x - .1f), lens.y, lens.z);
                    focus = new Vector3(
                        sign * (7.64f + 4.22f * proximity + 1.22f * wave),
                        0f,
                        10.2f
                    );
                    power = 36f;
                }
                else
                {
                    // 真实聚光灯和空气中的光锥共用起止点。按距离平方补偿远处的入射光。
                    int pair =
                        i < 4
                            ? SpectrumStageGeometry.NearArcPair
                            : SpectrumStageGeometry.FarArcPair;
                    if (Beams != null)
                        color = Beams.Get(side, pair, color);
                    origin =
                        sockets[SpectrumStageGeometry.FirstFan + pair * 2 + side]
                        + Vector3.up * .008f;
                    focus = targets[i - 2];
                    float d = (focus - origin).magnitude;
                    lamp.range = d * 1.32f;
                    power = d * d * (i < 4 ? 18f : 27f);
                }
                lamp.transform.SetLocalPositionAndRotation(
                    origin,
                    Quaternion.LookRotation(focus - origin)
                );
                // 台面承接底鼓，掌声打亮近弧，哨音与镲片沿远端金属面收尾。
                float response =
                    i < 2 ? 1.38f * hits.Body + .38f * hits.Tick + .57f * hits.Finish
                    : i < 4 ? 1.4f * hits.Clap + .63f * hits.Body
                    : 1.16f * hits.Whistle + 1.55f * hits.Finish;
                lamp.color = Color.Lerp(color, Color.white, .19f * response);
                // 灯芯、散射和实际受光面交接同一组底光，击打仍有完整的独立响应。
                float level =
                    Motion == null ? 1f
                    : i < 2 ? Motion.FloorLevel
                    : i < 4 ? Motion.NearLevel
                    : Motion.FarLevel;
                lamp.intensity = Mathf.Min(
                    38000f,
                    power
                        * gain
                        * (level * (.22f + .86f * energy + .32f * kiai + .08f * wave) + response)
                );
                lamp.enabled = true;
            }
        }
    }
}
