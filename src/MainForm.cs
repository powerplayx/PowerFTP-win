using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Navigation calls intentionally start background loads without blocking the UI.
#pragma warning disable 4014

namespace PowerFTP
{
    public sealed class MainForm : ThemedForm
    {
        private readonly Storage _storage;
        private readonly AppSettings _settings;
        private readonly TransferQueue _queue;
        private List<SiteProfile> _sites;
        private SiteProfile _currentSite;
        private FtpClientService _client;
        private string _connectedSiteId = "";
        private bool _connected;
        private string _remotePath = "/";
        private string _localPath = "";
        private bool _connecting;
        private bool _loadingLocal;
        private bool _loadingRemote;
        private bool _localOpBusy;
        private bool _remoteOpBusy;
        private bool _closing;
        private bool _restarting;
        private string _paneMode = PaneModes.Both;
        private bool _showHiddenFiles;
        private FilePane _activePane;
        private bool _layingOut;
        private int _lastCompletionSerial;
        private string _startupWarning = "";
        private ServeForm _serveForm;

        private readonly HeaderBar _header;
        private readonly Panel _content;
        private readonly FilePane _localPane;
        private readonly FilePane _remotePane;
        private readonly TransferRail _rail;
        private readonly StatusBarControl _statusBar;
        private readonly System.Windows.Forms.Timer _timer;

