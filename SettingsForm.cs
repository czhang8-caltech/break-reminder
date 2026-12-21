using System;
using System.Drawing;
using System.Windows.Forms;

namespace BreakReminder
{
    internal sealed class SettingsForm : Form
    {
        private readonly NumericUpDown work;
        private bool loaded;
        private readonly NumericUpDown rest;
        private readonly NumericUpDown idle;
        private readonly CheckBox startup;
        private readonly NumericUpDown emergency;
        private readonly ComboBox challenge;
        private readonly CheckBox trackActivity;
        private readonly NumericUpDown cup;
        private readonly NumericUpDown waterGoal;
        private readonly NumericUpDown standingGoal;
        private static readonly ChallengeMode[] ChallengeModes = { ChallengeMode.Mixed, ChallengeMode.Digits,
            ChallengeMode.Quiz, ChallengeMode.Vocabulary, ChallengeMode.Poetry };

        public SettingsForm(Preferences preferences, bool startsAtLogin)
        {
            SuspendLayout();
            Text = "起身休息 · 设置";
            StartPosition = FormStartPosition.Manual;
            Location = Screen.FromPoint(Cursor.Position).WorkingArea.Location;
            FormBorderStyle = FormBorderStyle.Sizable;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(458, 288);
            var layout = MakeLayout(7);

            work = AddMinutes(layout, "工作间隔", 0, preferences.WorkMinutes, Preferences.MaxWorkMinutes);
            rest = AddMinutes(layout, "休息时长", 1, preferences.RestMinutes, Preferences.MaxRestMinutes);
            idle = AddMinutes(layout, "键鼠无操作时暂停", 2, preferences.IdleMinutes, Preferences.MaxIdleMinutes, 0);
            var meetingProtection = new Label
            {
                AutoSize = true, Text = "会议保护始终开启",
                Margin = new Padding(3, 5, 3, 0)
            };
            startup = new CheckBox
            {
                AutoSize = true, Text = "登录 Windows 后启动",
                Checked = startsAtLogin, Margin = new Padding(3, 5, 3, 2)
            };
            AddWide(layout, MakeHint("填 0 可关闭。检测到输入后继续工作计时。", 3), 3);
            AddWide(layout, meetingProtection, 4);
            AddWide(layout, MakeHint("设备在用或状态不明时暂缓提醒。纯旁听可手动暂停。", 3), 5);
            AddWide(layout, startup, 6);

            var extras = MakeLayout(7);
            emergency = AddMinutes(extras, "每日 Esc 紧急退出额度", 0, preferences.EmergencyDailyLimit,
                Preferences.MaxEmergencyDailyLimit, 0, "次");
            AddWide(extras, MakeHint("本地午夜刷新。设为 0 时关闭紧急退出。", 3), 1);
            challenge = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, AccessibleName = "挑战类型",
                Anchor = AnchorStyles.Left, Margin = Padding.Empty
            };
            challenge.Items.AddRange(new object[] { "随机混合", "随机数字", "趣味问答", "英语单词", "古诗闪记" });
            challenge.SelectedIndex = System.Array.IndexOf(ChallengeModes, preferences.Challenge);
            if (challenge.SelectedIndex < 0)
                challenge.SelectedIndex = 0;
            extras.Controls.Add(MakeFieldLabel("挑战类型"), 0, 2);
            extras.Controls.Add(challenge, 1, 2);
            extras.SetColumnSpan(challenge, 2);

            trackActivity = new CheckBox
            {
                AutoSize = true, Text = "在本机保存活动时长和休息记录",
                Checked = preferences.TrackActivity, Margin = new Padding(3, 5, 3, 1)
            };
            AddWide(extras, trackActivity, 3);
            AddWide(extras, MakeHint("你可以选择填写活动、饮水和运动。", 22), 4);
            cup = AddMinutes(extras, "常用杯子容量", 5, preferences.CupMilliliters,
                Preferences.MaxCupMilliliters, 0, "毫升");
            cup.Enabled = trackActivity.Checked;
            trackActivity.CheckedChanged += delegate { cup.Enabled = trackActivity.Checked; };
            AddWide(extras, MakeHint("还没量杯子时填 0，先按杯记录。", 3), 6);

            var goals = MakeLayout(4);
            waterGoal = AddMinutes(goals, "每日饮水目标", 0, preferences.WaterGoalCups,
                Preferences.MaxWaterGoalCups, 0, "杯");
            AddWide(goals, MakeHint("填 0 只统计杯数。毫升按常用杯容量换算。", 3), 1);
            standingGoal = AddMinutes(goals, "每日站立办公目标", 2, preferences.StandingGoal,
                Preferences.MaxStandingGoal, 0, "段");
            AddWide(goals, MakeHint("填 0 关闭。每坐完两段会提示下一段站立。", 3), 3);

