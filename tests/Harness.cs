using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using AppLock;

namespace AppLockTests
{
    internal static class Harness
    {
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        private static int _checks;
        private static int _failures;

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                return MainInner(args);
            }
            catch (Exception ex)
            {
                try
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "harness-crash.txt"), ex.ToString());
                }
                catch (Exception)
                {
                }
                return 99;
            }
        }

        private static int MainInner(string[] args)
        {
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
            }
            catch (Exception)
            {
            }
            if (args.Length > 0 && string.Equals(args[0], "setpw", StringComparison.OrdinalIgnoreCase))
            {
                ConfigManager cliConfig = new ConfigManager();
                cliConfig.SetPassword(args.Length > 1 ? args[1] : "Test#1234");
                Console.WriteLine("Password written to " + cliConfig.ConfigPath);
                return 0;
            }
            if (args.Length > 2 && string.Equals(args[0], "setpwdir", StringComparison.OrdinalIgnoreCase))
            {
                ConfigManager dirConfig = new ConfigManager(args[1]);
                dirConfig.SetPassword(args[2]);
                Console.WriteLine("Password written to " + dirConfig.ConfigPath);
                return 0;
            }
            if (args.Length > 0 && string.Equals(args[0], "ui", StringComparison.OrdinalIgnoreCase))
            {
                return RunUiCapture(args);
            }
            return RunCoreTests();
        }

        // ------------------------------------------------------------------
        // Core integration tests
        // ------------------------------------------------------------------

        private static int RunCoreTests()
        {
            string target = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestTarget.exe");
            string tempBase = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tmp");
            Directory.CreateDirectory(tempBase);
            string log = Path.Combine(tempBase, "AppLockTestTarget.log");
            string root = Path.Combine(tempBase, "AppLockHarness-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Console.WriteLine("AppLock core integration tests");
            Console.WriteLine("Target: " + target);
            Console.WriteLine("Sandbox: " + root);

            try
            {
                KillTestTargets();
                TryDelete(log);

                ConfigManager cfg = new ConfigManager(root);
                Check(!cfg.HasPassword, "new config has no password");
                cfg.SetPassword("Test#1234");
                Check(cfg.HasPassword, "password can be set");
                string xml = File.ReadAllText(cfg.ConfigPath);
                Check(xml.IndexOf("Test#1234", StringComparison.Ordinal) < 0, "plaintext password is not stored in config");

                AuthGuard guard = new AuthGuard(cfg);
                Check(guard.Verify("wrong") == AuthOutcome.WrongPassword, "wrong password is rejected");
                Check(guard.AttemptsRemaining == 4, "failed attempt is counted");
                Check(guard.Verify("Test#1234") == AuthOutcome.Success, "correct password is accepted");
                Check(guard.AttemptsRemaining == 5, "success resets failed attempts");

                AuthGuard lockGuard = new AuthGuard(cfg);
                AuthOutcome last = AuthOutcome.Success;
                for (int i = 0; i < 5; i++)
                {
                    last = lockGuard.Verify("wrong-" + i);
                }
                Check(last == AuthOutcome.LockedOut && lockGuard.IsLockedOut, "five wrong attempts trigger lockout");
                Check(lockGuard.Verify("Test#1234") == AuthOutcome.LockedOut, "correct password is blocked during lockout");
                FieldInfo lockField = typeof(AuthGuard).GetField("_lockoutUntilUtc", BindingFlags.NonPublic | BindingFlags.Instance);
                lockField.SetValue(lockGuard, DateTime.UtcNow.AddSeconds(-1));
                Check(lockGuard.Verify("Test#1234") == AuthOutcome.Success, "password works again after lockout expires");

                ConfigManager reloadCheck = new ConfigManager(root);
                Check(reloadCheck.VerifyPassword("Test#1234") && !reloadCheck.VerifyPassword("test#1234"), "password hash persists case-sensitively");

                LockedApp app = new LockedApp();
                app.Id = Guid.NewGuid().ToString("N");
                app.Name = "Test Target";
                app.Path = target;
                app.Enabled = true;
                app.AddedAtUtc = DateTime.UtcNow;
                cfg.AddApps(new List<LockedApp>(new LockedApp[] { app }));
                Check(cfg.GetSnapshot().LockedApps.Count == 1 && cfg.GetSnapshot().LockedApps[0].Enabled, "application can be added");
                cfg.AddApps(new List<LockedApp>(new LockedApp[] { app }));
                Check(cfg.GetSnapshot().LockedApps.Count == 1, "duplicate application is ignored");

                using (ProcessWatcher watcher = new ProcessWatcher(cfg))
                {
                    watcher.Start();

                    Process p1 = StartTarget(target, log);
                    bool held1 = WaitForPending(watcher, target, 5000);
                    Check(held1, "new launch is detected and held for a password");
                    Thread.Sleep(250);
                    long logA = FileLength(log);
                    Thread.Sleep(700);
                    long logB = FileLength(log);
                    Check(logA == logB, "held target is suspended and executes no ticks before a decision");
                    watcher.DenyPath(target);
                    Check(p1.WaitForExit(3000), "cancelled launch is terminated");
                    CleanupProcess(p1);
                    Thread.Sleep(300);

                    Process p2 = StartTarget(target, log);
                    Check(WaitForPending(watcher, target, 5000), "second launch is held again");
                    watcher.ApprovePath(target);
                    Thread.Sleep(450);
                    Check(!p2.HasExited, "approved launch is running");
                    Check(watcher.PendingCount == 0, "pending queue is cleared after approval");
                    long ticksA = FileLength(log);
                    Thread.Sleep(750);
                    long ticksB = FileLength(log);
                    Check(ticksB > ticksA, "approved target resumes and writes activity ticks");
                    CloseTarget(p2);
                    Thread.Sleep(350);

                    Process p3 = StartTarget(target, log);
                    Check(WaitForPending(watcher, target, 5000), "target is locked again after all approved instances exit");
                    watcher.DenyPath(target);
                    Check(p3.WaitForExit(3000), "relocked launch is terminated on denial");
                    CleanupProcess(p3);
                    Thread.Sleep(350);

                    LockedApp current = cfg.GetSnapshot().LockedApps[0];
                    watcher.RunWithScanPaused(delegate
                    {
                        cfg.SetAppEnabled(current.Id, false);
                        watcher.ReleaseForEntry(current);
                    });
                    Thread.Sleep(300);
                    Process p4 = StartTarget(target, log);
                    Thread.Sleep(700);
                    Check(!WaitForPending(watcher, target, 120), "disabled entry imposes no password prompt");
                    Check(!p4.HasExited && FileLength(log) > 0, "target runs freely while its entry is disabled");

                    watcher.RunWithScanPaused(delegate
                    {
                        watcher.BaselineCurrentProcesses(target);
                        cfg.SetAppEnabled(current.Id, true);
                    });
                    Thread.Sleep(550);
                    Check(!WaitForPending(watcher, target, 150), "already-running instance is baselined when enabled");
                    CloseTarget(p4);
                    Thread.Sleep(350);

                    Process p5 = StartTarget(target, log);
                    Check(WaitForPending(watcher, target, 5000), "a new launch after the baselined instance exits is held");
                    watcher.DenyPath(target);
                    Check(p5.WaitForExit(3000), "new launch is terminated on denial");
                    CleanupProcess(p5);
                    Thread.Sleep(350);

                    Process p6 = StartTarget(target, log);
                    Process p7 = StartTarget(target, log);
                    bool twoQueued = WaitUntil(delegate { return watcher.PendingCount >= 2; }, 5000);
                    Check(twoQueued, "multiple simultaneous instances are queued together");
                    watcher.ApprovePath(target);
                    Thread.Sleep(500);
                    Check(watcher.PendingCount == 0 && !p6.HasExited && !p7.HasExited, "one approval releases all waiting instances of the application");
                    CloseTarget(p6);
                    CloseTarget(p7);
                    Thread.Sleep(400);

                    Process p8 = StartTarget(target, log);
                    Check(WaitForPending(watcher, target, 5000), "launch is held before shutdown test");
                    watcher.Shutdown();
                    Thread.Sleep(700);
                    Check(!p8.HasExited, "shutdown resumes a process still waiting for a password");
                    long resumedA = FileLength(log);
                    Thread.Sleep(700);
                    long resumedB = FileLength(log);
                    Check(resumedB > resumedA, "resumed process keeps running after watcher shutdown");
                    CloseTarget(p8);
                }

                ConfigManager startupConfig = new ConfigManager(Path.Combine(root, "startup-baseline"));
                startupConfig.SetPassword("Test#1234");
                LockedApp startupApp = new LockedApp();
                startupApp.Id = Guid.NewGuid().ToString("N");
                startupApp.Name = "Test Target";
                startupApp.Path = target;
                startupApp.Enabled = true;
                startupApp.AddedAtUtc = DateTime.UtcNow;
                startupConfig.AddApps(new List<LockedApp>(new LockedApp[] { startupApp }));
                Process alreadyRunning = StartTarget(target, log);
                Thread.Sleep(650);
                using (ProcessWatcher startupWatcher = new ProcessWatcher(startupConfig))
                {
                    startupWatcher.BaselineCurrentProcesses(target);
                    startupWatcher.Start();
                    Thread.Sleep(500);
                    Check(!alreadyRunning.HasExited && startupWatcher.PendingCount == 0, "instances already running when AppLock starts are not frozen");
                    CloseTarget(alreadyRunning);
                    Thread.Sleep(350);
                    Process later = StartTarget(target, log);
                    Check(WaitForPending(startupWatcher, target, 5000), "new launch after a startup-baselined instance exits is held");
                    startupWatcher.DenyPath(target);
                    Check(later.WaitForExit(3000), "new launch after startup baseline is terminated on denial");
                    CleanupProcess(later);
                }

                ConfigManager persisted = new ConfigManager(root);
                AppLockConfig finalConfig = persisted.GetSnapshot();
                Check(persisted.VerifyPassword("Test#1234"), "password hash persists after watcher tests");
                Check(finalConfig.LockedApps.Count == 1 && finalConfig.LockedApps[0].Path == target, "locked list persists after watcher tests");

                RunDialogLogicTests(root);
            }
            catch (Exception ex)
            {
                _failures++;
                Console.WriteLine("EXCEPTION: " + ex);
            }
            finally
            {
                KillTestTargets();
                TryDelete(log);
                try
                {
                    Directory.Delete(root, true);
                }
                catch (Exception)
                {
                }
            }

            Console.WriteLine();
            Console.WriteLine(_failures == 0
                ? "PASS - " + _checks + " checks passed"
                : "FAIL - " + _failures + " failed / " + _checks + " checks");
            return _failures == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------
        // Password-dialog logic tests
        // ------------------------------------------------------------------

        private static void RunDialogLogicTests(string root)
        {
            ConfigManager dialogConfig = new ConfigManager(Path.Combine(root, "dialog-password"));
            dialogConfig.SetPassword("Test#1234");
            AuthGuard dialogGuard = new AuthGuard(dialogConfig);
            using (PasswordDialog prompt = PasswordDialog.ForStartup(dialogGuard, null))
            {
                InputBox input = (InputBox)GetPrivateField(prompt, "_input");
                Label message = (Label)GetPrivateField(prompt, "_message");
                input.Value = "wrong";
                InvokePrivate(prompt, "Submit");
                Check(!prompt.Authenticated, "password prompt rejects a wrong password");
                Check(message.Text.IndexOf("密码错误", StringComparison.Ordinal) >= 0, "wrong-password prompt shows remaining attempts");
                input.Value = "Test#1234";
                InvokePrivate(prompt, "Submit");
                Check(prompt.Authenticated, "password prompt accepts the correct password");
            }

            ConfigManager setConfig = new ConfigManager(Path.Combine(root, "dialog-set-password"));
            using (SetPasswordDialog setDialog = new SetPasswordDialog(setConfig, false, null))
            {
                InputBox first = (InputBox)GetPrivateField(setDialog, "_newInput");
                InputBox second = (InputBox)GetPrivateField(setDialog, "_confirmInput");
                Label message = (Label)GetPrivateField(setDialog, "_message");
                first.Value = "123";
                second.Value = "123";
                InvokePrivate(setDialog, "Submit");
                Check(!setDialog.PasswordSet && !setConfig.HasPassword, "short master password is rejected");
                Check(message.Text.IndexOf("至少", StringComparison.Ordinal) >= 0, "short-password message is shown");
                first.Value = "Good#123";
                second.Value = "Different#123";
                InvokePrivate(setDialog, "Submit");
                Check(!setDialog.PasswordSet && !setConfig.HasPassword, "mismatched confirmation is rejected");
                Check(message.Text.IndexOf("不一致", StringComparison.Ordinal) >= 0, "mismatch message is shown");
                second.Value = "Good#123";
                InvokePrivate(setDialog, "Submit");
                Check(setDialog.PasswordSet && setConfig.VerifyPassword("Good#123"), "matching strong passwords are saved");
            }
        }

        private static object GetPrivateField(object target, string name)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            return field == null ? null : field.GetValue(target);
        }

        private static void InvokePrivate(object target, string method)
        {
            MethodInfo info = target.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance);
            if (info == null)
            {
                throw new InvalidOperationException("Method not found: " + method);
            }
            info.Invoke(target, null);
        }

        // ------------------------------------------------------------------
        // Off-screen UI rendering for visual verification
        // ------------------------------------------------------------------

        private static int RunUiCapture(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string appRoot = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
            string outDir = args.Length > 1 ? Path.GetFullPath(args[1]) : Path.Combine(appRoot, "docs");
            string appExe = Path.Combine(appRoot, "dist", "AppLock.exe");
            Directory.CreateDirectory(outDir);
            string tempBase = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tmp");
            Directory.CreateDirectory(tempBase);
            string root = Path.Combine(tempBase, "AppLockUiHarness-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            Icon appIcon = null;
            try
            {
                appIcon = Icon.ExtractAssociatedIcon(appExe);
            }
            catch (Exception)
            {
            }
            if (appIcon == null)
            {
                appIcon = SystemIcons.Shield;
            }

            try
            {
                // Empty / first-run state.
                ConfigManager emptyConfig = new ConfigManager(Path.Combine(root, "empty"));
                ProcessWatcher emptyWatcher = new ProcessWatcher(emptyConfig);
                using (MainForm emptyForm = new MainForm(emptyConfig, new AuthGuard(emptyConfig), emptyWatcher, appIcon))
                {
                    CaptureWindow(emptyForm, Path.Combine(outDir, "ui-main-empty.png"), true);
                }

                // Populated state with three built-in Windows applications.
                ConfigManager cfg = new ConfigManager(Path.Combine(root, "full"));
                cfg.SetPassword("Screenshot#2026");
                string[] candidates = new string[] { "notepad.exe", "calc.exe", "charmap.exe", "osk.exe", "msinfo32.exe" };
                List<LockedApp> apps = new List<LockedApp>();
                foreach (string name in candidates)
                {
                    if (apps.Count >= 3)
                    {
                        break;
                    }
                    string path = Path.Combine(Environment.SystemDirectory, name);
                    if (!File.Exists(path))
                    {
                        continue;
                    }
                    LockedApp app = new LockedApp();
                    app.Id = Guid.NewGuid().ToString("N");
                    app.Name = GetDescription(path);
                    app.Path = path;
                    app.Enabled = true;
                    app.AddedAtUtc = DateTime.UtcNow;
                    apps.Add(app);
                }
                if (apps.Count == 0)
                {
                    string target = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestTarget.exe");
                    LockedApp app = new LockedApp();
                    app.Id = Guid.NewGuid().ToString("N");
                    app.Name = "Test Target";
                    app.Path = target;
                    app.Enabled = true;
                    app.AddedAtUtc = DateTime.UtcNow;
                    apps.Add(app);
                }
                cfg.AddApps(apps);
                AppLockConfig snapshot = cfg.GetSnapshot();

                ProcessWatcher watcher = new ProcessWatcher(cfg);
                using (MainForm form = new MainForm(cfg, new AuthGuard(cfg), watcher, appIcon))
                {
                    CaptureWindow(form, Path.Combine(outDir, "ui-main.png"), true);
                }

                // Locked-application prompt for the first application.
                LockedApp first = snapshot.LockedApps[0];
                float scale = Theme.GetSystemScale();
                Bitmap appBitmap = Theme.GetAppBitmap(first.Path, (int)Math.Round(60f * scale));
                using (PasswordDialog dialog = PasswordDialog.ForLockedApp(new AuthGuard(cfg), first.Name, first.Path, appBitmap, appIcon))
                {
                    CaptureWindow(dialog, Path.Combine(outDir, "ui-locked-prompt.png"), false);
                }

                AuthGuard startupGuard = new AuthGuard(cfg);
                using (PasswordDialog dialog = PasswordDialog.ForStartup(startupGuard, appIcon))
                {
                    CaptureWindow(dialog, Path.Combine(outDir, "ui-startup-prompt.png"), false);
                }

                ConfigManager setCfg = new ConfigManager(Path.Combine(root, "set"));
                using (SetPasswordDialog dialog = new SetPasswordDialog(setCfg, false, appIcon))
                {
                    CaptureWindow(dialog, Path.Combine(outDir, "ui-set-password.png"), false);
                }

                Console.WriteLine("UI captures written to " + outDir);
                foreach (string name in new string[] { "ui-main-empty.png", "ui-main.png", "ui-locked-prompt.png", "ui-startup-prompt.png", "ui-set-password.png" })
                {
                    string file = Path.Combine(outDir, name);
                    if (File.Exists(file))
                    {
                        using (Image image = Image.FromFile(file))
                        {
                            Console.WriteLine("  " + name + " " + image.Width + "x" + image.Height);
                        }
                    }
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("UI capture failed: " + ex);
                return 1;
            }
            finally
            {
                try
                {
                    Directory.Delete(root, true);
                }
                catch (Exception)
                {
                }
            }
        }

        private static void CaptureWindow(Form form, string file, bool isMainForm)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(20, 20);
            form.ShowInTaskbar = false;
            form.TopMost = false;
            form.Show();
            Application.DoEvents();
            Thread.Sleep(350);
            Application.DoEvents();

            using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
            {
                bool printed = false;
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    IntPtr hdc = graphics.GetHdc();
                    try
                    {
                        printed = PrintWindow(form.Handle, hdc, 2);
                    }
                    finally
                    {
                        graphics.ReleaseHdc(hdc);
                    }
                }
                if (!printed)
                {
                    form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                }
                bitmap.Save(file, ImageFormat.Png);
            }

            if (isMainForm)
            {
                FieldInfo field = typeof(MainForm).GetField("_reallyExit", BindingFlags.NonPublic | BindingFlags.Instance);
                field.SetValue(form, true);
                form.Close();
            }
            else
            {
                form.Close();
            }
            Application.DoEvents();
            Console.WriteLine("  captured " + Path.GetFileName(file));
        }

        private static string GetDescription(string path)
        {
            try
            {
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                if (!string.IsNullOrWhiteSpace(info.FileDescription))
                {
                    return info.FileDescription.Trim();
                }
            }
            catch (Exception)
            {
            }
            return Path.GetFileNameWithoutExtension(path);
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private static void Check(bool condition, string name)
        {
            _checks++;
            if (condition)
            {
                Console.WriteLine("  ok   " + name);
            }
            else
            {
                _failures++;
                Console.WriteLine("  FAIL " + name);
            }
        }

        private static Process StartTarget(string target, string logPath)
        {
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = target;
            info.Arguments = "\"" + logPath + "\"";
            info.UseShellExecute = false;
            return Process.Start(info);
        }

        private static bool WaitForPending(ProcessWatcher watcher, string target, int timeoutMs)
        {
            bool matched = false;
            WaitUntil(delegate
            {
                PendingAppLaunch launch;
                if (watcher.TryPeekPending(out launch) && string.Equals(launch.Path, target, StringComparison.OrdinalIgnoreCase))
                {
                    matched = true;
                    return true;
                }
                return false;
            }, timeoutMs);
            return matched;
        }

        private static bool WaitUntil(Func<bool> condition, int timeoutMs)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                if (condition())
                {
                    return true;
                }
                Thread.Sleep(40);
            }
            return condition();
        }

        private static long FileLength(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return 0;
                }
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    return stream.Length;
                }
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static void CloseTarget(Process process)
        {
            try
            {
                if (process == null || process.HasExited)
                {
                    return;
                }
                process.CloseMainWindow();
                if (!process.WaitForExit(2500))
                {
                    process.Kill();
                    process.WaitForExit(2000);
                }
            }
            catch (Exception)
            {
                try
                {
                    if (process != null && !process.HasExited)
                    {
                        process.Kill();
                    }
                }
                catch (Exception)
                {
                }
            }
            finally
            {
                if (process != null)
                {
                    process.Dispose();
                }
            }
        }

        private static void CleanupProcess(Process process)
        {
            if (process != null)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                        process.WaitForExit(1000);
                    }
                }
                catch (Exception)
                {
                }
                process.Dispose();
            }
        }

        private static void KillTestTargets()
        {
            try
            {
                foreach (Process process in Process.GetProcessesByName("TestTarget"))
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit(1500);
                    }
                    catch (Exception)
                    {
                    }
                    process.Dispose();
                }
            }
            catch (Exception)
            {
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
