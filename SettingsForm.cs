using System.Drawing;
using System.Windows.Forms;

namespace BreakReminder
{
    internal sealed class SettingsForm : Form
    {
        private readonly NumericUpDown work;
        private readonly NumericUpDown rest;
        private readonly NumericUpDown idle;
        private readonly CheckBox pauseForDevices;
        private readonly CheckBox startup;

        public SettingsForm(Preferences preferences, bool startsAtLogin)
        {
            Text = "起身休息 · 设置";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(450, 345);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(22, 14, 22, 12),
                ColumnCount = 3, RowCount = 8
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int row = 0; row < 7; row++)
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            work = AddMinutes(layout, "工作间隔", 0, preferences.WorkMinutes, Preferences.MaxWorkMinutes);
            rest = AddMinutes(layout, "休息时长", 1, preferences.RestMinutes, Preferences.MaxRestMinutes);
            idle = AddMinutes(layout, "键鼠无操作时暂停", 2, preferences.IdleMinutes, Preferences.MaxIdleMinutes, 0);
            pauseForDevices = new CheckBox
            {
                AutoSize = true, Text = "摄像头或麦克风使用时自动暂停",
                Checked = preferences.PauseForDevices, Margin = new Padding(3, 12, 3, 0)
            };
            startup = new CheckBox
            {
                AutoSize = true, Text = "登录 Windows 后启动",
                Checked = startsAtLogin, Margin = new Padding(3, 10, 3, 4)
            };
            AddWide(layout, MakeHint("填 0 可关闭。检测到输入后继续工作计时。", 3), 3);
            AddWide(layout, pauseForDevices, 4);
            AddWide(layout, MakeHint("设备空闲后继续计时。仅收听的会议请用托盘暂停。", 22), 5);
            AddWide(layout, startup, 6);

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom,
                AutoSize = true, WrapContents = false
            };
            var save = new Button { Text = "保存", DialogResult = DialogResult.OK, AutoSize = true };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, AutoSize = true };
            buttons.Controls.Add(save);
            buttons.Controls.Add(cancel);
            AddWide(layout, buttons, 7);
            AcceptButton = save;
            CancelButton = cancel;
            Controls.Add(layout);
        }

        public Preferences GetPreferences()
        {
            return new Preferences
            {
                WorkMinutes = (int)work.Value, RestMinutes = (int)rest.Value, IdleMinutes = (int)idle.Value,
                PauseForDevices = pauseForDevices.Checked
            };
        }

        public bool StartsAtLogin { get { return startup.Checked; } }

        private static Label MakeHint(string text, int leftMargin)
        {
            return new Label
            {
                Text = text, AutoSize = true, ForeColor = SystemColors.GrayText,
                Margin = new Padding(leftMargin, 4, 3, 0)
            };
        }

        private static NumericUpDown AddMinutes(TableLayoutPanel layout, string label, int row, int value, int max,
            int min = 1)
        {
            var number = new NumericUpDown
            {
                Minimum = min, Maximum = max, Value = value, Width = 72,
                AccessibleName = label, Margin = new Padding(3, 6, 3, 6)
            };
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            layout.Controls.Add(number, 1, row);
            layout.Controls.Add(new Label { Text = "分钟", AutoSize = true, Anchor = AnchorStyles.Left }, 2, row);
            return number;
        }

        private static void AddWide(TableLayoutPanel layout, Control control, int row)
        {
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 3);
        }
    }
}
