using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerFTP
{
    /// <summary>
    /// Wide, prominent progress strip shown above the status bar while a transfer is
    /// running. It duplicates the status-bar percentage in a form that is easy to see
    /// and includes the current file name.
    /// </summary>
    public sealed class TransferProgressPanel : Control, IThemed
    {
        private string _heading = "";
        private string _percentText = "";
        private double _value;
        private bool _hasPercent;
        private bool _marquee;

        public TransferProgressPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            BackColor = ThemeManager.Current.Window;
            TabStop = false;
            AccessibleRole = AccessibleRole.StatusBar;
            AccessibleName = "Transfer progress";
        }

        public void SetTransfer(TransferJob job)
        {
            if (job == null)
            {
                _heading = "";
                _percentText = "";
                _value = 0;
                _hasPercent = false;
                _marquee = false;
                AccessibleName = "Transfer progress";
                Invalidate();
                return;
            }

            string verb = job.IsUpload ? "Uploading " : "Downloading ";
            string heading = verb + (string.IsNullOrEmpty(job.DisplayName) ? "file" : job.DisplayName);
            if (!string.IsNullOrEmpty(job.CurrentItem))
            {
                heading += "  " + Ui.Dot + "  " + job.CurrentItem;
            }

            _heading = heading;
            _marquee = job.IsDirectory || job.TotalBytes <= 0;
            if (_marquee)
            {
                _hasPercent = false;
                _percentText = "";
                _value = 0;
                AccessibleName = heading;
            }
            else
            {
                long done = Math.Max(0L, Math.Min(job.TotalBytes, job.BytesDone));
                int percent = (int)Math.Min(100L, done * 100L / job.TotalBytes);
                _value = Math.Max(0.0, Math.Min(1.0, job.BytesDone / (double)job.TotalBytes));
                _hasPercent = true;
                _percentText = percent.ToString() + "%";
                AccessibleName = heading + ", " + percent.ToString() + "%";
            }
            Invalidate();
        }

        public void ApplyTheme()
        {
            BackColor = ThemeManager.Current.Window;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int marginX = Ui.S(16);
            int marginY = Ui.S(6);
            int cardWidth = Width - 2 * marginX;
            int cardHeight = Height - 2 * marginY;
            if (cardWidth < 80 || cardHeight < 28) return;

            RectangleF card = new RectangleF(marginX, marginY, cardWidth, cardHeight);
            Ui.DrawRounded(g, card, Ui.Sf(10f), p.SurfaceAlt, p.Border, Ui.Sf(1f));

            int padX = Ui.S(14);
            int topY = marginY + Ui.S(8);
            int topHeight = Ui.S(22);
            int percentWidth = _hasPercent ? Ui.S(84) : 0;
            RectangleF headingRect = new RectangleF(
                marginX + padX,
                topY,
                Math.Max(0, cardWidth - 2 * padX - percentWidth - (_hasPercent ? Ui.S(8) : 0)),
                topHeight);
            Ui.DrawText(g, _heading, Ui.BodyStrong, p.Text, headingRect, StringAlignment.Near, StringAlignment.Center, true);
            if (_hasPercent)
            {
                RectangleF percentRect = new RectangleF(
                    marginX + cardWidth - padX - percentWidth,
                    topY,
                    percentWidth,
                    topHeight);
                Ui.DrawText(g, _percentText, Ui.Heading, p.Accent, percentRect, StringAlignment.Far, StringAlignment.Center, false);
            }

            int barHeight = Ui.S(16);
            RectangleF bar = new RectangleF(
                marginX + padX,
                marginY + Ui.S(38),
                Math.Max(1, cardWidth - 2 * padX),
                barHeight);
            float radius = barHeight / 2f;
            Ui.FillRounded(g, bar, radius, p.Track);
            if (_marquee)
            {
                float segment = bar.Width * 0.34f;
                float travel = bar.Width + segment;
                float phase = (Environment.TickCount % 1400) / 1400f;
                float x = bar.X - segment + travel * phase;
                Region oldClip = g.Clip;
                using (Region clip = new Region(Ui.RoundedRect(bar, radius)))
                {
                    g.Clip = clip;
                    Ui.FillRounded(g, new RectangleF(x, bar.Y, segment, bar.Height), radius, p.Accent);
                }
                g.Clip = oldClip;
            }
            else if (_value > 0.001)
            {
                float fillWidth = (float)(bar.Width * _value);
                if (fillWidth < bar.Height) fillWidth = Math.Min(bar.Width, bar.Height);
                Ui.FillRounded(g, new RectangleF(bar.X, bar.Y, fillWidth, bar.Height), radius, p.Accent);
            }
        }
    }
}
