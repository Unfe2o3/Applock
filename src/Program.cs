using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace AppLock
{
    internal static class Program
    {
        private const string MutexName = @"Local\AppLock.SingleInstance.5E9C0F2B7A4D4C51B32A1E8D6F7A9C20";

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool createdNew;
            Mutex mutex = new Mutex(true, MutexName, out createdNew);
            if (!createdNew)
            {
                mutex.Dispose();
                RunSecondInstance();
                return;
            }

            Icon appIcon = LoadAppIcon();
            try
            {
                RunFirstInstance(appIcon);
            }
            catch (Exception ex)
            {
                MessageBox.Show("应用锁启动失败：\n\n" + ex.Message, "应用锁",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                try
                {
                    mutex.ReleaseMutex();
                }
                catch (Exception)
                {
                }
                mutex.Dispose();
                if (appIcon != null)
                {
                    appIcon.Dispose();
                }
            }
        }

        private static void RunFirstInstance(Icon appIcon)
        {
            ConfigManager config = new ConfigManager();
            if (config.RecoveredFromCorruption)
            {
                MessageBox.Show("原来的配置文件无法读取，已将它改名备份，并恢复为初始状态。\n\n当前位置：" + config.DataDirectory,
                    "应用锁", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            AppLockConfig snapshot = config.GetSnapshot();
            AutoStartManager.Reconcile(snapshot.AutoStart);
            AuthGuard guard = new AuthGuard(config);

            using (ProcessWatcher watcher = new ProcessWatcher(config))
            {
                // Protection starts before the startup password prompt so a
                // protected application cannot slip through during login.
                // Instances that were already running before AppLock started
                // are treated like instances that are running when an app is
                // added or enabled: they stay usable until they exit.
                foreach (LockedApp app in snapshot.LockedApps)
                {
                    if (app.Enabled)
                    {
                        watcher.BaselineCurrentProcesses(app.Path);
                    }
                }
                watcher.Start();

                bool authenticated = true;
                if (snapshot.HasPassword)
                {
                    using (PasswordDialog dialog = PasswordDialog.ForStartup(guard, appIcon))
                    {
                        authenticated = dialog.ShowDialog() == DialogResult.OK && dialog.Authenticated;
                    }
                }
                if (!authenticated)
                {
                    return;
                }

                using (MainForm form = new MainForm(config, guard, watcher, appIcon))
                {
                    Application.Run(form);
                }
            }
        }

        private static void RunSecondInstance()
        {
            try
            {
                ConfigManager config = new ConfigManager();
                AppLockConfig snapshot = config.GetSnapshot();
                Icon appIcon = LoadAppIcon();
                try
                {
                    if (snapshot.HasPassword)
                    {
                        AuthGuard guard = new AuthGuard(config);
                        using (PasswordDialog dialog = PasswordDialog.ForStartup(guard, appIcon))
                        {
                            if (dialog.ShowDialog() != DialogResult.OK || !dialog.Authenticated)
                            {
                                return;
                            }
                        }
                    }
                }
                finally
                {
                    if (appIcon != null)
                    {
                        appIcon.Dispose();
                    }
                }

                // The running instance receives this and shows its interface.
                // The second process has already passed the master-password
                // prompt above when a password is configured.
                NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST,
                    (uint)NativeMethods.ShowWindowMessage, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception)
            {
                // A second instance must never disturb the running one.
            }
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null)
                {
                    return icon;
                }
            }
            catch (Exception)
            {
            }
            return (Icon)SystemIcons.Shield.Clone();
        }
    }
}
