using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PowerFTP
{
    public sealed class SiteEditorDialog : ThemedForm
    {
        private readonly SiteProfile _original;
        private readonly Panel _content;
        private readonly Panel _footer;
        private readonly TextInput _name;
        private readonly TextInput _host;
        private readonly TextInput _port;
        private readonly TextInput _username;
        private readonly TextInput _password;
        private readonly TextInput _remotePath;
        private readonly TextInput _localPath;
        private readonly SegmentedControl _protocol;
        private readonly ToggleSwitch _passive;
        private readonly ToggleSwitch _trust;
        private readonly FlatButton _showPassword;
        private readonly FlatButton _browse;
        private readonly FlatButton _cancel;
        private readonly FlatButton _test;
        private readonly FlatButton _save;
        private readonly int _footerHeight;
        private readonly int _padX;
        private bool _testing;

        public SiteProfile ResultSite { get; private set; }

        public SiteEditorDialog(SiteProfile site, bool isNew)
        {
            _original = site == null ? new SiteProfile() : site.Clone();
            Text = isNew ? "New site" : "Edit site";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Ui.SetIcon(this);

            int formWidth = Ui.S(760);
            _padX = Ui.S(30);
            _footerHeight = Ui.S(74);
            int usable = formWidth - 2 * _padX - Ui.S(18);
            int colGap = Ui.S(16);
            int colW = (usable - colGap) / 2;

            _content = new Panel();
            _content.BackColor = ThemeManager.Current.Window;
            _content.AutoScroll = true;
            Controls.Add(_content);

            _footer = new Panel();
            _footer.BackColor = ThemeManager.Current.Window;
            _footer.Paint += delegate(object sender, PaintEventArgs pe)
            {
                using (Pen pen = new Pen(ThemeManager.Current.Border, Ui.Sf(1f)))
                {
                    pe.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
                }
            };
            Controls.Add(_footer);

            int y = Ui.S(22);
            StyledLabel title = new StyledLabel("Site details", TextRole.Primary, Ui.Heading);
            title.Location = new Point(_padX, y);
            _content.Controls.Add(title);
            y += Ui.S(32);
            StyledLabel subtitle = new StyledLabel("Save these settings and connect with one tap. The password is encrypted for your Windows account.", TextRole.Secondary, Ui.Small);
            subtitle.Location = new Point(_padX, y);
            _content.Controls.Add(subtitle);
            y += Ui.S(24) + Ui.S(16);

            // Site name
            AddCaption("Site name", _padX, y);
            _name = AddInput(MakeInput("e.g. My web server"), _padX, y + Ui.S(21), usable, Ui.S(46));
            y = y + Ui.S(21) + Ui.S(46) + Ui.S(14);

            // Protocol + port
            AddCaption("Protocol", _padX, y);
            int protocolWidth = usable - Ui.S(132) - colGap;
            _protocol = new SegmentedControl();
            _protocol.BackColor = ThemeManager.Current.Window;
            _protocol.Options = new string[] { "FTP", "FTPS (TLS)" };
            _protocol.SelectedIndex = _original.UseTls ? 1 : 0;
            _protocol.AccessibleName = "Protocol";
            AddInput(_protocol, _padX, y + Ui.S(21), protocolWidth, Ui.S(46));
            AddCaption("Port", _padX + protocolWidth + colGap, y);
            _port = AddInput(MakeInput("21"), _padX + protocolWidth + colGap, y + Ui.S(21), Ui.S(132), Ui.S(46));
            y = y + Ui.S(21) + Ui.S(46) + Ui.S(14);

            // Host
            AddCaption("Host", _padX, y);
            _host = AddInput(MakeInput("ftp.example.com or 203.0.113.10"), _padX, y + Ui.S(21), usable, Ui.S(46));
            y = y + Ui.S(21) + Ui.S(46) + Ui.S(14);

            // Username + password
            AddCaption("Username", _padX, y);
            int usernameWidth = (int)((usable - colGap) * 0.42f);
            _username = AddInput(MakeInput("Leave blank for anonymous"), _padX, y + Ui.S(21), usernameWidth, Ui.S(46));
            int passwordX = _padX + usernameWidth + colGap;
            int passwordAreaWidth = usable - usernameWidth - colGap;
            int showWidth = Ui.S(78);
            int passwordWidth = passwordAreaWidth - showWidth - Ui.S(8);
            AddCaption("Password", passwordX, y);
            _password = AddInput(MakeInput("Password"), passwordX, y + Ui.S(21), passwordWidth, Ui.S(46));
            _password.MaskPassword = true;
            _showPassword = new FlatButton();
            _showPassword.Text = "Show";
            _showPassword.Style = ButtonStyle.Secondary;
            _showPassword.BackColor = ThemeManager.Current.Window;
            _showPassword.Height = Ui.S(46);
            _showPassword.Width = showWidth;
            _showPassword.AccessibleName = "Show or hide password";
            _showPassword.Click += delegate
            {
                _password.MaskPassword = !_password.MaskPassword;
                _showPassword.Text = _password.MaskPassword ? "Show" : "Hide";
            };
            AddInput(_showPassword, passwordX + passwordWidth + Ui.S(8), y + Ui.S(21), showWidth, Ui.S(46));
            y = y + Ui.S(21) + Ui.S(46) + Ui.S(14);

            // Remote folder
            AddCaption("Remote folder", _padX, y);
            _remotePath = AddInput(MakeInput("/"), _padX, y + Ui.S(21), usable, Ui.S(46));
            y = y + Ui.S(21) + Ui.S(46) + Ui.S(14);

            // Local folder + browse
            AddCaption("Local folder (optional)", _padX, y);
            int browseWidth = Ui.S(100);
            _localPath = AddInput(MakeInput("Optional: start in this local folder"), _padX, y + Ui.S(21), usable - browseWidth - Ui.S(8), Ui.S(46));
            _browse = new FlatButton();
            _browse.Text = "Browse";
            _browse.Icon = AppIcon.Folder;
            _browse.Style = ButtonStyle.Secondary;
            _browse.BackColor = ThemeManager.Current.Window;
            _browse.Height = Ui.S(46);
            _browse.Width = browseWidth;
            _browse.AccessibleName = "Browse for local folder";
            _browse.Click += delegate { BrowseLocalFolder(); };
            AddInput(_browse, _padX + usable - browseWidth, y + Ui.S(21), browseWidth, Ui.S(46));
            y = y + Ui.S(21) + Ui.S(46) + Ui.S(14);

            // Options
            _passive = new ToggleSwitch();
            _passive.Text = "Passive mode";
            _passive.BackColor = ThemeManager.Current.Window;
            _passive.Checked = _original.PassiveMode;
            _passive.AccessibleName = "Passive mode";
            AddInput(_passive, _padX, y, colW, Ui.S(44));
            _trust = new ToggleSwitch();
            _trust.Text = "Trust invalid TLS certificate";
            _trust.BackColor = ThemeManager.Current.Window;
            _trust.Checked = _original.TrustInvalidCertificate;
            _trust.AccessibleName = "Trust invalid TLS certificate";
            _trust.Font = Ui.Small;
            AddInput(_trust, _padX + colW + colGap, y, usable - colW - colGap, Ui.S(44));
            y += Ui.S(44) + Ui.S(10);

            StyledLabel note = new StyledLabel(
                "FTPS uses explicit TLS (AUTH TLS) on the selected port; implicit FTPS is not supported. Passive mode is recommended behind firewalls and NAT routers. Only enable certificate trust for servers you control.",
                TextRole.Muted, Ui.Small);
            note.MaximumSize = new Size(usable, 0);
            note.Location = new Point(_padX, y);
            _content.Controls.Add(note);
            y += note.PreferredHeight + Ui.S(14);

            _name.Text = _original.Name;
            _host.Text = _original.Host;
            _port.Text = (_original.Port > 0 ? _original.Port : 21).ToString();
            _username.Text = _original.Username;
            _password.Text = _original.Password;
            _remotePath.Text = string.IsNullOrEmpty(_original.RemotePath) ? "/" : _original.RemotePath;
            _localPath.Text = _original.LocalPath;

            _content.AutoScrollMinSize = new Size(0, y);

            _cancel = new FlatButton();
            _cancel.Text = "Cancel";
            _cancel.Style = ButtonStyle.Secondary;
            _cancel.Height = Ui.S(46);
            _cancel.Width = Ui.S(104);
            _cancel.BackColor = ThemeManager.Current.Window;
            _cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _footer.Controls.Add(_cancel);

            _test = new FlatButton();
            _test.Text = "Test connection";
            _test.Style = ButtonStyle.Secondary;
            _test.Height = Ui.S(46);
            _test.Width = Math.Max(Ui.S(150), Ui.MeasureTextWidth(_test.Text, Ui.ButtonFont) + Ui.S(44));
            _test.BackColor = ThemeManager.Current.Window;
            _test.Click += TestOnClick;
            _footer.Controls.Add(_test);

            _save = new FlatButton();
            _save.Text = "Save site";
            _save.Icon = AppIcon.Check;
            _save.Style = ButtonStyle.Primary;
            _save.Height = Ui.S(46);
            _save.Width = Math.Max(Ui.S(130), Ui.MeasureTextWidth(_save.Text, Ui.ButtonFont) + Ui.S(76));
            _save.BackColor = ThemeManager.Current.Window;
            _save.Click += delegate { SaveAndClose(); };
            _footer.Controls.Add(_save);

            int desiredHeight = y + _footerHeight;
            ClientSize = new Size(formWidth, desiredHeight);
        }

        public static SiteProfile ShowEditor(IWin32Window owner, SiteProfile site, bool isNew)
        {
            using (SiteEditorDialog dialog = new SiteEditorDialog(site, isNew))
            {
                if (dialog.ShowDialog(owner) == DialogResult.OK) return dialog.ResultSite;
                return null;
            }
        }

        private TextInput MakeInput(string placeholder)
        {
            TextInput input = new TextInput();
            input.BackColor = ThemeManager.Current.Window;
            input.PlaceholderText = placeholder;
            return input;
        }

        private TextInput AddInput(TextInput input, int x, int y, int width, int height)
        {
            input.Location = new Point(x, y);
            input.Size = new Size(width, height);
            _content.Controls.Add(input);
            return input;
        }

        private void AddInput(Control control, int x, int y, int width, int height)
        {
            control.Location = new Point(x, y);
            control.Size = new Size(width, height);
            _content.Controls.Add(control);
        }

        private void AddCaption(string text, int x, int y)
        {
            StyledLabel label = new StyledLabel(text, TextRole.Secondary, Ui.SmallStrong);
            label.Location = new Point(x, y);
            _content.Controls.Add(label);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                Form areaOwner = Owner ?? this;
                Rectangle area = Screen.FromControl(areaOwner).WorkingArea;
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
            if (string.IsNullOrEmpty(_name.Text)) _name.FocusInput();
            else _host.FocusInput();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_content == null || _footer == null) return;
            int footerY = Math.Max(0, ClientSize.Height - _footerHeight);
            _content.SetBounds(0, 0, ClientSize.Width, footerY);
            _footer.SetBounds(0, footerY, ClientSize.Width, _footerHeight);
            if (_save != null)
            {
                int buttonY = Math.Max(0, (_footerHeight - Ui.S(46)) / 2);
                _save.Location = new Point(Math.Max(_padX, _footer.Width - _padX - _save.Width), buttonY);
                _test.Location = new Point(Math.Max(_padX, _save.Left - Ui.S(10) - _test.Width), buttonY);
                _cancel.Location = new Point(Math.Max(_padX, _test.Left - Ui.S(10) - _cancel.Width), buttonY);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && !_testing)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void BrowseLocalFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose the local folder to open for this site";
                dialog.ShowNewFolderButton = true;
                string current = _localPath.Text.Trim();
                if (current.Length > 0 && Directory.Exists(current)) dialog.SelectedPath = current;
                else
                {
                    try
                    {
                        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                        if (Directory.Exists(desktop)) dialog.SelectedPath = desktop;
                    }
                    catch
                    {
                    }
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _localPath.Text = dialog.SelectedPath;
                }
            }
        }

        private bool TryBuildSite(out SiteProfile site, out string error)
        {
            site = null;
            error = "";
            string host = _host.Text.Trim();
            if (host.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase)) host = host.Substring(6);
            else if (host.StartsWith("ftps://", StringComparison.OrdinalIgnoreCase)) host = host.Substring(7);
            host = host.TrimEnd('/');
            if (host.Length == 0)
            {
                error = "Enter the server host name or IP address.";
                return false;
            }
            if (host.IndexOf('/') >= 0 || host.IndexOf(' ') >= 0 || host.IndexOf('\t') >= 0)
            {
                error = "Enter only the host name or IP address (no scheme, path, or spaces).";
                return false;
            }
            int port;
            if (!int.TryParse(_port.Text.Trim(), out port) || port < 1 || port > 65535)
            {
                error = "Enter a port number between 1 and 65535. FTP uses port 21 by default.";
                return false;
            }
            string name = _name.Text.Trim();
            if (name.Length == 0) name = host;
            string local = _localPath.Text.Trim();
            if (local.Length > 0)
            {
                try { Path.GetFullPath(local); }
                catch
                {
                    error = "The local folder path is not valid.";
                    return false;
                }
            }

            SiteProfile result = _original.Clone();
            if (string.IsNullOrEmpty(result.Id)) result.Id = Guid.NewGuid().ToString("N");
            result.Name = name;
            result.Host = host;
            result.Port = port;
            result.Protocol = _protocol.SelectedIndex == 1 ? "ftps" : "ftp";
            result.Username = _username.Text.Trim();
            result.Password = _password.Text ?? "";
            result.RemotePath = FtpClientService.NormalizeRemoteDirectory(_remotePath.Text);
            result.LocalPath = local;
            result.PassiveMode = _passive.Checked;
            result.TrustInvalidCertificate = _trust.Checked;
            site = result;
            return true;
        }

        private void SaveAndClose()
        {
            if (_testing) return;
            SiteProfile site;
            string error;
            if (!TryBuildSite(out site, out error))
            {
                Dialogs.Error(this, "Check site details", error);
                return;
            }
            ResultSite = site;
            DialogResult = DialogResult.OK;
            Close();
        }

        private async void TestOnClick(object sender, EventArgs e)
        {
            if (_testing) return;
            SiteProfile site;
            string error;
            if (!TryBuildSite(out site, out error))
            {
                Dialogs.Error(this, "Check site details", error);
                return;
            }
            _testing = true;
            _test.Enabled = false;
            _save.Enabled = false;
            _test.Text = "Testing...";
            UseWaitCursor = true;
            try
            {
                List<FileEntry> entries = await Task.Run(delegate
                {
                    using (FtpClientService service = new FtpClientService(site))
                    {
                        return service.Connect(CancellationToken.None);
                    }
                });
                if (IsDisposed) return;
                string remote = FtpClientService.NormalizeRemoteDirectory(site.RemotePath);
                Dialogs.Success(this, "Connection succeeded",
                    "Connected to " + site.EndpointLabel + " over " + site.ProtocolLabel + " and listed " + Ui.Plural(entries.Count, "item", "items") + " in " + remote + ".");
            }
            catch (Exception ex)
            {
                if (!IsDisposed) Dialogs.Error(this, "Connection failed", FtpClientService.DescribeException(ex));
            }
            finally
            {
                if (!IsDisposed)
                {
                    _testing = false;
                    _test.Enabled = true;
                    _save.Enabled = true;
                    _test.Text = "Test connection";
                    UseWaitCursor = false;
                }
            }
        }
    }

    public sealed class SiteManagerForm : ThemedForm
    {
        private readonly Storage _storage;
        private readonly List<SiteProfile> _sites;
        private readonly SiteListView _list;
        private readonly FlatButton _newButton;
        private readonly FlatButton _editButton;
        private readonly FlatButton _duplicateButton;
        private readonly FlatButton _deleteButton;
        private readonly FlatButton _importButton;
        private readonly FlatButton _exportButton;
        private readonly FlatButton _useButton;
        private readonly int _padX;
        private readonly int _headerHeight;
        private readonly int _footerHeight;
        private string _currentSiteId;
        private readonly string _connectedSiteId;
        private readonly bool _startNew;

        public string SelectedSiteId { get; private set; }

        public SiteManagerForm(Storage storage, List<SiteProfile> sites, string currentSiteId, string connectedSiteId, bool startNew)
        {
            _storage = storage;
            _sites = sites == null ? new List<SiteProfile>() : new List<SiteProfile>(sites);
            _currentSiteId = currentSiteId ?? "";
            _connectedSiteId = connectedSiteId ?? "";
            _startNew = startNew;

            Text = "Saved sites";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Ui.SetIcon(this);

            int width = Ui.S(880);
            int height = Ui.S(640);
            _padX = Ui.S(28);
            _headerHeight = Ui.S(96);
            _footerHeight = Ui.S(74);

            _list = new SiteListView();
            _list.BackColor = ThemeManager.Current.Window;
            _list.SelectionChanged += delegate { UpdateButtons(); };
            _list.Activated += delegate { UseSelected(); };
            Controls.Add(_list);

            _newButton = MakeButton("New site", AppIcon.Plus, ButtonStyle.Primary);
            _newButton.Click += delegate { CreateNewSite(); };
            Controls.Add(_newButton);

            _editButton = MakeButton("Edit", AppIcon.Edit, ButtonStyle.Secondary);
            _editButton.Click += delegate { EditSelectedSite(); };
            Controls.Add(_editButton);

            _duplicateButton = MakeButton("Duplicate", AppIcon.Plus, ButtonStyle.Secondary);
            _duplicateButton.Click += delegate { DuplicateSelectedSite(); };
            Controls.Add(_duplicateButton);

            _deleteButton = MakeButton("Delete", AppIcon.Trash, ButtonStyle.Ghost);
            _deleteButton.Click += delegate { DeleteSelectedSite(); };
            Controls.Add(_deleteButton);

            _importButton = MakeButton("Import", AppIcon.Import, ButtonStyle.Secondary);
            _importButton.Click += delegate { ImportSites(); };
            Controls.Add(_importButton);

            _exportButton = MakeButton("Export", AppIcon.Export, ButtonStyle.Secondary);
            _exportButton.Click += delegate { ExportFlow.Run(this, _storage, _sites); };
            Controls.Add(_exportButton);

            _useButton = MakeButton("Use site", AppIcon.Check, ButtonStyle.Primary);
            _useButton.Click += delegate { UseSelected(); };
            Controls.Add(_useButton);

            ClientSize = new Size(width, height);
            RefreshList("");
            UpdateButtons();
        }

        private FlatButton MakeButton(string text, AppIcon icon, ButtonStyle style)
        {
            FlatButton button = new FlatButton();
            button.Text = text;
            button.Icon = icon;
            button.Style = style;
            button.Height = Ui.S(46);
            button.Width = Math.Max(Ui.S(84), Ui.MeasureTextWidth(text, Ui.ButtonFont) + Ui.S(58));
            button.BackColor = ThemeManager.Current.Window;
            return button;
        }

        public static string ShowManager(IWin32Window owner, Storage storage, List<SiteProfile> sites, string currentSiteId, string connectedSiteId, bool startNew, out string selectedSiteId)
        {
            using (SiteManagerForm dialog = new SiteManagerForm(storage, sites, currentSiteId, connectedSiteId, startNew))
            {
                DialogResult result = dialog.ShowDialog(owner);
                selectedSiteId = dialog.SelectedSiteId;
                return result == DialogResult.OK ? selectedSiteId : "";
            }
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
            if (_startNew) BeginInvoke((MethodInvoker)delegate { CreateNewSite(); });
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _list.Focus();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_list == null || _newButton == null || _editButton == null || _duplicateButton == null || _deleteButton == null
                || _importButton == null || _exportButton == null || _useButton == null) return;
            int footerY = Math.Max(0, ClientSize.Height - _footerHeight);
            int listTop = _headerHeight;
            _list.SetBounds(_padX, listTop, Math.Max(0, ClientSize.Width - 2 * _padX), Math.Max(0, footerY - Ui.S(8) - listTop));

            int buttonY = footerY + Math.Max(0, (_footerHeight - Ui.S(46)) / 2);
            int x = _padX;
            _newButton.Location = new Point(x, buttonY); x += _newButton.Width + Ui.S(8);
            _editButton.Location = new Point(x, buttonY); x += _editButton.Width + Ui.S(8);
            _duplicateButton.Location = new Point(x, buttonY); x += _duplicateButton.Width + Ui.S(8);
            _deleteButton.Location = new Point(x, buttonY);

            int right = ClientSize.Width - _padX;
            _useButton.Location = new Point(right - _useButton.Width, buttonY);
            _exportButton.Location = new Point(_useButton.Left - Ui.S(8) - _exportButton.Width, buttonY);
            _importButton.Location = new Point(_exportButton.Left - Ui.S(8) - _importButton.Width, buttonY);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Ui.DrawText(g, "Saved sites", Ui.DialogTitle, p.Text, new RectangleF(_padX, Ui.S(20), ClientSize.Width - 2 * _padX, Ui.S(38)), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawWrapped(g, "Save server details once, then connect with one tap. Passwords are encrypted for your Windows account.",
                Ui.Body, p.TextSecondary, new Rectangle(_padX, Ui.S(62), ClientSize.Width - 2 * _padX, Ui.S(26)));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_list != null) Invalidate();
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

        private void RefreshList(string preferredSelectionId)
        {
            _list.SetSites(_sites, _currentSiteId, _connectedSiteId, preferredSelectionId);
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            bool hasSelection = _list.SelectedSite != null;
            _editButton.Enabled = hasSelection;
            _duplicateButton.Enabled = hasSelection;
            _deleteButton.Enabled = hasSelection;
            _useButton.Enabled = hasSelection;
            _exportButton.Enabled = _sites.Count > 0;
        }

        private bool SaveSitesOrShowError()
        {
            try
            {
                _storage.SaveSites(_sites);
                return true;
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Could not save sites", "PowerFTP could not write the sites file:\n" + ex.Message);
                return false;
            }
        }

        private void CreateNewSite()
        {
            SiteProfile draft = new SiteProfile();
            draft.PassiveMode = true;
            draft.RemotePath = "/";
            draft.Port = 21;
            draft.Protocol = "ftp";
            SiteProfile created = SiteEditorDialog.ShowEditor(this, draft, true);
            if (created == null) return;
            bool nameTaken = false;
            List<string> names = new List<string>();
            foreach (SiteProfile site in _sites)
            {
                names.Add(site.Name);
                if (string.Equals(site.Name, created.Name, StringComparison.OrdinalIgnoreCase)) nameTaken = true;
            }
            if (nameTaken) created.Name = Storage.MakeUniqueName(created.Name, names);
            _sites.Add(created);
            if (!SaveSitesOrShowError()) return;
            RefreshList(created.Id);
        }

        private void EditSelectedSite()
        {
            SiteProfile selected = _list.SelectedSite;
            if (selected == null) return;
            SiteProfile updated = SiteEditorDialog.ShowEditor(this, selected, false);
            if (updated == null) return;
            int index = IndexOfId(selected.Id);
            if (index < 0) return;
            bool renameCollision = false;
            for (int i = 0; i < _sites.Count; i++)
            {
                if (i != index && string.Equals(_sites[i].Name, updated.Name, StringComparison.OrdinalIgnoreCase)) { renameCollision = true; break; }
            }
            if (renameCollision)
            {
                List<string> names = new List<string>();
                for (int i = 0; i < _sites.Count; i++) { if (i != index) names.Add(_sites[i].Name); }
                updated.Name = Storage.MakeUniqueName(updated.Name, names);
            }
            _sites[index] = updated;
            if (!SaveSitesOrShowError()) return;
            if (string.Equals(updated.Id, _currentSiteId, StringComparison.OrdinalIgnoreCase)) _currentSiteId = updated.Id;
            RefreshList(updated.Id);
        }

        private void DuplicateSelectedSite()
        {
            SiteProfile selected = _list.SelectedSite;
            if (selected == null) return;
            SiteProfile copy = selected.Clone();
            copy.Id = Guid.NewGuid().ToString("N");
            List<string> names = new List<string>();
            foreach (SiteProfile site in _sites) names.Add(site.Name);
            copy.Name = Storage.MakeUniqueName(selected.Name + " copy", names);
            _sites.Add(copy);
            if (!SaveSitesOrShowError()) return;
            RefreshList(copy.Id);
        }

        private void DeleteSelectedSite()
        {
            SiteProfile selected = _list.SelectedSite;
            if (selected == null) return;
            if (string.Equals(selected.Id, _connectedSiteId, StringComparison.OrdinalIgnoreCase))
            {
                Dialogs.Info(this, "Site is in use", "Disconnect from \"" + selected.Name + "\" before deleting its saved profile.");
                return;
            }
            bool confirmed = Dialogs.Confirm(this, "Delete site profile",
                "Delete \"" + selected.Name + "\" and its saved password? This cannot be undone.", "Delete", true);
            if (!confirmed) return;
            int index = IndexOfId(selected.Id);
            if (index < 0) return;
            _sites.RemoveAt(index);
            if (string.Equals(_currentSiteId, selected.Id, StringComparison.OrdinalIgnoreCase)) _currentSiteId = "";
            if (!SaveSitesOrShowError()) return;
            RefreshList("");
        }

        private int IndexOfId(string id)
        {
            for (int i = 0; i < _sites.Count; i++)
            {
                if (string.Equals(_sites[i].Id, id, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        private void ImportSites()
        {
            string path;
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Import site settings";
                dialog.Filter = "PowerFTP site export (*.json)|*.json|All files (*.*)|*.*";
                dialog.CheckFileExists = true;
                dialog.Multiselect = false;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                path = dialog.FileName;
            }
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                int skipped;
                List<SiteProfile> imported = _storage.ImportSitesJson(json, out skipped);
                if (imported.Count == 0)
                {
                    Dialogs.Info(this, "Nothing to import", "No valid sites were found in that file." + (skipped > 0 ? " " + skipped.ToString() + " entries were skipped." : ""));
                    return;
                }
                List<string> names = new List<string>();
                foreach (SiteProfile site in _sites) names.Add(site.Name);
                string firstId = "";
                foreach (SiteProfile site in imported)
                {
                    site.Name = Storage.MakeUniqueName(site.Name, names);
                    names.Add(site.Name);
                    _sites.Add(site);
                    if (firstId.Length == 0) firstId = site.Id;
                }
                if (!SaveSitesOrShowError()) return;
                RefreshList(firstId);
                string summary = "Imported " + Ui.Plural(imported.Count, "site", "sites") + ".";
                if (skipped > 0) summary += " " + Ui.Plural(skipped, "entry was", "entries were") + " skipped.";
                summary += " Passwords were imported only if they were included in the export file.";
                Dialogs.Success(this, "Import complete", summary);
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Could not import sites", FtpClientService.DescribeException(ex));
            }
        }

        private void UseSelected()
        {
            SiteProfile selected = _list.SelectedSite;
            if (selected == null) return;
            SelectedSiteId = selected.Id;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    public static class ExportFlow
    {
        public static void Run(Control owner, Storage storage, IList<SiteProfile> sites)
        {
            if (sites == null || sites.Count == 0)
            {
                Dialogs.Info(owner, "Export site settings", "There are no saved sites to export. Create a site first.");
                return;
            }
            bool includePasswords;
            if (!ExportOptionsDialog.ShowDialog(owner, sites.Count, out includePasswords)) return;

            string fileName;
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export PowerFTP sites";
                dialog.Filter = "JSON files (*.json)|*.json";
                dialog.DefaultExt = "json";
                dialog.AddExtension = true;
                dialog.OverwritePrompt = true;
                dialog.FileName = "PowerFTP-sites-" + DateTime.Now.ToString("yyyyMMdd") + ".json";
                Form ownerForm = owner == null ? null : owner.FindForm();
                DialogResult result = ownerForm == null ? dialog.ShowDialog() : dialog.ShowDialog(ownerForm);
                if (result != DialogResult.OK) return;
                fileName = dialog.FileName;
            }

            try
            {
                string json = storage.ExportSitesJson(sites, includePasswords);
                File.WriteAllText(fileName, json, new UTF8Encoding(false));
                string message = "Exported " + Ui.Plural(sites.Count, "site", "sites") + " to:\n" + fileName;
                message += includePasswords
                    ? "\n\nPasswords are included in readable text. Keep this file private."
                    : "\n\nPasswords were not included.";
                Dialogs.Success(owner, "Site settings exported", message);
            }
            catch (Exception ex)
            {
                Dialogs.Error(owner, "Export failed", ex.Message);
            }
        }
    }
}
