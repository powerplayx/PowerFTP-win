using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace PowerFTP
{
    public sealed class FilePane : Panel, IThemed
    {
        private readonly bool _isRemote;
        private readonly FlatButton _upButton;
        private readonly FlatButton _quickButton;
        private readonly FlatButton _refreshButton;
        private readonly FlatButton _newFolderButton;
        private readonly FlatButton _renameButton;
        private readonly FlatButton _deleteButton;
        private readonly TextInput _pathBox;
        private readonly TextInput _filterBox;
        private readonly FlatButton _clearFilterButton;
        private readonly FileListView _list;
        private bool _remoteConnected = true;
        private string _footerHint = "";
        private string _lastPath = "";

        public event EventHandler UpClicked;
        public event EventHandler RefreshClicked;
        public event EventHandler QuickClicked;
        public event Action<string> PathEntered;
        public event EventHandler NewFolderClicked;
        public event EventHandler RenameClicked;
        public event EventHandler DeleteClicked;
        public event Action<string[]> FilesDropped;

        public FilePane(bool isRemote)
        {
            _isRemote = isRemote;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            BackColor = ThemeManager.Current.Window;
            AccessibleName = isRemote ? "Remote files" : "Local files";

            _list = new FileListView();
            _list.BackColor = ThemeManager.Current.Surface;
            _list.SetRemoteColumns(isRemote);
            _list.AccessibleName = isRemote ? "Remote file list" : "Local file list";
            _list.SelectionChanged += delegate { Invalidate(); };
            _list.CheckedChanged += delegate { Invalidate(); };
            Controls.Add(_list);

            _upButton = MakeIconButton(AppIcon.Up, "Up one folder");
            _upButton.Click += delegate { EventHandler h = UpClicked; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_upButton);

            _quickButton = new FlatButton();
            _quickButton.Style = ButtonStyle.Secondary;
            _quickButton.Height = Ui.S(46);
            _quickButton.Width = Ui.S(isRemote ? 84 : 98);
            _quickButton.IconSize = 16f;
            _quickButton.HorizontalPadding = 10f;
            if (isRemote)
            {
                _quickButton.Text = "Root";
                _quickButton.Icon = AppIcon.Root;
            }
            else
            {
                _quickButton.Text = "Places";
                _quickButton.Icon = AppIcon.ChevronDown;
                _quickButton.IconAfterText = true;
            }
            _quickButton.BackColor = ThemeManager.Current.Surface;
            _quickButton.AccessibleName = isRemote ? "Go to remote root" : "Open places menu";
            _quickButton.Click += delegate { EventHandler h = QuickClicked; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_quickButton);

            _pathBox = new TextInput();
            _pathBox.BackColor = ThemeManager.Current.Surface;
            _pathBox.PlaceholderText = isRemote ? "Remote folder path" : "Type a folder path and press Enter";
            _pathBox.AccessibleName = isRemote ? "Remote folder path" : "Local folder path";
            _pathBox.EnterPressed += delegate
            {
                Action<string> h = PathEntered;
                if (h != null) h(_pathBox.Text);
            };
            Controls.Add(_pathBox);

            _filterBox = new TextInput();
            _filterBox.BackColor = ThemeManager.Current.Surface;
            _filterBox.Height = Ui.S(38);
            _filterBox.PlaceholderText = "Filter by name";
            _filterBox.AccessibleName = isRemote ? "Filter remote items by name" : "Filter local items by name";
            _filterBox.InnerTextBox.AccessibleName = _filterBox.AccessibleName;
            _filterBox.InnerTextBox.TextChanged += delegate { ApplyFilterText(); };
            Controls.Add(_filterBox);

            _clearFilterButton = new FlatButton();
            _clearFilterButton.Style = ButtonStyle.Ghost;
            _clearFilterButton.Icon = AppIcon.Close;
            _clearFilterButton.IconSize = 15f;
            _clearFilterButton.HorizontalPadding = 0f;
            _clearFilterButton.Width = Ui.S(38);
            _clearFilterButton.Height = Ui.S(38);
            _clearFilterButton.BackColor = ThemeManager.Current.Surface;
            _clearFilterButton.AccessibleName = isRemote ? "Clear remote name filter" : "Clear local name filter";
            _clearFilterButton.Visible = false;
            _clearFilterButton.Click += delegate
            {
                if (_filterBox.Text.Length > 0) _filterBox.Text = "";
                else ApplyFilterText();
            };
            Controls.Add(_clearFilterButton);

            _refreshButton = MakeIconButton(AppIcon.Refresh, "Refresh folder");
            _refreshButton.Click += delegate { EventHandler h = RefreshClicked; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_refreshButton);

            Font footerFont = Ui.SmallStrong;
            _newFolderButton = MakeFooterButton("New folder", AppIcon.FolderPlus, footerFont);
            _renameButton = MakeFooterButton("Rename", AppIcon.Edit, footerFont);
            _deleteButton = MakeFooterButton("Delete", AppIcon.Trash, footerFont);
            _newFolderButton.Click += delegate { EventHandler h = NewFolderClicked; if (h != null) h(this, EventArgs.Empty); };
            _renameButton.Click += delegate { EventHandler h = RenameClicked; if (h != null) h(this, EventArgs.Empty); };
            _deleteButton.Click += delegate { EventHandler h = DeleteClicked; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_newFolderButton);
            Controls.Add(_renameButton);
            Controls.Add(_deleteButton);

            if (isRemote) SetRemoteConnected(false);
            EnableFileDropTargets(this);
        }

        private bool CanAcceptFileDrop()
        {
            return !_isRemote || _remoteConnected;
        }

        private void EnableFileDropTargets(Control control)
        {
            control.AllowDrop = true;
            control.DragEnter += OnFileDragEnter;
            control.DragLeave += OnFileDragLeave;
            control.DragDrop += OnFileDragDrop;
            foreach (Control child in control.Controls)
            {
                EnableFileDropTargets(child);
            }
        }

        private void OnFileDragEnter(object sender, DragEventArgs e)
        {
            if (!CanAcceptFileDrop() || e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.None;
                _list.SetDropHighlight(false, null);
                return;
            }
            e.Effect = DragDropEffects.Copy;
            _list.SetDropHighlight(true, _isRemote ? "Drop to upload" : "Drop to copy");
        }

        private void OnFileDragLeave(object sender, EventArgs e)
        {
            _list.SetDropHighlight(false, null);
        }

        private void OnFileDragDrop(object sender, DragEventArgs e)
        {
            _list.SetDropHighlight(false, null);
            if (!CanAcceptFileDrop())
            {
                e.Effect = DragDropEffects.None;
                return;
            }
            string[] paths = null;
            try
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                }
            }
            catch
            {
            }
            if (paths == null || paths.Length == 0)
            {
                e.Effect = DragDropEffects.None;
                return;
            }
            SetCopyDropEffect(e.Data);
            e.Effect = DragDropEffects.Copy;
            Action<string[]> handler = FilesDropped;
            if (handler != null) handler(paths);
        }

        private static void SetCopyDropEffect(IDataObject data)
        {
            if (data == null) return;
            try
            {
                // Explorer picks Move by default for same-drive drags. Tell the source
                // explicitly that this target is a copy destination.
                MemoryStream stream = new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy));
                data.SetData("Preferred DropEffect", stream);
            }
            catch
            {
            }
        }

        public bool IsRemote
        {
            get { return _isRemote; }
        }

        public FileListView List
        {
            get { return _list; }
        }

        public Control QuickAnchor
        {
            get { return _quickButton; }
        }

        public void ApplyTheme()
        {
            ThemePalette p = ThemeManager.Current;
            BackColor = p.Window;
            _list.BackColor = p.Surface;
            _pathBox.BackColor = p.Surface;
            _filterBox.BackColor = p.Surface;
            _clearFilterButton.BackColor = p.Surface;
            _upButton.BackColor = p.Surface;
            _quickButton.BackColor = p.Surface;
            _refreshButton.BackColor = p.Surface;
            _newFolderButton.BackColor = p.Surface;
            _renameButton.BackColor = p.Surface;
            _deleteButton.BackColor = p.Surface;
            Invalidate();
        }

        private FlatButton MakeIconButton(AppIcon icon, string accessibleName)
        {
            FlatButton button = new FlatButton();
            button.Style = ButtonStyle.Secondary;
            button.Icon = icon;
            button.Text = "";
            button.Width = Ui.S(46);
            button.Height = Ui.S(46);
            button.IconSize = 19f;
            button.HorizontalPadding = 0f;
            button.BackColor = ThemeManager.Current.Surface;
            button.AccessibleName = accessibleName;
            return button;
        }

        private FlatButton MakeFooterButton(string text, AppIcon icon, Font font)
        {
            FlatButton button = new FlatButton();
            button.Text = text;
            button.Icon = icon;
            button.Style = ButtonStyle.Ghost;
            button.Font = font;
            button.Height = Ui.S(40);
            button.IconSize = 16f;
            button.HorizontalPadding = 9f;
            button.Width = Ui.MeasureTextWidth(text, font) + Ui.S(16f + 16f + 7f + 6f);
            button.BackColor = ThemeManager.Current.Surface;
            button.AccessibleName = text;
            return button;
        }

        public void SetPath(string path)
        {
            string next = path ?? "";
            bool pathChanged = !string.Equals(_lastPath, next, StringComparison.OrdinalIgnoreCase);
            _lastPath = next;
            _pathBox.Text = path ?? "";
            _pathBox.ShowTail();
            if (pathChanged && _filterBox != null && _filterBox.Text.Length > 0)
            {
                _filterBox.Text = "";
            }
        }

        public void ShowPathTail()
        {
            _pathBox.ShowTail();
        }

        private void ApplyFilterText()
        {
            if (_filterBox == null || _clearFilterButton == null || _list == null) return;
            string query = _filterBox.Text ?? "";
            bool active = query.Trim().Length > 0;
            if (_clearFilterButton.Visible != active) _clearFilterButton.Visible = active;
            _list.SetFilter(query);
            PerformLayout();
            Invalidate();
        }

        public string GetPathText()
        {
            return _pathBox.Text;
        }

        public void SetFooterHint(string text)
        {
            if (!_isRemote)
            {
                _footerHint = text ?? "";
                Invalidate();
            }
        }

        public void SetRemoteConnected(bool connected)
        {
            if (!_isRemote) return;
            _remoteConnected = connected;
            _upButton.Enabled = connected;
            _quickButton.Enabled = connected;
            _refreshButton.Enabled = connected;
            _pathBox.Enabled = connected;
            _filterBox.Enabled = connected;
            _clearFilterButton.Enabled = connected;
            if (!connected && _filterBox.Text.Length > 0) _filterBox.Text = "";
            _newFolderButton.Enabled = connected;
            _renameButton.Enabled = connected;
            _deleteButton.Enabled = connected;
            Invalidate();
        }

        public void SetEmptyState(string title, string hint)
        {
            _list.SetEmptyState(title, hint);
        }

        public void FocusList()
        {
            _list.Focus();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_list == null || _upButton == null || _quickButton == null || _refreshButton == null || _pathBox == null
                || _filterBox == null || _clearFilterButton == null
                || _newFolderButton == null || _renameButton == null || _deleteButton == null) return;
            int pad = Ui.S(12);
            int navTop = Ui.S(52);
            int navHeight = Ui.S(46);
            int width = Width - 2 * pad;
            if (width < 60) return;

            _upButton.SetBounds(pad, navTop, Ui.S(46), navHeight);
            int quickX = _upButton.Right + Ui.S(8);
            _quickButton.SetBounds(quickX, navTop, _isRemote ? Ui.S(84) : Ui.S(98), navHeight);
            int refreshX = Width - pad - Ui.S(46);
            _refreshButton.SetBounds(refreshX, navTop, Ui.S(46), navHeight);
            int pathX = _quickButton.Right + Ui.S(8);
            int pathWidth = Math.Max(40, refreshX - Ui.S(8) - pathX);
            _pathBox.SetBounds(pathX, navTop, pathWidth, navHeight);

            int filterTop = navTop + navHeight + Ui.S(8);
            int filterHeight = Ui.S(38);
            if (_clearFilterButton.Visible)
            {
                int clearX = Width - pad - filterHeight;
                _clearFilterButton.SetBounds(clearX, filterTop, filterHeight, filterHeight);
                _filterBox.SetBounds(pad, filterTop, Math.Max(40, clearX - Ui.S(4) - pad), filterHeight);
            }
            else
            {
                _filterBox.SetBounds(pad, filterTop, Math.Max(40, width), filterHeight);
                _clearFilterButton.SetBounds(Math.Max(pad, Width - pad - filterHeight), filterTop, filterHeight, filterHeight);
            }

            int footerHeight = Ui.S(40);
            int footerY = Height - Ui.S(10) - footerHeight;
            int listTop = filterTop + filterHeight + Ui.S(8);
            int listBottom = footerY - Ui.S(8);
            _list.SetBounds(pad, listTop, Math.Max(0, width), Math.Max(0, listBottom - listTop));

            int buttonX = pad;
            _newFolderButton.Location = new Point(buttonX, footerY);
            buttonX = _newFolderButton.Right + Ui.S(4);
            _renameButton.Location = new Point(buttonX, footerY);
            buttonX = _renameButton.Right + Ui.S(4);
            _deleteButton.Location = new Point(buttonX, footerY);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF card = new RectangleF(Ui.S(1), Ui.S(1), Width - Ui.S(2), Height - Ui.S(2));
            Ui.DrawRounded(g, card, Ui.Sf(14f), p.Surface, p.Border, Ui.Sf(1f));

            int pad = Ui.S(12);
            int titleX = pad + Ui.S(2);
            string tag = _isRemote ? "REMOTE" : "LOCAL";
            Ui.DrawText(g, tag, Ui.SmallStrong, p.Accent, new RectangleF(titleX, Ui.S(8), Ui.S(140), Ui.S(16)), StringAlignment.Near, StringAlignment.Center, false);
            string title = _isRemote ? "Remote files" : "Local files";
            Ui.DrawText(g, title, Ui.Subheading, p.Text, new RectangleF(titleX, Ui.S(22), Ui.S(170), Ui.S(26)), StringAlignment.Near, StringAlignment.Center, false);

            if (_isRemote)
            {
                bool connected = _remoteConnected;
                string pillText = connected ? "Connected" : "Offline";
                float textWidth = Ui.MeasureTextWidth(pillText, Ui.Small);
                float pillW = textWidth + Ui.Sf(34f);
                float pillX = titleX + Ui.MeasureTextWidth(title, Ui.Subheading) + Ui.Sf(14f);
                float pillY = Ui.Sf(23f);
                float pillH = Ui.Sf(24f);
                RectangleF pill = new RectangleF(pillX, pillY, pillW, pillH);
                Ui.DrawRounded(g, pill, pillH / 2f, connected ? p.AccentSoft : p.Button, connected ? p.AccentBorder : p.Border, Ui.Sf(1f));
                float dot = Ui.Sf(6f);
                using (SolidBrush dotBrush = new SolidBrush(connected ? p.Accent : p.TextMuted))
                {
                    g.FillEllipse(dotBrush, pill.X + Ui.Sf(9f), pill.Y + (pill.Height - dot) / 2f, dot, dot);
                }
                Ui.DrawText(g, pillText, Ui.Small, connected ? p.Accent : p.TextSecondary,
                    new RectangleF(pill.X + Ui.Sf(21f), pill.Y, pill.Width - Ui.Sf(25f), pill.Height), StringAlignment.Near, StringAlignment.Center, false);
            }

            int count = _list.ItemCount;
            int total = _list.TotalItemCount;
            int checkedCount = _list.CheckedCount;
            string meta = _list.HasFilter
                ? count.ToString() + " of " + Ui.Plural(total, "item", "items")
                : Ui.Plural(count, "item", "items");
            if (checkedCount > 0) meta += "  " + Ui.Dot + "  " + checkedCount.ToString() + " checked";
            Ui.DrawText(g, meta, Ui.Small, p.TextSecondary,
                new RectangleF(pad, Ui.S(22), Math.Max(0, Width - 2 * pad), Ui.S(26)), StringAlignment.Far, StringAlignment.Center, true);

            if (_deleteButton != null)
            {
                string footerHint = _isRemote
                    ? (_remoteConnected ? "Drop files here to upload" : "Connect to upload files")
                    : _footerHint;
                if (!string.IsNullOrEmpty(footerHint))
                {
                    int footerY = Height - Ui.S(10) - Ui.S(40);
                    int hintX = _deleteButton.Right + Ui.S(12);
                    int hintWidth = Width - pad - hintX;
                    float hintTextWidth = Ui.MeasureTextWidth(footerHint, Ui.Small);
                    if (hintWidth > Ui.S(60) && hintWidth >= hintTextWidth)
                    {
                        Ui.DrawText(g, footerHint, Ui.Small, p.TextMuted,
                            new RectangleF(hintX, footerY, hintWidth, Ui.S(40)), StringAlignment.Far, StringAlignment.Center, false);
                    }
                }
            }
        }
    }
}
