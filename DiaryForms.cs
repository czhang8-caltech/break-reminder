using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Windows.Forms;

namespace BreakReminder
{
    internal static class DiaryWindow
    {
        public static string MovementLabel(Movement movement)
        {
            switch (movement)
            {
                case Movement.None: return "没做";
                case Movement.Walk: return "走动";
                case Movement.Stretch: return "拉伸";
                case Movement.WalkAndStretch: return "走动和拉伸";
                case Movement.Other: return "其他";
                default: return "未记录";
            }
        }

        public static Size ScaleContentMinimum(Form form, int width, int height)
        {
            SizeF dpi = form.CurrentAutoScaleDimensions;
            return new Size((int)Math.Ceiling(width * dpi.Width / 96f), (int)Math.Ceiling(height * dpi.Height / 96f));
        }

        public static void FitToWorkingArea(Form form, Rectangle workArea)
        {
            form.MinimumSize = new Size(Math.Min(form.MinimumSize.Width, workArea.Width),
                Math.Min(form.MinimumSize.Height, workArea.Height));
            int width = Math.Min(form.Width, workArea.Width);
            int height = Math.Min(form.Height, workArea.Height);
            form.Bounds = new Rectangle(Math.Max(workArea.Left, Math.Min(form.Left, workArea.Right - width)),
                Math.Max(workArea.Top, Math.Min(form.Top, workArea.Bottom - height)), width, height);
        }
    }

    internal enum ActivityEditorMode { WorkOnly, RestOnly, Combined }

    internal sealed class ActivityEditor : Form
    {
        private readonly ActivityEntry draft;
        private readonly int defaultCupMilliliters;
        private readonly bool requireWorkNote;
        private readonly ComboBox category;
        private readonly TextBox note;
        private const int WaterUnrecorded = 0;
        private const int WaterNone = 1;
        private const int WaterDrank = 2;
        private readonly ComboBox waterStatus;
        private readonly NumericUpDown waterAmount;
        private readonly ComboBox waterUnit;
        private readonly Label cupHint;
        private readonly RadioButton[] movementChoices;
        private readonly TextBox movementMinutes;
        private readonly TextBox movementNote;
        private readonly Label validation;

