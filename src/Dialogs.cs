using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerFTP
{
    public enum MessageKind
    {
        Info,
        Success,
        Warning,
        Error,
        Question
    }

    public sealed class MessageDialog : ThemedForm
    {
        private readonly string _heading;
        private readonly string _message;
        private readonly MessageKind _kind;
        private readonly FlatButton _primary;
        private readonly FlatButton _secondary;
        private readonly DialogResult _primaryResult;
        private readonly int _left;
        private readonly int _top;
        private readonly int _titleX;
        private readonly int _textWidth;
        private readonly int _titleHeight;
        private readonly int _titleTop;
        private readonly int _messageTop;
        private readonly int _messageHeight;

        private MessageDialog(string title, string message, MessageKind kind, string primaryText, string secondaryText, bool primaryDanger, DialogResult primaryResult)
        {
            _heading = string.IsNullOrEmpty(title) ? "PowerFTP" : title;
            _message = message ?? "";
            _kind = kind;
            _primaryResult = primaryResult;

            Text = _heading;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Ui.SetIcon(this);

            int width = Ui.S(570);
            _left = Ui.S(28);
            _top = Ui.S(26);
            int iconSize = Ui.S(44);
            _titleX = _left + iconSize + Ui.S(16);
            int rightPad = Ui.S(28);
            _textWidth = width - _titleX - rightPad;
            _titleTop = _top;
            _titleHeight = Math.Max(Ui.S(30), Ui.MeasureWrappedHeight(_heading, Ui.Title, _textWidth));
            _messageTop = _titleTop + _titleHeight + Ui.S(8);
            _messageHeight = Ui.MeasureWrappedHeight(_message, Ui.Body, _textWidth);
            int buttonsTop = _messageTop + _messageHeight + (_messageHeight > 0 ? Ui.S(26) : Ui.S(10));
            int buttonHeight = Ui.S(44);
            int height = buttonsTop + buttonHeight + Ui.S(24);
            ClientSize = new Size(width, height);

            _secondary = null;
            _primary = CreateButton(string.IsNullOrEmpty(primaryText) ? "OK" : primaryText, primaryDanger ? ButtonStyle.Danger : ButtonStyle.Primary);
            _primary.Click += delegate
            {
                DialogResult = _primaryResult;
                Close();
            };
            Controls.Add(_primary);
            _primary.Location = new Point(width - rightPad - _primary.Width, buttonsTop);

            if (!string.IsNullOrEmpty(secondaryText))
            {
                _secondary = CreateButton(secondaryText, ButtonStyle.Secondary);
                _secondary.Click += delegate
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                };
                Controls.Add(_secondary);
                _secondary.Location = new Point(_primary.Left - Ui.S(10) - _secondary.Width, buttonsTop);
            }
            ActiveControl = _primary;
        }

        private static FlatButton CreateButton(string text, ButtonStyle style)
        {
            FlatButton button = new FlatButton();
            button.Text = text;
            button.Style = style;
            button.Height = Ui.S(44);
            button.Width = Math.Max(Ui.S(108), Ui.MeasureTextWidth(text, Ui.ButtonFont) + Ui.S(44));
            button.BackColor = ThemeManager.Current.Window;
            return button;
        }

        public static DialogResult Show(Control owner, string title, string message, MessageKind kind, string primaryText, string secondaryText, bool primaryDanger)
        {
            return Show(owner, title, message, kind, primaryText, secondaryText, primaryDanger, DialogResult.OK);
        }

        public static DialogResult Show(Control owner, string title, string message, MessageKind kind, string primaryText, string secondaryText, bool primaryDanger, DialogResult primaryResult)
        {
            using (MessageDialog dialog = new MessageDialog(title, message, kind, primaryText, secondaryText, primaryDanger, primaryResult))
            {
                Form ownerForm = owner == null ? null : owner.FindForm();
                if (ownerForm != null && ownerForm.Visible && ownerForm.IsHandleCreated) return dialog.ShowDialog(ownerForm);
                return dialog.ShowDialog();
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter)
            {
                DialogResult = _primaryResult;
                Close();
                return true;
            }
            if (keyData == Keys.Escape)
            {
                if (_secondary != null) DialogResult = DialogResult.Cancel;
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

            Color iconColor;
            Color soft;
            AppIcon icon;
            switch (_kind)
            {
                case MessageKind.Success:
                    iconColor = p.Success; soft = p.SuccessSoft; icon = AppIcon.Success; break;
                case MessageKind.Warning:
                    iconColor = p.Warning; soft = p.WarningSoft; icon = AppIcon.Warning; break;
                case MessageKind.Error:
                    iconColor = p.Danger; soft = p.DangerSoft; icon = AppIcon.Error; break;
                default:
                    iconColor = p.Accent; soft = p.AccentSoft; icon = AppIcon.Info; break;
            }
            RectangleF circle = new RectangleF(_left, _top, Ui.S(44), Ui.S(44));
            using (SolidBrush brush = new SolidBrush(soft)) g.FillEllipse(brush, circle);
            float iconSize = Ui.Sf(24f);
            AppIcons.Draw(g, icon, new RectangleF(circle.X + (circle.Width - iconSize) / 2f, circle.Y + (circle.Height - iconSize) / 2f, iconSize, iconSize), iconColor, 2f);

            RectangleF titleRect = new RectangleF(_titleX, _titleTop, _textWidth, _titleHeight);
            Ui.DrawText(g, _heading, Ui.Title, p.Text, titleRect, StringAlignment.Near, StringAlignment.Near, false);
            if (_message.Length > 0)
            {
                Ui.DrawWrapped(g, _message, Ui.Body, p.TextSecondary, new Rectangle(_titleX, _messageTop, _textWidth, _messageHeight + Ui.S(4)));
            }
        }
    }

    public static class Dialogs
    {
        public static void Info(Control owner, string title, string message)
        {
            MessageDialog.Show(owner, title, message, MessageKind.Info, "OK", null, false);
        }

        public static void Success(Control owner, string title, string message)
        {
            MessageDialog.Show(owner, title, message, MessageKind.Success, "OK", null, false);
        }

        public static void Error(Control owner, string title, string message)
        {
            MessageDialog.Show(owner, title, message, MessageKind.Error, "Close", null, false);
        }

        public static T WaitFor<T>(Control owner, string title, string message, Func<T> work)
        {
            using (WaitDialog<T> dialog = new WaitDialog<T>(title, message, work))
            {
                Form ownerForm = owner == null ? null : owner.FindForm();
                if (ownerForm != null && ownerForm.Visible && ownerForm.IsHandleCreated) dialog.ShowDialog(ownerForm);
                else dialog.ShowDialog();
                if (dialog.WorkError != null) throw dialog.WorkError;
                return dialog.Result;
            }
        }

        public static bool Confirm(Control owner, string title, string message, string confirmText, bool danger)
        {
            return MessageDialog.Show(owner, title, message, danger ? MessageKind.Warning : MessageKind.Question,
                string.IsNullOrEmpty(confirmText) ? "Continue" : confirmText, "Cancel", danger, DialogResult.OK) == DialogResult.OK;
        }
    }

    public sealed class InputDialog : ThemedForm
    {
        private readonly TextInput _input;
        private readonly FlatButton _ok;
        private readonly FlatButton _cancel;
        private readonly Func<string, string> _validator;
        private readonly string _prompt;
        private readonly int _pad;
        private readonly int _promptTop;
        private readonly int _promptHeight;
        private readonly int _inputTop;
        private string _error = "";

        public string Value { get; private set; }

        private InputDialog(string title, string prompt, string initial, string okText, Func<string, string> validator, string placeholder)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Ui.SetIcon(this);
            _validator = validator;
            _prompt = prompt ?? "";
            _pad = Ui.S(28);
            int width = Ui.S(500);
            int textWidth = width - 2 * _pad;
            _promptTop = Ui.S(24);
            _promptHeight = Math.Max(Ui.S(22), Ui.MeasureWrappedHeight(_prompt, Ui.Body, textWidth));
            _inputTop = _promptTop + _promptHeight + Ui.S(10);
            int inputHeight = Ui.S(46);
            int errorTop = _inputTop + inputHeight + Ui.S(6);
            int buttonTop = errorTop + Ui.S(26) + Ui.S(10);
            int buttonHeight = Ui.S(44);
            int height = buttonTop + buttonHeight + Ui.S(24);
            ClientSize = new Size(width, height);

            _input = new TextInput();
            _input.BackColor = ThemeManager.Current.Window;
            _input.PlaceholderText = placeholder ?? "";
            _input.Text = initial ?? "";
            _input.Location = new Point(_pad, _inputTop);
            _input.Size = new Size(textWidth, inputHeight);
            _input.AccessibleName = title;
            _input.TextChanged += delegate
            {
                if (_error.Length > 0)
                {
                    _error = "";
                    Invalidate();
                }
            };
            _input.EnterPressed += delegate { Accept(); };
            Controls.Add(_input);

            _cancel = new FlatButton();
            _cancel.Text = "Cancel";
            _cancel.Style = ButtonStyle.Secondary;
            _cancel.Height = buttonHeight;
            _cancel.Width = Ui.S(104);
            _cancel.BackColor = ThemeManager.Current.Window;
            _cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_cancel);
            _cancel.Location = new Point(width - _pad - _cancel.Width, buttonTop);

            _ok = new FlatButton();
            _ok.Text = string.IsNullOrEmpty(okText) ? "OK" : okText;
            _ok.Style = ButtonStyle.Primary;
            _ok.Height = buttonHeight;
            _ok.Width = Math.Max(Ui.S(104), Ui.MeasureTextWidth(_ok.Text, Ui.ButtonFont) + Ui.S(42));
            _ok.BackColor = ThemeManager.Current.Window;
            _ok.Click += delegate { Accept(); };
            Controls.Add(_ok);
            _ok.Location = new Point(_cancel.Left - Ui.S(10) - _ok.Width, buttonTop);
        }

        public static string Ask(Control owner, string title, string prompt, string initial, string okText, Func<string, string> validator, string placeholder)
        {
            using (InputDialog dialog = new InputDialog(title, prompt, initial, okText, validator, placeholder))
            {
                Form ownerForm = owner == null ? null : owner.FindForm();
                DialogResult result = (ownerForm != null && ownerForm.Visible) ? dialog.ShowDialog(ownerForm) : dialog.ShowDialog();
                if (result == DialogResult.OK) return dialog.Value;
                return null;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _input.FocusInput();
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

        private void Accept()
        {
            string value = _input.Text;
            string trimmed = value == null ? "" : value.Trim();
            if (_validator != null)
            {
                string error = _validator(trimmed);
                if (!string.IsNullOrEmpty(error))
                {
                    _error = error;
                    Invalidate();
                    _input.FocusInput();
                    return;
                }
            }
            Value = trimmed;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Ui.DrawWrapped(g, _prompt, Ui.Body, p.TextSecondary, new Rectangle(_pad, _promptTop, ClientSize.Width - 2 * _pad, _promptHeight + Ui.S(4)));
            if (_error.Length > 0)
            {
                int errorTop = _input.Bottom + Ui.S(6);
                Ui.DrawText(g, _error, Ui.Small, p.Danger, new RectangleF(_pad, errorTop, ClientSize.Width - 2 * _pad, Ui.S(20)), StringAlignment.Near, StringAlignment.Center, true);
            }
        }
    }

    public sealed class ExportOptionsDialog : ThemedForm
    {
        private readonly ToggleSwitch _include;
        private readonly FlatButton _cancel;
        private readonly FlatButton _export;
        private readonly int _pad;
        private readonly int _headingTop;
        private readonly int _bodyTop;
        private readonly int _bodyHeight;
        private readonly int _toggleTop;
        private readonly int _noteTop;
        private readonly int _noteHeight;

        public bool IncludePasswords { get; private set; }

        private ExportOptionsDialog(int siteCount)
        {
            Text = "Export site settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            Ui.SetIcon(this);

            _pad = Ui.S(28);
            int width = Ui.S(610);
            int textWidth = width - 2 * _pad;
            _headingTop = Ui.S(24);
            int headingHeight = Ui.S(30);
            _bodyTop = _headingTop + headingHeight + Ui.S(6);
            _bodyHeight = Ui.MeasureWrappedHeight(
                "All saved site profiles are written to a portable JSON file. You can import that file into PowerFTP on this or another PC.",
                Ui.Body, textWidth);
            _toggleTop = _bodyTop + _bodyHeight + Ui.S(18);
            int toggleHeight = Ui.S(44);
            _noteTop = _toggleTop + toggleHeight + Ui.S(12);
            _noteHeight = Ui.S(58);
            int buttonTop = _noteTop + _noteHeight + Ui.S(22);
            int buttonHeight = Ui.S(44);
            ClientSize = new Size(width, buttonTop + buttonHeight + Ui.S(24));

            _include = new ToggleSwitch();
            _include.Text = "Include passwords (plain text)";
            _include.BackColor = ThemeManager.Current.Window;
            _include.Location = new Point(_pad, _toggleTop);
            _include.Size = new Size(textWidth, toggleHeight);
            _include.AccessibleName = "Include passwords in export";
            _include.CheckedChanged += delegate
            {
                IncludePasswords = _include.Checked;
                Invalidate();
            };
            Controls.Add(_include);

            _cancel = new FlatButton();
            _cancel.Text = "Cancel";
            _cancel.Style = ButtonStyle.Secondary;
            _cancel.Height = buttonHeight;
            _cancel.Width = Ui.S(104);
            _cancel.BackColor = ThemeManager.Current.Window;
            _cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_cancel);
            _cancel.Location = new Point(width - _pad - _cancel.Width, buttonTop);

            _export = new FlatButton();
            _export.Text = "Export " + Ui.Plural(siteCount, "site", "sites");
            _export.Icon = AppIcon.Export;
            _export.Style = ButtonStyle.Primary;
            _export.Height = buttonHeight;
            _export.Width = Math.Max(Ui.S(150), Ui.MeasureTextWidth(_export.Text, Ui.ButtonFont) + Ui.S(76));
            _export.BackColor = ThemeManager.Current.Window;
            _export.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(_export);
            _export.Location = new Point(_cancel.Left - Ui.S(10) - _export.Width, buttonTop);
        }

        public static bool ShowDialog(Control owner, int siteCount, out bool includePasswords)
        {
            using (ExportOptionsDialog dialog = new ExportOptionsDialog(siteCount))
            {
                Form ownerForm = owner == null ? null : owner.FindForm();
                DialogResult result = (ownerForm != null && ownerForm.Visible) ? dialog.ShowDialog(ownerForm) : dialog.ShowDialog();
                includePasswords = dialog.IncludePasswords;
                return result == DialogResult.OK;
            }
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
            int textWidth = ClientSize.Width - 2 * _pad;
            Ui.DrawText(g, "What will be exported?", Ui.Heading, p.Text, new RectangleF(_pad, _headingTop, textWidth, Ui.S(30)), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawWrapped(g, "All saved site profiles are written to a portable JSON file. You can import that file into PowerFTP on this or another PC.",
                Ui.Body, p.TextSecondary, new Rectangle(_pad, _bodyTop, textWidth, _bodyHeight + Ui.S(4)));

            RectangleF note = new RectangleF(_pad, _noteTop, textWidth, _noteHeight);
            if (IncludePasswords)
            {
                Ui.DrawRounded(g, note, Ui.Sf(10f), p.DangerSoft, Ui.WithAlpha(p.Danger, 90), Ui.Sf(1f));
                AppIcons.Draw(g, AppIcon.Warning, new RectangleF(_pad + Ui.S(14), _noteTop + (_noteHeight - Ui.S(19)) / 2, Ui.S(19), Ui.S(19)), p.Danger, 1.9f);
                Ui.DrawWrapped(g, "Passwords will be stored as readable text inside the export file. Keep that file private and delete it when it is no longer needed.",
                    Ui.Body, p.DangerText, new Rectangle(_pad + Ui.S(44), _noteTop + Ui.S(10), textWidth - Ui.S(58), _noteHeight - Ui.S(16)));
            }
            else
            {
                Ui.DrawRounded(g, note, Ui.Sf(10f), p.AccentSoft, Ui.WithAlpha(p.Accent, 80), Ui.Sf(1f));
                Ui.DrawWrapped(g, "Passwords are left out by default. Imported profiles will simply ask for the password the first time you connect.",
                    Ui.Body, p.TextSecondary, new Rectangle(_pad + Ui.S(14), _noteTop + Ui.S(10), textWidth - Ui.S(28), _noteHeight - Ui.S(16)));
            }
        }
    }
}
