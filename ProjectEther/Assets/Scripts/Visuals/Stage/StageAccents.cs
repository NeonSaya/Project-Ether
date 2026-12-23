using Effekseer;
using UnityEngine;
using static OsuVR.SpectrumStageGeometry;

namespace OsuVR
{
    /// <summary>只管理舞台两侧的浮尘、击打余火和 Kiai 喷口。跳转时不补放。</summary>
    internal sealed class StageAccents
    {
        private float secondLaunch;
        private readonly EffekseerHandle[] handles = new EffekseerHandle[4];
        private EffekseerEffectAsset effect;
        private EffekseerEffectAsset motes;
        private EffekseerEffectAsset noteFlare;
        private readonly EffekseerHandle[] sparks = new EffekseerHandle[4];
        private int sparkCount;
        private float lastSpark = float.NegativeInfinity;
        private readonly EffekseerHandle[] drifts = new EffekseerHandle[4];
        private int driftCount;
        private float lastDrift = float.NegativeInfinity;
        private float previousMeasure;
        private int nextPlume;
        private const int OuterLampPair = 2;
        private int count;
        private bool paused;
        private bool wasKiai;
        private bool armed;
        private bool launchFar;
        private bool returnPending;
        private bool inReprise;
        private float lastLaunch = float.NegativeInfinity;
        private float previousTime;
        private int revision;
        internal StageBeamPalette Beams { get; set; }

        internal void Prepare(int tier)
        {
            Reset();
            // 现有低、中预设没有 Effekseer 渲染通道。高、超高在加载期准备一次。
            if (tier >= 2 && effect == null)
                effect = Resources.Load<EffekseerEffectAsset>("Stage/ArcCascade");
            if (tier >= 2 && motes == null)
                motes = Resources.Load<EffekseerEffectAsset>("Stage/OrbitMotes");
            if (tier >= 2 && noteFlare == null)
                noteFlare = Resources.Load<EffekseerEffectAsset>("Stage/NoteFlare");
        }

        private static void Stop(EffekseerHandle[] group, ref int live)
        {
            if (EffekseerSystem.IsValid)
            {
                for (int i = 0; i < live; i++)
                    if (group[i].exists)
                        group[i].Stop();
            }
            live = 0;
        }

        private static void SetPaused(EffekseerHandle[] group, int live, bool value)
        {
            for (int i = 0; i < live; i++)
                if (group[i].exists)
                    group[i].paused = value;
        }

        private static void Prune(EffekseerHandle[] group, ref int live)
        {
            for (int i = live - 1; i >= 0; i--)
                if (!group[i].exists)
                    group[i] = group[--live];
        }

        internal void Reset()
        {
            Stop(handles, ref count);
            Stop(sparks, ref sparkCount);
            Stop(drifts, ref driftCount);
            lastSpark = float.NegativeInfinity;
            nextPlume = 0;
            lastDrift = float.NegativeInfinity;
            paused = false;
            armed = false;
            launchFar = false;
            returnPending = inReprise = false;
            wasKiai = false;
            lastLaunch = float.NegativeInfinity;
        }

