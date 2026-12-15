using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerFTP
{
    /// <summary>
    /// Touch-friendly horizontal scroll bar with a draggable thumb, arrow
    /// buttons and page clicks. Mirrors TouchScrollBar's styling.
    /// </summary>
    public sealed class HorizontalScrollBarEx : Control, IThemed
    {
        private int _minimum;
        private int _maximum;
        private int _value;
        private int _largeChange = 1;
        private bool _dragging;
        private int _dragOffset;
        private int _hoverPart = -1;
        private int _hotPart = -1;

        public event EventHandler ValueChanged;

        public HorizontalScrollBarEx()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Height = Ui.S(24);
            BackColor = ThemeManager.Current.Input;
        }

        public int Minimum
        {
            get { return _minimum; }
            set { _minimum = value; Invalidate(); }
        }

        public int Maximum
        {
            get { return _maximum; }
            set { _maximum = value; Invalidate(); }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int next = Clamp(value);
                if (next == _value) return;
                _value = next;
                Invalidate();
            }
        }

        public int LargeChange
        {
            get { return _largeChange; }
            set
            {
                _largeChange = Math.Max(1, value);
                Invalidate();
            }
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        private int Clamp(int value)
        {
            if (value < _minimum) return _minimum;
            if (value > _maximum) return _maximum;
            return value;
        }

        private void ApplyUserValue(int value)
        {
            int next = Clamp(value);
            if (next == _value) return;
            _value = next;
            Invalidate();
            EventHandler handler = ValueChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private int ArrowSize
        {
            get
            {
                int size = Math.Min(Ui.S(28), Width / 4);
                if (size < Ui.S(12)) size = Math.Min(Ui.S(12), Math.Max(1, Width / 2));
                return size;
            }
        }

        private RectangleF ThumbRect
        {
            get
            {
                int arrow = ArrowSize;
                float trackLeft = arrow;
                float trackWidth = Math.Max(1, Width - 2 * arrow);
                int range = _maximum - _minimum;
                float thumbWidth = trackWidth;
                if (range > 0)
                {
                    double ratio = Math.Max(1, _largeChange) / (double)(range + Math.Max(1, _largeChange));
                    thumbWidth = (float)Math.Round(trackWidth * ratio);
                    float minimumThumb = Ui.Sf(34f);
                    if (thumbWidth < minimumThumb) thumbWidth = minimumThumb;
                    if (thumbWidth > trackWidth) thumbWidth = trackWidth;
                }
                float thumbX = trackLeft;
                if (range > 0)
                {
                    double fraction = (_value - _minimum) / (double)range;
                    thumbX = trackLeft + (trackWidth - thumbWidth) * (float)fraction;
                }
                return new RectangleF(thumbX, Ui.Sf(5f), thumbWidth, Math.Max(1f, Height - Ui.Sf(10f)));
            }
        }

        private int HitPart(Point location)
        {
            int arrow = ArrowSize;
            if (location.X < arrow) return 0;
            if (location.X >= Width - arrow) return 1;
            if (ThumbRect.Contains(location)) return 2;
            return 3;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                int arrow = ArrowSize;
                float trackWidth = Math.Max(1, Width - 2 * arrow);
                float thumbWidth = ThumbRect.Width;
                float left = e.X - _dragOffset;
                float maxLeft = arrow + trackWidth - thumbWidth;
                if (left < arrow) left = arrow;
                if (left > maxLeft) left = maxLeft;
                int range = _maximum - _minimum;
                if (range > 0 && trackWidth > thumbWidth)
                {
                    double fraction = (left - arrow) / (trackWidth - thumbWidth);
                    ApplyUserValue(_minimum + (int)Math.Round(fraction * range));
                }
                return;
            }
            int part = HitPart(e.Location);
            if (part == 3) part = -1;
            if (part != _hoverPart)
            {
                _hoverPart = part;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverPart != -1)
            {
                _hoverPart = -1;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            _hotPart = HitPart(e.Location);
            if (_hotPart == 0)
            {
                ApplyUserValue(_value - Ui.S(24));
            }
            else if (_hotPart == 1)
            {
                ApplyUserValue(_value + Ui.S(24));
            }
            else if (_hotPart == 2)
            {
                _dragging = true;
                _dragOffset = e.X - (int)ThumbRect.X;
                Capture = true;
            }
            else
            {
                RectangleF thumb = ThumbRect;
                int page = Math.Max(1, _largeChange - 1);
                if (e.X < thumb.X) ApplyUserValue(_value - page);
                else ApplyUserValue(_value + page);
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
            }
            _hotPart = -1;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int step = Math.Max(1, _largeChange / 10);
            ApplyUserValue(_value - Math.Sign(e.Delta) * step);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int arrow = ArrowSize;

            float leftAlpha = _value > _minimum ? 1f : 0.35f;
            float rightAlpha = _value < _maximum ? 1f : 0.35f;
            DrawArrow(g, new RectangleF(0, 0, arrow, Height), true, Ui.WithAlpha(_hoverPart == 0 ? p.Accent : p.TextSecondary, (int)(255 * leftAlpha)));
            DrawArrow(g, new RectangleF(Width - arrow, 0, arrow, Height), false, Ui.WithAlpha(_hoverPart == 1 ? p.Accent : p.TextSecondary, (int)(255 * rightAlpha)));

            RectangleF thumb = ThumbRect;
            Color thumbColor = _hotPart == 2 || _dragging ? p.Accent : (_hoverPart == 2 ? p.BorderStrong : p.BorderStrong);
            if (_maximum > _minimum)
            {
                Ui.FillRounded(g, thumb, Math.Min(thumb.Width, thumb.Height) / 2f, thumbColor);
            }
        }

        private void DrawArrow(Graphics g, RectangleF bounds, bool left, Color color)
        {
            float cx = bounds.X + bounds.Width / 2f;
            float cy = bounds.Y + bounds.Height / 2f;
            float w = Ui.Sf(5f);
            float h = Ui.Sf(3f);
            PointF[] points;
            if (left)
            {
                points = new PointF[] { new PointF(cx - h, cy), new PointF(cx + h, cy - w), new PointF(cx + h, cy + w) };
            }
            else
            {
                points = new PointF[] { new PointF(cx + h, cy), new PointF(cx - h, cy + w), new PointF(cx - h, cy - w) };
            }
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPolygon(brush, points);
            }
        }
    }
}
