using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AppLock
{
    public enum PasswordPromptKind
    {
        Startup,
        UnlockInterface,
        UnlockApp,
        VerifyCurrent,
        ConfirmExit
    }

    /// <summary>
    /// Modal master-password prompt used for application startup, tray
    /// re-opening, locked-application launches and re-authentication.
    /// </summary>
    public sealed class PasswordDialog : Form
    {
        private readonly PasswordPromptKind _kind;
        private readonly AuthGuard _guard;
        private readonly string _primaryText;
        private readonly Timer _lockTimer;

        private InputBox _input;
        private RoundedButton _primary;
        private Label _message;
        private Label _fieldLabel;
        private Bitmap _targetBitmap;
        private bool _wasLockedOut;

        public bool Authenticated { get; private set; }

        private PasswordDialog(PasswordPromptKind kind, AuthGuard guard, Icon appIcon,
            string targetName, string targetPath, string heading, string subtitle, string primaryText, string secondaryText)
        {
            _kind = kind;
            _guard = guard;
            _primaryText = primaryText;

            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(408, 464);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ControlBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            BackColor = Color.White;
            Font = Theme.Body;
            DoubleBuffered = true;
            if (appIcon != null)
            {
                Icon = appIcon;
            }

            string windowTitle = "应用锁 - 验证主密码";
            if (kind == PasswordPromptKind.UnlockApp)
            {
                windowTitle = "应用锁 - " + targetName + " 已被锁定";
            }
            else if (kind == PasswordPromptKind.VerifyCurrent)
            {
                windowTitle = "应用锁 - 验证当前密码";
            }
            else if (kind == PasswordPromptKind.ConfirmExit)
            {
                windowTitle = "应用锁 - 退出确认";
            }
            Text = windowTitle;

            BuildUi(kind, targetName, targetPath, heading, subtitle, primaryText, secondaryText, appIcon);

            _lockTimer = new Timer();
            _lockTimer.Interval = 250;
            _lockTimer.Tick += delegate { UpdateLockoutUi(); };
        }

        public static PasswordDialog ForStartup(AuthGuard guard, Icon appIcon)
        {
            return new PasswordDialog(PasswordPromptKind.Startup, guard, appIcon, null, null,
                "欢迎回来", "输入主密码以打开应用锁", "解锁", "退出应用锁");
        }

        public static PasswordDialog ForUnlockInterface(AuthGuard guard, Icon appIcon)
        {
            return new PasswordDialog(PasswordPromptKind.UnlockInterface, guard, appIcon, null, null,
                "界面已锁定", "输入主密码以继续使用应用锁", "解锁界面", "取消");
        }

        public static PasswordDialog ForLockedApp(AuthGuard guard, string name, string path, Bitmap appBitmap, Icon fallbackIcon)
        {
            PasswordDialog dialog = new PasswordDialog(PasswordPromptKind.UnlockApp, guard, fallbackIcon, name, path,
                name + " 已被锁定", "输入主密码以解锁并启动", "解锁并打开", "取消并关闭应用");
            if (appBitmap != null)
            {
                dialog._targetBitmap = appBitmap;
                PictureBox picture = new PictureBox();
                picture.Image = appBitmap;
                picture.SizeMode = PictureBoxSizeMode.Zoom;
                picture.BackColor = Color.White;
                picture.Bounds = new Rectangle(174, 28, 60, 60);
                dialog.Controls.Add(picture);
                picture.BringToFront();
            }
            else
            {
                LockBadge badge = new LockBadge();
                badge.Bounds = new Rectangle(176, 28, 56, 56);
                badge.BadgeColor = Theme.PrimarySoft;
                badge.GlyphColor = Theme.Primary;
                badge.KeyholeColor = Theme.PrimarySoft;
                dialog.Controls.Add(badge);
                badge.BringToFront();
            }
            return dialog;
        }

        public static PasswordDialog ForVerifyCurrent(AuthGuard guard, Icon appIcon)
        {
            return new PasswordDialog(PasswordPromptKind.VerifyCurrent, guard, appIcon, null, null,
                "验证当前密码", "修改主密码前，请先输入当前使用的主密码", "下一步", "取消");
        }

        public static PasswordDialog ForExit(AuthGuard guard, Icon appIcon)
        {
            return new PasswordDialog(PasswordPromptKind.ConfirmExit, guard, appIcon, null, null,
                "退出应用锁", "退出后将暂停保护，再次打开应用锁时需要验证主密码", "验证并退出", "取消");
        }

        private void BuildUi(PasswordPromptKind kind, string targetName, string targetPath,
            string heading, string subtitle, string primaryText, string secondaryText, Icon appIcon)
        {
            Panel accent = new Panel();
            accent.Bounds = new Rectangle(0, 0, 408, 6);
            accent.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            accent.BackColor = Theme.Primary;
            accent.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (LinearGradientBrush brush = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, accent.Width), Math.Max(1, accent.Height)),
                           Theme.PrimaryDark, Theme.AccentBlue, 0f))
                {
                    e.Graphics.FillRectangle(brush, accent.ClientRectangle);
                }
            };
            Controls.Add(accent);

            if (kind != PasswordPromptKind.UnlockApp)
            {
                LockBadge badge = new LockBadge();
                badge.Bounds = new Rectangle(176, 28, 56, 56);
                badge.BadgeColor = Theme.PrimarySoft;
                badge.GlyphColor = Theme.Primary;
                badge.KeyholeColor = Theme.PrimarySoft;
                Controls.Add(badge);

            }

            Label headingLabel = new Label();
            headingLabel.Text = heading ?? "";
            headingLabel.Font = Theme.DialogTitleFont;
            headingLabel.ForeColor = Theme.Ink;
            headingLabel.BackColor = Color.White;
            headingLabel.TextAlign = ContentAlignment.MiddleCenter;
            headingLabel.AutoSize = false;
            headingLabel.AutoEllipsis = true;
            headingLabel.UseMnemonic = false;
            headingLabel.Bounds = new Rectangle(24, 98, 360, 34);
            Controls.Add(headingLabel);

            Label subtitleLabel = new Label();
            subtitleLabel.Text = subtitle ?? "";
            subtitleLabel.Font = Theme.DialogSubFont;
            subtitleLabel.ForeColor = Theme.Muted;
            subtitleLabel.BackColor = Color.White;
            subtitleLabel.TextAlign = ContentAlignment.TopCenter;
            subtitleLabel.AutoSize = false;
            subtitleLabel.UseMnemonic = false;
            subtitleLabel.Bounds = new Rectangle(44, 134, 320, 40);
            Controls.Add(subtitleLabel);

            _fieldLabel = new Label();
            _fieldLabel.Text = "主密码";
            _fieldLabel.Font = Theme.SmallBold;
            _fieldLabel.ForeColor = Theme.InkSoft;
            _fieldLabel.BackColor = Color.White;
            _fieldLabel.AutoSize = false;
            _fieldLabel.TextAlign = ContentAlignment.MiddleLeft;
            _fieldLabel.Bounds = new Rectangle(52, 184, 200, 20);
            Controls.Add(_fieldLabel);

            _input = new InputBox();
            _input.Bounds = new Rectangle(50, 206, 308, 44);
            _input.UseSystemPasswordChar = true;
            _input.InputChanged += delegate
            {
                if (!_guard.IsLockedOut)
                {
                    SetMessage("", Theme.Muted);
                }
            };
            Controls.Add(_input);

            _message = new Label();
            _message.Text = "";
            _message.Font = Theme.Small;
            _message.ForeColor = Theme.Danger;
            _message.BackColor = Color.White;
            _message.AutoSize = false;
            _message.UseMnemonic = false;
            _message.TextAlign = ContentAlignment.MiddleLeft;
            _message.Bounds = new Rectangle(52, 252, 308, 38);
            Controls.Add(_message);

            _primary = new RoundedButton();
            _primary.Text = primaryText;
            _primary.Bounds = new Rectangle(50, 298, 308, 44);
            _primary.FillColor = Theme.Primary;
            _primary.HoverColor = Theme.PrimaryHover;
            _primary.PressedColor = Theme.PrimaryDark;
            _primary.ButtonTextColor = Color.White;
            _primary.HoverTextColor = Color.White;
            _primary.BackColor = Color.White;
            _primary.OutlineColor = Color.Transparent;
            _primary.CornerRadius = 10;
            _primary.Click += delegate { Submit(); };
            Controls.Add(_primary);

            RoundedButton secondary = new RoundedButton();
            secondary.Text = secondaryText;
            secondary.Bounds = new Rectangle(50, 350, 308, 36);
            secondary.FillColor = Color.White;
            secondary.HoverColor = Color.FromArgb(241, 245, 249);
            secondary.PressedColor = Color.FromArgb(226, 232, 240);
            secondary.ButtonTextColor = Color.FromArgb(71, 85, 105);
            secondary.HoverTextColor = Theme.Ink;
            secondary.OutlineColor = Theme.Border;
            secondary.BackColor = Color.White;
            secondary.CornerRadius = 10;
            secondary.Font = Theme.BodyBold;
            secondary.DialogResult = DialogResult.Cancel;
            Controls.Add(secondary);

            Label footnote = new Label();
            footnote.Text = "连续输错 5 次将暂停验证 30 秒\r\n密码仅以加盐哈希保存在这台电脑上";
            footnote.Font = Theme.Tiny;
            footnote.ForeColor = Theme.MutedLight;
            footnote.BackColor = Color.White;
            footnote.TextAlign = ContentAlignment.TopCenter;
            footnote.AutoSize = false;
            footnote.UseMnemonic = false;
            footnote.Bounds = new Rectangle(30, 402, 348, 48);
            Controls.Add(footnote);

            AcceptButton = _primary;
            CancelButton = secondary;
        }

        private void SetMessage(string text, Color color)
        {
            if (_message == null)
            {
                return;
            }
            _message.Text = text ?? "";
            _message.ForeColor = color;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            if (_guard.IsLockedOut)
            {
                StartLockoutUi();
            }
            else
            {
                _input.FocusInput();
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            AutoScaleDimensions = new SizeF(96f, 96f);
            PerformAutoScale();
        }

        private void StartLockoutUi()
        {
            _wasLockedOut = true;
            UpdateLockoutUi();
            _lockTimer.Start();
        }

        private void UpdateLockoutUi()
        {
            TimeSpan remaining = _guard.RemainingLockout;
            if (remaining > TimeSpan.Zero)
            {
                int seconds = (int)Math.Ceiling(remaining.TotalSeconds);
                _input.SetEnabledState(false);
                _primary.Enabled = false;
                _primary.Text = "请稍候 (" + seconds + " 秒)";
                SetMessage("尝试次数过多，请在 " + seconds + " 秒后重试", Theme.Danger);
                if (!_lockTimer.Enabled)
                {
                    _lockTimer.Start();
                }
            }
            else
            {
                _lockTimer.Stop();
                _input.SetEnabledState(true);
                _primary.Enabled = true;
                _primary.Text = _primaryText;
                if (_wasLockedOut)
                {
                    _wasLockedOut = false;
                    SetMessage("现在可以重新输入主密码", Theme.Muted);
                }
                if (Visible && !_input.InnerTextBox.Focused)
                {
                    _input.FocusInput();
                }
            }
        }

        private void Submit()
        {
            if (_guard.IsLockedOut)
            {
                UpdateLockoutUi();
                return;
            }

            string password = _input.Value;
            if (string.IsNullOrEmpty(password))
            {
                SetMessage("请输入主密码", Theme.Danger);
                _input.FocusInput();
                return;
            }

            AuthOutcome outcome = _guard.Verify(password);
            if (outcome == AuthOutcome.Success)
            {
                Authenticated = true;
                _input.ClearInput();
                DialogResult = DialogResult.OK;
                Close();
            }
            else if (outcome == AuthOutcome.WrongPassword)
            {
                _input.ClearInput();
                SetMessage("密码错误，还可尝试 " + _guard.AttemptsRemaining + " 次", Theme.Danger);
                _input.FocusInput();
            }
            else
            {
                _input.ClearInput();
                SetMessage("尝试次数过多，请稍后重试", Theme.Danger);
                StartLockoutUi();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _lockTimer.Stop();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_lockTimer != null)
                {
                    _lockTimer.Dispose();
                }
                if (_targetBitmap != null)
                {
                    _targetBitmap.Dispose();
                    _targetBitmap = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
