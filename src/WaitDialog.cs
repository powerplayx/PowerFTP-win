using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PowerFTP
{
    /// <summary>
    /// Modal wait window that runs its work on a background thread and closes
    /// itself when the work finishes. The owner form stays disabled meanwhile.
    /// </summary>
    public sealed class WaitDialog<T> : ThemedForm
    {
        private readonly string _heading;
        private readonly string _message;
        private readonly Func<T> _work;
        private readonly ProgressBarEx _progress;
        private readonly Timer _timer;
        private readonly int _left;
        private readonly int _top;
        private readonly int _titleX;
        private readonly int _textWidth;
        private readonly int _titleTop;
        private readonly int _titleHeight;
        private readonly int _messageTop;
        private readonly int _messageHeight;
        private bool _working = true;

        public T Result { get; private set; }
        public Exception WorkError { get; private set; }

        public WaitDialog(string title, string message, Func<T> work)
        {
            if (work == null) throw new ArgumentNullException("work");
            _work = work;
            _heading = string.IsNullOrEmpty(title) ? "Please wait" : title;
            _message = message ?? "";

            Text = _heading;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ControlBox = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            UseWaitCursor = true;
            Ui.SetIcon(this);

            int width = Ui.S(460);
            _left = Ui.S(28);
            _top = Ui.S(26);
            int iconSize = Ui.S(44);
            _titleX = _left + iconSize + Ui.S(16);
            int rightPad = Ui.S(28);
            _textWidth = width - _titleX - rightPad;
            _titleTop = _top;
            _titleHeight = Math.Max(Ui.S(30), Ui.MeasureWrappedHeight(_heading, Ui.Title, _textWidth));
            _messageTop = _titleTop + _titleHeight + Ui.S(8);
            _messageHeight = Ui.MeasureWrappedHeight(_message, Ui.Body, _textWidth);
            int barTop = _messageTop + _messageHeight + Ui.S(24);
            int barHeight = Ui.S(12);
            int height = barTop + barHeight + Ui.S(28);
            ClientSize = new Size(width, height);

            _progress = new ProgressBarEx();
            _progress.BackColor = ThemeManager.Current.Window;
            _progress.Marquee = true;
            _progress.Location = new Point(_left, barTop);
            _progress.Size = new Size(width - 2 * _left, barHeight);
            Controls.Add(_progress);

            _timer = new Timer();
            _timer.Interval = 30;
            _timer.Tick += delegate { _progress.Animate(); };
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _timer.Start();
            try
            {
                Result = await Task.Run(_work);
            }
            catch (Exception ex)
            {
                WorkError = ex;
            }
            finally
            {
                _working = false;
                _timer.Stop();
                Close();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_working && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            base.OnFormClosed(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF circle = new RectangleF(_left, _top, Ui.S(44), Ui.S(44));
            using (SolidBrush brush = new SolidBrush(p.AccentSoft)) g.FillEllipse(brush, circle);
            float iconSize = Ui.Sf(24f);
            AppIcons.Draw(g, AppIcon.Refresh,
                new RectangleF(circle.X + (circle.Width - iconSize) / 2f, circle.Y + (circle.Height - iconSize) / 2f, iconSize, iconSize),
                p.Accent, 2f);

            Ui.DrawText(g, _heading, Ui.Title, p.Text,
                new RectangleF(_titleX, _titleTop, _textWidth, _titleHeight), StringAlignment.Near, StringAlignment.Near, false);
            if (_message.Length > 0)
            {
                Ui.DrawWrapped(g, _message, Ui.Body, p.TextSecondary,
                    new Rectangle(_titleX, _messageTop, _textWidth, _messageHeight + Ui.S(4)));
            }
        }
    }
}
