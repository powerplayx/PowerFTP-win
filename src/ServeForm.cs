using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Windows.Forms;

namespace PowerFTP
{
    /// <summary>
    /// Non-modal control window for the built-in FTP/FTPS server. The server itself lives in
    /// <see cref="LightFtpServer"/> and runs on background threads while this window is open.
    /// </summary>
    public sealed class ServeForm : ThemedForm
    {
        private const string SubtitleText = "Run a lightweight file server on this PC. Another computer can upload files into the receive folder using the username, password, port, and protocol below.";

        private readonly LightFtpServer _server;
        private readonly int _pad;
        private readonly int _formWidth;
        private readonly int _headingTop;
        private readonly int _subtitleTop;
        private readonly int _subtitleHeight;
        private readonly int _rootLabelTop;
        private readonly int _rootInputTop;
        private readonly int _userLabelTop;
        private readonly int _userInputTop;
        private readonly int _passwordX;
        private readonly int _portLabelTop;
        private readonly int _portInputTop;
        private readonly int _protocolLabelTop;
        private readonly int _protocolInputTop;
        private readonly int _statusTop;
        private readonly int _statusHeight;
        private readonly int _buttonsTop;
        private readonly TextInput _rootInput;
        private readonly TextInput _usernameInput;
        private readonly TextInput _passwordInput;
        private readonly TextInput _portInput;
        private readonly SegmentedControl _protocol;
        private readonly FlatButton _browseButton;
        private readonly FlatButton _showPasswordButton;
        private readonly FlatButton _startStopButton;
        private readonly FlatButton _qrButton;
        private readonly FlatButton _closeButton;
        private readonly string _dataDirectory;

        private bool _running;
        private bool _closing;
        private bool _suppressClosePrompt;
        private bool _activeTls;
        private string _activeUsername = "";
        private string _activePassword = "";
        private int _activePort = 2121;
        private int _clientCount;
        private string _lastUploadText = "Waiting for uploads.";
        private string _error = "";
        private List<string> _addresses = new List<string>();
        private X509Certificate2 _certificate;

        public event EventHandler RunningChanged;

