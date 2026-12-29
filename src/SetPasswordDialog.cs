using System;
using System.Drawing;
using System.Windows.Forms;

namespace AppLock
{
    public sealed class SetPasswordDialog : Form
    {
        private readonly ConfigManager _config;
        private readonly bool _changing;

        private InputBox _newInput;
        private InputBox _confirmInput;
        private Label _message;
        private RoundedButton _primary;

        public bool PasswordSet { get; private set; }

        public SetPasswordDialog(ConfigManager config, bool changing, Icon appIcon)
        {
            _config = config;
            _changing = changing;

            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(408, 496);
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
            Text = changing ? "应用锁 - 修改主密码" : "应用锁 - 设置主密码";
            if (appIcon != null)
            {
                Icon = appIcon;
            }

            Panel accent = new Panel();
            accent.Bounds = new Rectangle(0, 0, 408, 6);
            accent.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            accent.BackColor = Theme.Primary;
            accent.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (System.Drawing.Drawing2D.LinearGradientBrush brush =
                    new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, accent.Width), Math.Max(1, accent.Height)),
                        Theme.PrimaryDark, Theme.AccentBlue, 0f))
                {
                    e.Graphics.FillRectangle(brush, accent.ClientRectangle);
                }
            };
            Controls.Add(accent);

            LockBadge badge = new LockBadge();
            badge.Bounds = new Rectangle(180, 22, 48, 48);
            badge.BadgeColor = Theme.PrimarySoft;
            badge.GlyphColor = Theme.Primary;
            badge.KeyholeColor = Theme.PrimarySoft;
            Controls.Add(badge);

            Label title = new Label();
            title.Text = changing ? "修改主密码" : "设置主密码";
            title.Font = Theme.DialogTitleFont;
            title.ForeColor = Theme.Ink;
            title.TextAlign = ContentAlignment.MiddleCenter;
            title.AutoSize = false;
            title.Bounds = new Rectangle(24, 80, 360, 34);
            Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = changing ? "请设置一个新的主密码" : "为应用锁设置主密码，用来打开本程序和解锁受保护的应用";
            subtitle.Font = Theme.DialogSubFont;
            subtitle.ForeColor = Theme.Muted;
            subtitle.TextAlign = ContentAlignment.TopCenter;
            subtitle.AutoSize = false;
            subtitle.Bounds = new Rectangle(34, 116, 340, 32);
            Controls.Add(subtitle);

            Label newLabel = MakeFieldLabel("新主密码", 180);
            Controls.Add(newLabel);

            _newInput = new InputBox();
            _newInput.Bounds = new Rectangle(50, 202, 308, 44);
            _newInput.UseSystemPasswordChar = true;
            _newInput.InputChanged += delegate { ClearError(); };
            Controls.Add(_newInput);

            Label confirmLabel = MakeFieldLabel("确认新主密码", 258);
            Controls.Add(confirmLabel);

            _confirmInput = new InputBox();
            _confirmInput.Bounds = new Rectangle(50, 280, 308, 44);
            _confirmInput.UseSystemPasswordChar = true;
            _confirmInput.InputChanged += delegate { ClearError(); };
            Controls.Add(_confirmInput);

            Label hint = new Label();
            hint.Text = "至少 4 个字符，建议混合字母、数字和符号";
            hint.Font = Theme.Tiny;
            hint.ForeColor = Theme.MutedLight;
            hint.TextAlign = ContentAlignment.MiddleLeft;
            hint.AutoSize = false;
            hint.Bounds = new Rectangle(52, 328, 308, 18);
            Controls.Add(hint);

            _message = new Label();
            _message.Text = "";
            _message.Font = Theme.Small;
            _message.ForeColor = Theme.Danger;
            _message.TextAlign = ContentAlignment.MiddleLeft;
            _message.AutoSize = false;
            _message.UseMnemonic = false;
            _message.Bounds = new Rectangle(52, 350, 308, 36);
            Controls.Add(_message);

            _primary = new RoundedButton();
            _primary.Text = "保存主密码";
            _primary.Bounds = new Rectangle(50, 392, 308, 44);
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
            secondary.Text = "取消";
            secondary.Bounds = new Rectangle(50, 444, 308, 36);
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
            footnote.Text = "主密码无法找回，请务必牢记。\r\n忘记后只能删除本机配置文件来重置应用锁。";
            footnote.Font = Theme.Tiny;
            footnote.ForeColor = Theme.MutedLight;
            footnote.TextAlign = ContentAlignment.TopCenter;
            footnote.AutoSize = false;
            footnote.UseMnemonic = false;
            footnote.Bounds = new Rectangle(30, 490, 348, 40);
            Controls.Add(footnote);
            ClientSize = new Size(408, 538);

            AcceptButton = _primary;
            CancelButton = secondary;
        }

        private Label MakeFieldLabel(string text, int y)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = Theme.SmallBold;
            label.ForeColor = Theme.InkSoft;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.AutoSize = false;
            label.Bounds = new Rectangle(52, y, 220, 20);
            return label;
        }

        private void ClearError()
        {
            if (_message != null && _message.Text.Length > 0)
            {
                _message.Text = "";
            }
        }

        private void SetError(string text)
        {
            _message.Text = text;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            _newInput.FocusInput();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            AutoScaleDimensions = new SizeF(96f, 96f);
            PerformAutoScale();
        }

        private void Submit()
        {
            string first = _newInput.Value;
            string second = _confirmInput.Value;
            if (string.IsNullOrEmpty(first))
            {
                SetError("请输入新主密码");
                _newInput.FocusInput();
                return;
            }
            if (first.Length < 4)
            {
                SetError("主密码至少需要 4 个字符");
                _newInput.FocusInput();
                return;
            }
            if (first.Length > 64)
            {
                SetError("主密码不能超过 64 个字符");
                _newInput.FocusInput();
                return;
            }
            if (!string.Equals(first, second, StringComparison.Ordinal))
            {
                _confirmInput.ClearInput();
                SetError("两次输入的主密码不一致，请重新输入");
                _confirmInput.FocusInput();
                return;
            }

            try
            {
                _config.SetPassword(first);
            }
            catch (Exception ex)
            {
                SetError("保存失败：" + ex.Message);
                return;
            }

            PasswordSet = true;
            _newInput.ClearInput();
            _confirmInput.ClearInput();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
