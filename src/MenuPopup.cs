using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerFTP
{
    public sealed class PopupMenuItem
    {
        public string Text = "";
        public string Subtitle = "";
        public AppIcon Icon = AppIcon.None;
        public bool IsDivider = false;
        public bool IsSelected = false;
        public bool IsDanger = false;
        public Action Action;
    }

    /// <summary>
    /// A dark/light themed replacement for ContextMenuStrip with large touch targets,
    /// optional subtitles and its own finger-sized scrollbar.
    /// </summary>
    public sealed class MenuPopup : Form, IThemed
    {
        public static int LastClosedTick = 0;

        private readonly List<PopupMenuItem> _items;
        private readonly int[] _rowHeights;
        private readonly int[] _rowTops;
        private readonly int _preferredWidth;
        private readonly TouchScrollBar _scrollBar;
        private readonly int _pad;
        private int _rowsHeight;
        private int _scrollY;
        private int _hoverIndex = -1;
        private int _contentWidth;
        private int _contentHeight;
        private int _viewportHeight;
        private bool _closed;

        public MenuPopup(List<PopupMenuItem> items, int width)
        {
            _items = items ?? new List<PopupMenuItem>();
            _preferredWidth = Ui.S(width);
            _pad = Ui.S(6);
            _rowHeights = new int[_items.Count];
            _rowTops = new int[_items.Count];
            int top = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                _rowTops[i] = top;
                int height;
                if (_items[i].IsDivider) height = Ui.S(11);
                else height = string.IsNullOrEmpty(_items[i].Subtitle) ? Ui.S(46) : Ui.S(58);
                _rowHeights[i] = height;
                top += height;
            }
            _rowsHeight = top;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = ThemeManager.Current.Surface;
            DoubleBuffered = true;
            Font = Ui.Body;
            Padding = Padding.Empty;

            _scrollBar = new TouchScrollBar();
            _scrollBar.Visible = false;
            _scrollBar.Width = Ui.S(24);
            _scrollBar.BackColor = ThemeManager.Current.Input;
            _scrollBar.ValueChanged += delegate
            {
                _scrollY = _scrollBar.Value;
                Invalidate();
            };
            Controls.Add(_scrollBar);

            int? initial = null;
            for (int i = 0; i < _items.Count; i++)
            {
                if (!_items[i].IsDivider && _items[i].IsSelected) { initial = i; break; }
            }
            if (initial == null)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    if (!_items[i].IsDivider) { initial = i; break; }
                }
            }
            _hoverIndex = initial ?? -1;
            Width = _preferredWidth;
            Height = Math.Min(_rowsHeight + 2 * _pad, Ui.S(260));
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        public void ApplyTheme()
        {
            BackColor = ThemeManager.Current.Surface;
            if (_scrollBar != null)
            {
                _scrollBar.BackColor = ThemeManager.Current.Input;
                _scrollBar.ApplyTheme();
            }
            Invalidate();
        }

        public void ShowFor(Control anchor)
        {
            if (anchor == null) return;
            Rectangle area = Screen.FromControl(anchor).WorkingArea;
            Point anchorLocation = anchor.PointToScreen(Point.Empty);
            ShowAtCore(anchor, area, new Rectangle(anchorLocation, anchor.Size));
        }

        public void ShowAt(Control anchor, Point screenPoint)
        {
            if (anchor == null) return;
            Rectangle area = Screen.FromPoint(screenPoint).WorkingArea;
            ShowAtCore(anchor, area, new Rectangle(screenPoint.X, screenPoint.Y, 1, 1));
        }

        private void ShowAtCore(Control anchor, Rectangle area, Rectangle reference)
        {
            int gap = Ui.S(6);
            int width = Math.Min(_preferredWidth, area.Width - Ui.S(16));
            int totalHeight = _rowsHeight + 2 * _pad;
            int below = area.Bottom - (reference.Bottom + gap) - Ui.S(8);
            int above = reference.Top - gap - area.Top - Ui.S(8);
            int height;
            int y;
            if (below >= Math.Min(totalHeight, Ui.S(240)))
            {
                height = Math.Min(totalHeight, below);
                y = reference.Bottom + gap;
            }
            else if (above >= Math.Min(totalHeight, Ui.S(160)))
            {
                height = Math.Min(totalHeight, above);
                y = reference.Top - gap - height;
            }
            else
            {
                height = Math.Min(totalHeight, Math.Max(Ui.S(140), area.Height - Ui.S(80)));
                y = Math.Min(reference.Bottom + gap, area.Bottom - height - Ui.S(8));
            }
            if (height < Ui.S(80)) height = Math.Min(area.Height, Ui.S(80));
            int x = reference.Left;
            if (x + width > area.Right - Ui.S(8)) x = area.Right - width - Ui.S(8);
            if (x < area.Left + Ui.S(8)) x = area.Left + Ui.S(8);

            Bounds = new Rectangle(x, y, width, height);
            _viewportHeight = Math.Max(1, height - 2 * _pad);
            bool needScroll = _rowsHeight > _viewportHeight;
            _scrollBar.Visible = needScroll;
            _contentWidth = width - 2 * _pad;
            _contentHeight = _viewportHeight;
            if (needScroll)
            {
                _scrollBar.Bounds = new Rectangle(width - _pad - Ui.S(24), _pad, Ui.S(24), _viewportHeight);
                _contentWidth = width - 2 * _pad - Ui.S(28);
                _scrollBar.Minimum = 0;
                _scrollBar.Maximum = _rowsHeight - _viewportHeight;
                _scrollBar.LargeChange = _viewportHeight;
                _scrollBar.Value = 0;
                _scrollY = 0;
            }
            else
            {
                _scrollY = 0;
            }
            ApplyRoundedRegion();

            Form owner = anchor.FindForm();
            if (owner != null) Show(owner);
            else Show();
            Activate();
            Focus();
            EnsureHoverVisible();
        }

        private void ApplyRoundedRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            using (GraphicsPath path = Ui.RoundedRect(new RectangleF(0, 0, Width, Height), Ui.Sf(12f)))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyRoundedRegion();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Focus();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            LastClosedTick = Environment.TickCount;
            _closed = true;
            base.OnFormClosed(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Enter || keyData == Keys.Escape) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_closed) return;
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                Close();
                return;
            }
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                ActivateIndex(_hoverIndex);
                return;
            }
            if (e.KeyCode == Keys.Up)
            {
                e.Handled = true;
                MoveHover(-1);
            }
            else if (e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                MoveHover(1);
            }
        }

        private void MoveHover(int direction)
        {
            if (_items.Count == 0) return;
            int index = _hoverIndex;
            for (int step = 0; step < _items.Count; step++)
            {
                index += direction;
                if (index < 0) index = _items.Count - 1;
                if (index >= _items.Count) index = 0;
                if (!_items[index].IsDivider)
                {
                    _hoverIndex = index;
                    EnsureHoverVisible();
                    Invalidate();
                    return;
                }
            }
        }

        private void EnsureHoverVisible()
        {
            if (_hoverIndex < 0 || _hoverIndex >= _items.Count) return;
            int top = _rowTops[_hoverIndex];
            int bottom = top + _rowHeights[_hoverIndex];
            int wanted = _scrollY;
            if (top < _scrollY) wanted = top;
            else if (bottom > _scrollY + _viewportHeight) wanted = bottom - _viewportHeight;
            wanted = Math.Max(0, Math.Min(Math.Max(0, _rowsHeight - _viewportHeight), wanted));
            if (wanted != _scrollY)
            {
                _scrollY = wanted;
                if (_scrollBar.Visible) _scrollBar.Value = wanted;
            }
        }

        private int ItemAt(Point location)
        {
            int y = location.Y - _pad + _scrollY;
            if (location.Y < _pad || location.Y > Height - _pad) return -1;
            for (int i = 0; i < _items.Count; i++)
            {
                if (y >= _rowTops[i] && y < _rowTops[i] + _rowHeights[i]) return _items[i].IsDivider ? -1 : i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = ItemAt(e.Location);
            if (index != _hoverIndex)
            {
                _hoverIndex = index;
                Invalidate();
            }
            Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int index = ItemAt(e.Location);
            if (index >= 0 && index < _items.Count)
            {
                _hoverIndex = index;
                Invalidate();
                ActivateIndex(index);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollBy(-Math.Sign(e.Delta) * Ui.S(56));
        }

        private void ScrollBy(int delta)
        {
            if (!_scrollBar.Visible) return;
            int next = _scrollY + delta;
            next = Math.Max(0, Math.Min(_rowsHeight - _viewportHeight, next));
            if (next == _scrollY) return;
            _scrollY = next;
            _scrollBar.Value = next;
            Invalidate();
        }

        private void ActivateIndex(int index)
        {
            if (index < 0 || index >= _items.Count) return;
            PopupMenuItem item = _items[index];
            if (item.IsDivider) return;
            Action action = item.Action;
            Close();
            if (action != null)
            {
                try { action(); } catch { }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (SolidBrush background = new SolidBrush(p.Surface))
            {
                g.FillRectangle(background, ClientRectangle);
            }
            using (Region oldClip = g.Clip)
            using (Region clip = new Region(new RectangleF(_pad, _pad, Width - 2 * _pad, Height - 2 * _pad)))
            {
                g.Clip = clip;
                for (int i = 0; i < _items.Count; i++)
                {
                    PopupMenuItem item = _items[i];
                    float y = _pad + _rowTops[i] - _scrollY;
                    if (y + _rowHeights[i] < _pad - 2 || y > Height - _pad + 2) continue;

                    if (item.IsDivider)
                    {
                        float lineY = y + _rowHeights[i] / 2f;
                        using (Pen pen = new Pen(p.Border, Ui.Sf(1f)))
                        {
                            g.DrawLine(pen, _pad + Ui.Sf(12f), lineY, Width - _pad - Ui.Sf(12f), lineY);
                        }
                        continue;
                    }

                    bool hovered = i == _hoverIndex;
                    bool selected = item.IsSelected;
                    RectangleF row = new RectangleF(_pad, y + Ui.Sf(1f), _contentWidth, _rowHeights[i] - Ui.Sf(2f));
                    if (hovered)
                    {
                        Ui.FillRounded(g, row, Ui.Sf(8f), p.MenuHover);
                    }

                    Color foreground = item.IsDanger ? p.Danger : (selected ? p.Accent : p.Text);
                    Color iconColor = item.IsDanger ? p.Danger : (selected ? p.Accent : p.TextSecondary);
                    float iconSize = Ui.Sf(18f);
                    float iconX = row.X + Ui.Sf(10f);
                    float titleX = iconX;
                    if (item.Icon != AppIcon.None)
                    {
                        AppIcons.Draw(g, item.Icon, new RectangleF(iconX, row.Y + (row.Height - iconSize) / 2f, iconSize, iconSize), iconColor, 1.9f);
                        titleX = iconX + iconSize + Ui.Sf(10f);
                    }
                    float checkReserve = selected ? Ui.Sf(28f) : 0f;
                    float textRight = row.Right - Ui.Sf(10f) - checkReserve;
                    if (!string.IsNullOrEmpty(item.Subtitle))
                    {
                        RectangleF titleRect = new RectangleF(titleX, row.Y + Ui.Sf(7f), Math.Max(10f, textRight - titleX), Ui.Sf(22f));
                        Ui.DrawText(g, item.Text, Ui.BodyStrong, foreground, titleRect, StringAlignment.Near, StringAlignment.Center, true);
                        RectangleF subtitleRect = new RectangleF(titleX, row.Y + Ui.Sf(27f), Math.Max(10f, textRight - titleX), Ui.Sf(20f));
                        Ui.DrawText(g, item.Subtitle, Ui.Small, p.TextMuted, subtitleRect, StringAlignment.Near, StringAlignment.Center, true);
                    }
                    else
                    {
                        RectangleF titleRect = new RectangleF(titleX, row.Y, Math.Max(10f, textRight - titleX), row.Height);
                        Ui.DrawText(g, item.Text, Ui.Body, foreground, titleRect, StringAlignment.Near, StringAlignment.Center, true);
                    }
                    if (selected)
                    {
                        float checkSize = Ui.Sf(17f);
                        AppIcons.Draw(g, AppIcon.Check, new RectangleF(row.Right - Ui.Sf(10f) - checkSize, row.Y + (row.Height - checkSize) / 2f, checkSize, checkSize), p.Accent, 2.1f);
                    }
                }
            }

            using (Pen border = new Pen(p.Border, Ui.Sf(1f)))
            using (GraphicsPath path = Ui.RoundedRect(new RectangleF(Ui.Sf(0.5f), Ui.Sf(0.5f), Width - Ui.Sf(1f), Height - Ui.Sf(1f)), Ui.Sf(12f)))
            {
                g.DrawPath(border, path);
            }
        }
    }
}