        public ServeForm(string root, string username, string password, int port, bool useTls, string fallbackLocalPath, string dataDirectory)
        {
            _dataDirectory = dataDirectory ?? "";
            _pad = Ui.S(28);
            _formWidth = Ui.S(680);
            int innerWidth = _formWidth - 2 * _pad;
            int colGap = Ui.S(16);
            int inputHeight = Ui.S(46);

            string startRoot = (root ?? "").Trim();
            if (startRoot.Length == 0 || !Directory.Exists(startRoot))
            {
                string fallback = (fallbackLocalPath ?? "").Trim();
                if (fallback.Length > 0 && Directory.Exists(fallback))
                {
                    startRoot = fallback;
                }
                else
                {
                    try
                    {
                        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                        startRoot = Directory.Exists(profile) ? profile : "";
                    }
                    catch
                    {
                        startRoot = "";
                    }
                }
            }
            if (port < 1 || port > 65535) port = 2121;

            Text = "PowerFTP Serve";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Ui.SetIcon(this);

            int y = Ui.S(22);
            _headingTop = y;
            y += Ui.S(30);
            _subtitleTop = y;
            _subtitleHeight = Math.Max(Ui.S(20), Ui.MeasureWrappedHeight(SubtitleText, Ui.Body, innerWidth));
            y += _subtitleHeight + Ui.S(14);

            int labelHeight = Ui.S(20);
            int labelGap = Ui.S(4);
            int rowGap = Ui.S(14);
            _rootLabelTop = y;
            y += labelHeight + labelGap;
            _rootInputTop = y;
            y += inputHeight + rowGap;
            _userLabelTop = y;
            y += labelHeight + labelGap;
            _userInputTop = y;
            y += inputHeight + rowGap;
            _portLabelTop = y;
            y += labelHeight + labelGap;
            _portInputTop = y;
            y += inputHeight + rowGap;
            _protocolLabelTop = y;
            y += labelHeight + labelGap;
            _protocolInputTop = y;
            y += inputHeight + Ui.S(18);
            _statusTop = y;
            _statusHeight = Ui.S(150);
            y += _statusHeight + Ui.S(18);
            _buttonsTop = y;
            y += Ui.S(46) + _pad;
            ClientSize = new Size(_formWidth, y);

            _server = new LightFtpServer();
            _server.ClientsChanged += ServerOnClientsChanged;
            _server.FileReceived += ServerOnFileReceived;

            _rootInput = MakeInput("Folder to receive files");
            _rootInput.Location = new Point(_pad, _rootInputTop);
            _rootInput.Size = new Size(innerWidth - Ui.S(104) - Ui.S(8), inputHeight);
            _rootInput.Text = startRoot;
            _rootInput.AccessibleName = "Receive folder";
            _rootInput.InnerTextBox.MaxLength = 1024;
            Controls.Add(_rootInput);

            _browseButton = new FlatButton();
            _browseButton.Text = "Browse";
            _browseButton.Icon = AppIcon.Folder;
            _browseButton.Style = ButtonStyle.Secondary;
            _browseButton.Height = inputHeight;
            _browseButton.Width = Ui.S(104);
            _browseButton.BackColor = ThemeManager.Current.Window;
            _browseButton.AccessibleName = "Browse for the receive folder";
            _browseButton.Location = new Point(_pad + innerWidth - _browseButton.Width, _rootInputTop);
            _browseButton.Click += delegate { BrowseForFolder(); };
            Controls.Add(_browseButton);

            int usernameWidth = (int)((innerWidth - colGap) * 0.42f);
            int passwordX = _pad + usernameWidth + colGap;
            _passwordX = passwordX;
            _usernameInput = MakeInput("Username");
            _usernameInput.Location = new Point(_pad, _userInputTop);
            _usernameInput.Size = new Size(usernameWidth, inputHeight);
            _usernameInput.Text = username ?? "";
            _usernameInput.AccessibleName = "Username";
            _usernameInput.InnerTextBox.MaxLength = 128;
            Controls.Add(_usernameInput);

            int showWidth = Ui.S(78);
            int passwordAreaWidth = innerWidth - usernameWidth - colGap;
            int passwordWidth = passwordAreaWidth - showWidth - Ui.S(8);
            _passwordInput = MakeInput("Password");
            _passwordInput.Location = new Point(passwordX, _userInputTop);
            _passwordInput.Size = new Size(passwordWidth, inputHeight);
            _passwordInput.Text = password ?? "";
            _passwordInput.MaskPassword = true;
            _passwordInput.AccessibleName = "Password";
            _passwordInput.InnerTextBox.MaxLength = 128;
            Controls.Add(_passwordInput);

            _showPasswordButton = new FlatButton();
            _showPasswordButton.Text = "Show";
            _showPasswordButton.Style = ButtonStyle.Secondary;
            _showPasswordButton.Height = inputHeight;
            _showPasswordButton.Width = showWidth;
            _showPasswordButton.BackColor = ThemeManager.Current.Window;
            _showPasswordButton.AccessibleName = "Show or hide password";
            _showPasswordButton.Location = new Point(passwordX + passwordWidth + Ui.S(8), _userInputTop);
            _showPasswordButton.Click += delegate
            {
                _passwordInput.MaskPassword = !_passwordInput.MaskPassword;
                _showPasswordButton.Text = _passwordInput.MaskPassword ? "Show" : "Hide";
            };
            Controls.Add(_showPasswordButton);

            _portInput = MakeInput("2121");
            _portInput.Location = new Point(_pad, _portInputTop);
            _portInput.Size = new Size(Ui.S(120), inputHeight);
            _portInput.Text = port.ToString(CultureInfo.InvariantCulture);
            _portInput.AccessibleName = "Port";
            _portInput.InnerTextBox.MaxLength = 5;
            Controls.Add(_portInput);

            _protocol = new SegmentedControl();
            _protocol.BackColor = ThemeManager.Current.Window;
            _protocol.Options = new string[] { "FTP", "FTPS (TLS)" };
            _protocol.SelectedIndex = useTls ? 1 : 0;
            _protocol.AccessibleName = "Protocol";
            _protocol.Location = new Point(_pad, _protocolInputTop);
            _protocol.Size = new Size(Ui.S(280), inputHeight);
            _protocol.SelectedIndexChanged += delegate
            {
                _error = "";
                Invalidate();
            };
            Controls.Add(_protocol);

            WatchForEdits(_rootInput);
            WatchForEdits(_usernameInput);
            WatchForEdits(_passwordInput);
            WatchForEdits(_portInput);
            _rootInput.EnterPressed += delegate { StartFromField(); };
            _usernameInput.EnterPressed += delegate { StartFromField(); };
            _passwordInput.EnterPressed += delegate { StartFromField(); };
            _portInput.EnterPressed += delegate { StartFromField(); };

            _closeButton = new FlatButton();
            _closeButton.Text = "Close";
            _closeButton.Style = ButtonStyle.Secondary;
            _closeButton.Height = Ui.S(46);
            _closeButton.Width = Ui.S(104);
            _closeButton.BackColor = ThemeManager.Current.Window;
            _closeButton.AccessibleName = "Close the Serve window";
            _closeButton.Click += delegate { Close(); };
            Controls.Add(_closeButton);

            _qrButton = new FlatButton();
            _qrButton.Text = "Show QR";
            _qrButton.Icon = AppIcon.QrCode;
            _qrButton.Style = ButtonStyle.Secondary;
            _qrButton.Height = Ui.S(46);
            _qrButton.Width = Ui.S(146);
            _qrButton.BackColor = ThemeManager.Current.Window;
            _qrButton.AccessibleName = "Show receiver QR code";
            _qrButton.Click += delegate { ShowReceiverQr(); };
            Controls.Add(_qrButton);

            _startStopButton = new FlatButton();
            _startStopButton.Style = ButtonStyle.Primary;
            _startStopButton.Height = Ui.S(46);
            _startStopButton.Width = Ui.S(164);
            _startStopButton.BackColor = ThemeManager.Current.Window;
            _startStopButton.Click += delegate { OnStartStopClicked(); };
            Controls.Add(_startStopButton);
            UpdateStartStopButton();

            _startStopButton.Location = new Point(_formWidth - _pad - _startStopButton.Width, _buttonsTop);
            _closeButton.Location = new Point(_startStopButton.Left - Ui.S(10) - _closeButton.Width, _buttonsTop);
            _qrButton.Location = new Point(_closeButton.Left - Ui.S(10) - _qrButton.Width, _buttonsTop);
            UpdateQrButton();
        }

