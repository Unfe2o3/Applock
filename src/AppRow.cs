using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AppLock
{
    /// <summary>
    /// One application entry in the protected list. Rows are created after the
    /// form has been scaled, so every coordinate is multiplied by the current
    /// DPI factor manually.
    /// </summary>
    public sealed class AppRow : RoundedPanel
    {
        private readonly LockedApp _app;
        private readonly Bitmap _iconImage;
        private readonly ToolTip _tip;
        private readonly Font _removeFont;
        private readonly ToggleSwitch _toggle;
        private readonly float _scale;
        private bool _loading = true;

        public event EventHandler ToggleRequested;
        public event EventHandler RemoveRequested;

        public LockedApp App { get { return _app; } }
        public bool ToggleChecked { get { return _toggle.Checked; } }

        public AppRow(LockedApp app, Bitmap icon, float scale, bool missing)
        {
            _app = app.Clone();
            _iconImage = icon;
            _scale = scale;

            Radius = S(12);
            BackColor = Theme.RowSurface;
            BorderColor = Theme.Border;
            BorderWidth = Math.Max(1f, scale);
            Size = new Size(S(532), S(76));
            Margin = new Padding(0, 0, 0, S(8));

            int iconSize = S(40);
            PictureBox picture = new PictureBox();
            picture.Image = _iconImage;
            picture.SizeMode = PictureBoxSizeMode.CenterImage;
            picture.BackColor = Theme.RowSurface;
            picture.Bounds = new Rectangle(S(12), (Height - iconSize) / 2, iconSize, iconSize);
            Controls.Add(picture);

            Label nameLabel = new Label();
            nameLabel.Text = _app.Name ?? "";
            nameLabel.Font = Theme.AppNameFont;
            nameLabel.ForeColor = Theme.Ink;
            nameLabel.BackColor = Theme.RowSurface;
            nameLabel.AutoSize = false;
            nameLabel.AutoEllipsis = true;
            nameLabel.UseMnemonic = false;
            nameLabel.TextAlign = ContentAlignment.MiddleLeft;
            nameLabel.Bounds = new Rectangle(S(64), S(13), S(336), S(24));
            Controls.Add(nameLabel);

            Label pathLabel = new Label();
            pathLabel.Text = (missing ? "文件不存在 · " : (_app.MatchByName ? "按文件名匹配 · " : "")) + (_app.Path ?? "");
            pathLabel.Font = Theme.AppPathFont;
            pathLabel.ForeColor = missing ? Theme.Warning : Theme.Muted;
            pathLabel.BackColor = Theme.RowSurface;
            pathLabel.AutoSize = false;
            pathLabel.AutoEllipsis = true;
            pathLabel.UseMnemonic = false;
            pathLabel.TextAlign = ContentAlignment.MiddleLeft;
            pathLabel.Bounds = new Rectangle(S(64), S(39), S(336), S(21));
            Controls.Add(pathLabel);

            _toggle = new ToggleSwitch();
            _toggle.Size = new Size(S(42), S(24));
            _toggle.Location = new Point(Width - S(116), (Height - S(24)) / 2);
            _toggle.BackColor = Theme.RowSurface;
            _toggle.Checked = _app.Enabled;
            _toggle.AccessibleName = "启用对 " + _app.Name + " 的保护";
            _toggle.CheckedChanged += delegate
            {
                if (_loading)
                {
                    return;
                }
                EventHandler handler = ToggleRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            };
            Controls.Add(_toggle);

            _removeFont = Theme.MakeFont(8.5f, FontStyle.Regular);
            RoundedButton remove = new RoundedButton();
            remove.Text = "移除";
            remove.Font = _removeFont;
            remove.Size = new Size(S(48), S(30));
            remove.Location = new Point(Width - S(68), (Height - S(30)) / 2);
            remove.FillColor = Theme.RowSurface;
            remove.HoverColor = Theme.DangerSoft;
            remove.PressedColor = Color.FromArgb(254, 202, 202);
            remove.ButtonTextColor = Theme.Muted;
            remove.HoverTextColor = Theme.Danger;
            remove.OutlineColor = Color.Transparent;
            remove.CornerRadius = S(8);
            remove.BackColor = Theme.RowSurface;
            remove.AccessibleName = "移除 " + _app.Name;
            remove.Click += delegate
            {
                EventHandler handler = RemoveRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            };
            Controls.Add(remove);

            _tip = new ToolTip();
            _tip.AutoPopDelay = 12000;
            _tip.InitialDelay = 450;
            _tip.ReshowDelay = 100;
            _tip.ShowAlways = true;
            string tipText = _app.Name + "\r\n" + _app.Path + "\r\n" +
                             (missing ? "文件不存在，当前无法受到保护" : (_app.Enabled ? "保护已启用：打开时需要输入主密码" : "保护已停用"));
            _tip.SetToolTip(this, tipText);
            _tip.SetToolTip(picture, tipText);
            _tip.SetToolTip(nameLabel, tipText);
            _tip.SetToolTip(pathLabel, tipText);

            _loading = false;
        }

        public void ResetToggle(bool enabled)
        {
            _loading = true;
            _toggle.Checked = enabled;
            _loading = false;
        }

        private int S(int value)
        {
            return (int)Math.Round(value * _scale);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tip.Dispose();
                if (_iconImage != null)
                {
                    _iconImage.Dispose();
                }
                if (_removeFont != null)
                {
                    _removeFont.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
