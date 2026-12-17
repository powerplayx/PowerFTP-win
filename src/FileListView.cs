using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PowerFTP
{
    /// <summary>
    /// Owner-drawn file list with large rows, per-row check boxes for touch-friendly
    /// multi-selection, a sortable header, keyboard support and a broad scrollbar.
    /// </summary>
    public sealed class FileListView : Control, IThemed
    {
        private readonly TouchScrollBar _scrollBar;
        private readonly HorizontalScrollBarEx _hScrollBar;
        private readonly HashSet<FileEntry> _checkedItems = new HashSet<FileEntry>();
        private List<FileEntry> _items = new List<FileEntry>();
        private List<FileEntry> _view = new List<FileEntry>();
        private string _filterQuery = "";
        private FileEntry _selected;
        private string _sortColumn = "Name";
        private bool _sortAscending = true;
        private bool _remoteColumns;
        private int _topRow;
        private int _hoverRow = -1;
        private bool _busy;
        private string _emptyTitle = "This folder is empty";
        private string _emptyHint = "";
        private bool _updatingScroll;
        private bool _dropHighlight;
        private string _dropText = "Drop to upload";
        private readonly Timer _longPressTimer;
        private bool _longPressArmed;
        private Point _longPressStart;
        private Point _longPressScreen;
        private int _nameColumnWidth;
        private int _extensionColumnWidth;
        private int _permissionColumnWidth;
        private int _ownerColumnWidth;
        private int _sizeColumnWidth;
        private int _modifiedColumnWidth;
        private bool _autoColumns = true;
        private int _horizontalOffset;
        private bool _resizingColumn;
        private string _resizeColumn = "";
        private int _resizeStartX;
        private int _resizeStartWidth;

        public event EventHandler SelectionChanged;
        public event EventHandler CheckedChanged;
        public event Action<FileEntry> Activated;
        public event Action<Point> ContextMenuRequested;

        public FileListView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            BackColor = ThemeManager.Current.Surface;
            Font = Ui.Body;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "File list";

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

            _hScrollBar = new HorizontalScrollBarEx();
            _hScrollBar.Visible = false;
            _hScrollBar.BackColor = ThemeManager.Current.Input;
            _hScrollBar.ValueChanged += delegate
            {
                if (_updatingScroll) return;
                _horizontalOffset = _hScrollBar.Value;
                Invalidate();
            };
            Controls.Add(_hScrollBar);

            _nameColumnWidth = Ui.S(64);
            _extensionColumnWidth = Ui.S(92);
            _permissionColumnWidth = Ui.S(78);
            _ownerColumnWidth = Ui.S(64);
            _sizeColumnWidth = Ui.S(68);
            _modifiedColumnWidth = Ui.S(88);

            _longPressTimer = new Timer();
            _longPressTimer.Interval = 550;
            _longPressTimer.Tick += delegate { OnLongPressTimer(); };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _longPressTimer != null)
            {
                _longPressTimer.Stop();
                _longPressTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        public void ApplyTheme()
        {
            BackColor = ThemeManager.Current.Surface;
            _scrollBar.BackColor = ThemeManager.Current.Input;
            _scrollBar.ApplyTheme();
            _hScrollBar.BackColor = ThemeManager.Current.Input;
            _hScrollBar.ApplyTheme();
            Invalidate();
        }

        public void SetDropHighlight(bool highlight, string dropText)
        {
            bool changed = _dropHighlight != highlight;
            if (highlight && !string.IsNullOrEmpty(dropText) && !string.Equals(_dropText, dropText, StringComparison.Ordinal))
            {
                _dropText = dropText;
                changed = true;
            }
            _dropHighlight = highlight;
            if (changed) Invalidate();
        }

        // ---------- geometry ----------
        private int RowHeight { get { return Ui.S(46); } }
        private int HeaderHeight { get { return Ui.S(38); } }
        private int CardPadding { get { return Ui.S(1); } }
        private int CheckBoxSize { get { return Ui.S(24); } }
        private int HeaderBoxSize { get { return Ui.S(22); } }
        private int ScrollWidth { get { return Ui.S(26); } }
        private int HorizontalScrollHeight { get { return Ui.S(24); } }
        private int MinimumNameWidth { get { return Ui.S(64); } }

        private Rectangle CardRect
        {
            get { return new Rectangle(CardPadding, CardPadding, Math.Max(0, Width - 2 * CardPadding), Math.Max(0, Height - 2 * CardPadding)); }
        }

        private Rectangle HeaderRect
        {
            get
            {
                Rectangle card = CardRect;
                return new Rectangle(card.X, card.Y, card.Width, Math.Min(HeaderHeight, card.Height));
            }
        }

        private Rectangle BodyRect
        {
            get
            {
                Rectangle card = CardRect;
                Rectangle header = HeaderRect;
                return new Rectangle(card.X, header.Bottom, card.Width, Math.Max(0, card.Bottom - header.Bottom));
            }
        }

        private Rectangle RowsRect
        {
            get
            {
                Rectangle body = BodyRect;
                if (_hScrollBar != null && _hScrollBar.Visible)
                {
                    body.Height = Math.Max(0, body.Height - HorizontalScrollHeight - Ui.S(8));
                }
                return body;
            }
        }

        private int VisibleRowCount
        {
            get { return Math.Max(1, RowsRect.Height / RowHeight); }
        }

        private int MaxTopRow
        {
            get { return Math.Max(0, _view.Count - VisibleRowCount); }
        }

        private int CheckX { get { return CardRect.X + Ui.S(14); } }

        private int RowRight
        {
            get
            {
                int right = CardRect.Right - Ui.S(8);
                if (_scrollBar.Visible) right -= ScrollWidth + Ui.S(4);
                return right;
            }
        }

        private int DataLeft { get { return CheckX + CheckBoxSize + Ui.S(12); } }
        private int NameX { get { return DataLeft - _horizontalOffset; } }
        private int NameTextX { get { return NameX + Ui.S(32); } }
        private bool ShowExtensionColumn { get { return true; } }
        private int TailColumnWidth
        {
            get
            {
                int width = _extensionColumnWidth + _sizeColumnWidth + _modifiedColumnWidth;
                if (_remoteColumns) width += _permissionColumnWidth + _ownerColumnWidth;
                return width;
            }
        }
        private int AvailableDataWidth
        {
            get { return Math.Max(0, RowRight - DataLeft); }
        }
        private int EffectiveNameWidth
        {
            get
            {
                if (_autoColumns)
                {
                    int fitted = AvailableDataWidth - TailColumnWidth;
                    if (fitted < MinimumNameWidth) fitted = MinimumNameWidth;
                    return fitted;
                }
                return Math.Max(MinimumNameWidth, _nameColumnWidth);
            }
        }
        private int ExtensionX { get { return NameX + EffectiveNameWidth; } }
        private int PermissionX { get { return ExtensionX + _extensionColumnWidth; } }
        private int OwnerX { get { return PermissionX + _permissionColumnWidth; } }
        private int SizeX { get { return _remoteColumns ? OwnerX + _ownerColumnWidth : ExtensionX + _extensionColumnWidth; } }
        private int DateX { get { return SizeX + _sizeColumnWidth; } }
        private int NameRight
        {
            get { return ExtensionX - Ui.S(8); }
        }
        private int SizeRight { get { return DateX - Ui.S(8); } }
        private int ContentRight { get { return DateX + _modifiedColumnWidth; } }

        // ---------- public API ----------
        public int ItemCount { get { return _view.Count; } }
        public int TotalItemCount { get { return _items.Count; } }
        public bool HasFilter { get { return _filterQuery.Length > 0; } }
        public int CheckedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _view.Count; i++)
                {
                    if (_checkedItems.Contains(_view[i])) count++;
                }
                return count;
            }
        }
        public FileEntry SelectedEntry { get { return _selected; } }
        public string SortColumn { get { return _sortColumn; } }
        public bool SortAscending { get { return _sortAscending; } }

        public List<FileEntry> GetEntriesSnapshot()
        {
            return new List<FileEntry>(_items);
        }

        public void SetEmptyState(string title, string hint)
        {
            _emptyTitle = title ?? "";
            _emptyHint = hint ?? "";
            Invalidate();
        }

        public void SetBusy(bool busy)
        {
            _busy = busy;
            _hoverRow = -1;
            Invalidate();
        }

        public void SetItems(List<FileEntry> items)
        {
            _items = items ?? new List<FileEntry>();
            HashSet<FileEntry> present = new HashSet<FileEntry>();
            for (int i = 0; i < _items.Count; i++) present.Add(_items[i]);
            if (_selected != null && !present.Contains(_selected)) _selected = null;
            if (_checkedItems.Count > 0) _checkedItems.RemoveWhere(delegate(FileEntry entry) { return !present.Contains(entry); });
            _hoverRow = -1;
            _topRow = 0;
            EnsureSortColumnVisible();
            RebuildView();
            SyncScrollBars();
            if (EnsureSortColumnVisible())
            {
                RebuildView();
                SyncScrollBars();
            }
            Invalidate();
            RaiseSelectionChanged();
            RaiseCheckedChanged();
        }

        public void SetFilter(string query)
        {
            string normalized = (query ?? "").Trim();
            if (string.Equals(_filterQuery, normalized, StringComparison.Ordinal)) return;
            _filterQuery = normalized;
            bool selectionChanged = _selected != null && !MatchesFilter(_selected);
            RebuildView();
            if (_selected != null && !_view.Contains(_selected))
            {
                _selected = null;
                selectionChanged = true;
            }
            _hoverRow = -1;
            _topRow = 0;
            SyncScrollBars();
            Invalidate();
            if (selectionChanged) RaiseSelectionChanged();
        }

        public void SetSort(string column, bool ascending)
        {
            _sortColumn = column ?? "Name";
            _sortAscending = ascending;
            EnsureSortColumnVisible();
            RebuildView();
            SyncScrollBars();
            Invalidate();
        }

        public void SetRemoteColumns(bool remote)
        {
            if (_remoteColumns == remote) return;
            _remoteColumns = remote;
            bool changed = EnsureSortColumnVisible();
            if (changed) RebuildView();
            SyncScrollBars();
            Invalidate();
        }

        public List<FileEntry> GetActionEntries()
        {
            List<FileEntry> result = new List<FileEntry>();
            for (int i = 0; i < _view.Count; i++)
            {
                if (_checkedItems.Contains(_view[i])) result.Add(_view[i]);
            }
            if (result.Count == 0 && _selected != null && _view.Contains(_selected))
            {
                result.Add(_selected);
            }
            return result;
        }

        public void SelectAll()
        {
            if (_view.Count == 0) return;
            bool changed = false;
            for (int i = 0; i < _view.Count; i++)
            {
                if (_checkedItems.Add(_view[i])) changed = true;
            }
            Invalidate();
            if (changed) RaiseCheckedChanged();
        }

        public void UnselectAll()
        {
            bool selectionChanged = _selected != null && _view.Contains(_selected);
            bool checkedChanged = false;
            if (selectionChanged) _selected = null;
            for (int i = 0; i < _view.Count; i++)
            {
                if (_checkedItems.Remove(_view[i])) checkedChanged = true;
            }
            Invalidate();
            if (selectionChanged) RaiseSelectionChanged();
            if (checkedChanged) RaiseCheckedChanged();
        }

        public void ReverseSelection()
        {
            if (_view.Count == 0) return;
            HashSet<FileEntry> previousVisible = new HashSet<FileEntry>();
            for (int i = 0; i < _view.Count; i++)
            {
                if (_checkedItems.Contains(_view[i])) previousVisible.Add(_view[i]);
            }
            bool selectionChanged = _selected != null && _view.Contains(_selected);
            if (previousVisible.Count == 0 && selectionChanged)
            {
                previousVisible.Add(_selected);
            }
            bool checkedChanged = false;
            for (int i = 0; i < _view.Count; i++)
            {
                FileEntry entry = _view[i];
                if (previousVisible.Contains(entry))
                {
                    if (_checkedItems.Remove(entry)) checkedChanged = true;
                }
                else
                {
                    if (_checkedItems.Add(entry)) checkedChanged = true;
                }
            }
            _selected = null;
            Invalidate();
            if (selectionChanged) RaiseSelectionChanged();
            if (checkedChanged) RaiseCheckedChanged();
        }

        public void ClearSelectionAndChecks()
        {
            bool selectionChanged = _selected != null;
            bool checkedChanged = _checkedItems.Count > 0;
            _selected = null;
            _checkedItems.Clear();
            Invalidate();
            if (selectionChanged) RaiseSelectionChanged();
            if (checkedChanged) RaiseCheckedChanged();
        }

        public void SelectEntry(FileEntry entry)
        {
            if (entry == null) return;
            int index = _view.IndexOf(entry);
            if (index < 0) return;
            bool changed = _selected != entry;
            _selected = entry;
            EnsureRowVisible(index);
            Invalidate();
            if (changed) RaiseSelectionChanged();
        }

        // ---------- sorting ----------
        private void RebuildView()
        {
            _view = new List<FileEntry>(_items.Count);
            for (int i = 0; i < _items.Count; i++)
            {
                if (MatchesFilter(_items[i])) _view.Add(_items[i]);
            }
            _view.Sort(CompareEntries);
        }

        private bool MatchesFilter(FileEntry entry)
        {
            if (_filterQuery.Length == 0) return true;
            if (entry == null || string.IsNullOrEmpty(entry.Name)) return false;
            return entry.Name.IndexOf(_filterQuery, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private int CompareEntries(FileEntry a, FileEntry b)
        {
            if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
            int result;
            string column = _sortColumn ?? "Name";
            if (column == "Size")
            {
                result = a.Size.CompareTo(b.Size);
            }
            else if (column == "Modified")
            {
                result = a.Modified.CompareTo(b.Modified);
            }
            else if (column == "Extension")
            {
                result = LogicalCompare(a.FileExtension, b.FileExtension);
            }
            else if (column == "Permission")
            {
                result = LogicalCompare(a.Permission, b.Permission);
            }
            else if (column == "Owner")
            {
                result = LogicalCompare(a.Owner, b.Owner);
            }
            else
            {
                result = LogicalCompare(a.Name, b.Name);
            }
            if (result == 0) result = LogicalCompare(a.Name, b.Name);
            if (!_sortAscending) result = -result;
            if (a.IsDirectory == b.IsDirectory && column != "Name" && !_sortAscending)
            {
                // Keep the tie-break by name ascending even when the primary sort is descending.
                if (column == "Size" && a.Size == b.Size) return LogicalCompare(a.Name, b.Name);
                if (column == "Modified" && a.Modified == b.Modified) return LogicalCompare(a.Name, b.Name);
                if (column == "Extension" && LogicalCompare(a.FileExtension, b.FileExtension) == 0) return LogicalCompare(a.Name, b.Name);
                if (column == "Permission" && LogicalCompare(a.Permission, b.Permission) == 0) return LogicalCompare(a.Name, b.Name);
                if (column == "Owner" && LogicalCompare(a.Owner, b.Owner) == 0) return LogicalCompare(a.Name, b.Name);
            }
            return result;
        }

        private static int LogicalCompare(string a, string b)
        {
            try
            {
                return StrCmpLogicalW(a ?? "", b ?? "");
            }
            catch
            {
                return StringComparer.OrdinalIgnoreCase.Compare(a, b);
            }
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int StrCmpLogicalW(string x, string y);

        private void ToggleSort(string column)
        {
            if (string.Equals(_sortColumn, column, StringComparison.Ordinal))
            {
                _sortAscending = !_sortAscending;
            }
            else
            {
                _sortColumn = column;
                _sortAscending = column == "Name" || column == "Extension" || column == "Permission" || column == "Owner";
            }
            RebuildView();
            _topRow = Math.Min(_topRow, MaxTopRow);
            SyncScrollBars();
            Invalidate();
        }

        private bool IsSortColumnAvailable(string column)
        {
            if (column == "Permission" || column == "Owner") return _remoteColumns;
            if (column == "Extension") return !_remoteColumns || ShowExtensionColumn;
            return true;
        }

        private bool EnsureSortColumnVisible()
        {
            if (IsSortColumnAvailable(_sortColumn ?? "Name")) return false;
            _sortColumn = "Name";
            _sortAscending = true;
            return true;
        }

        // ---------- scrolling ----------
        private int AvailableDataWidthFor(bool verticalScroll)
        {
            int right = CardRect.Right - Ui.S(8);
            if (verticalScroll) right -= ScrollWidth + Ui.S(4);
            return Math.Max(0, right - DataLeft);
        }

        private bool NeedsHorizontalScrollFor(bool verticalScroll)
        {
            int available = AvailableDataWidthFor(verticalScroll);
            if (_autoColumns)
            {
                return available - TailColumnWidth < MinimumNameWidth;
            }
            return Math.Max(MinimumNameWidth, _nameColumnWidth) + TailColumnWidth > available;
        }

        private void SyncScrollBars()
        {
            if (_scrollBar == null) return;
            _updatingScroll = true;
            try
            {
                bool hVisible = _hScrollBar != null && _hScrollBar.Visible;
                bool vVisible = _scrollBar.Visible;
                for (int pass = 0; pass < 4; pass++)
                {
                    bool nextH = NeedsHorizontalScrollFor(vVisible);
                    int rowsHeight = Math.Max(0, BodyRect.Height - (nextH ? HorizontalScrollHeight + Ui.S(8) : 0));
                    int rows = Math.Max(1, rowsHeight / RowHeight);
                    bool nextV = !_busy && _view.Count > rows;
                    if (nextH == hVisible && nextV == vVisible) break;
                    hVisible = nextH;
                    vVisible = nextV;
                }
                if (_hScrollBar != null) _hScrollBar.Visible = hVisible;
                _scrollBar.Visible = vVisible;

                int visible = VisibleRowCount;
                int maxTop = _busy ? 0 : MaxTopRow;
                if (_topRow > maxTop) _topRow = maxTop;
                if (_topRow < 0) _topRow = 0;
                _scrollBar.Minimum = 0;
                _scrollBar.Maximum = maxTop;
                _scrollBar.LargeChange = Math.Max(1, visible);
                _scrollBar.Value = _topRow;

                int viewport = Math.Max(0, RowRight - DataLeft);
                int content = EffectiveNameWidth + TailColumnWidth;
                int maxH = Math.Max(0, content - viewport);
                if (_horizontalOffset < 0) _horizontalOffset = 0;
                if (_horizontalOffset > maxH) _horizontalOffset = maxH;
                if (_hScrollBar != null)
                {
                    _hScrollBar.Minimum = 0;
                    _hScrollBar.Maximum = maxH;
                    _hScrollBar.LargeChange = Math.Max(1, viewport);
                    _hScrollBar.Value = _horizontalOffset;
                }

                if (_scrollBar.Visible)
                {
                    Rectangle rows = RowsRect;
                    _scrollBar.Bounds = new Rectangle(
                        CardRect.Right - Ui.S(4) - ScrollWidth,
                        rows.Top + Ui.S(4),
                        ScrollWidth,
                        Math.Max(10, rows.Height - Ui.S(8)));
                }
                if (_hScrollBar != null && _hScrollBar.Visible)
                {
                    int width = CardRect.Width - Ui.S(8) - (vVisible ? ScrollWidth + Ui.S(4) : 0);
                    _hScrollBar.Bounds = new Rectangle(
                        CardRect.X + Ui.S(4),
                        BodyRect.Bottom - Ui.S(4) - HorizontalScrollHeight,
                        Math.Max(10, width),
                        HorizontalScrollHeight);
                }
            }
            finally
            {
                _updatingScroll = false;
            }
        }

        private void EnsureRowVisible(int index)
        {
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SyncScrollBars();
            if (EnsureSortColumnVisible())
            {
                RebuildView();
                SyncScrollBars();
            }
            Invalidate();
        }

        // ---------- painting ----------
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
                using (SolidBrush bodyBrush = new SolidBrush(p.Input))
                {
                    g.FillPath(bodyBrush, cardPath);
                }

                // Header background (rounded only at the top).
                Rectangle header = HeaderRect;
                using (GraphicsPath headerPath = Ui.TopRoundedRect(header, radius))
                using (SolidBrush headerBrush = new SolidBrush(p.Header))
                {
                    g.FillPath(headerBrush, headerPath);
                }
                using (Pen divider = new Pen(p.Border, Ui.Sf(1f)))
                {
                    g.DrawLine(divider, card.X, header.Bottom, card.Right, header.Bottom);
                }
                DrawHeader(g, p, header);

                // Rows clipped to the card below the header.
                Rectangle body = RowsRect;
                using (Region bodyRegion = new Region(cardPath))
                {
                    bodyRegion.Intersect(body);
                    GraphicsState state = g.Save();
                    g.SetClip(bodyRegion, CombineMode.Replace);
                    if (_busy)
                    {
                        DrawEmptyState(g, p, body, "Loading...", "Please wait.", true);
                    }
                    else if (_view.Count == 0)
                    {
                        string emptyTitle = _emptyTitle;
                        string emptyHint = _emptyHint;
                        if (_items.Count > 0 && _filterQuery.Length > 0)
                        {
                            emptyTitle = "No matching items";
                            emptyHint = "Clear the filter or try a different name.";
                        }
                        DrawEmptyState(g, p, body, emptyTitle, emptyHint, false);
                    }
                    else
                    {
                        DrawRows(g, p, body);
                    }

                    if (_dropHighlight)
                    {
                        using (SolidBrush overlay = new SolidBrush(Color.FromArgb(36, p.Accent)))
                        {
                            g.FillRectangle(overlay, body);
                        }
                        string dropText = _dropText;
                        float badgeHeight = Ui.Sf(28f);
                        float badgeWidth = Ui.MeasureTextWidth(dropText, Ui.SmallStrong) + Ui.Sf(28f);
                        if (body.Width > badgeWidth + Ui.S(28f) && body.Height > badgeHeight + Ui.S(28f))
                        {
                            RectangleF badge = new RectangleF(
                                body.Right - badgeWidth - Ui.Sf(14f),
                                body.Bottom - badgeHeight - Ui.Sf(14f),
                                badgeWidth, badgeHeight);
                            Ui.DrawRounded(g, badge, badgeHeight / 2f, p.Accent, p.Accent, Ui.Sf(1f));
                            Ui.DrawText(g, dropText, Ui.SmallStrong, p.AccentText, badge,
                                StringAlignment.Center, StringAlignment.Center, false);
                        }
                    }
                    g.Restore(state);
                }

                Color outlineColor = _dropHighlight ? p.Accent : (Focused ? p.Accent : p.Border);
                float outlineWidth = _dropHighlight ? 2.4f : (Focused ? 1.7f : 1f);
                using (Pen border = new Pen(outlineColor, Ui.Sf(outlineWidth)))
                {
                    g.DrawPath(border, cardPath);
                }
            }
        }

        private void DrawHeader(Graphics g, ThemePalette p, Rectangle header)
        {
            int nameX = NameX;
            float box = HeaderBoxSize;
            RectangleF selectBox = new RectangleF(CheckX, header.Y + (header.Height - box) / 2f, box, box);
            int visibleChecked = 0;
            for (int i = 0; i < _view.Count; i++)
            {
                if (_checkedItems.Contains(_view[i])) visibleChecked++;
            }
            bool all = _view.Count > 0 && visibleChecked == _view.Count;
            bool some = visibleChecked > 0 && !all;
            DrawCheckBox(g, p, selectBox, all, some, Ui.Sf(1.8f));

            GraphicsState savedState = g.Save();
            using (Region dataClip = new Region(new Rectangle(DataLeft, header.Y, Math.Max(0, RowRight - DataLeft), header.Height)))
            {
                g.SetClip(dataClip, CombineMode.Intersect);
            }

            Color muted = p.TextSecondary;
            Color active = p.Text;
            Color nameColor = _sortColumn == "Name" ? active : muted;
            Ui.DrawText(g, "Name", Ui.SmallStrong, nameColor, new RectangleF(nameX, header.Y, Math.Max(0, NameRight - nameX), header.Height), StringAlignment.Near, StringAlignment.Center, true);
            if (_sortColumn == "Name") DrawSortArrow(g, p, nameX + Ui.MeasureTextWidth("Name", Ui.SmallStrong) + Ui.S(5), header.Y + header.Height / 2f, _sortAscending);

            if (ShowExtensionColumn)
            {
                Color extensionColor = _sortColumn == "Extension" ? active : muted;
                int extensionRight = _remoteColumns ? PermissionX : SizeX;
                Ui.DrawText(g, "File Extension", Ui.SmallStrong, extensionColor, new RectangleF(ExtensionX, header.Y, Math.Max(0, extensionRight - ExtensionX - Ui.S(6)), header.Height), StringAlignment.Near, StringAlignment.Center, true);
                if (_sortColumn == "Extension") DrawSortArrow(g, p, ExtensionX + Ui.MeasureTextWidth("File Extension", Ui.SmallStrong) + Ui.S(5), header.Y + header.Height / 2f, _sortAscending);
            }

            if (_remoteColumns)
            {
                Color permissionColor = _sortColumn == "Permission" ? active : muted;
                Ui.DrawText(g, "Permission", Ui.SmallStrong, permissionColor, new RectangleF(PermissionX, header.Y, Math.Max(0, OwnerX - PermissionX - Ui.S(6)), header.Height), StringAlignment.Near, StringAlignment.Center, true);
                if (_sortColumn == "Permission") DrawSortArrow(g, p, PermissionX + Ui.MeasureTextWidth("Permission", Ui.SmallStrong) + Ui.S(5), header.Y + header.Height / 2f, _sortAscending);

                Color ownerColor = _sortColumn == "Owner" ? active : muted;
                Ui.DrawText(g, "Owner", Ui.SmallStrong, ownerColor, new RectangleF(OwnerX, header.Y, Math.Max(0, SizeX - OwnerX - Ui.S(6)), header.Height), StringAlignment.Near, StringAlignment.Center, true);
                if (_sortColumn == "Owner") DrawSortArrow(g, p, OwnerX + Ui.MeasureTextWidth("Owner", Ui.SmallStrong) + Ui.S(5), header.Y + header.Height / 2f, _sortAscending);
            }

            Color sizeColor = _sortColumn == "Size" ? active : muted;
            float sizeLabelRight = SizeRight - (_sortColumn == "Size" ? Ui.S(12) : 0f);
            Ui.DrawText(g, "Size", Ui.SmallStrong, sizeColor, new RectangleF(SizeX, header.Y, Math.Max(0, sizeLabelRight - SizeX), header.Height), StringAlignment.Far, StringAlignment.Center, true);
            if (_sortColumn == "Size") DrawSortArrow(g, p, SizeRight - Ui.S(5), header.Y + header.Height / 2f, _sortAscending);

            Color dateColor = _sortColumn == "Modified" ? active : muted;
            Ui.DrawText(g, "Modified", Ui.SmallStrong, dateColor, new RectangleF(DateX, header.Y, Math.Max(0, _modifiedColumnWidth - Ui.S(2)), header.Height), StringAlignment.Near, StringAlignment.Center, true);
            if (_sortColumn == "Modified") DrawSortArrow(g, p, DateX + Ui.MeasureTextWidth("Modified", Ui.SmallStrong) + Ui.S(5), header.Y + header.Height / 2f, _sortAscending);
            g.Restore(savedState);
        }

        private void DrawSortArrow(Graphics g, ThemePalette p, float x, float centerY, bool ascending)
        {
            float halfBase = Ui.Sf(4f);
            float height = Ui.Sf(4.5f);
            PointF[] points;
            if (ascending)
            {
                points = new PointF[] { new PointF(x, centerY - height / 2f), new PointF(x + halfBase, centerY + height / 2f), new PointF(x - halfBase, centerY + height / 2f) };
            }
            else
            {
                points = new PointF[] { new PointF(x, centerY + height / 2f), new PointF(x + halfBase, centerY - height / 2f), new PointF(x - halfBase, centerY - height / 2f) };
            }
            using (SolidBrush brush = new SolidBrush(p.Accent)) g.FillPolygon(brush, points);
        }

        private void DrawRows(Graphics g, ThemePalette p, Rectangle body)
        {
            int rowHeight = RowHeight;
            int first = _topRow;
            for (int i = first; i < _view.Count; i++)
            {
                float y = body.Top + (i - first) * rowHeight;
                if (y >= body.Bottom) break;
                FileEntry entry = _view[i];
                bool selected = entry == _selected;
                bool isChecked = _checkedItems.Contains(entry);
                bool hover = i == _hoverRow;
                RectangleF rowRect = new RectangleF(CardRect.X + Ui.S(4), y + Ui.S(1), Math.Max(0, RowRight - (CardRect.X + Ui.S(4)) + Ui.S(3)), rowHeight - Ui.S(2));
                if (selected)
                {
                    Ui.FillRounded(g, rowRect, Ui.Sf(8f), p.Selection);
                }
                else if (isChecked)
                {
                    Ui.FillRounded(g, rowRect, Ui.Sf(8f), p.CheckedRow);
                }
                else if (hover)
                {
                    Ui.FillRounded(g, rowRect, Ui.Sf(8f), p.Hover);
                }

                float boxSize = CheckBoxSize;
                RectangleF checkRect = new RectangleF(CheckX, y + (rowHeight - boxSize) / 2f, boxSize, boxSize);
                DrawCheckBox(g, p, checkRect, isChecked, false, Ui.Sf(1.9f));

                GraphicsState dataState = g.Save();
                using (Region dataClip = new Region(new Rectangle(DataLeft, body.Top, Math.Max(0, RowRight - DataLeft), body.Height)))
                {
                    g.SetClip(dataClip, CombineMode.Intersect);
                }

                float iconSize = Ui.Sf(22f);
                float iconY = y + (rowHeight - iconSize) / 2f;
                if (entry.IsDirectory)
                {
                    AppIcons.Draw(g, AppIcon.Folder, new RectangleF(NameX, iconY, iconSize, iconSize), entry.IsHidden ? p.Hidden : p.Accent, 1.8f);
                }
                else
                {
                    Color iconColor = entry.IsHidden ? p.Hidden : FileIconColor(entry.Name, p);
                    AppIcons.Draw(g, AppIcon.File, new RectangleF(NameX, iconY, iconSize, iconSize), iconColor, 1.8f);
                }

                RectangleF nameRect = new RectangleF(NameTextX, y, Math.Max(0, NameRight - NameTextX), rowHeight);
                Color nameColor = entry.IsHidden ? p.Hidden : p.Text;
                Ui.DrawText(g, entry.Name, entry.IsDirectory ? Ui.BodyStrong : Ui.Body, nameColor, nameRect, StringAlignment.Near, StringAlignment.Center, true);

                if (ShowExtensionColumn)
                {
                    int extensionRight = _remoteColumns ? PermissionX : SizeX;
                    string extensionText = string.IsNullOrEmpty(entry.FileExtension) ? Ui.Dash : entry.FileExtension;
                    Ui.DrawText(g, extensionText, Ui.Small, p.TextSecondary, new RectangleF(ExtensionX, y, Math.Max(0, extensionRight - ExtensionX - Ui.S(10)), rowHeight), StringAlignment.Near, StringAlignment.Center, true);
                }
                if (_remoteColumns)
                {
                    string permissionText = string.IsNullOrEmpty(entry.Permission) ? Ui.Dash : entry.Permission;
                    Ui.DrawText(g, permissionText, Ui.Small, p.TextSecondary, new RectangleF(PermissionX, y, Math.Max(0, OwnerX - PermissionX - Ui.S(8)), rowHeight), StringAlignment.Near, StringAlignment.Center, true);
                    string ownerText = string.IsNullOrEmpty(entry.Owner) ? Ui.Dash : entry.Owner;
                    Ui.DrawText(g, ownerText, Ui.Small, p.TextSecondary, new RectangleF(OwnerX, y, Math.Max(0, SizeX - OwnerX - Ui.S(6)), rowHeight), StringAlignment.Near, StringAlignment.Center, true);
                }
                string sizeText = entry.IsDirectory ? Ui.Dash : Ui.FormatSize(entry.Size);
                Ui.DrawText(g, sizeText, Ui.Small, p.TextSecondary, new RectangleF(SizeX, y, Math.Max(0, SizeRight - SizeX), rowHeight), StringAlignment.Far, StringAlignment.Center, true);
                Ui.DrawText(g, Ui.FormatDate(entry.Modified), Ui.Small, p.TextSecondary, new RectangleF(DateX, y, Math.Max(0, _modifiedColumnWidth), rowHeight), StringAlignment.Near, StringAlignment.Center, true);
                g.Restore(dataState);

                if (i < _view.Count - 1 && y + rowHeight < body.Bottom)
                {
                    using (Pen line = new Pen(Ui.WithAlpha(p.Border, 80), Ui.Sf(1f)))
                    {
                        g.DrawLine(line, CardRect.X + Ui.S(12), y + rowHeight, RowRight - Ui.S(2), y + rowHeight);
                    }
                }
            }
        }

        private void DrawCheckBox(Graphics g, ThemePalette p, RectangleF rect, bool isChecked, bool partial, float stroke)
        {
            float radius = Ui.Sf(6f);
            if (isChecked || partial)
            {
                Ui.DrawRounded(g, rect, radius, partial ? p.AccentSoft : p.Accent, p.Accent, stroke);
                if (partial)
                {
                    using (Pen pen = new Pen(p.Accent, Ui.Sf(2.2f)))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, rect.X + rect.Width * 0.28f, rect.Y + rect.Height * 0.5f, rect.Right - rect.Width * 0.28f, rect.Y + rect.Height * 0.5f);
                    }
                }
                else
                {
                    float icon = rect.Width * 0.68f;
                    AppIcons.Draw(g, AppIcon.Check, new RectangleF(rect.X + (rect.Width - icon) / 2f, rect.Y + (rect.Height - icon) / 2f, icon, icon), p.AccentText, 2.7f);
                }
            }
            else
            {
                Ui.DrawRounded(g, rect, radius, Ui.WithAlpha(p.Input, 80), p.BorderStrong, stroke);
            }
        }

        private void DrawEmptyState(Graphics g, ThemePalette p, Rectangle body, string title, string hint, bool busy)
        {
            int centerX = body.X + body.Width / 2;
            float iconSize = Ui.Sf(22f);
            float circle = Ui.Sf(48f);
            float blockHeight = circle + Ui.S(14) + Ui.S(28) + Ui.S(8) + (string.IsNullOrEmpty(hint) ? 0 : Ui.MeasureWrappedHeight(hint, Ui.Small, body.Width - Ui.S(64)));
            float top = body.Y + Math.Max(Ui.S(12), (body.Height - blockHeight) / 2f);
            if (body.Height > circle + Ui.S(20))
            {
                RectangleF circleRect = new RectangleF(centerX - circle / 2f, top, circle, circle);
                using (SolidBrush brush = new SolidBrush(p.AccentSoft)) g.FillEllipse(brush, circleRect);
                Color iconColor = busy ? p.TextSecondary : p.Accent;
                AppIcons.Draw(g, busy ? AppIcon.Refresh : AppIcon.Folder, new RectangleF(centerX - iconSize / 2f, top + (circle - iconSize) / 2f, iconSize, iconSize), iconColor, 1.9f);
                top += circle + Ui.S(14);
            }
            Ui.DrawText(g, title ?? "", Ui.Subheading, p.Text, new RectangleF(body.X + Ui.S(16), top, body.Width - Ui.S(32), Ui.S(26)), StringAlignment.Center, StringAlignment.Center, true);
            top += Ui.S(30);
            if (!string.IsNullOrEmpty(hint))
            {
                TextRenderer.DrawText(g, hint, Ui.Small, new Rectangle(body.X + Ui.S(32), (int)top, body.Width - Ui.S(64), body.Height - (int)(top - body.Y)),
                    p.TextSecondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        private static Color FileIconColor(string name, ThemePalette p)
        {
            string ext = (Path.GetExtension(name) ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".pdf": return p.Danger;
                case ".zip": case ".rar": case ".7z": case ".tar": case ".gz": return p.Warning;
                case ".png": case ".jpg": case ".jpeg": case ".gif": case ".bmp": case ".webp": case ".svg": return p.Warning;
                case ".xls": case ".xlsx": case ".csv": return p.Success;
                case ".ppt": case ".pptx": return p.Danger;
                case ".txt": case ".md": case ".doc": case ".docx": case ".rtf": return p.Accent;
                case ".json": case ".xml": case ".html": case ".htm": case ".css": case ".js": case ".ts": case ".cs": case ".py": case ".php": case ".sql": return p.Accent;
                default: return p.TextSecondary;
            }
        }

        // ---------- hit testing and input ----------
        private int RowAt(Point location)
        {
            if (_busy) return -1;
            Rectangle body = RowsRect;
            if (location.Y < body.Top || location.Y >= body.Bottom) return -1;
            int index = _topRow + (location.Y - body.Top) / RowHeight;
            if (index < 0 || index >= _view.Count) return -1;
            return index;
        }

        private bool InRowCheckBox(RectangleF rowCheck, Point location)
        {
            return location.X >= rowCheck.X - Ui.S(10) && location.X <= rowCheck.Right + Ui.S(8)
                && location.Y >= rowCheck.Y - Ui.S(4) && location.Y <= rowCheck.Bottom + Ui.S(4);
        }

        private bool InSelectAllBox(Point location)
        {
            Rectangle header = HeaderRect;
            if (!header.Contains(location)) return false;
            float box = HeaderBoxSize;
            RectangleF rect = new RectangleF(CheckX, header.Y + (header.Height - box) / 2f, box, box);
            return location.X >= CardRect.X + Ui.S(4) && location.X <= CheckX + box + Ui.S(14)
                && location.Y >= rect.Y - Ui.S(8) && location.Y <= rect.Bottom + Ui.S(8);
        }

        private string HeaderColumnAt(Point location)
        {
            Rectangle header = HeaderRect;
            if (!header.Contains(location)) return null;
            if (InSelectAllBox(location)) return "All";
            int x = location.X;
            if (x < DataLeft || x > RowRight) return null;
            if (x < ExtensionX) return "Name";
            if (x < (_remoteColumns ? PermissionX : SizeX)) return "Extension";
            if (_remoteColumns)
            {
                if (x < OwnerX) return "Permission";
                if (x < SizeX) return "Owner";
            }
            if (x < DateX) return "Size";
            if (x < ContentRight) return "Modified";
            return null;
        }

        private string HeaderColumnBoundaryAt(Point location)
        {
            if (_busy) return null;
            Rectangle header = HeaderRect;
            if (!header.Contains(location)) return null;
            int x = location.X;
            if (x < DataLeft - Ui.S(4) || x > RowRight + Ui.S(4)) return null;
            int tolerance = Ui.S(4);
            if (Math.Abs(x - ExtensionX) <= tolerance) return "Name";
            if (_remoteColumns)
            {
                if (Math.Abs(x - PermissionX) <= tolerance) return "Extension";
                if (Math.Abs(x - OwnerX) <= tolerance) return "Permission";
                if (Math.Abs(x - SizeX) <= tolerance) return "Owner";
            }
            else if (Math.Abs(x - SizeX) <= tolerance)
            {
                return "Extension";
            }
            if (Math.Abs(x - DateX) <= tolerance) return "Size";
            if (Math.Abs(x - ContentRight) <= tolerance) return "Modified";
            return null;
        }

        private int GetColumnWidth(string column)
        {
            if (column == "Name") return _autoColumns ? Math.Max(MinimumNameWidth, _nameColumnWidth) : _nameColumnWidth;
            if (column == "Extension") return _extensionColumnWidth;
            if (column == "Permission") return _permissionColumnWidth;
            if (column == "Owner") return _ownerColumnWidth;
            if (column == "Size") return _sizeColumnWidth;
            if (column == "Modified") return _modifiedColumnWidth;
            return 0;
        }

        private void SetColumnWidth(string column, int width)
        {
            int min = Ui.S(48);
            if (column == "Name") min = MinimumNameWidth;
            else if (column == "Modified") min = Ui.S(64);
            if (width < min) width = min;
            if (column == "Name") _nameColumnWidth = width;
            else if (column == "Extension") _extensionColumnWidth = width;
            else if (column == "Permission") _permissionColumnWidth = width;
            else if (column == "Owner") _ownerColumnWidth = width;
            else if (column == "Size") _sizeColumnWidth = width;
            else if (column == "Modified") _modifiedColumnWidth = width;
        }

        private void MaterializeColumnWidths()
        {
            if (!_autoColumns) return;
            _nameColumnWidth = EffectiveNameWidth;
            _autoColumns = false;
        }

        private void BeginColumnResize(string column, int mouseX)
        {
            _resizingColumn = true;
            _resizeColumn = column ?? "";
            _resizeStartX = mouseX;
            _resizeStartWidth = _resizeColumn == "Name" ? EffectiveNameWidth : GetColumnWidth(_resizeColumn);
            Capture = true;
            Cursor = Cursors.SizeWE;
        }

        private void UpdateColumnResize(int mouseX)
        {
            if (!_resizingColumn) return;
            int delta = mouseX - _resizeStartX;
            if (delta == 0) return;
            MaterializeColumnWidths();
            int width = _resizeStartWidth + delta;
            SetColumnWidth(_resizeColumn, width);
            SyncScrollBars();
            Invalidate();
        }

        private void EndColumnResize()
        {
            if (!_resizingColumn) return;
            _resizingColumn = false;
            _resizeColumn = "";
            Capture = false;
            Cursor = Cursors.Default;
            SyncScrollBars();
            Invalidate();
        }

        private void SetHorizontalOffset(int value)
        {
            int viewport = Math.Max(0, RowRight - DataLeft);
            int content = EffectiveNameWidth + TailColumnWidth;
            int max = Math.Max(0, content - viewport);
            int next = Math.Max(0, Math.Min(max, value));
            if (next == _horizontalOffset) return;
            _horizontalOffset = next;
            if (_hScrollBar != null && _hScrollBar.Visible) _hScrollBar.Value = next;
            Invalidate();
        }

        private void MoveSelection(int direction)
        {
            if (_view.Count == 0) return;
            int index = _selected == null ? -1 : _view.IndexOf(_selected);
            if (index < 0)
            {
                index = direction >= 0 ? 0 : _view.Count - 1;
            }
            else
            {
                index += direction;
                if (index < 0) index = 0;
                if (index >= _view.Count) index = _view.Count - 1;
            }
            FileEntry next = _view[index];
            bool changed = _selected != next;
            _selected = next;
            EnsureRowVisible(index);
            Invalidate();
            if (changed) RaiseSelectionChanged();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Left || keyData == Keys.Right
                || keyData == Keys.Home || keyData == Keys.End || keyData == Keys.PageUp || keyData == Keys.PageDown
                || keyData == Keys.Enter || keyData == Keys.Space) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_busy) return;
            if (e.KeyCode == Keys.Up) { e.Handled = true; MoveSelection(-1); }
            else if (e.KeyCode == Keys.Down) { e.Handled = true; MoveSelection(1); }
            else if (e.KeyCode == Keys.Left) { e.Handled = true; SetHorizontalOffset(_horizontalOffset - Ui.S(48)); }
            else if (e.KeyCode == Keys.Right) { e.Handled = true; SetHorizontalOffset(_horizontalOffset + Ui.S(48)); }
            else if (e.KeyCode == Keys.Home) { e.Handled = true; if (_view.Count > 0) SetSelectionAndReveal(0); }
            else if (e.KeyCode == Keys.End) { e.Handled = true; if (_view.Count > 0) SetSelectionAndReveal(_view.Count - 1); }
            else if (e.KeyCode == Keys.PageUp) { e.Handled = true; MoveSelection(-Math.Max(1, VisibleRowCount - 1)); }
            else if (e.KeyCode == Keys.PageDown) { e.Handled = true; MoveSelection(Math.Max(1, VisibleRowCount - 1)); }
            else if (e.KeyCode == Keys.Space) { e.Handled = true; ToggleSelectedCheck(); }
            else if (e.KeyCode == Keys.Enter) { e.Handled = true; ActivateSelected(); }
            else if (e.Control && e.KeyCode == Keys.A) { e.Handled = true; SelectAll(); }
        }

        private void SetSelectionAndReveal(int index)
        {
            FileEntry next = _view[index];
            bool changed = _selected != next;
            _selected = next;
            EnsureRowVisible(index);
            Invalidate();
            if (changed) RaiseSelectionChanged();
        }

        private void ToggleSelectedCheck()
        {
            if (_selected == null) return;
            if (_checkedItems.Contains(_selected)) _checkedItems.Remove(_selected);
            else _checkedItems.Add(_selected);
            Invalidate();
            RaiseCheckedChanged();
        }

        private void ActivateSelected()
        {
            if (_selected == null) return;
            Action<FileEntry> handler = Activated;
            if (handler != null) handler(_selected);
        }

        private void CheckAll()
        {
            if (_view.Count == 0) return;
            bool all = true;
            for (int i = 0; i < _view.Count; i++)
            {
                if (!_checkedItems.Contains(_view[i]))
                {
                    all = false;
                    break;
                }
            }
            for (int i = 0; i < _view.Count; i++)
            {
                if (all) _checkedItems.Remove(_view[i]);
                else _checkedItems.Add(_view[i]);
            }
            Invalidate();
            RaiseCheckedChanged();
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

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            CancelLongPress();
            if (_hoverRow != -1)
            {
                _hoverRow = -1;
                Invalidate();
            }
            if (!_resizingColumn) Cursor = Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                CancelLongPress();
                EndColumnResize();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (_resizingColumn && !Capture)
            {
                _resizingColumn = false;
                _resizeColumn = "";
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        private void ArmLongPress(Point location)
        {
            _longPressStart = location;
            _longPressScreen = PointToScreen(location);
            _longPressArmed = true;
            _longPressTimer.Stop();
            _longPressTimer.Start();
        }

        private void CancelLongPress()
        {
            _longPressArmed = false;
            if (_longPressTimer != null) _longPressTimer.Stop();
        }

        private void OnLongPressTimer()
        {
            _longPressTimer.Stop();
            if (!_longPressArmed) return;
            if ((Control.MouseButtons & MouseButtons.Left) == 0)
            {
                _longPressArmed = false;
                return;
            }
            Point current = PointToClient(Cursor.Position);
            if (Math.Abs(current.X - _longPressStart.X) > Ui.S(10) || Math.Abs(current.Y - _longPressStart.Y) > Ui.S(10))
            {
                _longPressArmed = false;
                return;
            }
            _longPressArmed = false;
            foreach (Form open in Application.OpenForms)
            {
                if (open is MenuPopup) return;
            }
            Focus();
            RaiseContextMenuRequested(_longPressScreen);
        }

        private void RaiseContextMenuRequested(Point screenPoint)
        {
            Action<Point> handler = ContextMenuRequested;
            if (handler != null) handler(screenPoint);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_resizingColumn)
            {
                UpdateColumnResize(e.X);
                return;
            }
            if (_longPressArmed && (Math.Abs(e.X - _longPressStart.X) > Ui.S(10) || Math.Abs(e.Y - _longPressStart.Y) > Ui.S(10)))
            {
                CancelLongPress();
            }
            int row = RowAt(e.Location);
            string headerColumn = HeaderColumnAt(e.Location);
            string boundary = HeaderColumnBoundaryAt(e.Location);
            if (row != _hoverRow)
            {
                _hoverRow = row;
                Invalidate();
            }
            if (!_busy && boundary != null)
            {
                Cursor = Cursors.SizeWE;
            }
            else if (!_busy && (row >= 0 || headerColumn != null))
            {
                Cursor = Cursors.Hand;
            }
            else
            {
                Cursor = Cursors.Default;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                CancelLongPress();
                Focus();
                RaiseContextMenuRequested(PointToScreen(e.Location));
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            Focus();
            if (e.Clicks == 1 && RowsRect.Contains(e.Location)) ArmLongPress(e.Location);
            if (_busy) return;

            if (HeaderRect.Contains(e.Location) && !BodyRect.Contains(e.Location))
            {
                string boundary = HeaderColumnBoundaryAt(e.Location);
                if (boundary != null)
                {
                    BeginColumnResize(boundary, e.X);
                    return;
                }
                string column = HeaderColumnAt(e.Location);
                if (e.Clicks >= 2) return;
                if (column == "All") CheckAll();
                else if (column != null) ToggleSort(column);
                return;
            }

            int index = RowAt(e.Location);
            if (index < 0) return;
            FileEntry entry = _view[index];
            RectangleF checkRect = new RectangleF(CheckX, RowsRect.Top + (index - _topRow) * RowHeight + (RowHeight - CheckBoxSize) / 2f, CheckBoxSize, CheckBoxSize);
            bool onCheckBox = InRowCheckBox(checkRect, e.Location);

            if (e.Clicks >= 2)
            {
                if (!onCheckBox)
                {
                    bool changed = _selected != entry;
                    _selected = entry;
                    Invalidate();
                    if (changed) RaiseSelectionChanged();
                    Action<FileEntry> handler = Activated;
                    if (handler != null) handler(entry);
                }
                return;
            }

            if (onCheckBox)
            {
                if (_checkedItems.Contains(entry)) _checkedItems.Remove(entry);
                else _checkedItems.Add(entry);
                bool selectionChanged = _selected != entry;
                _selected = entry;
                Invalidate();
                if (selectionChanged) RaiseSelectionChanged();
                RaiseCheckedChanged();
            }
            else
            {
                bool changed = _selected != entry;
                _selected = entry;
                Invalidate();
                if (changed) RaiseSelectionChanged();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_busy) return;
            if ((ModifierKeys & Keys.Shift) == Keys.Shift)
            {
                int horizontal = e.Delta / 120;
                if (horizontal == 0) horizontal = Math.Sign(e.Delta);
                SetHorizontalOffset(_horizontalOffset - horizontal * Ui.S(72));
                return;
            }
            int step = 3 * Math.Sign(e.Delta);
            if (step == 0) return;
            int next = _topRow - step;
            if (next < 0) next = 0;
            if (next > MaxTopRow) next = MaxTopRow;
            if (next != _topRow)
            {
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
        }

        private void RaiseSelectionChanged()
        {
            EventHandler handler = SelectionChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void RaiseCheckedChanged()
        {
            EventHandler handler = CheckedChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