        public bool IsServerRunning
        {
            get { return _running; }
        }

        public string RootPath
        {
            get { return _rootInput.Text.Trim(); }
        }

        public string Username
        {
            get { return _usernameInput.Text.Trim(); }
        }

        public string Password
        {
            get { return _passwordInput.Text; }
        }

        public int Port
        {
            get
            {
                int value;
                if (int.TryParse(_portInput.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value)
                    && value >= 1 && value <= 65535)
                {
                    return value;
                }
                return 2121;
            }
        }

        public bool UseTls
        {
            get { return _protocol.SelectedIndex == 1; }
        }

        public void CloseForOwner()
        {
            _suppressClosePrompt = true;
            if (!IsDisposed) Close();
        }

        private TextInput MakeInput(string placeholder)
        {
            TextInput input = new TextInput();
            input.BackColor = ThemeManager.Current.Window;
            input.PlaceholderText = placeholder ?? "";
            return input;
        }

        private void WatchForEdits(TextInput input)
        {
            input.InnerTextBox.TextChanged += delegate
            {
                if (_error.Length > 0)
                {
                    _error = "";
                    Invalidate();
                }
            };
        }

        private void BrowseForFolder()
        {
            if (_running) return;
            string current = _rootInput.Text.Trim();
            if (current.Length == 0 || !Directory.Exists(current))
            {
                try { current = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } catch { }
            }
            if (string.IsNullOrEmpty(current)) current = "C:\\";
            string chosen = FolderTreeDialog.Choose(this, false, current, null);
            if (!string.IsNullOrEmpty(chosen)) _rootInput.Text = chosen;
        }

        private void StartFromField()
        {
            if (!_running) StartServer();
        }

        private void OnStartStopClicked()
        {
            if (_running) StopServer();
            else StartServer();
        }

