using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace BreakReminder
{
    internal enum ReviewScope { Day, Week, Month }

    internal static class ReviewDates
    {
        public static void GetRange(DateTime selected, ReviewScope scope, out DateTime start, out DateTime endExclusive)
        {
            start = ActivityLog.AsWallTime(selected).Date;
            if (scope == ReviewScope.Week)
            {
                start = start.AddDays(-(((int)start.DayOfWeek + 6) % 7));
                endExclusive = start.AddDays(7);
            }
            else if (scope == ReviewScope.Month)
            {
                start = start.AddDays(1 - start.Day);
                endExclusive = start.AddMonths(1);
            }
            else
                endExclusive = start.AddDays(1);
        }

        public static IReadOnlyDictionary<DateTime, double> IndexDays(ActivityEntry[] entries)
        {
            return entries.GroupBy(entry => ActivityLog.AsWallTime(entry.EndedAt).Date)
                .ToDictionary(group => group.Key, group => group.Sum(entry => entry.ActiveSeconds));
        }

        public static double[] GetDailySeconds(IReadOnlyDictionary<DateTime, double> index,
            DateTime start, DateTime endExclusive)
        {
            var values = new double[(endExclusive - start).Days];
            for (int indexInRange = 0; indexInRange < values.Length; indexInRange++)
                index.TryGetValue(start.AddDays(indexInRange), out values[indexInRange]);
            return values;
        }
    }

    internal struct WaterTotals
    {
        public decimal RecordedCups { get; private set; }
        public decimal MeasuredMilliliters { get; private set; }
        public decimal KnownMilliliters { get; private set; }
        public int Entries { get; private set; }

        public decimal Cups(int cupMilliliters)
        {
            return RecordedCups + (cupMilliliters > 0 ? MeasuredMilliliters / cupMilliliters : 0);
        }

        public decimal UnconvertedMilliliters(int cupMilliliters)
        {
            return cupMilliliters > 0 ? 0 : MeasuredMilliliters;
        }

        public static WaterTotals Summarize(IEnumerable<ActivityEntry> entries)
        {
            var totals = new WaterTotals();
            foreach (ActivityEntry entry in entries)
                if (entry.WaterRecorded)
                    totals.Add(entry);
            return totals;
        }

        public static IReadOnlyDictionary<DateTime, WaterTotals> IndexDays(IEnumerable<ActivityEntry> entries)
        {
            return entries.Where(entry => entry.WaterRecorded)
                .GroupBy(entry => ActivityLog.AsWallTime(entry.EndedAt).Date)
                .ToDictionary(group => group.Key, group => Summarize(group));
        }

        private void Add(ActivityEntry entry)
        {
            Entries++;
            if (entry.WaterUnit == WaterUnit.Cups)
            {
                RecordedCups += entry.WaterAmount;
                KnownMilliliters += entry.WaterAmount * entry.CupSizeMilliliters;
            }
            else
            {
                MeasuredMilliliters += entry.WaterAmount;
                KnownMilliliters += entry.WaterAmount;
            }
        }

        public static string FormatAmount(decimal value)
        {
            return value > 0 && value < 0.01m ? "<0.01" : value.ToString("0.##", CultureInfo.CurrentCulture);
        }
    }

    internal sealed class ReviewForm : Form
    {
        private readonly ActivityEntry[] entries;
        private readonly Guid? inProgressId;
        private readonly IReadOnlyDictionary<DateTime, double> daySeconds;
        private readonly IReadOnlyDictionary<DateTime, WaterTotals> dayWater;
        private readonly int cupMilliliters;
        private readonly int waterGoalCups;
        private readonly Panel body;
        private readonly RadioButton[] scopeChoices = new RadioButton[3];
        private readonly Label range;
        private readonly Button previous;
        private readonly Button next;
        private readonly Button previousMonth;
        private readonly Button nextMonth;
        private readonly Label month;
        private readonly Label barsHeading;
        private readonly ReviewCalendar calendar;
        private readonly ReviewBars bars;
        private readonly ReviewDonut donut;
        private readonly TextBox history;
        private readonly Label historyHeading;
        private readonly TableLayoutPanel dates;
        private readonly Panel calendarCard;
        private readonly Panel barsCard;
        private readonly Label[] metricValues = new Label[4];
        private readonly Label[] metricDetails = new Label[4];
        private DateTime selected = DateTime.Today;
        private ReviewScope scope = ReviewScope.Day;
        private bool refreshing;

        public ReviewForm(ActivityEntry[] entries, Guid? inProgressId = null, int cupMilliliters = 0, int waterGoalCups = 0)
        {
            this.entries = entries.OrderByDescending(entry => ActivityLog.AsWallTime(entry.EndedAt)).ToArray();
            this.inProgressId = inProgressId;
            this.cupMilliliters = cupMilliliters;
            this.waterGoalCups = waterGoalCups;
            daySeconds = ReviewDates.IndexDays(entries);
            dayWater = WaterTotals.IndexDays(entries);
            SuspendLayout();
            Text = "起身休息 · 活动回顾";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(965, 722);
            MinimumSize = new Size(460, 310);

            body = new Panel
            {
                Name = "ReviewScroll", AutoScroll = true, Dock = DockStyle.Fill,
                AutoScrollMargin = new Size(0, 8), TabIndex = 0
            };
            var layout = MakeTable(1, new Padding(20, 14, 20, 8));
            layout.Dock = DockStyle.Top;
            var title = MakeHeading("活动回顾");
            AddRow(layout, title);
            var filters = MakeActions();
            var scopes = MakeActions();
            scopes.AccessibleName = "统计范围";
            scopes.WrapContents = false;
            scopes.Margin = new Padding(0, 0, 8, 0);
            AddScopeChoice(scopes, ReviewScope.Day, "日");
            AddScopeChoice(scopes, ReviewScope.Week, "周");
            AddScopeChoice(scopes, ReviewScope.Month, "月");
            previous = MakeButton("‹", "上一统计时段", delegate { StepDate(-1, false); });
            next = MakeButton("›", "下一统计时段", delegate { StepDate(1, false); });
            range = new Label
            {
                Name = "ReviewRange", AccessibleName = "当前统计时段", AutoSize = true,
                Margin = new Padding(5, 7, 5, 3)
            };
            var today = MakeButton("今天", "回到今天", delegate { SelectDate(DateTime.Today, false); });
            today.Name = "ReviewToday";
            filters.Controls.AddRange(new Control[] { scopes, previous, range, next, today });
            AddRow(layout, filters);

            var metrics = MakeTable(2, new Padding(0, 5, 0, 3));
            metrics.Controls.Add(MakeMetric(0, "总活动时长"), 0, 0);
            metrics.Controls.Add(MakeMetric(1, "饮水"), 1, 0);
            metrics.Controls.Add(MakeMetric(2, "起身活动"), 0, 1);
            metrics.Controls.Add(MakeMetric(3, "休息"), 1, 1);
            AddRow(layout, metrics);

            dates = MakeTable(2, Padding.Empty);
            calendarCard = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 6, 6), Height = 319 };
            var monthActions = MakeActions();
            monthActions.MinimumSize = new Size(0, 38);
            previousMonth = MakeButton("‹", "上一个日历月", delegate { StepDate(-1, true); });
            nextMonth = MakeButton("›", "下一个日历月", delegate { StepDate(1, true); });
            month = new Label { AutoSize = true, Margin = new Padding(4, 7, 4, 3) };
            monthActions.Controls.AddRange(new Control[] { previousMonth, month, nextMonth });
            calendar = new ReviewCalendar { Name = "ReviewCalendar", Dock = DockStyle.Fill };
            calendarCard.Controls.Add(calendar);
            calendarCard.Controls.Add(monthActions);
            barsCard = new Panel { Dock = DockStyle.Fill, Margin = new Padding(6, 4, 0, 6), Height = 319 };
            barsHeading = MakeHeading("");
            barsHeading.Location = new Point(0, 7);
            var barsHeader = new Panel { Dock = DockStyle.Top, Height = 38 };
            barsHeader.Controls.Add(barsHeading);
            bars = new ReviewBars { Name = "ReviewBars", Dock = DockStyle.Fill };
            barsCard.Controls.Add(bars);
            barsCard.Controls.Add(barsHeader);
            dates.Controls.Add(calendarCard, 0, 0);
            dates.Controls.Add(barsCard, 1, 0);
            AddRow(layout, dates);

            var categoriesHeading = MakeHeading("分类用时占比");
            AddRow(layout, categoriesHeading);
            donut = new ReviewDonut
            {
                Name = "ReviewDonut", Dock = DockStyle.Top, Height = 245, Margin = new Padding(0, 0, 0, 8)
            };
            AddRow(layout, donut);
            historyHeading = MakeHeading("活动明细");
            AddRow(layout, historyHeading);
            history = new TextBox
            {
                Name = "ReviewHistory", AccessibleName = "活动明细",
                Dock = DockStyle.Top, Height = 180, Multiline = true, ReadOnly = true,
                ScrollBars = ScrollBars.Vertical, Margin = new Padding(0, 0, 0, 10)
            };
            AddRow(layout, history);

            var close = MakeButton("关闭", "关闭活动回顾", delegate { Close(); });
            close.DialogResult = DialogResult.Cancel;
            close.MinimumSize = new Size(80, 30);
            var footer = MakeActions();
            footer.Dock = DockStyle.Bottom;
            footer.FlowDirection = FlowDirection.RightToLeft;
            footer.WrapContents = false;
            footer.Padding = new Padding(20, 5, 20, 10);
            footer.TabIndex = 1;
            footer.Controls.Add(close);
            CancelButton = close;
            body.Controls.Add(layout);
            Controls.Add(body);
            Controls.Add(footer);
            ReminderTheme.Apply(this, close);
            title.Font = new Font(Font.FontFamily, 18, FontStyle.Bold);
            foreach (Label heading in new[] { barsHeading, categoriesHeading, historyHeading, month, range })
            {
                heading.Font = new Font(Font, FontStyle.Bold);
                if (!SystemInformation.HighContrast)
                    heading.ForeColor = ReminderTheme.Accent;
            }
            foreach (Label value in metricValues)
                value.Font = new Font(Font.FontFamily, 13, FontStyle.Bold);

            calendar.DateSelected += delegate(DateTime date) { SelectDate(date, true); };
            bars.DateSelected += delegate(DateTime date) { SelectDate(date, true); };
            body.ClientSizeChanged += delegate { ArrangeDateCharts(); };
            RefreshReview();
            ResumeLayout(true);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            DiaryWindow.FitToWorkingArea(this, Screen.FromControl(this).WorkingArea);
            body.AutoScrollMinSize = DiaryWindow.ScaleContentMinimum(this, 420, 0);
            ArrangeDateCharts();
        }

        private void AddScopeChoice(Control group, ReviewScope value, string text)
        {
            var choice = new RadioButton
            {
                Name = "ReviewScope" + value, Text = text, AccessibleName = "按" + text + "统计",
                Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
                Size = new Size(40, 35), Margin = new Padding(0, 0, 2, 3), Checked = scope == value
            };
            if (!SystemInformation.HighContrast)
            {
                choice.FlatStyle = FlatStyle.Flat;
                choice.UseVisualStyleBackColor = false;
                choice.FlatAppearance.BorderColor = ReminderTheme.Border;
                choice.FlatAppearance.CheckedBackColor = ReminderTheme.Accent;
                choice.FlatAppearance.MouseOverBackColor = ReminderTheme.Border;
            }
            StyleScopeChoice(choice);
            group.Controls.Add(choice);
            scopeChoices[(int)value] = choice;
            choice.CheckedChanged += delegate
            {
                StyleScopeChoice(choice);
                if (choice.Checked && !refreshing)
                {
                    scope = value;
                    RefreshReview();
                }
            };
        }

        private static void StyleScopeChoice(RadioButton choice)
        {
            if (SystemInformation.HighContrast)
                return;
            choice.BackColor = choice.Checked ? ReminderTheme.Accent : ReminderTheme.Surface;
            choice.ForeColor = choice.Checked ? ReminderTheme.Background : ReminderTheme.Ink;
        }

        private void ArrangeDateCharts()
        {
            int wideThreshold = DiaryWindow.ScaleContentMinimum(this, 850, 0).Width;
            bool wide = body.ClientSize.Width >= wideThreshold;
            int column = wide ? 1 : 0;
            int row = wide ? 0 : 1;
            if (dates.GetColumn(barsCard) == column && dates.GetRow(barsCard) == row)
                return;

            dates.SuspendLayout();
            dates.SetCellPosition(barsCard, new TableLayoutPanelCellPosition(column, row));
            dates.SetColumnSpan(calendarCard, wide ? 1 : 2);
            dates.SetColumnSpan(barsCard, wide ? 1 : 2);
            Padding calendarMargin = calendarCard.Margin;
            Padding barsMargin = barsCard.Margin;
            int gap = DiaryWindow.ScaleContentMinimum(this, 6, 0).Width;
            calendarCard.Margin = new Padding(0, calendarMargin.Top, wide ? gap : 0, calendarMargin.Bottom);
            barsCard.Margin = new Padding(wide ? gap : 0, barsMargin.Top, 0, barsMargin.Bottom);
            dates.ResumeLayout(true);
        }

        private void StepDate(int direction, bool calendarMonth)
        {
            var period = calendarMonth ? ReviewScope.Month : scope;
            DateTime step;
            try
            {
                step = period == ReviewScope.Month ? selected.AddMonths(direction) :
                    selected.AddDays(direction * (period == ReviewScope.Week ? 7 : 1));
            }
            catch (ArgumentOutOfRangeException)
            {
                return;
            }
            SelectDate(step, false);
        }

        private void SelectDate(DateTime date, bool drillDown)
        {
            refreshing = true;
            try
            {
                selected = date.Date > DateTime.Today ? DateTime.Today : date.Date;
                if (drillDown)
                {
                    scope = ReviewScope.Day;
                    scopeChoices[(int)scope].Checked = true;
                }
            }
            finally
            {
                refreshing = false;
            }
            RefreshReview();
        }

        private void RefreshReview()
        {
            var period = scope;
            DateTime start;
            DateTime end;
            ReviewDates.GetRange(selected, period, out start, out end);
            DateTime today = DateTime.Today;
            range.Text = period == ReviewScope.Day ? DateLabel(start) :
                DateLabel(start) + " – " + DateLabel(end.AddDays(-1));
            previous.Enabled = start > DateTime.MinValue.Date;
            next.Enabled = end <= today;
            previousMonth.Enabled = selected.Year > 1 || selected.Month > 1;
            nextMonth.Enabled = selected.Year < today.Year || selected.Month < today.Month;
            month.Text = selected.ToString("yyyy 年 M 月", CultureInfo.InvariantCulture);
            calendar.SetMonth(selected, daySeconds, dayWater, cupMilliliters);

            DateTime barsStart = start;
            DateTime barsEnd = end;
            if (period == ReviewScope.Day)
                ReviewDates.GetRange(selected, ReviewScope.Week, out barsStart, out barsEnd);
            barsHeading.Text = period == ReviewScope.Day ? "所选日期所在周 · 每日活动时长" : "每日活动时长";
            bars.SetDays(barsStart, ReviewDates.GetDailySeconds(daySeconds, barsStart, barsEnd), selected);

            ActivitySummary summary = ActivitySummary.Create(entries, start, end);
            SetMetric(0, FormatDuration(summary.ActiveSeconds), string.Format("{0} 段记录", summary.Blocks));
            ShowWaterMetric(start, end);
            SetMetric(2, string.Format("{0} 次 · {1} 分钟", summary.MovedBreaks, summary.MovementMinutes),
                string.Format("{0} 段有活动记录", summary.MovementEntries));
            SetMetric(3, string.Format("完成 {0} 次", summary.CompletedBreaks),
                string.Format("推迟 {0} 次", summary.Deferrals));
            donut.SetCategories(summary);
            historyHeading.Text = string.Format("活动明细 · {0} 段", summary.Blocks);
            history.Text = FormatHistory(start, end);
            history.SelectionStart = 0;
            history.ScrollToCaret();
        }

        private void ShowWaterMetric(DateTime start, DateTime end)
        {
            WaterTotals total = WaterTotals.Summarize(entries.Where(entry =>
            {
                DateTime endedAt = ActivityLog.AsWallTime(entry.EndedAt);
                return endedAt >= start && endedAt < end;
            }));
            decimal cups = total.Cups(cupMilliliters);
            decimal unconverted = total.UnconvertedMilliliters(cupMilliliters);
            string amount = total.Entries == 0 ? "未记录" : WaterTotals.FormatAmount(cups) + " 杯";
            if (unconverted > 0)
                amount = (cups > 0 ? amount + " + " : "") + WaterTotals.FormatAmount(unconverted) + " mL";

            string detail = string.Format("{0} 段有饮水记录", total.Entries);
            if (total.KnownMilliliters > 0)
                detail = string.Format("已知体积 {0} mL", WaterTotals.FormatAmount(total.KnownMilliliters));
            if (waterGoalCups > 0)
            {
                WaterTotals day;
                dayWater.TryGetValue(selected, out day);
                string progress = day.Entries == 0 ? "未记录" : WaterTotals.FormatAmount(day.Cups(cupMilliliters)) + " 杯";
                if (day.UnconvertedMilliliters(cupMilliliters) > 0)
                    progress += "（mL 未折算）";
                detail += Environment.NewLine + string.Format("{0:M月d日} · {1} / {2} 杯",
                    selected, progress, waterGoalCups);
            }
            SetMetric(1, amount, detail);
        }

        private string FormatHistory(DateTime start, DateTime end)
        {
            var result = new StringBuilder();
            foreach (ActivityEntry entry in entries)
            {
                DateTime endedAt = ActivityLog.AsWallTime(entry.EndedAt);
                if (endedAt < start || endedAt >= end)
                    continue;
                string category = string.IsNullOrWhiteSpace(entry.Category) ? "未分类" : entry.Category.Trim();
                result.AppendFormat("{0:MM-dd HH:mm}  {1}  {2}", endedAt, category,
                    FormatDuration(entry.ActiveSeconds));
                if (entry.Id == inProgressId)
                    result.Append(" · 进行中");
                result.AppendLine();
                if (!string.IsNullOrWhiteSpace(entry.Note))
                    result.AppendLine(entry.Note);
                if (entry.Movement != Movement.Unrecorded)
                {
                    result.Append("起身活动  ").Append(DiaryWindow.MovementLabel(entry.Movement));
                    if (entry.MovementMinutes > 0)
                        result.AppendFormat(" · {0} 分钟", entry.MovementMinutes);
                    if (!string.IsNullOrWhiteSpace(entry.MovementNote))
                        result.Append(" · ").Append(entry.MovementNote);
                    result.AppendLine();
                }
                if (entry.WaterRecorded)
                {
                    result.Append("饮水  ");
                    if (entry.WaterAmount == 0)
                        result.Append("没喝");
                    else
                        result.AppendFormat("{0:0.##} {1}", entry.WaterAmount,
                            entry.WaterUnit == WaterUnit.Cups ? "杯" : "mL");
                    result.AppendLine();
                }
                result.AppendLine();
            }
            return result.Length == 0 ? "这个时段没有活动记录。" : result.ToString().TrimEnd();
        }

        private Control MakeMetric(int index, string label)
        {
            var metric = MakeTable(1, new Padding(10, 6, 10, 5));
            metric.Margin = new Padding(index % 2 == 0 ? 0 : 4, 0, index % 2 == 0 ? 4 : 0, 7);
            metric.Dock = DockStyle.Fill;
            if (!SystemInformation.HighContrast)
                metric.BackColor = ReminderTheme.Surface;
            metricValues[index] = new Label { AutoSize = true, Margin = new Padding(0, 2, 0, 2) };
            metricDetails[index] = new Label { AutoSize = true, Margin = Padding.Empty, ForeColor = SystemColors.GrayText };
            AddRow(metric, new Label { Text = label, AutoSize = true, Margin = Padding.Empty });
            AddRow(metric, metricValues[index]);
            AddRow(metric, metricDetails[index]);
            return metric;
        }

        private void SetMetric(int index, string value, string detail)
        {
            metricValues[index].Text = value;
            metricDetails[index].Text = detail;
        }

        private static FlowLayoutPanel MakeActions()
        {
            return new FlowLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top, WrapContents = true, Margin = Padding.Empty
            };
        }

        private static Button MakeButton(string text, string accessibleName, Action clicked)
        {
            var button = new Button
            {
                Text = text, AccessibleName = accessibleName, AutoSize = true,
                MinimumSize = new Size(30, 30), Margin = new Padding(3, 2, 3, 3)
            };
            button.Click += delegate { clicked(); };
            return button;
        }

        private static Label MakeHeading(string text)
        {
            return new Label { Text = text, AutoSize = true, Margin = new Padding(0, 4, 0, 6) };
        }

        private static TableLayoutPanel MakeTable(int columns, Padding padding)
        {
            var table = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
                ColumnCount = columns, GrowStyle = TableLayoutPanelGrowStyle.AddRows,
                Padding = padding, Margin = Padding.Empty
            };
            for (int column = 0; column < columns; column++)
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            return table;
        }

        private static void AddRow(TableLayoutPanel table, Control control)
        {
            int row = table.RowCount;
            table.RowCount = row + 1;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(control, 0, row);
        }

        private static string DateLabel(DateTime date)
        {
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private static string FormatDuration(double seconds)
        {
            long totalMinutes = (long)(seconds / 60);
            if (totalMinutes >= 60)
                return string.Format("{0} 小时 {1} 分钟", totalMinutes / 60, totalMinutes % 60);
            int remainder = (int)(seconds % 60);
            return totalMinutes > 0
                ? string.Format("{0} 分钟 {1} 秒", totalMinutes, remainder)
                : string.Format("{0} 秒", remainder);
        }
    }
}
