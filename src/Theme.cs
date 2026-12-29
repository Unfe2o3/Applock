using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AppLock
{
    public static class Theme
    {
        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        private static float _systemScale;

        /// <summary>
        /// Actual system DPI factor. WinForms on .NET Framework can report
        /// DeviceDpi = 96 until high-DPI opt-in is active, while the window is
        /// still rendered at the system DPI, so query Win32 directly.
        /// </summary>
        public static float GetSystemScale()
        {
            if (_systemScale <= 0f)
            {
                try
                {
                    _systemScale = Math.Max(1f, GetDpiForSystem() / 96f);
                }
                catch (Exception)
                {
                    _systemScale = 1f;
                }
            }
            return _systemScale;
        }

        public static readonly Color Background = Color.FromArgb(244, 246, 251);
        public static readonly Color Surface = Color.White;
        public static readonly Color RowSurface = Color.FromArgb(248, 250, 252);
        public static readonly Color Border = Color.FromArgb(229, 234, 242);
        public static readonly Color Divider = Color.FromArgb(237, 241, 247);
        public static readonly Color Ink = Color.FromArgb(15, 23, 42);
        public static readonly Color InkSoft = Color.FromArgb(51, 65, 85);
        public static readonly Color Muted = Color.FromArgb(100, 116, 139);
        public static readonly Color MutedLight = Color.FromArgb(148, 163, 184);
        public static readonly Color Primary = Color.FromArgb(79, 70, 229);
        public static readonly Color PrimaryDark = Color.FromArgb(55, 48, 163);
        public static readonly Color PrimaryHover = Color.FromArgb(67, 56, 202);
        public static readonly Color PrimarySoft = Color.FromArgb(238, 242, 255);
        public static readonly Color AccentBlue = Color.FromArgb(37, 99, 235);
        public static readonly Color Success = Color.FromArgb(22, 163, 74);
        public static readonly Color SuccessSoft = Color.FromArgb(220, 252, 231);
        public static readonly Color Warning = Color.FromArgb(180, 83, 9);
        public static readonly Color WarningSoft = Color.FromArgb(254, 243, 199);
        public static readonly Color Danger = Color.FromArgb(185, 28, 28);
        public static readonly Color DangerSoft = Color.FromArgb(254, 226, 226);
        public static readonly Color HeaderStart = Color.FromArgb(23, 37, 84);
        public static readonly Color HeaderMiddle = Color.FromArgb(49, 46, 129);
        public static readonly Color HeaderEnd = Color.FromArgb(67, 56, 202);

        public static readonly Font TitleFont = MakeFont(24.0f, FontStyle.Bold);
        public static readonly Font HeaderSubFont = MakeFont(10.0f, FontStyle.Regular);
        public static readonly Font H1 = MakeFont(13.5f, FontStyle.Bold);
        public static readonly Font H2 = MakeFont(20.0f, FontStyle.Bold);
        public static readonly Font SectionFont = MakeFont(10.0f, FontStyle.Bold);
        public static readonly Font Body = MakeFont(9.5f, FontStyle.Regular);
        public static readonly Font BodyBold = MakeFont(9.5f, FontStyle.Bold);
        public static readonly Font ButtonFont = MakeFont(9.5f, FontStyle.Bold);
        public static readonly Font Small = MakeFont(8.5f, FontStyle.Regular);
        public static readonly Font SmallBold = MakeFont(8.5f, FontStyle.Bold);
        public static readonly Font Tiny = MakeFont(8.0f, FontStyle.Regular);
        public static readonly Font AppNameFont = MakeFont(10.5f, FontStyle.Bold);
        public static readonly Font AppPathFont = MakeFont(8.5f, FontStyle.Regular);
        public static readonly Font DialogTitleFont = MakeFont(17.0f, FontStyle.Bold);
        public static readonly Font DialogSubFont = MakeFont(9.5f, FontStyle.Regular);
        public static readonly Font InputFont = MakeFont(11.5f, FontStyle.Regular);
        public static readonly Font EmptyTitleFont = MakeFont(12.5f, FontStyle.Bold);
        public static readonly Font PillFont = MakeFont(9.0f, FontStyle.Bold);

        public static Font MakeFont(float size, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
        }

        public static GraphicsPath RoundRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float diameter = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
            if (diameter <= 0.01f)
            {
                path.AddRectangle(rect);
                return path;
            }
            RectangleF arc = new RectangleF(rect.X, rect.Y, diameter, diameter);
            path.AddArc(arc, 180, 90);
            arc.X = rect.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = rect.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = rect.X;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Color Blend(Color from, Color to, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            return Color.FromArgb(
                (int)Math.Round(from.A + (to.A - from.A) * amount),
                (int)Math.Round(from.R + (to.R - from.R) * amount),
                (int)Math.Round(from.G + (to.G - from.G) * amount),
                (int)Math.Round(from.B + (to.B - from.B) * amount));
        }

        public static Bitmap ResizeImage(Image source, int size)
        {
            Bitmap result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(source, new Rectangle(0, 0, size, size));
            }
            return result;
        }

        /// <summary>
        /// Returns a square bitmap for an executable, or a neutral placeholder
        /// when the file is missing or its icon cannot be read.
        /// </summary>
        public static Bitmap GetAppBitmap(string exePath, int sizePx)
        {
            if (sizePx < 8)
            {
                sizePx = 8;
            }
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                try
                {
                    using (Icon icon = Icon.ExtractAssociatedIcon(exePath))
                    {
                        if (icon != null)
                        {
                            using (Bitmap raw = icon.ToBitmap())
                            {
                                return ResizeImage(raw, sizePx);
                            }
                        }
                    }
                }
                catch (Exception)
                {
                }
            }

            Bitmap missing = new Bitmap(sizePx, sizePx, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(missing))
            using (SolidBrush back = new SolidBrush(Color.FromArgb(254, 243, 199)))
            using (SolidBrush ink = new SolidBrush(Color.FromArgb(180, 83, 9)))
            using (Font font = new Font("Segoe UI", sizePx * 0.42f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (GraphicsPath shape = RoundRect(new RectangleF(0.5f, 0.5f, sizePx - 1.5f, sizePx - 1.5f), sizePx * 0.24f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                g.FillPath(back, shape);
                StringFormat format = new StringFormat();
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                g.DrawString("!", font, ink, new RectangleF(0, 0, sizePx, sizePx), format);
                format.Dispose();
            }
            return missing;
        }
    }
}
