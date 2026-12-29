using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AppLockTests
{
    internal static class TestTarget
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TargetForm(args.Length > 0 ? args[0] : null));
        }
    }

    internal sealed class TargetForm : Form
    {
        private readonly string _logPath;
        private readonly Timer _timer;
        private readonly Label _counter;
        private readonly Label _status;
        private int _ticks;

        public TargetForm(string logPath)
        {
            _logPath = string.IsNullOrEmpty(logPath) ? Path.Combine(Path.GetTempPath(), "AppLockTestTarget.log") : logPath;
            Text = "受保护测试程序";
            ClientSize = new Size(460, 250);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(15, 118, 110);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI", 10f);

            Label title = new Label();
            title.Text = "测试目标应用";
            title.Font = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold);
            title.ForeColor = Color.White;
            title.AutoSize = false;
            title.TextAlign = ContentAlignment.MiddleCenter;
            title.Bounds = new Rectangle(20, 38, 420, 48);
            Controls.Add(title);

            _status = new Label();
            _status.Text = "正在运行 · 每个计时周期都会写入日志";
            _status.ForeColor = Color.FromArgb(204, 251, 241);
            _status.AutoSize = false;
            _status.TextAlign = ContentAlignment.MiddleCenter;
            _status.Bounds = new Rectangle(20, 96, 420, 28);
            Controls.Add(_status);

            _counter = new Label();
            _counter.Text = "0";
            _counter.Font = new Font("Segoe UI", 34f, FontStyle.Bold);
            _counter.ForeColor = Color.White;
            _counter.AutoSize = false;
            _counter.TextAlign = ContentAlignment.MiddleCenter;
            _counter.Bounds = new Rectangle(20, 132, 420, 68);
            Controls.Add(_counter);

            _timer = new Timer();
            _timer.Interval = 150;
            _timer.Tick += delegate
            {
                _ticks++;
                _counter.Text = _ticks.ToString();
                try
                {
                    File.AppendAllText(_logPath, DateTime.UtcNow.ToString("HH:mm:ss.fff") + " tick " + _ticks + Environment.NewLine);
                }
                catch (Exception)
                {
                }
            };
            Shown += delegate
            {
                try
                {
                    File.AppendAllText(_logPath, DateTime.UtcNow.ToString("HH:mm:ss.fff") + " started pid=" + System.Diagnostics.Process.GetCurrentProcess().Id + Environment.NewLine);
                }
                catch (Exception)
                {
                }
                _timer.Start();
            };
            FormClosed += delegate { _timer.Stop(); _timer.Dispose(); };
        }
    }
}
