using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PowerFTP
{
    public enum ButtonStyle
    {
        Primary,
        Secondary,
        Ghost,
        Danger
    }

    public sealed class FlatButton : Control, IThemed
    {
        private ButtonStyle _style = ButtonStyle.Secondary;
        private AppIcon _icon = AppIcon.None;
        private bool _iconAfterText = false;
        private bool _hover;
        private bool _pressed;
        private ContentAlignment _textAlign = ContentAlignment.MiddleCenter;
        private float _iconSize = 18f;
        private float _cornerRadius = 10f;
        private float _horizontalPadding = 14f;

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Font = Ui.ButtonFont;
            Height = Ui.S(44);
            Width = Ui.S(110);
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
            BackColor = ThemeManager.Current.Window;
        }

        public override string Text
        {
            get { return base.Text; }
            set
            {
                base.Text = value ?? "";
                if (!string.IsNullOrEmpty(base.Text)) AccessibleName = base.Text;
                Invalidate();
            }
        }

        public ButtonStyle Style
        {
            get { return _style; }
            set { _style = value; Invalidate(); }
        }

        public AppIcon Icon
        {
            get { return _icon; }
            set { _icon = value; Invalidate(); }
        }

        public bool IconAfterText
        {
            get { return _iconAfterText; }
            set { _iconAfterText = value; Invalidate(); }
        }

        public ContentAlignment TextAlign
        {
            get { return _textAlign; }
            set { _textAlign = value; Invalidate(); }
        }

        public float IconSize
        {
            get { return _iconSize; }
            set { _iconSize = value; Invalidate(); }
        }

        public float CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = value; Invalidate(); }
        }

        public float HorizontalPadding
        {
            get { return _horizontalPadding; }
            set { _horizontalPadding = value; Invalidate(); }
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            bool fire = _pressed && Enabled && ClientRectangle.Contains(e.Location);
            _pressed = false;
            Invalidate();
            if (fire) OnClick(EventArgs.Empty);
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

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Enter || keyData == Keys.Space) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                _pressed = true;
                Invalidate();
                OnClick(EventArgs.Empty);
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (_pressed)
            {
                _pressed = false;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Color fill;
            Color fg;
            Color border;
            bool transparentFill = false;
            if (!Enabled)
            {
                if (_style == ButtonStyle.Ghost)
                {
                    transparentFill = true;
                    fill = Color.Empty;
                    border = Color.Empty;
                    fg = p.TextMuted;
                }
                else
                {
                    fill = p.SurfaceAlt;
                    border = p.Border;
                    fg = p.TextMuted;
                }
            }
            else
            {
                switch (_style)
                {
                    case ButtonStyle.Primary:
                        fill = _pressed ? Ui.Blend(p.Accent, Color.Black, 0.16f) : (_hover ? p.AccentHover : p.Accent);
                        border = fill;
                        fg = p.AccentText;
                        break;
                    case ButtonStyle.Danger:
                        fill = _pressed ? Ui.Blend(p.Danger, Color.Black, 0.14f) : (_hover ? p.DangerHover : p.Danger);
                        border = fill;
                        fg = Color.White;
                        break;
                    case ButtonStyle.Ghost:
                        transparentFill = !(_hover || _pressed);
                        fill = _pressed ? p.Button : p.Hover;
                        border = Color.Empty;
                        fg = (_hover || _pressed) ? p.Text : p.TextSecondary;
                        break;
                    default:
                        fill = _pressed ? p.SurfaceAlt : (_hover ? p.ButtonHover : p.Button);
                        border = _pressed ? p.BorderStrong : p.Border;
                        fg = p.Text;
                        break;
                }
            }

            RectangleF rect = new RectangleF(Ui.S(1), Ui.S(1), Width - Ui.S(2), Height - Ui.S(2));
            float radius = Ui.Sf(_cornerRadius);
            if (!transparentFill)
            {
                Ui.DrawRounded(g, rect, radius, fill, border, Ui.Sf(1));
            }
            if (Focused && Enabled)
            {
                Color ring = (_style == ButtonStyle.Primary || _style == ButtonStyle.Danger) ? Ui.WithAlpha(fg, 200) : p.Accent;
                RectangleF ringRect = new RectangleF(Ui.S(2.5f), Ui.S(2.5f), Width - Ui.S(5), Height - Ui.S(5));
                using (GraphicsPath path = Ui.RoundedRect(ringRect, Math.Max(Ui.Sf(2f), radius - Ui.Sf(1.5f))))
                using (Pen pen = new Pen(ring, Ui.Sf(1.6f)))
                {
                    g.DrawPath(pen, path);
                }
            }

            string text = Text ?? "";
            float iconSize = Ui.Sf(_iconSize);
            bool hasIcon = _icon != AppIcon.None;
            float gap = (hasIcon && text.Length > 0) ? Ui.Sf(8f) : 0f;
            float textWidth = text.Length == 0 ? 0f : Ui.MeasureTextWidth(text, Font);
            float contentWidth = textWidth + (hasIcon ? iconSize : 0f) + gap;
            float available = Width - 2f * Ui.Sf(_horizontalPadding);
            float startX;
            if (_textAlign == ContentAlignment.MiddleLeft)
            {
                startX = Ui.Sf(_horizontalPadding);
            }
            else
            {
                startX = (Width - contentWidth) / 2f;
            }
            bool clipped = contentWidth > available;
            if (clipped && _textAlign != ContentAlignment.MiddleLeft) startX = Ui.Sf(_horizontalPadding);

            float iconX = _iconAfterText ? startX + textWidth + gap : startX;
            float textX = _iconAfterText ? startX : startX + (hasIcon ? iconSize + gap : 0f);
            float textRectWidth = clipped ? Math.Max(0f, Width - Ui.Sf(_horizontalPadding) - textX) : textWidth + Ui.Sf(2f);

            if (hasIcon)
            {
                RectangleF iconRect = new RectangleF(iconX, (Height - iconSize) / 2f, iconSize, iconSize);
                AppIcons.Draw(g, _icon, iconRect, fg, 1.9f);
            }
            if (text.Length > 0)
            {
                RectangleF textRect = new RectangleF(textX, 0f, textRectWidth + (_textAlign == ContentAlignment.MiddleLeft ? Ui.Sf(4f) : 0f), Height);
                Ui.DrawText(g, text, Font, fg, textRect, StringAlignment.Near, StringAlignment.Center, clipped);
            }
        }
    }

    public sealed class ToggleSwitch : Control, IThemed
    {
        private bool _checked;
        private bool _hover;

        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Height = Ui.S(44);
            Width = Ui.S(280);
            Font = Ui.Body;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.CheckButton;
            BackColor = ThemeManager.Current.Window;
        }

        public override string Text
        {
            get { return base.Text; }
            set
            {
                base.Text = value ?? "";
                AccessibleName = base.Text;
                Invalidate();
            }
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                OnCheckedChanged(EventArgs.Empty);
            }
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        private void OnCheckedChanged(EventArgs e)
        {
            EventHandler handler = CheckedChanged;
            if (handler != null) handler(this, e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Focus();
            Toggle();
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

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Space) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                Toggle();
            }
        }

        private void Toggle()
        {
            Checked = !Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float switchW = Ui.Sf(48f);
            float switchH = Ui.Sf(26f);
            float rightPad = Ui.Sf(2f);
            RectangleF track = new RectangleF(Width - rightPad - switchW, (Height - switchH) / 2f, switchW, switchH);
            RectangleF labelRect = new RectangleF(0f, 0f, Math.Max(0f, track.X - Ui.Sf(12f)), Height);

            Color labelColor = Enabled ? p.Text : p.TextMuted;
            if (Text.Length > 0)
            {
                Ui.DrawText(g, Text, Font, labelColor, labelRect, StringAlignment.Near, StringAlignment.Center, true);
            }

            Color trackFill;
            if (!Enabled)
            {
                trackFill = p.Track;
            }
            else if (_checked)
            {
                trackFill = _hover ? p.AccentHover : p.Accent;
            }
            else
            {
                trackFill = _hover ? p.BorderStrong : p.Track;
            }
            Ui.DrawRounded(g, track, switchH / 2f, trackFill, _checked ? trackFill : p.BorderStrong, Ui.Sf(1f));

            float thumb = switchH - Ui.Sf(4f);
            float thumbX = _checked ? track.Right - Ui.Sf(2f) - thumb : track.X + Ui.Sf(2f);
            RectangleF thumbRect = new RectangleF(thumbX, track.Y + Ui.Sf(2f), thumb, thumb);
            using (SolidBrush brush = new SolidBrush(_checked ? Color.White : (p.IsDark ? p.TextSecondary : p.Surface)))
            {
                g.FillEllipse(brush, thumbRect);
            }

            if (Focused && Enabled)
            {
                using (Pen pen = new Pen(p.Accent, Ui.Sf(1.6f)))
                {
                    g.DrawPath(pen, Ui.RoundedRect(new RectangleF(track.X - Ui.Sf(3f), track.Y - Ui.Sf(3f), track.Width + Ui.Sf(6f), track.Height + Ui.Sf(6f)), switchH / 2f + Ui.Sf(3f)));
                }
            }
        }
    }

    public sealed class CheckBoxEx : Control, IThemed
    {
        private bool _checked;
        private bool _hover;

        public event EventHandler CheckedChanged;

        public CheckBoxEx()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Height = Ui.S(44);
            Width = Ui.S(200);
            Font = Ui.BodyStrong;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.CheckButton;
            BackColor = ThemeManager.Current.Window;
        }

        public override string Text
        {
            get { return base.Text; }
            set
            {
                base.Text = value ?? "";
                AccessibleName = base.Text;
                Invalidate();
            }
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                OnCheckedChanged(EventArgs.Empty);
            }
        }

        public int PreferredWidth
        {
            get { return Ui.S(2) + Ui.S(20) + Ui.S(8) + Ui.MeasureTextWidth(Text, Font) + Ui.S(4); }
        }

        public void ApplyTheme()
        {
            BackColor = ThemeManager.Current.Window;
            Invalidate();
        }

        private void OnCheckedChanged(EventArgs e)
        {
            EventHandler handler = CheckedChanged;
            if (handler != null) handler(this, e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Focus();
            Checked = !Checked;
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

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Space) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                Checked = !Checked;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float box = Ui.Sf(20f);
            RectangleF boxRect = new RectangleF(Ui.Sf(2f), (Height - box) / 2f, box, box);
            float radius = Ui.Sf(5f);
            if (_checked)
            {
                Color fill = Enabled ? p.Accent : p.Track;
                Color edge = Enabled ? p.Accent : p.BorderStrong;
                Ui.DrawRounded(g, boxRect, radius, fill, edge, Ui.Sf(1.6f));
                float icon = box * 0.68f;
                AppIcons.Draw(g, AppIcon.Check,
                    new RectangleF(boxRect.X + (box - icon) / 2f, boxRect.Y + (box - icon) / 2f, icon, icon),
                    Enabled ? p.AccentText : p.TextMuted, 2.7f);
            }
            else
            {
                Ui.DrawRounded(g, boxRect, radius, Ui.WithAlpha(p.Input, 80),
                    Enabled ? (_hover ? p.BorderStrong : p.Border) : p.Border, Ui.Sf(1.6f));
            }

            float textX = boxRect.Right + Ui.Sf(8f);
            Ui.DrawText(g, Text, Font, Enabled ? p.Text : p.TextMuted,
                new RectangleF(textX, 0f, Math.Max(0f, Width - textX), Height),
                StringAlignment.Near, StringAlignment.Center, true);

            if (Focused && Enabled)
            {
                using (Pen pen = new Pen(p.Accent, Ui.Sf(1.6f)))
                {
                    g.DrawPath(pen, Ui.RoundedRect(new RectangleF(boxRect.X - Ui.Sf(3f), boxRect.Y - Ui.Sf(3f), boxRect.Width + Ui.Sf(6f), boxRect.Height + Ui.Sf(6f)), Ui.Sf(8f)));
                }
            }
        }
    }

    public sealed class TextInput : Control, IThemed
    {
        private const int EmSetCueBanner = 0x1501;
        private readonly TextBox _box;
        private string _placeholder = "";
        private bool _focused;
        private bool _syncing;

        public event EventHandler EnterPressed;

        public TextInput()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            Height = Ui.S(46);
            BackColor = ThemeManager.Current.Window;
            Cursor = Cursors.IBeam;

            _box = new TextBox();
            _box.BorderStyle = BorderStyle.None;
            _box.AutoSize = true;
            _box.Font = Ui.Body;
            _box.BackColor = ThemeManager.Current.Input;
            _box.ForeColor = ThemeManager.Current.Text;
            _box.TabStop = true;
            _box.ShortcutsEnabled = true;
            _box.TextChanged += BoxOnTextChanged;
            _box.GotFocus += delegate { _focused = true; Invalidate(); };
            _box.LostFocus += delegate { _focused = false; Invalidate(); };
            _box.KeyDown += BoxOnKeyDown;
            _box.HandleCreated += delegate { ApplyCueBanner(); };
            Controls.Add(_box);
            AccessibleRole = AccessibleRole.Text;
        }

        public override string Text
        {
            get { return _box.Text; }
            set
            {
                value = value ?? "";
                if (_box.Text == value) return;
                _syncing = true;
                try { _box.Text = value; }
                finally { _syncing = false; }
                base.Text = value;
                Invalidate();
            }
        }

        public string PlaceholderText
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value ?? "";
                ApplyCueBanner();
                Invalidate();
            }
        }

        public bool MaskPassword
        {
            get { return _box.UseSystemPasswordChar; }
            set
            {
                _box.UseSystemPasswordChar = value;
                _box.Invalidate();
            }
        }

        public bool ReadOnly
        {
            get { return _box.ReadOnly; }
            set { _box.ReadOnly = value; }
        }

        public TextBox InnerTextBox
        {
            get { return _box; }
        }

        public void FocusInput()
        {
            _box.Focus();
            _box.SelectAll();
        }

        public void SelectAll()
        {
            _box.SelectAll();
        }

        public void ShowTail()
        {
            if (_box == null || !_box.IsHandleCreated) return;
            _box.SelectionStart = _box.TextLength;
            _box.SelectionLength = 0;
            _box.ScrollToCaret();
        }

        public void ApplyTheme()
        {
            ThemePalette p = ThemeManager.Current;
            if (_box != null)
            {
                _box.BackColor = p.Input;
                _box.ForeColor = p.Text;
                _box.Font = Ui.Body;
            }
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (_box != null) _box.Enabled = Enabled;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Enabled) _box.Focus();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_box == null) return;
            int pad = Ui.S(13);
            int boxHeight = _box.PreferredHeight;
            _box.SetBounds(pad, Math.Max(0, (Height - boxHeight) / 2), Math.Max(10, Width - 2 * pad), boxHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color border = !Enabled ? p.Border : (_focused ? p.Accent : p.Border);
            RectangleF rect = new RectangleF(Ui.Sf(1f), Ui.Sf(1f), Width - Ui.Sf(2f), Height - Ui.Sf(2f));
            Ui.DrawRounded(g, rect, Ui.Sf(10f), Enabled ? p.Input : p.SurfaceAlt, border, Ui.Sf(_focused ? 1.8f : 1f));
        }

        private void BoxOnTextChanged(object sender, EventArgs e)
        {
            if (_syncing) return;
            base.Text = _box.Text;
        }

        private void BoxOnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                EventHandler handler = EnterPressed;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private void ApplyCueBanner()
        {
            if (_box == null || !_box.IsHandleCreated) return;
            try { SendMessage(_box.Handle, EmSetCueBanner, new IntPtr(1), _placeholder ?? ""); } catch { }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    }

    public sealed class SegmentedControl : Control, IThemed
    {
        private string[] _options = new string[0];
        private int _selectedIndex;
        private int _hoverIndex = -1;

        public event EventHandler SelectedIndexChanged;

        public SegmentedControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Height = Ui.S(46);
            Width = Ui.S(280);
            Font = Ui.BodyStrong;
            Cursor = Cursors.Hand;
            BackColor = ThemeManager.Current.Window;
            AccessibleRole = AccessibleRole.Grouping;
        }

        public string[] Options
        {
            get { return _options; }
            set
            {
                _options = value ?? new string[0];
                if (_selectedIndex >= _options.Length) _selectedIndex = 0;
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int next = value;
                if (next < 0) next = 0;
                if (next >= _options.Length) next = Math.Max(0, _options.Length - 1);
                if (_selectedIndex == next) return;
                _selectedIndex = next;
                Invalidate();
                EventHandler handler = SelectedIndexChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = HitTest(e.Location);
            if (index != _hoverIndex)
            {
                _hoverIndex = index;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIndex = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Focus();
            int index = HitTest(e.Location);
            if (index >= 0) SelectedIndex = index;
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

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Left) { e.Handled = true; SelectedIndex = Math.Max(0, _selectedIndex - 1); }
            else if (e.KeyCode == Keys.Right) { e.Handled = true; SelectedIndex = Math.Min(_options.Length - 1, _selectedIndex + 1); }
        }

        private int HitTest(Point location)
        {
            if (_options.Length == 0) return -1;
            float width = (Width - Ui.S(6)) / (float)_options.Length;
            for (int i = 0; i < _options.Length; i++)
            {
                float left = Ui.S(3) + i * width;
                if (location.X >= left && location.X <= left + width) return i;
            }
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            RectangleF outer = new RectangleF(Ui.Sf(1f), Ui.Sf(1f), Width - Ui.Sf(2f), Height - Ui.Sf(2f));
            Ui.DrawRounded(g, outer, Ui.Sf(10f), Enabled ? p.Input : p.SurfaceAlt, p.Border, Ui.Sf(1f));

            if (_options.Length == 0) return;
            float pad = Ui.Sf(3f);
            float width = (Width - pad * 2f) / _options.Length;
            for (int i = 0; i < _options.Length; i++)
            {
                RectangleF segment = new RectangleF(pad + i * width, pad, width, Height - pad * 2f);
                bool selected = i == _selectedIndex;
                Color textColor = Enabled ? (selected ? p.Accent : p.TextSecondary) : p.TextMuted;
                if (selected)
                {
                    Ui.DrawRounded(g, segment, Ui.Sf(8f), Enabled ? p.AccentSoft : p.Button, Enabled ? p.AccentBorder : p.Border, Ui.Sf(1f));
                }
                else if (Enabled && i == _hoverIndex)
                {
                    Ui.DrawRounded(g, segment, Ui.Sf(8f), p.Hover, Color.Empty, 0f);
                }
                RectangleF textRect = new RectangleF(segment.X + Ui.Sf(6f), segment.Y, segment.Width - Ui.Sf(12f), segment.Height);
                Ui.DrawText(g, _options[i], Font, textColor, textRect, StringAlignment.Center, StringAlignment.Center, true);
            }
            if (Focused && Enabled)
            {
                using (Pen pen = new Pen(p.Accent, Ui.Sf(1.6f)))
                {
                    g.DrawPath(pen, Ui.RoundedRect(new RectangleF(Ui.Sf(2.5f), Ui.Sf(2.5f), Width - Ui.Sf(5f), Height - Ui.Sf(5f)), Ui.Sf(8f)));
                }
            }
        }
    }

    public sealed class ThemeToggle : Control, IThemed
    {
        private int _hoverIndex = -1;

        public event EventHandler ThemeChanged;

        public ThemeToggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Height = Ui.S(44);
            Width = Ui.S(164);
            Cursor = Cursors.Hand;
            BackColor = ThemeManager.Current.Window;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = "Theme";
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        private int HitTest(Point location)
        {
            return location.X < Width / 2 ? 0 : 1;
        }

        private void SelectIndex(int index)
        {
            string wanted = index == 0 ? "light" : "dark";
            if ((ThemeManager.IsDark && index == 1) || (!ThemeManager.IsDark && index == 0)) return;
            ThemeManager.SetTheme(wanted);
            Invalidate();
            EventHandler handler = ThemeChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = HitTest(e.Location);
            if (_hoverIndex != index)
            {
                _hoverIndex = index;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIndex = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            SelectIndex(HitTest(e.Location));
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

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left) { e.Handled = true; SelectIndex(0); }
            else if (e.KeyCode == Keys.Right) { e.Handled = true; SelectIndex(1); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            RectangleF outer = new RectangleF(Ui.Sf(1f), Ui.Sf(1f), Width - Ui.Sf(2f), Height - Ui.Sf(2f));
            Ui.DrawRounded(g, outer, Ui.Sf(10f), p.Button, p.Border, Ui.Sf(1f));

            string[] labels = new string[] { "Light", "Dark" };
            AppIcon[] icons = new AppIcon[] { AppIcon.Sun, AppIcon.Moon };
            float pad = Ui.Sf(3f);
            float half = (Width - pad * 2f) / 2f;
            for (int i = 0; i < 2; i++)
            {
                bool selected = (i == 0) == !ThemeManager.IsDark;
                RectangleF seg = new RectangleF(pad + i * half, pad, half, Height - pad * 2f);
                if (selected)
                {
                    Ui.DrawRounded(g, seg, Ui.Sf(8f), p.AccentSoft, p.AccentBorder, Ui.Sf(1f));
                }
                else if (_hoverIndex == i)
                {
                    Ui.DrawRounded(g, seg, Ui.Sf(8f), p.Hover, Color.Empty, 0f);
                }
                Color fg = selected ? p.Accent : p.TextSecondary;
                float icon = Ui.Sf(16f);
                float contentWidth = icon + Ui.Sf(6f) + Ui.MeasureTextWidth(labels[i], Ui.SmallStrong);
                float startX = seg.X + Math.Max(Ui.Sf(4f), (seg.Width - contentWidth) / 2f);
                AppIcons.Draw(g, icons[i], new RectangleF(startX, (Height - icon) / 2f, icon, icon), fg, 1.9f);
                RectangleF textRect = new RectangleF(startX + icon + Ui.Sf(6f), 0f, seg.Right - (startX + icon + Ui.Sf(6f)) - Ui.Sf(4f), Height);
                Ui.DrawText(g, labels[i], Ui.SmallStrong, fg, textRect, StringAlignment.Near, StringAlignment.Center, true);
            }
            if (Focused)
            {
                using (Pen pen = new Pen(p.Accent, Ui.Sf(1.6f)))
                {
                    g.DrawPath(pen, Ui.RoundedRect(new RectangleF(Ui.Sf(2.5f), Ui.Sf(2.5f), Width - Ui.Sf(5f), Height - Ui.Sf(5f)), Ui.Sf(8f)));
                }
            }
        }
    }

    public sealed class ThemeComboBox : Control, IThemed
    {
        private static readonly string[] ThemeKeys = new string[] { "blue", "dark", "light" };
        private static readonly string[] ThemeLabels = new string[] { "Blue", "Dark", "Light" };
        private bool _hover;
        private bool _pressed;

        public event EventHandler ThemeChanged;

        public ThemeComboBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Height = Ui.S(46);
            Width = Ui.S(132);
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.ComboBox;
            AccessibleName = "Theme";
            BackColor = ThemeManager.Current.Window;
            UpdateAccessibleDescription();
        }

        public void ApplyTheme()
        {
            UpdateAccessibleDescription();
            Invalidate();
        }

        private void UpdateAccessibleDescription()
        {
            AccessibleDescription = "Choose Blue, Dark, or Light theme. Current theme: " + ThemeLabel(ThemeManager.CurrentName) + ".";
        }

        private static string NormalizeTheme(string name)
        {
            string normalized = (name ?? "").Trim().ToLowerInvariant();
            if (normalized == "light" || normalized == "blue") return normalized;
            return "dark";
        }

        private static string ThemeLabel(string name)
        {
            string normalized = NormalizeTheme(name);
            for (int i = 0; i < ThemeKeys.Length; i++)
            {
                if (ThemeKeys[i] == normalized) return ThemeLabels[i];
            }
            return "Dark";
        }

        private static AppIcon ThemeIcon(string name)
        {
            string normalized = NormalizeTheme(name);
            if (normalized == "light") return AppIcon.Sun;
            if (normalized == "blue") return AppIcon.Palette;
            return AppIcon.Moon;
        }

        private void SelectTheme(string name)
        {
            string wanted = NormalizeTheme(name);
            if (ThemeManager.CurrentName == wanted) return;
            ThemeManager.SetTheme(wanted);
            Invalidate();
            EventHandler handler = ThemeChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void ShowMenu()
        {
            List<PopupMenuItem> items = new List<PopupMenuItem>();
            for (int i = 0; i < ThemeKeys.Length; i++)
            {
                string key = ThemeKeys[i];
                PopupMenuItem item = new PopupMenuItem();
                item.Text = ThemeLabels[i];
                item.Icon = ThemeIcon(key);
                item.IsSelected = ThemeManager.CurrentName == key;
                item.Action = delegate { SelectTheme(key); };
                items.Add(item);
            }

            int logicalWidth = Math.Max(140, (int)Math.Round(Width / Ui.Scale));
            MenuPopup menu = new MenuPopup(items, logicalWidth);
            menu.ShowFor(this);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            bool open = _pressed && Enabled && ClientRectangle.Contains(e.Location);
            _pressed = false;
            Invalidate();
            if (!open) return;
            int since = unchecked(Environment.TickCount - MenuPopup.LastClosedTick);
            if (since >= 0 && since < 220) return;
            ShowMenu();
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

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Enter || keyData == Keys.Space || keyData == Keys.F4) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.F4)
            {
                e.Handled = true;
                ShowMenu();
            }
            else if (e.KeyCode == Keys.Up)
            {
                e.Handled = true;
                SelectAdjacentTheme(-1);
            }
            else if (e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                SelectAdjacentTheme(1);
            }
        }

        private void SelectAdjacentTheme(int direction)
        {
            string current = ThemeManager.CurrentName;
            int index = 1;
            for (int i = 0; i < ThemeKeys.Length; i++)
            {
                if (ThemeKeys[i] == current)
                {
                    index = i;
                    break;
                }
            }
            index = (index + direction + ThemeKeys.Length) % ThemeKeys.Length;
            SelectTheme(ThemeKeys[index]);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF outer = new RectangleF(Ui.Sf(1f), Ui.Sf(1f), Width - Ui.Sf(2f), Height - Ui.Sf(2f));
            Color fill = !Enabled ? p.SurfaceAlt : (_pressed ? p.SurfaceAlt : (_hover ? p.ButtonHover : p.Button));
            Color border = _pressed ? p.BorderStrong : p.Border;
            Color foreground = Enabled ? p.Text : p.TextMuted;
            Ui.DrawRounded(g, outer, Ui.Sf(10f), fill, border, Ui.Sf(1f));
            if (Focused && Enabled)
            {
                using (Pen pen = new Pen(p.Accent, Ui.Sf(1.6f)))
                {
                    g.DrawPath(pen, Ui.RoundedRect(new RectangleF(Ui.Sf(2.5f), Ui.Sf(2.5f), Width - Ui.Sf(5f), Height - Ui.Sf(5f)), Ui.Sf(8f)));
                }
            }

            string currentName = ThemeManager.CurrentName;
            string label = ThemeLabel(currentName);
            AppIcon icon = ThemeIcon(currentName);
            float iconSize = Ui.Sf(16f);
            float left = Ui.Sf(12f);
            AppIcons.Draw(g, icon, new RectangleF(left, (Height - iconSize) / 2f, iconSize, iconSize),
                Enabled ? p.Accent : p.TextMuted, 1.9f);

            float chevron = Ui.Sf(14f);
            float chevronRight = Width - Ui.Sf(11f);
            AppIcons.Draw(g, AppIcon.ChevronDown,
                new RectangleF(chevronRight - chevron, (Height - chevron) / 2f, chevron, chevron),
                Enabled ? p.TextSecondary : p.TextMuted, 1.9f);

            float textLeft = left + iconSize + Ui.Sf(8f);
            float textRight = Math.Max(textLeft, chevronRight - chevron - Ui.Sf(4f));
            Ui.DrawText(g, label, Ui.BodyStrong, foreground,
                new RectangleF(textLeft, 0f, textRight - textLeft, Height), StringAlignment.Near, StringAlignment.Center, true);
        }
    }

    public sealed class PaneModeComboBox : Control, IThemed
    {
        private static readonly string[] Modes = new string[] { PaneModes.Local, PaneModes.Both, PaneModes.Remote };
        private bool _hover;
        private bool _pressed;
        private string _paneMode = PaneModes.Both;

        public event EventHandler PaneModeChanged;

        public PaneModeComboBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Height = Ui.S(46);
            Width = Ui.S(150);
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.ComboBox;
            AccessibleName = "Pane layout";
            BackColor = ThemeManager.Current.Window;
            UpdateAccessibleDescription();
        }

        public string PaneMode
        {
            get { return _paneMode; }
        }

        public void SetPaneMode(string mode)
        {
            string normalized = PaneModes.Normalize(mode);
            if (_paneMode == normalized) return;
            _paneMode = normalized;
            UpdateAccessibleDescription();
            Invalidate();
        }

        public void ApplyTheme()
        {
            UpdateAccessibleDescription();
            Invalidate();
        }

        private void UpdateAccessibleDescription()
        {
            AccessibleDescription = "Pane layout. Current: " + PaneModes.DisplayName(_paneMode) +
                ". Choose Local, Both, or Remote.";
        }

        private static AppIcon ModeIcon(string mode)
        {
            string normalized = PaneModes.Normalize(mode);
            if (normalized == PaneModes.Local) return AppIcon.Folder;
            if (normalized == PaneModes.Remote) return AppIcon.Monitor;
            return AppIcon.Layout;
        }

        private PopupMenuItem MakeMenuItem(string mode)
        {
            PopupMenuItem item = new PopupMenuItem();
            item.Text = PaneModes.DisplayName(mode);
            item.Icon = ModeIcon(mode);
            item.IsSelected = _paneMode == mode;
            item.Action = delegate { SelectMode(mode); };
            return item;
        }

        private void SelectMode(string mode)
        {
            string normalized = PaneModes.Normalize(mode);
            if (_paneMode == normalized) return;
            _paneMode = normalized;
            UpdateAccessibleDescription();
            Invalidate();
            EventHandler handler = PaneModeChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void ShowMenu()
        {
            List<PopupMenuItem> items = new List<PopupMenuItem>();
            for (int i = 0; i < Modes.Length; i++) items.Add(MakeMenuItem(Modes[i]));
            int logicalWidth = Math.Max(150, (int)Math.Round(Width / Ui.Scale));
            MenuPopup menu = new MenuPopup(items, logicalWidth);
            menu.ShowFor(this);
        }

        private void SelectAdjacent(int direction)
        {
            int index = 1;
            for (int i = 0; i < Modes.Length; i++)
            {
                if (Modes[i] == _paneMode)
                {
                    index = i;
                    break;
                }
            }
            index = (index + direction + Modes.Length) % Modes.Length;
            SelectMode(Modes[index]);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            bool open = _pressed && Enabled && ClientRectangle.Contains(e.Location);
            _pressed = false;
            Invalidate();
            if (!open) return;
            int since = unchecked(Environment.TickCount - MenuPopup.LastClosedTick);
            if (since >= 0 && since < 220) return;
            ShowMenu();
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

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Enter || keyData == Keys.Space || keyData == Keys.F4) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.F4)
            {
                e.Handled = true;
                ShowMenu();
            }
            else if (e.KeyCode == Keys.Up)
            {
                e.Handled = true;
                SelectAdjacent(-1);
            }
            else if (e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                SelectAdjacent(1);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF outer = new RectangleF(Ui.Sf(1f), Ui.Sf(1f), Width - Ui.Sf(2f), Height - Ui.Sf(2f));
            Color fill = !Enabled ? p.SurfaceAlt : (_pressed ? p.SurfaceAlt : (_hover ? p.ButtonHover : p.Button));
            Color border = _pressed ? p.BorderStrong : p.Border;
            Color foreground = Enabled ? p.Text : p.TextMuted;
            Ui.DrawRounded(g, outer, Ui.Sf(10f), fill, border, Ui.Sf(1f));
            if (Focused && Enabled)
            {
                using (Pen pen = new Pen(p.Accent, Ui.Sf(1.6f)))
                {
                    g.DrawPath(pen, Ui.RoundedRect(new RectangleF(Ui.Sf(2.5f), Ui.Sf(2.5f), Width - Ui.Sf(5f), Height - Ui.Sf(5f)), Ui.Sf(8f)));
                }
            }

            float chevron = Ui.Sf(14f);
            float chevronRight = Width - Ui.Sf(11f);
            AppIcons.Draw(g, AppIcon.ChevronDown,
                new RectangleF(chevronRight - chevron, (Height - chevron) / 2f, chevron, chevron),
                Enabled ? p.TextSecondary : p.TextMuted, 1.9f);

            float left = Ui.Sf(12f);
            float textRight = Math.Max(left, chevronRight - chevron - Ui.Sf(4f));
            float prefixWidth = Math.Min(Ui.MeasureTextWidth("Panes", Ui.Small), Math.Max(0f, textRight - left));
            Ui.DrawText(g, "Panes", Ui.Small, Enabled ? p.TextSecondary : p.TextMuted,
                new RectangleF(left, 0f, prefixWidth + Ui.Sf(4f), Height), StringAlignment.Near, StringAlignment.Center, true);
            float valueLeft = left + prefixWidth + Ui.Sf(6f);
            Ui.DrawText(g, PaneModes.DisplayName(_paneMode), Ui.BodyStrong, foreground,
                new RectangleF(valueLeft, 0f, Math.Max(0f, textRight - valueLeft), Height), StringAlignment.Near, StringAlignment.Center, true);
        }
    }

    public sealed class ProgressBarEx : Control, IThemed
    {
        private double _value;
        private bool _marquee;

        public ProgressBarEx()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            Height = Ui.S(12);
            BackColor = ThemeManager.Current.Window;
            TabStop = false;
        }

        public double Value
        {
            get { return _value; }
            set
            {
                double next = value;
                if (next < 0) next = 0;
                if (next > 1) next = 1;
                if (Math.Abs(_value - next) < 0.0005) return;
                _value = next;
                Invalidate();
            }
        }

        public bool Marquee
        {
            get { return _marquee; }
            set
            {
                if (_marquee == value) return;
                _marquee = value;
                Invalidate();
            }
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        public void Animate()
        {
            if (_marquee) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF track = new RectangleF(Ui.Sf(1f), Ui.Sf(1f), Width - Ui.Sf(2f), Height - Ui.Sf(2f));
            float radius = track.Height / 2f;
            Ui.FillRounded(g, track, radius, p.Track);
            if (_marquee)
            {
                float segment = track.Width * 0.34f;
                float travel = track.Width + segment;
                float phase = (Environment.TickCount % 1500) / 1500f;
                float x = track.X - segment + travel * phase;
                Region oldClip = g.Clip;
                using (Region clip = new Region(Ui.RoundedRect(track, radius)))
                {
                    g.Clip = clip;
                    Ui.FillRounded(g, new RectangleF(x, track.Y, segment, track.Height), radius, p.Accent);
                }
                g.Clip = oldClip;
            }
            else
            {
                double value = _value;
                if (value > 0.001)
                {
                    float fillWidth = (float)(track.Width * value);
                    if (fillWidth < track.Height) fillWidth = Math.Min(track.Width, track.Height);
                    Ui.FillRounded(g, new RectangleF(track.X, track.Y, fillWidth, track.Height), radius, p.Accent);
                }
            }
        }
    }
}