        private void StartServer()
        {
            if (_running) return;

            string root = _rootInput.Text.Trim();
            if (root.Length == 0)
            {
                SetError("Choose a folder to receive files.", _rootInput);
                return;
            }
            if (!Directory.Exists(root))
            {
                SetError("The receive folder does not exist. Choose an existing folder.", _rootInput);
                return;
            }
            string username = _usernameInput.Text.Trim();
            if (username.Length == 0)
            {
                SetError("Enter a username for the FTP connection.", _usernameInput);
                return;
            }
            string password = _passwordInput.Text;
            if (password.Length == 0)
            {
                SetError("Enter a password for the FTP connection.", _passwordInput);
                return;
            }
            int port;
            if (!int.TryParse(_portInput.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port)
                || port < 1 || port > 65535)
            {
                SetError("Enter a port between 1 and 65535.", _portInput);
                return;
            }

            bool useTls = UseTls;
            X509Certificate2 certificate = null;
            _error = "";
            if (useTls)
            {
                try
                {
                    if (_certificate == null) _certificate = FtpServerCertificateStore.LoadOrCreate(_dataDirectory);
                    certificate = _certificate;
                }
                catch (Exception ex)
                {
                    _error = "Could not prepare the self-signed FTPS certificate. " + ex.Message;
                    Invalidate();
                    try { _protocol.Focus(); } catch { }
                    Dialogs.Error(this, "Could not start FTPS", "PowerFTP Serve could not create or load its self-signed FTPS certificate.\r\n\r\n" + ex.Message);
                    return;
                }
            }
            try
            {
                _server.Start(root, username, password, port, certificate);
            }
            catch (FtpServerStartException ex)
            {
                _error = ex.Message;
                Invalidate();
                _portInput.FocusInput();
                Dialogs.Error(this, "Could not start the FTP server", ex.Message);
                return;
            }
            catch (Exception ex)
            {
                _error = "Could not start the FTP server. " + ex.Message;
                Invalidate();
                _portInput.FocusInput();
                Dialogs.Error(this, "Could not start the FTP server", ex.Message);
                return;
            }

            _running = true;
            _activeTls = useTls;
            _activeUsername = username;
            _activePassword = password;
            _activePort = port;
            _clientCount = 0;
            _lastUploadText = "Waiting for uploads.";
            _addresses = FtpServerNetwork.GetLocalIPv4Addresses();
            SetInputsEnabled(false);
            UpdateStartStopButton();
            UpdateQrButton();
            Invalidate();
            RaiseRunningChanged();
            ShowReceiverQr();
        }

        private void StopServer()
        {
            if (!_running) return;
            try { _server.Stop(); } catch { }
            _running = false;
            _activeTls = false;
            _clientCount = 0;
            _addresses = new List<string>();
            _error = "";
            SetInputsEnabled(true);
            UpdateStartStopButton();
            UpdateQrButton();
            Invalidate();
            RaiseRunningChanged();
        }

        private void SetError(string message, TextInput focus)
        {
            _error = message ?? "";
            Invalidate();
            if (focus != null)
            {
                try { focus.FocusInput(); } catch { }
            }
        }

        private void SetInputsEnabled(bool enabled)
        {
            _rootInput.Enabled = enabled;
            _browseButton.Enabled = enabled;
            _usernameInput.Enabled = enabled;
            _passwordInput.Enabled = enabled;
            _showPasswordButton.Enabled = enabled;
            _portInput.Enabled = enabled;
            _protocol.Enabled = enabled;
        }

        private void UpdateStartStopButton()
        {
            _startStopButton.Text = _running ? "Stop server" : "Start server";
            _startStopButton.Icon = _running ? AppIcon.Close : AppIcon.Server;
            _startStopButton.Style = _running ? ButtonStyle.Secondary : ButtonStyle.Primary;
            _startStopButton.AccessibleName = _running ? "Stop the FTP server" : "Start the FTP server";
            _startStopButton.Invalidate();
        }

        private void UpdateQrButton()
        {
            _qrButton.Enabled = _running;
            _qrButton.Invalidate();
        }

        private void ShowReceiverQr()
        {
            if (!_running || _closing) return;
            List<string> addresses = new List<string>();
            for (int i = 0; i < _addresses.Count; i++) addresses.Add(_addresses[i]);
            using (ReceiverQrDialog dialog = new ReceiverQrDialog(_activeUsername, _activePassword, _activePort, _activeTls, addresses))
            {
                dialog.ShowDialog(this);
            }
        }

