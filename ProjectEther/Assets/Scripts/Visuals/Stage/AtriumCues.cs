using UnityEngine;
using UnityEngine.SceneManagement;

namespace OsuVR
{
    /// <summary>大厅的场景与音乐信号。只读当前试听源，避免按钮音、选曲加载和游戏残音带动灯光。</summary>
    internal sealed class AtriumCues
    {
        internal enum Page
        {
            Home,
            Showroom,
            Library,
            Settings,
            Credits,
            Result,
        }

        internal Page Current { get; private set; }
        internal float RankAge => rankTime < 0f ? -1f : Time.unscaledTime - rankTime;
        internal Color RankColor { get; private set; }
        internal AudioSource Preview { private get; set; }
        internal float Energy { get; private set; }
        internal float[] Bands { get; } = new float[16];

        private static readonly int[] Edges =
        {
            1,
            2,
            3,
            4,
            5,
            7,
            10,
            14,
            20,
            28,
            39,
            55,
            78,
            111,
            157,
            224,
            340,
        };
        private readonly float[] samples = new float[512];
        private float sampleTime;
        private float rankTime = -1;
        private bool departing,
            carried;
        private float entered;
        private StageTones carry;

        internal void Enter(Scene previous, Scene scene)
        {
            Current = scene.name switch
            {
                "SongSelectScene" => Page.Library,
                "SettingsScene" => Page.Settings,
                "CreditsScene" => Page.Credits,
                "ResultScene" => Page.Result,
                _ => Page.Home,
            };
            Preview = null;
            Energy = sampleTime = 0f;
            rankTime = -1f;
            System.Array.Clear(Bands, 0, Bands.Length);
            departing = false;
            // 只有刚结束的演出进入正式结算才保留余色，历史回看一律不用。
            var context = GameContext.Instance;
            if (
                !carried
                || Current != Page.Result
                || context == null
                || context.Review != null
                || context.LastResult == null
            )
                carry = default;
            carried = false;
            entered = Time.unscaledTime;
        }

        // 曲库确认开演并已开始转场后调用。
        internal void Depart()
        {
            var transition = VRSceneTransitionManager.Instance;
            departing = Current == Page.Library && transition != null && transition.IsTransitioning;
        }

        // 跟随原有黑幕；转场失败或结束即复原。
        internal float Departure
        {
            get
            {
                if (!departing)
                    return 0f;
                var transition = VRSceneTransitionManager.Instance;
                if (transition == null || !transition.IsTransitioning)
                {
                    departing = false;
                    return 0f;
                }
                return transition.Curtain;
            }
        }

        internal void Carry(StageTones tones)
        {
            carry = tones;
            carried = tones.Active;
        }

        internal Color CarryColor(int side) => carry.Side(side);

        // 评级揭晓后按大厅换色的节奏交回；未能揭晓时也会自行退去。
        internal float Afterglow
        {
            get
            {
                if (!carry.Active || carried || Current != Page.Result)
                    return 0f;
                float now = Time.unscaledTime;
                float held = 1f - Mathf.SmoothStep(0f, 1f, (now - entered - 2.4f) / .6f);
                if (rankTime >= 0f)
                    held = Mathf.Min(held, Mathf.Exp(-4.6f * (now - rankTime)));
                if (held > .01f)
                    return held;
                carry = default;
                return 0f;
            }
        }

        internal void ShowControllers(bool open)
        {
            if (Current == Page.Home || Current == Page.Showroom)
                Current = open ? Page.Showroom : Page.Home;
        }

        internal void RevealRank(Color color)
        {
            if (Current != Page.Result || rankTime >= 0)
                return;
            RankColor = color;
            rankTime = Time.unscaledTime;
        }

        internal void Listen()
        {
            if (Current != Page.Library)
                return;
            float now = Time.unscaledTime;
            float dt = now - sampleTime;
            if (dt < 1f / 40)
                return;
            sampleTime = now;
            bool audible =
                Preview != null && Preview.isPlaying && !Preview.mute && Preview.volume > .0001f;
            if (!audible && Energy < .0001f)
            {
                if (Energy > 0f)
                    System.Array.Clear(Bands, 0, Bands.Length);
                Energy = 0f;
                return;
            }
            if (audible)
                Preview.GetSpectrumData(samples, 0, FFTWindow.BlackmanHarris);

            float sum = 0;
            for (int i = 0; i < Bands.Length; i++)
            {
                float peak = 0;
                if (audible)
                    for (int j = Edges[i]; j < Edges[i + 1]; j++)
                        peak = Mathf.Max(peak, samples[j]);
                // 高频谱线能量较少，逐段提高增益。快起慢落，收尾不补拍。
                float value = Mathf.Clamp01(Mathf.Sqrt(peak * (10f + .165f * i * i)));
                float weight = 1f - Mathf.Exp(-dt * (value > Bands[i] ? 23f : 5f));
                Bands[i] = Mathf.Lerp(Bands[i], value, weight);
                sum += Bands[i];
            }
            Energy = sum / Bands.Length;
        }
    }
}