        public MainForm()
        {
            _storage = new Storage();
            _settings = _storage.LoadSettings();
            Ui.SetZoom(_settings.ZoomPercent);
            Font = Ui.Body;
            _sites = _storage.LoadSites();
            if (!string.IsNullOrEmpty(_storage.LastError)) _startupWarning = _storage.LastError;
            ThemeManager.SetTheme(_settings.Theme);
            _paneMode = PaneModes.Normalize(_settings.PaneMode);
            _showHiddenFiles = _settings.ShowHiddenFiles;
            _currentSite = FindSite(_settings.LastSiteId);
            if (_currentSite == null && _sites.Count > 0) _currentSite = _sites[0];
            _localPath = DetermineLocalStart();
            _queue = new TransferQueue(delegate { return _client; });

            Text = "PowerFTP";
            Icon = Ui.AppIcon;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(Ui.S(600), Ui.S(620));
            Size = new Size(_settings.WindowWidth, _settings.WindowHeight);
            KeyPreview = true;
            DoubleBuffered = true;

            _header = new HeaderBar();
            _content = new Panel();
            _content.BackColor = ThemeManager.Current.Window;
            _content.AutoScroll = true;
            _localPane = new FilePane(false);
            _remotePane = new FilePane(true);
            _activePane = _localPane;
            _rail = new TransferRail();
            _statusBar = new StatusBarControl();
            _statusBar.BackColor = ThemeManager.Current.Window;

            Controls.Add(_content);
            Controls.Add(_header);
            Controls.Add(_statusBar);
            _content.Controls.Add(_localPane);
            _content.Controls.Add(_remotePane);
            _content.Controls.Add(_rail);

            _header.SitePickerClicked += OnSitePickerClicked;
            _header.ConnectClicked += OnConnectClicked;
            _header.ManageSitesClicked += OnManageSitesClicked;
            _header.ExportClicked += OnExportClicked;
            _header.PaneModeChanged += OnPaneModeChanged;
            _header.SettingsClicked += OnSettingsClicked;

            _localPane.UpClicked += OnLocalUpClicked;
            _localPane.RefreshClicked += OnLocalRefreshClicked;
            _localPane.QuickClicked += OnLocalQuickClicked;
            _localPane.PathEntered += OnLocalPathEntered;
            _localPane.NewFolderClicked += OnLocalNewFolderClicked;
            _localPane.RenameClicked += OnLocalRenameClicked;
            _localPane.DeleteClicked += OnLocalDeleteClicked;
            _localPane.List.Activated += OnLocalActivated;
            _localPane.FilesDropped += OnLocalPaneFilesDropped;
            _localPane.List.SetEmptyState("Loading...", "Please wait.");
            TrackPaneFocus(_localPane);
            _localPane.List.ContextMenuRequested += delegate(Point point) { ShowFileListMenu(_localPane, point); };

            _remotePane.UpClicked += OnRemoteUpClicked;
            _remotePane.RefreshClicked += OnRemoteRefreshClicked;
            _remotePane.QuickClicked += OnRemoteQuickClicked;
            _remotePane.PathEntered += OnRemotePathEntered;
            _remotePane.NewFolderClicked += OnRemoteNewFolderClicked;
            _remotePane.RenameClicked += OnRemoteRenameClicked;
            _remotePane.DeleteClicked += OnRemoteDeleteClicked;
            _remotePane.List.Activated += OnRemoteActivated;
            _remotePane.FilesDropped += OnRemotePaneFilesDropped;
            TrackPaneFocus(_remotePane);
            _remotePane.List.ContextMenuRequested += delegate(Point point) { ShowFileListMenu(_remotePane, point); };

            _rail.UploadClicked += OnUploadClicked;
            _rail.ServeClicked += OnServeClicked;
            _rail.DownloadClicked += OnDownloadClicked;
            _statusBar.QueueClicked += OnQueueClicked;
            _statusBar.CancelClicked += OnCancelClicked;

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 150;
            _timer.Tick += OnTimerTick;

            _localPane.SetPath(_localPath);
            _remotePane.SetRemoteConnected(false);
            _remotePane.SetPath("/");
            _remotePane.List.SetItems(new List<FileEntry>());
            _remotePane.SetEmptyState("Not connected", "Choose a site and tap Connect to browse the server.");
            _rail.SetActionsEnabled(false, false);
            UpdateHeaderSiteLabel();
            _header.SetConnectionState(false, false);
            _rail.SetServeState(false);
            _statusBar.SetStatus("Ready", StatusTone.Normal);
            _statusBar.SetProgress(0, false);
            _statusBar.SetQueueState(0, false);
            _lastCompletionSerial = _queue.CompletionSerial;
            UpdatePaneVisibility();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            bool selectAllKey = keyData == (Keys.Control | Keys.A);
            bool unselectKey = keyData == (Keys.Control | Keys.U);
            bool treeKey = keyData == (Keys.Control | Keys.T);
            if (selectAllKey || unselectKey || treeKey)
            {
                // Keep Ctrl+A for text selection while editing a path.
                if (selectAllKey && IsTextInputFocused()) return base.ProcessCmdKey(ref msg, keyData);
                FilePane pane = GetActiveFilePane();
                if (pane != null)
                {
                    if (selectAllKey) SelectAllInPane(pane);
                    else if (unselectKey) UnselectAllInPane(pane);
                    else ShowFolderTree(pane);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetFocus();

        private static bool IsTextInputFocused()
        {
            IntPtr handle = GetFocus();
            if (handle == IntPtr.Zero) return false;
            Control control = Control.FromHandle(handle);
            return control is TextBoxBase;
        }

        private void TrackPaneFocus(FilePane pane)
        {
            TrackPaneFocus(pane, pane);
        }

        private void TrackPaneFocus(FilePane pane, Control control)
        {
            control.Enter += delegate { _activePane = pane; };
            foreach (Control child in control.Controls)
            {
                TrackPaneFocus(pane, child);
            }
        }

        private FilePane GetActiveFilePane()
        {
            if (_remotePane.Visible && _remotePane.ContainsFocus) return _remotePane;
            if (_localPane.Visible && _localPane.ContainsFocus) return _localPane;
            if (_activePane != null && _activePane.Visible) return _activePane;
            return RemotePaneVisible ? _remotePane : _localPane;
        }

        private bool LocalPaneVisible
        {
            get { return _paneMode != PaneModes.Remote; }
        }

        private bool RemotePaneVisible
        {
            get { return _paneMode != PaneModes.Local; }
        }

        private void SelectAllInPane(FilePane pane)
        {
            if (pane == null) return;
            _activePane = pane;
            pane.List.Focus();
            pane.List.SelectAll();
            SetStatus(pane.List.ItemCount == 0
                ? "No items to select."
                : "Selected all " + Ui.Plural(pane.List.ItemCount, "item", "items") + ".", StatusTone.Normal);
        }

        private void UnselectAllInPane(FilePane pane)
        {
            if (pane == null) return;
            _activePane = pane;
            pane.List.Focus();
            pane.List.UnselectAll();
            SetStatus("Selection cleared.", StatusTone.Normal);
        }

        private void ReverseSelectionInPane(FilePane pane)
        {
            if (pane == null) return;
            _activePane = pane;
            pane.List.Focus();
            pane.List.ReverseSelection();
            SetStatus("Reversed selection: " + Ui.Plural(pane.List.CheckedCount, "item", "items") + " selected.", StatusTone.Normal);
        }

        private void ShowFileListMenu(FilePane pane, Point screenPoint)
        {
            if (pane == null) return;
            foreach (Form open in Application.OpenForms)
            {
                if (open is MenuPopup) return;
            }
            if (!pane.Visible) pane = RemotePaneVisible ? _remotePane : _localPane;
            _activePane = pane;
            List<PopupMenuItem> items = new List<PopupMenuItem>();

            PopupMenuItem selectAll = new PopupMenuItem();
            selectAll.Text = "Select all";
            selectAll.Subtitle = "Ctrl+A";
            selectAll.Icon = AppIcon.Check;
            selectAll.Action = delegate { SelectAllInPane(pane); };
            items.Add(selectAll);

            PopupMenuItem unselect = new PopupMenuItem();
            unselect.Text = "Unselect";
            unselect.Subtitle = "Ctrl+U";
            unselect.Icon = AppIcon.Close;
            unselect.Action = delegate { UnselectAllInPane(pane); };
            items.Add(unselect);

            PopupMenuItem reverse = new PopupMenuItem();
            reverse.Text = "Reverse selection";
            reverse.Icon = AppIcon.Refresh;
            reverse.Action = delegate { ReverseSelectionInPane(pane); };
            items.Add(reverse);

            PopupMenuItem tree = new PopupMenuItem();
            tree.Text = "Tree";
            tree.Subtitle = "Ctrl+T";
            tree.Icon = AppIcon.Folder;
            tree.Action = delegate { ShowFolderTree(pane); };
            items.Add(tree);

            MenuPopup menu = new MenuPopup(items, 300);
            menu.ShowAt(pane.List, screenPoint);
        }

        private void ShowFolderTree(FilePane pane)
        {
            if (pane == null) return;
            if (pane.IsRemote)
            {
                if (!_connected || _client == null)
                {
                    Dialogs.Info(this, "Not connected", "Connect to a site before browsing the remote folder tree.");
                    return;
                }
                if (_loadingRemote || _remoteOpBusy)
                {
                    SetStatus("Wait for the current remote operation to finish before opening the folder tree.", StatusTone.Normal);
                    return;
                }
            }
            else if (_loadingLocal || _localOpBusy)
            {
                SetStatus("Wait for the current local operation to finish before opening the folder tree.", StatusTone.Normal);
                return;
            }
            _activePane = pane;
            string chosen = FolderTreeDialog.Choose(this, pane.IsRemote, pane.IsRemote ? _remotePath : _localPath,
                pane.IsRemote ? _client : null);
            if (string.IsNullOrEmpty(chosen)) return;
            if (pane.IsRemote) LoadRemoteAsync(chosen, true);
            else LoadLocalAsync(chosen, true, true);
        }

        private static SiteProfile FindSite(List<SiteProfile> sites, string id)
        {
            if (sites == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < sites.Count; i++)
            {
                if (string.Equals(sites[i].Id, id, StringComparison.OrdinalIgnoreCase)) return sites[i];
            }
            return null;
        }

        private SiteProfile FindSite(string id)
        {
            return FindSite(_sites, id);
        }

        private string DetermineLocalStart()
        {
            try
            {
                string overridePath = Environment.GetEnvironmentVariable("POWERFTP_LOCAL_START");
                if (!string.IsNullOrWhiteSpace(overridePath) && Directory.Exists(overridePath)) return Path.GetFullPath(overridePath);
            }
            catch
            {
            }
            try
            {
                string savedPath = _settings.LocalPath;
                if (!string.IsNullOrWhiteSpace(savedPath) && Directory.Exists(savedPath)) return Path.GetFullPath(savedPath);
            }
            catch
            {
            }
            Environment.SpecialFolder[] folders = new Environment.SpecialFolder[]
            {
                Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.UserProfile
            };
            for (int i = 0; i < folders.Length; i++)
            {
                try
                {
                    string path = Environment.GetFolderPath(folders[i]);
                    if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) return Path.GetFullPath(path);
                }
                catch
                {
                }
            }
            try
            {
                string root = Path.GetPathRoot(Environment.SystemDirectory);
                if (!string.IsNullOrEmpty(root) && Directory.Exists(root)) return root;
            }
            catch
            {
            }
            return "C:\\";
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                Rectangle area = Screen.PrimaryScreen.WorkingArea;
                int availableW = Math.Max(MinimumSize.Width, area.Width - Ui.S(16));
                int availableH = Math.Max(MinimumSize.Height, area.Height - Ui.S(16));
                int desiredW = Width;
                int desiredH = Height;
                if (area.Height > area.Width && desiredW > desiredH)
                {
                    // Start with a portrait window when the display itself is portrait.
                    int swap = desiredW;
                    desiredW = desiredH;
                    desiredH = swap;
                }
                int targetW = Math.Min(desiredW, availableW);
                int targetH = Math.Min(desiredH, availableH);
                Size = new Size(Math.Max(MinimumSize.Width, targetW), Math.Max(MinimumSize.Height, targetH));
            }
            catch
            {
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_settings.Maximized) WindowState = FormWindowState.Maximized;
            _timer.Start();
            InitializeLocalAsync();
            BeginInvoke((MethodInvoker)delegate
            {
                _localPane.ShowPathTail();
                _remotePane.ShowPathTail();
            });
            if (!string.IsNullOrEmpty(_startupWarning))
            {
                string warning = _startupWarning;
                _startupWarning = "";
                BeginInvoke((MethodInvoker)delegate { Dialogs.Error(this, "Could not read saved sites", warning); });
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_header == null || _statusBar == null || _content == null || _localPane == null || _remotePane == null || _rail == null) return;
            if (_layingOut) return;
            _layingOut = true;
            try
            {
                LayoutChildren();
            }
            finally
            {
                _layingOut = false;
            }
        }

        private void LayoutChildren()
        {
            int headerHeight = _header.PreferredHeight(ClientSize.Width);
            int statusHeight = Ui.S(64);
            _header.SetBounds(0, 0, ClientSize.Width, headerHeight);
            _statusBar.SetBounds(0, Math.Max(headerHeight, ClientSize.Height - statusHeight), ClientSize.Width, statusHeight);
            _content.SetBounds(0, headerHeight, ClientSize.Width, Math.Max(0, ClientSize.Height - headerHeight - statusHeight));

            // Portrait and narrow windows stack the panes with the remote server above
            // the local folder; wide landscape windows keep the left/center/right layout.
            bool stacked = _content.Width < Ui.S(1100) || _content.Height > _content.Width;
            _rail.Horizontal = stacked;

            if (!LocalPaneVisible || !RemotePaneVisible)
            {
                _content.AutoScrollMinSize = Size.Empty;
                if (_content.AutoScrollPosition != Point.Empty) _content.AutoScrollPosition = new Point(0, 0);
                int margin = stacked ? Ui.S(12) : Ui.S(16);
                int top = stacked ? Ui.S(8) : Ui.S(10);
                int bottom = stacked ? Ui.S(8) : Ui.S(12);
                // Use the full content area, not ClientSize: when an outer scrollbar has
                // just been removed, ClientSize can still reflect its width for one layout pass.
                int singleWidth = Math.Max(Ui.S(320), _content.Width - 2 * margin);
                int singleHeight = Math.Max(0, _content.Height - top - bottom);
                FilePane visiblePane = RemotePaneVisible ? _remotePane : _localPane;
                visiblePane.SetBounds(margin, top, singleWidth, singleHeight);
                return;
            }

            if (stacked)
            {
                int margin = Ui.S(12);
                int top = Ui.S(8);
                int bottom = Ui.S(8);
                int gap = Ui.S(10);
                int railHeight = Ui.S(62);
                int minPaneHeight = Ui.S(236);
                int availableHeight = _content.ClientSize.Height - top - bottom - railHeight - 2 * gap;
                int paneHeight = Math.Max(minPaneHeight, availableHeight / 2);
                int totalHeight = top + paneHeight + gap + railHeight + gap + paneHeight + bottom;
                bool needOuterScroll = totalHeight > _content.ClientSize.Height;
                int innerWidth = _content.ClientSize.Width - 2 * margin;
                if (needOuterScroll) innerWidth -= SystemInformation.VerticalScrollBarWidth + Ui.S(2);
                innerWidth = Math.Max(Ui.S(200), innerWidth);
                _content.AutoScrollMinSize = new Size(0, totalHeight);
                _remotePane.SetBounds(margin, top, innerWidth, paneHeight);
                _rail.SetBounds(margin, _remotePane.Bottom + gap, innerWidth, railHeight);
                _localPane.SetBounds(margin, _rail.Bottom + gap, innerWidth, paneHeight);
                return;
            }

            if (_content.AutoScrollMinSize != Size.Empty) _content.AutoScrollMinSize = Size.Empty;
            if (_content.AutoScrollPosition != Point.Empty) _content.AutoScrollPosition = new Point(0, 0);

            int hMargin = Ui.S(16);
            int hTop = Ui.S(10);
            int hBottom = Ui.S(12);
            int hGap = Ui.S(12);
            int railWidth = Ui.S(150);
            int available = _content.Width - 2 * hMargin - railWidth - 2 * hGap;
            int width = Math.Max(Ui.S(320), available / 2);
            int height = Math.Max(0, _content.Height - hTop - hBottom);
            _localPane.SetBounds(hMargin, hTop, width, height);
            _rail.SetBounds(_localPane.Right + hGap, hTop, railWidth, height);
            _remotePane.SetBounds(_rail.Right + hGap, hTop, Math.Max(Ui.S(320), _content.Width - hMargin - (_rail.Right + hGap)), height);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_queue.IsBusy && !_restarting && e.CloseReason == CloseReason.UserClosing)
            {
                bool ok = Dialogs.Confirm(this, "Transfers are still running", "Cancel the active transfer and exit PowerFTP?", "Exit", true);
                if (!ok)
                {
                    e.Cancel = true;
                    return;
                }
                _queue.CancelCurrent();
            }
            _closing = true;
            if (_serveForm != null && !_serveForm.IsDisposed)
            {
                ApplyServeSettings(_serveForm);
                _serveForm.CloseForOwner();
                _serveForm = null;
            }
            if (_timer != null) _timer.Stop();
            _settings.LocalPath = _localPath;
            _settings.Theme = ThemeManager.CurrentName;
            _settings.LastSiteId = _currentSite != null ? _currentSite.Id : "";
            _settings.Maximized = WindowState == FormWindowState.Maximized;
            _settings.PaneMode = _paneMode;
            _settings.ShowRemotePane = RemotePaneVisible;
            _settings.ShowHiddenFiles = _showHiddenFiles;
            Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (bounds.Width >= 300 && bounds.Height >= 300)
            {
                _settings.WindowWidth = bounds.Width;
                _settings.WindowHeight = bounds.Height;
            }
            SaveSettingsSafe();
            if (_client != null)
            {
                _client.Dispose();
                _client = null;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_timer != null) _timer.Dispose();
            base.OnFormClosed(e);
        }

