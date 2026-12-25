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
        private readonly bool hasRecord;
        private readonly Action snooze;
        private readonly Action emergencyExit;
        private readonly Label title;
        private readonly Label clock;
        private readonly Label instructions;
        private readonly string restInstructions;
        private readonly Label preview;
        private readonly Label deferrals;
        private readonly Label quizSummary;
        private readonly Panel track;
        private readonly Panel progress;
        private readonly Button later;
        private readonly Button challenge;
        private readonly Button record;
        private readonly LinkLabel emergency;
        private readonly LinkLabel standing;
        private Font[] fonts;
        private float scale;
        private double fraction = 1;
        private bool showLater;
        private bool showStanding;
        private bool emphasizeRecord;

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr window);

        public OverlayForm(Rectangle bounds, bool activate, Action snooze, Action beginChallenge,
            Action emergencyClose, Action recordActivity = null, Action planStanding = null)
        {
            this.activate = activate;
            hasRecord = recordActivity != null;
            this.snooze = snooze;
            emergencyExit = emergencyClose;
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
            title.Name = "RestOverlayTitle";
            clock = MakeLabel("", Foreground, "休息剩余时间");
            restInstructions = "站起来走动一下\n看向远处，保持 20 秒\n喝几口水" +
                (hasRecord ? "\n结束后可从托盘记录运动和饮水" : "");
            instructions = MakeLabel(restInstructions, Foreground, null);
            instructions.Name = "RestInstructions";
            preview = MakeLabel("", Foreground, "休息挑战");
            preview.BackColor = Color.FromArgb(26, 48, 54);
            preview.Padding = new Padding(6, 0, 6, 0);
            deferrals = MakeLabel("", Muted, null);
            quizSummary = MakeLabel("", Muted, null);
            track = new Panel { BackColor = Color.FromArgb(46, 71, 74) };
            progress = new Panel { BackColor = Accent };
            track.Controls.Add(progress);
            later = MakeButton("稍后 5 分钟", false, snooze);
            later.Name = "PostponeRest";
            later.Visible = false;
            later.AccessibleDescription = "完成挑战及必填记录，且仍有普通推迟额度时可用";
            challenge = MakeButton("开始挑战", true, beginChallenge);
            record = MakeButton("记录刚才的工作", false, recordActivity ?? delegate { });
            record.Name = "RecordWork";
            record.Visible = hasRecord;
            emergency = new LinkLabel
            {
                TextAlign = ContentAlignment.MiddleCenter,
                LinkColor = Muted, ActiveLinkColor = Foreground, VisitedLinkColor = Muted,
                AutoSize = false, UseMnemonic = false
            };
            emergency.LinkClicked += delegate { emergencyClose(); };
            standing = new LinkLabel
            {
                Name = "PlanStanding", TextAlign = ContentAlignment.MiddleCenter, LinkColor = Accent,
                ActiveLinkColor = Foreground, VisitedLinkColor = Accent,
                AutoSize = false, UseMnemonic = false, Visible = false
            };
            if (planStanding != null)
                standing.LinkClicked += delegate { planStanding(); };
            Controls.AddRange(new Control[] { title, clock, track, instructions, preview, challenge, later, record,
                deferrals, quizSummary, emergency, standing });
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
                UseVisualStyleBackColor = false
            };
            SetButtonEmphasis(button, filled);
            button.Click += delegate { click(); };
            return button;
        }

        private static void SetButtonEmphasis(Button button, bool filled)
        {
            button.ForeColor = filled ? Background : Foreground;
            button.BackColor = filled ? Accent : Background;
            button.FlatAppearance.BorderColor = filled ? Accent : Muted;
            button.FlatAppearance.MouseOverBackColor = filled ? Color.FromArgb(185, 246, 221) : Color.FromArgb(37, 63, 65);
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

        public void UpdateStanding(bool suggest, bool planned)
        {
            bool visible = suggest || planned;
            SetText(standing, planned ? "已安排下一段站立办公 · 点击取消" : "坐完了两段 · 点击安排下一段站立办公");
            if (showStanding == visible)
                return;
            showStanding = visible;
            standing.Visible = visible;
            Arrange();
        }

        public void UpdateActions(string previewText, bool completed, int ordinaryRemaining, int emergencyRemaining,
            bool answering = false, string quiz = "", bool workNotePending = false, bool restElapsed = false)
        {
            bool needsWorkNote = hasRecord && workNotePending;
            bool waitingForNote = needsWorkNote && restElapsed;
            SetText(title, waitingForNote ? "休息时间已到" : "起身休息");
            SetText(instructions, waitingForNote ? "保存刚才的工作简记，即可返回桌面" : restInstructions);
            SetText(record, waitingForNote ? "记录后返回桌面" : "记录刚才的工作");
            if (emphasizeRecord != needsWorkNote)
            {
                emphasizeRecord = needsWorkNote;
                SetButtonEmphasis(record, emphasizeRecord);
                SetButtonEmphasis(challenge, !emphasizeRecord);
            }
            SetText(preview, answering ? "正在作答…" : previewText);
            SetText(challenge, completed ? "再来一题" : "开始挑战");
            challenge.Enabled = !answering;
            bool canPostpone = !needsWorkNote && DeferralPolicy.CanUse(completed, ordinaryRemaining);
            if (showLater != canPostpone)
            {
                showLater = canPostpone;
                later.Visible = showLater;
                Arrange();
            }
            later.Enabled = canPostpone && !answering;
            if (needsWorkNote)
                SetText(deferrals, waitingForNote ? "用一句话写下刚才做了什么" : "本轮工作简记必填");
            else
                SetText(deferrals, ordinaryRemaining > 0
                    ? "普通推迟剩余 " + ordinaryRemaining + " 次 · " + (completed ? "可以继续休息或推迟" : "完成挑战后可用")
                    : "本轮普通推迟已用完 · 倒计时结束后自动恢复");
            SetText(quizSummary, quiz);
            SetText(emergency, emergencyRemaining > 0
                ? "Esc 紧急退出 · 今日剩余 " + emergencyRemaining + " 次"
                : "今日紧急退出额度已用完");
            emergency.Enabled = emergencyRemaining > 0;
        }

        private static void SetText(Control control, string text)
        {
            if (control.Text != text)
                control.Text = text;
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
            emergencyExit();
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                BeginInvoke(snooze);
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
            int standingHeight = showStanding ? 39 : 0;
            float nextScale = Math.Min(ideal, Math.Min(ClientSize.Width / 580f, ClientSize.Height / (654f + standingHeight)));
            if (fonts == null || Math.Abs(nextScale - scale) > .01f)
                AssignFonts(nextScale);

            int center = ClientSize.Width / 2;
            int top = (ClientSize.Height - ScaleValue(615 + standingHeight)) / 2;
            Center(title, center, top, 450, 55);
            Center(clock, center, top + ScaleValue(52), 450, 122);
            Center(track, center, top + ScaleValue(188), 252, 4);
            Center(instructions, center, top + ScaleValue(205), 470, 124);
            Center(standing, center, top + ScaleValue(329), 508, 34);
            int afterStanding = top + ScaleValue(standingHeight);
            Center(preview, center, afterStanding + ScaleValue(335), 508, 72);
            int buttonCount = 1 + (showLater ? 1 : 0) + (hasRecord ? 1 : 0);
            int first = center - ScaleValue(86 * (buttonCount - 1));
            Center(challenge, first, afterStanding + ScaleValue(432), 158, 48);
            Center(later, first + ScaleValue(172), afterStanding + ScaleValue(432), 158, 48);
            Center(record, first + ScaleValue(showLater ? 344 : 172), afterStanding + ScaleValue(432), 158, 48);
            Center(deferrals, center, afterStanding + ScaleValue(493), 508, 27);
            Center(quizSummary, center, afterStanding + ScaleValue(526), 508, 26);
            Center(emergency, center, afterStanding + ScaleValue(564), 480, 32);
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
                new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel),
                new Font("Microsoft YaHei UI", 17 * scale, FontStyle.Regular, GraphicsUnit.Pixel)
            };
            title.Font = fonts[0];
            clock.Font = fonts[1];
            instructions.Font = fonts[2];
            challenge.Font = later.Font = record.Font = fonts[3];
            deferrals.Font = quizSummary.Font = emergency.Font = fonts[4];
            preview.Font = standing.Font = fonts[5];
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
