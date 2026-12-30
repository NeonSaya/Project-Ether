using System;
using System.IO;
using UnityEngine;

namespace OsuVR
{
    /// <summary>只有还原操作未完成时才同步恢复。先恢复再读偏好和存档，防止跨场景写入半份数据。</summary>
    internal static class PlayerDataRecovery
    {
        internal static bool Required { get; private set; }
        internal static bool OtherPlayer { get; private set; }
        internal static bool StorageUnavailable { get; private set; }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        private static PlayerSaveSession session;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void CloseSession()
        {
            Application.quitting -= CloseSession;
            session?.Dispose();
            session = null;
        }

        private static void Register()
        {
#if UNITY_EDITOR
            if (TestRoot != null)
                return;
#endif
            if (session != null)
                return;
            Directory.CreateDirectory(Root);
            session = new PlayerSaveSession(Root);
            Application.quitting += CloseSession;
        }
#endif

#if UNITY_EDITOR
        internal static string TestRoot = null;
        internal static string Root => TestRoot ?? Application.persistentDataPath;
#else
        internal static string Root => Application.persistentDataPath;
#endif

        internal static void Require() => Required = true;

        internal static IDisposable Reserve()
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            try
            {
#if UNITY_EDITOR
                if (TestRoot != null)
                    return null;
#endif
                Register();
                return session.Reserve();
            }
            catch (IOException ex) when (PlayerSaveSession.IsConflict(ex))
            {
                throw new PlayerArchive.ArchiveException(
                    PlayerArchive.Error.OtherInstance,
                    "有其他实例正在使用存档",
                    ex,
                    null
                );
            }
#else
            return null;
#endif
        }

        internal static bool TryRecover()
        {
            OtherPlayer = false;
            StorageUnavailable = false;
            try
            {
                // 用打开的会话保护正常写入。若其他实例持有独占锁，等它还原完再读取偏好。
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                Register();
#endif
                var archive = new PlayerArchive(Root, LocalScoreStore.Current);
                if (archive.HasPendingRecovery)
                {
                    using var reservation = Reserve();
                    archive.Recover(PlayerArchiveSettings.Apply);
                }
                Required = false;
                return true;
            }
            catch (Exception ex)
            {
                Required = true;
                OtherPlayer =
                    ex
                        is PlayerArchive.ArchiveException
                        {
                            Kind: PlayerArchive.Error.OtherInstance
                        };
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                OtherPlayer |= PlayerSaveSession.IsConflict(ex);
#endif
                StorageUnavailable = !OtherPlayer && ex is not PlayerArchive.ArchiveException;
                Debug.LogWarning($"[PlayerArchive] 暂停存档写入，等待恢复。{ex.GetType().Name}");
                return false;
            }
        }
    }
}
