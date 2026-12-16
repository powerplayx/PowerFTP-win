using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace PowerFTP
{
    public sealed class SettingsForm : ThemedForm
    {
        private const string SubtitleText = "Customize PowerFTP's appearance, zoom, and file display.";
        private const string ZoomNoteText = "Scales controls and text. Restart PowerFTP to apply a new zoom level.";
        private const string HiddenNoteText = "Show hidden local items and remote dotfiles in both file panes.";

        private readonly ThemeComboBox _theme;
        private readonly ToggleSwitch _showHidden;
        private readonly SegmentedControl _zoom;
        private readonly FlatButton _restartButton;
        private readonly FlatButton _doneButton;
        private readonly int _pad;
        private readonly int _innerWidth;
        private readonly int _headingTop;
        private readonly int _headingHeight;
        private readonly int _subtitleTop;
        private readonly int _subtitleHeight;
        private readonly int _appearanceTop;
        private readonly int _themeTop;
        private readonly int _zoomTop;
        private readonly int _zoomNoteTop;
        private readonly int _zoomNoteHeight;
        private readonly int _browsingTop;
        private readonly int _hiddenTop;
        private readonly int _hiddenNoteTop;
        private readonly int _hiddenNoteHeight;
        private readonly int _buttonTop;

        public event EventHandler ThemeChanged;
        public event EventHandler ShowHiddenChanged;
        public event EventHandler ZoomChanged;

        public bool RestartRequested { get; private set; }

        public bool ShowHiddenFiles
        {
            get { return _showHidden.Checked; }
        }

        public int SelectedZoom
        {
            get
            {
                int index = _zoom.SelectedIndex;
                if (index < 0) index = 0;
                if (index >= AppZoom.SupportedPercents.Length) index = AppZoom.SupportedPercents.Length - 1;
                return AppZoom.SupportedPercents[index];
            }
        }

        public SettingsForm(bool showHiddenFiles, int zoomPercent)
        {
            Text = "Settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Ui.SetIcon(this);

            _pad = Ui.S(28);
            int width = Ui.S(620);
            _innerWidth = width - 2 * _pad;

            _headingTop = Ui.S(22);
            _headingHeight = Ui.S(36);
            _subtitleTop = _headingTop + _headingHeight + Ui.S(2);
            _subtitleHeight = Math.Max(Ui.S(20), Ui.MeasureWrappedHeight(SubtitleText, Ui.Body, _innerWidth));
            int y = _subtitleTop + _subtitleHeight + Ui.S(14);
            _appearanceTop = y;
            y += Ui.S(24);
            _themeTop = y;
            y += Ui.S(46) + Ui.S(8);
            _zoomTop = y;
            y += Ui.S(46) + Ui.S(8);
            _zoomNoteTop = y;
            _zoomNoteHeight = Math.Max(Ui.S(18), Ui.MeasureWrappedHeight(ZoomNoteText, Ui.Small, _innerWidth));
            y += _zoomNoteHeight + Ui.S(16);
            _browsingTop = y;
            y += Ui.S(24);
            _hiddenTop = y;
            y += Ui.S(46) + Ui.S(8);
            _hiddenNoteTop = y;
            _hiddenNoteHeight = Math.Max(Ui.S(18), Ui.MeasureWrappedHeight(HiddenNoteText, Ui.Small, _innerWidth));
            y += _hiddenNoteHeight + Ui.S(18);
            _buttonTop = y;
            y += Ui.S(44) + Ui.S(22);
            ClientSize = new Size(width, y);

            _theme = new ThemeComboBox();
            _theme.Height = Ui.S(46);
            _theme.Width = Ui.S(190);
            _theme.BackColor = ThemeManager.Current.Window;
            _theme.Location = new Point(_pad + _innerWidth - _theme.Width, _themeTop);
            _theme.AccessibleName = "Theme";
            Controls.Add(_theme);

            _showHidden = new ToggleSwitch();
            _showHidden.Text = "Show hidden files";
            _showHidden.Checked = showHiddenFiles;
            _showHidden.Height = Ui.S(46);
            _showHidden.Width = _innerWidth;
            _showHidden.BackColor = ThemeManager.Current.Window;
            _showHidden.Location = new Point(_pad, _hiddenTop);
            _showHidden.AccessibleName = "Show hidden files";
            _showHidden.AccessibleDescription = HiddenNoteText;
            Controls.Add(_showHidden);

            _zoom = new SegmentedControl();
            string[] zoomOptions = new string[AppZoom.SupportedPercents.Length];
            for (int i = 0; i < AppZoom.SupportedPercents.Length; i++)
            {
                zoomOptions[i] = AppZoom.SupportedPercents[i].ToString(CultureInfo.InvariantCulture) + "%";
            }
            _zoom.Options = zoomOptions;
            _zoom.SelectedIndex = ZoomIndex(zoomPercent);
            _zoom.Height = Ui.S(46);
            _zoom.Width = Ui.S(360);
            _zoom.BackColor = ThemeManager.Current.Window;
            _zoom.Location = new Point(_pad + _innerWidth - _zoom.Width, _zoomTop);
            _zoom.AccessibleName = "App zoom";
            Controls.Add(_zoom);

            _restartButton = new FlatButton();
            _restartButton.Text = "Restart now";
            _restartButton.Icon = AppIcon.Refresh;
            _restartButton.Style = ButtonStyle.Secondary;
            _restartButton.Height = Ui.S(44);
            _restartButton.Width = Math.Max(Ui.S(152), Ui.MeasureTextWidth(_restartButton.Text, Ui.ButtonFont) + Ui.S(76));
            _restartButton.BackColor = ThemeManager.Current.Window;
            _restartButton.AccessibleName = "Restart PowerFTP now";
            _restartButton.AccessibleDescription = "Restart the app to apply the selected app zoom.";
            _restartButton.Location = new Point(_pad, _buttonTop);
            _restartButton.Click += delegate
            {
                RestartRequested = true;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_restartButton);

            _doneButton = new FlatButton();
            _doneButton.Text = "Done";
            _doneButton.Icon = AppIcon.Check;
            _doneButton.Style = ButtonStyle.Primary;
            _doneButton.Height = Ui.S(44);
            _doneButton.Width = Math.Max(Ui.S(116), Ui.MeasureTextWidth(_doneButton.Text, Ui.ButtonFont) + Ui.S(76));
            _doneButton.BackColor = ThemeManager.Current.Window;
            _doneButton.Location = new Point(width - _pad - _doneButton.Width, _buttonTop);
            _doneButton.Click += delegate
            {
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_doneButton);

            _theme.ThemeChanged += delegate
            {
                RefreshTheme();
                EventHandler h = ThemeChanged;
                if (h != null) h(this, EventArgs.Empty);
            };
            _showHidden.CheckedChanged += delegate
            {
                EventHandler h = ShowHiddenChanged;
                if (h != null) h(this, EventArgs.Empty);
            };
            _zoom.SelectedIndexChanged += delegate
            {
                UpdateZoomState();
                EventHandler h = ZoomChanged;
                if (h != null) h(this, EventArgs.Empty);
            };

            UpdateZoomState();
        }

        private static int ZoomIndex(int percent)
        {
            int normalized = AppZoom.Normalize(percent);
            for (int i = 0; i < AppZoom.SupportedPercents.Length; i++)
            {
                if (AppZoom.SupportedPercents[i] == normalized) return i;
            }
            return 1;
        }

        private void UpdateZoomState()
        {
            bool pending = SelectedZoom != Ui.ZoomPercent;
            _restartButton.Visible = pending;
            _restartButton.Enabled = pending;
            int active = Ui.ZoomPercent;
            _zoom.AccessibleDescription = "Choose the app zoom level. Current active zoom: " + active.ToString(CultureInfo.InvariantCulture) + "%. Selected: " + SelectedZoom.ToString(CultureInfo.InvariantCulture) + "%.";
            Invalidate();
        }

        public override void RefreshTheme()
        {
            base.RefreshTheme();
            Color window = ThemeManager.Current.Window;
            if (_theme != null) _theme.BackColor = window;
            if (_showHidden != null) _showHidden.BackColor = window;
            if (_zoom != null) _zoom.BackColor = window;
            if (_restartButton != null) _restartButton.BackColor = window;
            if (_doneButton != null) _doneButton.BackColor = window;
            Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _theme.Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float iconSize = Ui.Sf(24f);
            AppIcons.Draw(g, AppIcon.Settings,
                new RectangleF(_pad, _headingTop + (Ui.S(36) - iconSize) / 2f, iconSize, iconSize),
                p.Accent, 1.9f);
            Ui.DrawText(g, "Settings", Ui.DialogTitle, p.Text,
                new RectangleF(_pad + iconSize + Ui.S(10), _headingTop, _innerWidth - iconSize - Ui.S(10), Ui.S(36)),
                StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawWrapped(g, SubtitleText, Ui.Body, p.TextSecondary,
                new Rectangle(_pad, _subtitleTop, _innerWidth, _subtitleHeight + Ui.S(4)));

            Ui.DrawText(g, "Appearance", Ui.SmallStrong, p.TextMuted,
                new RectangleF(_pad, _appearanceTop, _innerWidth, Ui.S(20)),
                StringAlignment.Near, StringAlignment.Center, false);
            Ui.DrawText(g, "Theme", Ui.BodyStrong, p.Text,
                new RectangleF(_pad, _themeTop, _theme.Left - _pad - Ui.S(12), Ui.S(46)),
                StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawText(g, "App zoom", Ui.BodyStrong, p.Text,
                new RectangleF(_pad, _zoomTop, _zoom.Left - _pad - Ui.S(12), Ui.S(46)),
                StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawWrapped(g, ZoomNoteText, Ui.Small,
                _restartButton.Visible ? p.Accent : p.TextSecondary,
                new Rectangle(_pad, _zoomNoteTop, _innerWidth, _zoomNoteHeight + Ui.S(4)));

            Ui.DrawText(g, "File browsing", Ui.SmallStrong, p.TextMuted,
                new RectangleF(_pad, _browsingTop, _innerWidth, Ui.S(20)),
                StringAlignment.Near, StringAlignment.Center, false);
            Ui.DrawWrapped(g, HiddenNoteText, Ui.Small, p.TextSecondary,
                new Rectangle(_pad, _hiddenNoteTop, _innerWidth, _hiddenNoteHeight + Ui.S(4)));
        }
    }
}
