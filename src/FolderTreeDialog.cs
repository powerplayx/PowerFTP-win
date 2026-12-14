using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PowerFTP
{
    /// <summary>
    /// Modal folder tree used by the file-list Tree command. Local folders are read from
    /// the file system; remote folders are listed lazily through FtpClientService.
    /// </summary>
    public sealed class FolderTreeDialog : ThemedForm
    {
        private sealed class FolderTreeItem
        {
            public string Name;
            public string Path;
        }

        private sealed class FolderNode
        {
            public string Name;
            public string Path;
            public int Depth;
            public FolderNode Parent;
            public List<FolderNode> Children = new List<FolderNode>();
            public bool Loaded;
            public bool Loading;
            public bool Expanded;
            public string Error = "";

            public bool HasChildren
            {
                get { return !Loaded || Children.Count > 0; }
            }
        }

        private sealed class TreeRow
        {
            public FolderNode Node;
            public string Text = "";
            public int Depth;
            public bool IsError;
        }

        private sealed class FolderTreeView : Control, IThemed
        {
            private readonly TouchScrollBar _scrollBar;
            private readonly List<FolderNode> _roots = new List<FolderNode>();
            private readonly List<TreeRow> _rows = new List<TreeRow>();
            private readonly Func<string, Task<List<FolderTreeItem>>> _loadChildren;
            private FolderNode _selected;
            private int _topRow;
            private int _hoverRow = -1;
            private bool _updatingScroll;
            private bool _disposed;

            public event EventHandler SelectionChanged;

            public FolderTreeView(Func<string, Task<List<FolderTreeItem>>> loadChildren)
            {
                _loadChildren = loadChildren;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
                SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
                TabStop = true;
                BackColor = ThemeManager.Current.Window;
                Font = Ui.Body;
                AccessibleRole = AccessibleRole.Outline;
                AccessibleName = "Folder tree";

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

            protected override void Dispose(bool disposing)
            {
                _disposed = true;
                base.Dispose(disposing);
            }

            public string SelectedPath
            {
                get { return _selected == null ? "" : (_selected.Path ?? ""); }
            }

            public void ApplyTheme()
            {
                BackColor = ThemeManager.Current.Window;
                _scrollBar.BackColor = ThemeManager.Current.Input;
                _scrollBar.ApplyTheme();
                Invalidate();
            }

            public void AddRoot(string name, string path)
            {
                if (string.IsNullOrEmpty(path)) return;
                FolderNode node = new FolderNode();
                node.Name = string.IsNullOrEmpty(name) ? path : name;
                node.Path = path;
                node.Depth = 0;
                _roots.Add(node);
                if (_selected == null)
                {
                    _selected = node;
                    RaiseSelectionChanged();
                }
                RebuildRows();
                Invalidate();
            }

            public async Task RevealPathAsync(string path)
            {
                if (_disposed || _roots.Count == 0) return;
                FolderNode root = FindBestRoot(path);
                if (root == null) return;
                _selected = root;
                RebuildRows();
                EnsureNodeVisible(root);
                Invalidate();
                RaiseSelectionChanged();

                List<string> segments = RelativeSegments(path, root.Path);
                if (segments.Count == 0)
                {
                    root.Expanded = true;
                    if (!root.Loaded) await LoadNodeAsync(root);
                    if (!_disposed)
                    {
                        _selected = root;
                        RebuildRows();
                        EnsureNodeVisible(root);
                        Invalidate();
                        RaiseSelectionChanged();
                    }
                    return;
                }

                FolderNode node = root;
                for (int i = 0; i < segments.Count; i++)
                {
                    if (_disposed) return;
                    if (!node.Loaded)
                    {
                        node.Expanded = true;
                        bool loaded = await LoadNodeAsync(node);
                        if (_disposed) return;
                        if (!loaded)
                        {
                            _selected = node;
                            RebuildRows();
                            EnsureNodeVisible(node);
                            Invalidate();
                            RaiseSelectionChanged();
                            return;
                        }
                    }
                    node.Expanded = true;
                    FolderNode child = FindChild(node, segments[i]);
                    if (child == null)
                    {
                        _selected = node;
                        RebuildRows();
                        EnsureNodeVisible(node);
                        Invalidate();
                        RaiseSelectionChanged();
                        return;
                    }
                    node = child;
                    _selected = node;
                    RebuildRows();
                    EnsureNodeVisible(node);
                    Invalidate();
                    RaiseSelectionChanged();
                }
            }

            private async Task<bool> LoadNodeAsync(FolderNode node)
            {
                if (_disposed || node == null) return false;
                if (node.Loaded) return string.IsNullOrEmpty(node.Error);
                if (node.Loading) return false;
                node.Loading = true;
                RebuildRows();
                Invalidate();
                try
                {
                    List<FolderTreeItem> items = await _loadChildren(node.Path);
                    if (_disposed) return false;
                    node.Children.Clear();
                    if (items != null)
                    {
                        items.Sort(delegate(FolderTreeItem a, FolderTreeItem b)
                        {
                            return StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                        });
                        for (int i = 0; i < items.Count; i++)
                        {
                            FolderNode child = new FolderNode();
                            child.Name = items[i].Name;
                            child.Path = items[i].Path;
                            child.Depth = node.Depth + 1;
                            child.Parent = node;
                            node.Children.Add(child);
                        }
                    }
                    node.Loaded = true;
                    node.Error = "";
                    return true;
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
                catch (Exception ex)
                {
                    if (_disposed) return false;
                    node.Children.Clear();
                    node.Loaded = true;
                    node.Error = ex.Message;
                    return false;
                }
                finally
                {
                    node.Loading = false;
                    if (!_disposed)
                    {
                        RebuildRows();
                        Invalidate();
                    }
                }
            }

            private FolderNode FindBestRoot(string path)
            {
                if (string.IsNullOrEmpty(path)) return null;
                FolderNode best = null;
                for (int i = 0; i < _roots.Count; i++)
                {
                    if (IsSameOrInside(path, _roots[i].Path) && (best == null || _roots[i].Path.Length > best.Path.Length))
                    {
                        best = _roots[i];
                    }
                }
                return best;
            }

            private static FolderNode FindChild(FolderNode parent, string name)
            {
                for (int i = 0; i < parent.Children.Count; i++)
                {
                    if (string.Equals(parent.Children[i].Name, name, StringComparison.OrdinalIgnoreCase)) return parent.Children[i];
                }
                return null;
            }

            private static string TrimSeparators(string path)
            {
                if (string.IsNullOrEmpty(path) || path == "/" || path == "\\") return path ?? "";
                return path.TrimEnd('\\', '/');
            }

            private static bool IsSameOrInside(string path, string root)
            {
                string p = TrimSeparators(path);
                string r = TrimSeparators(root);
                if (p.Length == 0 || r.Length == 0) return false;
                if (string.Equals(p, r, StringComparison.OrdinalIgnoreCase)) return true;
                string prefix = r == "/" ? "/" : (r.EndsWith("\\", StringComparison.Ordinal) ? r : r + "\\");
                return p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            }

            private static List<string> RelativeSegments(string path, string root)
            {
                List<string> result = new List<string>();
                string p = TrimSeparators(path);
                string r = TrimSeparators(root);
                if (string.Equals(p, r, StringComparison.OrdinalIgnoreCase)) return result;
                string relative;
                if (r == "/")
                {
                    if (!p.StartsWith("/", StringComparison.Ordinal)) return result;
                    relative = p.Substring(1);
                }
                else
                {
                    string prefix = r.EndsWith("\\", StringComparison.Ordinal) ? r : r + "\\";
                    if (!p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return result;
                    relative = p.Substring(prefix.Length);
                }
                string[] parts = relative.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++) result.Add(parts[i]);
                return result;
            }

            private void RaiseSelectionChanged()
            {
                EventHandler handler = SelectionChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }

            private int RowHeight
            {
                get { return Ui.S(44); }
            }

            private int Pad
            {
                get { return Ui.S(6); }
            }

            private int ChevronWidth
            {
                get { return Ui.S(26); }
            }

            private int Indent
            {
                get { return Ui.S(20); }
            }

            private int VisibleRowCount
            {
                get
                {
                    int height = Height - 2 * Pad;
                    if (height <= 0) return 1;
                    return Math.Max(1, height / Math.Max(1, RowHeight));
                }
            }

            private int MaxTopRow
            {
                get { return Math.Max(0, _rows.Count - VisibleRowCount); }
            }

            private void RebuildRows()
            {
                _rows.Clear();
                for (int i = 0; i < _roots.Count; i++) AddRows(_roots[i], 0);
                SyncScrollBar();
            }

            private void AddRows(FolderNode node, int depth)
            {
                TreeRow row = new TreeRow();
                row.Node = node;
                row.Depth = depth;
                _rows.Add(row);
                if (!node.Expanded) return;
                if (node.Loading)
                {
                    AddPlaceholder("Loading...", depth + 1, false);
                    return;
                }
                if (!string.IsNullOrEmpty(node.Error))
                {
                    AddPlaceholder(node.Error, depth + 1, true);
                    return;
                }
                if (node.Loaded && node.Children.Count == 0)
                {
                    AddPlaceholder("No subfolders", depth + 1, false);
                    return;
                }
                for (int i = 0; i < node.Children.Count; i++) AddRows(node.Children[i], depth + 1);
            }

            private void AddPlaceholder(string text, int depth, bool isError)
            {
                TreeRow row = new TreeRow();
                row.Text = text;
                row.Depth = depth;
                row.IsError = isError;
                _rows.Add(row);
            }

            private int RowIndexOf(FolderNode node)
            {
                if (node == null) return -1;
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (_rows[i].Node == node) return i;
                }
                return -1;
            }

            private int SelectedRowIndex
            {
                get { return RowIndexOf(_selected); }
            }

            private void SyncScrollBar()
            {
                if (_scrollBar == null) return;
                _updatingScroll = true;
                try
                {
                    int max = MaxTopRow;
                    if (_topRow > max) _topRow = max;
                    if (_topRow < 0) _topRow = 0;
                    _scrollBar.Minimum = 0;
                    _scrollBar.Maximum = max;
                    _scrollBar.LargeChange = Math.Max(1, VisibleRowCount);
                    _scrollBar.Value = _topRow;
                    _scrollBar.Visible = max > 0;
                    if (_scrollBar.Visible)
                    {
                        int scrollWidth = Ui.S(22);
                        _scrollBar.Bounds = new Rectangle(Width - Pad - scrollWidth, Pad + Ui.S(2), scrollWidth,
                            Math.Max(10, Height - 2 * Pad - Ui.S(4)));
                    }
                }
                finally
                {
                    _updatingScroll = false;
                }
            }

            private void EnsureNodeVisible(FolderNode node)
            {
                int index = RowIndexOf(node);
                if (index < 0) return;
                int visible = VisibleRowCount;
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
                int y = location.Y - Pad;
                if (y < 0) return -1;
                int offset = y / Math.Max(1, RowHeight);
                if (offset < 0 || offset >= VisibleRowCount) return -1;
                int index = _topRow + offset;
                return index >= 0 && index < _rows.Count ? index : -1;
            }

            private bool InChevron(int index, Point location)
            {
                if (index < 0 || index >= _rows.Count) return false;
                FolderNode node = _rows[index].Node;
                if (node == null || !node.HasChildren) return false;
                int y = Pad + (index - _topRow) * RowHeight;
                int x = Pad + Ui.S(10) + node.Depth * Indent;
                return location.X >= x && location.X <= x + ChevronWidth
                    && location.Y >= y && location.Y <= y + RowHeight;
            }

            private async void ToggleNodeAsync(FolderNode node)
            {
                if (node == null || _disposed || node.Loading) return;
                if (!node.Loaded)
                {
                    node.Expanded = true;
                    bool loaded = await LoadNodeAsync(node);
                    if (_disposed) return;
                    if (!loaded && string.IsNullOrEmpty(node.Error)) node.Expanded = false;
                    RebuildRows();
                    EnsureNodeVisible(node);
                    Invalidate();
                    return;
                }
                node.Expanded = !node.Expanded;
                RebuildRows();
                EnsureNodeVisible(node);
                Invalidate();
            }

            private void SelectNode(FolderNode node)
            {
                if (node == null) return;
                bool changed = _selected != node;
                _selected = node;
                RebuildRows();
                EnsureNodeVisible(node);
                Invalidate();
                if (changed) RaiseSelectionChanged();
            }

            private void MoveSelection(int direction)
            {
                if (_rows.Count == 0) return;
                int index = SelectedRowIndex;
                int next = index < 0 ? (direction > 0 ? -1 : _rows.Count) : index;
                for (int step = 0; step < _rows.Count; step++)
                {
                    next += direction;
                    if (next < 0 || next >= _rows.Count) return;
                    if (_rows[next].Node != null)
                    {
                        SelectNode(_rows[next].Node);
                        return;
                    }
                }
            }

            protected override bool IsInputKey(Keys keyData)
            {
                if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Left || keyData == Keys.Right
                    || keyData == Keys.Home || keyData == Keys.End || keyData == Keys.PageUp || keyData == Keys.PageDown)
                    return true;
                return base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (_rows.Count == 0) return;
                if (e.KeyCode == Keys.Up) { e.Handled = true; MoveSelection(-1); }
                else if (e.KeyCode == Keys.Down) { e.Handled = true; MoveSelection(1); }
                else if (e.KeyCode == Keys.Home)
                {
                    e.Handled = true;
                    for (int i = 0; i < _rows.Count; i++)
                    {
                        if (_rows[i].Node != null) { SelectNode(_rows[i].Node); break; }
                    }
                }
                else if (e.KeyCode == Keys.End)
                {
                    e.Handled = true;
                    for (int i = _rows.Count - 1; i >= 0; i--)
                    {
                        if (_rows[i].Node != null) { SelectNode(_rows[i].Node); break; }
                    }
                }
                else if (e.KeyCode == Keys.PageUp) { e.Handled = true; MoveByPage(-1); }
                else if (e.KeyCode == Keys.PageDown) { e.Handled = true; MoveByPage(1); }
                else if (e.KeyCode == Keys.Right)
                {
                    e.Handled = true;
                    if (_selected != null && !_selected.Loading)
                    {
                        if (!_selected.Expanded || !_selected.Loaded)
                        {
                            ToggleNodeAsync(_selected);
                        }
                        else
                        {
                            int index = SelectedRowIndex;
                            for (int i = index + 1; i < _rows.Count; i++)
                            {
                                if (_rows[i].Node != null)
                                {
                                    SelectNode(_rows[i].Node);
                                    break;
                                }
                            }
                        }
                    }
                }
                else if (e.KeyCode == Keys.Left)
                {
                    e.Handled = true;
                    if (_selected != null)
                    {
                        if (_selected.Expanded)
                        {
                            _selected.Expanded = false;
                            RebuildRows();
                            EnsureNodeVisible(_selected);
                            Invalidate();
                        }
                        else if (_selected.Parent != null)
                        {
                            SelectNode(_selected.Parent);
                        }
                    }
                }
            }

            private void MoveByPage(int direction)
            {
                int count = Math.Max(1, VisibleRowCount - 1);
                for (int i = 0; i < count; i++) MoveSelection(direction);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int row = RowAt(e.Location);
                bool realRow = row >= 0 && _rows[row].Node != null;
                if (row != _hoverRow)
                {
                    _hoverRow = row;
                    Invalidate();
                }
                Cursor = realRow ? Cursors.Hand : Cursors.Default;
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
                int index = RowAt(e.Location);
                if (index < 0) return;
                TreeRow row = _rows[index];
                if (row.Node == null) return;
                bool changed = _selected != row.Node;
                _selected = row.Node;
                if (changed) RaiseSelectionChanged();
                bool onChevron = InChevron(index, e.Location);
                if (e.Clicks >= 2)
                {
                    if (!onChevron && !row.Node.Loading) ToggleNodeAsync(row.Node);
                }
                else if (onChevron && !row.Node.Loading)
                {
                    ToggleNodeAsync(row.Node);
                }
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                if (MaxTopRow <= 0) return;
                int step = 3 * Math.Sign(e.Delta);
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

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                SyncScrollBar();
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                ThemePalette p = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                RectangleF card = new RectangleF(Ui.S(1), Ui.S(1), Width - Ui.S(2), Height - Ui.S(2));
                if (card.Width <= 2 || card.Height <= 2) return;
                Ui.DrawRounded(g, card, Ui.Sf(12f), p.Input, p.Border, Ui.Sf(1f));
                if (_rows.Count == 0)
                {
                    Ui.DrawText(g, "No folders", Ui.Body, p.TextMuted,
                        new RectangleF(Ui.S(12), 0, Math.Max(0, Width - Ui.S(24)), Height), StringAlignment.Center, StringAlignment.Center, false);
                    return;
                }

                GraphicsState state = g.Save();
                try
                {
                    g.SetClip(card, CombineMode.Replace);
                    int scrollReserve = _scrollBar.Visible ? Ui.S(30) : 0;
                    int first = Math.Max(0, _topRow);
                    int last = Math.Min(_rows.Count, _topRow + VisibleRowCount + 1);
                    for (int index = first; index < last; index++)
                    {
                        int y = Pad + (index - _topRow) * RowHeight;
                        if (y + RowHeight < 0 || y > Height) continue;
                        TreeRow row = _rows[index];
                        RectangleF rowRect = new RectangleF(Pad + Ui.S(2), y + Ui.S(1),
                            Width - 2 * Pad - Ui.S(4) - scrollReserve, RowHeight - Ui.S(2));
                        if (row.Node != null)
                        {
                            bool selected = row.Node == _selected;
                            if (selected) Ui.FillRounded(g, rowRect, Ui.Sf(8f), p.AccentSoft);
                            else if (index == _hoverRow) Ui.FillRounded(g, rowRect, Ui.Sf(8f), p.MenuHover);
                            int chevronX = Pad + Ui.S(10) + row.Node.Depth * Indent;
                            float chevronSize = Ui.Sf(15f);
                            if (row.Node.HasChildren)
                            {
                                AppIcons.Draw(g, row.Node.Expanded ? AppIcon.ChevronDown : AppIcon.ChevronRight,
                                    new RectangleF(chevronX + Ui.S(4), y + (RowHeight - chevronSize) / 2f, chevronSize, chevronSize),
                                    selected ? p.Accent : p.TextSecondary, 2f);
                            }
                            int iconX = chevronX + ChevronWidth;
                            float folderSize = Ui.Sf(18f);
                            AppIcons.Draw(g, AppIcon.Folder,
                                new RectangleF(iconX, y + (RowHeight - folderSize) / 2f, folderSize, folderSize),
                                p.Accent, 1.8f);
                            int textX = iconX + Ui.S(24);
                            int textWidth = Math.Max(0, Width - textX - Pad - Ui.S(8) - scrollReserve);
                            Ui.DrawText(g, row.Node.Name, Ui.Body, p.Text,
                                new RectangleF(textX, y, textWidth, RowHeight), StringAlignment.Near, StringAlignment.Center, true);
                        }
                        else
                        {
                            int textX = Pad + Ui.S(10) + row.Depth * Indent + ChevronWidth;
                            Color color = row.IsError ? p.Danger : p.TextMuted;
                            Ui.DrawText(g, row.Text, Ui.Small, color,
                                new RectangleF(textX, y, Math.Max(0, Width - textX - Pad - Ui.S(8) - scrollReserve), RowHeight),
                                StringAlignment.Near, StringAlignment.Center, true);
                        }
                    }
                }
                finally
                {
                    g.Restore(state);
                }
            }
        }

        private readonly bool _isRemote;
        private readonly string _currentPath;
        private readonly FtpClientService _client;
        private readonly CancellationTokenSource _cts;
        private readonly FolderTreeView _tree;
        private readonly FlatButton _selectButton;
        private readonly FlatButton _cancelButton;
        private readonly Label _selectedLabel;
        private readonly int _pad;
        private bool _closing;

        public bool IsInitialized { get; private set; }

        private FolderTreeDialog(bool remote, string currentPath, FtpClientService client)
        {
            _isRemote = remote;
            _currentPath = currentPath ?? "";
            _client = client;
            if (remote && client == null) throw new ArgumentNullException("client");
            _cts = new CancellationTokenSource();

            Text = remote ? "Choose remote folder" : "Choose local folder";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Ui.SetIcon(this);
            ClientSize = new Size(Ui.S(580), Ui.S(660));

            _pad = Ui.S(20);
            _tree = new FolderTreeView(LoadChildrenAsync);
            _tree.Bounds = new Rectangle(_pad, Ui.S(66),
                ClientSize.Width - 2 * _pad, ClientSize.Height - Ui.S(66) - Ui.S(102));
            _tree.SelectionChanged += delegate { UpdateSelectionUi(); };
            Controls.Add(_tree);

            _selectedLabel = new Label();
            _selectedLabel.AutoSize = false;
            _selectedLabel.BackColor = ThemeManager.Current.Window;
            _selectedLabel.ForeColor = ThemeManager.Current.TextSecondary;
            _selectedLabel.Font = Ui.Body;
            _selectedLabel.TextAlign = ContentAlignment.MiddleLeft;
            _selectedLabel.AutoEllipsis = true;
            _selectedLabel.UseMnemonic = false;
            _selectedLabel.Text = "No folder selected";
            _selectedLabel.Bounds = new Rectangle(_pad, ClientSize.Height - Ui.S(88),
                ClientSize.Width - 2 * _pad, Ui.S(22));
            Controls.Add(_selectedLabel);

            _cancelButton = new FlatButton();
            _cancelButton.Text = "Cancel";
            _cancelButton.Style = ButtonStyle.Secondary;
            _cancelButton.Height = Ui.S(44);
            _cancelButton.Width = Ui.S(108);
            _cancelButton.BackColor = ThemeManager.Current.Window;
            _cancelButton.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            Controls.Add(_cancelButton);

            _selectButton = new FlatButton();
            _selectButton.Text = "Select folder";
            _selectButton.Icon = AppIcon.Check;
            _selectButton.Style = ButtonStyle.Primary;
            _selectButton.Height = Ui.S(44);
            _selectButton.Width = Math.Max(Ui.S(150), Ui.MeasureTextWidth(_selectButton.Text, Ui.ButtonFont) + Ui.S(62));
            _selectButton.BackColor = ThemeManager.Current.Window;
            _selectButton.Enabled = false;
            _selectButton.Click += delegate { AcceptSelection(); };
            Controls.Add(_selectButton);

            int buttonTop = ClientSize.Height - Ui.S(56);
            _selectButton.Location = new Point(ClientSize.Width - _pad - _selectButton.Width, buttonTop);
            _cancelButton.Location = new Point(_selectButton.Left - Ui.S(10) - _cancelButton.Width, buttonTop);
            ActiveControl = _tree;
        }

        public static string Choose(Control owner, bool remote, string currentPath, FtpClientService client)
        {
            using (FolderTreeDialog dialog = new FolderTreeDialog(remote, currentPath, client))
            {
                Form ownerForm = owner == null ? null : owner.FindForm();
                DialogResult result = ownerForm != null && ownerForm.Visible && ownerForm.IsHandleCreated
                    ? dialog.ShowDialog(ownerForm)
                    : dialog.ShowDialog();
                return result == DialogResult.OK ? dialog._tree.SelectedPath : null;
            }
        }

        private async Task<List<FolderTreeItem>> LoadChildrenAsync(string path)
        {
            CancellationToken token = _cts.Token;
            if (_isRemote)
            {
                FtpClientService client = _client;
                return await Task.Run(delegate
                {
                    List<FileEntry> entries = client.ListDirectory(path, token);
                    List<FolderTreeItem> items = new List<FolderTreeItem>();
                    for (int i = 0; i < entries.Count; i++)
                    {
                        FileEntry entry = entries[i];
                        if (!entry.IsDirectory) continue;
                        if (!FtpClientService.IsValidRemoteName(entry.Name)) continue;
                        FolderTreeItem item = new FolderTreeItem();
                        item.Name = entry.Name;
                        item.Path = FtpClientService.CombineRemoteDirectory(path, entry.Name);
                        items.Add(item);
                    }
                    return items;
                }, token);
            }
            return await Task.Run(delegate
            {
                DirectoryInfo directory = new DirectoryInfo(path);
                DirectoryInfo[] children = directory.GetDirectories();
                List<FolderTreeItem> items = new List<FolderTreeItem>();
                for (int i = 0; i < children.Length; i++)
                {
                    try
                    {
                        if ((children[i].Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        FolderTreeItem item = new FolderTreeItem();
                        item.Name = children[i].Name;
                        item.Path = children[i].FullName;
                        items.Add(item);
                    }
                    catch
                    {
                    }
                }
                return items;
            }, token);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _tree.Focus();
            try
            {
                await InitializeAsync();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (!_closing) Dialogs.Error(this, "Could not load the folder tree", ex.Message);
            }
        }

        private async Task InitializeAsync()
        {
            try
            {
                if (_isRemote)
                {
                    _tree.AddRoot("/", "/");
                }
                else
                {
                    AddLocalRoots();
                }
                await _tree.RevealPathAsync(_currentPath);
            }
            finally
            {
                IsInitialized = true;
            }
        }

        private void AddLocalRoots()
        {
            List<string> added = new List<string>();
            DriveInfo[] drives = null;
            try { drives = DriveInfo.GetDrives(); } catch { }
            if (drives != null)
            {
                for (int i = 0; i < drives.Length; i++)
                {
                    try
                    {
                        if (!drives[i].IsReady) continue;
                        AddLocalRoot(drives[i].Name, added);
                    }
                    catch
                    {
                    }
                }
            }
            string currentRoot = "";
            try { currentRoot = Path.GetPathRoot(_currentPath) ?? ""; } catch { }
            if (!string.IsNullOrEmpty(currentRoot) && Directory.Exists(currentRoot) && !ContainsPath(added, currentRoot))
            {
                _tree.AddRoot(currentRoot, currentRoot);
            }
        }

        private void AddLocalRoot(string path, List<string> added)
        {
            if (string.IsNullOrEmpty(path) || ContainsPath(added, path)) return;
            added.Add(path);
            _tree.AddRoot(path, path);
        }

        private static bool ContainsPath(List<string> paths, string candidate)
        {
            for (int i = 0; i < paths.Count; i++)
            {
                if (LocalFileCopy.IsSamePath(paths[i], candidate)) return true;
            }
            return false;
        }

        private void UpdateSelectionUi()
        {
            if (_closing || _tree == null || _selectedLabel == null || _selectButton == null) return;
            string path = _tree.SelectedPath;
            _selectedLabel.Text = string.IsNullOrEmpty(path) ? "No folder selected" : "Selected: " + path;
            _selectButton.Enabled = !string.IsNullOrEmpty(path);
        }

        private void AcceptSelection()
        {
            if (_tree == null || string.IsNullOrEmpty(_tree.SelectedPath)) return;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            }
            if (keyData == Keys.Enter && _tree != null && _tree.ContainsFocus)
            {
                AcceptSelection();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _closing = true;
            try { _cts.Cancel(); } catch { }
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _cts != null)
            {
                try { _cts.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Ui.DrawText(g, _isRemote ? "Remote folders" : "Local folders", Ui.Subheading, p.Text,
                new RectangleF(_pad, Ui.S(14), ClientSize.Width - 2 * _pad, Ui.S(24)), StringAlignment.Near, StringAlignment.Center, false);
            Ui.DrawText(g, "Expand folders and select one to open in this pane.", Ui.Small, p.TextSecondary,
                new RectangleF(_pad, Ui.S(38), ClientSize.Width - 2 * _pad, Ui.S(20)), StringAlignment.Near, StringAlignment.Center, true);
        }
    }
}
