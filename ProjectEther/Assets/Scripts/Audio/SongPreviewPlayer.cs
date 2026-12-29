using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OsuVR
{
    /// <summary>
    /// 选歌场景独立的短试听播放器，不接管游戏音乐或选曲音效。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SongPreviewPlayer : MonoBehaviour
    {
        private const float PreviewDuration = 15f;
        private const float SelectionDelay = 0.12f;
        private const float FadeOutDuration = 0.18f;
        private const float FadeInDuration = 0.25f;
        private const float LoadTimeout = 15f;

        private AudioSource previewSource;
        private AudioClip previewClip;
        private string loadedAudioPath;
        private string requestedAudioPath;
        private float requestedPreviewTimeMs;
        private Coroutine selectionRoutine;
        private BeatmapAudioRequest pendingRequest;
        private uint requestVersion;
        private float loadDeadline;
        private float fadeGain;
        private bool previewPlaying;
        private double previewEndDspTime;
        private float exitFadeDuration;
        private float exitFadeElapsed;
        private float exitFadeFrom;
        private bool exitingScene;

        internal bool IsExiting
        {
            get
            {
                if (exitFadeDuration > 0f)
                    return true;
                if (!exitingScene)
                    return false;
                if (IsTransitionActive(VRSceneTransitionManager.Instance) && !AudioListener.pause)
                    return true;
                exitingScene = false;
                return false;
            }
        }

        private void Awake()
        {
            // 专用子物体避免复用同对象上已有的选曲音效 AudioSource。
            var sourceObject = new GameObject("SongPreviewAudio");
            sourceObject.transform.SetParent(transform, false);
            previewSource = sourceObject.AddComponent<AudioSource>();
            previewSource.playOnAwake = false;
            previewSource.loop = false;
            previewSource.spatialBlend = 0f;
            previewSource.volume = 0f;
        }

        private void OnEnable()
        {
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            StopPreview();
        }

        private void OnDestroy()
        {
            StopPreview();
            if (previewSource != null)
                Destroy(previewSource.gameObject);
        }

        /// <summary>
        /// 按最终选择加载试听；同一音频与预览点的难度切换保留当前进度。
        /// </summary>
        public void RequestPreview(BeatmapMetadata metadata)
        {
            if (!isActiveAndEnabled || IsExiting)
                return;

            string audioPath = ResolveAudioPath(metadata);
            if (audioPath == null)
            {
                StopPreview();
                return;
            }

            if (
                SameAudioPath(audioPath, requestedAudioPath)
                && metadata.PreviewTime == requestedPreviewTimeMs
                && (selectionRoutine != null || previewPlaying)
            )
                return;

            CancelSelection();
            requestedAudioPath = audioPath;
            requestedPreviewTimeMs = metadata.PreviewTime;
            selectionRoutine = StartCoroutine(
                PlaySelection(audioPath, metadata.PreviewTime, requestVersion)
            );
        }

        /// <summary>
        /// 退出选歌时立即停止，并取消加载与释放此播放器持有的音频。
        /// </summary>
        public void StopPreview()
        {
            exitingScene = false;
            CancelSelection();
            ReleaseClip();
            requestedAudioPath = null;
            fadeGain = 0f;
            if (previewSource != null)
                previewSource.volume = 0f;
        }

        /// <summary>
        /// 确认开演后取消未完成的试听请求，并在黑幕转暗期间短淡出后释放。
        /// 没有可淡出的试听或转场不可用时立即停止。
        /// </summary>
        internal void FadeOutPreview()
        {
            if (IsExiting)
                return;

            var transition = VRSceneTransitionManager.Instance;
            float duration =
                transition != null && transition.isActiveAndEnabled
                    ? Mathf.Min(FadeOutDuration, transition.fadeDuration)
                    : 0f;
            if (
                !isActiveAndEnabled
                || !(duration > 0f)
                || !previewPlaying
                || previewClip == null
                || previewSource == null
                || !previewSource.isActiveAndEnabled
                || fadeGain <= 0f
                || AudioListener.pause
            )
            {
                StopPreview();
                // 确认开演时即使正在去抖或加载，也要在离场转场期间阻止再次起音。
                if (isActiveAndEnabled && duration > 0f && !AudioListener.pause)
                    exitingScene = true;
                return;
            }

            CancelSelection();
            requestedAudioPath = null;
            exitFadeFrom = fadeGain;
            exitFadeElapsed = 0f;
            exitFadeDuration = duration;
            exitingScene = true;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && (exitFadeDuration > 0f || exitingScene))
                StopPreview();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && (exitFadeDuration > 0f || exitingScene))
                StopPreview();
        }

        private void UpdateExitFade()
        {
            var transition = VRSceneTransitionManager.Instance;
            bool transitionActive = IsTransitionActive(transition);
            float remaining = (float)(previewEndDspTime - AudioSettings.dspTime);
            exitFadeElapsed += Time.unscaledDeltaTime;
            if (
                !previewPlaying
                || previewSource == null
                || !previewSource.isActiveAndEnabled
                || remaining <= 0f
                || exitFadeElapsed >= exitFadeDuration
                || !transitionActive
                || AudioListener.pause
            )
            {
                // 淡出完成后释放音频，但保留离场保护直到转场结束。
                bool keepGuard = transitionActive && !AudioListener.pause;
                StopPreview();
                exitingScene = keepGuard;
                return;
            }

            float progress = Mathf.SmoothStep(0f, 1f, exitFadeElapsed / exitFadeDuration);
            // 片段临近自然结束时沿用更低的收尾音量，避免回弹。
            fadeGain = Mathf.Min(exitFadeFrom * (1f - progress), remaining / FadeOutDuration);
            ApplyVolume();
        }

        private static bool IsTransitionActive(VRSceneTransitionManager transition) =>
            transition != null && transition.isActiveAndEnabled && transition.IsTransitioning;

        private IEnumerator PlaySelection(string audioPath, float previewTimeMs, uint version)
        {
            // 等待短暂稳定选择，滚动或连续点选不会解码每一首经过的歌曲。
            yield return new WaitForSecondsRealtime(SelectionDelay);
            yield return FadeTo(0f, FadeOutDuration);
            previewPlaying = false;
            previewSource.Stop();

            if (previewClip == null || !SameAudioPath(audioPath, loadedAudioPath))
            {
                ReleaseClip();
                loadDeadline = Time.realtimeSinceStartup + LoadTimeout;
                pendingRequest = new BeatmapAudioRequest(audioPath, GetAudioType(audioPath));
                // 取消和超时覆盖原音源与一次零帧回退，切歌时不能移交旧音源。
                while (
                    Time.realtimeSinceStartup < loadDeadline
                    && !pendingRequest.TryFinish(out previewClip)
                )
                    yield return null;
                if (version != requestVersion)
                    yield break;
                if (Time.realtimeSinceStartup >= loadDeadline)
                {
                    Debug.LogWarning("[SongPreview] 试听音频加载超时，请重新选择重试");
                    ReleaseRequest();
                    ReleaseClip();
                    selectionRoutine = null;
                    requestedAudioPath = null;
                    yield break;
                }
                string error = pendingRequest.Error;
                ReleaseRequest();
                if (previewClip == null)
                {
                    Debug.LogWarning($"[SongPreview] 试听音频加载失败: {error}");
                    selectionRoutine = null;
                    yield break;
                }
                previewClip.name = Path.GetFileName(audioPath);
                loadedAudioPath = audioPath;
            }

            float startSeconds = GetPreviewStart(previewTimeMs, previewClip.length);
            float duration = Mathf.Min(PreviewDuration, previewClip.length - startSeconds);
            previewSource.clip = previewClip;
            previewSource.time = startSeconds;
            previewSource.volume = 0f;
            // 正常结算返回已停旧曲；直接进入选歌的路径在新试听准备成功后再兜底。
            if (
                MusicManager.Instance != null
                && MusicManager.Instance.GetAudioSource() != null
                && MusicManager.Instance.GetAudioSource() != previewSource
            )
                MusicManager.Instance.StopAndDestroy();
            previewSource.Play();
            previewPlaying = true;
            if (StageLightingSystem.Instance != null)
                StageLightingSystem.Instance.Atrium.Preview = previewSource;
            previewEndDspTime = AudioSettings.dspTime + duration;
            yield return FadeTo(1f, Mathf.Min(FadeInDuration, duration * 0.5f));
            selectionRoutine = null;
        }

        private IEnumerator FadeTo(float target, float duration)
        {
            float from = fadeGain;
            if (from == target)
                yield break;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                fadeGain = Mathf.Lerp(from, target, Mathf.Clamp01(elapsed / duration));
                ApplyVolume();
                yield return null;
            }
            fadeGain = target;
            ApplyVolume();
        }

        private void Update()
        {
            if (exitFadeDuration > 0f)
            {
                UpdateExitFade();
                return;
            }
            if (exitingScene && !IsExiting)
                exitingScene = false;
            if (previewPlaying)
            {
                float remaining = (float)(previewEndDspTime - AudioSettings.dspTime);
                if (remaining <= 0f)
                {
                    // 当前片段到期与最终选择分开处理，不能取消仍在去抖或加载的新曲。
                    ReleaseClip();
                    fadeGain = 0f;
                    if (selectionRoutine == null)
                        requestedAudioPath = null;
                }
                else if (selectionRoutine == null)
                    fadeGain = Mathf.Min(1f, remaining / FadeOutDuration);
            }
            ApplyVolume();
        }

        private void ApplyVolume()
        {
            if (previewSource == null)
                return;
            GameSettings settings =
                SettingsManager.Instance != null ? SettingsManager.Instance.Settings : null;
            // 专用音源不路由 Mixer，主音量与音乐音量在这里各应用一次。
            previewSource.volume =
                (previewPlaying ? fadeGain : 0f)
                * (
                    settings != null
                        ? Mathf.Clamp01(settings.masterVolume) * Mathf.Clamp01(settings.musicVolume)
                        : 0.8f
                );
        }

        private void CancelSelection()
        {
            requestVersion++;
            exitFadeDuration = 0f;
            if (selectionRoutine != null)
            {
                StopCoroutine(selectionRoutine);
                selectionRoutine = null;
            }
            ReleaseRequest();
        }

        private void ReleaseRequest()
        {
            pendingRequest?.Dispose();
            pendingRequest = null;
        }

        private void ReleaseClip()
        {
            previewPlaying = false;
            if (previewSource != null)
            {
                previewSource.Stop();
                previewSource.clip = null;
            }
            if (previewClip != null)
                Destroy(previewClip);
            previewClip = null;
            loadedAudioPath = null;
        }

        private void OnActiveSceneChanged(Scene previous, Scene next) => StopPreview();

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene != gameObject.scene)
                StopPreview();
        }

        private void OnSceneUnloaded(Scene scene)
        {
            if (scene == gameObject.scene)
                StopPreview();
        }

        private static float GetPreviewStart(float previewTimeMs, float clipLength)
        {
            float desired =
                float.IsNaN(previewTimeMs) || float.IsInfinity(previewTimeMs) || previewTimeMs < 0f
                    ? clipLength * 0.5f
                    : previewTimeMs / 1000f;
            // 留下至少一个短片段；短于试听时长的音频自然播放到末尾。
            return Mathf.Clamp(desired, 0f, Mathf.Max(0f, clipLength - 0.25f));
        }

        private static bool SameAudioPath(string left, string right) =>
            string.Equals(
                left,
                right,
                Application.platform == RuntimePlatform.Android
                    ? StringComparison.Ordinal
                    : StringComparison.OrdinalIgnoreCase
            );

        private static AudioType GetAudioType(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".mp3":
                    return AudioType.MPEG;
                case ".ogg":
                    return AudioType.OGGVORBIS;
                case ".wav":
                    return AudioType.WAV;
                case ".aiff":
                case ".aif":
                    return AudioType.AIFF;
                default:
                    return AudioType.UNKNOWN;
            }
        }

        private static string ResolveAudioPath(BeatmapMetadata metadata)
        {
            if (metadata == null || string.IsNullOrWhiteSpace(metadata.AudioFilename))
                return null;
            string folder = metadata.FolderPath;
            if (string.IsNullOrEmpty(folder) && !string.IsNullOrEmpty(metadata.OsuFilePath))
            {
                try
                {
                    folder = Path.GetDirectoryName(metadata.OsuFilePath);
                }
                catch (ArgumentException)
                {
                    return null;
                }
            }
            return BeatmapAssetPath.ResolveFile(folder, metadata.AudioFilename);
        }
    }
}
