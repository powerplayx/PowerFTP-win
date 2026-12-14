using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace PowerFTP
{
    public enum TextRole
    {
        Primary,
        Secondary,
        Muted,
        Accent,
        Danger,
        Success,
        Warning
    }

    public sealed class StyledLabel : Label, IThemed
    {
        private readonly TextRole _role;

        public StyledLabel(string text, TextRole role)
        {
            _role = role;
            Text = text ?? "";
            AutoSize = true;
            BackColor = Color.Transparent;
            UseMnemonic = false;
            Font = Ui.Body;
            ApplyTheme();
        }

        public StyledLabel(string text, TextRole role, Font font) : this(text, role)
        {
            Font = font;
        }

        public TextRole Role
        {
            get { return _role; }
        }

        public void ApplyTheme()
        {
            ThemePalette p = ThemeManager.Current;
            BackColor = Color.Transparent;
            switch (_role)
            {
                case TextRole.Secondary: ForeColor = p.TextSecondary; break;
                case TextRole.Muted: ForeColor = p.TextMuted; break;
                case TextRole.Accent: ForeColor = p.Accent; break;
                case TextRole.Danger: ForeColor = p.Danger; break;
                case TextRole.Success: ForeColor = p.Success; break;
                case TextRole.Warning: ForeColor = p.Warning; break;
                default: ForeColor = p.Text; break;
            }
        }
    }

    public static class Ui
    {
        public const string Dash = "\u2014";
        public const string Dot = "\u00B7";
        public const string Ellipsis = "\u2026";

        public static float Scale = 1f;

        public static readonly Font Title = new Font("Segoe UI", 15.5f, FontStyle.Bold);
        public static readonly Font DialogTitle = new Font("Segoe UI", 17f, FontStyle.Bold);
        public static readonly Font Heading = new Font("Segoe UI", 12f, FontStyle.Bold);
        public static readonly Font Subheading = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        public static readonly Font Body = new Font("Segoe UI", 10f, FontStyle.Regular);
        public static readonly Font BodyStrong = new Font("Segoe UI", 10f, FontStyle.Bold);
        public static readonly Font Small = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        public static readonly Font SmallStrong = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        public static readonly Font ButtonFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        public static readonly Font RailButton = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        public static readonly Font Tiny = new Font("Segoe UI", 8f, FontStyle.Regular);
        public static readonly Font Mono = new Font("Consolas", 9.5f, FontStyle.Regular);

        public static readonly Icon AppIcon = LoadIcon();

        public static void InitScale()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    Scale = g.DpiX / 96f;
                }
            }
            catch
            {
                Scale = 1f;
            }
            if (Scale < 1f) Scale = 1f;
        }

        private static Icon LoadIcon()
        {
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) return icon;
            }
            catch
            {
            }
            return SystemIcons.Application;
        }

        public static int S(float px)
        {
            return (int)Math.Round(px * Scale);
        }

        public static float Sf(float px)
        {
            return px * Scale;
        }

        public static Color Blend(Color from, Color to, float amount)
        {
            if (amount < 0f) amount = 0f;
            if (amount > 1f) amount = 1f;
            return Color.FromArgb(
                (int)Math.Round(from.A + (to.A - from.A) * amount),
                (int)Math.Round(from.R + (to.R - from.R) * amount),
                (int)Math.Round(from.G + (to.G - from.G) * amount),
                (int)Math.Round(from.B + (to.B - from.B) * amount));
        }

        public static Color WithAlpha(Color color, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), color.R, color.G, color.B);
        }

        public static GraphicsPath RoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float diameter = radius * 2f;
            if (diameter <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }
            if (diameter > rect.Width) diameter = rect.Width;
            if (diameter > rect.Height) diameter = rect.Height;
            float right = rect.Right;
            float bottom = rect.Bottom;
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180f, 90f);
            path.AddArc(right - diameter, rect.Y, diameter, diameter, 270f, 90f);
            path.AddArc(right - diameter, bottom - diameter, diameter, diameter, 0f, 90f);
            path.AddArc(rect.X, bottom - diameter, diameter, diameter, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static GraphicsPath TopRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float diameter = radius * 2f;
            if (diameter > rect.Width) diameter = rect.Width;
            if (diameter > rect.Height) diameter = rect.Height;
            float right = rect.Right;
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180f, 90f);
            path.AddArc(right - diameter, rect.Y, diameter, diameter, 270f, 90f);
            path.AddLine(right, rect.Y, right, rect.Bottom);
            path.AddLine(right, rect.Bottom, rect.X, rect.Bottom);
            path.AddLine(rect.X, rect.Bottom, rect.X, rect.Y);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, RectangleF rect, float radius, Color color)
        {
            using (GraphicsPath path = RoundedRect(rect, radius))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void DrawRounded(Graphics g, RectangleF rect, float radius, Color fill, Color border, float borderWidth)
        {
            using (GraphicsPath path = RoundedRect(rect, radius))
            {
                if (fill.A > 0)
                {
                    using (SolidBrush brush = new SolidBrush(fill)) g.FillPath(brush, path);
                }
                if (borderWidth > 0f && border.A > 0)
                {
                    using (Pen pen = new Pen(border, borderWidth)) g.DrawPath(pen, path);
                }
            }
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment horizontal, StringAlignment vertical, bool ellipsis)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.Alignment = horizontal;
                format.LineAlignment = vertical;
                format.FormatFlags = StringFormatFlags.NoWrap;
                format.Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None;
                using (SolidBrush brush = new SolidBrush(color))
                {
                    g.DrawString(text, font, brush, rect, format);
                }
            }
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment horizontal, StringAlignment vertical)
        {
            DrawText(g, text, font, color, rect, horizontal, vertical, true);
        }

        public static void DrawWrapped(Graphics g, string text, Font font, Color color, Rectangle bounds)
        {
            if (string.IsNullOrEmpty(text)) return;
            TextRenderer.DrawText(g, text, font, bounds, color,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
        }

        public static int MeasureWrappedHeight(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            Size size = TextRenderer.MeasureText(text, font, new Size(Math.Max(10, width), 20000),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
            return size.Height;
        }

        public static int MeasureTextWidth(string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return TextRenderer.MeasureText(text, font, new Size(10000, 2000), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 0) return Dash;
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double value = bytes;
            string[] units = new string[] { "KB", "MB", "GB", "TB" };
            int unit = -1;
            do
            {
                value /= 1024.0;
                unit++;
            }
            while (value >= 1024.0 && unit < units.Length - 1);
            string format = value >= 100 ? "0" : (value >= 10 ? "0.0" : "0.00");
            return value.ToString(format, CultureInfo.InvariantCulture) + " " + units[unit];
        }

        public static string FormatDate(DateTime value)
        {
            if (value == DateTime.MinValue || value.Year < 1980) return Dash;
            if (value.Year == DateTime.Now.Year) return value.ToString("MMM d, HH:mm", CultureInfo.CurrentCulture);
            return value.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture);
        }

        public static string Plural(int count, string singular, string plural)
        {
            return count.ToString(CultureInfo.InvariantCulture) + " " + (count == 1 ? singular : plural);
        }

        public static void SetIcon(Form form)
        {
            if (form == null) return;
            try { form.Icon = AppIcon; } catch { }
        }

        public static void CenterOnOwner(Form dialog, Control owner)
        {
            if (owner == null)
            {
                dialog.StartPosition = FormStartPosition.CenterScreen;
                return;
            }
            Form ownerForm = owner.FindForm();
            if (ownerForm == null)
            {
                dialog.StartPosition = FormStartPosition.CenterScreen;
                return;
            }
            dialog.StartPosition = FormStartPosition.Manual;
            Rectangle area = Screen.FromControl(ownerForm).WorkingArea;
            int width = Math.Min(dialog.Width, area.Width);
            int height = Math.Min(dialog.Height, area.Height);
            dialog.Size = new Size(width, height);
            dialog.Location = new Point(
                ownerForm.Left + (ownerForm.Width - width) / 2,
                ownerForm.Top + (ownerForm.Height - height) / 2);
            if (dialog.Top < area.Top) dialog.Top = area.Top;
            if (dialog.Left < area.Left) dialog.Left = area.Left;
            if (dialog.Right > area.Right) dialog.Left = area.Right - width;
            if (dialog.Bottom > area.Bottom) dialog.Top = area.Bottom - height;
        }
    }
}
