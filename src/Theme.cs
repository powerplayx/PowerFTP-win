using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PowerFTP
{
    public sealed class ThemePalette
    {
        public bool IsDark;
        public Color Window;
        public Color Surface;
        public Color SurfaceAlt;
        public Color Input;
        public Color Border;
        public Color BorderStrong;
        public Color Header;
        public Color Text;
        public Color TextSecondary;
        public Color TextMuted;
        public Color Hidden;
        public Color Accent;
        public Color AccentHover;
        public Color AccentText;
        public Color AccentSoft;
        public Color AccentBorder;
        public Color Button;
        public Color ButtonHover;
        public Color Danger;
        public Color DangerHover;
        public Color DangerSoft;
        public Color DangerText;
        public Color Success;
        public Color SuccessSoft;
        public Color Warning;
        public Color WarningSoft;
        public Color Selection;
        public Color CheckedRow;
        public Color Hover;
        public Color Track;
        public Color MenuHover;
    }

    public interface IThemed
    {
        void ApplyTheme();
    }

    public static class ThemeManager
    {
        public static readonly ThemePalette Dark;
        public static readonly ThemePalette Light;
        public static ThemePalette Current;

        static ThemeManager()
        {
            Dark = new ThemePalette();
            Dark.IsDark = true;
            Dark.Window = ColorTranslator.FromHtml("#0A1120");
            Dark.Surface = ColorTranslator.FromHtml("#101A2D");
            Dark.SurfaceAlt = ColorTranslator.FromHtml("#16233A");
            Dark.Input = ColorTranslator.FromHtml("#0C1628");
            Dark.Border = ColorTranslator.FromHtml("#243550");
            Dark.BorderStrong = ColorTranslator.FromHtml("#334B6C");
            Dark.Header = ColorTranslator.FromHtml("#0F1B2E");
            Dark.Text = ColorTranslator.FromHtml("#EAF2FF");
            Dark.TextSecondary = ColorTranslator.FromHtml("#A0B3CE");
            Dark.TextMuted = ColorTranslator.FromHtml("#7186A4");
            Dark.Hidden = ColorTranslator.FromHtml("#D7C4FF");
            Dark.Accent = ColorTranslator.FromHtml("#22C7B8");
            Dark.AccentHover = ColorTranslator.FromHtml("#3CDDCE");
            Dark.AccentText = ColorTranslator.FromHtml("#03211E");
            Dark.AccentSoft = ColorTranslator.FromHtml("#12343A");
            Dark.AccentBorder = ColorTranslator.FromHtml("#1E5C5E");
            Dark.Button = ColorTranslator.FromHtml("#1A2A43");
            Dark.ButtonHover = ColorTranslator.FromHtml("#233858");
            Dark.Danger = ColorTranslator.FromHtml("#F26D6D");
            Dark.DangerHover = ColorTranslator.FromHtml("#FF8686");
            Dark.DangerSoft = ColorTranslator.FromHtml("#3B1D25");
            Dark.DangerText = ColorTranslator.FromHtml("#FFDCDC");
            Dark.Success = ColorTranslator.FromHtml("#42D99A");
            Dark.SuccessSoft = ColorTranslator.FromHtml("#12362B");
            Dark.Warning = ColorTranslator.FromHtml("#F5B84B");
            Dark.WarningSoft = ColorTranslator.FromHtml("#3B2E14");
            Dark.Selection = ColorTranslator.FromHtml("#173B45");
            Dark.CheckedRow = ColorTranslator.FromHtml("#102C34");
            Dark.Hover = ColorTranslator.FromHtml("#15243A");
            Dark.Track = ColorTranslator.FromHtml("#1B2B43");
            Dark.MenuHover = ColorTranslator.FromHtml("#1B3048");

            Light = new ThemePalette();
            Light.IsDark = false;
            Light.Window = ColorTranslator.FromHtml("#EEF3F9");
            Light.Surface = ColorTranslator.FromHtml("#FFFFFF");
            Light.SurfaceAlt = ColorTranslator.FromHtml("#F1F6FC");
            Light.Input = ColorTranslator.FromHtml("#FAFCFF");
            Light.Border = ColorTranslator.FromHtml("#D8E2EF");
            Light.BorderStrong = ColorTranslator.FromHtml("#B8C8DC");
            Light.Header = ColorTranslator.FromHtml("#F3F8FE");
            Light.Text = ColorTranslator.FromHtml("#102136");
            Light.TextSecondary = ColorTranslator.FromHtml("#53657E");
            Light.TextMuted = ColorTranslator.FromHtml("#8291A6");
            Light.Hidden = ColorTranslator.FromHtml("#6A4CA8");
            Light.Accent = ColorTranslator.FromHtml("#0C8F86");
            Light.AccentHover = ColorTranslator.FromHtml("#0A7B73");
            Light.AccentText = ColorTranslator.FromHtml("#FFFFFF");
            Light.AccentSoft = ColorTranslator.FromHtml("#DCF3F0");
            Light.AccentBorder = ColorTranslator.FromHtml("#9BD9D2");
            Light.Button = ColorTranslator.FromHtml("#E7EFF9");
            Light.ButtonHover = ColorTranslator.FromHtml("#D9E5F3");
            Light.Danger = ColorTranslator.FromHtml("#D04747");
            Light.DangerHover = ColorTranslator.FromHtml("#BC3939");
            Light.DangerSoft = ColorTranslator.FromHtml("#FCE7E7");
            Light.DangerText = ColorTranslator.FromHtml("#8E1F1F");
            Light.Success = ColorTranslator.FromHtml("#128657");
            Light.SuccessSoft = ColorTranslator.FromHtml("#DDF3E8");
            Light.Warning = ColorTranslator.FromHtml("#A96F0A");
            Light.WarningSoft = ColorTranslator.FromHtml("#FBEFD6");
            Light.Selection = ColorTranslator.FromHtml("#DCEBF7");
            Light.CheckedRow = ColorTranslator.FromHtml("#EAF7F5");
            Light.Hover = ColorTranslator.FromHtml("#F0F6FC");
            Light.Track = ColorTranslator.FromHtml("#E3EBF5");
            Light.MenuHover = ColorTranslator.FromHtml("#EDF4FB");

            Current = Dark;
        }

        public static bool IsDark
        {
            get { return Current.IsDark; }
        }

        public static void SetTheme(string name)
        {
            Current = string.Equals(name, "light", StringComparison.OrdinalIgnoreCase) ? Light : Dark;
        }

        public static void Apply(Control root)
        {
            if (root == null) return;
            Form form = root as Form;
            if (form != null) form.BackColor = Current.Window;
            IThemed themed = root as IThemed;
            if (themed != null) themed.ApplyTheme();
            else
            {
                // Plain container panels (for example the main content host) use the
                // window background; custom painted panels implement IThemed themselves.
                Panel panel = root as Panel;
                if (panel != null) panel.BackColor = Current.Window;
            }
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Apply(root.Controls[i]);
            }
            if (root is Form)
            {
                ApplyTitleBar(form);
                root.Invalidate(true);
            }
            else
            {
                root.Invalidate();
            }
        }

        public static void ApplyTitleBar(Form form)
        {
            if (form == null || !form.IsHandleCreated) return;
            try
            {
                int dark = Current.IsDark ? 1 : 0;
                int size = Marshal.SizeOf(typeof(int));
                int result = DwmSetWindowAttribute(form.Handle, 20, ref dark, size);
                if (result != 0) DwmSetWindowAttribute(form.Handle, 19, ref dark, size);
                if (form.Visible)
                {
                    // Windows 10 does not repaint the caption after a theme switch until it
                    // receives a non-client activation change. These messages only redraw the
                    // frame; they do not change which window is active.
                    SendMessage(form.Handle, 0x0086, IntPtr.Zero, IntPtr.Zero);
                    SendMessage(form.Handle, 0x0086, new IntPtr(1), IntPtr.Zero);
                }
            }
            catch
            {
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    }

    public class ThemedForm : Form
    {
        public ThemedForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            Font = Ui.Body;
            BackColor = ThemeManager.Current.Window;
            ForeColor = ThemeManager.Current.Text;
            DoubleBuffered = true;
        }

        public virtual void RefreshTheme()
        {
            ThemeManager.Apply(this);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeManager.ApplyTitleBar(this);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            RefreshTheme();
        }
    }
}