        // ---------- header and menus ----------
        private void UpdateHeaderSiteLabel()
        {
            _header.SetSiteLabel(_currentSite != null ? _currentSite.Name : "", _sites.Count > 0);
        }

        private void OnSitePickerClicked(object sender, EventArgs e)
        {
            ShowSiteMenu();
        }

        private void ShowSiteMenu()
        {
            if (_connected || _connecting) return;
            int since = unchecked(Environment.TickCount - MenuPopup.LastClosedTick);
            if (since >= 0 && since < 220) return;
            List<PopupMenuItem> items = new List<PopupMenuItem>();
            for (int i = 0; i < _sites.Count; i++)
            {
                SiteProfile site = _sites[i];
                PopupMenuItem item = new PopupMenuItem();
                item.Text = site.Name;
                string path = FtpClientService.NormalizeRemoteDirectory(site.RemotePath);
                item.Subtitle = site.ProtocolLabel + "  " + Ui.Dot + "  " + site.EndpointLabel + "  " + Ui.Dot + "  " + path;
                item.Icon = AppIcon.Server;
                item.IsSelected = _currentSite != null && string.Equals(_currentSite.Id, site.Id, StringComparison.OrdinalIgnoreCase);
                string capturedId = site.Id;
                item.Action = delegate { SelectSite(capturedId); };
                items.Add(item);
            }
            if (items.Count > 0)
            {
                PopupMenuItem divider = new PopupMenuItem();
                divider.IsDivider = true;
                items.Add(divider);
            }
            PopupMenuItem newItem = new PopupMenuItem();
            newItem.Text = "New site...";
            newItem.Icon = AppIcon.Plus;
            newItem.Action = delegate { OpenSiteManagerInternal(true); };
            items.Add(newItem);

            PopupMenuItem manage = new PopupMenuItem();
            manage.Text = "Manage saved sites";
            manage.Icon = AppIcon.Server;
            manage.Action = delegate { OpenSiteManagerInternal(false); };
            items.Add(manage);

            MenuPopup menu = new MenuPopup(items, 360);
            menu.ShowFor(_header.SitePickerAnchor);
        }

        private void SelectSite(string id)
        {
            if (_connected || _connecting) return;
            SiteProfile site = FindSite(id);
            if (site == null) return;
            _currentSite = site;
            _settings.LastSiteId = site.Id;
            UpdateHeaderSiteLabel();
            SaveSettingsSafe();
            SetStatus("Selected site: " + site.Name, StatusTone.Normal);
        }

        private void OnManageSitesClicked(object sender, EventArgs e)
        {
            OpenSiteManagerInternal(false);
        }

        private void OnExportClicked(object sender, EventArgs e)
        {
            ExportFlow.Run(this, _storage, _sites);
        }

        private void OpenSiteManagerInternal(bool startNew)
        {
            bool wasConnected = _connected && _client != null;
            string activeId = wasConnected ? _connectedSiteId : "";
            string selected;
            string result = SiteManagerForm.ShowManager(this, _storage, _sites, _currentSite != null ? _currentSite.Id : "", activeId, startNew, out selected);

            List<SiteProfile> latest = _storage.LoadSites();
            if (!string.IsNullOrEmpty(_storage.LastError))
            {
                SetStatus(_storage.LastError, StatusTone.Error);
                if (latest.Count > 0) _sites = latest;
            }
            else
            {
                _sites = latest;
            }

            string wanted = !string.IsNullOrEmpty(result) ? result : (_currentSite != null ? _currentSite.Id : "");
            bool refusedSwitch = false;
            if (wasConnected && !string.IsNullOrEmpty(result) && !string.Equals(result, activeId, StringComparison.OrdinalIgnoreCase))
            {
                refusedSwitch = true;
                wanted = activeId;
            }
            SiteProfile found = FindSite(wanted);
            if (found != null) _currentSite = found;
            else if (wasConnected) _currentSite = FindSite(activeId) ?? _currentSite;
            else _currentSite = _sites.Count > 0 ? _sites[0] : null;

            if (_currentSite != null) _settings.LastSiteId = _currentSite.Id;
            else _settings.LastSiteId = "";
            UpdateHeaderSiteLabel();
            SaveSettingsSafe();
            if (refusedSwitch)
            {
                Dialogs.Info(this, "Still connected", "Disconnect from the current site before switching to another saved site.");
            }
            else if (!string.IsNullOrEmpty(result) && _currentSite != null)
            {
                SetStatus("Selected site: " + _currentSite.Name, StatusTone.Normal);
            }
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            _settings.Theme = ThemeManager.CurrentName;
            RefreshTheme();
            if (_serveForm != null && !_serveForm.IsDisposed) _serveForm.RefreshTheme();
            SaveSettingsSafe();
        }

        private void OnSettingsClicked(object sender, EventArgs e)
        {
            bool restart = false;
            using (SettingsForm form = new SettingsForm(_showHiddenFiles, _settings.ZoomPercent))
            {
                form.ThemeChanged += OnThemeChanged;
                form.ShowHiddenChanged += OnShowHiddenChanged;
                form.ZoomChanged += OnSettingsZoomChanged;
                form.ShowDialog(this);
                restart = form.RestartRequested;
            }
            if (restart) RestartForAppZoom();
        }

        private void OnSettingsZoomChanged(object sender, EventArgs e)
        {
            SettingsForm form = sender as SettingsForm;
            if (form == null) return;
            int zoom = form.SelectedZoom;
            if (_settings.ZoomPercent == zoom) return;
            _settings.ZoomPercent = zoom;
            SaveSettingsSafe();
        }

        private async void OnShowHiddenChanged(object sender, EventArgs e)
        {
            SettingsForm form = sender as SettingsForm;
            if (form == null) return;
            bool show = form.ShowHiddenFiles;
            if (show == _showHiddenFiles) return;
            _showHiddenFiles = show;
            _settings.ShowHiddenFiles = show;
            SaveSettingsSafe();
            SetStatus(show ? "Showing hidden files." : "Hiding hidden files.", StatusTone.Normal);
            while (_loadingLocal || _loadingRemote) await Task.Delay(50);
            if (_closing) return;
            await LoadLocalAsync(_localPath, false, false);
            if (!_closing && _connected && _client != null) await LoadRemoteAsync(_remotePath, false);
        }

        private void RestartForAppZoom()
        {
            if (_restarting) return;
            if (_queue.IsBusy)
            {
                bool ok = Dialogs.Confirm(this, "Restart PowerFTP",
                    "The current transfer is still running. Restart PowerFTP and cancel it?", "Restart", true);
                if (!ok)
                {
                    SetStatus("App zoom will apply the next time PowerFTP starts.", StatusTone.Normal);
                    return;
                }
                _queue.CancelCurrent();
            }
            _restarting = true;
            Program.RestartRequested = true;
            Close();
        }

        private void OnServeClicked(object sender, EventArgs e)
        {
            if (_serveForm != null && !_serveForm.IsDisposed)
            {
                if (!_serveForm.Visible) _serveForm.Show(this);
                if (_serveForm.WindowState == FormWindowState.Minimized) _serveForm.WindowState = FormWindowState.Normal;
                _serveForm.Activate();
                _serveForm.BringToFront();
                return;
            }
            ServeForm form = new ServeForm(_settings.ServeRoot, _settings.ServeUsername, _settings.ServePassword,
                _settings.ServePort, _settings.ServeUseTls, _localPath, _storage.DataDirectory);
            form.RunningChanged += OnServeRunningChanged;
            form.FormClosed += OnServeFormClosed;
            _serveForm = form;
            form.Show(this);
        }