        public ActivityEntry Result { get; private set; }
        public Func<bool> EmergencyExit { get; set; }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData != Keys.Escape || EmergencyExit == null)
                return base.ProcessCmdKey(ref message, keyData);
            if (!EmergencyExit())
            {
                validation.Text = "今日紧急退出额度已用完";
                validation.Visible = true;
            }
            return true;
        }

        public ActivityEditor(ActivityEntry draft, int defaultCupMilliliters)
            : this(draft, defaultCupMilliliters, ActivityEditorMode.Combined)
        {
        }

        public ActivityEditor(ActivityEntry draft, int defaultCupMilliliters, ActivityEditorMode mode,
            IEnumerable<string> categories = null, bool requireWorkNote = false)
        {
            this.draft = draft.Copy();
            this.defaultCupMilliliters = defaultCupMilliliters;
            this.requireWorkNote = requireWorkNote && mode == ActivityEditorMode.WorkOnly;
            SuspendLayout();
            string titleText = mode == ActivityEditorMode.WorkOnly ? "刚才做了什么" :
                mode == ActivityEditorMode.RestOnly ? "刚才怎么休息的" : "补记工作与休息";
            Text = "起身休息 · " + titleText;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(480, mode == ActivityEditorMode.WorkOnly ? 245 :
                mode == ActivityEditorMode.RestOnly ? 442 : 545);
            MinimumSize = new Size(430, 230);

            var body = new Panel
            {
                Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMargin = new Size(0, 8), TabIndex = 0
            };

            var layout = new TableLayoutPanel
            {
                Name = "ActivityFields", Dock = DockStyle.Top, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(22, 16, 22, 8), ColumnCount = 2
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.Controls.Add(layout);

            int row = 0;
            Label title = AddHeading(layout, titleText, row++, new Padding(3, 0, 3, 12));
            var headings = new System.Collections.Generic.List<Label>();
            validation = new Label
            {
                Name = "ActivityValidation", AutoSize = true, Anchor = AnchorStyles.Left, Visible = false
            };

            if (mode != ActivityEditorMode.RestOnly)
            {
                if (mode == ActivityEditorMode.Combined)
                    headings.Add(AddHeading(layout, "工作段", row++, new Padding(3, 3, 3, 4)));
                category = new ComboBox
                {
                    Name = "ActivityCategory", DropDownStyle = ComboBoxStyle.DropDown,
                    AccessibleName = "活动分类", AutoCompleteMode = AutoCompleteMode.Suggest,
                    AutoCompleteSource = AutoCompleteSource.ListItems
                };
                category.Items.AddRange((categories ?? CategoryCatalog.DefaultChoices).ToArray());
                category.Text = draft.Category ?? "";
                AddField(layout, this.requireWorkNote ? "分类（可选） (&C)" : "分类 (&C)", category, row++);

                note = new TextBox
                {
                    Name = "ActivityNote", AccessibleName = this.requireWorkNote ? "工作简记（必填）" : "工作简记",
                    Text = draft.Note ?? ""
                };
                AddField(layout, this.requireWorkNote ? "简记（必填） (&N)" : "简记 (&N)", note, row++);
                if (this.requireWorkNote)
                    AddHeading(layout, "用一句话记下刚才做了什么。", row++, new Padding(3, 1, 3, 4));
                category.TextChanged += ClearValidation;
                note.TextChanged += ClearValidation;
            }

            if (mode != ActivityEditorMode.WorkOnly)
            {
                headings.Add(AddHeading(layout, "起身活动", row++,
                    new Padding(3, mode == ActivityEditorMode.Combined ? 13 : 3, 3, 4)));
                var choices = new TableLayoutPanel
                {
                    AccessibleName = "起身活动类型", AccessibleRole = AccessibleRole.Grouping,
                    AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
                    Margin = new Padding(0, 0, 0, 5), ColumnCount = 3, RowCount = 2
                };
                for (int column = 0; column < choices.ColumnCount; column++)
                    choices.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / choices.ColumnCount));
                for (int choiceRow = 0; choiceRow < choices.RowCount; choiceRow++)
                    choices.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var kinds = new[] { Movement.Unrecorded, Movement.None, Movement.Walk,
                    Movement.Stretch, Movement.WalkAndStretch, Movement.Other };
                Movement initialMovement = kinds.Contains(draft.Movement) ? draft.Movement : Movement.Unrecorded;
                movementChoices = new RadioButton[kinds.Length];
                for (int index = 0; index < kinds.Length; index++)
                {
                    Movement kind = kinds[index];
                    string caption = DiaryWindow.MovementLabel(kind);
                    var choice = new RadioButton
                    {
                        AccessibleName = caption, Text = caption, AutoSize = true,
                        Anchor = AnchorStyles.Left, Tag = kind, Checked = kind == initialMovement
                    };
                    movementChoices[index] = choice;
                    choices.Controls.Add(choice, index % choices.ColumnCount, index / choices.ColumnCount);
                }
                layout.Controls.Add(choices, 0, row++);
                layout.SetColumnSpan(choices, 2);

                movementMinutes = new TextBox
                {
                    Name = "MovementMinutes", AccessibleName = "活动时长（分钟，可选）", MaxLength = 3,
                    Text = draft.MovementMinutes > 0 ? draft.MovementMinutes.ToString(CultureInfo.InvariantCulture) : ""
                };
                AddField(layout, "分钟数（可选） (&T)", movementMinutes, row++);
                movementNote = new TextBox
                {
                    Name = "MovementNote", AccessibleName = "活动备注（可选）",
                    MaxLength = ActivityEntry.MaximumMovementNoteLength, Text = draft.MovementNote ?? ""
                };
                AddField(layout, "活动备注（可选） (&A)", movementNote, row++);
                foreach (RadioButton choice in movementChoices)
                    choice.CheckedChanged += delegate { UpdateMovementControls(); };
                UpdateMovementControls();
                movementMinutes.TextChanged += ClearValidation;
                movementNote.TextChanged += ClearValidation;

                headings.Add(AddHeading(layout, "饮水", row++, new Padding(3, 13, 3, 4)));
                waterStatus = new ComboBox
                {
                    Name = "WaterStatus", AccessibleName = "是否喝水", DropDownStyle = ComboBoxStyle.DropDownList
                };
                waterStatus.Items.AddRange(new object[] { "未记录", "没喝", "喝了" });
                waterStatus.SelectedIndex = !draft.WaterRecorded ? WaterUnrecorded :
                    draft.WaterAmount > 0 ? WaterDrank : WaterNone;
                AddField(layout, "是否喝水 (&W)", waterStatus, row++);

                waterAmount = new NumericUpDown
                {
                    Name = "WaterAmount", AccessibleName = "饮水量", Minimum = 0, Maximum = int.MaxValue,
                    DecimalPlaces = 2, Increment = 0.25m, Dock = DockStyle.Top,
                    Margin = Padding.Empty,
                    Value = Math.Min(int.MaxValue, Math.Max(0m, draft.WaterAmount))
                };
                waterUnit = new ComboBox
                {
                    Name = "WaterUnit", AccessibleName = "饮水单位", DropDownStyle = ComboBoxStyle.DropDownList,
                    Dock = DockStyle.Top, Margin = new Padding(5, 0, 0, 0)
                };
                waterUnit.Items.AddRange(new object[] { "杯", "mL" });
                waterUnit.SelectedIndex = draft.WaterUnit == WaterUnit.Milliliters ? 1 : 0;
                var waterControls = new TableLayoutPanel
                {
                    AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    ColumnCount = 2, RowCount = 1
                };
                waterControls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                waterControls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
                waterControls.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                waterControls.Controls.Add(waterAmount, 0, 0);
                waterControls.Controls.Add(waterUnit, 1, 0);
                AddField(layout, "饮水量 (&V)", waterControls, row++);

                cupHint = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 1, 3, 5) };
                layout.Controls.Add(cupHint, 1, row++);
                waterStatus.SelectedIndexChanged += delegate { UpdateWaterControls(); };
                waterUnit.SelectedIndexChanged += delegate { UpdateWaterControls(); };
                waterAmount.TextChanged += ClearValidation;
                UpdateWaterControls();
            }

            layout.RowCount = row;
            for (int fieldRow = 0; fieldRow < row; fieldRow++)
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill,
                AutoSize = true, WrapContents = true, Margin = Padding.Empty
            };
            var save = new Button { Text = "保存记录", AutoSize = true, MinimumSize = new Size(92, 31) };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(70, 31) };
            save.Click += Save;
            buttons.Controls.Add(save);
            buttons.Controls.Add(cancel);
            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(22, 0, 22, 14), ColumnCount = 1, RowCount = 2, TabIndex = 1
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            footer.Controls.Add(validation, 0, 0);
            footer.Controls.Add(buttons, 0, 1);
            AcceptButton = save;
            CancelButton = cancel;
            Controls.Add(body);
            Controls.Add(footer);
            if (this.requireWorkNote)
                ActiveControl = note;
            ReminderTheme.Apply(this, save);
            title.Font = new Font(Font.FontFamily, 17, FontStyle.Bold);
            foreach (Label heading in headings)
            {
                heading.Font = new Font(Font, FontStyle.Bold);
                if (!SystemInformation.HighContrast)
                    heading.ForeColor = ReminderTheme.Accent;
            }
            if (!SystemInformation.HighContrast)
                validation.ForeColor = Color.FromArgb(255, 182, 163);
            ResumeLayout(true);
            body.AutoScrollMinSize = DiaryWindow.ScaleContentMinimum(this, 380, 0);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            DiaryWindow.FitToWorkingArea(this, Screen.FromControl(Owner ?? this).WorkingArea);
        }

        private static Label AddHeading(TableLayoutPanel layout, string text, int row, Padding margin)
        {
            var label = new Label { Text = text, AutoSize = true, Margin = margin };
            layout.Controls.Add(label, 0, row);
            layout.SetColumnSpan(label, 2);
            return label;
        }

        private static void AddField(TableLayoutPanel layout, string caption, Control input, int row)
        {
            input.Dock = DockStyle.Top;
            input.Margin = new Padding(3, 5, 3, 5);
            layout.Controls.Add(new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            layout.Controls.Add(input, 1, row);
        }

        private int CupMilliliters
        {
            get
            {
                return draft.WaterRecorded && draft.WaterUnit == WaterUnit.Cups && draft.WaterAmount > 0
                    ? draft.CupSizeMilliliters : defaultCupMilliliters;
            }
        }

        private void UpdateWaterControls()
        {
            bool drank = waterStatus.SelectedIndex == WaterDrank;
            waterAmount.Enabled = drank;
            waterUnit.Enabled = drank;
            cupHint.Text = waterUnit.SelectedIndex == 1 ? "" : CupMilliliters > 0 ?
                string.Format("1 杯 = {0} mL", CupMilliliters) : "这条记录没有杯容量。";
            ClearValidation(this, EventArgs.Empty);
        }

        private void ClearValidation(object sender, EventArgs args)
        {
            validation.Visible = false;
        }

        private Movement SelectedMovement
        {
            get
            {
                RadioButton selected = movementChoices.FirstOrDefault(choice => choice.Checked);
                return selected == null ? Movement.Unrecorded : (Movement)selected.Tag;
            }
        }

        private void UpdateMovementControls()
        {
            bool hasMovement = SelectedMovement != Movement.None;
            movementMinutes.Enabled = hasMovement;
            movementNote.Enabled = hasMovement;
            ClearValidation(this, EventArgs.Empty);
        }

        private bool TryReadMovementMinutes(out int minutes)
        {
            minutes = 0;
            string value = movementMinutes.Text.Trim();
            return value.Length == 0 ||
                (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out minutes) &&
                    minutes <= ActivityEntry.MaximumMovementMinutes);
        }

        private void Save(object sender, EventArgs args)
        {
            int minutes;
            if (movementMinutes != null && SelectedMovement != Movement.None && !TryReadMovementMinutes(out minutes))
            {
                validation.Text = string.Format("请输入 0 至 {0} 的整数分钟数。", ActivityEntry.MaximumMovementMinutes);
                validation.Visible = true;
                movementMinutes.Focus();
                return;
            }
            if (waterStatus != null && waterStatus.SelectedIndex == WaterDrank && waterAmount.Value <= 0)
            {
                validation.Text = "请填写饮水量。";
                validation.Visible = true;
                waterAmount.Focus();
                return;
            }

            ActivityEntry entry = CaptureDraft();
            if (requireWorkNote && string.IsNullOrWhiteSpace(entry.Note))
            {
                validation.Text = "请先写一句刚才做了什么。";
                validation.Visible = true;
                note.Focus();
                return;
            }
            if (category != null && (!ValidateText(entry.Category, category, "分类") ||
                    !ValidateText(entry.Note, note, "简记")))
                return;
            if (movementNote != null && !ValidateText(entry.MovementNote, movementNote, "活动备注"))
                return;

            Result = entry;
            DialogResult = DialogResult.OK;
        }

        internal ActivityEntry CaptureDraft()
        {
            var entry = draft.Copy();
            if (category != null)
            {
                entry.Category = category.Text.Trim();
                entry.Note = note.Text.Trim();
            }
            if (waterStatus == null)
                return entry;

            entry.WaterAmount = waterStatus.SelectedIndex == WaterDrank ? waterAmount.Value : 0;
            entry.WaterRecorded = waterStatus.SelectedIndex == WaterNone || entry.WaterAmount > 0;
            entry.WaterUnit = waterUnit.SelectedIndex == 1 ? WaterUnit.Milliliters : WaterUnit.Cups;
            entry.CupSizeMilliliters = entry.WaterAmount > 0 && entry.WaterUnit == WaterUnit.Cups ? CupMilliliters : 0;
            entry.Movement = SelectedMovement;
            int minutes;
            entry.MovementMinutes = entry.Movement != Movement.None && TryReadMovementMinutes(out minutes) ? minutes : 0;
            entry.MovementNote = entry.Movement == Movement.None ? "" : movementNote.Text.Trim();
            if (entry.Movement == Movement.Unrecorded && (entry.MovementMinutes > 0 || entry.MovementNote.Length > 0))
                entry.Movement = Movement.Other;
            return entry;
        }

        private bool ValidateText(string text, Control field, string fieldName)
        {
            try
            {
                XmlConvert.VerifyXmlChars(text);
                return true;
            }
            catch (XmlException)
            {
                validation.Text = fieldName + "含有无法保存的控制字符，请删除后重试。";
                validation.Visible = true;
                field.Focus();
                return false;
            }
        }
    }
}
