using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerFTP
{
    /// <summary>
    /// Touch-sized selection list used by the saved-site manager.
    /// </summary>
    public sealed class SiteListView : Control, IThemed
    {
        private readonly TouchScrollBar _scrollBar;
        private List<SiteProfile> _sites = new List<SiteProfile>();
        private string _selectedId = "";
        private string _currentSiteId = "";
        private string _connectedSiteId = "";
        private int _topRow;
        private int _hoverRow = -1;
        private bool _updatingScroll;

        public event EventHandler SelectionChanged;
        public event EventHandler Activated;

        public SiteListView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            BackColor = ThemeManager.Current.Window;
            Font = Ui.Body;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Saved sites";

            _scrollBar = new TouchScrollBar();
            _scrollBar.Visible = false;
            _scrollBar.BackColor = ThemeManager.Current.Input;
            _scrollBar.ValueChanged += delegate
            {
                if (_updatingScroll) return;
                _topRow = _scrollBar.Value;
                _hoverRow = -1;
                Invalidate();
            };
            Controls.Add(_scrollBar);
        }

        public SiteProfile SelectedSite
        {
            get
            {
                for (int i = 0; i < _sites.Count; i++)
                {
                    if (IsSameId(_sites[i].Id, _selectedId)) return _sites[i];
                }
                return null;
            }
        }

        public string SelectedId
        {
            get { return _selectedId ?? ""; }
        }

        public int SiteCount
        {
            get { return _sites.Count; }
        }

        public void ApplyTheme()
        {
            BackColor = ThemeManager.Current.Window;
            _scrollBar.BackColor = ThemeManager.Current.Input;
            _scrollBar.ApplyTheme();
            Invalidate();
        }

        public void SetSites(List<SiteProfile> sites, string currentSiteId, string connectedSiteId, string preferredSelectionId)
        {
            _sites = sites == null ? new List<SiteProfile>() : new List<SiteProfile>(sites);
            _currentSiteId = currentSiteId ?? "";
            _connectedSiteId = connectedSiteId ?? "";
            string wanted = preferredSelectionId;
            if (!ContainsId(wanted)) wanted = _selectedId;
            if (!ContainsId(wanted) && _sites.Count > 0) wanted = _sites[0].Id;
            _selectedId = ContainsId(wanted) ? wanted : "";
            _topRow = 0;
            _hoverRow = -1;
            SyncScrollBar();
            Invalidate();
            EventHandler handler = SelectionChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private bool ContainsId(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < _sites.Count; i++)
            {
                if (IsSameId(_sites[i].Id, id)) return true;
            }
            return false;
        }

        private static bool IsSameId(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private int RowHeight { get { return Ui.S(76); } }
        private int ScrollWidth { get { return Ui.S(26); } }

        private Rectangle CardRect
        {
            get { return new Rectangle(Ui.S(1), Ui.S(1), Math.Max(0, Width - Ui.S(2)), Math.Max(0, Height - Ui.S(2))); }
        }

        private int InnerTop { get { return CardRect.Top + Ui.S(4); } }
        private int InnerHeight { get { return Math.Max(0, CardRect.Height - Ui.S(8)); } }
        private int VisibleRows { get { return Math.Max(1, InnerHeight / RowHeight); } }
        private int MaxTopRow { get { return Math.Max(0, _sites.Count - VisibleRows); } }

        private int RowRight
        {
            get
            {
                int right = CardRect.Right - Ui.S(8);
                if (_scrollBar.Visible) right -= ScrollWidth + Ui.S(4);
                return right;
            }
        }

        private void SyncScrollBar()
        {
            if (_scrollBar == null) return;
            _updatingScroll = true;
            try
            {
                int maxTop = MaxTopRow;
                if (_topRow > maxTop) _topRow = maxTop;
                if (_topRow < 0) _topRow = 0;
                _scrollBar.Minimum = 0;
                _scrollBar.Maximum = maxTop;
                _scrollBar.LargeChange = VisibleRows;
                _scrollBar.Value = _topRow;
                _scrollBar.Visible = maxTop > 0;
                if (_scrollBar.Visible)
                {
                    _scrollBar.Bounds = new Rectangle(CardRect.Right - Ui.S(4) - ScrollWidth, CardRect.Top + Ui.S(6), ScrollWidth, Math.Max(10, CardRect.Height - Ui.S(12)));
                }
            }
            finally
            {
                _updatingScroll = false;
            }
        }

        private void EnsureRowVisible(int index)
        {
            int visible = VisibleRows;
            if (index < _topRow) _topRow = index;
            else if (index >= _topRow + visible) _topRow = index - visible + 1;
            if (_topRow < 0) _topRow = 0;
            if (_topRow > MaxTopRow) _topRow = MaxTopRow;
            _updatingScroll = true;
            try
            {
                if (_scrollBar.Visible) _scrollBar.Value = _topRow;
            }
            finally
            {
                _updatingScroll = false;
            }
        }

        private int RowAt(Point location)
        {
            if (_sites.Count == 0) return -1;
            if (location.Y < InnerTop || location.Y >= InnerTop + InnerHeight) return -1;
            int index = _topRow + (location.Y - InnerTop) / RowHeight;
            if (index < 0 || index >= _sites.Count) return -1;
            return index;
        }

        private void SelectIndex(int index)
        {
            if (index < 0 || index >= _sites.Count) return;
            string next = _sites[index].Id;
            if (IsSameId(next, _selectedId)) return;
            _selectedId = next;
            EnsureRowVisible(index);
            Invalidate();
            EventHandler handler = SelectionChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SyncScrollBar();
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Home || keyData == Keys.End || keyData == Keys.Enter || keyData == Keys.PageUp || keyData == Keys.PageDown) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_sites.Count == 0) return;
            int index = IndexOfSelected();
            if (e.KeyCode == Keys.Up) { e.Handled = true; SelectIndex(Math.Max(0, index - 1)); }
            else if (e.KeyCode == Keys.Down) { e.Handled = true; SelectIndex(Math.Min(_sites.Count - 1, index + 1)); }
            else if (e.KeyCode == Keys.Home) { e.Handled = true; SelectIndex(0); }
            else if (e.KeyCode == Keys.End) { e.Handled = true; SelectIndex(_sites.Count - 1); }
            else if (e.KeyCode == Keys.PageUp) { e.Handled = true; SelectIndex(Math.Max(0, index - Math.Max(1, VisibleRows - 1))); }
            else if (e.KeyCode == Keys.PageDown) { e.Handled = true; SelectIndex(Math.Min(_sites.Count - 1, index + Math.Max(1, VisibleRows - 1))); }
            else if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                EventHandler handler = Activated;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private int IndexOfSelected()
        {
            for (int i = 0; i < _sites.Count; i++)
            {
                if (IsSameId(_sites[i].Id, _selectedId)) return i;
            }
            return 0;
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

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int row = RowAt(e.Location);
            if (row != _hoverRow)
            {
                _hoverRow = row;
                Invalidate();
            }
            Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverRow != -1)
            {
                _hoverRow = -1;
                Invalidate();
            }
            Cursor = Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            int row = RowAt(e.Location);
            if (row < 0) return;
            SelectIndex(row);
            if (e.Clicks >= 2)
            {
                EventHandler handler = Activated;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int step = 2 * Math.Sign(e.Delta);
            if (step == 0) return;
            int next = _topRow - step;
            if (next < 0) next = 0;
            if (next > MaxTopRow) next = MaxTopRow;
            if (next == _topRow) return;
            _topRow = next;
            _updatingScroll = true;
            try
            {
                if (_scrollBar.Visible) _scrollBar.Value = _topRow;
            }
            finally
            {
                _updatingScroll = false;
            }
            _hoverRow = -1;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Rectangle card = CardRect;
            if (card.Width <= 2 || card.Height <= 2) return;
            float radius = Ui.Sf(12f);
            using (GraphicsPath cardPath = Ui.RoundedRect(card, radius))
            {
                using (SolidBrush fill = new SolidBrush(p.Input)) g.FillPath(fill, cardPath);
                GraphicsState state = g.Save();
                using (Region clip = new Region(cardPath))
                {
                    g.SetClip(clip, CombineMode.Replace);
                    if (_sites.Count == 0)
                    {
                        DrawEmpty(g, p, card);
                    }
                    else
                    {
                        for (int i = _topRow; i < _sites.Count; i++)
                        {
                            float y = InnerTop + (i - _topRow) * RowHeight;
                            if (y >= card.Bottom) break;
                            DrawRow(g, p, card, _sites[i], i, y);
                        }
                    }
                }
                g.Restore(state);
                using (Pen border = new Pen(Focused ? p.Accent : p.Border, Ui.Sf(Focused ? 1.7f : 1f)))
                {
                    g.DrawPath(border, cardPath);
                }
            }
        }

        private void DrawRow(Graphics g, ThemePalette p, Rectangle card, SiteProfile site, int index, float y)
        {
            int rowRight = RowRight;
            RectangleF rowRect = new RectangleF(card.X + Ui.S(4), y + Ui.S(2), Math.Max(0, rowRight - (card.X + Ui.S(4)) + Ui.S(4)), RowHeight - Ui.S(4));
            bool selected = IsSameId(site.Id, _selectedId);
            bool hover = index == _hoverRow;
            if (selected) Ui.FillRounded(g, rowRect, Ui.Sf(10f), p.Selection);
            else if (hover) Ui.FillRounded(g, rowRect, Ui.Sf(10f), p.Hover);

            bool connected = IsSameId(site.Id, _connectedSiteId);
            bool current = IsSameId(site.Id, _currentSiteId);
            string badge = connected ? "Connected" : (current ? "Current" : "");
            float badgeLeft = rowRect.Right - Ui.S(10);
            if (badge.Length > 0)
            {
                float textW = Ui.MeasureTextWidth(badge, Ui.Small);
                float badgeW = textW + (connected ? Ui.Sf(30f) : Ui.Sf(20f));
                RectangleF pill = new RectangleF(rowRect.Right - Ui.S(10) - badgeW, y + (RowHeight - Ui.Sf(24f)) / 2f, badgeW, Ui.Sf(24f));
                Color pillFill = connected ? p.AccentSoft : p.Button;
                Color pillBorder = connected ? p.AccentBorder : p.Border;
                Color pillText = connected ? p.Accent : p.TextSecondary;
                Ui.DrawRounded(g, pill, pill.Height / 2f, pillFill, pillBorder, Ui.Sf(1f));
                if (connected)
                {
                    using (SolidBrush dot = new SolidBrush(p.Accent))
                    {
                        g.FillEllipse(dot, pill.X + Ui.Sf(8f), pill.Y + (pill.Height - Ui.Sf(6f)) / 2f, Ui.Sf(6f), Ui.Sf(6f));
                    }
                }
                Ui.DrawText(g, badge, Ui.Small, pillText, new RectangleF(pill.X + (connected ? Ui.Sf(19f) : Ui.Sf(10f)), pill.Y, pill.Width - Ui.Sf(24f), pill.Height), StringAlignment.Near, StringAlignment.Center, false);
                badgeLeft = pill.X;
            }

            float iconCircle = Ui.Sf(38f);
            RectangleF circle = new RectangleF(card.X + Ui.Sf(16f), y + (RowHeight - iconCircle) / 2f, iconCircle, iconCircle);
            using (SolidBrush soft = new SolidBrush(p.AccentSoft)) g.FillEllipse(soft, circle);
            float icon = Ui.Sf(20f);
            AppIcons.Draw(g, AppIcon.Server, new RectangleF(circle.X + (circle.Width - icon) / 2f, circle.Y + (circle.Height - icon) / 2f, icon, icon), p.Accent, 1.8f);

            float textX = circle.Right + Ui.Sf(14f);
            float textRight = badgeLeft - Ui.Sf(10f);
            RectangleF nameRect = new RectangleF(textX, y + Ui.Sf(9f), Math.Max(10f, textRight - textX), Ui.Sf(26f));
            Ui.DrawText(g, site.Name, Ui.BodyStrong, p.Text, nameRect, StringAlignment.Near, StringAlignment.Center, true);
            string subtitle = site.ProtocolLabel + "  " + Ui.Dot + "  " + site.EndpointLabel + "  " + Ui.Dot + "  " + FtpClientService.NormalizeRemoteDirectory(site.RemotePath);
            RectangleF subRect = new RectangleF(textX, y + Ui.Sf(37f), Math.Max(10f, textRight - textX), Ui.Sf(24f));
            Ui.DrawText(g, subtitle, Ui.Small, p.TextSecondary, subRect, StringAlignment.Near, StringAlignment.Center, true);

            if (index < _sites.Count - 1)
            {
                using (Pen line = new Pen(Ui.WithAlpha(p.Border, 80), Ui.Sf(1f)))
                {
                    g.DrawLine(line, textX, y + RowHeight - 1, rowRight, y + RowHeight - 1);
                }
            }
        }

        private void DrawEmpty(Graphics g, ThemePalette p, Rectangle card)
        {
            int centerX = card.X + card.Width / 2;
            float circle = Ui.Sf(52f);
            float top = card.Y + Math.Max(Ui.S(20), (card.Height - circle - Ui.S(90f)) / 2f);
            RectangleF circleRect = new RectangleF(centerX - circle / 2f, top, circle, circle);
            using (SolidBrush soft = new SolidBrush(p.AccentSoft)) g.FillEllipse(soft, circleRect);
            float icon = Ui.Sf(24f);
            AppIcons.Draw(g, AppIcon.Server, new RectangleF(centerX - icon / 2f, top + (circle - icon) / 2f, icon, icon), p.Accent, 1.9f);
            Ui.DrawText(g, "No saved sites yet", Ui.Subheading, p.Text, new RectangleF(card.X + Ui.S(20), top + circle + Ui.S(14f), card.Width - Ui.S(40), Ui.S(28)), StringAlignment.Center, StringAlignment.Center, true);
            TextRenderer.DrawText(g, "Tap New site to add your first server. Saved sites keep their password encrypted for your Windows account.",
                Ui.Small, new Rectangle(card.X + Ui.S(30), (int)(top + circle + Ui.S(46f)), card.Width - Ui.S(60), (int)Ui.Sf(74f)), p.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}
