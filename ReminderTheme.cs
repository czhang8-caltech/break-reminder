using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BreakReminder
{
    internal static class ReminderTheme
    {
        public static readonly Color Background = Color.FromArgb(16, 31, 37);
        public static readonly Color Surface = Color.FromArgb(26, 48, 54);
        public static readonly Color Border = Color.FromArgb(63, 91, 93);
        public static readonly Color Ink = Color.FromArgb(237, 248, 243);
        public static readonly Color Muted = Color.FromArgb(184, 204, 199);
        public static readonly Color Accent = Color.FromArgb(158, 234, 202);

        private static readonly Font Body = new Font("Microsoft YaHei UI", 9.5f);
        private static readonly Font ButtonFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);

        public static void Apply(Form form, params Button[] emphasized)
        {
            if (SystemInformation.HighContrast)
                return;
            form.BackColor = Background;
            form.ForeColor = Ink;
            form.Font = Body;
            form.HandleCreated += delegate { StyleWindowFrame(form.Handle); };
            if (form.IsHandleCreated)
                StyleWindowFrame(form.Handle);

            foreach (Control child in form.Controls)
                StyleControl(child, emphasized);
        }

        private static void StyleControl(Control control, Button[] emphasized)
        {
            var button = control as Button;
            var tab = control as TabControl;
            var tabPage = control as TabPage;
            var list = control as ListView;
            if (button != null)
            {
                bool primary = Array.IndexOf(emphasized, button) >= 0;
                button.FlatStyle = FlatStyle.Flat;
                button.UseVisualStyleBackColor = false;
                button.Font = ButtonFont;
                button.BackColor = primary ? Accent : Surface;
                button.ForeColor = primary ? Background : Ink;
                button.FlatAppearance.BorderColor = primary ? Accent : Border;
                button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(190, 244, 222) :
                    Color.FromArgb(38, 66, 70);
                button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(131, 208, 178) : Border;
                button.Cursor = Cursors.Hand;
            }
            else if (tab != null)
            {
                tab.DrawMode = TabDrawMode.OwnerDrawFixed;
                tab.DrawItem += DrawTab;
            }
            else if (tabPage != null)
            {
                tabPage.UseVisualStyleBackColor = false;
                tabPage.BackColor = Background;
            }
            else if (control is TextBoxBase || control is NumericUpDown || control is ComboBox || list != null)
            {
                control.BackColor = Surface;
                control.ForeColor = Ink;
                var combo = control as ComboBox;
                if (combo != null)
                    combo.FlatStyle = FlatStyle.Flat;
            }
            else if (control.ForeColor == SystemColors.GrayText)
            {
                control.ForeColor = Muted;
            }

            foreach (Control child in control.Controls)
                StyleControl(child, emphasized);
        }

        private static void DrawTab(object sender, DrawItemEventArgs e)
        {
            var tabs = (TabControl)sender;
            bool selected = e.Index == tabs.SelectedIndex;
            using (var background = new SolidBrush(selected ? Surface : Background))
                e.Graphics.FillRectangle(background, e.Bounds);
            TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, tabs.Font, e.Bounds,
                selected ? Ink : Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (selected)
                using (var underline = new Pen(Accent, 2))
                    e.Graphics.DrawLine(underline, e.Bounds.Left + 2, e.Bounds.Bottom - 2,
                        e.Bounds.Right - 3, e.Bounds.Bottom - 2);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        private static void StyleWindowFrame(IntPtr window)
        {
            const int CaptionColor = 35;
            const int TextColor = 36;
            int background = Background.R | Background.G << 8 | Background.B << 16;
            int text = Ink.R | Ink.G << 8 | Ink.B << 16;
            DwmSetWindowAttribute(window, CaptionColor, ref background, sizeof(int));
            DwmSetWindowAttribute(window, TextColor, ref text, sizeof(int));
        }
    }
}