        internal bool Update(
            in StageLightingSystem.StageResponse r,
            int tier,
            float density,
            float strength,
            Color accent,
            Vector3[] sockets,
            Vector3 lens,
            Transform stage
        )
        {
            if (
                !r.InGameplay
                || tier < 2
                || density <= 0f
                || effect == null
                || !EffekseerSystem.IsValid
            )
            {
                if (armed || count > 0)
                    Reset();
                return false;
            }

            if (revision != r.TimelineRevision || r.AnimationTime < previousTime)
            {
                Reset();
                revision = r.TimelineRevision;
            }

            if (paused != r.IsPaused)
            {
                paused = r.IsPaused;
                SetPaused(handles, count, paused);
                SetPaused(sparks, sparkCount, paused);
                SetPaused(drifts, driftCount, paused);
            }
            if (paused)
                return count > 0;
            if (count > 0 && r.AnimationTime - lastLaunch > 2.4f)
                Stop(handles, ref count);

            float speed = Mathf.Max(0.1f, r.PlaybackSpeed);
            var tones = r.Tones;
            if (armed && r.Rest == 0 && noteFlare != null)
                PlayHit(r, tier, density, strength, speed, sockets, lens, stage);
            // 原曲在休息段仍可能进入高潮。只在真正变强的小节第一拍触发，跳过、暂停或重试不补发。
            float delta = r.AnimationTime - previousTime;
            float sinceLaunch = r.AnimationTime - lastLaunch;
            bool contiguous = armed && delta >= 0 && delta < .20f;
            bool music = r.Score != null && r.Arrangement > .9f;
            bool marked = r.IsKiai && !wasKiai && r.Rest == 0f && r.KiaiElapsed < .16f;
            bool firstBeat = r.MeasurePhase < previousMeasure && r.MeasurePhase < .15f;
            // 同一旋律回来时把已有的双侧喷口留到下个强拍，不另起粒子系统，也不重放跳过的入场。
            bool returning = r.Music.Reprise > (inReprise ? .32f : .67f);
            if (!returning || !contiguous || marked)
                returnPending = false;
            else if (!inReprise && music && sinceLaunch > 8f)
                returnPending = true;
            inReprise = returning;
            bool reprise = returnPending && firstBeat && r.Music.Reach > .53f && r.Activity < .77f;
            if (firstBeat)
                returnPending = false;
            bool unmarked =
                music
                && !r.IsKiai
                && firstBeat
                && r.Music.Reach > .36f
                && r.Music.Rise > .30f
                && sinceLaunch > 8f;
            if (
                contiguous
                && (marked || unmarked || reprise)
                && sinceLaunch > 2.4f
                && strength > .08f
            )
            {
                lastLaunch = r.AnimationTime;
                secondLaunch = Mathf.Clamp(r.BeatSeconds, .26f, .67f);
                FirePair(0, marked ? 1.04f : .88f);
                launchFar = tier >= 3 && density >= .5f;
            }
            else if (launchFar && sinceLaunch >= secondLaunch)
            {
                if (contiguous && sinceLaunch < secondLaunch + .16f && strength > .08f)
                    FirePair(2, 1.95f);
                launchFar = false;
            }

            if (contiguous && motes != null && (r.Rest == 0f || (music && r.Music.Reach > .45f)))
                PlayMotes(r, tier, density, strength, speed, sockets, stage);

            armed = true;
            previousTime = r.AnimationTime;
            previousMeasure = r.MeasurePhase;
            wasKiai = r.IsKiai;
            return count > 0;

            void FirePair(int offset, float size)
            {
                for (int j = 0; j < 2; j++)
                {
                    var handle = EffekseerSystem.PlayEffect(
                        effect,
                        stage.TransformPoint(sockets[offset + j])
                    );
                    if (!handle.enabled)
                        continue;
                    handle.SetRotation(
                        stage.rotation * Quaternion.Euler(0f, 0f, j == 0 ? 8f : -8f)
                    );
                    handle.SetScale(Vector3.one * (size * Mathf.Lerp(0.65f, 1f, density)));
                    var source = tones.Side(j);
                    if (Beams != null)
                        source = Beams.Get(j, offset == 0 ? NearArcPair : FarArcPair, source);
                    var color = Color.Lerp(source, Color.white, .52f);
                    color = Color.Lerp(color, accent, .2f);
                    color.a = Mathf.Clamp01(1.14f * strength * Mathf.Sqrt(density));
                    handle.SetAllColor(color);
                    handle.speed = speed;
                    handles[count++] = handle;
                }
            }
        }

