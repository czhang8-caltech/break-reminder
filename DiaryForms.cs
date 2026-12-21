using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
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

        public ActivityEditor(ActivityEntry draft, int defaultCupMilliliters, ActivityEditorMode mode)
        {
            this.draft = draft.Copy();
            this.defaultCupMilliliters = defaultCupMilliliters;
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
            validation = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Visible = false };

            if (mode != ActivityEditorMode.RestOnly)
            {
                if (mode == ActivityEditorMode.Combined)
                    headings.Add(AddHeading(layout, "工作段", row++, new Padding(3, 3, 3, 4)));
                category = new ComboBox
                {
                    Name = "ActivityCategory", DropDownStyle = ComboBoxStyle.DropDown,
                    AccessibleName = "活动分类"
                };
                category.Items.AddRange(new object[] { "科研学习", "写作", "会议", "游戏", "其他" });
                category.Text = draft.Category ?? "";
                AddField(layout, "分类 (&C)", category, row++);

                note = new TextBox
                {
                    Name = "ActivityNote", AccessibleName = "工作简记", Text = draft.Note ?? ""
                };
                AddField(layout, "简记 (&N)", note, row++);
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
                    Margin = new Padding(0, 0, 5, 0),
                    Value = Math.Min(int.MaxValue, Math.Max(0m, draft.WaterAmount))
                };
                waterUnit = new ComboBox
                {
                    Name = "WaterUnit", AccessibleName = "饮水单位", DropDownStyle = ComboBoxStyle.DropDownList,
                    Dock = DockStyle.Top, Margin = Padding.Empty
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

    internal sealed class ReviewForm : Form
    {
        private readonly ActivityEntry[] entries;
        private readonly ComboBox scope;
        private readonly DateTimePicker referenceDate;
        private readonly Label range;
        private readonly TextBox summaryText;
        private readonly CategoryChart categories;
        private readonly TextBox historyText;

        public ReviewForm(ActivityEntry[] entries)
        {
            this.entries = entries;
            SuspendLayout();
            Text = "起身休息 · 活动回顾";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(534, 474);
            MinimumSize = new Size(370, 310);

            var body = new Panel
            {
                Dock = DockStyle.Fill, AutoScroll = true, TabIndex = 0
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(18, 13, 18, 0),
                ColumnCount = 2, RowCount = 7
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53));
            for (int row = 0; row < 4; row++)
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 47));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 53));

            var title = new Label { Text = "活动回顾", AutoSize = true, Margin = new Padding(3, 0, 3, 8) };
            AddWide(layout, title, 0);

            var filters = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = Padding.Empty
            };
            scope = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, Width = 65, AccessibleName = "回顾范围"
            };
            scope.Items.AddRange(new object[] { "日", "周", "月" });
            scope.SelectedIndex = 0;
            referenceDate = new DateTimePicker
            {
                AccessibleName = "参考日期", Width = 120, Format = DateTimePickerFormat.Custom,
                CustomFormat = "yyyy-MM-dd", Value = DateTime.Today
            };
            filters.Controls.Add(new Label { Text = "范围 (&S)", AutoSize = true, Margin = new Padding(3, 7, 3, 0) });
            filters.Controls.Add(scope);
            filters.Controls.Add(new Label { Text = "日期 (&D)", AutoSize = true, Margin = new Padding(10, 7, 3, 0) });
            filters.Controls.Add(referenceDate);
            AddWide(layout, filters, 1);

            range = new Label { AutoSize = true, Margin = new Padding(3, 4, 3, 9) };
            AddWide(layout, range, 2);
            var totalsHeading = CreateSectionTitle("时间与休息");
            var categoryHeading = CreateSectionTitle("分类用时");
            layout.Controls.Add(totalsHeading, 0, 3);
            layout.Controls.Add(categoryHeading, 1, 3);
            summaryText = CreateReadOnlyText("活动统计");
            layout.Controls.Add(summaryText, 0, 4);
            categories = new CategoryChart();
            layout.Controls.Add(categories, 1, 4);
            var historyHeading = CreateSectionTitle("近期记录（最多 50 条）");
            AddWide(layout, historyHeading, 5);
            historyText = CreateReadOnlyText("近期活动记录");
            AddWide(layout, historyText, 6);

            var close = new Button
            {
                Text = "关闭", DialogResult = DialogResult.Cancel, AutoSize = true,
                MinimumSize = new Size(80, 29)
            };
            close.Click += delegate { Close(); };
            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
                Padding = new Padding(18, 6, 18, 12), TabIndex = 1
            };
            footer.Controls.Add(close);
            CancelButton = close;
            body.Controls.Add(layout);
            Controls.Add(body);
            Controls.Add(footer);
            ReminderTheme.Apply(this, close);
            title.Font = new Font(Font.FontFamily, 17, FontStyle.Bold);
            if (!SystemInformation.HighContrast)
                range.ForeColor = ReminderTheme.Muted;
            foreach (Label heading in new[] { totalsHeading, categoryHeading, historyHeading })
            {
                heading.Font = new Font(Font, FontStyle.Bold);
                if (!SystemInformation.HighContrast)
                    heading.ForeColor = ReminderTheme.Accent;
            }

            scope.SelectedIndexChanged += delegate { RefreshReview(); };
            referenceDate.ValueChanged += delegate { RefreshReview(); };
            RefreshReview();
            ResumeLayout(true);
            body.AutoScrollMinSize = DiaryWindow.ScaleContentMinimum(this, 370, 375);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            DiaryWindow.FitToWorkingArea(this, Screen.FromControl(this).WorkingArea);
        }

        private void RefreshReview()
        {
            DateTime start = referenceDate.Value.Date;
            DateTime end;
            switch (scope.SelectedIndex)
            {
                case 1:
                    start = start.AddDays(-(((int)start.DayOfWeek + 6) % 7));
                    end = start.AddDays(7);
                    break;
                case 2:
                    start = new DateTime(start.Year, start.Month, 1);
                    end = start.AddMonths(1);
                    break;
                default:
                    end = start.AddDays(1);
                    break;
            }

            range.Text = scope.SelectedIndex == 0
                ? start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : string.Format(CultureInfo.InvariantCulture, "{0:yyyy-MM-dd} 至 {1:yyyy-MM-dd}", start, end.AddDays(-1));
            ActivitySummary summary = ActivitySummary.Create(entries, start, end);
            var text = new StringBuilder();
            text.AppendFormat("专注  {0} · {1} 段", FormatDuration(summary.ActiveSeconds), summary.Blocks).AppendLine();
            text.AppendFormat("饮水  {0:0.##} mL · 已记录 {1} 段", summary.WaterMilliliters, summary.WaterEntries).AppendLine();
            if (summary.UncalibratedCups > 0)
                text.AppendFormat("另有 {0:0.##} 杯未换算", summary.UncalibratedCups).AppendLine();
            text.AppendFormat("起身  {0} 次 · 已记录 {1} 段", summary.MovedBreaks, summary.MovementEntries).AppendLine();
            if (summary.MovementMinutes > 0)
                text.AppendFormat("活动时长  {0} 分钟", summary.MovementMinutes).AppendLine();
            text.AppendFormat("休息  完成 {0} 次 · 延后 {1} 次", summary.CompletedBreaks, summary.Deferrals);
            summaryText.Text = text.ToString();
            categories.SetSummary(summary);

            var history = new StringBuilder();
            var recent = entries.Select(entry => new { Entry = entry, EndedAt = ActivityLog.AsWallTime(entry.EndedAt) })
                .Where(item => item.EndedAt >= start && item.EndedAt < end)
                .OrderByDescending(item => item.EndedAt).Take(50);
            foreach (var item in recent)
            {
                ActivityEntry entry = item.Entry;
                history.AppendFormat("{0:MM-dd HH:mm}  {1}  {2}",
                    item.EndedAt, string.IsNullOrWhiteSpace(entry.Category) ? "未分类" : entry.Category.Trim(),
                    FormatDuration(entry.ActiveSeconds)).AppendLine();
                if (!string.IsNullOrWhiteSpace(entry.Note))
                    history.AppendLine(entry.Note);
                if (entry.Movement != Movement.Unrecorded)
                {
                    history.AppendFormat("起身活动  {0}", DiaryWindow.MovementLabel(entry.Movement));
                    if (entry.Movement != Movement.None)
                    {
                        if (entry.MovementMinutes > 0)
                            history.AppendFormat(" · {0} 分钟", entry.MovementMinutes);
                        if (!string.IsNullOrWhiteSpace(entry.MovementNote))
                            history.AppendFormat(" · {0}", entry.MovementNote);
                    }
                    history.AppendLine();
                }
                history.AppendLine();
            }
            historyText.Text = history.Length == 0 ? "这个时段没有活动记录。" : history.ToString().TrimEnd();
        }

        private static Label CreateSectionTitle(string text)
        {
            return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 7, 3, 3) };
        }

        private static void AddWide(TableLayoutPanel layout, Control control, int row)
        {
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 2);
        }

        private static TextBox CreateReadOnlyText(string name)
        {
            return new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                AccessibleName = name
            };
        }

        private static string FormatDuration(double seconds)
        {
            TimeSpan duration = TimeSpan.FromSeconds(seconds);
            if (duration.TotalHours >= 1)
                return string.Format("{0} 小时 {1} 分钟", (long)duration.TotalHours, duration.Minutes);
            if (duration.TotalMinutes >= 1)
                return string.Format("{0} 分钟 {1} 秒", duration.Minutes, duration.Seconds);
            return string.Format("{0} 秒", duration.Seconds);
        }

        private sealed class CategoryChart : ListBox
        {
            private double total;

            public CategoryChart()
            {
                AccessibleName = "分类用时条形图";
                Dock = DockStyle.Fill;
                DrawMode = DrawMode.OwnerDrawFixed;
                IntegralHeight = false;
                BorderStyle = BorderStyle.FixedSingle;
                if (!SystemInformation.HighContrast)
                {
                    BackColor = ReminderTheme.Surface;
                    ForeColor = ReminderTheme.Ink;
                }
                UpdateRowHeight();
            }

            public void SetSummary(ActivitySummary summary)
            {
                total = summary.ActiveSeconds;
                BeginUpdate();
                try
                {
                    Items.Clear();
                    foreach (var category in summary.SecondsByCategory.OrderByDescending(item => item.Value).ThenBy(item => item.Key))
                        Items.Add(new ChartRow(category.Key, FormatDuration(category.Value), category.Value));
                    if (Items.Count == 0)
                        Items.Add(new ChartRow("这个时段没有活动", "", 0));
                }
                finally
                {
                    EndUpdate();
                }
            }

            protected override void OnFontChanged(EventArgs e)
            {
                base.OnFontChanged(e);
                UpdateRowHeight();
            }

            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= Items.Count)
                    return;

                var row = (ChartRow)Items[e.Index];
                Rectangle bounds = e.Bounds;
                int inset = Math.Max(5, Font.Height / 2);
                int barHeight = Math.Max(2, Font.Height / 4);
                bool selected = (e.State & DrawItemState.Selected) != 0;
                bool highContrast = SystemInformation.HighContrast;
                Color background = selected ? (highContrast ? SystemColors.Highlight : ReminderTheme.Border) : BackColor;
                Color captionColor = selected && highContrast ? SystemColors.HighlightText : ForeColor;
                Color durationColor = highContrast ? captionColor : ReminderTheme.Muted;
                using (var surface = new SolidBrush(background))
                using (var track = new SolidBrush(highContrast ? background : ReminderTheme.Background))
                using (var accent = new SolidBrush(highContrast ? captionColor : ReminderTheme.Accent))
                {
                    e.Graphics.FillRectangle(surface, bounds);
                    var caption = new Rectangle(bounds.Left + inset, bounds.Top + inset / 2,
                        Math.Max(1, bounds.Width - 2 * inset), Font.Height + 2);
                    var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                    if (row.Duration.Length > 0)
                    {
                        int durationWidth = TextRenderer.MeasureText(e.Graphics, row.Duration, Font).Width;
                        var duration = new Rectangle(caption.Right - durationWidth, caption.Top, durationWidth, caption.Height);
                        TextRenderer.DrawText(e.Graphics, row.Duration, Font, duration, durationColor,
                            flags | TextFormatFlags.Right);
                        caption.Width = Math.Max(1, caption.Width - durationWidth - inset);

                        var bar = new Rectangle(bounds.Left + inset, bounds.Bottom - inset - barHeight,
                            Math.Max(1, bounds.Width - 2 * inset), barHeight);
                        e.Graphics.FillRectangle(track, bar);
                        int fill = total > 0 ? (int)Math.Round(bar.Width * Math.Min(1, row.Seconds / total)) : 0;
                        if (fill > 0)
                            e.Graphics.FillRectangle(accent, bar.X, bar.Y, fill, bar.Height);
                    }
                    TextRenderer.DrawText(e.Graphics, row.Name, Font, caption, captionColor, flags);
                }
                e.DrawFocusRectangle();
            }

            private void UpdateRowHeight()
            {
                ItemHeight = Math.Min(255, Font.Height * 2 + 5);
            }

            private sealed class ChartRow
            {
                public readonly string Name;
                public readonly string Duration;
                public readonly double Seconds;

                public ChartRow(string name, string duration, double seconds)
                {
                    Name = name;
                    Duration = duration;
                    Seconds = seconds;
                }

                public override string ToString()
                {
                    return Name + " " + Duration;
                }
            }
        }
    }
}
