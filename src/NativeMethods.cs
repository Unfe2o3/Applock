using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AppLock
{
    internal static class NativeMethods
    {
        public const int SW_RESTORE = 9;
        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);
        public static readonly uint ShowWindowMessage = RegisterWindowMessage("AppLock.ShowWindow.5E9C0F2B7A4D4C51B32A1E8D6F7A9C20");

        private const uint THREAD_SUSPEND_RESUME = 0x0002;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenThread(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint threadId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SuspendThread(IntPtr hThread);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint ResumeThread(IntPtr hThread);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        /// <summary>
        /// Suspends every thread of the process. Returns the number of threads
        /// for which the suspend request succeeded.
        /// </summary>
        public static int SuspendProcess(Process process)
        {
            int suspended = 0;
            try
            {
                foreach (ProcessThread thread in process.Threads)
                {
                    IntPtr handle = IntPtr.Zero;
                    try
                    {
                        handle = OpenThread(THREAD_SUSPEND_RESUME, false, (uint)thread.Id);
                        if (handle != IntPtr.Zero)
                        {
                            uint previous = SuspendThread(handle);
                            if (previous != 0xFFFFFFFF)
                            {
                                suspended++;
                            }
                        }
                    }
                    catch (Exception)
                    {
                        // A thread may exit while it is being enumerated.
                    }
                    finally
                    {
                        if (handle != IntPtr.Zero)
                        {
                            CloseHandle(handle);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // The process may have exited or access may be denied.
            }
            return suspended;
        }

        /// <summary>
        /// Resumes every thread once. Returns true if at least one resume was issued.
        /// </summary>
        public static bool ResumeProcess(Process process)
        {
            bool resumed = false;
            try
            {
                foreach (ProcessThread thread in process.Threads)
                {
                    IntPtr handle = IntPtr.Zero;
                    try
                    {
                        handle = OpenThread(THREAD_SUSPEND_RESUME, false, (uint)thread.Id);
                        if (handle != IntPtr.Zero)
                        {
                            uint previous = ResumeThread(handle);
                            if (previous != 0xFFFFFFFF)
                            {
                                resumed = true;
                            }
                        }
                    }
                    catch (Exception)
                    {
                        // Ignore threads that disappeared.
                    }
                    finally
                    {
                        if (handle != IntPtr.Zero)
                        {
                            CloseHandle(handle);
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return resumed;
        }
    }
}