        // 侧舱和上弧轮流承接星尘。慢歌不留太长空窗，快歌及密集段降低新生频率。
        private void PlayMotes(
            in StageLightingSystem.StageResponse r,
            int tier,
            float density,
            float gain,
            float speed,
            Vector3[] sockets,
            Transform stage
        )
        {
            float elapsed = r.AnimationTime - lastDrift;
            float interval =
                (tier == 3 ? 1.19f : 1.97f)
                * Mathf.Lerp(1.45f, 1f, density)
                * (1f + .28f * r.Activity)
                * Mathf.Lerp(1f, 1.25f - .41f * r.Music.Reach, r.Arrangement);
            bool downbeat = r.MeasurePhase < previousMeasure && r.MeasurePhase < .12f;
            if (elapsed < interval || (!downbeat && elapsed < interval * 1.2f))
                return;

            Prune(drifts, ref driftCount);
            if (driftCount >= (tier == 3 ? drifts.Length : 2))
                return;
            int side = nextPlume & 1;
            bool high = nextPlume >= 2;
            var origin = sockets[nextPlume];
            if (high)
            {
                // 远端光点略靠近灯架前沿，补偿透视缩小，留在左右视野上方。
                origin.y += 1.65f;
                origin.z -= 3.1f;
            }
            else
            {
                origin.x -= Mathf.Sign(origin.x) * .64f;
                origin.y -= 2.5f;
                origin.z -= .5f;
            }
            var drift = EffekseerSystem.PlayEffect(motes, stage.TransformPoint(origin));
            if (!drift.enabled)
                return;
            var originColor = r.Tones.Side(side);
            if (Beams != null)
                originColor = Beams.Get(side, high ? FarArcPair : NearArcPair, originColor);
            var tint = Color.Lerp(originColor, Color.white, high ? .46f : .32f);
            tint.a = Mathf.Clamp01(gain * Mathf.Sqrt(density) * (high ? 1.1f : .94f));
            drift.SetAllColor(tint);
            drift.speed = speed;
            drift.SetScale(Vector3.one * Mathf.Lerp(.78f, 1f, density) * (high ? 2.42f : 1f));
            drifts[driftCount++] = drift;
            nextPlume = (nextPlume + 1) % SpectrumStageGeometry.FirstFan;
            lastDrift = r.AnimationTime;
        }

        // 稀疏的普通音保留轻微余火，连打时让附加音优先。终结音从两侧同时起。
        private void PlayHit(
            in StageLightingSystem.StageResponse r,
            int tier,
            float density,
            float gain,
            float speed,
            Vector3[] sockets,
            Vector3 lens,
            Transform stage
        )
        {
            var a = r.Hits.Left;
            var b = r.Hits.Right;
            float finish = Mathf.Max(a.Finish, b.Finish);
            float clap = Mathf.Max(a.Clap, b.Clap);
            float whistle = Mathf.Max(a.Whistle, b.Whistle);
            float peak = Mathf.Max(finish, Mathf.Max(clap, whistle));
            bool simple = peak == 0f;
            if (simple)
                peak = Mathf.Max(a.Normal, b.Normal) * .66f;
            if (peak <= .08f || gain <= 0f)
                return;
            float interval =
                simple ? .46f
                : finish > 0 ? .14f
                : (tier == 3 ? .19f : .31f);
            if (finish == 0f)
                interval *= 1f + .46f * r.Activity;
            if (r.AnimationTime - lastSpark < interval)
                return;

            Prune(sparks, ref sparkCount);

            bool both = finish > 0f;
            bool right = simple
                ? b.Normal > a.Normal
                : Mathf.Max(b.Clap, b.Whistle) > Mathf.Max(a.Clap, a.Whistle);
            int first = both || !right ? 0 : 1;
            int last = both || right ? 1 : 0;
            if (sparkCount + last - first >= sparks.Length)
                return;

            // 只用最外侧的近灯和侧舱透镜，避免前探或侧移时远端余火投到滑条边缘。
            bool fromLens = whistle > 0f && !both && clap == 0f;
            float size =
                both ? 1.23f
                : simple ? .68f
                : 1f;
            for (int i = first; i <= last; i++)
            {
                var p = fromLens
                    ? new Vector3((i == 0 ? -1 : 1) * (lens.x - .1f), lens.y, lens.z - .12f)
                    : sockets[SpectrumStageGeometry.FirstFan + 2 * OuterLampPair + i];
                var handle = EffekseerSystem.PlayEffect(noteFlare, stage.TransformPoint(p));
                if (!handle.enabled)
                    continue;
                var originColor = r.Tones.Side(i);
                if (Beams != null && !fromLens)
                    originColor = Beams.Get(i, OuterLampPair, originColor);
                var tint = Color.Lerp(originColor, Color.white, .41f);
                tint.a = Mathf.Clamp01(1.43f * gain * peak * Mathf.Sqrt(density));
                handle.SetAllColor(tint);
                handle.SetScale(Vector3.one * (p.z * .104f * size));
                handle.SetRotation(stage.rotation * Quaternion.Euler(0, 0, i == 0 ? 16 : -16));
                handle.speed = speed;
                sparks[sparkCount++] = handle;
                lastSpark = r.AnimationTime;
            }
        }
    }
}
