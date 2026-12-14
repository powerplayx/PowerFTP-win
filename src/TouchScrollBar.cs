using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerFTP
{
    /// <summary>
    /// A finger-sized vertical scrollbar used by the custom lists and popup menus.
    /// Values are expressed in whatever unit the owner uses (rows or pixels).
    /// </summary>
    public sealed class TouchScrollBar : Control, IThemed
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

        public TouchScrollBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Width = Ui.S(28);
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
                int size = Math.Min(Ui.S(28), Height / 4);
                if (size < Ui.S(12)) size = Math.Min(Ui.S(12), Math.Max(1, Height / 2));
                return size;
            }
        }

        private RectangleF ThumbRect
        {
            get
            {
                int arrow = ArrowSize;
                float trackTop = arrow;
                float trackHeight = Math.Max(1, Height - 2 * arrow);
                int range = _maximum - _minimum;
                float thumbHeight = trackHeight;
                if (range > 0)
                {
                    double ratio = Math.Max(1, _largeChange) / (double)(range + Math.Max(1, _largeChange));
                    thumbHeight = (float)Math.Round(trackHeight * ratio);
                    float minimumThumb = Ui.Sf(34f);
                    if (thumbHeight < minimumThumb) thumbHeight = minimumThumb;
                    if (thumbHeight > trackHeight) thumbHeight = trackHeight;
                }
                float thumbY = trackTop;
                if (range > 0)
                {
                    double fraction = (_value - _minimum) / (double)range;
                    thumbY = trackTop + (trackHeight - thumbHeight) * (float)fraction;
                }
                return new RectangleF(Ui.Sf(5f), thumbY, Math.Max(1f, Width - Ui.Sf(10f)), thumbHeight);
            }
        }

        private int HitPart(Point location)
        {
            int arrow = ArrowSize;
            if (location.Y < arrow) return 0;
            if (location.Y >= Height - arrow) return 1;
            if (ThumbRect.Contains(location)) return 2;
            return 3;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                int arrow = ArrowSize;
                float trackHeight = Math.Max(1, Height - 2 * arrow);
                float thumbHeight = ThumbRect.Height;
                float top = e.Y - _dragOffset;
                float maxTop = arrow + trackHeight - thumbHeight;
                if (top < arrow) top = arrow;
                if (top > maxTop) top = maxTop;
                int range = _maximum - _minimum;
                if (range > 0 && trackHeight > thumbHeight)
                {
                    double fraction = (top - arrow) / (trackHeight - thumbHeight);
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
                ApplyUserValue(_value - 1);
            }
            else if (_hotPart == 1)
            {
                ApplyUserValue(_value + 1);
            }
            else if (_hotPart == 2)
            {
                _dragging = true;
                _dragOffset = e.Y - (int)ThumbRect.Y;
                Capture = true;
            }
            else
            {
                RectangleF thumb = ThumbRect;
                int page = Math.Max(1, _largeChange - 1);
                if (e.Y < thumb.Y) ApplyUserValue(_value - page);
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
            int step = Math.Max(1, Math.Min(3, _largeChange / 3));
            ApplyUserValue(_value - Math.Sign(e.Delta) * step);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int arrow = ArrowSize;

            float upAlpha = _value > _minimum ? 1f : 0.35f;
            float downAlpha = _value < _maximum ? 1f : 0.35f;
            DrawArrow(g, new RectangleF(0, 0, Width, arrow), true, Ui.WithAlpha(_hoverPart == 0 ? p.Accent : p.TextSecondary, (int)(255 * upAlpha)));
            DrawArrow(g, new RectangleF(0, Height - arrow, Width, arrow), false, Ui.WithAlpha(_hoverPart == 1 ? p.Accent : p.TextSecondary, (int)(255 * downAlpha)));

            RectangleF thumb = ThumbRect;
            Color thumbColor = _hotPart == 2 || _dragging ? p.Accent : (_hoverPart == 2 ? p.BorderStrong : p.BorderStrong);
            if (_maximum > _minimum)
            {
                Ui.FillRounded(g, thumb, Math.Min(thumb.Width, thumb.Height) / 2f, thumbColor);
            }
        }

        private void DrawArrow(Graphics g, RectangleF bounds, bool up, Color color)
        {
            float cx = bounds.X + bounds.Width / 2f;
            float cy = bounds.Y + bounds.Height / 2f;
            float w = Ui.Sf(5f);
            float h = Ui.Sf(3f);
            PointF[] points;
            if (up)
            {
                points = new PointF[] { new PointF(cx, cy - h), new PointF(cx + w, cy + h), new PointF(cx - w, cy + h) };
            }
            else
            {
                points = new PointF[] { new PointF(cx, cy + h), new PointF(cx + w, cy - h), new PointF(cx - w, cy - h) };
            }
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPolygon(brush, points);
            }
        }
    }
}