        private void RaiseRunningChanged()
        {
            EventHandler handler = RunningChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (string.IsNullOrEmpty(_usernameInput.Text)) _usernameInput.FocusInput();
            else if (string.IsNullOrEmpty(_passwordInput.Text)) _passwordInput.FocusInput();
            else _portInput.FocusInput();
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

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_suppressClosePrompt && _running && e.CloseReason == CloseReason.UserClosing)
            {
                string message = _server.ClientCount > 0
                    ? "Clients are connected to the FTP server. Stop the server and close this window?"
                    : "The FTP server is still running. Stop the server and close this window?";
                if (!Dialogs.Confirm(this, "Stop the FTP server?", message, "Stop server", _server.ClientCount > 0))
                {
                    e.Cancel = true;
                    return;
                }
            }
            _closing = true;
            if (_running) StopServer();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _closing = true;
            try { _server.Dispose(); } catch { }
            try { if (_certificate != null) _certificate.Dispose(); } catch { }
            _certificate = null;
            base.OnFormClosed(e);
        }

        private void ServerOnClientsChanged(int count)
        {
            if (_closing) return;
            RunOnUi(delegate
            {
                if (!_running) return;
                _clientCount = count;
                Invalidate();
            });
        }

        private void ServerOnFileReceived(string path)
        {
            if (_closing) return;
            RunOnUi(delegate
            {
                if (!_running) return;
                string display = path;
                try
                {
                    string root = _server.RootPath;
                    if (!string.IsNullOrEmpty(root) && path != null && path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    {
                        string relative = path.Substring(root.Length);
                        relative = relative.TrimStart(new char[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar });
                        if (relative.Length > 0) display = relative;
                    }
                }
                catch
                {
                }
                if (string.IsNullOrEmpty(display)) display = Path.GetFileName(path);
                if (string.IsNullOrEmpty(display)) display = "file";
                _lastUploadText = display + "  " + Ui.Dot + "  " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                _clientCount = _server.ClientCount;
                Invalidate();
            });
        }

        private void RunOnUi(Action action)
        {
            if (_closing || IsDisposed) return;
            try
            {
                if (InvokeRequired)
                {
                    if (!IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (_closing || IsDisposed) return;
                        action();
                    });
                }
                else
                {
                    action();
                }
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int innerWidth = ClientSize.Width - 2 * _pad;

            Ui.DrawText(g, "Receive files from another PC", Ui.Heading, p.Text,
                new RectangleF(_pad, _headingTop, innerWidth, Ui.S(28)), StringAlignment.Near, StringAlignment.Center, false);
            Ui.DrawWrapped(g, SubtitleText, Ui.Body, p.TextSecondary,
                new Rectangle(_pad, _subtitleTop, innerWidth, _subtitleHeight + Ui.S(4)));

            Ui.DrawText(g, "Receive into", Ui.SmallStrong, p.TextSecondary,
                new RectangleF(_pad, _rootLabelTop, innerWidth, Ui.S(20)), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawText(g, "Username", Ui.SmallStrong, p.TextSecondary,
                new RectangleF(_pad, _userLabelTop, _passwordX - _pad, Ui.S(20)), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawText(g, "Password", Ui.SmallStrong, p.TextSecondary,
                new RectangleF(_passwordX, _userLabelTop, ClientSize.Width - _pad - _passwordX, Ui.S(20)), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawText(g, "Port", Ui.SmallStrong, p.TextSecondary,
                new RectangleF(_pad, _portLabelTop, Ui.S(120), Ui.S(20)), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawText(g, "Use passive FTP on the other PC.", Ui.Small, p.TextSecondary,
                new RectangleF(_pad + Ui.S(120) + Ui.S(16), _portInputTop, Math.Max(0, innerWidth - Ui.S(120) - Ui.S(16)), Ui.S(46)),
                StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawText(g, "Protocol", Ui.SmallStrong, p.TextSecondary,
                new RectangleF(_pad, _protocolLabelTop, Ui.S(280), Ui.S(20)), StringAlignment.Near, StringAlignment.Center, true);
            string protocolHint = UseTls
                ? "Explicit TLS with a self-signed certificate."
                : "Plain FTP is not encrypted.";
            Ui.DrawText(g, protocolHint, Ui.Small, p.TextSecondary,
                new RectangleF(_pad + Ui.S(280) + Ui.S(16), _protocolInputTop, Math.Max(0, innerWidth - Ui.S(280) - Ui.S(16)), Ui.S(46)),
                StringAlignment.Near, StringAlignment.Center, true);

            RectangleF card = new RectangleF(_pad, _statusTop, innerWidth, _statusHeight);
            Ui.DrawRounded(g, card, Ui.Sf(12f), p.SurfaceAlt, p.Border, Ui.Sf(1f));
            int cardPad = Ui.S(16);
            int cardX = _pad + cardPad;
            int cardWidth = innerWidth - 2 * cardPad;

            string title;
            Color titleColor;
            bool tls = _running ? _activeTls : UseTls;
            if (_running)
            {
                title = (_activeTls ? "FTPS active on port " : "FTP active on port ") + _server.Port.ToString(CultureInfo.InvariantCulture);
                titleColor = p.Accent;
            }
            else if (_error.Length > 0)
            {
                title = "Could not start server";
                titleColor = p.Danger;
            }
            else
            {
                title = "Server stopped";
                titleColor = p.Text;
            }
            int titleTop = _statusTop + Ui.S(12);
            float sideWidth = Ui.S(196);
            Ui.DrawText(g, title, Ui.BodyStrong, titleColor,
                new RectangleF(cardX, titleTop, Math.Max(0, cardWidth - sideWidth), Ui.S(22)), StringAlignment.Near, StringAlignment.Center, true);
            if (_running)
            {
                string clientText = _clientCount == 0 ? "Waiting for a client" : Ui.Plural(_clientCount, "client connected", "clients connected");
                Ui.DrawText(g, clientText, Ui.Small, p.TextSecondary,
                    new RectangleF(cardX + cardWidth - sideWidth, titleTop, sideWidth, Ui.S(22)), StringAlignment.Far, StringAlignment.Center, true);
            }

            int lineTop = _statusTop + Ui.S(40);
            string lineA;
            string lineB;
            Color colorA = p.Text;
            Color colorB = p.TextSecondary;
            if (_running)
            {
                if (_addresses.Count > 0)
                {
                    lineA = "ftp://" + _addresses[0] + ":" + _server.Port.ToString(CultureInfo.InvariantCulture);
                    colorA = p.Accent;
                    if (_addresses.Count > 1)
                    {
                        int extra = _addresses.Count - 2;
                        lineB = "Also: ftp://" + _addresses[1] + ":" + _server.Port.ToString(CultureInfo.InvariantCulture);
                        if (extra > 0) lineB += "  +" + extra.ToString(CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        lineB = _activeTls
                            ? "On the other PC, choose FTPS (TLS) and trust the self-signed certificate."
                            : "Use passive FTP on the other PC.";
                    }
                }
                else
                {
                    lineA = "Only this PC: ftp://127.0.0.1:" + _server.Port.ToString(CultureInfo.InvariantCulture);
                    colorA = p.Warning;
                    lineB = "No LAN address found. Connect both PCs to the same network.";
                    colorB = p.Warning;
                }
            }
            else
            {
                lineA = _error.Length > 0 ? _error : "Start the server to receive files from another PC.";
                colorA = _error.Length > 0 ? p.Danger : p.TextSecondary;
                lineB = tls
                    ? "On the other PC, choose FTPS (TLS) and trust the self-signed certificate."
                    : "Use passive FTP on the other PC.";
            }
            Ui.DrawText(g, lineA, colorA == p.Accent ? Ui.BodyStrong : Ui.Body, colorA,
                new RectangleF(cardX, lineTop, cardWidth, Ui.S(22)), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawText(g, lineB, Ui.Small, colorB,
                new RectangleF(cardX, lineTop + Ui.S(24), cardWidth, Ui.S(20)), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawText(g, "Last received: " + _lastUploadText, Ui.Small, p.TextSecondary,
                new RectangleF(cardX, lineTop + Ui.S(47), cardWidth, Ui.S(20)), StringAlignment.Near, StringAlignment.Center, true);
            string securityNote = tls
                ? "FTPS uses a self-signed certificate. Use only on a trusted local network."
                : "FTP is not encrypted. Use this on a trusted local network only.";
            Ui.DrawText(g, securityNote, Ui.Small, p.Warning,
                new RectangleF(cardX, _statusTop + _statusHeight - Ui.S(30), cardWidth, Ui.S(20)), StringAlignment.Near, StringAlignment.Center, true);
        }
    }
}
