using UnityEngine;

namespace OsuVR
{
    internal enum MenuCue
    {
        None,
        Focus,
        Tap,
        Open,
        Back,
        Select,
        Deselect,
        Step,
        Key,
        Confirm,
        Reset,
    }

    /// <summary>世界空间菜单共用的轻量音效。悬停与确认分用音源，切页时尾音仍能播完。</summary>
    internal static class MenuSounds
    {
        private static readonly AudioClip[] Clips = new AudioClip[(int)MenuCue.Reset + 1];
        private static AudioSource focusSource;
        private static AudioSource[] actionSources;
        private static int nextAction;
        private static float lastFocus = float.NegativeInfinity;

        internal static void Play(MenuCue cue, string key = null, AudioClip customClip = null)
        {
            if (cue == MenuCue.None)
                return;

            float now = Time.unscaledTime;
            bool focus = cue == MenuCue.Focus;
            if (focus && focusSource != null && now - lastFocus < 0.048f)
                return;

            var settings = SettingsManager.Instance?.Settings;
            float volume = customClip != null ? (focus ? 0.5f : 0.8f) : Gain(cue);
            if (settings != null)
                volume *= Mathf.Clamp01(settings.masterVolume) * Mathf.Clamp01(settings.sfxVolume);
            if (volume <= 0f)
                return;

            var clip = customClip != null ? customClip : GetClip(cue);
            if (clip == null)
                return;

            EnsureSources();
            var source = focus ? focusSource : actionSources[nextAction];
            if (focus)
                lastFocus = now;
            else
                nextAction = (nextAction + 1) % actionSources.Length;

            source.clip = clip;
            source.volume = volume;
            source.pitch = customClip == null ? Pitch(cue, key) : 1f;
            source.Play();
        }

        private static AudioClip GetClip(MenuCue cue)
        {
            int index = (int)cue;
            if (Clips[index] == null)
            {
                bool original =
                    cue == MenuCue.Focus || cue == MenuCue.Tap || cue == MenuCue.Confirm;
                Clips[index] = original
                    ? Resources.Load<AudioClip>("MainMenu/KeyTick")
                    : Resources.Load<AudioClip>($"MenuAudio/{cue}");
            }
            return Clips[index];
        }

        private static void EnsureSources()
        {
            if (focusSource != null)
                return;

            var root = new GameObject("Menu Feedback Audio");
            Object.DontDestroyOnLoad(root);
            focusSource = AddSource(root);
            actionSources = new[] { AddSource(root), AddSource(root), AddSource(root) };
            nextAction = 0;
        }

        private static AudioSource AddSource(GameObject root)
        {
            var source = root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.priority = 80;
            return source;
        }

        private static float Gain(MenuCue cue) =>
            cue switch
            {
                MenuCue.Focus => 0.13f,
                MenuCue.Key => 0.20f,
                MenuCue.Step => 0.24f,
                MenuCue.Tap => 0.31f,
                MenuCue.Back => 0.37f,
                MenuCue.Confirm => 0.40f,
                _ => 0.42f,
            };

        private static float Pitch(MenuCue cue, string key)
        {
            // 每个控件有固定的细微差别，连续操作同一按钮时音色稳定。
            uint hash = 2166136261;
            if (!string.IsNullOrEmpty(key))
                foreach (char ch in key)
                    hash = unchecked((hash ^ ch) * 16777619);
            float variation = Mathf.Lerp(0.90f, 1.10f, (hash & 255) / 255f);
            return cue == MenuCue.Focus ? variation * 1.13f
                : cue == MenuCue.Tap ? variation * 0.94f
                : variation;
        }
    }
}