        private void OnServeRunningChanged(object sender, EventArgs e)
        {
            ServeForm form = sender as ServeForm;
            bool running = form != null && form.IsServerRunning;
            if (_rail != null) _rail.SetServeState(running);
            if (_closing) return;
            if (running)
            {
                SetStatus((form.UseTls ? "FTPS" : "FTP") + " server listening on port " + form.Port.ToString() + ".", StatusTone.Success);
            }
            else
            {
                SetStatus("FTP server stopped.", StatusTone.Normal);
                RefreshLocalAfterServe(form);
            }
        }

        private void OnServeFormClosed(object sender, FormClosedEventArgs e)
        {
            ServeForm form = sender as ServeForm;
            if (form != null) ApplyServeSettings(form);
            if (_serveForm == form) _serveForm = null;
            if (_rail != null) _rail.SetServeState(false);
            if (_closing) return;
            SaveSettingsSafe();
        }

        private void ApplyServeSettings(ServeForm form)
        {
            if (form == null) return;
            _settings.ServeRoot = form.RootPath;
            _settings.ServeUsername = form.Username;
            _settings.ServePassword = form.Password;
            _settings.ServePort = form.Port;
            _settings.ServeUseTls = form.UseTls;
        }

        private void RefreshLocalAfterServe(ServeForm form)
        {
            if (form == null || _closing) return;
            string root = form.RootPath;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            if (_loadingLocal || _localOpBusy) return;
            try
            {
                if (!LocalFileCopy.IsSameOrInside(_localPath, root)) return;
            }
            catch
            {
                return;
            }
            LoadLocalAsync(_localPath, false, true);
        }

        private void OnPaneModeChanged(object sender, EventArgs e)
        {
            string next = PaneModes.Normalize(_header.PaneMode);
            if (next == _paneMode) return;
            _paneMode = next;
            if (!LocalPaneVisible) _activePane = _remotePane;
            else if (!RemotePaneVisible) _activePane = _localPane;
            UpdatePaneVisibility();
            SaveSettingsSafe();
            _content.AutoScrollPosition = Point.Empty;
            LayoutChildren();
            if (!LocalPaneVisible) _remotePane.FocusList();
            else if (!RemotePaneVisible) _localPane.FocusList();
            SetStatus(next == PaneModes.Local
                ? "Local pane shown."
                : (next == PaneModes.Remote ? "Remote pane shown." : "Both panes shown."), StatusTone.Normal);
        }

        private void UpdatePaneVisibility()
        {
            if (_remotePane == null || _rail == null || _header == null || _localPane == null) return;
            _localPane.Visible = LocalPaneVisible;
            _remotePane.Visible = RemotePaneVisible;
            _rail.Visible = LocalPaneVisible && RemotePaneVisible;
            _header.SetPaneMode(_paneMode);
            _localPane.SetFooterHint(RemotePaneVisible
                ? "Drop files here to copy"
                : "Drop files here to copy " + Ui.Dot + " double-click to open");
            _settings.PaneMode = _paneMode;
            _settings.ShowRemotePane = RemotePaneVisible;
        }

        // ---------- connection ----------
        private async void OnConnectClicked(object sender, EventArgs e)
        {
            await ConnectOrDisconnectAsync();
        }

        private async Task ConnectOrDisconnectAsync()
        {
            if (_connecting) return;
            if (_connected)
            {
                if (_queue.IsBusy)
                {
                    Dialogs.Info(this, "Transfers are running", "Wait for the queue to finish, or cancel the current transfer before disconnecting.");
                    return;
                }
                if (_remoteOpBusy)
                {
                    Dialogs.Info(this, "Remote operation in progress", "Wait for the current remote file operation to finish before disconnecting.");
                    return;
                }
                DisconnectCurrent();
                SetStatus("Disconnected.", StatusTone.Normal);
                return;
            }

            if (_currentSite == null)
            {
                OpenSiteManagerInternal(true);
                if (_currentSite == null) return;
            }

            if (_paneMode == PaneModes.Local)
            {
                // Connecting always needs the remote pane to be visible so the user
                // can see the result.
                _paneMode = PaneModes.Both;
                UpdatePaneVisibility();
                SaveSettingsSafe();
                LayoutChildren();
            }

            SiteProfile site = _currentSite.Clone();
            FtpClientService client = new FtpClientService(site);
            _connecting = true;
            _header.SetConnectionState(false, true);
            _rail.SetActionsEnabled(false, false);
            _remotePane.SetRemoteConnected(false);
            _remotePane.List.SetBusy(true);
            _remotePane.List.SetItems(new List<FileEntry>());
            string startPath = FtpClientService.NormalizeRemoteDirectory(site.RemotePath);
            _remotePane.SetPath(startPath);
            if (!_queue.IsBusy) SetStatus("Connecting to " + site.Host + "...", StatusTone.Busy);
            bool success = false;
            try
            {
                List<FileEntry> entries = await Task.Run(delegate { return client.Connect(CancellationToken.None); });
                if (_closing)
                {
                    client.Dispose();
                    return;
                }
                _client = client;
                _connected = true;
                _connectedSiteId = site.Id;
                _remotePath = startPath;
                _remotePane.List.SetBusy(false);
                _remotePane.SetEmptyState("This folder is empty", "Upload files or create a folder to get started.");
                _remotePane.List.SetItems(entries);
                _remotePane.SetRemoteConnected(true);
                _remotePane.SetPath(_remotePath);
                _header.SetConnectionState(true, false);
                _rail.SetActionsEnabled(true, true);
                SetStatus("Connected to " + site.EndpointLabel + " over " + site.ProtocolLabel, StatusTone.Success);
                success = true;
            }
            catch (Exception ex)
            {
                client.Dispose();
                if (!_closing)
                {
                    _remotePane.List.SetBusy(false);
                    _remotePane.SetRemoteConnected(false);
                    _remotePane.List.SetItems(new List<FileEntry>());
                    _remotePane.SetEmptyState("Not connected", "Choose a site and tap Connect to browse the server.");
                    _remotePane.SetPath("/");
                    _rail.SetActionsEnabled(false, false);
                    SetStatus("Connection failed.", StatusTone.Error);
                    Dialogs.Error(this, "Could not connect", FtpClientService.DescribeException(ex));
                }
            }
            finally
            {
                _connecting = false;
                if (!success)
                {
                    _header.SetConnectionState(false, false);
                    UpdateHeaderSiteLabel();
                }
            }

            if (success && !_closing && !string.IsNullOrEmpty(site.LocalPath) && Directory.Exists(site.LocalPath))
            {
                await LoadLocalAsync(site.LocalPath, true, false);
            }
        }

        private void DisconnectCurrent()
        {
            if (_client != null)
            {
                _client.Dispose();
                _client = null;
            }
            _connected = false;
            _connectedSiteId = "";
            _remotePath = "/";
            _remotePane.List.SetBusy(false);
            _remotePane.List.SetItems(new List<FileEntry>());
            _remotePane.SetRemoteConnected(false);
            _remotePane.SetEmptyState("Not connected", "Choose a site and tap Connect to browse the server.");
            _remotePane.SetPath("/");
            _rail.SetActionsEnabled(false, false);
            _header.SetConnectionState(false, false);
            UpdateHeaderSiteLabel();
        }

        // ---------- local pane ----------
        private async void InitializeLocalAsync()
        {
            bool ok = await LoadLocalAsync(_localPath, true, true);
            if (ok && !_closing && !_queue.IsBusy) SetStatus("Ready", StatusTone.Normal);
        }

        private async Task<bool> LoadLocalAsync(string rawPath, bool persist, bool announce)
        {
            if (_loadingLocal) return false;
            string full;
            try
            {
                full = ResolveLocalPath(rawPath);
            }
            catch (Exception ex)
            {
                string message = FtpClientService.DescribeException(ex);
                SetStatus(message, StatusTone.Error);
                Dialogs.Error(this, "Can't open local folder", message);
                return false;
            }

            _loadingLocal = true;
            _localPath = full;
            _localPane.SetPath(full);
            _localPane.List.SetBusy(true);
            _localPane.List.SetItems(new List<FileEntry>());
            if (announce && !_queue.IsBusy) SetStatus("Reading local folder...", StatusTone.Busy);
            try
            {
                bool showHidden = _showHiddenFiles;
                List<FileEntry> entries = await Task.Run(delegate { return EnumerateLocal(full); });
                if (_closing) return false;
                _localPane.List.SetBusy(false);
                _localPane.SetEmptyState("This folder is empty", "Use New folder to create something here.");
                entries = FilterHiddenEntries(entries, showHidden);
                _localPane.List.SetItems(entries);
                _settings.LocalPath = full;
                if (persist) SaveSettingsSafe();
                if (announce && !_queue.IsBusy)
                {
                    SetStatus(entries.Count == 0 ? "Local folder is empty." : Ui.Plural(entries.Count, "item", "items") + " in local folder.", StatusTone.Normal);
                }
                return true;
            }
            catch (Exception ex)
            {
                if (_closing) return false;
                _localPane.List.SetBusy(false);
                _localPane.List.SetItems(new List<FileEntry>());
                _localPane.SetEmptyState("Can't open this folder", FtpClientService.DescribeException(ex));
                if (!_queue.IsBusy) SetStatus("Could not open the local folder.", StatusTone.Error);
                return false;
            }
            finally
            {
                _loadingLocal = false;
            }
        }

