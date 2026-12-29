using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AppLock
{
    public class RoundedPanel : Panel
    {
        private int _radius = 16;
        private Color _borderColor = Color.Transparent;

        public int Radius
        {
            get { return _radius; }
            set { _radius = Math.Max(0, value); Invalidate(); }
        }

        public Color BorderColor
        {
            get { return _borderColor; }
            set { _borderColor = value; Invalidate(); }
        }

        public float BorderWidth { get; set; }

        public RoundedPanel()
        {
            BorderWidth = 1f;
            BackColor = Color.White;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color behind = Parent != null ? Parent.BackColor : Theme.Background;
            e.Graphics.Clear(behind);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (bounds.Width <= 1f || bounds.Height <= 1f)
            {
                return;
            }
            using (GraphicsPath path = Theme.RoundRect(bounds, Radius))
            using (SolidBrush brush = new SolidBrush(BackColor))
            {
                e.Graphics.FillPath(brush, path);
                if (BorderColor.A > 0)
                {
                    using (Pen pen = new Pen(BorderColor, BorderWidth))
                    {
                        e.Graphics.DrawPath(pen, path);
                    }
                }
            }
        }
    }

    public class RoundedButton : Button
    {
        private bool _pressed;

        public Color FillColor { get; set; }
        public Color HoverColor { get; set; }
        public Color PressedColor { get; set; }
        public Color ButtonTextColor { get; set; }
        public Color HoverTextColor { get; set; }
        public Color OutlineColor { get; set; }
        public Color DisabledFillColor { get; set; }
        public Color DisabledTextColor { get; set; }
        public int CornerRadius { get; set; }

        public RoundedButton()
        {
            FillColor = Theme.Primary;
            HoverColor = Theme.PrimaryHover;
            PressedColor = Theme.PrimaryDark;
            ButtonTextColor = Color.White;
            HoverTextColor = Color.White;
            OutlineColor = Color.Transparent;
            DisabledFillColor = Color.FromArgb(226, 232, 240);
            DisabledTextColor = Color.FromArgb(148, 163, 184);
            CornerRadius = 10;
            BackColor = Color.White;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Font = Theme.ButtonFont;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            _pressed = true;
            base.OnMouseDown(mevent);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            base.OnMouseUp(mevent);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _pressed = false;
            base.OnMouseLeave(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            bool hover = Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
            Color fill;
            Color text;
            if (!Enabled)
            {
                fill = DisabledFillColor;
                text = DisabledTextColor;
            }
            else if (_pressed && hover)
            {
                fill = PressedColor;
                text = HoverTextColor;
            }
            else if (hover)
            {
                fill = HoverColor;
                text = HoverTextColor;
            }
            else
            {
                fill = FillColor;
                text = ButtonTextColor;
            }

            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (bounds.Width <= 1f || bounds.Height <= 1f)
            {
                return;
            }
            using (GraphicsPath path = Theme.RoundRect(bounds, CornerRadius))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (OutlineColor.A > 0)
                {
                    using (Pen pen = new Pen(OutlineColor, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            if (Focused && ShowFocusCues)
            {
                Rectangle focusRect = new Rectangle(5, 5, Width - 11, Height - 11);
                ControlPaint.DrawFocusRectangle(g, focusRect, text, fill);
            }

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    public sealed class ToggleSwitch : Control
    {
        private bool _checked;
        private bool _hot;

        public event EventHandler CheckedChanged;

        public Color OnColor { get; set; }
        public Color OffColor { get; set; }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    EventHandler handler = CheckedChanged;
                    if (handler != null)
                    {
                        handler(this, EventArgs.Empty);
                    }
                }
            }
        }

        public ToggleSwitch()
        {
            OnColor = Theme.Primary;
            OffColor = Color.FromArgb(203, 213, 225);
            Size = new Size(42, 24);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float trackHeight = Math.Max(12f, Height - 6f);
            float trackY = (Height - trackHeight) / 2f;
            RectangleF track = new RectangleF(1f, trackY, Width - 2f, trackHeight);
            Color fill = _checked ? OnColor : OffColor;
            if (!Enabled)
            {
                fill = Theme.Blend(fill, Color.White, 0.55f);
            }
            else if (_hot)
            {
                fill = Theme.Blend(fill, Color.Black, 0.06f);
            }
            using (GraphicsPath path = Theme.RoundRect(track, trackHeight / 2f))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }

            float thumb = trackHeight - 4f;
            float thumbX = _checked ? Width - 3f - thumb : 3f;
            float thumbY = trackY + 2f;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(40, 0, 0, 0)))
            {
                g.FillEllipse(shadow, thumbX, thumbY + 1f, thumb, thumb);
            }
            using (SolidBrush white = new SolidBrush(Enabled ? Color.White : Color.FromArgb(241, 245, 249)))
            {
                g.FillEllipse(white, thumbX, thumbY, thumb, thumb);
            }

            if (Focused && ShowFocusCues)
            {
                ControlPaint.DrawFocusRectangle(g, new Rectangle(0, 0, Width - 1, Height - 1));
            }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Enabled)
            {
                Checked = !Checked;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                if (Enabled)
                {
                    Checked = !Checked;
                }
                e.Handled = true;
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hot = true;
            base.OnMouseEnter(e);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hot = false;
            base.OnMouseLeave(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }
    }

    public sealed class InputBox : UserControl
    {
        private readonly TextBox _box;
        private bool _focused;
        private bool _enabled = true;

        public event EventHandler InputChanged;

        public InputBox()
        {
            BackColor = Theme.Surface;
            Height = 44;
            TabStop = false;
            Cursor = Cursors.IBeam;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _box = new TextBox();
            _box.BorderStyle = BorderStyle.None;
            _box.Font = Theme.InputFont;
            _box.ForeColor = Theme.Ink;
            _box.BackColor = Color.White;
            _box.AutoSize = false;
            _box.TabIndex = 0;
            _box.GotFocus += delegate { _focused = true; Invalidate(); };
            _box.LostFocus += delegate { _focused = false; Invalidate(); };
            _box.TextChanged += delegate
            {
                EventHandler handler = InputChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            };
            Controls.Add(_box);
            Click += delegate { if (_enabled) _box.Focus(); };
        }

        public TextBox InnerTextBox { get { return _box; } }

        public string Value
        {
            get { return _box.Text; }
            set { _box.Text = value ?? ""; }
        }

        public bool UseSystemPasswordChar
        {
            get { return _box.UseSystemPasswordChar; }
            set { _box.UseSystemPasswordChar = value; }
        }

        public void FocusInput()
        {
            if (_box.CanFocus)
            {
                _box.Focus();
                _box.SelectAll();
            }
        }

        public void ClearInput()
        {
            _box.Clear();
        }

        public void SetEnabledState(bool enabled)
        {
            _enabled = enabled;
            _box.Enabled = enabled;
            _box.BackColor = enabled ? Color.White : Color.FromArgb(248, 250, 252);
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_box == null)
            {
                return;
            }
            float s = Theme.GetSystemScale();
            int left = (int)Math.Round(14f * s);
            int right = (int)Math.Round(14f * s);
            int height = _box.PreferredHeight;
            _box.SetBounds(left, Math.Max(0, (Height - height) / 2), Math.Max(10, Width - left - right), height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color behind = Parent != null ? Parent.BackColor : Color.White;
            g.Clear(behind);
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (bounds.Width <= 1f || bounds.Height <= 1f)
            {
                return;
            }
            Color fill = _enabled ? Color.White : Color.FromArgb(248, 250, 252);
            Color border = _focused ? Theme.Primary : Theme.Border;
            using (GraphicsPath path = Theme.RoundRect(bounds, 10f))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(border, _focused ? 1.6f : 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }
    }

    public sealed class LockBadge : Control
    {
        public Color BadgeColor { get; set; }
        public Color GlyphColor { get; set; }
        public Color KeyholeColor { get; set; }

        public LockBadge()
        {
            BadgeColor = Theme.PrimarySoft;
            GlyphColor = Theme.Primary;
            KeyholeColor = Theme.PrimarySoft;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "应用锁";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float size = Math.Min(Width, Height);
            if (size < 8f)
            {
                return;
            }
            float offsetX = (Width - size) / 2f;
            float offsetY = (Height - size) / 2f;
            RectangleF badge = new RectangleF(offsetX, offsetY, size, size);
            using (GraphicsPath badgePath = Theme.RoundRect(badge, size * 0.27f))
            using (SolidBrush badgeBrush = new SolidBrush(BadgeColor))
            {
                g.FillPath(badgeBrush, badgePath);
            }

            float bodyWidth = size * 0.44f;
            float bodyHeight = size * 0.31f;
            float bodyX = offsetX + (size - bodyWidth) / 2f;
            float bodyY = offsetY + size * 0.50f;
            float shackleWidth = size * 0.28f;
            float shackleHeight = size * 0.30f;
            float shackleX = offsetX + (size - shackleWidth) / 2f;
            float shackleY = offsetY + size * 0.23f;
            float penWidth = size * 0.085f;

            using (Pen shackle = new Pen(GlyphColor, penWidth))
            {
                shackle.StartCap = LineCap.Round;
                shackle.EndCap = LineCap.Round;
                g.DrawArc(shackle, shackleX, shackleY, shackleWidth, shackleHeight, 180f, 180f);
                g.DrawLine(shackle, shackleX, shackleY + shackleHeight / 2f, shackleX, bodyY + size * 0.03f);
                g.DrawLine(shackle, shackleX + shackleWidth, shackleY + shackleHeight / 2f, shackleX + shackleWidth, bodyY + size * 0.03f);
            }

            RectangleF body = new RectangleF(bodyX, bodyY, bodyWidth, bodyHeight);
            using (GraphicsPath bodyPath = Theme.RoundRect(body, size * 0.07f))
            using (SolidBrush bodyBrush = new SolidBrush(GlyphColor))
            {
                g.FillPath(bodyBrush, bodyPath);
            }

            float keyholeRadius = size * 0.044f;
            float keyholeX = offsetX + size / 2f;
            float keyholeY = bodyY + bodyHeight * 0.40f;
            using (SolidBrush keyholeBrush = new SolidBrush(KeyholeColor))
            {
                g.FillEllipse(keyholeBrush, keyholeX - keyholeRadius, keyholeY - keyholeRadius, keyholeRadius * 2f, keyholeRadius * 2f);
                RectangleF slot = new RectangleF(keyholeX - size * 0.018f, keyholeY + keyholeRadius * 0.25f, size * 0.036f, size * 0.095f);
                using (GraphicsPath slotPath = Theme.RoundRect(slot, size * 0.018f))
                {
                    g.FillPath(keyholeBrush, slotPath);
                }
            }
        }
    }

    public sealed class HeaderStatusPill : Control
    {
        private bool _active;

        public bool Active
        {
            get { return _active; }
            set { _active = value; Invalidate(); }
        }

        public HeaderStatusPill()
        {
            Size = new Size(112, 32);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = Theme.PillFont;
            AccessibleRole = AccessibleRole.StatusBar;
            AccessibleName = "保护状态";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundRect(bounds, bounds.Height / 2f))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
            using (Pen outline = new Pen(Color.FromArgb(36, 255, 255, 255), 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(outline, path);
            }
            float radius = Height * 0.125f;
            float dotX = Height * 0.469f;
            float dotY = Height / 2f;
            using (SolidBrush dot = new SolidBrush(_active ? Color.FromArgb(74, 222, 128) : Color.FromArgb(251, 191, 36)))
            {
                g.FillEllipse(dot, dotX - radius, dotY - radius, radius * 2f, radius * 2f);
            }
            int textLeft = (int)Math.Round(Height * 0.781f);
            int textRight = (int)Math.Round(Height * 0.125f);
            Rectangle textRect = new Rectangle(textLeft, 0, Width - textLeft - textRight, Height);
            TextRenderer.DrawText(g, _active ? "守护中" : "未开启", Font, textRect, Color.White,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    public sealed class GradientHeader : Panel
    {
        public GradientHeader()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.HeaderStart;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (Width <= 0 || Height <= 0)
            {
                return;
            }
            Rectangle rect = new Rectangle(0, 0, Width, Height);
            using (LinearGradientBrush brush = new LinearGradientBrush(rect, Theme.HeaderStart, Theme.HeaderEnd, 8f))
            {
                ColorBlend blend = new ColorBlend(3);
                blend.Colors = new Color[] { Theme.HeaderStart, Theme.HeaderMiddle, Theme.HeaderEnd };
                blend.Positions = new float[] { 0f, 0.52f, 1f };
                brush.InterpolationColors = blend;
                g.FillRectangle(brush, rect);
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush soft = new SolidBrush(Color.FromArgb(18, 255, 255, 255)))
            {
                g.FillEllipse(soft, Width - Width * 0.27f, -Height * 0.95f, Width * 0.38f, Width * 0.38f);
                g.FillEllipse(soft, Width - Width * 0.12f, Height * 0.20f, Width * 0.16f, Width * 0.16f);
            }
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(22, 96, 165, 250)))
            {
                g.FillEllipse(glow, Width * 0.38f, Height * 0.54f, Width * 0.30f, Height * 0.95f);
            }
            using (Pen line = new Pen(Color.FromArgb(26, 255, 255, 255), 1f))
            {
                g.DrawLine(line, 0, Height - 0.5f, Width, Height - 0.5f);
            }
        }
    }
}
