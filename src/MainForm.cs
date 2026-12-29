using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AppLock
{
    public sealed class MainForm : Form
    {
        private const int LogicalWidth = 920;
        private const int LogicalHeaderHeight = 112;

        private readonly ConfigManager _config;
        private readonly AuthGuard _guard;
        private readonly ProcessWatcher _watcher;
        private readonly Icon _appIcon;

        private AppLockConfig _snapshot;

        private GradientHeader _header;
        private HeaderStatusPill _statusPill;
        private RoundedPanel _listCard;
        private RoundedPanel _sideCard;
        private Label _countLabel;
        private Label _statusTitle;
        private Label _statusDesc;
        private FlowLayoutPanel _listFlow;
        private Panel _emptyPanel;
        private RoundedButton _addButton;
        private RoundedButton _passwordButton;
        private RoundedButton _lockButton;
        private RoundedButton _exitButton;
        private ToggleSwitch _autoStartToggle;

        private readonly Timer _promptTimer;
        private readonly Timer _toastTimer;
        private RoundedPanel _toast;
        private Label _toastLabel;

        private NotifyIcon _notifyIcon;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _trayOpenItem;
        private ToolStripMenuItem _trayLockItem;
        private ToolStripMenuItem _trayExitItem;

        private bool _uiLocked;
        private bool _promptOpen;
        private bool _modalFlowOpen;
        private bool _pendingExternalShow;
        private bool _reallyExit;
        private bool _suppressAutoStartEvent;
        private bool _trayHintShown;
        private bool _disposed;

        public MainForm(ConfigManager config, AuthGuard guard, ProcessWatcher watcher, Icon appIcon)
        {
            _config = config;
            _guard = guard;
            _watcher = watcher;
            _appIcon = appIcon;

            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(LogicalWidth, 644);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Text = "应用锁";
            BackColor = Theme.Background;
            Font = Theme.Body;
            DoubleBuffered = true;
            AllowDrop = true;
            if (_appIcon != null)
            {
                Icon = _appIcon;
            }

            _snapshot = _config.GetSnapshot();

            BuildHeader();
            BuildBody();
            BuildToast();
            BuildTray();

            _promptTimer = new Timer();
            _promptTimer.Interval = 100;
            _promptTimer.Tick += OnPromptTimerTick;

            _toastTimer = new Timer();
            _toastTimer.Interval = 2800;
            _toastTimer.Tick += delegate { HideToast(); };

            DragEnter += OnDragEnterFiles;
            DragDrop += OnDragDropFiles;
        }

        private void BuildHeader()
        {
            _header = new GradientHeader();
            _header.Dock = DockStyle.Top;
            _header.Height = LogicalHeaderHeight;
            _header.Width = LogicalWidth;

            LockBadge badge = new LockBadge();
            badge.Bounds = new Rectangle(28, 28, 56, 56);
            badge.BadgeColor = Color.FromArgb(44, 255, 255, 255);
            badge.GlyphColor = Color.White;
            badge.KeyholeColor = Color.FromArgb(56, 50, 158);
            _header.Controls.Add(badge);

            Label title = new Label();
            title.Text = "应用锁";
            title.Font = Theme.TitleFont;
            title.ForeColor = Color.White;
            title.BackColor = Color.Transparent;
            title.AutoSize = true;
            title.UseMnemonic = false;
            title.Location = new Point(98, 19);
            _header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = "AppLock  ·  为重要应用加一道密码防线";
            subtitle.Font = Theme.HeaderSubFont;
            subtitle.ForeColor = Color.FromArgb(199, 210, 254);
            subtitle.BackColor = Color.Transparent;
            subtitle.AutoSize = true;
            subtitle.UseMnemonic = false;
            subtitle.Location = new Point(101, 66);
            _header.Controls.Add(subtitle);

            _statusPill = new HeaderStatusPill();
            _statusPill.Size = new Size(112, 32);
            _statusPill.Location = new Point(LogicalWidth - 28 - 112, 40);
            _statusPill.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _statusPill.Active = false;
            _header.Controls.Add(_statusPill);
        }

        private void BuildBody()
        {
            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Background;
            Controls.Add(body);

            _listCard = new RoundedPanel();
            _listCard.Bounds = new Rectangle(24, 22, 592, 486);
            _listCard.Radius = 16;
            _listCard.BackColor = Color.White;
            _listCard.BorderColor = Theme.Border;
            _listCard.BorderWidth = 1f;
            body.Controls.Add(_listCard);

            _sideCard = new RoundedPanel();
            _sideCard.Bounds = new Rectangle(632, 22, 264, 486);
            _sideCard.Radius = 16;
            _sideCard.BackColor = Color.White;
            _sideCard.BorderColor = Theme.Border;
            _sideCard.BorderWidth = 1f;
            body.Controls.Add(_sideCard);

            BuildListCard();
            BuildSideCard();

            Controls.Add(_header);
            _header.SendToBack();
        }

        private void BuildListCard()
        {
            Label title = new Label();
            title.Text = "受保护的应用";
            title.Font = Theme.H1;
            title.ForeColor = Theme.Ink;
            title.AutoSize = false;
            title.UseMnemonic = false;
            title.Bounds = new Rectangle(24, 16, 260, 32);
            title.TextAlign = ContentAlignment.MiddleLeft;
            _listCard.Controls.Add(title);

            _countLabel = new Label();
            _countLabel.Text = "";
            _countLabel.Font = Theme.Small;
            _countLabel.ForeColor = Theme.Muted;
            _countLabel.AutoSize = false;
            _countLabel.AutoEllipsis = true;
            _countLabel.UseMnemonic = false;
            _countLabel.Bounds = new Rectangle(24, 48, 390, 22);
            _countLabel.TextAlign = ContentAlignment.MiddleLeft;
            _listCard.Controls.Add(_countLabel);

            _addButton = new RoundedButton();
            _addButton.Text = "＋ 添加应用";
            _addButton.Font = Theme.ButtonFont;
            _addButton.Bounds = new Rectangle(436, 22, 132, 38);
            _addButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _addButton.FillColor = Theme.Primary;
            _addButton.HoverColor = Theme.PrimaryHover;
            _addButton.PressedColor = Theme.PrimaryDark;
            _addButton.ButtonTextColor = Color.White;
            _addButton.HoverTextColor = Color.White;
            _addButton.BackColor = Color.White;
            _addButton.OutlineColor = Color.Transparent;
            _addButton.CornerRadius = 10;
            _addButton.Click += OnAddClicked;
            _listCard.Controls.Add(_addButton);

            Panel divider = new Panel();
            divider.Bounds = new Rectangle(24, 74, 544, 1);
            divider.BackColor = Theme.Divider;
            divider.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _listCard.Controls.Add(divider);

            _listFlow = new FlowLayoutPanel();
            _listFlow.Bounds = new Rectangle(20, 84, 552, 386);
            _listFlow.BackColor = Color.White;
            _listFlow.FlowDirection = FlowDirection.TopDown;
            _listFlow.WrapContents = false;
            _listFlow.AutoScroll = true;
            _listFlow.TabStop = false;
            _listFlow.Padding = new Padding(0);
            _listFlow.Margin = new Padding(0);
            _listCard.Controls.Add(_listFlow);

            BuildEmptyPanel();
            _emptyPanel.BringToFront();
        }

        private void BuildEmptyPanel()
        {
            _emptyPanel = new Panel();
            _emptyPanel.Bounds = new Rectangle(20, 84, 552, 386);
            _emptyPanel.BackColor = Color.White;
            _listCard.Controls.Add(_emptyPanel);

            LockBadge badge = new LockBadge();
            badge.Bounds = new Rectangle(244, 52, 64, 64);
            badge.BadgeColor = Theme.PrimarySoft;
            badge.GlyphColor = Theme.Primary;
            badge.KeyholeColor = Theme.PrimarySoft;
            _emptyPanel.Controls.Add(badge);

            Label title = new Label();
            title.Text = "还没有受保护的应用";
            title.Font = Theme.EmptyTitleFont;
            title.ForeColor = Theme.Ink;
            title.BackColor = Color.White;
            title.AutoSize = false;
            title.UseMnemonic = false;
            title.TextAlign = ContentAlignment.MiddleCenter;
            title.Bounds = new Rectangle(0, 136, 552, 30);
            _emptyPanel.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "点击右上角「添加应用」，选择要锁定的 .exe 程序";
            sub.Font = Theme.Small;
            sub.ForeColor = Theme.Muted;
            sub.BackColor = Color.White;
            sub.AutoSize = false;
            sub.UseMnemonic = false;
            sub.TextAlign = ContentAlignment.MiddleCenter;
            sub.Bounds = new Rectangle(20, 174, 512, 24);
            _emptyPanel.Controls.Add(sub);

            Label hint = new Label();
            hint.Text = "也可以把程序文件直接拖到窗口里";
            hint.Font = Theme.Tiny;
            hint.ForeColor = Theme.MutedLight;
            hint.BackColor = Color.White;
            hint.AutoSize = false;
            hint.UseMnemonic = false;
            hint.TextAlign = ContentAlignment.MiddleCenter;
            hint.Bounds = new Rectangle(20, 202, 512, 22);
            _emptyPanel.Controls.Add(hint);
        }

        private void BuildSideCard()
        {
            Label section = new Label();
            section.Text = "保护状态";
            section.Font = Theme.SmallBold;
            section.ForeColor = Theme.Muted;
            section.AutoSize = false;
            section.UseMnemonic = false;
            section.Bounds = new Rectangle(22, 18, 160, 22);
            section.TextAlign = ContentAlignment.MiddleLeft;
            _sideCard.Controls.Add(section);

            _statusTitle = new Label();
            _statusTitle.Text = "未开启";
            _statusTitle.Font = Theme.H2;
            _statusTitle.ForeColor = Theme.Muted;
            _statusTitle.AutoSize = false;
            _statusTitle.UseMnemonic = false;
            _statusTitle.Bounds = new Rectangle(22, 42, 220, 38);
            _statusTitle.TextAlign = ContentAlignment.MiddleLeft;
            _sideCard.Controls.Add(_statusTitle);

            _statusDesc = new Label();
            _statusDesc.Text = "";
            _statusDesc.Font = Theme.Small;
            _statusDesc.ForeColor = Theme.Muted;
            _statusDesc.AutoSize = false;
            _statusDesc.UseMnemonic = false;
            _statusDesc.Bounds = new Rectangle(22, 86, 220, 58);
            _statusDesc.TextAlign = ContentAlignment.TopLeft;
            _sideCard.Controls.Add(_statusDesc);

            Panel divider1 = new Panel();
            divider1.Bounds = new Rectangle(22, 148, 220, 1);
            divider1.BackColor = Theme.Divider;
            _sideCard.Controls.Add(divider1);

            Label autoStartLabel = new Label();
            autoStartLabel.Text = "登录 Windows 后自动启动";
            autoStartLabel.Font = Theme.Body;
            autoStartLabel.ForeColor = Theme.InkSoft;
            autoStartLabel.AutoSize = false;
            autoStartLabel.UseMnemonic = false;
            autoStartLabel.Bounds = new Rectangle(22, 159, 178, 28);
            autoStartLabel.TextAlign = ContentAlignment.MiddleLeft;
            _sideCard.Controls.Add(autoStartLabel);

            _autoStartToggle = new ToggleSwitch();
            _autoStartToggle.Bounds = new Rectangle(200, 161, 42, 24);
            _autoStartToggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _autoStartToggle.BackColor = Color.White;
            _autoStartToggle.AccessibleName = "登录 Windows 后自动启动";
            _autoStartToggle.CheckedChanged += delegate
            {
                if (_suppressAutoStartEvent)
                {
                    return;
                }
                OnAutoStartChanged();
            };
            _sideCard.Controls.Add(_autoStartToggle);

            Label autoStartNote = new Label();
            autoStartNote.Text = "启动时仍需验证主密码";
            autoStartNote.Font = Theme.Tiny;
            autoStartNote.ForeColor = Theme.MutedLight;
            autoStartNote.AutoSize = false;
            autoStartNote.UseMnemonic = false;
            autoStartNote.Bounds = new Rectangle(22, 187, 220, 20);
            autoStartNote.TextAlign = ContentAlignment.MiddleLeft;
            _sideCard.Controls.Add(autoStartNote);

            Panel divider2 = new Panel();
            divider2.Bounds = new Rectangle(22, 216, 220, 1);
            divider2.BackColor = Theme.Divider;
            _sideCard.Controls.Add(divider2);

            _passwordButton = MakeSideButton("设置主密码", 230);
            _passwordButton.Click += OnPasswordClicked;
            _sideCard.Controls.Add(_passwordButton);

            _lockButton = MakeSideButton("立即锁定界面", 280);
            _lockButton.Click += OnLockClicked;
            _sideCard.Controls.Add(_lockButton);

            _exitButton = new RoundedButton();
            _exitButton.Text = "退出应用锁";
            _exitButton.Font = Theme.ButtonFont;
            _exitButton.Bounds = new Rectangle(20, 330, 224, 42);
            _exitButton.FillColor = Color.FromArgb(254, 242, 242);
            _exitButton.HoverColor = Theme.DangerSoft;
            _exitButton.PressedColor = Color.FromArgb(254, 202, 202);
            _exitButton.ButtonTextColor = Theme.Danger;
            _exitButton.HoverTextColor = Color.FromArgb(153, 27, 27);
            _exitButton.BackColor = Color.White;
            _exitButton.OutlineColor = Color.Transparent;
            _exitButton.CornerRadius = 10;
            _exitButton.Click += OnExitClicked;
            _sideCard.Controls.Add(_exitButton);

            Panel divider3 = new Panel();
            divider3.Bounds = new Rectangle(22, 386, 220, 1);
            divider3.BackColor = Theme.Divider;
            _sideCard.Controls.Add(divider3);

            Label note = new Label();
            note.Text = "关闭窗口只会隐藏到托盘，\r\n再次打开时需要验证主密码。";
            note.Font = Theme.Tiny;
            note.ForeColor = Theme.Muted;
            note.AutoSize = false;
            note.UseMnemonic = false;
            note.Bounds = new Rectangle(22, 398, 220, 42);
            note.TextAlign = ContentAlignment.TopLeft;
            _sideCard.Controls.Add(note);

            Label footer = new Label();
            footer.Text = "AppLock 1.0.1  ·  本机密码保护";
            footer.Font = Theme.Tiny;
            footer.ForeColor = Theme.MutedLight;
            footer.AutoSize = false;
            footer.UseMnemonic = false;
            footer.Bounds = new Rectangle(20, 452, 224, 20);
            footer.TextAlign = ContentAlignment.MiddleCenter;
            _sideCard.Controls.Add(footer);
        }

        private RoundedButton MakeSideButton(string text, int y)
        {
            RoundedButton button = new RoundedButton();
            button.Text = text;
            button.Font = Theme.ButtonFont;
            button.Bounds = new Rectangle(20, y, 224, 42);
            button.FillColor = Color.FromArgb(241, 245, 249);
            button.HoverColor = Color.FromArgb(226, 232, 240);
            button.PressedColor = Color.FromArgb(203, 213, 225);
            button.ButtonTextColor = Theme.InkSoft;
            button.HoverTextColor = Theme.Ink;
            button.BackColor = Color.White;
            button.OutlineColor = Color.Transparent;
            button.CornerRadius = 10;
            return button;
        }

        private void BuildToast()
        {
            _toast = new RoundedPanel();
            _toast.Visible = false;
            _toast.Radius = 12;
            _toast.BackColor = Color.FromArgb(15, 23, 42);
            _toast.BorderColor = Color.Transparent;
            _toast.BorderWidth = 0f;

            _toastLabel = new Label();
            _toastLabel.Text = "";
            _toastLabel.Font = Theme.BodyBold;
            _toastLabel.ForeColor = Color.White;
            _toastLabel.BackColor = Color.FromArgb(15, 23, 42);
            _toastLabel.TextAlign = ContentAlignment.MiddleCenter;
            _toastLabel.AutoSize = false;
            _toastLabel.UseMnemonic = false;
            _toastLabel.Dock = DockStyle.Fill;
            _toast.Controls.Add(_toastLabel);
            Controls.Add(_toast);
        }

        private void BuildTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Font = Theme.Body;
            _trayMenu.ShowImageMargin = false;
            _trayMenu.BackColor = Color.White;

            _trayOpenItem = new ToolStripMenuItem("打开应用锁");
            _trayOpenItem.Click += delegate { OpenFromTray(); };
            _trayLockItem = new ToolStripMenuItem("立即锁定界面");
            _trayLockItem.Click += delegate
            {
                if (Visible && !_uiLocked)
                {
                    HideToTray();
                }
            };
            _trayExitItem = new ToolStripMenuItem("退出应用锁");
            _trayExitItem.Click += delegate { OnExitClicked(this, EventArgs.Empty); };

            _trayMenu.Items.Add(_trayOpenItem);
            _trayMenu.Items.Add(_trayLockItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_trayExitItem);
            _trayMenu.Opening += delegate
            {
                bool busy = _promptOpen || _modalFlowOpen;
                _trayOpenItem.Enabled = !busy;
                _trayLockItem.Enabled = !busy && Visible && !_uiLocked;
                _trayExitItem.Enabled = !busy;
            };

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _appIcon ?? SystemIcons.Shield;
            _notifyIcon.Text = "应用锁";
            _notifyIcon.Visible = true;
            _notifyIcon.ContextMenuStrip = _trayMenu;
            _notifyIcon.DoubleClick += delegate
            {
                if (!_promptOpen && !_modalFlowOpen)
                {
                    OpenFromTray();
                }
            };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // WinForms on .NET Framework does not always run its initial
            // high-DPI pass on the first Show(). Resetting the design
            // baseline and scaling explicitly keeps the manual layout crisp
            // at 125%, 150% and 200%.
            AutoScaleDimensions = new SizeF(96f, 96f);
            PerformAutoScale();
            _uiLocked = false;
            RefreshUi();
            _promptTimer.Start();
        }

        protected override void WndProc(ref Message m)
        {
            if ((uint)m.Msg == NativeMethods.ShowWindowMessage)
            {
                if (_promptOpen || _modalFlowOpen)
                {
                    _pendingExternalShow = true;
                }
                else
                {
                    ShowMainWindow();
                }
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyExit)
            {
                if (e.CloseReason == CloseReason.WindowsShutDown)
                {
                    _watcher.Shutdown();
                    return;
                }
                e.Cancel = true;
                if (Visible)
                {
                    HideToTray();
                }
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _promptTimer.Stop();
            _toastTimer.Stop();
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
            }
            _watcher.Shutdown();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                if (_promptTimer != null)
                {
                    _promptTimer.Dispose();
                }
                if (_toastTimer != null)
                {
                    _toastTimer.Dispose();
                }
                if (_notifyIcon != null)
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                }
                if (_trayMenu != null)
                {
                    _trayMenu.Dispose();
                }
            }
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------
        // UI refresh
        // ------------------------------------------------------------------

        private void RefreshUi()
        {
            _snapshot = _config.GetSnapshot();
            bool hasPassword = _snapshot.HasPassword;
            int total = _snapshot.LockedApps.Count;
            int enabledCount = 0;
            foreach (LockedApp app in _snapshot.LockedApps)
            {
                if (app.Enabled)
                {
                    enabledCount++;
                }
            }

            if (!hasPassword)
            {
                _countLabel.Text = total == 0 ? "尚未设置主密码，添加应用时会引导您完成设置" : "尚未设置主密码，请先设置后再启用保护";
                _countLabel.ForeColor = Theme.Warning;
            }
            else if (total == 0)
            {
                _countLabel.Text = "添加 .exe 程序，为它加上密码保护";
                _countLabel.ForeColor = Theme.Muted;
            }
            else if (enabledCount == 0)
            {
                _countLabel.Text = total + " 个应用已停用，打开右侧开关即可开始守护";
                _countLabel.ForeColor = Theme.Muted;
            }
            else
            {
                _countLabel.Text = enabledCount + " 个应用正在受保护" +
                                   (total > enabledCount ? "  ·  " + (total - enabledCount) + " 个已停用" : "");
                _countLabel.ForeColor = Theme.Muted;
            }

            _statusTitle.Text = enabledCount > 0 ? "守护中" : "未开启";
            _statusTitle.ForeColor = enabledCount > 0 ? Theme.Success : Theme.Muted;
            _statusPill.Active = enabledCount > 0;
            _notifyIcon.Text = enabledCount > 0 ? "应用锁 - 守护中" : "应用锁";

            if (!hasPassword)
            {
                _statusDesc.Text = "还没有设置主密码。先设置主密码，再添加要保护的应用。";
            }
            else if (total == 0)
            {
                _statusDesc.Text = "还没有受保护的应用。点击「添加应用」选择程序，打开它时就会要求输入主密码。";
            }
            else if (enabledCount == 0)
            {
                _statusDesc.Text = "应用已全部停用。打开列表中应用右侧的开关，即可恢复守护。";
            }
            else
            {
                _statusDesc.Text = "已保护 " + enabledCount + " 个应用。关闭窗口后仍在后台守护，打开这些应用时需要验证主密码。";
            }

            _passwordButton.Text = hasPassword ? "修改主密码" : "设置主密码";
            _lockButton.Text = hasPassword ? "立即锁定界面" : "隐藏到托盘";

            _suppressAutoStartEvent = true;
            _autoStartToggle.Checked = _snapshot.AutoStart;
            _suppressAutoStartEvent = false;

            _emptyPanel.Visible = total == 0;
            _listFlow.Visible = total > 0;
            RebuildRows();
        }

        private void RebuildRows()
        {
            _listFlow.SuspendLayout();
            while (_listFlow.Controls.Count > 0)
            {
                Control old = _listFlow.Controls[0];
                _listFlow.Controls.RemoveAt(0);
                old.Dispose();
            }

            float scale = Theme.GetSystemScale();
            int iconSize = (int)Math.Round(40f * scale);
            foreach (LockedApp app in _snapshot.LockedApps)
            {
                bool missing = !File.Exists(app.Path);
                Bitmap icon = Theme.GetAppBitmap(missing ? null : app.Path, iconSize);
                AppRow row = new AppRow(app, icon, scale, missing);
                row.ToggleRequested += delegate
                {
                    OnRowToggleRequested(row);
                };
                row.RemoveRequested += delegate
                {
                    OnRowRemoveRequested(row);
                };
                _listFlow.Controls.Add(row);
            }
            _listFlow.ResumeLayout(true);
        }

        // ------------------------------------------------------------------
        // Shared modal-flow helpers
        // ------------------------------------------------------------------

        private void EnterModalFlow()
        {
            _modalFlowOpen = true;
            _promptTimer.Stop();
        }

        private void LeaveModalFlow()
        {
            _modalFlowOpen = false;
            if (!_reallyExit && !IsDisposed && !_disposed)
            {
                _promptTimer.Start();
                if (_pendingExternalShow)
                {
                    _pendingExternalShow = false;
                    ShowMainWindow();
                }
            }
        }

        // ------------------------------------------------------------------
        // Locked-application prompting
        // ------------------------------------------------------------------

        private void OnPromptTimerTick(object sender, EventArgs e)
        {
            if (_promptOpen || _modalFlowOpen || _reallyExit)
            {
                return;
            }
            if (_pendingExternalShow)
            {
                _pendingExternalShow = false;
                ShowMainWindow();
            }

            PendingAppLaunch launch;
            if (!_watcher.TryPeekPending(out launch))
            {
                return;
            }
            PresentLockedAppPrompt(launch);
        }

        private void PresentLockedAppPrompt(PendingAppLaunch launch)
        {
            _promptTimer.Stop();
            _promptOpen = true;
            try
            {
                float scale = Theme.GetSystemScale();
                Bitmap bitmap = Theme.GetAppBitmap(launch.Path, (int)Math.Round(60f * scale));
                IWin32Window owner = (Visible && WindowState != FormWindowState.Minimized) ? this : null;
                using (PasswordDialog dialog = PasswordDialog.ForLockedApp(_guard, launch.Name, launch.Path, bitmap, _appIcon))
                {
                    DialogResult result = dialog.ShowDialog(owner);
                    if (result == DialogResult.OK && dialog.Authenticated)
                    {
                        _watcher.ApprovePath(launch.Path);
                    }
                    else
                    {
                        _watcher.DenyPath(launch.Path);
                    }
                }
            }
            finally
            {
                _promptOpen = false;
                if (!_reallyExit && !IsDisposed && !_disposed)
                {
                    _promptTimer.Start();
                }
            }
        }

        // ------------------------------------------------------------------
        // Window / tray visibility
        // ------------------------------------------------------------------

        private void ShowMainWindow()
        {
            if (_reallyExit)
            {
                return;
            }
            _uiLocked = false;
            if (!Visible)
            {
                ShowInTaskbar = true;
                Show();
            }
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Activate();
            BringToFront();
            try
            {
                NativeMethods.SetForegroundWindow(Handle);
            }
            catch (Exception)
            {
            }
        }

        private void HideToTray()
        {
            if (_reallyExit)
            {
                return;
            }
            _uiLocked = true;
            Hide();
            if (!_trayHintShown && _notifyIcon != null)
            {
                _trayHintShown = true;
                try
                {
                    _notifyIcon.ShowBalloonTip(2800, "应用锁仍在后台守护",
                        "已锁定的应用在打开时需要输入主密码。双击托盘图标可以重新打开。", ToolTipIcon.Info);
                }
                catch (Exception)
                {
                }
            }
        }

        private void OpenFromTray()
        {
            if (_reallyExit || _promptOpen || _modalFlowOpen)
            {
                return;
            }
            if (Visible && !_uiLocked)
            {
                ShowMainWindow();
                return;
            }
            if (_uiLocked && _config.HasPassword)
            {
                EnterModalFlow();
                try
                {
                    using (PasswordDialog dialog = PasswordDialog.ForUnlockInterface(_guard, _appIcon))
                    {
                        if (dialog.ShowDialog() == DialogResult.OK && dialog.Authenticated)
                        {
                            ShowMainWindow();
                        }
                    }
                }
                finally
                {
                    LeaveModalFlow();
                }
            }
            else
            {
                ShowMainWindow();
            }
        }

        // ------------------------------------------------------------------
        // Add / remove / toggle applications
        // ------------------------------------------------------------------

        private void OnAddClicked(object sender, EventArgs e)
        {
            EnterModalFlow();
            try
            {
                using (OpenFileDialog dialog = new OpenFileDialog())
                {
                    dialog.Title = "选择要锁定的应用程序";
                    dialog.Filter = "应用程序 (*.exe)|*.exe";
                    dialog.Multiselect = true;
                    dialog.CheckFileExists = true;
                    dialog.RestoreDirectory = true;
                    IWin32Window owner = Visible ? this : null;
                    if (dialog.ShowDialog(owner) != DialogResult.OK)
                    {
                        return;
                    }
                    AddPaths(dialog.FileNames);
                }
            }
            finally
            {
                LeaveModalFlow();
            }
        }

        private void OnDragEnterFiles(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void OnDragDropFiles(object sender, DragEventArgs e)
        {
            if (_promptOpen || _modalFlowOpen || _reallyExit)
            {
                return;
            }
            string[] files = e.Data == null ? null : e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0)
            {
                return;
            }
            EnterModalFlow();
            try
            {
                AddPaths(files);
            }
            finally
            {
                LeaveModalFlow();
            }
        }

        private sealed class AddProblem
        {
            public string Text;
            public bool IsDuplicate;
        }

        private void AddPaths(string[] rawPaths)
        {
            if (rawPaths == null || rawPaths.Length == 0)
            {
                return;
            }

            if (!_config.HasPassword)
            {
                using (SetPasswordDialog setDialog = new SetPasswordDialog(_config, false, _appIcon))
                {
                    IWin32Window owner = Visible ? this : null;
                    if (setDialog.ShowDialog(owner) != DialogResult.OK || !setDialog.PasswordSet)
                    {
                        return;
                    }
                }
            }

            AppLockConfig snapshot = _config.GetSnapshot();
            string ownPath = Path.GetFullPath(Application.ExecutablePath);
            List<LockedApp> toAdd = new List<LockedApp>();
            List<AddProblem> problems = new List<AddProblem>();
            HashSet<string> queued = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string rawPath in rawPaths)
            {
                if (string.IsNullOrEmpty(rawPath))
                {
                    continue;
                }
                string path = ResolveShortcut(rawPath);
                if (string.IsNullOrEmpty(path))
                {
                    problems.Add(new AddProblem { Text = "不支持的文件：" + Path.GetFileName(rawPath) });
                    continue;
                }
                if (!File.Exists(path))
                {
                    problems.Add(new AddProblem { Text = "文件不存在：" + path });
                    continue;
                }
                string extension = Path.GetExtension(path);
                if (!string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add(new AddProblem { Text = "只支持 .exe 程序：" + Path.GetFileName(path) });
                    continue;
                }
                path = Path.GetFullPath(path);
                if (string.Equals(path, ownPath, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Path.GetFileName(path), "AppLock.exe", StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add(new AddProblem { Text = "不能锁定应用锁自身" });
                    continue;
                }
                if (IsCriticalProcess(path))
                {
                    problems.Add(new AddProblem { Text = "为保证系统稳定，不能锁定系统关键进程：" + Path.GetFileName(path) });
                    continue;
                }

                bool duplicate = queued.Contains(path);
                if (!duplicate)
                {
                    foreach (LockedApp existing in snapshot.LockedApps)
                    {
                        if (string.Equals(existing.Path, path, StringComparison.OrdinalIgnoreCase))
                        {
                            duplicate = true;
                            break;
                        }
                    }
                }
                if (duplicate)
                {
                    problems.Add(new AddProblem { Text = "已在保护列表中：" + Path.GetFileName(path), IsDuplicate = true });
                    continue;
                }
                queued.Add(path);

                LockedApp app = new LockedApp();
                app.Id = Guid.NewGuid().ToString("N");
                app.Name = GetDisplayName(path);
                app.Path = path;
                app.MatchByName = false;
                app.Enabled = true;
                app.AddedAtUtc = DateTime.UtcNow;
                toAdd.Add(app);
            }

            if (toAdd.Count == 0)
            {
                if (problems.Count > 0)
                {
                    ShowInfo("没有添加任何应用。\n\n" + JoinProblems(problems), "无法添加应用");
                }
                return;
            }

            try
            {
                _watcher.RunWithScanPaused(delegate
                {
                    foreach (LockedApp app in toAdd)
                    {
                        _watcher.BaselineCurrentProcesses(app.Path);
                    }
                    _config.AddApps(toAdd);
                });
            }
            catch (Exception ex)
            {
                RefreshUi();
                ShowError("保存设置失败：\n" + ex.Message);
                return;
            }

            RefreshUi();
            List<string> nonDuplicateProblems = new List<string>();
            foreach (AddProblem problem in problems)
            {
                if (!problem.IsDuplicate)
                {
                    nonDuplicateProblems.Add(problem.Text);
                }
            }
            if (nonDuplicateProblems.Count > 0)
            {
                ShowInfo("已添加 " + toAdd.Count + " 个应用，以下项目未添加：\n\n" + string.Join("\n", nonDuplicateProblems.ToArray()), "部分项目未添加");
            }
            ShowToast(problems.Count == 0
                ? "已添加 " + toAdd.Count + " 个应用并开启保护"
                : "已添加 " + toAdd.Count + " 个应用，" + problems.Count + " 个已跳过");
        }

        private void OnRowToggleRequested(AppRow row)
        {
            LockedApp app = row.App.Clone();
            bool want = row.ToggleChecked;
            if (want && !_config.HasPassword)
            {
                EnterModalFlow();
                try
                {
                    using (SetPasswordDialog dialog = new SetPasswordDialog(_config, false, _appIcon))
                    {
                        IWin32Window owner = Visible ? this : null;
                        if (dialog.ShowDialog(owner) != DialogResult.OK || !dialog.PasswordSet)
                        {
                            RefreshUi();
                            return;
                        }
                    }
                    ApplyToggle(app, true);
                }
                finally
                {
                    LeaveModalFlow();
                }
            }
            else
            {
                ApplyToggle(app, want);
            }
        }

        private void ApplyToggle(LockedApp app, bool enabled)
        {
            if (enabled && !File.Exists(app.Path))
            {
                RefreshUi();
                ShowToast("找不到文件，无法启用保护：" + app.Name, true);
                return;
            }
            try
            {
                if (enabled)
                {
                    _watcher.RunWithScanPaused(delegate
                    {
                        _watcher.BaselineCurrentProcesses(app.Path);
                        _config.SetAppEnabled(app.Id, true);
                    });
                }
                else
                {
                    _watcher.RunWithScanPaused(delegate
                    {
                        _config.SetAppEnabled(app.Id, false);
                        _watcher.ReleaseForEntry(app);
                    });
                }
            }
            catch (Exception ex)
            {
                RefreshUi();
                ShowError("保存设置失败：\n" + ex.Message);
                return;
            }
            RefreshUi();
            ShowToast(enabled ? "已启用保护：" + app.Name : "已停用保护：" + app.Name);
        }

        private void OnRowRemoveRequested(AppRow row)
        {
            LockedApp app = row.App.Clone();
            EnterModalFlow();
            try
            {
                IWin32Window owner = Visible ? this : null;
                DialogResult confirm = owner == null
                    ? MessageBox.Show("移除对「" + app.Name + "」的保护？\n不会删除或卸载该应用。", "移除保护", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                    : MessageBox.Show(owner, "移除对「" + app.Name + "」的保护？\n不会删除或卸载该应用。", "移除保护", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (confirm != DialogResult.Yes)
                {
                    return;
                }
                try
                {
                    _watcher.RunWithScanPaused(delegate
                    {
                        _config.RemoveApp(app.Id);
                        _watcher.ReleaseForEntry(app);
                    });
                }
                catch (Exception ex)
                {
                    RefreshUi();
                    ShowError("保存设置失败：\n" + ex.Message);
                    return;
                }
                RefreshUi();
                ShowToast("已移除保护：" + app.Name);
            }
            finally
            {
                LeaveModalFlow();
            }
        }

        // ------------------------------------------------------------------
        // Password, auto-start, lock, exit
        // ------------------------------------------------------------------

        private void OnPasswordClicked(object sender, EventArgs e)
        {
            EnterModalFlow();
            try
            {
                bool hadPassword = _config.HasPassword;
                IWin32Window owner = Visible ? this : null;
                if (hadPassword)
                {
                    using (PasswordDialog verify = PasswordDialog.ForVerifyCurrent(_guard, _appIcon))
                    {
                        if (verify.ShowDialog(owner) != DialogResult.OK || !verify.Authenticated)
                        {
                            return;
                        }
                    }
                }
                using (SetPasswordDialog setDialog = new SetPasswordDialog(_config, hadPassword, _appIcon))
                {
                    if (setDialog.ShowDialog(owner) != DialogResult.OK || !setDialog.PasswordSet)
                    {
                        return;
                    }
                }
                RefreshUi();
                ShowToast(hadPassword ? "主密码已更新" : "主密码已设置，现在可以开启保护了");
            }
            finally
            {
                LeaveModalFlow();
            }
        }

        private void OnAutoStartChanged()
        {
            bool want = _autoStartToggle.Checked;
            bool old = _config.GetSnapshot().AutoStart;
            if (want == old)
            {
                return;
            }
            try
            {
                _config.SetAutoStart(want);
                AutoStartManager.Apply(want);
            }
            catch (Exception ex)
            {
                try
                {
                    _config.SetAutoStart(old);
                    AutoStartManager.Apply(old);
                }
                catch (Exception)
                {
                }
                _suppressAutoStartEvent = true;
                _autoStartToggle.Checked = old;
                _suppressAutoStartEvent = false;
                ShowError("修改自动启动设置失败：\n" + ex.Message);
                return;
            }
            RefreshUi();
            ShowToast(want ? "已开启开机自动启动" : "已关闭开机自动启动");
        }

        private void OnLockClicked(object sender, EventArgs e)
        {
            if (Visible)
            {
                HideToTray();
            }
        }

        private void OnExitClicked(object sender, EventArgs e)
        {
            if (_reallyExit || _promptOpen || _modalFlowOpen)
            {
                return;
            }
            EnterModalFlow();
            try
            {
                if (_config.HasPassword)
                {
                    IWin32Window owner = Visible ? this : null;
                    using (PasswordDialog dialog = PasswordDialog.ForExit(_guard, _appIcon))
                    {
                        if (dialog.ShowDialog(owner) != DialogResult.OK || !dialog.Authenticated)
                        {
                            return;
                        }
                    }
                }
                else
                {
                    IWin32Window owner = Visible ? this : null;
                    string message = "退出后将暂停对已锁定应用的保护，确定要退出吗？";
                    DialogResult answer = owner == null
                        ? MessageBox.Show(message, "退出应用锁", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
                        : MessageBox.Show(owner, message, "退出应用锁", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                    if (answer != DialogResult.Yes)
                    {
                        return;
                    }
                }
                ExitApplication();
            }
            finally
            {
                if (!_reallyExit)
                {
                    LeaveModalFlow();
                }
            }
        }

        private void ExitApplication()
        {
            if (_reallyExit)
            {
                return;
            }
            _reallyExit = true;
            _promptTimer.Stop();
            _toastTimer.Stop();
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
            }
            _watcher.Shutdown();
            Close();
        }

        // ------------------------------------------------------------------
        // Drag/drop helpers and messaging
        // ------------------------------------------------------------------

        private static string ResolveShortcut(string path)
        {
            string extension = Path.GetExtension(path);
            if (!string.Equals(extension, ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
            object shell = null;
            object shortcut = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    return null;
                }
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                if (shortcut == null)
                {
                    return null;
                }
                object target = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                return target as string;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (shortcut != null && Marshal.IsComObject(shortcut))
                {
                    Marshal.FinalReleaseComObject(shortcut);
                }
                if (shell != null && Marshal.IsComObject(shell))
                {
                    Marshal.FinalReleaseComObject(shell);
                }
            }
        }

        private static string GetDisplayName(string exePath)
        {
            try
            {
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(exePath);
                string description = info.FileDescription;
                if (!string.IsNullOrWhiteSpace(description))
                {
                    description = description.Trim();
                    if (description.Length > 48)
                    {
                        description = description.Substring(0, 47) + "…";
                    }
                    return description;
                }
            }
            catch (Exception)
            {
            }
            return Path.GetFileNameWithoutExtension(exePath);
        }

        private static readonly string[] CriticalNames = new string[]
        {
            "explorer.exe", "svchost.exe", "winlogon.exe", "csrss.exe", "smss.exe", "services.exe",
            "lsass.exe", "wininit.exe", "dwm.exe", "taskhostw.exe", "taskhost.exe", "conhost.exe",
            "runtimebroker.exe", "shellexperiencehost.exe", "startmenuexperiencehost.exe", "searchhost.exe",
            "searchapp.exe", "textinputhost.exe", "ctfmon.exe", "sihost.exe", "dllhost.exe", "spoolsv.exe",
            "fontdrvhost.exe", "registry", "memory compression", "system", "secure system", "msmpeng.exe",
            "nissrv.exe", "securityhealthservice.exe", "securityhealthsystray.exe", "smartscreen.exe",
            "applicationframehost.exe", "shellhost.exe", "lockapp.exe", "logonui.exe", "consent.exe",
            "userinit.exe", "wudfhost.exe", "searchindexer.exe", "audiodg.exe"
        };

        private static bool IsCriticalProcess(string path)
        {
            string fileName = Path.GetFileName(path);
            foreach (string name in CriticalNames)
            {
                if (string.Equals(fileName, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string JoinProblems(List<AddProblem> problems)
        {
            List<string> lines = new List<string>();
            foreach (AddProblem problem in problems)
            {
                lines.Add("· " + problem.Text);
            }
            return string.Join("\n", lines.ToArray());
        }

        private void ShowInfo(string message, string caption)
        {
            if (Visible)
            {
                MessageBox.Show(this, message, caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(message, caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ShowError(string message)
        {
            if (Visible)
            {
                MessageBox.Show(this, message, "应用锁", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            else
            {
                MessageBox.Show(message, "应用锁", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowToast(string message, bool error = false)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }
            float scale = Theme.GetSystemScale();
            Size textSize = TextRenderer.MeasureText(message, Theme.BodyBold);
            int width = Math.Min(ClientSize.Width - (int)Math.Round(40f * scale), textSize.Width + (int)Math.Round(48f * scale));
            int height = Math.Max((int)Math.Round(38f * scale), textSize.Height + (int)Math.Round(16f * scale));
            _toast.Bounds = new Rectangle((ClientSize.Width - width) / 2, ClientSize.Height - (int)Math.Round(26f * scale) - height, width, height);
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0, 0, width, height), 12f * scale))
            {
                _toast.Region = new Region(path);
            }
            Color fill = error ? Color.FromArgb(153, 27, 27) : Color.FromArgb(15, 23, 42);
            _toast.BackColor = fill;
            _toastLabel.BackColor = fill;
            _toastLabel.Text = message;
            _toast.Visible = true;
            _toast.BringToFront();
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void HideToast()
        {
            _toastTimer.Stop();
            _toast.Visible = false;
        }
    }
}
