using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace OsuVR
{
    /// <summary>共用的本地音频请求。先用原路径，仅对解码成功但零采样的 MP3 尝试一次可撤销的修复。</summary>
    internal sealed class BeatmapAudioRequest : IDisposable
    {
        private readonly string path;
        private readonly double deadline;
        private readonly bool typeIsWav;
        private CancellationTokenSource cancellation;
        private UnityWebRequest request;
        private Task<XingFrameCount> preparing;
        private XingFrameCount copy;
        internal string Error { get; private set; }
        internal bool DecodedEmpty { get; private set; }

        internal BeatmapAudioRequest(string path, AudioType type, int timeout = 0)
        {
            this.path = path;
            typeIsWav = type == AudioType.WAV;
            deadline =
                timeout > 0 ? Time.realtimeSinceStartupAsDouble + timeout : double.PositiveInfinity;
            Begin(path, type);
        }

        private void Begin(string file, AudioType type)
        {
            try
            {
                request = UnityWebRequestMultimedia.GetAudioClip(
                    BeatmapAssetPath.AudioUri(file),
                    type
                );
                ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = false;
                if (!double.IsInfinity(deadline))
                    request.timeout = Mathf.Max(
                        1,
                        Mathf.CeilToInt((float)(deadline - Time.realtimeSinceStartupAsDouble))
                    );
                request.SendWebRequest();
            }
            catch (Exception e)
            {
                Error = e.Message;
                request?.Dispose();
                request = null;
            }
        }

        // 返回 true 时请求已经结束。只有非空音源才会移交给调用方。
        internal bool TryFinish(out AudioClip clip)
        {
            clip = null;
            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                Error = "音频加载超时";
                Dispose();
                return true;
            }
            if (preparing != null)
            {
                if (!preparing.IsCompleted)
                    return false;
                try
                {
                    copy = preparing.GetAwaiter().GetResult();
                }
                catch (Exception e)
                {
                    Error = e.Message;
                }
                preparing = null;
                cancellation.Dispose();
                cancellation = null;
                if (copy == null)
                    return true;
                Begin(copy.FilePath, AudioType.MPEG);
            }
            if (request == null)
                return true;
            if (!request.isDone || request.result == UnityWebRequest.Result.InProgress)
                return false;
            try
            {
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Error = request.error ?? request.result.ToString();
                    return true;
                }
                clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip != null && clip.samples > 0)
                {
                    Error = null;
                    return true;
                }
                Error = "解码后没有可用的音频数据";
                if (clip == null)
                    return true;
                DecodedEmpty = typeIsWav;
                UnityEngine.Object.Destroy(clip);
                clip = null;
                if (
                    copy != null
                    || !string.Equals(
                        Path.GetExtension(path),
                        ".mp3",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    return true;
                string cache = Application.temporaryCachePath;
                cancellation = new CancellationTokenSource();
                var token = cancellation.Token;
                preparing = Task.Run(() => XingFrameCount.CreateCopy(path, cache, token), token);
                return false;
            }
            catch (Exception e)
            {
                Error = e.Message;
                return true;
            }
            finally
            {
                request.Dispose();
                request = null;
            }
        }

        public void Dispose()
        {
            if (request != null)
            {
                if (!request.isDone)
                    request.Abort();
                else if (request.result == UnityWebRequest.Result.Success)
                {
                    var orphan = ((DownloadHandlerAudioClip)request.downloadHandler).audioClip;
                    if (orphan != null)
                        UnityEngine.Object.Destroy(orphan);
                }
                request.Dispose();
                request = null;
            }
            copy?.Dispose();
            copy = null;
            cancellation?.Cancel();
            cancellation?.Dispose();
            cancellation = null;
            if (preparing == null)
                return;
            // 取消选曲或离开场景时，尚在写入的副本也只归创建它的任务负责。
            preparing.ContinueWith(
                job =>
                {
                    if (job.Status == TaskStatus.RanToCompletion)
                        job.Result?.Dispose();
                    else if (job.IsFaulted)
                        _ = job.Exception;
                },
                TaskScheduler.Default
            );
            preparing = null;
        }
    }
}
