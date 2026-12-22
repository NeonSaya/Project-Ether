using System.Collections;
using System.Collections.Generic;
using System.IO;
using OsuVR.Storyboard.Data;
using UnityEngine;
using UnityEngine.Networking;

namespace OsuVR
{
    /// <summary>单张谱面的文件音效。只在加载时查找路径，播放时按时间游标推进。</summary>
    internal sealed class BeatmapSamplePlayer
    {
        private const double LateStartMs = 100;
        private readonly AudioManager owner;
        private readonly Dictionary<string, AudioClip> clips = new(
            System.StringComparer.OrdinalIgnoreCase
        );
        private readonly List<SBSample> events;
        private readonly List<AudioSource> voices = new();
        private int next;

        internal double LastEventMs { get; private set; }
        internal bool IsLoading { get; private set; } = true;

        private readonly HashSet<string> hitFiles = new(System.StringComparer.OrdinalIgnoreCase);

        private BeatmapSamplePlayer(AudioManager owner, List<SBSample> events)
        {
            this.owner = owner;
            this.events = events ?? new List<SBSample>();
            this.events.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        internal static BeatmapSamplePlayer Create(
            AudioManager owner,
            List<SBSample> events,
            IReadOnlyList<HitObject> objects
        )
        {
            BeatmapSamplePlayer player =
                events?.Count > 0 ? new BeatmapSamplePlayer(owner, events) : null;
            if (objects == null)
                return player;

            // 只收集谱面显式引用的文件。普通谱面复用原有音效库，无需额外加载。
            for (int i = 0; i < objects.Count; i++)
            {
                var note = objects[i];
                if (!string.IsNullOrEmpty(note.AudioFilename))
                    (player ??= new BeatmapSamplePlayer(owner, events)).hitFiles.Add(
                        note.AudioFilename
                    );
                if (note is not SliderObject slider || slider.NodeSamples == null)
                    continue;
                foreach (var node in slider.NodeSamples)
                foreach (var sample in node)
                    if (sample is FileHitSampleInfo file && !string.IsNullOrEmpty(file.Filename))
                        (player ??= new BeatmapSamplePlayer(owner, events)).hitFiles.Add(
                            file.Filename
                        );
            }
            return player;
        }

        internal bool TryGetClip(string name, out AudioClip clip) =>
            clips.TryGetValue(name, out clip) && clip != null;

        internal IEnumerator Load(string folder)
        {
            try
            {
                foreach (var entry in events)
                {
                    if (!clips.ContainsKey(entry.Filename))
                        yield return LoadClip(folder, entry.Filename);
                    if (clips[entry.Filename] != null)
                        LastEventMs = entry.Time;
                }

                foreach (string name in hitFiles)
                    if (!clips.ContainsKey(name))
                        yield return LoadClip(folder, name);
                hitFiles.Clear();
            }
            finally
            {
                IsLoading = false;
            }
        }

        // 部分损坏的文件在 Unity 中仍会返回 Loaded 的零长度片段。明显不匹配的文件先跳过，
        // 再核对解码结果，避免错误地延长尾奏或覆盖有效的皮肤音效。
        private static AudioType DetectAudioType(string path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                if (stream.Length < 24)
                    return AudioType.UNKNOWN;
                using var reader = new BinaryReader(stream);
                uint header = reader.ReadUInt32();
                if (header == 0x46464952) // RIFF
                    return AudioType.WAV;
                if (header == 0x5367674F) // OggS
                    return AudioType.OGGVORBIS;
                // MP3 以 ID3 标签或 MPEG 帧同步字开始。
                if ((header & 0xffffff) == 0x334449 || (header & 0xe0ff) == 0xe0ff)
                    return AudioType.MPEG;
            }
            catch (System.Exception e)
                when (e is IOException || e is System.UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Audio] 无法读取谱面音效 {Path.GetFileName(path)}");
            }
            return AudioType.UNKNOWN;
        }

        private IEnumerator LoadClip(string folder, string name)
        {
            // 缺失文件也只检查一次。不能把谱面中的绝对路径或上级目录交给下载器。
            clips[name] = null;
            if (
                name.StartsWith("/")
                || name.Contains(":")
                || System.Array.IndexOf(name.Split('/'), "..") >= 0
            )
                yield break;

            string path = BeatmapAssetPath.ResolveFile(folder, name);
            if (path == null && !Path.HasExtension(name))
            {
                path =
                    BeatmapAssetPath.ResolveFile(folder, name + ".wav")
                    ?? BeatmapAssetPath.ResolveFile(folder, name + ".ogg")
                    ?? BeatmapAssetPath.ResolveFile(folder, name + ".mp3");
            }
            if (path == null)
                yield break;
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension != ".wav" && extension != ".ogg" && extension != ".mp3")
                yield break;
            AudioType type = DetectAudioType(path);
            if (type == AudioType.UNKNOWN)
                yield break;
            using var request = UnityWebRequestMultimedia.GetAudioClip(
                new System.Uri(path).AbsoluteUri,
                type
            );
            request.timeout = 10;
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
                yield break;
            var clip = DownloadHandlerAudioClip.GetContent(request);
            if (clip == null)
                yield break;
            if (
                clip.loadState == AudioDataLoadState.Failed
                || clip.samples <= 0
                || clip.length <= 0f
            )
            {
                Object.Destroy(clip);
                yield break;
            }
            clip.name = Path.GetFileName(path);
            clips[name] = clip;
        }

        internal void Advance(double time, float speed)
        {
            while (next < events.Count && events[next].Time <= time)
            {
                var cue = events[next++];
                // 和 lazer 一样，跳转或卡顿超过 100 毫秒时不堆叠补播。
                if (
                    time - cue.Time >= LateStartMs
                    || !clips.TryGetValue(cue.Filename, out var clip)
                    || clip == null
                )
                    continue;
                var voice = GetVoice();
                voice.clip = clip;
                voice.pitch = speed;
                voice.volume = cue.Volume * owner.masterVolume * owner.sfxVolume;
                voice.Play();
            }
        }

        private AudioSource GetVoice()
        {
            foreach (var voice in voices)
                if (!voice.isPlaying)
                    return voice;

            var go = new GameObject("SFX_Storyboard");
            go.transform.SetParent(owner.transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            voices.Add(source);
            return source;
        }

        internal void SetPaused(bool paused)
        {
            foreach (var voice in voices)
                if (paused)
                    voice.Pause();
                else
                    voice.UnPause();
        }

        internal void Seek(double time)
        {
            foreach (var voice in voices)
                voice.Stop();
            next = 0;
            while (next < events.Count && events[next].Time < time)
                next++;
        }

        internal void Clear()
        {
            IsLoading = false;
            foreach (var voice in voices)
            {
                if (voice == null)
                    continue;
                voice.Stop();
                Object.Destroy(voice.gameObject);
            }
            voices.Clear();
            foreach (var clip in clips.Values)
                if (clip != null)
                    Object.Destroy(clip);
            clips.Clear();
        }
    }
}