        private string ResolveLocalPath(string rawPath)
        {
            string text = (rawPath ?? "").Trim().Trim('"');
            if (text.Length == 0) throw new ArgumentException("Enter a folder path.");
            if (!Path.IsPathRooted(text)) text = Path.Combine(_localPath, text);
            string full = Path.GetFullPath(text);
            if (!Directory.Exists(full)) throw new DirectoryNotFoundException("The folder does not exist: " + full);
            return full;
        }

        private static List<FileEntry> EnumerateLocal(string folder)
        {
            DirectoryInfo directory = new DirectoryInfo(folder);
            if (!directory.Exists) throw new DirectoryNotFoundException("The folder does not exist: " + folder);
            FileSystemInfo[] infos = directory.GetFileSystemInfos();
            List<FileEntry> entries = new List<FileEntry>(infos.Length);
            for (int i = 0; i < infos.Length; i++)
            {
                FileSystemInfo info = infos[i];
                try
                {
                    FileEntry entry = new FileEntry();
                    entry.Name = info.Name;
                    FileAttributes attributes = info.Attributes;
                    entry.IsDirectory = (attributes & FileAttributes.Directory) != 0;
                    entry.IsHidden = FileEntry.IsLocalHidden(info.Name, attributes);
                    if (!entry.IsDirectory)
                    {
                        FileInfo file = info as FileInfo;
                        entry.Size = file == null ? 0 : file.Length;
                    }
                    entry.Modified = info.LastWriteTime;
                    entries.Add(entry);
                }
                catch
                {
                }
            }
            return entries;
        }

        private static List<FileEntry> FilterHiddenEntries(List<FileEntry> entries, bool showHidden)
        {
            if (showHidden) return entries;
            List<FileEntry> visible = new List<FileEntry>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                if (!entries[i].IsHidden) visible.Add(entries[i]);
            }
            return visible;
        }

