using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("应用锁写入诊断")]
[assembly: AssemblyDescription("检查当前程序对 AppData、Temp、文档等目录的写入权限")]
[assembly: AssemblyProduct("AppLock Diagnostics")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace AppLockDiagnostics
{
    internal sealed class ProbeResult
    {
        public string Label;
        public string Target;
        public bool Ok;
        public string Message;
    }

    internal static class Diagnostics
    {
        private const string ReportFileName = "AppLock诊断报告.txt";

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr tokenHandle, int informationClass, IntPtr information, int length, out int returnLength);

        [DllImport("advapi32.dll")]
        private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);

        [DllImport("advapi32.dll")]
        private static extern IntPtr GetSidSubAuthority(IntPtr sid, uint subAuthorityCount);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        // ------------------------------------------------------------------
        // Public entry points
        // ------------------------------------------------------------------

        public static string BuildReport(bool includeChildRetest)
        {
            StringBuilder report = new StringBuilder();
            List<ProbeResult> probes = AppendSelfSection(report);
            if (includeChildRetest)
            {
                AppendChildRetest(report);
            }
            report.AppendLine();
            report.AppendLine("【结论】");
            report.AppendLine(BuildConclusion(probes, GetIntegrityLevel()));
            report.AppendLine();
            report.AppendLine("说明：测试只创建、写入并清理随机命名的临时文件夹，不会改动现有密码、应用列表或配置。");
            return report.ToString();
        }

        public static string BuildChildReport()
        {
            StringBuilder report = new StringBuilder();
            AppendSelfSection(report);
            return report.ToString();
        }

        public static string SaveReport(string text)
        {
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string temp = Path.GetTempPath();
            string[] candidates = new string[] { exeDir, desktop, local, temp };
            UTF8Encoding encoding = new UTF8Encoding(false);
            foreach (string directory in candidates)
            {
                if (string.IsNullOrEmpty(directory))
                {
                    continue;
                }
                try
                {
                    Directory.CreateDirectory(directory);
                    string path = Path.Combine(directory, ReportFileName);
                    File.WriteAllText(path, text, encoding);
                    return path;
                }
                catch (Exception)
                {
                }
            }
            return null;
        }

        public static void SaveSnapshot(Form form, string file)
        {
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
        }

        // ------------------------------------------------------------------
        // Report sections
        // ------------------------------------------------------------------

        private static List<ProbeResult> AppendSelfSection(StringBuilder report)
        {
            report.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            report.AppendLine("系统：" + GetOsDescription());
            report.AppendLine("进程：" + Application.ExecutablePath);
            report.AppendLine("用户环境：" + GetIdentitySummary());
            string overrideDirectory = Environment.GetEnvironmentVariable("APPLOCK_DATA_DIR");
            report.AppendLine("APPLOCK_DATA_DIR：" + (string.IsNullOrWhiteSpace(overrideDirectory) ? "（未设置）" : overrideDirectory));
            report.AppendLine("正在运行的安全软件相关进程：" + GetSecurityProcessSummary());
            report.AppendLine();
            report.AppendLine("【写入测试】（OK=可以创建目录、写入并读回；拒绝=失败）");

            List<ProbeResult> results = RunWriteProbes();
            foreach (ProbeResult result in results)
            {
                report.AppendLine((result.Ok ? "[OK]   " : "[拒绝] ") + result.Label + " -> " + result.Target);
                report.AppendLine("       " + result.Message);
            }
            return results;
        }

        private static void AppendChildRetest(StringBuilder report)
        {
            report.AppendLine();
            report.AppendLine("【子进程复测】");
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            string childFile = Path.Combine(exeDir, "~AppLockDiagChild-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = Application.ExecutablePath;
                info.Arguments = "--child-report \"" + childFile + "\"";
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process child = Process.Start(info))
                {
                    if (!child.WaitForExit(15000))
                    {
                        try
                        {
                            child.Kill();
                        }
                        catch (Exception)
                        {
                        }
                        report.AppendLine("子进程复测超时。");
                        return;
                    }
                    report.AppendLine("子进程退出码：" + child.ExitCode);
                }
                if (File.Exists(childFile))
                {
                    report.AppendLine("（以下结果由子进程自行写入）");
                    report.AppendLine(File.ReadAllText(childFile, Encoding.UTF8).TrimEnd());
                }
                else
                {
                    report.AppendLine("子进程没有生成报告文件，可能连自身目录也无法写入。");
                }
            }
            catch (Exception ex)
            {
                report.AppendLine("无法启动子进程进行复测：" + ex.Message);
            }
            finally
            {
                try
                {
                    if (File.Exists(childFile))
                    {
                        File.Delete(childFile);
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        private static List<ProbeResult> RunWriteProbes()
        {
            List<ProbeResult> results = new List<ProbeResult>();
            results.Add(TestAppLockDirectory());
            results.Add(TestFreshDirectory("LocalAppData 随机目录", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
            results.Add(TestFreshDirectory("Roaming AppData 随机目录", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)));
            results.Add(TestFreshDirectory("用户文档", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)));
            results.Add(TestFreshDirectory("用户桌面", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)));
            results.Add(TestFreshDirectory("Temp 目录", Path.GetTempPath()));
            results.Add(TestFreshDirectory("程序所在目录", Path.GetDirectoryName(Application.ExecutablePath)));
            results.Add(TestFreshDirectory("公用目录（Public）", Environment.GetEnvironmentVariable("PUBLIC")));
            results.Add(TestFreshDirectory("ProgramData", Environment.GetEnvironmentVariable("ProgramData")));
            if (Directory.Exists(@"D:\"))
            {
                results.Add(TestFreshDirectory("D 盘根目录", @"D:\"));
            }
            return results;
        }

        private static ProbeResult TestAppLockDirectory()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(local))
            {
                return new ProbeResult { Label = "LocalAppData\\AppLock（应用锁默认数据目录）", Target = "（无法取得 LocalAppData）", Ok = false, Message = "环境变量不可用。" };
            }
            string directory = Path.Combine(local, "AppLock");
            string target = directory;
            bool existed = Directory.Exists(directory);
            string probeFile = Path.Combine(directory, ".diagnostic-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(probeFile, "AppLock diagnostics");
                string readBack = File.ReadAllText(probeFile);
                if (readBack.Length == 0)
                {
                    throw new IOException("写入后读回为空。");
                }
                return new ProbeResult
                {
                    Label = "LocalAppData\\AppLock（应用锁默认数据目录）",
                    Target = target,
                    Ok = true,
                    Message = "写入、读回、清理成功" + (existed ? "（目录原本已存在）" : "")
                };
            }
            catch (Exception ex)
            {
                return new ProbeResult
                {
                    Label = "LocalAppData\\AppLock（应用锁默认数据目录）",
                    Target = target,
                    Ok = false,
                    Message = DescribeException(ex)
                };
            }
            finally
            {
                try
                {
                    if (File.Exists(probeFile))
                    {
                        File.Delete(probeFile);
                    }
                    if (!existed && Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length == 0)
                    {
                        Directory.Delete(directory);
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        private static ProbeResult TestFreshDirectory(string label, string root)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                return new ProbeResult { Label = label, Target = "（目录不可用）", Ok = false, Message = "系统没有返回该目录路径。" };
            }
            string target = Path.Combine(root, "AppLockDiag-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(target);
                string file = Path.Combine(target, "write-test.txt");
                File.WriteAllText(file, "AppLock write test");
                string readBack = File.ReadAllText(file);
                if (readBack.Length == 0)
                {
                    throw new IOException("写入后读回为空。");
                }
                return new ProbeResult { Label = label, Target = target, Ok = true, Message = "写入、读回、清理成功" };
            }
            catch (Exception ex)
            {
                return new ProbeResult { Label = label, Target = target, Ok = false, Message = DescribeException(ex) };
            }
            finally
            {
                try
                {
                    if (Directory.Exists(target))
                    {
                        Directory.Delete(target, true);
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        private static string DescribeException(Exception ex)
        {
            int hr = Marshal.GetHRForException(ex);
            return ex.GetType().Name + " (0x" + hr.ToString("X8") + "): " + ex.Message.Replace("\r", " ").Replace("\n", " ");
        }

        private static string BuildConclusion(List<ProbeResult> results, string integrity)
        {
            ProbeResult local = Find(results, "LocalAppData 随机目录");
            ProbeResult roaming = Find(results, "Roaming AppData 随机目录");
            ProbeResult documents = Find(results, "用户文档");
            ProbeResult temp = Find(results, "Temp 目录");
            ProbeResult exeDir = Find(results, "程序所在目录");
            bool userDirsOk = local != null && local.Ok && roaming != null && roaming.Ok &&
                              documents != null && documents.Ok && temp != null && temp.Ok;
            bool exeDirOk = exeDir != null && exeDir.Ok;
            bool lowIntegrity = string.Equals(integrity, "Low", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(integrity, "Untrusted", StringComparison.OrdinalIgnoreCase);

            if (lowIntegrity)
            {
                if (userDirsOk)
                {
                    return "写入位置均可用，但当前程序以低完整性级别（Low）运行。这说明 exe 或其所在文件夹仍带有 Low 完整性标签；\n" +
                           "请把该文件夹恢复为 Medium 标签（见下方方法），然后重新启动程序。";
                }
                return "当前程序以低完整性级别（Low / Untrusted）运行，这是 AppData、Temp 和用户文档写入被拒绝的直接原因。\n" +
                       "最常见的情况：exe 或其所在文件夹被之前的沙箱/隔离环境（例如 DSH 的 workspace-write 沙箱）留下了 Low 完整性标签。\n" +
                       "Windows 会让带有 Low 标签的程序以低权限运行，因此它只能写同样被标为 Low 的文件夹，无法写正常的用户目录；这不是火绒等杀毒软件拦截，也不是普通权限问题。\n" +
                       "修复方法：在命令提示符中对该文件夹执行（把路径替换为实际最上层文件夹）：\n" +
                       "    icacls \"文件夹路径\" /setintegritylevel (OI)(CI)M /T /C\n" +
                       "然后重新启动程序，或重新解压到普通文件夹。也可以运行 icacls 检查 exe 是否仍有 \"Low Mandatory Level\" 标签。";
            }

            if (userDirsOk)
            {
                return "未发现写入限制：当前程序能够正常写入 AppData、Temp 和用户文档，符合正常家用 Windows 状态。";
            }
            if (exeDirOk)
            {
                return "发现写入限制：当前程序可以写入自身所在目录，但无法写入 AppData / Temp / 用户文档中的至少一个位置。\n" +
                       "这不是普通家用 Windows 的默认行为，也不是简单的 NTFS 权限问题（同一用户下 PowerShell、cmd 等可信程序通常仍可写入）。\n" +
                       "最常见的原因是第三方安全软件的 HIPS / 自定义防护 / 文档保护 / 未知程序限制规则，或受限的沙箱环境。\n" +
                       "建议：打开火绒（或 360 等安全软件）的「防护中心 / 日志 / 自定义防护 / 信任区」，检查是否有针对未知程序写入用户目录的规则；" +
                       "将 AppLock.exe 所在文件夹加入信任区，并在自定义防护中关闭或放行对应规则。若不需要这套额外防护，可卸载多余的安全软件，仅保留 Windows Defender。";
            }
            return "当前程序连自身所在目录也无法写入。可能是磁盘只读、权限异常或运行环境被限制；请把诊断工具移到可写目录（如桌面上的独立文件夹）后重试，并检查安全软件。";
        }

        private static ProbeResult Find(List<ProbeResult> results, string label)
        {
            foreach (ProbeResult result in results)
            {
                if (string.Equals(result.Label, label, StringComparison.Ordinal))
                {
                    return result;
                }
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Environment details
        // ------------------------------------------------------------------

        private static string GetOsDescription()
        {
            string product = ReadRegistryValue(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
            string display = ReadRegistryValue(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
            string build = ReadRegistryValue(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber");
            string ubr = ReadRegistryValue(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR");
            if (!string.IsNullOrEmpty(build) && !string.IsNullOrEmpty(ubr))
            {
                build = build + "." + ubr;
            }
            return (string.IsNullOrEmpty(product) ? Environment.OSVersion.VersionString : product) +
                   (string.IsNullOrEmpty(display) ? "" : " " + display) +
                   (string.IsNullOrEmpty(build) ? "" : " (Build " + build + ")");
        }

        private static string ReadRegistryValue(string subKey, string name)
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(subKey))
                {
                    if (key != null)
                    {
                        object value = key.GetValue(name);
                        return value == null ? "" : value.ToString();
                    }
                }
            }
            catch (Exception)
            {
            }
            return "";
        }

        private static string GetIdentitySummary()
        {
            string user = "";
            bool isAdmin = false;
            try
            {
                WindowsIdentity identity = WindowsIdentity.GetCurrent();
                user = identity.Name;
                isAdmin = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception)
            {
            }
            string integrity = GetIntegrityLevel();
            string appContainer = GetTokenFlag(29) ? "是" : "否";
            string elevated = GetTokenFlag(20) ? "是" : "否";
            return "用户=" + user + "；管理员角色=" + (isAdmin ? "是" : "否（未提权）") +
                   "；提权=" + elevated + "；完整性级别=" + integrity +
                   "；AppContainer=" + appContainer + "；会话=" + Process.GetCurrentProcess().SessionId;
        }

        private static string GetIntegrityLevel()
        {
            IntPtr token = IntPtr.Zero;
            IntPtr buffer = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), 0x0008, out token))
                {
                    return "未知";
                }
                buffer = Marshal.AllocHGlobal(512);
                int returned;
                if (!GetTokenInformation(token, 25, buffer, 512, out returned))
                {
                    return "未知";
                }
                IntPtr sid = Marshal.ReadIntPtr(buffer);
                if (sid == IntPtr.Zero)
                {
                    return "未知";
                }
                byte count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                if (count == 0)
                {
                    return "未知";
                }
                IntPtr sub = GetSidSubAuthority(sid, (uint)(count - 1));
                uint rid = (uint)Marshal.ReadInt32(sub);
                if (rid >= 0x4000) return "System";
                if (rid >= 0x3000) return "High";
                if (rid >= 0x2000) return "Medium";
                if (rid >= 0x1000) return "Low";
                return "Untrusted";
            }
            catch (Exception)
            {
                return "未知";
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(buffer);
                }
                if (token != IntPtr.Zero)
                {
                    CloseHandle(token);
                }
            }
        }

        private static bool GetTokenFlag(int informationClass)
        {
            IntPtr token = IntPtr.Zero;
            IntPtr buffer = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), 0x0008, out token))
                {
                    return false;
                }
                buffer = Marshal.AllocHGlobal(64);
                int returned;
                if (!GetTokenInformation(token, informationClass, buffer, 64, out returned))
                {
                    return false;
                }
                return Marshal.ReadInt32(buffer) != 0;
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(buffer);
                }
                if (token != IntPtr.Zero)
                {
                    CloseHandle(token);
                }
            }
        }

        private static string GetSecurityProcessSummary()
        {
            string[] patterns = new string[]
            {
                "hips", "hrconfig", "wsctrl", "360", "zhudong", "qhsafe", "msmpeng", "mpdefender",
                "securityhealth", "qqprotect", "knbcenter", "up366", "kwatch", "flashcenter", "sysdiag"
            };
            SortedDictionary<string, bool> found = new SortedDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (Process process in Process.GetProcesses())
            {
                try
                {
                    string name = process.ProcessName;
                    foreach (string pattern in patterns)
                    {
                        if (name.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            found[name] = true;
                            break;
                        }
                    }
                }
                catch (Exception)
                {
                }
                finally
                {
                    process.Dispose();
                }
            }
            if (found.Count == 0)
            {
                return "未检测到常见安全软件进程";
            }
            List<string> names = new List<string>(found.Keys);
            return string.Join("、", names.ToArray());
        }
    }

    internal sealed class DiagnosticsForm : Form
    {
        private readonly string _report;
        private readonly string _reportPath;
        private readonly Label _summary;
        private readonly Label _hint;
        private readonly TextBox _text;
        private readonly Button _copyButton;
        private readonly Button _openButton;
        private readonly Button _closeButton;

        public DiagnosticsForm()
        {
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(900, 676);
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(680, 480);
            Text = "应用锁 · 写入位置诊断";
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            DoubleBuffered = true;
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception)
            {
            }

            _report = Diagnostics.BuildReport(true);
            _reportPath = Diagnostics.SaveReport(_report);
            bool anyDenied = _report.IndexOf("[拒绝]", StringComparison.Ordinal) >= 0;

            Panel header = new Panel();
            header.Bounds = new Rectangle(0, 0, 900, 78);
            header.BackColor = Color.FromArgb(30, 41, 92);
            header.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(header);

            Label title = new Label();
            title.Text = "写入位置诊断";
            title.Font = new Font("Microsoft YaHei UI", 17f, FontStyle.Bold, GraphicsUnit.Point);
            title.ForeColor = Color.White;
            title.AutoSize = false;
            title.UseMnemonic = false;
            title.Bounds = new Rectangle(24, 12, 500, 34);
            header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = "检查当前程序对 AppData、Temp、文档等目录的写入权限";
            subtitle.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            subtitle.ForeColor = Color.FromArgb(199, 210, 254);
            subtitle.AutoSize = false;
            subtitle.UseMnemonic = false;
            subtitle.Bounds = new Rectangle(26, 47, 760, 22);
            header.Controls.Add(subtitle);

            _summary = new Label();
            _summary.Text = anyDenied
                ? "诊断完成：发现写入被拒绝，详见下方报告。"
                : "诊断完成：未发现用户目录写入限制。";
            _summary.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
            _summary.ForeColor = anyDenied ? Color.FromArgb(185, 28, 28) : Color.FromArgb(21, 128, 61);
            _summary.AutoSize = false;
            _summary.UseMnemonic = false;
            _summary.Bounds = new Rectangle(24, 92, 852, 26);
            _summary.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_summary);

            _text = new TextBox();
            _text.Multiline = true;
            _text.ReadOnly = true;
            _text.ScrollBars = ScrollBars.Both;
            _text.WordWrap = false;
            _text.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            _text.BackColor = Color.FromArgb(248, 250, 252);
            _text.ForeColor = Color.FromArgb(15, 23, 42);
            _text.BorderStyle = BorderStyle.FixedSingle;
            _text.Bounds = new Rectangle(24, 126, 852, 462);
            _text.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _text.Text = _report;
            _text.SelectionStart = 0;
            _text.SelectionLength = 0;
            Controls.Add(_text);

            _hint = new Label();
            _hint.Text = _reportPath == null
                ? "报告文件未能保存，可点击右侧「复制结果」保存文本。"
                : "报告已保存到：" + _reportPath;
            _hint.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
            _hint.ForeColor = Color.FromArgb(100, 116, 139);
            _hint.AutoSize = false;
            _hint.AutoEllipsis = true;
            _hint.UseMnemonic = false;
            _hint.Bounds = new Rectangle(24, 610, 490, 26);
            _hint.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_hint);

            _copyButton = MakeButton("复制结果", 522, 602, 98, 38, true);
            _copyButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            _copyButton.Click += delegate
            {
                try
                {
                    Clipboard.SetText(_report);
                    _hint.Text = "诊断结果已复制到剪贴板。";
                }
                catch (Exception ex)
                {
                    _hint.Text = "复制失败：" + ex.Message;
                }
            };
            Controls.Add(_copyButton);

            _openButton = MakeButton("打开报告位置", 630, 602, 134, 38, false);
            _openButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            _openButton.Click += delegate
            {
                if (string.IsNullOrEmpty(_reportPath) || !File.Exists(_reportPath))
                {
                    MessageBox.Show(this, "报告文件没有保存成功，请使用「复制结果」。", "写入位置诊断", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try
                {
                    Process.Start("explorer.exe", "/select,\"" + _reportPath + "\"");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "无法打开资源管理器：" + ex.Message, "写入位置诊断", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            Controls.Add(_openButton);

            _closeButton = MakeButton("关闭", 774, 602, 102, 38, false);
            _closeButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            _closeButton.Click += delegate { Close(); };
            Controls.Add(_closeButton);

            AcceptButton = _closeButton;
            CancelButton = _closeButton;
        }

        private static Button MakeButton(string text, int x, int y, int width, int height, bool primary)
        {
            Button button = new Button();
            button.Text = text;
            button.Bounds = new Rectangle(x, y, width, height);
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.BackColor = primary ? Color.FromArgb(79, 70, 229) : Color.White;
            button.ForeColor = primary ? Color.White : Color.FromArgb(51, 65, 85);
            if (!primary)
            {
                button.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            }
            button.Font = new Font("Microsoft YaHei UI", 9.5f, primary ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
            button.Cursor = Cursors.Hand;
            return button;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            AutoScaleDimensions = new SizeF(96f, 96f);
            PerformAutoScale();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (args.Length >= 2 && string.Equals(args[0], "--child-report", StringComparison.OrdinalIgnoreCase))
                {
                    File.WriteAllText(args[1], Diagnostics.BuildChildReport(), new UTF8Encoding(false));
                    return 0;
                }
                if (args.Length >= 2 && string.Equals(args[0], "--report", StringComparison.OrdinalIgnoreCase))
                {
                    File.WriteAllText(args[1], Diagnostics.BuildReport(true), new UTF8Encoding(false));
                    return 0;
                }
                if (args.Length >= 2 && string.Equals(args[0], "--snapshot", StringComparison.OrdinalIgnoreCase))
                {
                    return RunSnapshot(args[1]);
                }
            }
            catch (Exception ex)
            {
                try
                {
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "诊断工具错误.txt"), ex.ToString(), new UTF8Encoding(false));
                }
                catch (Exception)
                {
                }
                if (args.Length == 0)
                {
                    MessageBox.Show("诊断工具运行失败：\n" + ex.Message, "写入位置诊断", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return 1;
            }

            DiagnosticsForm form = new DiagnosticsForm();
            Application.Run(form);
            return 0;
        }

        private static int RunSnapshot(string file)
        {
            DiagnosticsForm form = new DiagnosticsForm();
            Timer timer = new Timer();
            timer.Interval = 700;
            timer.Tick += delegate
            {
                timer.Stop();
                try
                {
                    UsingSnapshot(form, file);
                }
                catch (Exception)
                {
                }
                form.Close();
            };
            form.Shown += delegate { timer.Start(); };
            Application.Run(form);
            timer.Dispose();
            return 0;
        }

        private static void UsingSnapshot(Form form, string file)
        {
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
        }
    }
}