            var tabs = new TabControl { Dock = DockStyle.Fill };
            var timingTab = new TabPage("计时") { AutoScroll = true };
            timingTab.Controls.Add(layout);
            var extrasTab = new TabPage("挑战与记录") { AutoScroll = true };
            extrasTab.Controls.Add(extras);
            var goalsTab = new TabPage("目标") { AutoScroll = true };
            goalsTab.Controls.Add(goals);
            tabs.TabPages.Add(timingTab);
            tabs.TabPages.Add(extrasTab);
            tabs.TabPages.Add(goalsTab);

            var outer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(8, 4, 8, 4), ColumnCount = 1, RowCount = 2
            };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outer.Controls.Add(tabs, 0, 0);
            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill,
                AutoSize = true, WrapContents = false
            };
            var save = MakeButton("保存", DialogResult.OK);
            var cancel = MakeButton("取消", DialogResult.Cancel);
            buttons.Controls.Add(save);
            buttons.Controls.Add(cancel);
            outer.Controls.Add(buttons, 0, 1);
            AcceptButton = save;
            CancelButton = cancel;
            Controls.Add(outer);
            ReminderTheme.Apply(this, save);
            ResumeLayout(true);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FitToWorkingArea(Screen.FromControl(this).WorkingArea);
            loaded = true;
        }

        protected override void WndProc(ref Message message)
        {
            const int DpiChanged = 0x02E0;
            base.WndProc(ref message);
            if (loaded && message.Msg == DpiChanged)
                FitToWorkingArea(Screen.FromControl(this).WorkingArea, false);
        }

        internal void FitToWorkingArea(Rectangle area, bool center = true)
        {
            float dpiScale = CurrentAutoScaleDimensions.Width / 96f;
            MinimumSize = new Size(Math.Min(area.Width, (int)Math.Ceiling(300 * dpiScale)),
                Math.Min(area.Height, (int)Math.Ceiling(180 * dpiScale)));

            int width = Math.Min(Width, area.Width);
            int height = Math.Min(Height, area.Height);
            int x = center ? area.Left + (area.Width - width) / 2 :
                Math.Max(area.Left, Math.Min(Left, area.Right - width));
            int y = center ? area.Top + (area.Height - height) / 2 :
                Math.Max(area.Top, Math.Min(Top, area.Bottom - height));
            Bounds = new Rectangle(x, y, width, height);
        }

        public Preferences GetPreferences()
        {
            return new Preferences
            {
                WorkMinutes = (int)work.Value, RestMinutes = (int)rest.Value, IdleMinutes = (int)idle.Value,
                EmergencyDailyLimit = (int)emergency.Value,
                Challenge = ChallengeModes[challenge.SelectedIndex],
                TrackActivity = trackActivity.Checked,
                CupMilliliters = (int)cup.Value,
                WaterGoalCups = (int)waterGoal.Value,
                StandingGoal = (int)standingGoal.Value
            };
        }

        public bool StartsAtLogin { get { return startup.Checked; } }

        private static Button MakeButton(string text, DialogResult result)
        {
            return new Button
            {
                Text = text, DialogResult = result, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(3, 0, 3, 0)
            };
        }

        private static TableLayoutPanel MakeLayout(int rows)
        {
            var layout = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(17, 8, 17, 6),
                ColumnCount = 3, RowCount = rows
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int row = 0; row < rows; row++)
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return layout;
        }

        private static Label MakeHint(string text, int leftMargin)
        {
            return new Label
            {
                Text = text, AutoSize = true, ForeColor = SystemColors.GrayText,
                Margin = new Padding(leftMargin, 1, 3, 0)
            };
        }

        private static NumericUpDown AddMinutes(TableLayoutPanel layout, string label, int row, int value, int max,
            int min = 1, string unit = "分钟")
        {
            var number = new NumericUpDown
            {
                Minimum = min, Maximum = max, Value = value, Width = 72,
                AccessibleName = label, Anchor = AnchorStyles.Left, Margin = Padding.Empty
            };
            layout.Controls.Add(MakeFieldLabel(label), 0, row);
            layout.Controls.Add(number, 1, row);
            layout.Controls.Add(new Label { Text = unit, AutoSize = true, Anchor = AnchorStyles.Left,
                Margin = new Padding(7, 0, 3, 0) }, 2, row);
            return number;
        }

        private static Label MakeFieldLabel(string text)
        {
            // Let the label size the row. WinForms can rescale spinner margins more than once at high DPI.
            return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left,
                Margin = new Padding(3, 4, 10, 4) };
        }

        private static void AddWide(TableLayoutPanel layout, Control control, int row)
        {
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 3);
        }
    }
}
