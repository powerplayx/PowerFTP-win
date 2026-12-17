using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using QRCoder;

namespace PowerFTP
{
    /// <summary>
    /// Renders a QR code matrix as crisp black and white modules on a white card.
    /// </summary>
    public sealed class QrCodeView : Control, IThemed
    {
        private bool[,] _modules;
        private string _payload = "";
        private string _error = "";

        public QrCodeView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            BackColor = ThemeManager.Current.Window;
            AccessibleRole = AccessibleRole.Graphic;
        }

        public string Payload
        {
            get { return _payload; }
            set
            {
                string next = value ?? "";
                if (_payload == next) return;
                _payload = next;
                BuildModules();
                Invalidate();
            }
        }

        public string ErrorText
        {
            get { return _error; }
        }

        public int ModuleCount
        {
            get { return _modules == null ? 0 : _modules.GetLength(0); }
        }

        public void ApplyTheme()
        {
            BackColor = ThemeManager.Current.Window;
            Invalidate();
        }

        private void BuildModules()
        {
            _modules = null;
            _error = "";
            if (_payload.Length == 0) return;
            try
            {
                using (QRCodeGenerator generator = new QRCodeGenerator())
                using (QRCodeData data = generator.CreateQrCode(_payload, QRCodeGenerator.ECCLevel.M))
                {
                    int size = data.ModuleMatrix.Count;
                    bool[,] modules = new bool[size, size];
                    for (int y = 0; y < size; y++)
                    {
                        for (int x = 0; x < size; x++)
                        {
                            modules[x, y] = data.ModuleMatrix[y][x];
                        }
                    }
                    _modules = modules;
                }
            }
            catch
            {
                _error = "Could not generate QR code";
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF card = new RectangleF(Ui.Sf(1f), Ui.Sf(1f), Width - Ui.Sf(2f), Height - Ui.Sf(2f));
            Ui.DrawRounded(g, card, Ui.Sf(18f), Color.White, p.BorderStrong, Ui.Sf(1f));
            if (_error.Length > 0)
            {
                Ui.DrawText(g, _error, Ui.Small, p.Danger, card, StringAlignment.Center, StringAlignment.Center, false);
                return;
            }
            if (_modules == null) return;

            int count = _modules.GetLength(0);
            int padding = Ui.S(10);
            int usable = Math.Max(1, Math.Min(Width, Height) - 2 * padding);
            int moduleSize = Math.Max(1, usable / count);
            int total = moduleSize * count;
            int left = (Width - total) / 2;
            int top = (Height - total) / 2;

            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            using (SolidBrush black = new SolidBrush(Color.Black))
            {
                for (int y = 0; y < count; y++)
                {
                    for (int x = 0; x < count; x++)
                    {
                        if (_modules[x, y]) g.FillRectangle(black, left + x * moduleSize, top + y * moduleSize, moduleSize, moduleSize);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Modal receiver QR dialog. The code contains the active receiver credentials so
    /// PowerFTP mobile can create and connect to a receiver site by scanning it.
    /// </summary>
    public sealed class ReceiverQrDialog : ThemedForm
    {
        private const string SubtitleText = "Scan this QR code with PowerFTP mobile. It creates a site named \"Receiver #<date and time>\" and connects automatically.";
        private const string PrivacyText = "This code contains the receiver username and password. Keep it private, and use it only on a trusted local network.";
        private const string NoLanText = "No Wi-Fi or Ethernet address was found. Connect this PC to the same local network as the scanning device.";

        private readonly string _username;
        private readonly string _password;
        private readonly int _port;
        private readonly bool _useTls;
        private readonly List<string> _addresses = new List<string>();
        private readonly string _warning = "";
        private readonly QrCodeView _qr;
        private readonly FlatButton _addressButton;
        private readonly FlatButton _doneButton;
        private readonly int _pad;
        private readonly int _formWidth;
        private readonly int _headingTop;
        private readonly int _subtitleTop;
        private readonly int _subtitleHeight;
        private readonly int _addressTop;
        private readonly int _addressLabelWidth;
        private readonly int _warningTop;
        private readonly int _warningHeight;
        private readonly int _qrTop;
        private readonly int _qrSize;
        private readonly int _detailTop;
        private readonly int _privacyTop;
        private readonly int _privacyHeight;
        private readonly int _buttonTop;
        private int _addressIndex;

        public ReceiverQrDialog(string username, string password, int port, bool useTls, List<string> addresses)
        {
            _username = username ?? "";
            _password = password ?? "";
            _port = port;
            _useTls = useTls;
            if (addresses != null)
            {
                for (int i = 0; i < addresses.Count; i++)
                {
                    string address = (addresses[i] ?? "").Trim();
                    if (address.Length > 0 && !_addresses.Contains(address)) _addresses.Add(address);
                }
            }
            if (_addresses.Count == 0) _addresses.Add("127.0.0.1");
            bool hasLanAddress = false;
            for (int i = 0; i < _addresses.Count; i++)
            {
                if (!_addresses[i].StartsWith("127.", StringComparison.Ordinal)) hasLanAddress = true;
            }
            if (!hasLanAddress) _warning = NoLanText;

            Text = "PowerFTP Receiver QR";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Ui.SetIcon(this);

            _pad = Ui.S(28);
            _formWidth = Ui.S(500);
            _addressLabelWidth = Ui.S(76);
            int innerWidth = _formWidth - 2 * _pad;
            int y = Ui.S(22);
            _headingTop = y;
            y += Ui.S(30);
            _subtitleTop = y;
            _subtitleHeight = Math.Max(Ui.S(20), Ui.MeasureWrappedHeight(SubtitleText, Ui.Body, innerWidth));
            y += _subtitleHeight + Ui.S(12);

            if (_addresses.Count > 1)
            {
                _addressTop = y;
                y += Ui.S(44) + Ui.S(10);
            }
            else
            {
                _addressTop = -1;
            }

            if (_warning.Length > 0)
            {
                _warningTop = y;
                _warningHeight = Math.Max(Ui.S(18), Ui.MeasureWrappedHeight(_warning, Ui.Small, innerWidth));
                y += _warningHeight + Ui.S(8);
            }
            else
            {
                _warningTop = -1;
                _warningHeight = 0;
            }

            _qrTop = y;
            _qrSize = Ui.S(240);
            y += _qrSize + Ui.S(12);
            _detailTop = y;
            y += Ui.S(22) + Ui.S(6);
            _privacyTop = y;
            _privacyHeight = Math.Max(Ui.S(18), Ui.MeasureWrappedHeight(PrivacyText, Ui.Small, innerWidth));
            y += _privacyHeight + Ui.S(14);
            _buttonTop = y;
            y += Ui.S(44) + Ui.S(24);
            ClientSize = new Size(_formWidth, y);

            _qr = new QrCodeView();
            _qr.SetBounds((_formWidth - _qrSize) / 2, _qrTop, _qrSize, _qrSize);
            Controls.Add(_qr);

            _addressButton = new FlatButton();
            _addressButton.Style = ButtonStyle.Secondary;
            _addressButton.Icon = AppIcon.ChevronDown;
            _addressButton.IconAfterText = true;
            _addressButton.IconSize = 16f;
            _addressButton.TextAlign = ContentAlignment.MiddleLeft;
            _addressButton.HorizontalPadding = 14f;
            _addressButton.Height = Ui.S(44);
            _addressButton.BackColor = ThemeManager.Current.Window;
            _addressButton.AccessibleName = "QR address";
            _addressButton.Click += delegate { ShowAddressMenu(); };
            Controls.Add(_addressButton);
            _addressButton.Visible = _addresses.Count > 1;
            if (_addresses.Count > 1)
            {
                _addressButton.SetBounds(_pad + _addressLabelWidth, _addressTop, innerWidth - _addressLabelWidth, Ui.S(44));
            }

            _doneButton = new FlatButton();
            _doneButton.Text = "Done";
            _doneButton.Style = ButtonStyle.Primary;
            _doneButton.Height = Ui.S(44);
            _doneButton.Width = Ui.S(104);
            _doneButton.BackColor = ThemeManager.Current.Window;
            _doneButton.AccessibleName = "Close the receiver QR code";
            _doneButton.Click += delegate { Close(); };
            Controls.Add(_doneButton);
            _doneButton.Location = new Point(_formWidth - _pad - _doneButton.Width, _buttonTop);

            UpdateQr();
        }

        private string CurrentAddress
        {
            get { return _addresses[_addressIndex]; }
        }

        private void UpdateQr()
        {
            ReceiverInvite invite = new ReceiverInvite();
            invite.Host = CurrentAddress;
            invite.Port = _port;
            invite.UseTls = _useTls;
            invite.Username = _username;
            invite.Password = _password;
            invite.RemotePath = "/";
            invite.PassiveMode = true;
            invite.TrustInvalidCertificate = _useTls;
            _qr.Payload = ReceiverLink.Encode(invite);
            _qr.AccessibleName = "Receiver QR code for " + CurrentAddress + " port " + _port.ToString(CultureInfo.InvariantCulture);
            _qr.AccessibleDescription = (_useTls ? "FTPS" : "FTP") + " receiver invite. Scan with PowerFTP mobile.";
            if (_addresses.Count > 1)
            {
                _addressButton.Text = CurrentAddress;
                _addressButton.AccessibleName = "QR address: " + CurrentAddress;
            }
            Invalidate();
        }

        private void ShowAddressMenu()
        {
            List<PopupMenuItem> items = new List<PopupMenuItem>();
            for (int i = 0; i < _addresses.Count; i++) items.Add(MakeAddressItem(_addresses[i]));
            int logicalWidth = Math.Max(220, (int)Math.Round(_addressButton.Width / Ui.Scale));
            MenuPopup menu = new MenuPopup(items, logicalWidth);
            menu.ShowFor(_addressButton);
        }

        private PopupMenuItem MakeAddressItem(string address)
        {
            PopupMenuItem item = new PopupMenuItem();
            item.Text = address;
            item.IsSelected = string.Equals(CurrentAddress, address, StringComparison.OrdinalIgnoreCase);
            item.Action = delegate { SelectAddress(address); };
            return item;
        }

        private void SelectAddress(string address)
        {
            for (int i = 0; i < _addresses.Count; i++)
            {
                if (string.Equals(_addresses[i], address, StringComparison.OrdinalIgnoreCase))
                {
                    _addressIndex = i;
                    break;
                }
            }
            UpdateQr();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { _doneButton.Focus(); } catch { }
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

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int innerWidth = ClientSize.Width - 2 * _pad;

            Ui.DrawText(g, "Receiver ready", Ui.Heading, p.Text,
                new RectangleF(_pad, _headingTop, innerWidth, Ui.S(28)), StringAlignment.Center, StringAlignment.Center, false);
            Ui.DrawWrapped(g, SubtitleText, Ui.Body, p.TextSecondary,
                new Rectangle(_pad, _subtitleTop, innerWidth, _subtitleHeight + Ui.S(4)));
            if (_addresses.Count > 1)
            {
                Ui.DrawText(g, "Address", Ui.SmallStrong, p.TextSecondary,
                    new RectangleF(_pad, _addressTop, _addressLabelWidth, Ui.S(44)), StringAlignment.Near, StringAlignment.Center, true);
            }
            if (_warning.Length > 0)
            {
                Ui.DrawWrapped(g, _warning, Ui.Small, p.Danger,
                    new Rectangle(_pad, _warningTop, innerWidth, _warningHeight + Ui.S(4)));
            }
            string protocol = _useTls ? "FTPS" : "FTP";
            string detail = protocol + "  " + Ui.Dot + "  " + CurrentAddress + ":" + _port.ToString(CultureInfo.InvariantCulture)
                + "  " + Ui.Dot + "  user " + _username;
            Ui.DrawText(g, detail, Ui.BodyStrong, p.Text,
                new RectangleF(_pad, _detailTop, innerWidth, Ui.S(22)), StringAlignment.Center, StringAlignment.Center, true);
            Ui.DrawWrapped(g, PrivacyText, Ui.Small, p.TextMuted,
                new Rectangle(_pad, _privacyTop, innerWidth, _privacyHeight + Ui.S(4)));
        }
    }
}