        private void OnLocalUpClicked(object sender, EventArgs e)
        {
            try
            {
                DirectoryInfo parent = Directory.GetParent(_localPath);
                if (parent == null)
                {
                    SetStatus("Already at the top of this drive.", StatusTone.Normal);
                    return;
                }
                LoadLocalAsync(parent.FullName, true, true);
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, StatusTone.Error);
            }
        }

        private void OnLocalRefreshClicked(object sender, EventArgs e)
        {
            if (_loadingLocal) return;
            LoadLocalAsync(_localPath, false, true);
        }

        private void OnLocalPathEntered(string path)
        {
            if (_loadingLocal) return;
            LoadLocalAsync(path, true, true);
        }

        private void OnLocalQuickClicked(object sender, EventArgs e)
        {
            int since = unchecked(Environment.TickCount - MenuPopup.LastClosedTick);
            if (since >= 0 && since < 220) return;
            ShowPlacesMenu();
        }

        private void ShowPlacesMenu()
        {
            List<PopupMenuItem> items = new List<PopupMenuItem>();
            AddPlaceItem(items, "Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppIcon.Monitor);
            AddPlaceItem(items, "Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), AppIcon.Folder);
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(profile)) AddPlaceItem(items, "Downloads", Path.Combine(profile, "Downloads"), AppIcon.Download);
            AddPlaceItem(items, "Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), AppIcon.Folder);
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                bool dividerAdded = false;
                for (int i = 0; i < drives.Length; i++)
                {
                    DriveInfo drive = drives[i];
                    bool ready;
                    try { ready = drive.IsReady; } catch { ready = false; }
                    if (!ready) continue;
                    if (!dividerAdded && items.Count > 0)
                    {
                        PopupMenuItem divider = new PopupMenuItem();
                        divider.IsDivider = true;
                        items.Add(divider);
                        dividerAdded = true;
                    }
                    string label = "";
                    try { label = drive.VolumeLabel; } catch { }
                    string driveName = drive.Name.TrimEnd('\\');
                    string title = string.IsNullOrWhiteSpace(label) ? drive.DriveType + " (" + driveName + ")" : label + " (" + driveName + ")";
                    string free = "";
                    try { free = Ui.FormatSize(drive.AvailableFreeSpace); } catch { }
                    PopupMenuItem item = new PopupMenuItem();
                    item.Text = title;
                    item.Subtitle = driveName + "  " + Ui.Dot + "  " + free + " free";
                    item.Icon = AppIcon.Drive;
                    string root = drive.RootDirectory.FullName;
                    item.Action = delegate { NavigateLocalFromMenu(root); };
                    items.Add(item);
                }
            }
            catch
            {
            }
            if (items.Count == 0) return;
            MenuPopup menu = new MenuPopup(items, 360);
            menu.ShowFor(_localPane.QuickAnchor);
        }

        private void AddPlaceItem(List<PopupMenuItem> items, string title, string path, AppIcon icon)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string full;
            try { full = Path.GetFullPath(path); if (!Directory.Exists(full)) return; }
            catch { return; }
            PopupMenuItem item = new PopupMenuItem();
            item.Text = title;
            item.Subtitle = full;
            item.Icon = icon;
            item.Action = delegate { NavigateLocalFromMenu(full); };
            items.Add(item);
        }

        private async void NavigateLocalFromMenu(string path)
        {
            await LoadLocalAsync(path, true, true);
        }

        private static string ValidateLocalName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Enter a name.";
            if (name == "." || name == "..") return "That name is reserved.";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "A name cannot contain any of: \\ / : * ? \" < > |";
            if (name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal)) return "A name cannot end with a dot or a space.";
            string upper = name.ToUpperInvariant();
            string stem = upper;
            int dot = stem.IndexOf('.');
            if (dot >= 0) stem = stem.Substring(0, dot);
            string[] reserved = new string[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
            for (int i = 0; i < reserved.Length; i++)
            {
                if (stem == reserved[i]) return "That name is reserved by Windows.";
            }
            return "";
        }

        private static string ValidateRemoteName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Enter a name.";
            if (name == "." || name == "..") return "That name is reserved.";
            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0) return "A remote name cannot contain / or \\.";
            return "";
        }

        private async void OnLocalNewFolderClicked(object sender, EventArgs e)
        {
            if (_localOpBusy) { SetStatus("A local file operation is still running.", StatusTone.Normal); return; }
            string name = InputDialog.Ask(this, "New folder", "Create a new folder inside:\n" + _localPath, "New folder", "Create", ValidateLocalName, "Folder name");
            if (name == null) return;
            string path = Path.Combine(_localPath, name);
            if (Directory.Exists(path) || File.Exists(path))
            {
                Dialogs.Error(this, "Already exists", "An item named \"" + name + "\" already exists in this folder.");
                return;
            }
            _localOpBusy = true;
            try
            {
                await Task.Run(delegate { Directory.CreateDirectory(path); });
                if (!_closing) SetStatus("Created folder \"" + name + "\".", StatusTone.Success);
            }
            catch (Exception ex)
            {
                if (!_closing) Dialogs.Error(this, "Could not create folder", ex.Message);
            }
            finally
            {
                _localOpBusy = false;
            }
            if (!_closing) await LoadLocalAsync(_localPath, false, false);
        }

        private async void OnLocalRenameClicked(object sender, EventArgs e)
        {
            if (_localOpBusy) { SetStatus("A local file operation is still running.", StatusTone.Normal); return; }
            List<FileEntry> entries = _localPane.List.GetActionEntries();
            if (entries.Count == 0) { SetStatus("Check or highlight an item to rename.", StatusTone.Normal); return; }
            if (entries.Count > 1) { SetStatus("Select a single item to rename.", StatusTone.Normal); return; }
            FileEntry entry = entries[0];
            string newName = InputDialog.Ask(this, "Rename item", "Enter a new name for:\n" + entry.Name, entry.Name, "Rename", ValidateLocalName, "New name");
            if (newName == null || newName == entry.Name) return;
            string oldPath = Path.Combine(_localPath, entry.Name);
            string newPath = Path.Combine(_localPath, newName);
            bool caseOnly = string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase);
            if (!caseOnly && (File.Exists(newPath) || Directory.Exists(newPath)))
            {
                Dialogs.Error(this, "Already exists", "An item named \"" + newName + "\" already exists in this folder.");
                return;
            }
            _localOpBusy = true;
            try
            {
                bool isDirectory = entry.IsDirectory;
                await Task.Run(delegate
                {
                    if (caseOnly)
                    {
                        string temp = newPath + ".powerftp-rename-" + Guid.NewGuid().ToString("N");
                        if (isDirectory) Directory.Move(oldPath, temp); else File.Move(oldPath, temp);
                        if (isDirectory) Directory.Move(temp, newPath); else File.Move(temp, newPath);
                    }
                    else
                    {
                        if (isDirectory) Directory.Move(oldPath, newPath); else File.Move(oldPath, newPath);
                    }
                });
                if (!_closing) SetStatus("Renamed \"" + entry.Name + "\" to \"" + newName + "\".", StatusTone.Success);
            }
            catch (Exception ex)
            {
                if (!_closing) Dialogs.Error(this, "Could not rename item", ex.Message);
            }
            finally
            {
                _localOpBusy = false;
            }
            if (!_closing) await LoadLocalAsync(_localPath, false, false);
        }

        private static string FormatDeleteFailures(IList<string> failures)
        {
            const int maxShown = 8;
            int shown = Math.Min(maxShown, failures.Count);
            string text = failures.Count == 1
                ? "1 item could not be deleted:"
                : failures.Count.ToString() + " items could not be deleted:";
            text += Environment.NewLine + Environment.NewLine;
            for (int i = 0; i < shown; i++)
            {
                if (i > 0) text += Environment.NewLine;
                text += failures[i];
            }
            if (failures.Count > shown)
            {
                text += Environment.NewLine + "... and " + (failures.Count - shown).ToString() + " more.";
            }
            text += Environment.NewLine + Environment.NewLine +
                "The rest of the selection was still processed. Close any program using the failed items or check their permissions, then try again.";
            return text;
        }

        private async void OnLocalDeleteClicked(object sender, EventArgs e)
        {
            if (_localOpBusy) { SetStatus("A local file operation is still running.", StatusTone.Normal); return; }
            List<FileEntry> entries = _localPane.List.GetActionEntries();
            if (entries.Count == 0) { SetStatus("Check or highlight items to delete.", StatusTone.Normal); return; }
            bool confirmed = Dialogs.Confirm(this, "Delete local items",
                "Permanently delete " + Ui.Plural(entries.Count, "item", "items") + " from:\n" + _localPath +
                "\n\nFolders and their contents will be deleted. This cannot be undone.", "Delete", true);
            if (!confirmed) return;
            _localOpBusy = true;
            try
            {
                List<string> paths = new List<string>();
                for (int i = 0; i < entries.Count; i++) paths.Add(Path.Combine(_localPath, entries[i].Name));
                List<string> failures = await Task.Run(delegate
                {
                    return LocalFileDeletion.DeletePaths(paths);
                });
                if (failures.Count == 0)
                {
                    if (!_closing) SetStatus("Deleted " + Ui.Plural(entries.Count, "local item", "local items") + ".", StatusTone.Success);
                }
                else if (!_closing)
                {
                    Dialogs.Error(this, "Could not delete every item", FormatDeleteFailures(failures));
                    SetStatus("Some local items could not be deleted.", StatusTone.Error);
                }
            }
            catch (Exception ex)
            {
                if (!_closing) Dialogs.Error(this, "Could not delete every item", ex.Message);
            }
            finally
            {
                _localOpBusy = false;
            }
            if (!_closing) await LoadLocalAsync(_localPath, false, false);
        }

        private async void OnLocalActivated(FileEntry entry)
        {
            if (entry == null || _closing) return;
            if (entry.IsDirectory)
            {
                await LoadLocalAsync(Path.Combine(_localPath, entry.Name), true, true);
            }
            else if (!RemotePaneVisible)
            {
                OpenLocalFile(entry);
            }
            else
            {
                StartUpload();
            }
        }

        private void OpenLocalFile(FileEntry entry)
        {
            string path = Path.Combine(_localPath, entry.Name);
            try
            {
                if (!File.Exists(path))
                {
                    SetStatus("The file no longer exists.", StatusTone.Error);
                    return;
                }
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = path;
                info.UseShellExecute = true;
                string folder = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder)) info.WorkingDirectory = folder;
                Process.Start(info);
                SetStatus("Opened " + entry.Name + " with the default application.", StatusTone.Normal);
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Could not open file", ex.Message);
            }
        }

        // ---------- remote pane ----------
        private async Task<bool> LoadRemoteAsync(string rawPath, bool announce)
        {
            if (!_connected || _client == null || _loadingRemote) return false;
            string normalized = FtpClientService.NormalizeRemoteDirectory(rawPath);
            FtpClientService client = _client;
            _loadingRemote = true;
            _remotePath = normalized;
            _remotePane.SetPath(normalized);
            _remotePane.List.SetBusy(true);
            _remotePane.List.SetItems(new List<FileEntry>());
            try
            {
                bool showHidden = _showHiddenFiles;
                List<FileEntry> entries = await Task.Run(delegate { return client.ListDirectory(normalized, showHidden, CancellationToken.None); });
                if (_closing || _client != client) return false;
                _remotePane.List.SetBusy(false);
                _remotePane.SetEmptyState("This folder is empty", "Upload files or create a folder to get started.");
                entries = FilterHiddenEntries(entries, showHidden);
                _remotePane.List.SetItems(entries);
                _remotePane.SetPath(normalized);
                if (announce && !_queue.IsBusy)
                {
                    SetStatus(entries.Count == 0 ? "Remote folder is empty." : Ui.Plural(entries.Count, "item", "items") + " in remote folder.", StatusTone.Normal);
                }
                return true;
            }
            catch (Exception ex)
            {
                if (_closing || _client != client) return false;
                _remotePane.List.SetBusy(false);
                _remotePane.List.SetItems(new List<FileEntry>());
                _remotePane.SetEmptyState("Can't open this folder", FtpClientService.DescribeException(ex));
                if (!_queue.IsBusy) SetStatus("Could not open the remote folder.", StatusTone.Error);
                return false;
            }
            finally
            {
                _loadingRemote = false;
            }
        }

        private void OnRemoteUpClicked(object sender, EventArgs e)
        {
            if (!_connected || _loadingRemote) return;
            string parent = FtpClientService.GetParentRemoteDirectory(_remotePath);
            if (string.Equals(parent, _remotePath, StringComparison.Ordinal)) return;
            LoadRemoteAsync(parent, true);
        }

        private void OnRemoteRefreshClicked(object sender, EventArgs e)
        {
            if (!_connected || _loadingRemote) return;
            LoadRemoteAsync(_remotePath, true);
        }

        private void OnRemoteQuickClicked(object sender, EventArgs e)
        {
            if (!_connected || _loadingRemote) return;
            if (_remotePath == "/") return;
            LoadRemoteAsync("/", true);
        }

        private void OnRemotePathEntered(string path)
        {
            if (!_connected || _loadingRemote) return;
            LoadRemoteAsync(path, true);
        }

        private void OnRemoteActivated(FileEntry entry)
        {
            if (entry == null || !_connected || _closing) return;
            if (entry.IsDirectory)
            {
                LoadRemoteAsync(FtpClientService.CombineRemoteDirectory(_remotePath, entry.Name), true);
            }
            else
            {
                StartDownload();
            }
        }

        private async void OnRemoteNewFolderClicked(object sender, EventArgs e)
        {
            if (!_connected || _client == null) return;
            if (_remoteOpBusy) { SetStatus("A remote file operation is still running.", StatusTone.Normal); return; }
            string name = InputDialog.Ask(this, "New remote folder", "Create a new folder inside:\n" + _remotePath, "New folder", "Create", ValidateRemoteName, "Folder name");
            if (name == null) return;
            FtpClientService client = _client;
            _remoteOpBusy = true;
            try
            {
                await Task.Run(delegate { client.MakeDirectory(FtpClientService.CombineRemoteDirectory(_remotePath, name), CancellationToken.None); });
                if (!_closing) SetStatus("Created remote folder \"" + name + "\".", StatusTone.Success);
            }
            catch (Exception ex)
            {
                if (!_closing) Dialogs.Error(this, "Could not create remote folder", FtpClientService.DescribeException(ex));
            }
            finally
            {
                _remoteOpBusy = false;
            }
            if (!_closing) await LoadRemoteAsync(_remotePath, false);
        }

        private async void OnRemoteRenameClicked(object sender, EventArgs e)
        {
            if (!_connected || _client == null) return;
            if (_remoteOpBusy) { SetStatus("A remote file operation is still running.", StatusTone.Normal); return; }
            List<FileEntry> entries = _remotePane.List.GetActionEntries();
            if (entries.Count == 0) { SetStatus("Check or highlight a remote item to rename.", StatusTone.Normal); return; }
            if (entries.Count > 1) { SetStatus("Select a single remote item to rename.", StatusTone.Normal); return; }
            FileEntry entry = entries[0];
            string newName = InputDialog.Ask(this, "Rename remote item", "Enter a new name for:\n" + entry.Name, entry.Name, "Rename", ValidateRemoteName, "New name");
            if (newName == null || newName == entry.Name) return;
            FtpClientService client = _client;
            string directory = _remotePath;
            _remoteOpBusy = true;
            try
            {
                await Task.Run(delegate { client.Rename(directory, entry.Name, newName, CancellationToken.None); });
                if (!_closing) SetStatus("Renamed remote item to \"" + newName + "\".", StatusTone.Success);
            }
            catch (Exception ex)
            {
                if (!_closing) Dialogs.Error(this, "Could not rename remote item", FtpClientService.DescribeException(ex));
            }
            finally
            {
                _remoteOpBusy = false;
            }
            if (!_closing) await LoadRemoteAsync(_remotePath, false);
        }

        private async void OnRemoteDeleteClicked(object sender, EventArgs e)
        {
            if (!_connected || _client == null) return;
            if (_remoteOpBusy) { SetStatus("A remote file operation is still running.", StatusTone.Normal); return; }
            List<FileEntry> entries = _remotePane.List.GetActionEntries();
            if (entries.Count == 0) { SetStatus("Check or highlight remote items to delete.", StatusTone.Normal); return; }
            bool confirmed = Dialogs.Confirm(this, "Delete remote items",
                "Permanently delete " + Ui.Plural(entries.Count, "item", "items") + " from:\n" + _remotePath +
                "\n\nFolders and their contents will be deleted from the server. This cannot be undone.", "Delete", true);
            if (!confirmed) return;
            FtpClientService client = _client;
            string directory = _remotePath;
            List<FileEntry> targets = new List<FileEntry>(entries);
            _remoteOpBusy = true;
            try
            {
                List<string> failures = Dialogs.WaitFor(this, "Deleting remote items",
                    "Please wait while the selected remote items and their contents are deleted. This may take a while.",
                    delegate
                {
                    List<string> failed = new List<string>();
                    for (int i = 0; i < targets.Count; i++)
                    {
                        FileEntry entry = targets[i];
                        string remotePath = entry.IsDirectory
                            ? FtpClientService.CombineRemoteDirectory(directory, entry.Name)
                            : FtpClientService.CombineRemotePath(directory, entry.Name);
                        try
                        {
                            if (entry.IsDirectory)
                            {
                                List<string> childFailures = client.DeleteRemoteDirectoryRecursive(remotePath, null, CancellationToken.None);
                                if (childFailures != null) failed.AddRange(childFailures);
                            }
                            else
                            {
                                client.DeleteFile(remotePath, CancellationToken.None);
                            }
                        }
                        catch (Exception ex)
                        {
                            if (ex is OperationCanceledException) throw;
                            failed.Add(remotePath + "  -  " + FtpClientService.DescribeException(ex));
                        }
                    }
                    return failed;
                });
                if (failures.Count == 0)
                {
                    if (!_closing) SetStatus("Deleted " + Ui.Plural(targets.Count, "remote item", "remote items") + ".", StatusTone.Success);
                }
                else if (!_closing)
                {
                    Dialogs.Error(this, "Could not delete every remote item", FormatDeleteFailures(failures));
                    SetStatus("Some remote items could not be deleted.", StatusTone.Error);
                }
            }
            catch (Exception ex)
            {
                if (!_closing) Dialogs.Error(this, "Could not delete every remote item", FtpClientService.DescribeException(ex));
            }
            finally
            {
                _remoteOpBusy = false;
            }
            if (!_closing) await LoadRemoteAsync(_remotePath, false);
        }

        // ---------- transfers ----------
        private void OnUploadClicked(object sender, EventArgs e)
        {
            StartUpload();
        }

        private void OnDownloadClicked(object sender, EventArgs e)
        {
            StartDownload();
        }

        private void StartUpload()
        {
            if (!_connected || _client == null)
            {
                Dialogs.Info(this, "Not connected", "Connect to a site before uploading files.");
                return;
            }
            if (_loadingLocal || _loadingRemote)
            {
                SetStatus("Wait for the folders to finish loading.", StatusTone.Normal);
                return;
            }
            List<FileEntry> entries = _localPane.List.GetActionEntries();
            if (entries.Count == 0)
            {
                SetStatus("Check or highlight local files to upload.", StatusTone.Normal);
                return;
            }

            HashSet<string> remoteNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<FileEntry> remoteEntries = _remotePane.List.GetEntriesSnapshot();
            for (int i = 0; i < remoteEntries.Count; i++) remoteNames.Add(remoteEntries[i].Name);
            int conflicts = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (remoteNames.Contains(entries[i].Name)) conflicts++;
            }
            if (conflicts > 0)
            {
                bool overwrite = Dialogs.Confirm(this, "Overwrite remote items?",
                    Ui.Plural(conflicts, "item", "items") + " already exist in " + _remotePath +
                    ". Uploading will overwrite those files and may merge folders. Continue?", "Overwrite", true);
                if (!overwrite) return;
            }

            string remoteDirectory = FtpClientService.NormalizeRemoteDirectory(_remotePath);
            for (int i = 0; i < entries.Count; i++)
            {
                FileEntry entry = entries[i];
                string localPath = Path.Combine(_localPath, entry.Name);
                if (entry.IsDirectory)
                {
                    _queue.Enqueue(TransferKind.UploadDirectory, localPath,
                        FtpClientService.CombineRemoteDirectory(remoteDirectory, entry.Name), entry.Name + "/", 0);
                }
                else
                {
                    _queue.Enqueue(TransferKind.UploadFile, localPath,
                        FtpClientService.CombineRemotePath(remoteDirectory, entry.Name), entry.Name, entry.Size);
                }
            }
            _localPane.List.ClearSelectionAndChecks();
            SetStatus("Queued " + Ui.Plural(entries.Count, "upload", "uploads") + ".", StatusTone.Busy);
        }

        private async void OnLocalPaneFilesDropped(string[] paths)
        {
            if (paths == null || paths.Length == 0 || _closing) return;
            if (_localOpBusy)
            {
                SetStatus("A local file operation is still running.", StatusTone.Normal);
                return;
            }
            if (_loadingLocal)
            {
                SetStatus("Wait for the local folder to finish loading.", StatusTone.Normal);
                return;
            }

            string localDirectory = _localPath;
            List<string> sources = new List<string>();
            List<string> destinations = new List<string>();
            List<string> names = new List<string>();
            List<string> issues = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < paths.Length; i++)
            {
                string raw = paths[i];
                if (string.IsNullOrEmpty(raw)) continue;
                string sourcePath;
                bool isDirectory;
                try
                {
                    sourcePath = Path.GetFullPath(raw);
                    isDirectory = Directory.Exists(sourcePath);
                    if (!isDirectory && !File.Exists(sourcePath)) continue;
                    if (!seen.Add(sourcePath)) continue;
                }
                catch
                {
                    continue;
                }

                string name;
                try
                {
                    name = Path.GetFileName(sourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                }
                catch
                {
                    name = "";
                }
                if (string.IsNullOrEmpty(name))
                {
                    issues.Add("A drive root cannot be copied into " + localDirectory + ".");
                    continue;
                }

                string destinationPath;
                try
                {
                    destinationPath = Path.Combine(localDirectory, name);
                }
                catch (Exception ex)
                {
                    issues.Add("\"" + name + "\" could not be copied: " + ex.Message);
                    continue;
                }
                if (LocalFileCopy.IsSamePath(sourcePath, destinationPath)) continue;

                try
                {
                    if ((File.GetAttributes(sourcePath) & FileAttributes.ReparsePoint) != 0)
                    {
                        issues.Add("\"" + name + "\" is a symbolic link or junction and is not copied.");
                        continue;
                    }
                }
                catch
                {
                    issues.Add("\"" + name + "\" could not be read.");
                    continue;
                }

                if (isDirectory)
                {
                    if (LocalFileCopy.IsSameOrInside(destinationPath, sourcePath))
                    {
                        issues.Add("\"" + name + "\" is a folder that contains this destination and cannot be copied into itself.");
                        continue;
                    }
                    if (File.Exists(destinationPath))
                    {
                        issues.Add("\"" + name + "\" is a folder, but a file with that name already exists in " + localDirectory + ".");
                        continue;
                    }
                }
                else if (Directory.Exists(destinationPath))
                {
                    issues.Add("\"" + name + "\" is a file, but a folder with that name already exists in " + localDirectory + ".");
                    continue;
                }

                if (!targets.Add(destinationPath))
                {
                    issues.Add("Two dropped items are both named \"" + name + "\".");
                    continue;
                }
                names.Add(name);
                sources.Add(sourcePath);
                destinations.Add(destinationPath);
            }

            if (issues.Count > 0)
            {
                Dialogs.Error(this, "Cannot copy these items", string.Join("\n", issues.ToArray()));
                return;
            }
            if (sources.Count == 0)
            {
                SetStatus("Nothing to copy was dropped.", StatusTone.Normal);
                return;
            }

            int conflicts = 0;
            for (int i = 0; i < destinations.Count; i++)
            {
                if (File.Exists(destinations[i]) || Directory.Exists(destinations[i])) conflicts++;
            }
            if (conflicts > 0)
            {
                bool overwrite = Dialogs.Confirm(this, "Overwrite local items?",
                    Ui.Plural(conflicts, "dropped item already exists", "dropped items already exist") + " in " + localDirectory +
                    ". Copying will overwrite those files and may merge folders. Continue?", "Overwrite", true);
                if (!overwrite) return;
            }

            _localOpBusy = true;
            SetStatus("Copying " + Ui.Plural(sources.Count, "item", "items") + " to " + localDirectory + "...", StatusTone.Busy);
            int copied = 0;
            List<string> failures = new List<string>();
            IProgress<string> progress = new Progress<string>(delegate(string currentFile)
            {
                if (!_closing) SetStatus("Copying " + currentFile + " to " + localDirectory + "...", StatusTone.Busy);
            });
            try
            {
                await Task.Run(delegate
                {
                    for (int i = 0; i < sources.Count; i++)
                    {
                        try
                        {
                            LocalFileCopy.CopyPath(sources[i], destinations[i],
                                delegate(string currentFile) { progress.Report(currentFile); });
                            copied++;
                        }
                        catch (Exception ex)
                        {
                            failures.Add(names[i] + ": " + ex.Message);
                        }
                    }
                });
            }
            finally
            {
                _localOpBusy = false;
            }
            if (_closing) return;
            if (failures.Count == 0)
            {
                SetStatus("Copied " + Ui.Plural(copied, "item", "items") + " to " + localDirectory + ".", StatusTone.Success);
            }
            else
            {
                SetStatus("Copied " + Ui.Plural(copied, "item", "items") + "; " + failures.Count + " failed.", StatusTone.Error);
                Dialogs.Error(this, "Some items could not be copied", string.Join("\n", failures.ToArray()));
            }
            await LoadLocalAsync(_localPath, false, false);
        }

        private void OnRemotePaneFilesDropped(string[] paths)
        {
            if (paths == null || paths.Length == 0) return;
            if (!_connected || _client == null)
            {
                Dialogs.Info(this, "Not connected", "Connect to a site before uploading files.");
                return;
            }
            if (_loadingRemote)
            {
                SetStatus("Wait for the remote folder to finish loading.", StatusTone.Normal);
                return;
            }

            List<FileSystemInfo> uploads = new List<FileSystemInfo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < paths.Length; i++)
            {
                string path = paths[i];
                if (string.IsNullOrEmpty(path)) continue;
                try
                {
                    FileSystemInfo item = null;
                    if (File.Exists(path)) item = new FileInfo(path);
                    else if (Directory.Exists(path)) item = new DirectoryInfo(path);
                    if (item == null || string.IsNullOrEmpty(item.Name) || !FtpClientService.IsValidRemoteName(item.Name)) continue;
                    if (!seen.Add(item.FullName)) continue;
                    uploads.Add(item);
                }
                catch
                {
                }
            }
            if (uploads.Count == 0)
            {
                SetStatus("Nothing uploadable was dropped.", StatusTone.Error);
                return;
            }

            HashSet<string> remoteNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<FileEntry> remoteEntries = _remotePane.List.GetEntriesSnapshot();
            for (int i = 0; i < remoteEntries.Count; i++) remoteNames.Add(remoteEntries[i].Name);
            int conflicts = 0;
            for (int i = 0; i < uploads.Count; i++)
            {
                if (remoteNames.Contains(uploads[i].Name)) conflicts++;
            }
            if (conflicts > 0)
            {
                bool overwrite = Dialogs.Confirm(this, "Overwrite remote items?",
                    Ui.Plural(conflicts, "dropped item already exists", "dropped items already exist") + " in " + _remotePath +
                    ". Uploading will overwrite those files and may merge folders. Continue?", "Overwrite", true);
                if (!overwrite) return;
            }

            string remoteDirectory = FtpClientService.NormalizeRemoteDirectory(_remotePath);
            for (int i = 0; i < uploads.Count; i++)
            {
                FileSystemInfo item = uploads[i];
                FileInfo file = item as FileInfo;
                if (file != null)
                {
                    _queue.Enqueue(TransferKind.UploadFile, file.FullName,
                        FtpClientService.CombineRemotePath(remoteDirectory, item.Name), item.Name, file.Length);
                }
                else
                {
                    _queue.Enqueue(TransferKind.UploadDirectory, item.FullName,
                        FtpClientService.CombineRemoteDirectory(remoteDirectory, item.Name), item.Name + "/", 0);
                }
            }
            SetStatus("Queued " + Ui.Plural(uploads.Count, "upload", "uploads") + " from drag and drop.", StatusTone.Busy);
        }

        private void StartDownload()
        {
            if (!_connected || _client == null)
            {
                Dialogs.Info(this, "Not connected", "Connect to a site before downloading files.");
                return;
            }
            if (_loadingLocal || _loadingRemote)
            {
                SetStatus("Wait for the folders to finish loading.", StatusTone.Normal);
                return;
            }
            List<FileEntry> entries = _remotePane.List.GetActionEntries();
            if (entries.Count == 0)
            {
                SetStatus("Check or highlight remote files to download.", StatusTone.Normal);
                return;
            }

            string localDirectory = _localPath;
            int conflicts = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                string target = Path.Combine(localDirectory, FtpClientService.SanitizeLocalFileName(entries[i].Name));
                if (File.Exists(target) || Directory.Exists(target)) conflicts++;
            }
            if (conflicts > 0)
            {
                bool overwrite = Dialogs.Confirm(this, "Overwrite local items?",
                    Ui.Plural(conflicts, "item", "items") + " already exist in " + localDirectory +
                    ". Downloading will overwrite those files and may merge folders. Continue?", "Overwrite", true);
                if (!overwrite) return;
            }

            string remoteDirectory = FtpClientService.NormalizeRemoteDirectory(_remotePath);
            for (int i = 0; i < entries.Count; i++)
            {
                FileEntry entry = entries[i];
                string target = Path.Combine(localDirectory, FtpClientService.SanitizeLocalFileName(entry.Name));
                if (entry.IsDirectory)
                {
                    _queue.Enqueue(TransferKind.DownloadDirectory, target,
                        FtpClientService.CombineRemoteDirectory(remoteDirectory, entry.Name), entry.Name + "/", 0);
                }
                else
                {
                    _queue.Enqueue(TransferKind.DownloadFile, target,
                        FtpClientService.CombineRemotePath(remoteDirectory, entry.Name), entry.Name, entry.Size);
                }
            }
            _remotePane.List.ClearSelectionAndChecks();
            SetStatus("Queued " + Ui.Plural(entries.Count, "download", "downloads") + ".", StatusTone.Busy);
        }

        private void OnQueueClicked(object sender, EventArgs e)
        {
            using (TransferQueueForm dialog = new TransferQueueForm(_queue))
            {
                dialog.ShowDialog(this);
            }
        }

        private void OnCancelClicked(object sender, EventArgs e)
        {
            _queue.CancelCurrent();
            SetStatus("Canceling the current transfer...", StatusTone.Busy);
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            if (_closing) return;
            List<TransferJob> jobs = _queue.GetSnapshot();
            int active = 0;
            TransferJob running = null;
            for (int i = 0; i < jobs.Count; i++)
            {
                TransferJob job = jobs[i];
                if (job.Status == TransferStatus.Queued || job.Status == TransferStatus.Running) active++;
                if (running == null && job.Status == TransferStatus.Running) running = job;
            }
            _statusBar.SetQueueState(active, running != null);
            if (running != null)
            {
                bool directoryWithCount = running.IsDirectory && running.FilesTotal > 0;
                bool marquee = !directoryWithCount && (running.IsDirectory || running.TotalBytes <= 0);
                if (directoryWithCount) _statusBar.SetProgress((double)running.FilesDone / running.FilesTotal, false);
                else if (marquee) _statusBar.SetProgress(0, true);
                else _statusBar.SetProgress((double)running.BytesDone / running.TotalBytes, false);
                string status;
                if (directoryWithCount)
                {
                    status = running.DescribeDirectoryProgress();
                }
                else
                {
                    status = (running.IsUpload ? "Uploading " : "Downloading ") + running.DisplayName;
                    if (marquee)
                    {
                        if (!string.IsNullOrEmpty(running.CurrentItem)) status += "  " + Ui.Dot + "  " + running.CurrentItem;
                    }
                    else
                    {
                        int percent = (int)Math.Min(100L, running.BytesDone * 100L / Math.Max(1L, running.TotalBytes));
                        status = percent.ToString() + "%  " + Ui.Dot + "  " + status;
                    }
                }
                SetStatus(status, StatusTone.Busy);
            }
            else
            {
                _statusBar.SetProgress(0, false);
            }

            int serial = _queue.CompletionSerial;
            if (serial != _lastCompletionSerial)
            {
                _lastCompletionSerial = serial;
                int completed = _queue.LastBatchCompleted;
                int failed = _queue.LastBatchFailed;
                int canceled = _queue.LastBatchCanceled;
                if (failed > 0)
                {
                    string message = "Finished: " + completed + " completed, " + failed + " failed";
                    if (canceled > 0) message += ", " + canceled + " canceled";
                    message += ". Open Queue for details.";
                    SetStatus(message, StatusTone.Error);
                }
                else if (completed == 0 && canceled > 0)
                {
                    SetStatus("Transfer canceled.", StatusTone.Normal);
                }
                else
                {
                    string message = "Transfers complete: " + Ui.Plural(completed, "item", "items") + ".";
                    if (canceled > 0) message += " " + Ui.Plural(canceled, "item was", "items were") + " canceled.";
                    SetStatus(message, StatusTone.Success);
                }
                RefreshAfterTransfersAsync();
            }
        }

        private async void RefreshAfterTransfersAsync()
        {
            if (_closing) return;
            await LoadLocalAsync(_localPath, false, false);
            if (!_closing && _connected && _client != null) await LoadRemoteAsync(_remotePath, false);
        }

        private void SetStatus(string text, StatusTone tone)
        {
            _statusBar.SetStatus(text, tone);
        }

        private void SaveSettingsSafe()
        {
            try
            {
                _storage.SaveSettings(_settings);
            }
            catch (Exception ex)
            {
                try
                {
                    string log = Environment.GetEnvironmentVariable("POWERFTP_DEBUG_LOG");
                    if (!string.IsNullOrEmpty(log))
                    {
                        File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff") + " SaveSettings failed: " + ex.ToString() + "\r\n");
                    }
                }
                catch
                {
                }
            }
        }
    }
}
