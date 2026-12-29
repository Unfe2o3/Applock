using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AppLock
{
    internal static class AutoStartManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "AppLock";

        public static void Apply(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null)
                {
                    throw new InvalidOperationException("无法打开当前用户的启动项注册表。");
                }
                if (enabled)
                {
                    string command = "\"" + Application.ExecutablePath + "\" --autostart";
                    key.SetValue(ValueName, command, RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }

        public static void Reconcile(bool enabled)
        {
            try
            {
                Apply(enabled);
            }
            catch (Exception)
            {
                // Startup reconciliation is best-effort; the UI reports failures
                // when the user explicitly changes the setting.
            }
        }
    }
}
