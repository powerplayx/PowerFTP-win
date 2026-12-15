using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace PowerFTP
{
    public sealed class JobListView : Control, IThemed
    {
        private readonly TouchScrollBar _scrollBar;
        private List<TransferJob> _jobs = new List<TransferJob>();
        private int _selectedId = -1;
        private int _topRow;
        private int _hoverRow = -1;
        private bool _updatingScroll;

        public event EventHandler SelectionChanged;

        public JobListView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            BackColor = ThemeManager.Current.Window;
            Font = Ui.Body;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Transfer queue";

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

        public int JobCount { get { return _jobs.Count; } }

        public TransferJob SelectedJob
        {
            get
            {
                for (int i = 0; i < _jobs.Count; i++)
                {
                    if (_jobs[i].Id == _selectedId) return _jobs[i];
                }
                return null;
            }
        }

        public event EventHandler Activated;

        public void ApplyTheme()
        {
            BackColor = ThemeManager.Current.Window;
            _scrollBar.BackColor = ThemeManager.Current.Input;
            _scrollBar.ApplyTheme();
            Invalidate();
        }

        public void SetJobs(List<TransferJob> jobs)
        {
            _jobs = jobs == null ? new List<TransferJob>() : jobs;
            int previous = _selectedId;
            bool stillThere = false;
            for (int i = 0; i < _jobs.Count; i++)
            {
                if (_jobs[i].Id == previous) { stillThere = true; break; }
            }
            if (!stillThere)
            {
                _selectedId = -1;
                for (int i = 0; i < _jobs.Count; i++)
                {
                    if (_jobs[i].Status == TransferStatus.Running) { _selectedId = _jobs[i].Id; break; }
                }
                if (_selectedId < 0 && _jobs.Count > 0) _selectedId = _jobs[_jobs.Count - 1].Id;
            }
            if (_jobs.Count == 0) _selectedId = -1;
            _hoverRow = -1;
            SyncScrollBar();
            Invalidate();
            if (!stillThere)
            {
                EventHandler handler = SelectionChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private int RowHeight { get { return Ui.S(68); } }
        private int ScrollWidth { get { return Ui.S(26); } }
        private Rectangle CardRect { get { return new Rectangle(Ui.S(1), Ui.S(1), Math.Max(0, Width - Ui.S(2)), Math.Max(0, Height - Ui.S(2))); } }
        private int InnerTop { get { return CardRect.Top + Ui.S(4); } }
        private int InnerHeight { get { return Math.Max(0, CardRect.Height - Ui.S(8)); } }
        private int VisibleRows { get { return Math.Max(1, InnerHeight / RowHeight); } }
        private int MaxTopRow { get { return Math.Max(0, _jobs.Count - VisibleRows); } }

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
            if (_jobs.Count == 0) return -1;
            if (location.Y < InnerTop || location.Y >= InnerTop + InnerHeight) return -1;
            int index = _topRow + (location.Y - InnerTop) / RowHeight;
            if (index < 0 || index >= _jobs.Count) return -1;
            return index;
        }

        private int IndexOfSelected()
        {
            for (int i = 0; i < _jobs.Count; i++)
            {
                if (_jobs[i].Id == _selectedId) return i;
            }
            return -1;
        }

        private void SelectIndex(int index)
        {
            if (index < 0 || index >= _jobs.Count) return;
            int next = _jobs[index].Id;
            if (next == _selectedId) return;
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
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Home || keyData == Keys.End || keyData == Keys.Enter) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_jobs.Count == 0) return;
            int index = IndexOfSelected();
            if (e.KeyCode == Keys.Up) { e.Handled = true; SelectIndex(Math.Max(0, index - 1)); }
            else if (e.KeyCode == Keys.Down) { e.Handled = true; SelectIndex(Math.Min(_jobs.Count - 1, index + 1)); }
            else if (e.KeyCode == Keys.Home) { e.Handled = true; SelectIndex(0); }
            else if (e.KeyCode == Keys.End) { e.Handled = true; SelectIndex(_jobs.Count - 1); }
            else if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                EventHandler handler = Activated;
                if (handler != null) handler(this, EventArgs.Empty);
            }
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
            _hoverRow = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            int row = RowAt(e.Location);
            if (row >= 0) SelectIndex(row);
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
            using (GraphicsPath path = Ui.RoundedRect(card, radius))
            {
                using (SolidBrush fill = new SolidBrush(p.Input)) g.FillPath(fill, path);
                GraphicsState state = g.Save();
                using (Region clip = new Region(path))
                {
                    g.SetClip(clip, CombineMode.Replace);
                    if (_jobs.Count == 0)
                    {
                        DrawEmpty(g, p, card);
                    }
                    else
                    {
                        for (int i = _topRow; i < _jobs.Count; i++)
                        {
                            float y = InnerTop + (i - _topRow) * RowHeight;
                            if (y >= card.Bottom) break;
                            DrawRow(g, p, card, _jobs[i], i, y);
                        }
                    }
                }
                g.Restore(state);
                using (Pen border = new Pen(Focused ? p.Accent : p.Border, Ui.Sf(Focused ? 1.7f : 1f)))
                {
                    g.DrawPath(border, path);
                }
            }
        }

        private void DrawRow(Graphics g, ThemePalette p, Rectangle card, TransferJob job, int index, float y)
        {
            RectangleF rowRect = new RectangleF(card.X + Ui.S(4), y + Ui.S(2), Math.Max(0, RowRight - (card.X + Ui.S(4)) + Ui.S(4)), RowHeight - Ui.S(4));
            bool selected = job.Id == _selectedId;
            if (selected) Ui.FillRounded(g, rowRect, Ui.Sf(10f), p.Selection);
            else if (index == _hoverRow) Ui.FillRounded(g, rowRect, Ui.Sf(10f), p.Hover);

            Color tint = job.IsUpload ? p.Accent : p.Success;
            Color soft = job.IsUpload ? p.AccentSoft : p.SuccessSoft;
            float circle = Ui.Sf(38f);
            RectangleF iconCircle = new RectangleF(card.X + Ui.Sf(16f), y + (RowHeight - circle) / 2f, circle, circle);
            using (SolidBrush brush = new SolidBrush(soft)) g.FillEllipse(brush, iconCircle);
            float icon = Ui.Sf(20f);
            AppIcons.Draw(g, job.IsUpload ? AppIcon.ArrowRight : AppIcon.ArrowLeft,
                new RectangleF(iconCircle.X + (circle - icon) / 2f, iconCircle.Y + (circle - icon) / 2f, icon, icon), tint, 2.1f);

            float textX = iconCircle.Right + Ui.Sf(14f);
            float right = RowRight - Ui.Sf(12f);
            float textRight = right - Ui.S(108f);

            Ui.DrawText(g, job.DisplayName, Ui.BodyStrong, p.Text, new RectangleF(textX, y + Ui.S(9f), Math.Max(10f, textRight - textX), Ui.S(25f)), StringAlignment.Near, StringAlignment.Center, true);

            string statusText;
            Color statusColor;
            if (job.Status == TransferStatus.Running)
            {
                if (job.IsDirectory && job.FilesTotal > 0)
                {
                    statusText = job.FilesDone.ToString(CultureInfo.InvariantCulture) + "/" + job.FilesTotal.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    statusText = (!job.IsDirectory && job.TotalBytes > 0)
                        ? (Math.Min(100, (int)(job.BytesDone * 100L / job.TotalBytes))).ToString(CultureInfo.InvariantCulture) + "%"
                        : "Working...";
                }
                statusColor = p.Accent;
            }
            else if (job.Status == TransferStatus.Completed) { statusText = "Completed"; statusColor = p.Success; }
            else if (job.Status == TransferStatus.Failed) { statusText = "Failed"; statusColor = p.Danger; }
            else if (job.Status == TransferStatus.Canceled) { statusText = "Canceled"; statusColor = p.TextSecondary; }
            else { statusText = "Queued"; statusColor = p.TextSecondary; }
            Ui.DrawText(g, statusText, Ui.SmallStrong, statusColor, new RectangleF(textRight, y + Ui.S(9f), Math.Max(10f, right - textRight), Ui.S(25f)), StringAlignment.Far, StringAlignment.Center, true);

            // Second line: progress bar for active/completed files, otherwise a path or error.
            float lineY = y + Ui.S(43f);
            float barHeight = Ui.Sf(7f);
            if (job.Status == TransferStatus.Running)
            {
                if (!job.IsDirectory && job.TotalBytes > 0)
                {
                    double fraction = Math.Max(0.0, Math.Min(1.0, job.BytesDone / (double)job.TotalBytes));
                    DrawProgressBar(g, p, new RectangleF(textX, lineY, Math.Max(10f, right - textX), barHeight), fraction, p.Accent, false, job);
                }
                else if (job.IsDirectory && job.FilesTotal > 0)
                {
                    double fraction = Math.Max(0.0, Math.Min(1.0, job.FilesDone / (double)job.FilesTotal));
                    DrawProgressBar(g, p, new RectangleF(textX, lineY, Math.Max(10f, right - textX), barHeight), fraction, p.Accent, false, job);
                }
                else
                {
                    DrawProgressBar(g, p, new RectangleF(textX, lineY, Math.Max(10f, right - textX), barHeight), 0, p.Accent, true, job);
                }
            }
            else if (job.Status == TransferStatus.Completed)
            {
                if (!job.IsDirectory && job.TotalBytes > 0)
                {
                    DrawProgressBar(g, p, new RectangleF(textX, lineY, Math.Max(10f, right - textX), barHeight), 1.0, p.Success, false, job);
                }
                else
                {
                    Ui.DrawText(g, "Finished", Ui.Small, p.TextSecondary, new RectangleF(textX, y + Ui.S(37f), Math.Max(10f, right - textX), Ui.S(22f)), StringAlignment.Near, StringAlignment.Center, true);
                }
            }
            else if (job.Status == TransferStatus.Failed)
            {
                Ui.DrawText(g, string.IsNullOrEmpty(job.Error) ? "Transfer failed." : job.Error, Ui.Small, p.Danger, new RectangleF(textX, y + Ui.S(37f), Math.Max(10f, right - textX), Ui.S(22f)), StringAlignment.Near, StringAlignment.Center, true);
            }
            else if (job.Status == TransferStatus.Canceled)
            {
                Ui.DrawText(g, "Canceled", Ui.Small, p.TextSecondary, new RectangleF(textX, y + Ui.S(37f), Math.Max(10f, right - textX), Ui.S(22f)), StringAlignment.Near, StringAlignment.Center, true);
            }
            else
            {
                Ui.DrawText(g, "Waiting in queue", Ui.Small, p.TextSecondary, new RectangleF(textX, y + Ui.S(37f), Math.Max(10f, right - textX), Ui.S(22f)), StringAlignment.Near, StringAlignment.Center, true);
            }

            if (index < _jobs.Count - 1)
            {
                using (Pen line = new Pen(Ui.WithAlpha(p.Border, 80), Ui.Sf(1f)))
                {
                    g.DrawLine(line, textX, y + RowHeight - 1, right, y + RowHeight - 1);
                }
            }
        }

        private void DrawProgressBar(Graphics g, ThemePalette p, RectangleF rect, double fraction, Color color, bool marquee, TransferJob job)
        {
            float radius = rect.Height / 2f;
            Ui.FillRounded(g, rect, radius, p.Track);
            if (marquee)
            {
                float segment = rect.Width * 0.34f;
                float phase = (Environment.TickCount % 1500) / 1500f;
                float x = rect.X - segment + (rect.Width + segment) * phase;
                Region old = g.Clip;
                using (Region clip = new Region(Ui.RoundedRect(rect, radius)))
                {
                    g.Clip = clip;
                    Ui.FillRounded(g, new RectangleF(x, rect.Y, segment, rect.Height), radius, color);
                }
                g.Clip = old;
                old.Dispose();
            }
            else
            {
                float width = (float)(rect.Width * Math.Max(0.0, Math.Min(1.0, fraction)));
                if (width > 0.5f)
                {
                    if (width < rect.Height) width = Math.Min(rect.Width, rect.Height);
                    Ui.FillRounded(g, new RectangleF(rect.X, rect.Y, width, rect.Height), radius, color);
                }
            }
        }

        private void DrawEmpty(Graphics g, ThemePalette p, Rectangle card)
        {
            int centerX = card.X + card.Width / 2;
            float circle = Ui.Sf(52f);
            float top = card.Y + Math.Max(Ui.S(20), (card.Height - circle - Ui.S(72f)) / 2f);
            RectangleF circleRect = new RectangleF(centerX - circle / 2f, top, circle, circle);
            using (SolidBrush soft = new SolidBrush(p.AccentSoft)) g.FillEllipse(soft, circleRect);
            float icon = Ui.Sf(24f);
            AppIcons.Draw(g, AppIcon.Queue, new RectangleF(centerX - icon / 2f, top + (circle - icon) / 2f, icon, icon), p.Accent, 1.9f);
            Ui.DrawText(g, "No transfers yet", Ui.Subheading, p.Text, new RectangleF(card.X + Ui.S(20), top + circle + Ui.S(12f), card.Width - Ui.S(40), Ui.S(26)), StringAlignment.Center, StringAlignment.Center, true);
            TextRenderer.DrawText(g, "Uploads and downloads you start will appear here.", Ui.Small,
                new Rectangle(card.X + Ui.S(30), (int)(top + circle + Ui.S(40f)), card.Width - Ui.S(60), (int)Ui.Sf(44f)), p.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    public sealed class TransferQueueForm : ThemedForm
    {
        private readonly TransferQueue _queue;
        private readonly JobListView _list;
        private readonly FlatButton _cancelCurrent;
        private readonly FlatButton _retryFailed;
        private readonly FlatButton _clearFinished;
        private readonly FlatButton _closeButton;
        private readonly Timer _timer;
        private readonly int _padX;
        private readonly int _headerHeight;
        private readonly int _detailHeight;
        private readonly int _footerHeight;

        public TransferQueueForm(TransferQueue queue)
        {
            _queue = queue;
            Text = "Transfers";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Ui.SetIcon(this);

            _padX = Ui.S(28);
            _headerHeight = Ui.S(92);
            _detailHeight = Ui.S(62);
            _footerHeight = Ui.S(74);

            _list = new JobListView();
            _list.BackColor = ThemeManager.Current.Window;
            _list.SelectionChanged += delegate { Invalidate(); };
            Controls.Add(_list);

            _cancelCurrent = MakeButton("Cancel current", AppIcon.Cancel, ButtonStyle.Secondary);
            _cancelCurrent.Click += delegate
            {
                _queue.CancelCurrent();
                RefreshFromQueue();
            };
            Controls.Add(_cancelCurrent);

            _retryFailed = MakeButton("Retry failed", AppIcon.Refresh, ButtonStyle.Secondary);
            _retryFailed.Click += delegate
            {
                _queue.RetryFailed();
                RefreshFromQueue();
            };
            Controls.Add(_retryFailed);

            _clearFinished = MakeButton("Clear finished", AppIcon.Trash, ButtonStyle.Ghost);
            _clearFinished.Click += delegate
            {
                _queue.ClearFinished();
                RefreshFromQueue();
            };
            Controls.Add(_clearFinished);

            _closeButton = MakeButton("Close", AppIcon.None, ButtonStyle.Primary);
            _closeButton.Click += delegate { Close(); };
            Controls.Add(_closeButton);

            _timer = new Timer();
            _timer.Interval = 200;
            _timer.Tick += delegate { RefreshFromQueue(); };

            ClientSize = new Size(Ui.S(840), Ui.S(660));
            RefreshFromQueue();
        }

        private FlatButton MakeButton(string text, AppIcon icon, ButtonStyle style)
        {
            FlatButton button = new FlatButton();
            button.Text = text;
            button.Icon = icon;
            button.Style = style;
            button.Height = Ui.S(46);
            button.Width = Math.Max(Ui.S(96), Ui.MeasureTextWidth(text, Ui.ButtonFont) + Ui.S(74));
            button.BackColor = ThemeManager.Current.Window;
            return button;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                Rectangle area = Screen.FromControl(Owner ?? this).WorkingArea;
                int maxHeight = area.Height - Ui.S(30);
                if (Height > maxHeight) Height = Math.Max(Ui.S(420), maxHeight);
            }
            catch
            {
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _timer.Start();
            _list.Focus();
            RefreshFromQueue();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            base.OnFormClosed(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_list == null || _cancelCurrent == null || _retryFailed == null || _clearFinished == null || _closeButton == null) return;
            int footerY = Math.Max(0, ClientSize.Height - _footerHeight);
            int buttonsY = footerY + Math.Max(0, (_footerHeight - Ui.S(46)) / 2);
            int detailTop = footerY - _detailHeight;
            _list.SetBounds(_padX, _headerHeight, Math.Max(0, ClientSize.Width - 2 * _padX), Math.Max(0, detailTop - Ui.S(8) - _headerHeight));

            int right = ClientSize.Width - _padX;
            _closeButton.Location = new Point(right - _closeButton.Width, buttonsY);
            _clearFinished.Location = new Point(_closeButton.Left - Ui.S(8) - _clearFinished.Width, buttonsY);
            _retryFailed.Location = new Point(_clearFinished.Left - Ui.S(8) - _retryFailed.Width, buttonsY);
            _cancelCurrent.Location = new Point(_retryFailed.Left - Ui.S(8) - _cancelCurrent.Width, buttonsY);
        }

        private void RefreshFromQueue()
        {
            if (IsDisposed) return;
            List<TransferJob> snapshot = _queue.GetSnapshot();
            _list.SetJobs(snapshot);
            bool running = false;
            bool failed = false;
            bool finished = false;
            for (int i = 0; i < snapshot.Count; i++)
            {
                TransferJob job = snapshot[i];
                if (job.Status == TransferStatus.Running) running = true;
                if (job.Status == TransferStatus.Failed) failed = true;
                if (job.Status == TransferStatus.Completed || job.Status == TransferStatus.Failed || job.Status == TransferStatus.Canceled) finished = true;
            }
            _cancelCurrent.Enabled = running;
            _retryFailed.Enabled = failed;
            _clearFinished.Enabled = finished;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Ui.DrawText(g, "Transfers", Ui.DialogTitle, p.Text, new RectangleF(_padX, Ui.S(20), ClientSize.Width - 2 * _padX, Ui.S(38)), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawWrapped(g, "Up to two files transfer at once. Select a transfer to inspect its paths and any error.",
                Ui.Body, p.TextSecondary, new Rectangle(_padX, Ui.S(62), ClientSize.Width - 2 * _padX, Ui.S(26)));

            TransferJob job = _list.SelectedJob;
            int detailTop = ClientSize.Height - _footerHeight - _detailHeight;
            int lineHeight = Ui.S(19);
            if (job == null)
            {
                Ui.DrawText(g, "No transfer selected.", Ui.Small, p.TextMuted, new RectangleF(_padX, detailTop, ClientSize.Width - 2 * _padX, Ui.S(30)), StringAlignment.Near, StringAlignment.Center, true);
                return;
            }
            Ui.DrawText(g, "Local:  " + job.LocalPath, Ui.Small, p.TextSecondary, new RectangleF(_padX, detailTop, ClientSize.Width - 2 * _padX, lineHeight), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawText(g, "Remote: " + job.RemotePath, Ui.Small, p.TextSecondary, new RectangleF(_padX, detailTop + lineHeight, ClientSize.Width - 2 * _padX, lineHeight), StringAlignment.Near, StringAlignment.Center, true);
            if (!string.IsNullOrEmpty(job.Error))
            {
                Ui.DrawText(g, "Error: " + job.Error, Ui.Small, p.Danger, new RectangleF(_padX, detailTop + 2 * lineHeight, ClientSize.Width - 2 * _padX, lineHeight), StringAlignment.Near, StringAlignment.Center, true);
            }
            else if (!string.IsNullOrEmpty(job.CurrentItem) && job.Status == TransferStatus.Running)
            {
                Ui.DrawText(g, "Current: " + job.CurrentItem, Ui.Small, p.TextMuted, new RectangleF(_padX, detailTop + 2 * lineHeight, ClientSize.Width - 2 * _padX, lineHeight), StringAlignment.Near, StringAlignment.Center, true);
            }
        }
    }
}
