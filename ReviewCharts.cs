using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace BreakReminder
{
    internal abstract class ReviewChart : Control
    {
        protected ReviewChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected Color Surface { get { return SystemInformation.HighContrast ? SystemColors.Window : ReminderTheme.Surface; } }
        protected Color Ink { get { return SystemInformation.HighContrast ? SystemColors.WindowText : ReminderTheme.Ink; } }
        protected Color Muted { get { return SystemInformation.HighContrast ? SystemColors.WindowText : ReminderTheme.Muted; } }
        protected Color Accent { get { return SystemInformation.HighContrast ? SystemColors.Highlight : ReminderTheme.Accent; } }
        protected Color Border { get { return SystemInformation.HighContrast ? SystemColors.WindowText : ReminderTheme.Border; } }
        protected Color AccentInk { get { return SystemInformation.HighContrast ? SystemColors.HighlightText : ReminderTheme.Background; } }
        protected static readonly TextFormatFlags Caption = TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        protected static readonly TextFormatFlags Centered = Caption | TextFormatFlags.HorizontalCenter;

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Surface);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            Invalidate();
        }

        protected int Space(int value)
        {
            return Math.Max(1, (int)Math.Round(Font.Height * value / 17.0));
        }

        internal static string Duration(double seconds)
        {
            if (seconds <= 0)
                return "0 分钟";
            if (seconds < 60)
                return "不到 1 分钟";
            long minutes = (long)Math.Min(long.MaxValue / 60, Math.Floor(seconds / 60));
            return minutes < 60 ? minutes + " 分钟" : string.Format("{0} 小时 {1} 分钟", minutes / 60, minutes % 60);
        }

        protected static void Fill(Graphics graphics, Color color, Rectangle bounds)
        {
            if (bounds.Width > 0 && bounds.Height > 0)
                using (var brush = new SolidBrush(color))
                    graphics.FillRectangle(brush, bounds);
        }

        protected static void Outline(Graphics graphics, Color color, Rectangle bounds)
        {
            if (bounds.Width > 1 && bounds.Height > 1)
                using (var pen = new Pen(color))
                    graphics.DrawRectangle(pen, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        }
    }

    internal abstract class ReviewDateChart : ReviewChart
    {
        private readonly ToolTip tip = new ToolTip { AutoPopDelay = 6000, InitialDelay = 320, ReshowDelay = 160 };
        private int hovered = -1;
        protected DateTime FirstDate { get; private set; }
        protected int Selection { get; private set; }
        protected double[] Seconds { get; private set; }
        protected int Hovered { get { return hovered; } }
        private int LastSelectableIndex { get { return Math.Min(Seconds.Length - 1, (DateTime.Today - FirstDate).Days); } }

        public event Action<DateTime> DateSelected;

        protected ReviewDateChart()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.Graphic;
            Seconds = new double[0];
            Selection = -1;
        }

        protected void SetDates(DateTime firstDate, double[] seconds, DateTime selected)
        {
            FirstDate = firstDate.Date;
            Seconds = seconds;
            int selectedIndex = (selected.Date - FirstDate).Days;
            Selection = selectedIndex >= 0 && selectedIndex < seconds.Length ? selectedIndex : -1;
            SetHover(-1);
            AccessibleDescription = Selection < 0 ? "使用方向键选择日期。" : Describe(Selection) + "。使用方向键选择日期。";
            Invalidate();
        }

        protected abstract int IndexAt(Point location);
        protected virtual int RowLength { get { return 1; } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = IndexAt(e.Location);
            SetHover(index <= LastSelectableIndex ? index : -1);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int index = IndexAt(e.Location);
            if (e.Button == MouseButtons.Left && index >= 0 && index <= LastSelectableIndex)
            {
                Focus();
                SelectDate(index);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down ||
                key == Keys.Home || key == Keys.End || key == Keys.Enter || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int last = LastSelectableIndex;
            if (last < 0)
                return;
            int next = Math.Max(0, Selection);
            switch (e.KeyCode)
            {
                case Keys.Left: next--; break;
                case Keys.Right: next++; break;
                case Keys.Up: next -= RowLength; break;
                case Keys.Down: next += RowLength; break;
                case Keys.Home: next = 0; break;
                case Keys.End: next = last; break;
                case Keys.Enter: break;
                default: return;
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
            SelectDate(Math.Max(0, Math.Min(last, next)));
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                tip.Dispose();
            base.Dispose(disposing);
        }

        protected virtual string Describe(int index)
        {
            return string.Format("{0:M月d日} · {1}", FirstDate.AddDays(index), Duration(Seconds[index]));
        }

        private void SetHover(int index)
        {
            if (index == hovered)
                return;
            hovered = index;
            Cursor = hovered >= 0 ? Cursors.Hand : Cursors.Default;
            tip.SetToolTip(this, hovered >= 0 ? Describe(hovered) : null);
            Invalidate();
        }

        private void SelectDate(int index)
        {
            var handler = DateSelected;
            if (handler != null)
                handler(FirstDate.AddDays(index));
        }
    }

    internal sealed class ReviewCalendar : ReviewDateChart
    {
        private static readonly string[] Weekdays = { "一", "二", "三", "四", "五", "六", "日" };
        private static readonly Color[] HeatColors = { Color.FromArgb(34, 67, 66),
            Color.FromArgb(40, 88, 79), Color.FromArgb(46, 103, 88), Color.FromArgb(50, 116, 97) };
        private int leadingDays;
        private int rows = 6;
        private WaterTotals[] water = new WaterTotals[0];
        private int cupMilliliters;

        public ReviewCalendar()
        {
            AccessibleName = "每日活动和饮水日历";
        }

        public void SetMonth(DateTime selected, IReadOnlyDictionary<DateTime, double> daySeconds,
            IReadOnlyDictionary<DateTime, WaterTotals> dayWater = null, int cupMilliliters = 0)
        {
            DateTime first = new DateTime(selected.Year, selected.Month, 1);
            int days = DateTime.DaysInMonth(selected.Year, selected.Month);
            leadingDays = ((int)first.DayOfWeek + 6) % 7;
            rows = (leadingDays + days + 6) / 7;
            this.cupMilliliters = cupMilliliters;
            water = new WaterTotals[days];
            var values = new double[days];
            for (int index = 0; index < values.Length; index++)
            {
                DateTime day = first.AddDays(index);
                daySeconds.TryGetValue(day, out values[index]);
                if (dayWater != null)
                    dayWater.TryGetValue(day, out water[index]);
            }
            SetDates(first, values, selected);
        }

        protected override int RowLength { get { return 7; } }

        protected override string Describe(int index)
        {
            string activity = base.Describe(index);
            WaterTotals total = water[index];
            return activity + (total.Entries == 0 ? " · 饮水未记录" : " · 饮水 " + WaterLabel(total, false));
        }

        private string WaterLabel(WaterTotals total, bool compact)
        {
            decimal cups = total.Cups(cupMilliliters);
            decimal remainingMl = total.UnconvertedMilliliters(cupMilliliters);
            string cupText = WaterTotals.FormatAmount(cups) + (compact ? "杯" : " 杯");
            if (remainingMl == 0)
                return cupText;
            if (compact && cups > 0)
                return cupText + "+";
            string milliliters = WaterTotals.FormatAmount(remainingMl) + (compact ? "mL" : " mL");
            return cups > 0 ? cupText + " + " + milliliters : milliliters;
        }

        protected override int IndexAt(Point location)
        {
            for (int index = 0; index < Seconds.Length; index++)
            {
                int cell = index + leadingDays;
                if (Cell(cell / 7, cell % 7).Contains(location))
                    return index;
            }
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int inset = Space(8);
            for (int column = 0; column < 7; column++)
                TextRenderer.DrawText(e.Graphics, Weekdays[column], Font, Cell(-1, column), Muted, Centered);

            DateTime today = DateTime.Today;
            double maximum = Seconds.DefaultIfEmpty(0).Max();
            using (var waterFont = new Font(Font.FontFamily, Font.Size * 0.82f, Font.Style))
                PaintCells(e.Graphics, waterFont, today, maximum, inset);
        }

        private void PaintCells(Graphics graphics, Font waterFont, DateTime today, double maximum, int inset)
        {
            for (int index = 0; index < Seconds.Length; index++)
            {
                int cell = index + leadingDays;
                Rectangle bounds = Cell(cell / 7, cell % 7);
                bool isToday = FirstDate.AddDays(index) == today;
                bool selected = index == Selection;
                double seconds = Seconds[index];
                if (selected)
                    Fill(graphics, Accent, bounds);
                else if (seconds > 0 && !SystemInformation.HighContrast)
                {
                    int level = Math.Min(HeatColors.Length - 1, (int)(seconds / maximum * HeatColors.Length));
                    Fill(graphics, HeatColors[level], bounds);
                }
                if (isToday || index == Hovered)
                    Outline(graphics, selected ? AccentInk : Accent, bounds);
                Rectangle dateBounds = bounds;
                WaterTotals total = water[index];
                int requiredHeight = Font.Height + waterFont.Height + Space(3);
                bool showWater = total.Entries > 0 && bounds.Height >= requiredHeight;
                if (showWater)
                {
                    int top = bounds.Top + (bounds.Height - requiredHeight) / 2;
                    dateBounds = new Rectangle(bounds.X, top, bounds.Width, Font.Height);
                    var waterBounds = new Rectangle(bounds.X, dateBounds.Bottom, bounds.Width, waterFont.Height + Space(2));
                    TextRenderer.DrawText(graphics, WaterLabel(total, true), waterFont, waterBounds,
                        selected ? AccentInk : Ink, Centered);
                }
                TextRenderer.DrawText(graphics, (index + 1).ToString(CultureInfo.CurrentCulture), Font, dateBounds,
                    selected ? AccentInk : Ink, Centered);
                if (!showWater && seconds > 0 && (SystemInformation.HighContrast || selected))
                    Fill(graphics, selected ? AccentInk : Ink, new Rectangle(bounds.Left + (bounds.Width - inset) / 2,
                        bounds.Bottom - Space(4), inset, Space(1)));
                if (selected && Focused && bounds.Width > 6 && bounds.Height > 6)
                    ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(bounds, -3, -3), AccentInk, Accent);
            }
        }

        private Rectangle Cell(int row, int column)
        {
            int inset = Space(8);
            int width = Math.Max(1, Width - 2 * inset);
            int headings = Font.Height + Space(6);
            int height = Math.Max(1, Height - headings - 2 * inset);
            int left = inset + width * column / 7;
            int right = inset + width * (column + 1) / 7;
            if (row < 0)
                return new Rectangle(left, inset, right - left, headings);
            return Rectangle.FromLTRB(left, inset + headings + height * row / rows,
                Math.Max(left, right - Space(3)), inset + headings + height * (row + 1) / rows - Space(3));
        }
    }

    internal sealed class ReviewBars : ReviewDateChart
    {
        public ReviewBars()
        {
            AccessibleName = "每日活动时长柱状图";
        }

        public void SetDays(DateTime firstDate, double[] seconds, DateTime selected)
        {
            SetDates(firstDate, (double[])seconds.Clone(), selected);
        }

        protected override int IndexAt(Point location)
        {
            Rectangle plot = Plot();
            var target = new Rectangle(plot.X, plot.Y, plot.Width, plot.Height + Font.Height + Space(7));
            return Seconds.Length == 0 || !target.Contains(location) ? -1 :
                ((location.X - plot.Left + 1) * Seconds.Length - 1) / plot.Width;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Rectangle plot = Plot();
            if (Seconds.Length == 0 || plot.Width <= 0 || plot.Height <= 0)
                return;
            double maximum = Seconds.Max();
            double step = GridStep(maximum);
            double ceiling = step * 4;

            using (var grid = new Pen(Border))
            {
                for (int tick = 0; tick <= 4; tick++)
                {
                    int y = plot.Bottom - plot.Height * tick / 4;
                    e.Graphics.DrawLine(grid, plot.Left, y, plot.Right, y);
                    var label = new Rectangle(0, y - Font.Height / 2, plot.Left - Space(4), Font.Height);
                    TextRenderer.DrawText(e.Graphics, TickLabel(step * tick), Font, label, Muted,
                        Caption | TextFormatFlags.Right);
                }
            }

            bool showMonth = Seconds.Length <= 7;
            int labelWidth = TextRenderer.MeasureText(e.Graphics, showMonth ? "12/31" : "31", Font).Width + Space(4);
            int showEvery = Math.Max(1, (Seconds.Length * labelWidth + plot.Width - 1) / plot.Width);
            for (int index = 0; index < Seconds.Length; index++)
            {
                int left = plot.Left + index * plot.Width / Seconds.Length;
                int right = plot.Left + (index + 1) * plot.Width / Seconds.Length;
                int center = (left + right) / 2;
                var slot = new Rectangle(left, plot.Top, right - left, plot.Height + 1);
                if (index == Selection || index == Hovered)
                    Outline(e.Graphics, index == Selection ? Accent : Border, slot);

                int barHeight = Seconds[index] > 0 ? Math.Max(1, (int)Math.Round(Seconds[index] / ceiling * plot.Height)) : 0;
                int barWidth = Math.Max(1, Math.Min(right - left - Space(4), Space(23)));
                Color barColor = index == Selection || index == Hovered || SystemInformation.HighContrast ? Accent : Color.FromArgb(99, 185, 158);
                Fill(e.Graphics, barColor, new Rectangle(center - barWidth / 2, plot.Bottom - barHeight,
                    barWidth, barHeight));

                if (index % showEvery == 0)
                {
                    var label = new Rectangle(center - labelWidth / 2, plot.Bottom + Space(4), labelWidth, Font.Height + Space(5));
                    TextRenderer.DrawText(e.Graphics, FirstDate.AddDays(index).ToString(showMonth ? "M/d" : "%d", CultureInfo.InvariantCulture),
                        Font, label, index == Selection ? Accent : Muted, Centered);
                }
                if (index == Selection && Focused && slot.Width > 5 && slot.Height > 5)
                    ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(slot, -2, -2), Ink, Surface);
            }
            if (maximum <= 0)
                TextRenderer.DrawText(e.Graphics, "这段时间没有活动用时", Font, plot, Muted, Centered);
        }

        private Rectangle Plot()
        {
            int left = Space(55);
            int top = Space(14);
            return new Rectangle(left, top, Math.Max(0, Width - left - Space(22)),
                Math.Max(0, Height - top - Font.Height - Space(16)));
        }

        private static double GridStep(double maximum)
        {
            double target = Math.Max(5 * 60, maximum / 4);
            double[] steps = { 300, 600, 900, 1800, 3600, 7200, 10800, 21600, 43200 };
            foreach (double step in steps)
                if (step >= target)
                    return step;
            return Math.Ceiling(target / 86400) * 86400;
        }

        private static string TickLabel(double seconds)
        {
            if (seconds == 0)
                return "0";
            return seconds >= 3600 && seconds % 3600 == 0 ? string.Format("{0:0} 小时", seconds / 3600) :
                string.Format("{0:0} 分", seconds / 60);
        }
    }

    internal sealed class ReviewDonut : ReviewChart
    {
        private static readonly Color[] Colors = { ReminderTheme.Accent, Color.FromArgb(119, 179, 248),
            Color.FromArgb(242, 192, 115), Color.FromArgb(195, 160, 244), Color.FromArgb(237, 144, 154),
            Color.FromArgb(156, 213, 112), Color.FromArgb(157, 173, 185) };
        private static readonly HatchStyle[] Patterns = { HatchStyle.Percent75, HatchStyle.ForwardDiagonal,
            HatchStyle.Cross, HatchStyle.BackwardDiagonal, HatchStyle.Horizontal, HatchStyle.DiagonalCross,
            HatchStyle.Vertical };
        private KeyValuePair<string, double>[] categories = new KeyValuePair<string, double>[0];
        private double total;

        public ReviewDonut()
        {
            AccessibleName = "活动分类占比环形图";
            AccessibleRole = AccessibleRole.Graphic;
        }

        public void SetCategories(ActivitySummary summary)
        {
            var ordered = summary.SecondsByCategory.Where(item => item.Value > 0)
                .OrderByDescending(item => item.Value).ThenBy(item => item.Key, StringComparer.CurrentCulture).ToArray();
            total = ordered.Sum(item => item.Value);
            int named = ordered.Length <= Colors.Length ? ordered.Length : Colors.Length - 1;
            var chart = ordered.Take(named).ToList();
            if (ordered.Length > named)
                chart.Add(new KeyValuePair<string, double>("其余 " + (ordered.Length - named) + " 类",
                    ordered.Skip(named).Sum(item => item.Value)));
            categories = chart.ToArray();
            AccessibleDescription = ordered.Length == 0 ? "这个时段没有分类用时。" : string.Join("；",
                ordered.Select(item => item.Key + " " + Duration(item.Value) + " · " + Percent(item.Value)));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Rectangle content = Rectangle.Inflate(ClientRectangle, -Space(12), -Space(10));
            if (content.Width <= 0 || content.Height <= 0)
                return;
            if (categories.Length == 0)
            {
                TextRenderer.DrawText(e.Graphics, "这个时段没有分类用时", Font, content, Muted, Centered);
                return;
            }

            int diameter = Math.Min(content.Height - Space(4), Math.Min(content.Width * 2 / 5, Space(205)));
            if (diameter > 0)
            {
                var ring = new Rectangle(content.Left, content.Top + (content.Height - diameter) / 2, diameter, diameter);
                PaintRing(e.Graphics, ring);
            }
            int legendLeft = content.Left + Math.Max(0, diameter) + Space(17);
            int legendWidth = Math.Max(0, content.Right - legendLeft);
            int rowHeight = Math.Min(Font.Height + Space(9), content.Height / categories.Length);
            int legendTop = content.Top + (content.Height - rowHeight * categories.Length) / 2;
            for (int index = 0; index < categories.Length; index++)
            {
                var row = new Rectangle(legendLeft, legendTop + index * rowHeight, legendWidth, rowHeight);
                PaintCategory(e.Graphics, row, index);
            }
        }

        private void PaintRing(Graphics graphics, Rectangle ring)
        {
            var smoothing = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            double start = -90;
            for (int index = 0; index < categories.Length; index++)
            {
                double sweep = index == categories.Length - 1 ? 270 - start : categories[index].Value / total * 360;
                if (sweep > 0)
                    using (Brush slice = CategoryBrush(index))
                        graphics.FillPie(slice, ring, (float)start, (float)sweep);
                start += sweep;
            }
            Rectangle middle = Rectangle.Inflate(ring, -ring.Width / 5, -ring.Height / 5);
            using (var hole = new SolidBrush(Surface))
                graphics.FillEllipse(hole, middle);
            graphics.SmoothingMode = smoothing;
            TextRenderer.DrawText(graphics, "总用时", Font, new Rectangle(middle.Left, middle.Top,
                middle.Width, middle.Height / 2), Ink, TextFormatFlags.Bottom | TextFormatFlags.HorizontalCenter);
            string duration = Duration(total);
            if (total >= 3600 && TextRenderer.MeasureText(graphics, duration, Font).Width > middle.Width)
            {
                long minutes = (long)(total / 60);
                duration = string.Format("{0}h {1}m", minutes / 60, minutes % 60);
            }
            TextRenderer.DrawText(graphics, duration, Font, new Rectangle(middle.Left, middle.Top + middle.Height / 2,
                middle.Width, middle.Height / 2), Muted, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.Top | TextFormatFlags.HorizontalCenter);
        }

        private void PaintCategory(Graphics graphics, Rectangle row, int index)
        {
            var category = categories[index];
            int mark = Math.Min(Space(12), row.Height - Space(2));
            if (mark > 0)
                using (Brush brush = CategoryBrush(index))
                    graphics.FillRectangle(brush, row.X, row.Y + (row.Height - mark) / 2, mark, mark);
            int labelStart = row.Left + Space(19);
            string value = Duration(category.Value) + " · " + Percent(category.Value);
            int valueWidth = TextRenderer.MeasureText(graphics, value, Font).Width;
            if (valueWidth > row.Width / 2)
            {
                value = Percent(category.Value);
                valueWidth = TextRenderer.MeasureText(graphics, value, Font).Width;
            }
            var caption = new Rectangle(labelStart, row.Top, Math.Max(0, row.Right - valueWidth - labelStart), row.Height);
            TextRenderer.DrawText(graphics, category.Key, Font, caption, Ink, Caption);
            TextRenderer.DrawText(graphics, value, Font, new Rectangle(row.Right - valueWidth, row.Top, valueWidth, row.Height),
                Muted, Caption | TextFormatFlags.Right);
        }

        private string Percent(double seconds)
        {
            double share = seconds / total;
            return share < 0.001 ? "<0.1%" : share.ToString("0.#%", CultureInfo.CurrentCulture);
        }

        private Brush CategoryBrush(int index)
        {
            if (SystemInformation.HighContrast)
                return new HatchBrush(Patterns[index], SystemColors.WindowText, SystemColors.Window);
            return new SolidBrush(Colors[index]);
        }
    }
}
