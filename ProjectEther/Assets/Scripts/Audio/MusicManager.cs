using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OsuVR
{
    /// <summary>
    /// 音乐管理器：处理跨场景音乐播放
    /// 在游戏结束时保持音乐继续播放，返回菜单时停止
    /// </summary>
    public class MusicManager : MonoBehaviour
    {
        public static MusicManager Instance { get; private set; }

        private AudioSource audioSource;
        private bool shouldPersist = false;
        private Coroutine fadeRoutine;

        // =========================================================
        // 生命周期
        // =========================================================

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else
            {
                Destroy(gameObject);
                return;
            }
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (fadeRoutine != null)
                StopAndDestroy();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && fadeRoutine != null)
                StopAndDestroy();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && fadeRoutine != null)
                StopAndDestroy();
        }

        /// <summary>
        /// 场景加载回调：返回菜单时停止音乐并销毁
        /// </summary>
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 淡出中的余音不带入新场景
            if (fadeRoutine != null)
            {
                StopAndDestroy();
                return;
            }

            // 如果返回菜单场景，停止音乐
            if (GameContext.Instance != null && scene.name == GameContext.Instance.MenuSceneName)
            {
                StopAndDestroy();
            }
        }

        // =========================================================
        // 公开接口
        // =========================================================

        /// <summary>
        /// 设置音频源引用（从 RhythmGameManager 传入）
        /// </summary>
        public void SetAudioSource(AudioSource source)
        {
            audioSource = source;
        }

        /// <summary>在开播前把主音乐独立出来，进入结算时直接保留正在播放的音源。</summary>
        internal static AudioSource CreateMusicSource(Transform parent, AudioSource template)
        {
            var go = new GameObject("GameplayMusic");
            go.transform.SetParent(parent, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            if (template != null)
            {
                source.outputAudioMixerGroup = template.outputAudioMixerGroup;
                source.clip = template.clip;
                source.pitch = template.pitch;
                source.volume = template.volume;
                source.mute = template.mute;
                source.loop = template.loop;
                source.spatialBlend = template.spatialBlend;
                source.panStereo = template.panStereo;
                source.priority = template.priority;
            }
            return source;
        }

        /// <summary>
        /// 标记音乐需要跨场景保持
        /// </summary>
        public void SetPersist(bool persist)
        {
            shouldPersist = persist;

            if (persist && audioSource != null)
            {
                // 外部传入共用音源时保留迁移兜底，不把玩法管理器带进结算。
                if (audioSource.GetComponent<RhythmGameManager>() != null)
                {
                    var newSource = CreateMusicSource(null, audioSource);
                    if (newSource.clip != null)
                        newSource.timeSamples = audioSource.timeSamples;

                    bool wasPlaying = audioSource.isPlaying;
                    audioSource.Stop(); // 旧源停用，组件随 GameScene 卸载一并销毁

                    if (wasPlaying)
                        newSource.Play();

                    audioSource = newSource;

                    // 音频可视化系统换绑到新源，结算/菜单阶段频谱继续响应
                    if (AudioVisualizationManager.Instance != null)
                        AudioVisualizationManager.Instance.SetTargetAudioSource(newSource);
                }

                // 将 AudioSource 的 GameObject 移动到持久化管理器下
                audioSource.transform.SetParent(null);
                DontDestroyOnLoad(audioSource.gameObject);
            }
        }

        /// <summary>
        /// 停止音乐并销毁
        /// </summary>
        public void StopAndDestroy()
        {
            if (fadeRoutine != null)
            {
                StopCoroutine(fadeRoutine);
                fadeRoutine = null;
            }

            if (audioSource != null)
            {
                audioSource.Stop();
                Destroy(audioSource.gameObject);
                audioSource = null;
            }

            shouldPersist = false;
        }

        /// <summary>
        /// 与转场并行淡出余音，结束后释放音源。无法淡出时立即停止。
        /// </summary>
        internal void FadeOutAndDestroy(float duration)
        {
            if (fadeRoutine != null)
                return;
            if (
                !isActiveAndEnabled
                || !(duration > 0f)
                || audioSource == null
                || audioSource.clip == null
                || !audioSource.isPlaying
                || audioSource.volume <= 0f
                || AudioListener.pause
            )
            {
                StopAndDestroy();
                return;
            }

            fadeRoutine = StartCoroutine(FadeOutRoutine(duration));
        }

        private IEnumerator FadeOutRoutine(float duration)
        {
            float from = audioSource.volume;
            float applied = from;
            float elapsed = 0f;
            while (true)
            {
                elapsed += Time.unscaledDeltaTime;
                if (
                    audioSource == null
                    || !audioSource.isPlaying
                    || elapsed >= duration
                    || AudioListener.pause
                )
                    break;

                // 淡出期间若音量设置被重新应用，以新音量为基准继续收声。
                if (audioSource.volume != applied)
                    from = audioSource.volume;
                float progress = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                audioSource.volume = from * (1f - progress);
                applied = audioSource.volume;
                yield return null;

                var transition = VRSceneTransitionManager.Instance;
                if (transition == null || !transition.IsTransitioning)
                    break;
            }

            fadeRoutine = null;
            StopAndDestroy();
        }

        /// <summary>
        /// 获取当前音频源
        /// </summary>
        public AudioSource GetAudioSource()
        {
            return audioSource;
        }
    }
}
