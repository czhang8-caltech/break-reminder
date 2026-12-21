using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BreakReminder
{
    internal sealed class OverlayForm : Form
    {
        private static readonly Color Background = Color.FromArgb(16, 31, 37);
        private static readonly Color Foreground = Color.FromArgb(235, 248, 243);
        private static readonly Color Muted = Color.FromArgb(170, 202, 192);
        private static readonly Color Accent = Color.FromArgb(158, 234, 202);
        private readonly bool activate;
        private readonly Action finish;
        private readonly Label title;
        private readonly Label clock;
        private readonly Label instructions;
        private readonly Label shortcut;
        private readonly Panel track;
        private readonly Panel progress;
        private readonly Button later;
        private readonly Button done;
        private Font[] fonts;
        private float scale;
        private double fraction = 1;

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr window);

        public OverlayForm(Rectangle bounds, bool activate, Action snooze, Action finish)
        {
            this.activate = activate;
            this.finish = finish;
            SuspendLayout();
            Text = "起身休息";
            BackColor = Background;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;

            title = MakeLabel("起身休息", Accent, "休息提醒");
            clock = MakeLabel("", Foreground, "休息剩余时间");
            instructions = MakeLabel("站起来走动一下\n看向远处，保持 20 秒\n喝几口水", Foreground, null);
            shortcut = MakeLabel("Esc 提前结束", Muted, null);
            track = new Panel { BackColor = Color.FromArgb(46, 71, 74) };
            progress = new Panel { BackColor = Accent };
            track.Controls.Add(progress);
            later = MakeButton("稍后 5 分钟", false, snooze);
            done = MakeButton("结束休息", true, finish);
            Controls.AddRange(new Control[] { title, clock, track, instructions, later, done, shortcut });
            Bounds = bounds;
            ResumeLayout(false);
            Arrange();
        }

        protected override bool ShowWithoutActivation { get { return !activate; } }

        private static Label MakeLabel(string content, Color color, string description)
        {
            return new Label
            {
                Text = content, ForeColor = color, TextAlign = ContentAlignment.MiddleCenter,
                AccessibleName = description, AutoSize = false, UseMnemonic = false
            };
        }

        private static Button MakeButton(string caption, bool filled, Action click)
        {
            var button = new Button
            {
                Text = caption, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                ForeColor = filled ? Background : Foreground,
                BackColor = filled ? Accent : Background
            };
            button.FlatAppearance.BorderColor = filled ? Accent : Muted;
            button.FlatAppearance.MouseOverBackColor = filled ? Color.FromArgb(185, 246, 221) : Color.FromArgb(37, 63, 65);
            button.UseVisualStyleBackColor = false;
            button.Click += delegate { click(); };
            return button;
        }

        public void UpdateTime(double seconds, int totalSeconds)
        {
            var time = TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling(seconds)));
            string countdown = time.ToString(@"mm\:ss");
            if (clock.Text != countdown)
                clock.Text = countdown;
            fraction = Math.Max(0, Math.Min(1, seconds / totalSeconds));
            UpdateProgress();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Arrange();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Arrange();
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            const int DpiChanged = 0x02E0;
            if (message.Msg == DpiChanged)
                Arrange();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData != Keys.Escape)
                return base.ProcessCmdKey(ref message, keyData);
            finish();
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                BeginInvoke(finish);
            }
        }

        private void Arrange()
        {
            if (title == null || ClientSize.Width == 0 || ClientSize.Height == 0)
                return;
            uint dpi = 96;
            if (IsHandleCreated)
            {
                try { dpi = GetDpiForWindow(Handle); }
                catch (EntryPointNotFoundException) { }
            }
            float ideal = dpi > 0 ? dpi / 96f : 1;
            float nextScale = Math.Min(ideal, Math.Min(ClientSize.Width / 480f, ClientSize.Height / 544f));
            if (fonts == null || Math.Abs(nextScale - scale) > .01f)
                AssignFonts(nextScale);

            int center = ClientSize.Width / 2;
            int top = (ClientSize.Height - ScaleValue(500)) / 2;
            Center(title, center, top, 450, 55);
            Center(clock, center, top + ScaleValue(52), 450, 122);
            Center(track, center, top + ScaleValue(188), 252, 4);
            Center(instructions, center, top + ScaleValue(226), 450, 122);
            Center(later, center - ScaleValue(90), top + ScaleValue(381), 160, 50);
            Center(done, center + ScaleValue(90), top + ScaleValue(381), 160, 50);
            Center(shortcut, center, top + ScaleValue(444), 280, 32);
            UpdateProgress();
        }

        private void AssignFonts(float nextScale)
        {
            scale = nextScale;
            var previous = fonts;
            fonts = new[]
            {
                new Font("Microsoft YaHei UI", 31 * scale, FontStyle.Regular, GraphicsUnit.Pixel),
                new Font("Segoe UI Light", 112 * scale, FontStyle.Regular, GraphicsUnit.Pixel),
                new Font("Microsoft YaHei UI", 21 * scale, FontStyle.Regular, GraphicsUnit.Pixel),
                new Font("Microsoft YaHei UI", 16 * scale, FontStyle.Regular, GraphicsUnit.Pixel),
                new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel)
            };
            title.Font = fonts[0];
            clock.Font = fonts[1];
            instructions.Font = fonts[2];
            later.Font = done.Font = fonts[3];
            shortcut.Font = fonts[4];
            DisposeFonts(previous);
        }

        private void Center(Control control, int center, int top, int width, int height)
        {
            int pixels = ScaleValue(width);
            control.SetBounds(center - pixels / 2, top, pixels, ScaleValue(height));
        }

        private int ScaleValue(int value) { return (int)Math.Round(value * scale); }

        private void UpdateProgress()
        {
            progress.SetBounds(0, 0, (int)Math.Round(fraction * track.Width), track.Height);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                DisposeFonts(fonts);
                fonts = null;
            }
        }

        private static void DisposeFonts(Font[] ownedFonts)
        {
            if (ownedFonts != null)
                foreach (var font in ownedFonts)
                    font.Dispose();
        }
    }
}
