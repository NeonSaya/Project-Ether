#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace OsuVR
{
    /// <summary>每个 Windows 实例占用一个字节。只有还原时才锁住其余位置，不中断其他实例的正常存档。</summary>
    internal sealed class PlayerSaveSession : IDisposable
    {
        private const int Slots = 32;
        private const int ErrorLockViolation = 33;
        private readonly FileStream stream;
        private readonly SafeFileHandle handle;
        private readonly int slot;
        private bool reserved;
        private bool closing;

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool LockFile(
            IntPtr file,
            uint offset,
            uint offsetHigh,
            uint length,
            uint lengthHigh
        );

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnlockFile(
            IntPtr file,
            uint offset,
            uint offsetHigh,
            uint length,
            uint lengthHigh
        );

        internal PlayerSaveSession(string directory)
        {
            string file = Path.Combine(directory, ".ether-session");
            // 锁定不写标记内容。存在的只读标记也可由持有读取权的句柄协调。
            stream = File.Exists(file)
                ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                : new FileStream(
                    file,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.ReadWrite
                );
            try
            {
                handle = stream.SafeFileHandle;
                for (slot = 0; slot < Slots; slot++)
                    if (ChangeLock(slot, 1, acquire: true))
                        return;
                throw LockConflict();
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        // Windows IL2CPP 的 FileStream.Lock 使用共享锁。LockFile 在两种运行时都立即尝试独占。
        private bool ChangeLock(int offset, int length, bool acquire)
        {
            bool retained = false;
            try
            {
                handle.DangerousAddRef(ref retained);
                IntPtr file = handle.DangerousGetHandle();
                bool changed = acquire
                    ? LockFile(file, (uint)offset, 0, (uint)length, 0)
                    : UnlockFile(file, (uint)offset, 0, (uint)length, 0);
                if (changed)
                    return true;

                int error = Marshal.GetLastWin32Error();
                if (acquire && error == ErrorLockViolation)
                    return false;
                throw new Win32Exception(error);
            }
            finally
            {
                if (retained)
                    handle.DangerousRelease();
            }
        }

        private static IOException LockConflict() =>
            new IOException("有其他实例正在使用存档", new Win32Exception(ErrorLockViolation));

        internal static bool IsConflict(Exception error) =>
            error
                is IOException
                {
                    InnerException: Win32Exception { NativeErrorCode: ErrorLockViolation }
                };

        internal IDisposable Reserve()
        {
            if (closing || handle.IsClosed)
                throw new ObjectDisposedException(nameof(PlayerSaveSession));
            if (reserved)
                throw LockConflict();
            var reservation = new Reservation(this);
            if (slot != 0 && !ChangeLock(0, slot, acquire: true))
                throw LockConflict();
            try
            {
                if (slot < Slots - 1 && !ChangeLock(slot + 1, Slots - slot - 1, acquire: true))
                    throw LockConflict();
                reserved = true;
                return reservation;
            }
            catch
            {
                ReleaseReservation(includeUpperRange: false);
                throw;
            }
        }

        private void ReleaseReservation(bool includeUpperRange)
        {
            reserved = false;
            if (closing)
            {
                stream.Dispose();
                return;
            }
            if (handle.IsClosed)
                return;
            try
            {
                if (slot != 0)
                    ChangeLock(0, slot, acquire: false);
                if (includeUpperRange && slot < Slots - 1)
                    ChangeLock(slot + 1, Slots - slot - 1, acquire: false);
            }
            catch
            {
                // 任一区间无法显式解锁时关闭原句柄，由系统回收该句柄持有的锁。
                Dispose();
                throw;
            }
        }

        private sealed class Reservation : IDisposable
        {
            private PlayerSaveSession owner;

            internal Reservation(PlayerSaveSession owner) => this.owner = owner;

            public void Dispose()
            {
                var session = owner;
                owner = null;
                session?.ReleaseReservation(includeUpperRange: true);
            }
        }

        // 退出通知可能早于还原任务的收尾。保留独占直到主线程归还预约，或由系统随进程回收。
        public void Dispose()
        {
            closing = true;
            if (!reserved)
                stream.Dispose();
        }
    }
}
#endif
