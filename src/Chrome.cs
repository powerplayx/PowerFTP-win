using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerFTP
{
    public sealed class HeaderBar : Panel, IThemed
    {
        private readonly FlatButton _sitePicker;
        private readonly FlatButton _connectButton;
        private readonly FlatButton _sitesButton;
        private readonly FlatButton _exportButton;
        private readonly CheckBoxEx _showHiddenCheck;
        private readonly FlatButton _remoteToggle;
        private readonly ThemeToggle _themeToggle;
        private bool _connected;
        private bool _connecting;
        private bool _hasSites;

        public event EventHandler SitePickerClicked;
        public event EventHandler ConnectClicked;
        public event EventHandler ManageSitesClicked;
        public event EventHandler ExportClicked;
        public event EventHandler RemoteToggleClicked;
        public event EventHandler ThemeChanged;
        public event EventHandler ShowHiddenChanged;

        public HeaderBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            BackColor = ThemeManager.Current.Window;

            _sitePicker = new FlatButton();
            _sitePicker.Style = ButtonStyle.Secondary;
            _sitePicker.Text = "Add a site";
            _sitePicker.Icon = AppIcon.ChevronDown;
            _sitePicker.IconAfterText = true;
            _sitePicker.IconSize = 16f;
            _sitePicker.TextAlign = ContentAlignment.MiddleLeft;
            _sitePicker.Height = Ui.S(46);
            _sitePicker.Width = Ui.S(252);
            _sitePicker.HorizontalPadding = 15f;
            _sitePicker.BackColor = ThemeManager.Current.Window;
            _sitePicker.AccessibleName = "Choose saved site";
            _sitePicker.Click += delegate
            {
                int since = unchecked(Environment.TickCount - MenuPopup.LastClosedTick);
                if (since >= 0 && since < 220) return;
                EventHandler h = SitePickerClicked;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_sitePicker);

            _connectButton = new FlatButton();
            _connectButton.Style = ButtonStyle.Primary;
            _connectButton.Text = "Connect";
            _connectButton.Height = Ui.S(46);
            _connectButton.Width = Ui.S(136);
            _connectButton.BackColor = ThemeManager.Current.Window;
            _connectButton.Click += delegate
            {
                EventHandler h = ConnectClicked;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_connectButton);

            _sitesButton = new FlatButton();
            _sitesButton.Style = ButtonStyle.Secondary;
            _sitesButton.Text = "Sites";
            _sitesButton.Icon = AppIcon.Server;
            _sitesButton.Height = Ui.S(46);
            _sitesButton.Width = Ui.S(96);
            _sitesButton.HorizontalPadding = 11f;
            _sitesButton.BackColor = ThemeManager.Current.Window;
            _sitesButton.Click += delegate
            {
                EventHandler h = ManageSitesClicked;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_sitesButton);

            _exportButton = new FlatButton();
            _exportButton.Style = ButtonStyle.Secondary;
            _exportButton.Text = "Export";
            _exportButton.Icon = AppIcon.Export;
            _exportButton.Height = Ui.S(46);
            _exportButton.Width = Ui.S(102);
            _exportButton.HorizontalPadding = 11f;
            _exportButton.BackColor = ThemeManager.Current.Window;
            _exportButton.Click += delegate
            {
                EventHandler h = ExportClicked;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_exportButton);

            _showHiddenCheck = new CheckBoxEx();
            _showHiddenCheck.Text = "Show hidden files";
            _showHiddenCheck.Height = Ui.S(46);
            _showHiddenCheck.BackColor = ThemeManager.Current.Window;
            _showHiddenCheck.CheckedChanged += delegate
            {
                EventHandler h = ShowHiddenChanged;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_showHiddenCheck);

            _remoteToggle = new FlatButton();
            _remoteToggle.Style = ButtonStyle.Primary;
            _remoteToggle.Text = "Remote";
            _remoteToggle.Icon = AppIcon.Monitor;
            _remoteToggle.IconSize = 15f;
            _remoteToggle.HorizontalPadding = 8f;
            _remoteToggle.Height = Ui.S(46);
            _remoteToggle.Width = Ui.S(88);
            _remoteToggle.BackColor = ThemeManager.Current.Window;
            _remoteToggle.AccessibleName = "Hide remote pane";
            _remoteToggle.Click += delegate
            {
                EventHandler h = RemoteToggleClicked;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_remoteToggle);

            _themeToggle = new ThemeToggle();
            _themeToggle.Height = Ui.S(46);
            _themeToggle.Width = Ui.S(164);
            _themeToggle.BackColor = ThemeManager.Current.Window;
            _themeToggle.ThemeChanged += delegate
            {
                EventHandler h = ThemeChanged;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_themeToggle);
        }

        public void ApplyTheme()
        {
            ThemePalette p = ThemeManager.Current;
            BackColor = p.Window;
            _sitePicker.BackColor = p.Window;
            _connectButton.BackColor = p.Window;
            _sitesButton.BackColor = p.Window;
            _exportButton.BackColor = p.Window;
            _showHiddenCheck.BackColor = p.Window;
            _remoteToggle.BackColor = p.Window;
            _themeToggle.BackColor = p.Window;
            Invalidate();
        }

        public Control SitePickerAnchor
        {
            get { return _sitePicker; }
        }

        public bool ShowHiddenFiles
        {
            get { return _showHiddenCheck.Checked; }
            set
            {
                if (_showHiddenCheck.Checked == value) return;
                _showHiddenCheck.Checked = value;
            }
        }

        public void SetSiteLabel(string siteName, bool hasSites)
        {
            _hasSites = hasSites;
            _sitePicker.Text = (hasSites && !string.IsNullOrEmpty(siteName)) ? siteName : "Add a site";
            _exportButton.Enabled = hasSites;
        }

        public void SetRemotePaneVisible(bool visible)
        {
            _remoteToggle.Style = visible ? ButtonStyle.Primary : ButtonStyle.Secondary;
            _remoteToggle.AccessibleName = visible ? "Hide remote pane" : "Show remote pane";
            _remoteToggle.Invalidate();
        }

        public void SetConnectionState(bool connected, bool connecting)
        {
            _connected = connected;
            _connecting = connecting;
            if (connecting)
            {
                _connectButton.Text = "Connecting...";
                _connectButton.Style = ButtonStyle.Secondary;
                _connectButton.Icon = AppIcon.None;
                _connectButton.Enabled = false;
            }
            else if (connected)
            {
                _connectButton.Text = "Disconnect";
                _connectButton.Style = ButtonStyle.Secondary;
                _connectButton.Icon = AppIcon.Close;
                _connectButton.Enabled = true;
            }
            else
            {
                _connectButton.Text = "Connect";
                _connectButton.Style = ButtonStyle.Primary;
                _connectButton.Icon = AppIcon.None;
                _connectButton.Enabled = true;
            }
            _sitePicker.Enabled = !connected && !connecting;
        }

        public int PreferredHeight(int width)
        {
            return IsCompactWidth(width) ? Ui.S(110) : Ui.S(78);
        }

        private static bool IsCompactWidth(int width)
        {
            // The header needs room for the Remote toggle, theme switch, and hidden-files check box.
            return width < Ui.S(1340);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_sitePicker == null || _connectButton == null || _sitesButton == null || _exportButton == null
                || _showHiddenCheck == null || _remoteToggle == null || _themeToggle == null) return;

            _showHiddenCheck.Font = IsCompactWidth(Width) ? Ui.Body : Ui.BodyStrong;

            if (IsCompactWidth(Width))
            {
                int pad = Ui.S(12);
                int themeWidth = Ui.S(150);
                int themeHeight = Ui.S(42);
                int themeX = Math.Max(pad, Width - pad - themeWidth);
                _themeToggle.SetBounds(themeX, Ui.S(8), themeWidth, themeHeight);
                int remoteWidth = Ui.S(88);
                _remoteToggle.SetBounds(Math.Max(pad, themeX - Ui.S(8) - remoteWidth), Ui.S(8), remoteWidth, themeHeight);
                int checkWidth = _showHiddenCheck.PreferredWidth;
                int compactTitleX = Ui.S(12) + Ui.S(36) + Ui.S(10);
                int checkX = compactTitleX + Ui.MeasureTextWidth("PowerFTP", Ui.Title) + Ui.S(18);
                int maxCheckX = _remoteToggle.Left - Ui.S(10) - checkWidth;
                if (checkX > maxCheckX) checkX = Math.Max(Ui.S(12), maxCheckX);
                _showHiddenCheck.SetBounds(checkX, Ui.S(8), checkWidth, themeHeight);

                int rowY = Ui.S(56);
                int buttonHeight = Ui.S(46);
                int gap = Ui.S(8);
                int exportWidth = Ui.S(102);
                int sitesWidth = Ui.S(96);
                int connectWidth = Ui.S(136);
                int pickerWidth = Width - 2 * pad - exportWidth - sitesWidth - connectWidth - 3 * gap;
                if (pickerWidth < Ui.S(150)) pickerWidth = Math.Max(Ui.S(80), Width - 2 * pad - exportWidth - sitesWidth - connectWidth - 3 * gap);
                int x = pad;
                _sitePicker.SetBounds(x, rowY, pickerWidth, buttonHeight);
                x += pickerWidth + gap;
                _connectButton.SetBounds(x, rowY, connectWidth, buttonHeight);
                x += connectWidth + gap;
                _sitesButton.SetBounds(x, rowY, sitesWidth, buttonHeight);
                x += sitesWidth + gap;
                _exportButton.SetBounds(x, rowY, exportWidth, buttonHeight);
                return;
            }

            int logoSize = Ui.S(42);
            int logoX = Ui.S(20);
            int titleX = logoX + logoSize + Ui.S(12);
            int groupX = titleX + Ui.S(166) + Ui.S(18);
            int buttonY = (Height - Ui.S(46)) / 2;
            _sitePicker.SetBounds(groupX, buttonY, Ui.S(252), Ui.S(46));
            _connectButton.SetBounds(_sitePicker.Right + Ui.S(10), buttonY, Ui.S(136), Ui.S(46));
            _sitesButton.SetBounds(_connectButton.Right + Ui.S(8), buttonY, Ui.S(96), Ui.S(46));
            _exportButton.SetBounds(_sitesButton.Right + Ui.S(8), buttonY, Ui.S(102), Ui.S(46));
            _themeToggle.SetBounds(Width - Ui.S(20) - Ui.S(164), buttonY, Ui.S(164), Ui.S(46));
            _remoteToggle.SetBounds(_themeToggle.Left - Ui.S(8) - Ui.S(88), buttonY, Ui.S(88), Ui.S(46));
            int hiddenWidth = _showHiddenCheck.PreferredWidth;
            _showHiddenCheck.SetBounds(_remoteToggle.Left - Ui.S(12) - hiddenWidth, buttonY, hiddenWidth, Ui.S(46));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            bool compact = IsCompactWidth(Width);
            int logoSize = compact ? Ui.S(36) : Ui.S(42);
            int logoX = compact ? Ui.S(12) : Ui.S(20);
            int logoY = compact ? Ui.S(11) : (Height - logoSize) / 2;
            RectangleF logoRect = new RectangleF(logoX, logoY, logoSize, logoSize);
            using (GraphicsPath logoPath = Ui.RoundedRect(logoRect, Ui.Sf(compact ? 10f : 12f)))
            using (LinearGradientBrush brush = new LinearGradientBrush(logoRect, p.AccentHover, Ui.Blend(p.Accent, Color.Black, 0.18f), 45f))
            {
                g.FillPath(brush, logoPath);
            }
            DrawLogoArrows(g, logoRect, p.AccentText);

            int titleX = logoX + logoSize + (compact ? Ui.S(10) : Ui.S(12));
            if (compact)
            {
                float titleWidth = Math.Max(40f, Width - titleX - Ui.S(270));
                Ui.DrawText(g, "PowerFTP", Ui.Title, p.Text, new RectangleF(titleX, Ui.S(7), titleWidth, Ui.S(42)), StringAlignment.Near, StringAlignment.Center, true);
            }
            else
            {
                Ui.DrawText(g, "PowerFTP", Ui.Title, p.Text, new RectangleF(titleX, Ui.S(11), Ui.S(170), Ui.S(32)), StringAlignment.Near, StringAlignment.Center, false);
                Ui.DrawText(g, "Dual-pane FTP client", Ui.Small, p.TextSecondary, new RectangleF(titleX + Ui.S(1), Ui.S(43), Ui.S(170), Ui.S(20)), StringAlignment.Near, StringAlignment.Center, false);
            }

            using (Pen line = new Pen(p.Border, Ui.Sf(1f)))
            {
                g.DrawLine(line, 0, Height - 1, Width, Height - 1);
            }
        }

        private static void DrawLogoArrows(Graphics g, RectangleF rect, Color color)
        {
            using (Pen pen = new Pen(color, Ui.Sf(2.2f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float cx = rect.X + rect.Width / 2f;
                float cy = rect.Y + rect.Height / 2f;
                float offset = Ui.Sf(7f);
                float top = rect.Y + Ui.Sf(11f);
                float bottom = rect.Bottom - Ui.Sf(11f);
                float head = Ui.Sf(4f);
                float x1 = cx - offset;
                g.DrawLine(pen, x1, bottom, x1, top);
                g.DrawLine(pen, x1, top, x1 - head, top + head);
                g.DrawLine(pen, x1, top, x1 + head, top + head);
                float x2 = cx + offset;
                g.DrawLine(pen, x2, top, x2, bottom);
                g.DrawLine(pen, x2, bottom, x2 - head, bottom - head);
                g.DrawLine(pen, x2, bottom, x2 + head, bottom - head);
            }
        }
    }

    public enum StatusTone
    {
        Normal,
        Busy,
        Success,
        Error
    }

    public sealed class StatusBarControl : Panel, IThemed
    {
        private readonly StatusTextLabel _status;
        private readonly ProgressBarEx _progress;
        private readonly FlatButton _queueButton;
        private readonly FlatButton _cancelButton;

        public event EventHandler QueueClicked;
        public event EventHandler CancelClicked;

        public StatusBarControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            BackColor = ThemeManager.Current.Window;

            _status = new StatusTextLabel();
            _status.Text = "Ready";
            _status.AutoSize = false;
            _status.AutoEllipsis = true;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Font = Ui.Body;
            _status.BackColor = Color.Transparent;
            _status.UseMnemonic = false;
            Controls.Add(_status);

            _progress = new ProgressBarEx();
            _progress.BackColor = ThemeManager.Current.Window;
            Controls.Add(_progress);

            _queueButton = new FlatButton();
            _queueButton.Text = "Queue";
            _queueButton.Icon = AppIcon.Queue;
            _queueButton.Style = ButtonStyle.Secondary;
            _queueButton.Height = Ui.S(42);
            _queueButton.Width = Ui.S(142);
            _queueButton.BackColor = ThemeManager.Current.Window;
            _queueButton.Click += delegate { EventHandler h = QueueClicked; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_queueButton);

            _cancelButton = new FlatButton();
            _cancelButton.Icon = AppIcon.Cancel;
            _cancelButton.Text = "";
            _cancelButton.Style = ButtonStyle.Ghost;
            _cancelButton.Height = Ui.S(42);
            _cancelButton.Width = Ui.S(44);
            _cancelButton.Enabled = false;
            _cancelButton.AccessibleName = "Cancel current transfer";
            _cancelButton.BackColor = ThemeManager.Current.Window;
            _cancelButton.Click += delegate { EventHandler h = CancelClicked; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_cancelButton);
        }

        public void ApplyTheme()
        {
            ThemePalette p = ThemeManager.Current;
            BackColor = p.Window;
            _progress.BackColor = p.Window;
            _queueButton.BackColor = p.Window;
            _cancelButton.BackColor = p.Window;
            Invalidate();
        }

        public void SetStatus(string text, StatusTone tone)
        {
            _status.Text = text ?? "";
            _status.SetTone(tone);
        }

        public void SetProgress(double value, bool marquee)
        {
            _progress.Marquee = marquee;
            _progress.Value = value;
            _progress.Animate();
        }

        public void SetQueueState(int activeCount, bool canCancel)
        {
            _queueButton.Text = activeCount > 0 ? "Queue (" + activeCount.ToString() + ")" : "Queue";
            _cancelButton.Enabled = canCancel;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_status == null || _progress == null || _queueButton == null || _cancelButton == null) return;
            int pad = Ui.S(20);
            int buttonH = Ui.S(42);
            int y = (Height - buttonH) / 2;
            _cancelButton.SetBounds(Width - pad - Ui.S(44), y, Ui.S(44), buttonH);
            _queueButton.SetBounds(_cancelButton.Left - Ui.S(8) - Ui.S(142), y, Ui.S(142), buttonH);
            int usable = Math.Max(100, Width - 2 * pad);
            int statusWidth = Math.Max(Ui.S(250), (int)(usable * 0.36f));
            _status.SetBounds(pad, 0, statusWidth, Height);
            int progressX = pad + statusWidth + Ui.S(16);
            int progressRight = _queueButton.Left - Ui.S(16);
            int progressH = Ui.S(12);
            _progress.SetBounds(progressX, (Height - progressH) / 2, Math.Max(20, progressRight - progressX), progressH);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            using (Pen line = new Pen(p.Border, Ui.Sf(1f)))
            {
                e.Graphics.DrawLine(line, 0, 0, Width, 0);
            }
        }
    }

    internal sealed class StatusTextLabel : Label, IThemed
    {
        private StatusTone _tone = StatusTone.Normal;

        public void SetTone(StatusTone tone)
        {
            _tone = tone;
            ApplyTheme();
        }

        public void ApplyTheme()
        {
            ThemePalette p = ThemeManager.Current;
            BackColor = Color.Transparent;
            switch (_tone)
            {
                case StatusTone.Busy: ForeColor = p.Accent; break;
                case StatusTone.Success: ForeColor = p.Success; break;
                case StatusTone.Error: ForeColor = p.Danger; break;
                default: ForeColor = p.TextSecondary; break;
            }
        }
    }

    public sealed class TransferRail : Panel, IThemed
    {
        private readonly FlatButton _uploadButton;
        private readonly FlatButton _serveButton;
        private readonly FlatButton _downloadButton;
        private int _buttonsTop;
        private int _buttonHeight = 76;
        private bool _horizontal;

        public event EventHandler UploadClicked;
        public event EventHandler ServeClicked;
        public event EventHandler DownloadClicked;

        public bool Horizontal
        {
            get { return _horizontal; }
            set
            {
                if (_horizontal == value) return;
                _horizontal = value;
                // In the stacked portrait layout the remote pane is above the local pane:
                // Upload goes up and Download goes down. Side-by-side keeps right/left.
                _uploadButton.Icon = value ? AppIcon.ArrowUp : AppIcon.ArrowRight;
                _downloadButton.Icon = value ? AppIcon.ArrowDown : AppIcon.ArrowLeft;
                PerformLayout();
                Invalidate();
            }
        }

        public TransferRail()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            BackColor = ThemeManager.Current.Window;

            _uploadButton = new FlatButton();
            _uploadButton.Text = "Upload";
            _uploadButton.Icon = AppIcon.ArrowRight;
            _uploadButton.IconAfterText = true;
            _uploadButton.Style = ButtonStyle.Primary;
            _uploadButton.Font = Ui.RailButton;
            _uploadButton.IconSize = 20f;
            _uploadButton.Height = Ui.S(_buttonHeight);
            _uploadButton.BackColor = ThemeManager.Current.Window;
            _uploadButton.Click += delegate { EventHandler h = UploadClicked; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_uploadButton);

            _serveButton = new FlatButton();
            _serveButton.Text = "Serve";
            _serveButton.Icon = AppIcon.Server;
            _serveButton.Style = ButtonStyle.Secondary;
            _serveButton.Font = Ui.RailButton;
            _serveButton.IconSize = 20f;
            _serveButton.Height = Ui.S(_buttonHeight);
            _serveButton.BackColor = ThemeManager.Current.Window;
            _serveButton.AccessibleName = "Open the file server";
            _serveButton.Click += delegate { EventHandler h = ServeClicked; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_serveButton);

            _downloadButton = new FlatButton();
            _downloadButton.Text = "Download";
            _downloadButton.Icon = AppIcon.ArrowLeft;
            _downloadButton.Style = ButtonStyle.Secondary;
            _downloadButton.Font = Ui.RailButton;
            _downloadButton.IconSize = 20f;
            _downloadButton.Height = Ui.S(_buttonHeight);
            _downloadButton.BackColor = ThemeManager.Current.Window;
            _downloadButton.Click += delegate { EventHandler h = DownloadClicked; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_downloadButton);

            _uploadButton.TabIndex = 0;
            _serveButton.TabIndex = 1;
            _downloadButton.TabIndex = 2;
        }

        public void ApplyTheme()
        {
            ThemePalette p = ThemeManager.Current;
            BackColor = p.Window;
            _uploadButton.BackColor = p.Window;
            _serveButton.BackColor = p.Window;
            _downloadButton.BackColor = p.Window;
            Invalidate();
        }

        public void SetActionsEnabled(bool uploadEnabled, bool downloadEnabled)
        {
            _uploadButton.Enabled = uploadEnabled;
            _downloadButton.Enabled = downloadEnabled;
        }

        public void SetServeState(bool active)
        {
            _serveButton.Text = active ? "Serving" : "Serve";
            _serveButton.Style = active ? ButtonStyle.Primary : ButtonStyle.Secondary;
            _serveButton.AccessibleName = active ? "File server active; open the server window" : "Open the file server";
            _serveButton.Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_uploadButton == null || _serveButton == null || _downloadButton == null) return;
            int gap = Ui.S(14);
            if (_horizontal)
            {
                int side = Ui.S(2);
                int bigGap = Ui.S(10);
                int buttonHeight = Ui.S(56);
                int innerWidth = Math.Max(40, Width - 2 * side);
                int buttonWidth = Math.Max(30, (innerWidth - 2 * bigGap) / 3);
                int y = Math.Max(0, (Height - buttonHeight) / 2);
                _buttonsTop = y;
                int buttonX = side;
                _uploadButton.SetBounds(buttonX, y, buttonWidth, buttonHeight);
                buttonX += buttonWidth + bigGap;
                _serveButton.SetBounds(buttonX, y, buttonWidth, buttonHeight);
                buttonX += buttonWidth + bigGap;
                _downloadButton.SetBounds(buttonX, y, Math.Max(30, side + innerWidth - buttonX), buttonHeight);
                return;
            }

            int width = Math.Max(40, Width - Ui.S(2));
            int x = Ui.S(1);
            int height = Ui.S(_buttonHeight);
            int block = height * 3 + gap * 2;
            _buttonsTop = Math.Max(Ui.S(28), (Height - block) / 2 - Ui.S(34));
            _uploadButton.SetBounds(x, _buttonsTop, width, height);
            _serveButton.SetBounds(x, _buttonsTop + height + gap, width, height);
            _downloadButton.SetBounds(x, _buttonsTop + 2 * height + 2 * gap, width, height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (Pen dashed = new Pen(Ui.WithAlpha(p.Border, 130), Ui.Sf(1.2f)))
            {
                dashed.DashStyle = DashStyle.Dash;
                if (_horizontal)
                {
                    g.DrawLine(dashed, Ui.S(8), Height / 2f, Width - Ui.S(8), Height / 2f);
                }
                else
                {
                    g.DrawLine(dashed, Width / 2f, Ui.S(14), Width / 2f, Height - Ui.S(14));
                }
            }

            if (_horizontal) return;

            int hintTop = _buttonsTop + Ui.S(_buttonHeight) * 3 + Ui.S(14) * 2 + Ui.S(22);
            string hint = "Moves checked items, or the highlighted row.";
            int width = Math.Max(60, Width - Ui.S(26));
            int height = Ui.MeasureWrappedHeight(hint, Ui.Small, width);
            if (hintTop + height <= Height - Ui.S(8))
            {
                TextRenderer.DrawText(g, hint, Ui.Small, new Rectangle(Ui.S(13), hintTop, width, height), p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
    }
}
