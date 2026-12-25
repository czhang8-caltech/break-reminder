using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BreakReminder
{
    internal static class Verify
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public Rectangle ToRectangle()
            {
                return Rectangle.FromLTRB(Left, Top, Right, Bottom);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRectangle Monitor;
            public NativeRectangle Work;
            public uint Flags;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr window, out NativeRectangle bounds);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr child, IntPtr parent);

        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AreDpiAwarenessContextsEqual(IntPtr first, IntPtr second);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr window);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint x, out uint y);

        [STAThread]
        private static int Main()
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                CheckSchedule();
                CheckWorkNoteFlow();
                CheckInputIdle();
                CheckMeetingProtection();
                CheckSettings();
                CheckPreferenceFile();
                CheckCountdownCheckpoint();
                CheckDeferralLimit();
                CheckEmergencyLimit();
                CheckQuizStreak();
                CheckQuestionHistory();
                CheckActivityLog();
                CheckCategoryCatalog();
                CheckStandingTracker();
                CheckActivityEditors();
                CheckActivityReview();
                CheckOverlays();
                Console.WriteLine("All break reminder checks passed. No windows were shown.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
        }

        private static void CheckSchedule()
        {
            var defaults = new Preferences();
            Assert(defaults.WorkMinutes == 50 && defaults.RestMinutes == 3 && defaults.IdleMinutes == 5,
                "Default preferences differ from the expected timing and pause options.");
            var schedule = new BreakSchedule(defaults.WorkMinutes, defaults.RestMinutes);
            Expect(schedule, Phase.Work, 3000);
            schedule.Advance(2999.75, false);
            Expect(schedule, Phase.Work, 0.25);
            schedule.Advance(100, true);
            Expect(schedule, Phase.Work, 0.25);
            schedule.Advance(0.25, false);
            Expect(schedule, Phase.Rest, 180);
            schedule.Advance(15, true);
            Expect(schedule, Phase.Rest, 180);
            schedule.Advance(180, false);
            Expect(schedule, Phase.Work, 3000);
            schedule.StartRest();
            schedule.Snooze(300);
            Expect(schedule, Phase.Snooze, 300);
            schedule.Advance(20, true);
            Expect(schedule, Phase.Snooze, 300);
            schedule.Advance(299, false);
            Expect(schedule, Phase.Snooze, 1);
            schedule.Advance(1, false);
            Expect(schedule, Phase.Rest, 180);
            schedule.Advance(1, false);
            schedule.Configure(25, 1);
            Expect(schedule, Phase.Rest, 60);
            schedule.Finish();
            Expect(schedule, Phase.Work, 1500);
            schedule.Configure(70, 5);
            Expect(schedule, Phase.Work, 4200);
            schedule.StartRest();
            Expect(schedule, Phase.Rest, 300);
            schedule.Advance(310, false, holdRestCompletion: true);
            Expect(schedule, Phase.Rest, 0);
            schedule.Advance(200, false, holdRestCompletion: true);
            Expect(schedule, Phase.Rest, 0);
            schedule.Advance(0.25, true);
            Expect(schedule, Phase.Rest, 0);
            schedule.Advance(0.25, false);
            Expect(schedule, Phase.Work, 4200);
            Console.WriteLine("Schedule: defaults, pause/resume, snooze, reconfiguration, and work-note gate passed.");
        }

        private static void Expect(BreakSchedule schedule, Phase phase, double seconds)
        {
            Assert(schedule.Phase == phase && schedule.SecondsLeft == seconds,
                string.Format("Expected {0} with {1} seconds, got {2} with {3} seconds.",
                    phase, seconds, schedule.Phase, schedule.SecondsLeft));
        }

        private static void CheckWorkNoteFlow()
        {
            string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-flow-" + Guid.NewGuid());
            Directory.CreateDirectory(directory);
            try
            {
                var schedule = new BreakSchedule(50, 3);
                var diary = new ActivityLog(Path.Combine(directory, "activity.xml"));
                var countdown = new CountdownStore(Path.Combine(directory, "countdown.xml"));
                var deferrals = new DeferralPolicy(Path.Combine(directory, "deferral.xml"));
                // Exercise the app state without starting its tray, device monitor, or window loop.
                Type type = typeof(ReminderApp);
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var app = (ReminderApp)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
                var fields = new Dictionary<string, object>
                {
                    { "schedule", schedule }, { "preferences", new Preferences { StandingGoal = 0 } },
                    { "clock", System.Diagnostics.Stopwatch.StartNew() }, { "meeting", new MeetingProtection() },
                    { "activity", diary }, { "countdown", countdown }, { "deferrals", deferrals },
                    { "standing", new StandingTracker(Path.Combine(directory, "standing.xml")) },
                    { "unsavedActivity", new Dictionary<Guid, ActivityEntry>() }
                };
                foreach (var field in fields)
                    type.GetField(field.Key, flags).SetValue(app, field.Value);
                var advance = (Action<double>)Delegate.CreateDelegate(typeof(Action<double>), app, type.GetMethod("AdvanceSchedule", flags));
                var save = (Action<ActivityEntry>)Delegate.CreateDelegate(typeof(Action<ActivityEntry>), app, type.GetMethod("SaveActivity", flags));

                advance(3000);
                ActivityEntry block = diary.ReadAll().Single();
                Expect(schedule, Phase.Rest, 180);
                Assert(countdown.Load().WorkNoteBlockId == block.Id, "Work expiry did not persist the exact block requiring a note.");
                type.GetMethod("Snooze", flags).Invoke(app, null);
                Assert(deferrals.Remaining == 3, "A missing note consumed a postponement allowance.");
                Expect(schedule, Phase.Rest, 180);
                advance(180);
                advance(45);
                Expect(schedule, Phase.Rest, 0);

                ActivityEntry unrelated = block.Copy();
                unrelated.Id = Guid.NewGuid();
                unrelated.Note = "another work block";
                save(unrelated);
                advance(1);
                Expect(schedule, Phase.Rest, 0);
                block.Note = "completed work block";
                save(block);
                advance(0.25);
                Expect(schedule, Phase.Work, 3000);
                ActivityEntry finished = diary.ReadAll().Single(entry => entry.Id == block.Id);
                Assert(finished.RestCompleted && finished.Note == block.Note && finished.ActiveSeconds == 3000,
                    "Returning to work lost the required note or changed its work duration.");
                schedule.StartRest();
                advance(180);
                Expect(schedule, Phase.Work, 3000);
                Console.WriteLine("Work-note flow: exact block, persisted wait, denied postponement, and normal/manual completion passed.");
            }
            finally
            {
                foreach (string name in new[] { "activity.xml", "activity.xml.lock", "countdown.xml", "deferral.xml", "standing.xml" })
                    File.Delete(Path.Combine(directory, name));
                Directory.Delete(directory);
            }
        }

        private static void CheckInputIdle()
        {
            Assert(!InputIdle.HasReachedThreshold(300099, 100, 5), "Input inactivity paused too early.");
            Assert(InputIdle.HasReachedThreshold(300100, 100, 5), "Five idle minutes did not pause.");
            Assert(!InputIdle.HasReachedThreshold(600100, 600099, 5), "New input did not clear inactivity.");
            Assert(!InputIdle.HasReachedThreshold(300100, 100, 0), "Disabled inactivity still paused.");
            Assert(InputIdle.HasReachedThreshold(60000, uint.MaxValue - 100, 1),
                "Input inactivity failed across the tick count wrap.");
            Assert(!InputIdle.HasReachedThreshold(100, 101, 5), "A slightly future input timestamp caused idle.");
            Assert(InputIdle.IsIdle(5).HasValue, "The system input status could not be read.");
            Console.WriteLine("Input idle: threshold, resumption, disabled mode, wrap, and Windows API passed.");
        }

        private static void CheckMeetingProtection()
        {
            long t = System.Diagnostics.Stopwatch.Frequency * 100;
            long half = System.Diagnostics.Stopwatch.Frequency / 2;
            var protection = new MeetingProtection();
            protection.Reset(t);
            Assert(protection.Evaluate(new MeetingStatus(null, null), t) == MeetingHold.Unavailable,
                "Startup camera and microphone uncertainty did not hold.");
            Assert(protection.Evaluate(new MeetingStatus(null, true, t, t), t) == MeetingHold.InUse,
                "An active microphone did not win over an unknown camera.");
            Assert(protection.Evaluate(new MeetingStatus(true, false, t, t), t) == MeetingHold.InUse,
                "An active camera did not hold.");
            t += half;
            Assert(protection.Evaluate(new MeetingStatus(false, null, t, t), t) == MeetingHold.Unavailable,
                "A partially unavailable status was treated as idle.");

            MeetingStatus clear = null;
            for (int i = 0; i <= 16; i++)
            {
                t += half;
                clear = new MeetingStatus(false, false, t);
                Assert(protection.Evaluate(clear, t) == (i == 16 ? MeetingHold.Clear : MeetingHold.QuietPeriod),
                    "The device quiet period was not sustained.");
            }
            protection.BeginRestCheck(t);
            Assert(!protection.CanPresentRest(clear, t), "A sample taken before the reminder authorized it.");
            t += half;
            clear = new MeetingStatus(false, false, t);
            Assert(!protection.CanPresentRest(clear, t) && !protection.CanPresentRest(clear, t + half),
                "The same device sample was counted twice.");
            t += half;
            clear = new MeetingStatus(false, false, t);
            Assert(protection.CanPresentRest(clear, t), "Two fresh clear observations did not authorize an overlay.");
            Assert(!protection.CanPresentRest(clear, t + 5 * half), "A stale sample authorized an overlay.");

            t += 5 * half;
            for (int i = 0; i <= 16; i++)
            {
                t += half;
                clear = new MeetingStatus(false, false, t);
                protection.Evaluate(clear, t);
            }
            t += half;
            var interrupted = new MeetingStatus(false, false, t, t - 1);
            Assert(protection.Evaluate(interrupted, t) == MeetingHold.QuietPeriod &&
                !protection.CanPresentRest(interrupted, t),
                "A busy sample missed by the UI did not restart the quiet check.");
            protection.Reset(t + half);
            Assert(protection.Evaluate(interrupted, t + half) == MeetingHold.Unavailable,
                "A pre-resume observation was reused after wake.");
            Console.WriteLine("Meeting protection: active, unknown, stale, quiet period, post-trigger checks, and resume passed.");
        }

        private static void CheckSettings()
        {
            var preferences = new Preferences
            {
                WorkMinutes = 35, RestMinutes = 4, IdleMinutes = 12,
                EmergencyDailyLimit = 2, Challenge = ChallengeMode.Poetry, TrackActivity = true, CupMilliliters = 275,
                WaterGoalCups = 8, StandingGoal = 2
            };
            using (var host = new Form { StartPosition = FormStartPosition.Manual, Bounds = Screen.PrimaryScreen.WorkingArea })
            using (var settings = new SettingsForm(preferences, false))
            {
                Assert(!settings.Visible, "Settings appeared during verification.");
                IntPtr parent = host.Handle;
                uint dpi = GetDpiForWindow(parent);
                LayOutHiddenWindow(settings, parent, dpi);
                var tabs = settings.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<TabControl>().Single();
                var layout = tabs.TabPages[0].Controls.OfType<TableLayoutPanel>().Single();
                var extras = tabs.TabPages[1].Controls.OfType<TableLayoutPanel>().Single();
                var values = layout.Controls.OfType<NumericUpDown>().ToArray();
                var toggles = layout.Controls.OfType<CheckBox>().ToArray();
                Assert(values.Length == 3 && values[0].Value == 35 && values[1].Value == 4 &&
                    values[2].Value == 12, "Settings did not initialize the three time controls.");
                Assert(values[0].Minimum == 1 && values[0].Maximum == Preferences.MaxWorkMinutes &&
                    values[1].Minimum == 1 && values[1].Maximum == Preferences.MaxRestMinutes &&
                    values[2].Minimum == 0 && values[2].Maximum == Preferences.MaxIdleMinutes,
                    "Settings have unexpected time limits.");
                Assert(toggles.Length == 1 && !toggles[0].Checked &&
                    layout.Controls.OfType<Label>().Any(label => label.Text == "会议保护始终开启"),
                    "Settings did not initialize login startup and always-on meeting protection.");
                var challenge = extras.Controls.OfType<ComboBox>().Single();
                var numbers = extras.Controls.OfType<NumericUpDown>().ToArray();
                var trackActivity = extras.Controls.OfType<CheckBox>().Single();
                var goals = tabs.TabPages[2].Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<NumericUpDown>().ToArray();
                Assert(challenge.SelectedIndex == 4 && numbers.Length == 2 && numbers[0].Value == 2 &&
                    numbers[1].Value == 275 && trackActivity.Checked, "Challenge or diary settings did not initialize.");
                Assert(goals.Length == 2 && goals[0].Value == 8 && goals[1].Value == 2 &&
                    goals.All(control => control.Minimum == 0), "Optional daily goals failed to initialize.");
                int timingGap = CheckSettingsRowSpacing(layout, tabs.TabPages[0], dpi);
                tabs.SelectedIndex = 1;
                int extrasGap = CheckSettingsRowSpacing(extras, tabs.TabPages[1], dpi);
                tabs.SelectedIndex = 2;
                CheckSettingsRowSpacing((TableLayoutPanel)goals[0].Parent, tabs.TabPages[2], dpi);
                tabs.SelectedIndex = 1;
                settings.Size = settings.MinimumSize;
                settings.PerformLayout();
                Assert(tabs.TabPages[1].VerticalScroll.Visible, "A short settings window cannot scroll.");
                CheckEditorInput(numbers[1], tabs.TabPages[1], dpi);
                var save = (Button)settings.AcceptButton;
                var saveOrigin = settings.PointToClient(save.PointToScreen(Point.Empty));
                Assert(settings.ClientRectangle.Contains(new Rectangle(saveOrigin, save.Size)),
                    "The settings Save button is clipped at minimum size.");
                values[0].Value = 45;
                values[1].Value = 8;
                values[2].Value = 0;
                toggles[0].Checked = true;
                trackActivity.Checked = false;
                challenge.SelectedIndex = 1;
                numbers[0].Value = 5;
                numbers[1].Value = 0;
                goals[0].Value = 0;
                goals[1].Value = 3;
                Preferences changed = settings.GetPreferences();
                Assert(changed.WorkMinutes == 45 && changed.RestMinutes == 8 && changed.IdleMinutes == 0 &&
                    settings.StartsAtLogin && changed.EmergencyDailyLimit == 5 &&
                    changed.Challenge == ChallengeMode.Digits && !changed.TrackActivity && changed.CupMilliliters == 0 &&
                    changed.WaterGoalCups == 0 && changed.StandingGoal == 3,
                    "Settings values did not round-trip in memory.");
                Assert(settings.AcceptButton.DialogResult == DialogResult.OK &&
                    settings.CancelButton.DialogResult == DialogResult.Cancel,
                    "Settings accept and cancel actions are not set.");
                Console.WriteLine("Settings: maximum row gaps {0}px / {1}px at {2} DPI. Min-size scrolling and saved values passed.",
                    timingGap, extrasGap, dpi);
            }
        }

        private static int CheckSettingsRowSpacing(TableLayoutPanel rows, TabPage page, uint dpi)
        {
            rows.PerformLayout();
            int bottom = -1;
            int largestGap = 0;
            for (int row = 0; row < rows.RowCount; row++)
            {
                var controls = rows.Controls.Cast<Control>().Where(control => rows.GetRow(control) == row).ToArray();
                Assert(controls.Length > 0 && controls.All(control => control.Visible && control.Width > 0 && control.Height > 0),
                    "A settings row was missing or collapsed.");
                int top = controls.Min(control => control.Top);
                if (bottom >= 0)
                {
                    Assert(top >= bottom, "Two settings rows overlap.");
                    largestGap = Math.Max(largestGap, top - bottom);
                }
                bottom = controls.Max(control => control.Bottom);
            }
            Assert(largestGap <= 9 * dpi / 96 && rows.Bottom <= page.ClientSize.Height,
                string.Format("Settings on '{0}': largest gap {1}px, content bottom {2}px, viewport height {3}px at {4} DPI.",
                    page.Text, largestGap, rows.Bottom, page.ClientSize.Height, dpi));
            return largestGap;
        }

        private static void CheckPreferenceFile()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".xml");
            try
            {
                Preferences missing = Preferences.Load(path);
                Assert(missing.WorkMinutes == 50 && missing.RestMinutes == 3 && missing.IdleMinutes == 5 &&
                    missing.EmergencyDailyLimit == 3 && missing.TrackActivity &&
                    missing.Challenge == ChallengeMode.Mixed && missing.CupMilliliters == 0 &&
                    missing.WaterGoalCups == 0 && missing.StandingGoal == 2,
                    "Missing settings did not load the defaults.");
                var settings = new Preferences
                {
                    WorkMinutes = 35, RestMinutes = 4, IdleMinutes = 12,
                    EmergencyDailyLimit = 1, Challenge = ChallengeMode.Vocabulary,
                    TrackActivity = false, CupMilliliters = 280, WaterGoalCups = 8, StandingGoal = 3
                };
                settings.Save(path);
                Preferences saved = Preferences.Load(path);
                Assert(saved.WorkMinutes == 35 && saved.RestMinutes == 4 && saved.IdleMinutes == 12 &&
                    saved.EmergencyDailyLimit == 1 && !saved.TrackActivity &&
                    saved.Challenge == ChallengeMode.Vocabulary && saved.CupMilliliters == 280 &&
                    saved.WaterGoalCups == 8 && saved.StandingGoal == 3,
                    "The initial settings save did not round-trip.");
                settings.WorkMinutes = 70;
                settings.RestMinutes = 6;
                settings.IdleMinutes = 0;
                settings.CupMilliliters = 320;
                settings.Save(path);
                saved = Preferences.Load(path);
                Assert(saved.WorkMinutes == 70 && saved.RestMinutes == 6 && saved.IdleMinutes == 0 &&
                    saved.CupMilliliters == 320,
                    "The replacement settings save did not round-trip.");
                File.WriteAllText(path, "<breakReminder workMinutes=\"0\" restMinutes=\"7\" pauseForDevices=\"false\" cupMilliliters=\"300\" />");
                saved = Preferences.Load(path);
                Assert(saved.WorkMinutes == 50 && saved.RestMinutes == 7 && saved.IdleMinutes == 5 &&
                    saved.CupMilliliters == 300 && saved.WaterGoalCups == 0 && saved.StandingGoal == 2,
                    "Invalid settings did not fall back individually.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            Console.WriteLine("Preferences: defaults, save, replacement, and invalid values passed.");
        }

        private static void CheckDeferralLimit()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".txt");
            try
            {
                var policy = new DeferralPolicy(path);
                for (int count = 0; count < 3; count++)
                {
                    Assert(policy.Remaining == 3 - count && !policy.TryUse(false),
                        "An unfinished challenge did not disable normal deferral.");
                    Assert(policy.Remaining == 3 - count && policy.TryUse(true),
                        "A completed challenge did not allow one normal deferral.");
                }
                Assert(!policy.TryUse(true),
                    "A completed challenge bypassed the three-use ordinary cap.");
                policy = new DeferralPolicy(path);
                Assert(policy.Remaining == 0 && policy.Count == 3, "Restarting lost the ordinary deferral streak.");
                policy.CompleteRest();
                Assert(new DeferralPolicy(path).Remaining == 3 && policy.Remaining == 3,
                    "A full rest failed to reset the persisted streak.");
                File.WriteAllText(path, "invalid");
                policy = new DeferralPolicy(path);
                Assert(policy.PersistenceProblem, "An invalid streak file went unreported.");
                policy.CompleteRest();
                Assert(!new DeferralPolicy(path).PersistenceProblem, "A full rest did not repair an invalid streak file.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            Console.WriteLine("Normal postponement: challenge on every use, three-use cap, reload, and full-rest reset passed.");
        }

        private static void CheckEmergencyLimit()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".txt");
            DateTime now = new DateTime(2026, 3, 12, 23, 58, 0, DateTimeKind.Local);
            try
            {
                var emergency = new EmergencyExitLimit(path, delegate { return now; });
                Assert(!emergency.TryUse(0) && emergency.Remaining(3) == 3, "Disabled emergency exit consumed a use.");
                Assert(emergency.TryUse(3) && emergency.TryUse(3) && emergency.TryUse(3) &&
                    !emergency.TryUse(3), "Daily emergency limit was not enforced.");
                emergency = new EmergencyExitLimit(path, delegate { return now; });
                Assert(emergency.Remaining(3) == 0 && emergency.Remaining(4) == 1,
                    "Restart or changing the daily limit reset emergency usage.");
                now = now.AddMinutes(3);
                Assert(emergency.Remaining(3) == 3 && emergency.TryUse(3), "Local midnight did not reset the quota.");
                emergency = new EmergencyExitLimit(path, delegate { return now; });
                Assert(emergency.Remaining(3) == 2, "The first use of the new day was not saved.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            Console.WriteLine("Emergency exit: daily cap, persistent use, setting changes, and local midnight passed.");
        }

        private static void CheckActivityLog()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".xml");
            DateTime day = new DateTime(2026, 3, 12);
            try
            {
                var log = new ActivityLog(path);
                var entry = new ActivityEntry
                {
                    Id = Guid.NewGuid(), StartedAt = day.AddHours(13), EndedAt = day.AddHours(14),
                    ActiveSeconds = 3000, Category = "游戏", Note = "通关",
                    WaterRecorded = true, WaterAmount = 1.5m, WaterUnit = WaterUnit.Cups, CupSizeMilliliters = 250,
                    Movement = Movement.Walk, Deferrals = 3
                };
                log.Save(entry);
                entry.ActiveSeconds += 300;
                entry.RestCompleted = true;
                log.Save(entry);
                log.Save(new ActivityEntry
                {
                    Id = Guid.NewGuid(), StartedAt = day.AddHours(15), EndedAt = day.AddHours(16),
                    ActiveSeconds = 1800, WaterRecorded = true, WaterAmount = 0.5m, WaterUnit = WaterUnit.Cups,
                    Movement = Movement.None
                });
                log.Save(new ActivityEntry
                {
                    Id = Guid.NewGuid(), StartedAt = day.AddHours(23), EndedAt = day.AddDays(1),
                    ActiveSeconds = 2700
                });
                ActivityEntry[] saved = log.ReadAll();
                ActivitySummary summary = ActivitySummary.Create(saved, day, day.AddDays(1));
                Assert(saved.Length == 3 && saved.Single(item => item.Id == entry.Id).Note == "通关",
                    "A snoozed block was duplicated or the saved category note was lost.");
                Assert(summary.Blocks == 2 && summary.ActiveSeconds == 5100 &&
                    summary.SecondsByCategory["游戏"] == 3300 && summary.SecondsByCategory["未分类"] == 1800,
                    "Day boundaries or category totals were inaccurate.");
                Assert(summary.WaterMilliliters == 375 && summary.UncalibratedCups == 0.5m &&
                    summary.WaterEntries == 2 && summary.MovementEntries == 2 && summary.MovedBreaks == 1 &&
                    summary.Deferrals == 3 && summary.CompletedBreaks == 1, "Break tracking totals were inaccurate.");
                Assert(File.ReadAllText(path).Contains("version=\"1\"") && summary.MovementMinutes == 0,
                    "Older records without durations should stay in their original format.");
                entry.MovementMinutes = 6;
                entry.MovementNote = "走楼梯，然后拉伸";
                log.Save(entry);
                var after = log.ReadAll();
                var exercised = after.Single(item => item.Id == entry.Id);
                Assert(after.Length == 3 && exercised.MovementMinutes == 6 &&
                    exercised.MovementNote == "走楼梯，然后拉伸" && exercised.Note == "通关" &&
                    exercised.CupSizeMilliliters == 250 && exercised.WaterAmount == 1.5m,
                    "Adding exercise details did not preserve both old and new fields.");
                var detailed = ActivitySummary.Create(after, day, day.AddDays(1));
                Assert(detailed.MovedBreaks == 1 && detailed.MovementMinutes == 6 && detailed.Blocks == 2,
                    "The exercise minutes were lost, duplicated, or confused with work time.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
                if (File.Exists(path + ".lock"))
                    File.Delete(path + ".lock");
            }
            Console.WriteLine("Diary: old format, exercise details, same-block updates and period totals passed.");
        }

        private static void CheckCategoryCatalog()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".xml");
            try
            {
                var catalog = new CategoryCatalog(path);
                catalog.Import(new[] { "旧项目", "", "写作", "旧项目" });
                catalog.Remember(" Research ");
                catalog.Remember("research");
                catalog = new CategoryCatalog(path);
                Assert(catalog.Choices.Count(name => name.Equals("research", StringComparison.OrdinalIgnoreCase)) == 1 &&
                    catalog.Choices.Contains("旧项目"), "Saved manual and legacy categories did not return in the dropdown.");
                catalog.Rename("旧项目", "项目回顾");
                catalog.SetArchived("项目回顾", true);
                catalog = new CategoryCatalog(path);
                catalog.Import(new[] { "旧项目" });
                Assert(catalog.Resolve("旧项目") == "项目回顾" && !catalog.Choices.Contains("项目回顾"),
                    "An archive was reintroduced or its old activity category lost the renamed display label.");
                catalog.SetArchived("项目回顾", false);
                Assert(new CategoryCatalog(path).Choices.Contains("项目回顾"), "Restoring a category did not persist.");
                File.WriteAllText(path, "<corrupt");
                using (var manager = new CategoryManagerForm(new CategoryCatalog(path)))
                    Assert(!manager.Visible && File.ReadAllText(path) == "<corrupt",
                        "Opening the manager on an invalid catalog modified the source or showed a window.");
                Console.WriteLine("Categories: legacy import, case-insensitive deduplication, rename, archive, restore, and damaged catalog passed.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        private static void CheckStandingTracker()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".xml");
            DateTime date = new DateTime(2026, 3, 13, 11, 0, 0);
            try
            {
                var state = new StandingTracker(path);
                for (int i = 1; i <= 4; i++)
                {
                    state.CompleteWork(date);
                    state = new StandingTracker(path);
                    state.CompleteWork(date);
                    Assert(state.ShouldSuggest(date, 2) == (i % 2 == 0), "Stand suggestion did not follow every two completed seated blocks.");
                    if (i < 4)
                        state.StartNextWork(date);
                }
                state.SetNextStanding(true);
                state = new StandingTracker(path);
                state.StartNextWork(date);
                state.StartNextWork(date);
                Assert(state.CurrentStanding && !state.NextStanding && state.CompletedStanding(date) == 0,
                    "Planning a standing block counted it early or lost its posture after restart.");
                state.CompleteWork(date);
                state.CompleteWork(date);
                state.StartNextWork(date);
                Assert(state.CompletedStanding(date) == 1 && !state.CurrentStanding,
                    "A completed standing block was duplicated or inherited by the next block.");
                state.SetCurrentStanding(true);
                state.BeginManualRest();
                state.StartNextWork(date);
                Assert(state.CompletedStanding(date) == 1, "A manual rest credited a non-completed standing block.");
                state.SetCurrentStanding(true);
                state.CompleteWork(date);
                state.StartNextWork(date);
                for (int i = 0; i < 2; i++)
                {
                    state.CompleteWork(date);
                    if (i == 0)
                        state.StartNextWork(date);
                }
                Assert(state.CompletedStanding(date) == 2 && !state.ShouldSuggest(date, 2) &&
                    state.ShouldSuggest(date, 3) && !state.ShouldSuggest(date, 0), "The daily standing target did not gate suggestions.");
                Assert(state.CompletedStanding(date.AddDays(1)) == 0 && !state.ShouldSuggest(date.AddDays(1), 2),
                    "The prior day's progress carried over at midnight.");
                Console.WriteLine("Standing: two-block cadence, manual rest, restart, planned posture, daily target, and midnight passed.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        private static void CheckActivityEditors()
        {
            Screen screen = Screen.PrimaryScreen;
            using (var host = new Form { StartPosition = FormStartPosition.Manual, Bounds = screen.WorkingArea })
            {
                IntPtr hiddenParent = host.Handle;
                uint dpi = GetDpiForWindow(hiddenParent);
                Assert(dpi > 0 && !IsWindowVisible(hiddenParent), "Editor test host is not hidden or has no DPI.");
                var entry = new ActivityEntry
                {
                    Id = Guid.NewGuid(), StartedAt = new DateTime(2026, 3, 13, 9, 0, 0),
                    EndedAt = new DateTime(2026, 3, 13, 9, 50, 0), ActiveSeconds = 3000, Deferrals = 1,
                    Category = "写作", Note = "工作初稿", Movement = Movement.Other, MovementMinutes = 2,
                    MovementNote = "原有活动", WaterRecorded = true, WaterAmount = 0.5m, CupSizeMilliliters = 300
                };

                ActivityEntry worked;
                using (var edit = new ActivityEditor(entry, 300, ActivityEditorMode.WorkOnly,
                    new[] { "科研学习", "Verify Saved Category" }, requireWorkNote: true))
                {
                    LayOutHiddenWindow(edit, hiddenParent, dpi);
                    Assert(edit.Controls.Find("MovementMinutes", true).Length == 0 &&
                        edit.Controls.Find("WaterStatus", true).Length == 0, "Work entry exposed rest fields.");
                    var category = EditorControl<ComboBox>(edit, "ActivityCategory");
                    Assert(category.Items.Contains("Verify Saved Category"), "The editor ignored manually saved categories.");
                    category.Text = "科研学习";
                    var note = EditorControl<TextBox>(edit, "ActivityNote");
                    note.Text = " \t\u3000";
                    edit.AcceptButton.PerformClick();
                    var validation = edit.Controls.Find("ActivityValidation", true).OfType<Label>().Single();
                    Assert(edit.Result == null && validation.Visible,
                        "The mandatory editor accepted whitespace instead of a work note.");
                    category.Text = "";
                    note.Text = "  刚才完成的工作  ";
                    edit.AcceptButton.PerformClick();
                    worked = edit.Result;
                    Assert(worked != null && worked.Id == entry.Id && worked.ActiveSeconds == 3000 &&
                        string.IsNullOrEmpty(worked.Category) && worked.Note == "刚才完成的工作" &&
                        worked.MovementMinutes == 2 && worked.MovementNote == "原有活动" &&
                        worked.WaterRecorded && worked.WaterAmount == 0.5m && worked.CupSizeMilliliters == 300,
                        "Saving work altered its original block or the existing rest information.");
                }

                worked.RestCompleted = true;
                using (var edit = new ActivityEditor(worked, 350, ActivityEditorMode.RestOnly))
                {
                    LayOutHiddenWindow(edit, hiddenParent, dpi);
                    Assert(edit.Controls.Find("ActivityCategory", true).Length == 0 &&
                        edit.Controls.Find("ActivityNote", true).Length == 0, "Rest entry exposed work fields.");
                    var minutes = EditorControl<TextBox>(edit, "MovementMinutes");
                    var movementNote = EditorControl<TextBox>(edit, "MovementNote");
                    var waterStatus = EditorControl<ComboBox>(edit, "WaterStatus");
                    var waterAmount = EditorControl<NumericUpDown>(edit, "WaterAmount");
                    var waterUnit = EditorControl<ComboBox>(edit, "WaterUnit");
                    Assert(waterStatus.SelectedIndex == 2 && waterAmount.Value == 0.5m,
                        "The rest form did not restore the original water serving.");
                    var scroll = FindScrollableParent(minutes);
                    edit.Size = new Size((int)(675 * dpi / 96), (int)(650 * dpi / 96));
                    edit.PerformLayout();
                    CheckEditorInput(minutes, scroll, dpi);
                    CheckEditorInput(movementNote, scroll, dpi);
                    Assert(minutes.PointToScreen(Point.Empty).Y < movementNote.PointToScreen(Point.Empty).Y,
                        "The activity minutes and note are overlapped or out of order.");
                    Assert(Math.Abs(waterAmount.PointToScreen(Point.Empty).Y - waterUnit.PointToScreen(Point.Empty).Y) < dpi / 12,
                        "The water amount and unit are on different lines.");
                    int waterGap = waterUnit.PointToScreen(Point.Empty).X - waterAmount.PointToScreen(Point.Empty).X - waterAmount.Width;
                    Assert(waterGap >= 0 && waterGap <= dpi / 6, "DPI scaling created excess separation between the water amount and its unit.");
                    edit.Size = edit.MinimumSize;
                    edit.PerformLayout();
                    CheckEditorInput(minutes, scroll, dpi);
                    CheckEditorInput(waterAmount, scroll, dpi);
                    CheckEditorInput(waterUnit, scroll, dpi);
                    var save = (Button)edit.AcceptButton;
                    Assert(edit.ClientRectangle.Contains(edit.PointToClient(save.PointToScreen(Point.Empty))) &&
                        save.PointToScreen(Point.Empty).Y >= scroll.PointToScreen(Point.Empty).Y + scroll.Height,
                        "The save button was clipped by the scrolling body at minimum size.");

                    waterStatus.SelectedIndex = 1;
                    Assert(edit.CaptureDraft().WaterRecorded && edit.CaptureDraft().WaterAmount == 0,
                        "Explicit no water was not recorded as zero.");
                    waterStatus.SelectedIndex = 0;
                    Assert(!edit.CaptureDraft().WaterRecorded, "No response was counted as a water entry.");
                    waterStatus.SelectedIndex = 2;
                    waterAmount.Value = 0;
                    Assert(!edit.CaptureDraft().WaterRecorded,
                        "An interrupted drink entry without an amount was relabeled as no water.");
                    waterAmount.Value = 1.5m;
                    minutes.Text = "3";
                    movementNote.Text = "走到楼下再回来";
                    edit.AcceptButton.PerformClick();
                    ActivityEntry rested = edit.Result;
                    Assert(rested != null && rested.Id == worked.Id && rested.ActiveSeconds == 3000 &&
                        rested.Deferrals == 1 && rested.RestCompleted && rested.Category == worked.Category &&
                        rested.Note == worked.Note && rested.MovementMinutes == 3 &&
                        rested.MovementNote == "走到楼下再回来" && rested.WaterAmount == 1.5m &&
                        rested.CupSizeMilliliters == 300, "Saving rest altered its work block or existing cup calibration.");
                }

                using (var edit = new ActivityEditor(entry, 300))
                {
                    LayOutHiddenWindow(edit, hiddenParent, dpi);
                    Control category = EditorControl<ComboBox>(edit, "ActivityCategory");
                    Control minutes = EditorControl<TextBox>(edit, "MovementMinutes");
                    Assert(category.PointToScreen(Point.Empty).Y < minutes.PointToScreen(Point.Empty).Y,
                        "Combined backfill did not put the work entry before rest information.");
                    CheckEditorInput(minutes, FindScrollableParent(minutes), dpi);
                }

                Console.WriteLine("Diary editors: work and rest fields, minute textbox, water controls and resize passed at {0} DPI.", dpi);
            }
        }

        private static void LayOutHiddenWindow(Form form, IntPtr hiddenParent, uint dpi)
        {
            // Use a native hidden parent so WinForms lays out every visible child without presenting a window.
            form.TopLevel = false;
            IntPtr hwnd = form.Handle;
            SetParent(hwnd, hiddenParent);
            Assert(GetParent(hwnd) == hiddenParent && !IsWindowVisible(hiddenParent),
                "The window test could not attach the form to its hidden host.");
            form.Show();
            form.PerformLayout();
            Assert(form.Visible && !IsWindowVisible(hwnd) && GetDpiForWindow(hwnd) == dpi,
                "The form was not laid out invisibly at the host DPI.");
        }

        private static T EditorControl<T>(ActivityEditor editor, string name) where T : Control
        {
            var control = editor.Controls.Find(name, true).OfType<T>().SingleOrDefault();
            Assert(control != null && control.Visible, "Missing editor input: " + name);
            return control;
        }

        private static ScrollableControl FindScrollableParent(Control control)
        {
            for (Control ancestor = control.Parent; ancestor != null; ancestor = ancestor.Parent)
            {
                var scroll = ancestor as ScrollableControl;
                if (scroll != null && scroll.AutoScroll)
                    return scroll;
            }
            throw new InvalidOperationException("Editor fields have no scrolling body.");
        }

        private static void CheckEditorInput(Control input, ScrollableControl scroll, uint dpi)
        {
            scroll.ScrollControlIntoView(input);
            var bounds = new Rectangle(scroll.PointToClient(input.PointToScreen(Point.Empty)), input.Size);
            if (bounds.Top < 0 || bounds.Bottom > scroll.ClientRectangle.Bottom)
            {
                Assert(scroll.VerticalScroll.Visible, input.Name + " is outside a non-scrolling viewport.");
                Point offset = scroll.AutoScrollPosition;
                scroll.AutoScrollPosition = new Point(-offset.X, Math.Max(0, bounds.Top - offset.Y - 8));
                bounds.Location = scroll.PointToClient(input.PointToScreen(Point.Empty));
            }
            Assert(input.Enabled && input.Width >= 36 * dpi / 96 && input.Height >= input.Font.Height &&
                scroll.ClientRectangle.Contains(bounds),
                string.Format("Editor input {0} is clipped or inaccessible (input {1}, viewport {2}).",
                    input.Name, bounds, scroll.ClientRectangle));
        }

        private static void CheckActivityReview()
        {
            var leapDay = new DateTime(2024, 2, 29);
            var boundaryEntries = new[]
            {
                new ActivityEntry { StartedAt = leapDay.AddDays(-1), EndedAt = leapDay, ActiveSeconds = 1200, Category = " A " },
                new ActivityEntry { EndedAt = leapDay.AddHours(10), ActiveSeconds = 600 },
                new ActivityEntry { EndedAt = leapDay.AddDays(1), ActiveSeconds = 900, Category = "B" }
            };
            DateTime start;
            DateTime end;
            ReviewDates.GetRange(leapDay, ReviewScope.Month, out start, out end);
            var index = ReviewDates.IndexDays(boundaryEntries);
            double[] month = ReviewDates.GetDailySeconds(index, start, end);
            ActivitySummary summary = ActivitySummary.Create(boundaryEntries, start, end);
            Assert(start == new DateTime(2024, 2, 1) && end == new DateTime(2024, 3, 1) &&
                month.Length == 29 && month.Last() == 1800 && month.Sum() == summary.ActiveSeconds &&
                summary.SecondsByCategory["A"] == 1200 && summary.SecondsByCategory["未分类"] == 600,
                "Leap-day bars and category shares did not agree with the original activity summary.");
            ReviewDates.GetRange(leapDay, ReviewScope.Week, out start, out end);
            double[] week = ReviewDates.GetDailySeconds(index, start, end);
            Assert(start.DayOfWeek == DayOfWeek.Monday && week.Length == 7 && week[3] == 1800 && week[4] == 900,
                "Week view did not assign blocks to their local end day across a month boundary.");

            DateTime today = DateTime.Today;
            DateTime first = today.AddDays(1 - today.Day);
            var entries = new[]
            {
                new ActivityEntry { Id = Guid.NewGuid(), EndedAt = today.AddHours(10), ActiveSeconds = 3600, Category = "写作", Note = "Verify Review Today" },
                new ActivityEntry { EndedAt = first.AddHours(12), ActiveSeconds = 900, Category = "科研学习", Note = "Verify Review First" },
                new ActivityEntry { EndedAt = today.AddMonths(-1), ActiveSeconds = 600, Movement = Movement.Walk, Note = "Verify Review Earlier" },
                new ActivityEntry { EndedAt = today.AddHours(11), WaterRecorded = true, WaterAmount = 2m, CupSizeMilliliters = 250 },
                new ActivityEntry { EndedAt = today.AddHours(12), WaterRecorded = true, WaterAmount = 0.5m },
                new ActivityEntry { EndedAt = today.AddHours(13), WaterRecorded = true, WaterAmount = 450, WaterUnit = WaterUnit.Milliliters },
                new ActivityEntry { EndedAt = today.AddHours(14), WaterRecorded = true, WaterAmount = 0 }
            };
            WaterTotals daily = WaterTotals.IndexDays(entries)[today];
            Assert(daily.Entries == 4 && daily.Cups(300) == 4m && daily.KnownMilliliters == 950m &&
                daily.Cups(0) == 2.5m && daily.UnconvertedMilliliters(0) == 450m,
                "Calendar water totals did not preserve original servings and calibrated volumes.");
            using (var host = new Form { StartPosition = FormStartPosition.Manual, Bounds = Screen.PrimaryScreen.WorkingArea })
            using (var review = new ReviewForm(entries, entries[0].Id, 300, 8))
            {
                IntPtr parent = host.Handle;
                uint dpi = GetDpiForWindow(parent);
                LayOutHiddenWindow(review, parent, dpi);
                var monthChoice = (RadioButton)review.Controls.Find("ReviewScopeMonth", true).Single();
                var dayChoice = (RadioButton)review.Controls.Find("ReviewScopeDay", true).Single();
                var range = (Label)review.Controls.Find("ReviewRange", true).Single();
                var calendar = (ReviewCalendar)review.Controls.Find("ReviewCalendar", true).Single();
                var bars = (ReviewBars)review.Controls.Find("ReviewBars", true).Single();
                var donut = (ReviewDonut)review.Controls.Find("ReviewDonut", true).Single();
                var history = (TextBox)review.Controls.Find("ReviewHistory", true).Single();
                var scroll = (Panel)review.Controls.Find("ReviewScroll", true).Single();
                Assert(history.Text.Contains("Verify Review Today") && history.Text.Contains("进行中") &&
                    !history.Text.Contains("Verify Review Earlier"),
                    "The initial review did not open on today's work and rest history.");
                Assert(calendar.AccessibleDescription.Contains("饮水 4 杯"), "Today's cup total was absent from the calendar.");
                monthChoice.Checked = true;
                Assert(history.Text.Contains("Verify Review First"), "Month view discarded earlier entries in the same month.");
                var onKeyDown = typeof(ReviewDateChart).GetMethod("OnKeyDown",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                onKeyDown.Invoke(calendar, new object[] { new KeyEventArgs(Keys.Home) });
                Assert(dayChoice.Checked && range.Text == first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) &&
                    history.Text.Contains("Verify Review First"), "Selecting a calendar date did not open its daily history.");
                review.Controls.Find("ReviewToday", true).OfType<Button>().Single().PerformClick();
                Assert(range.Text == today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    "Today did not return the dashboard to the current date.");
                ReviewDates.GetRange(today, ReviewScope.Week, out start, out end);
                onKeyDown.Invoke(bars, new object[] { new KeyEventArgs(Keys.Home) });
                Assert(range.Text == start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    "Selecting a bar did not open the corresponding daily view.");

                review.Size = review.MinimumSize;
                review.PerformLayout();
                Assert(scroll.VerticalScroll.Visible && calendar.Width > 200 * dpi / 96 && bars.Width > 200 * dpi / 96 &&
                    bars.PointToScreen(Point.Empty).Y >= calendar.PointToScreen(Point.Empty).Y + calendar.Height &&
                    donut.Width > 200 * dpi / 96 && calendar.Height > 150 * dpi / 96 && bars.Height > 150 * dpi / 96 &&
                    donut.Height > 150 * dpi / 96 && history.Height > 70 * dpi / 96 && ((Button)review.CancelButton).Visible,
                    "Charts did not stack and remain scrollable at the review window's minimum size.");
                Console.WriteLine("Activity review: leap-month totals, Monday week, date drill-down and scrolling passed at {0} DPI.", dpi);
            }
        }

        private static void CheckQuizStreak()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".txt");
            try
            {
                var score = new QuizStreak(path);
                score.Record(true);
                score.Record(true);
                score = new QuizStreak(path);
                Assert(score.Current == 2 && score.Best == 2, "Quiz streak did not survive restart.");
                score.Record(false);
                score.Record(true);
                Assert(score.Current == 1 && score.Best == 2, "A wrong answer did not reset the current streak only.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            Console.WriteLine("Quiz: local streak persistence, reset, and best record passed.");
        }

        private static void CheckQuestionHistory()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".xml");
            DateTime now = new DateTime(2026, 12, 21, 13, 0, 0, DateTimeKind.Utc);
            try
            {
                var history = new QuestionHistory(path);
                string firstQuiz = null;
                foreach (ChallengeMode mode in new[] { ChallengeMode.Quiz, ChallengeMode.Vocabulary, ChallengeMode.Poetry })
                {
                    int exposed = 0;
                    while (true)
                    {
                        var round = DeferralChallenge.Pick(mode, history, now);
                        Assert(!history.HasSeen(round.Key, now), "The picker returned a question seen in the last three months.");
                        if (round.Mode != mode)
                            break;
                        if (firstQuiz == null)
                            firstQuiz = round.Key;
                        history.RecordShown(round.Key, now);
                        exposed++;
                        Assert(exposed <= 200, "A finite question bank did not fall back after exhaustion.");
                    }
                    Assert(exposed >= (mode == ChallengeMode.Quiz ? 37 : 4), "The app drained an unexpectedly small question bank.");
                }

                history = new QuestionHistory(path);
                var digits = DeferralChallenge.Pick(ChallengeMode.Mixed, history, now);
                Assert(digits.Mode == ChallengeMode.Digits && !history.HasSeen(digits.Key, now),
                    "Mixed mode failed to fall back to a fresh digit string after a restart.");
                history.RecordShown(digits.Key, now);
                var next = DeferralChallenge.Pick(ChallengeMode.Digits, new QuestionHistory(path), now);
                Assert(digits.Key != next.Key, "A previously shown number sequence returned after restarting.");

                DateTime eligible = now.AddMonths(3);
                history.RecordShown(firstQuiz, now.AddDays(1));
                Assert(history.HasSeen(firstQuiz, eligible.AddTicks(-1)) && !history.HasSeen(firstQuiz, eligible),
                    "A repeated view extended the window or the calendar-month expiry is wrong.");
                Assert(DeferralChallenge.Pick(ChallengeMode.Quiz, history, eligible).Mode == ChallengeMode.Quiz,
                    "Expired questions did not return to their preferred bank.");

                bool shown = false;
                bool registered = false;
                bool passed = DeferralChallenge.TryComplete(null, next,
                    delegate(Form form) { registered = !form.Visible; },
                    canShow: delegate { return false; }, onShown: delegate { shown = true; });
                Assert(registered && !passed && !shown && !history.HasSeen(next.Key, now),
                    "A challenge blocked by meeting protection was marked as shown.");

                File.WriteAllText(path, "<invalid history");
                var damaged = new QuestionHistory(path);
                damaged.RecordShown(digits.Key, now);
                Assert(damaged.PersistenceProblem && damaged.HasSeen(digits.Key, now) && File.ReadAllText(path) == "<invalid history",
                    "A damaged history was overwritten or stopped in-memory duplicate protection.");
                Console.WriteLine("Challenges: fresh picks, expanded quiz bank, exhaustion fallback, restart, expiry, and blocked-dialog guard passed.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        private static void CheckCountdownCheckpoint()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".xml");
            string diaryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".xml");
            var diary = new ActivityLog(diaryPath);
            var store = new CountdownStore(path);
            DateTime start = new DateTime(2026, 3, 12, 10, 0, 0, DateTimeKind.Local);
            try
            {
                var before = new ActivityEntry
                {
                    Id = Guid.NewGuid(), StartedAt = start, EndedAt = start.AddMinutes(16),
                    ActiveSeconds = 940, Category = "学习", Note = "保留这条备注",
                    WaterRecorded = true, WaterAmount = 0.5m, WaterUnit = WaterUnit.Cups, CupSizeMilliliters = 280,
                    Movement = Movement.Stretch, MovementMinutes = 4, MovementNote = "肩背拉伸"
                };
                diary.Save(before);
                ActivityEntry checkpointBlock = before.Copy();
                checkpointBlock.EndedAt = start.AddMinutes(17);
                checkpointBlock.ActiveSeconds = 1000;
                store.Save(new CountdownCheckpoint
                {
                    Phase = Phase.Work, SecondsLeft = 2000.25, WorkMinutes = 50,
                    ManualPauseUntil = DateTime.MaxValue, Block = checkpointBlock
                });
                var restored = new CountdownStore(path).Load();
                Assert(restored != null && restored.Phase == Phase.Work && restored.SecondsLeft == 2000.25 &&
                    restored.WorkMinutes == 50 && restored.ManualPauseUntil == DateTime.MaxValue &&
                    restored.Block.Id == before.Id && restored.Block.ActiveSeconds == 1000 && restored.WorkNoteBlockId == Guid.Empty,
                    "A restart lost working time, manual meeting pause, or current block identity.");
                var schedule = new BreakSchedule(50, 3);
                schedule.Resume(restored.Phase, restored.SecondsLeft);
                Assert(schedule.Phase == Phase.Work && schedule.SecondsLeft == 2000.25,
                    "Reloading counted elapsed wall time or reset the work timer.");

                var merged = CountdownStore.MergeBlock(restored.Block, diary.ReadAll().Single());
                Assert(merged.Id == before.Id && merged.Note == before.Note && merged.Category == before.Category &&
                    merged.ActiveSeconds == 1000 && merged.CupSizeMilliliters == 280 &&
                    merged.MovementMinutes == 4 && merged.MovementNote == "肩背拉伸" &&
                    merged.EndedAt == checkpointBlock.EndedAt, "Checkpoint lost previously saved activity details.");
                merged.ActiveSeconds += 120;
                diary.Save(merged);
                Assert(diary.ReadAll().Length == 1 && diary.ReadAll()[0].ActiveSeconds == 1120,
                    "Continuing the same block duplicated or lost timing statistics.");

                store.Save(new CountdownCheckpoint { Phase = Phase.Snooze, SecondsLeft = 94.5, WorkMinutes = 50 });
                restored = store.Load();
                schedule.Resume(restored.Phase, restored.SecondsLeft);
                Assert(schedule.Phase == Phase.Snooze && schedule.SecondsLeft == 94.5 && restored.Block == null,
                    "Snooze did not resume at the stored value.");
                schedule.Resume(Phase.Rest, 80);
                Assert(schedule.Phase == Phase.Snooze && schedule.SecondsLeft == 60,
                    "An already open rest would immediately restore a full-screen overlay on launch.");
                store.Save(new CountdownCheckpoint
                {
                    Phase = Phase.Rest, SecondsLeft = 0, WorkMinutes = 50,
                    Block = checkpointBlock, WorkNoteBlockId = before.Id
                });
                restored = new CountdownStore(path).Load();
                Assert(restored != null && restored.Phase == Phase.Rest && restored.SecondsLeft == 0 && restored.WorkNoteBlockId == before.Id,
                    "A finished rest lost its undischarged work-note gate after restart.");
                schedule.Resume(restored.Phase, restored.SecondsLeft);
                Expect(schedule, Phase.Snooze, 60);
                store.Save(new CountdownCheckpoint { Phase = Phase.Rest, SecondsLeft = 0, WorkMinutes = 50 });
                Assert(store.Load() == null, "A zero rest countdown without a work-note gate was accepted.");
                File.WriteAllText(path, "<countdown version=\"1\" phase=\"Work\" seconds=\"NaN\" workMinutes=\"50\" />");
                Assert(store.Load() == null && diary.ReadAll().Single().Note == before.Note,
                    "Malformed checkpoint was accepted or affected recorded history.");
            }
            finally
            {
                foreach (string file in new[] { path, diaryPath, diaryPath + ".lock" })
                    if (File.Exists(file))
                        File.Delete(file);
            }
            Console.WriteLine("Countdown: work/snooze continuity, manual pause, same-block totals, and invalid state passed.");
        }
        private static void CheckOverlays()
        {
            Screen[] screens = Screen.AllScreens;
            Assert(screens.Length > 0, "Windows enumerated no displays.");
            foreach (Screen screen in screens)
            {
                string label = screen.DeviceName;
                int snoozes = 0;
                int emergencies = 0;
                using (var overlay = new OverlayForm(screen.Bounds, screen.Primary,
                    delegate { snoozes++; }, delegate { }, delegate { emergencies++; }, delegate { }, delegate { }))
                {
                    Assert(!overlay.Visible, label + " began visible.");
                    IntPtr window = overlay.Handle;
                    Assert(!overlay.Visible && !IsWindowVisible(window), label + " became visible.");
                    Assert(overlay.TopMost && !overlay.ShowInTaskbar &&
                        overlay.FormBorderStyle == FormBorderStyle.None, label + " is not a full-screen overlay.");

                    NativeRectangle bounds;
                    Assert(GetWindowRect(window, out bounds), label + " native window bounds unavailable.");
                    Assert(bounds.ToRectangle() == screen.Bounds,
                        label + " window " + bounds.ToRectangle() + " differs from screen " + screen.Bounds);

                    IntPtr monitor = MonitorFromWindow(window, 0);
                    Assert(monitor != IntPtr.Zero, label + " window is outside active monitors.");
                    var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                    Assert(GetMonitorInfo(monitor, ref info), label + " native monitor information unavailable.");
                    Assert(info.Monitor.ToRectangle() == screen.Bounds &&
                        info.Work.ToRectangle() == screen.WorkingArea,
                        label + " Windows Forms and Win32 monitor geometry differ.");
                    Assert(AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(window), new IntPtr(-4)),
                        label + " overlay is not PerMonitorV2 aware.");
                    uint dpi = GetDpiForWindow(window);
                    uint monitorDpiX;
                    uint monitorDpiY;
                    Assert(GetDpiForMonitor(monitor, 0, out monitorDpiX, out monitorDpiY) == 0,
                        label + " effective monitor DPI unavailable.");
                    Assert(dpi > 0 && dpi == monitorDpiX && dpi == monitorDpiY,
                        label + " overlay DPI disagrees with effective monitor DPI.");
                    foreach (Control child in overlay.Controls)
                        Assert(overlay.ClientRectangle.Contains(child.Bounds),
                            label + " control is clipped: " + child.Text);
                    overlay.UpdateTime(99.1, 180);
                    Assert(overlay.Controls.OfType<Label>().Any(control => control.Text == "01:40"),
                        label + " countdown did not round up to 01:40.");
                    Panel track = overlay.Controls.OfType<Panel>().Single();
                    Assert(track.Controls[0].Width == (int)Math.Round(track.Width * 99.1 / 180),
                        label + " progress did not match the countdown.");
                    overlay.UpdateActions("趣味问答 · 章鱼有几颗心脏？", false, 3, 3);
                    var later = overlay.Controls.OfType<Button>().Single(button => button.Text == "稍后 5 分钟");
                    Assert(!later.Enabled, label + " exposed normal postponement before an answer.");
                    overlay.UpdateActions("趣味问答 · 章鱼有几颗心脏？", true, 3, 3);
                    Assert(later.Enabled, label + " did not unlock normal postponement after an answer.");
                    overlay.UpdateActions("趣味问答", true, 3, 3, workNotePending: true, restElapsed: true);
                    var record = overlay.Controls.Find("RecordWork", false).OfType<Button>().Single();
                    Assert(!later.Enabled && record.Text == "记录后返回桌面",
                        label + " exposed postponement before recording or lacked the return-to-desktop action.");
                    overlay.UpdateActions("趣味问答", true, 3, 3);
                    Assert(later.Enabled, label + " did not restore ordinary postponement after saving the work note.");
                    overlay.UpdateStanding(true, false);
                    var standing = overlay.Controls.Find("PlanStanding", false).OfType<LinkLabel>().Single();
                    var prompt = overlay.Controls.OfType<Label>().Single(control => control.AccessibleName == "休息挑战");
                    Assert(standing.Text.Contains("安排下一段") && standing.Bottom <= prompt.Top,
                        label + " standing suggestion clipped the rest challenge.");
                    overlay.UpdateStanding(false, true);
                    Assert(standing.Text.Contains("点击取消"), label + " planned standing block could not be cancelled.");
                    foreach (Control child in overlay.Controls)
                        Assert(overlay.ClientRectangle.Contains(child.Bounds),
                            label + " three-button state clipped: " + child.Text);
                    overlay.UpdateActions("趣味问答 · 章鱼有几颗心脏？", true, 0, 1);
                    Assert(!later.Enabled, label + " allowed a fourth ordinary postponement.");
                    foreach (Control child in overlay.Controls)
                        Assert(overlay.ClientRectangle.Contains(child.Bounds),
                            label + " exhausted-quota state clipped: " + child.Text);
                    var action = typeof(OverlayForm).GetMethod("ProcessCmdKey",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    Assert((bool)action.Invoke(overlay, new object[] { new Message(), Keys.Escape }) &&
                        snoozes == 0 && emergencies == 1, label + " Escape did not exclusively use emergency exit.");
                    var close = typeof(OverlayForm).GetMethod("OnFormClosing",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var closing = new FormClosingEventArgs(CloseReason.UserClosing, false);
                    close.Invoke(overlay, new object[] { closing });
                    Application.DoEvents();
                    Assert(closing.Cancel && snoozes == 1 && emergencies == 1,
                        label + " closing the overlay bypassed normal postponement checks.");
                    Console.WriteLine("{0}: {1}, {2} DPI, hidden HWND geometry and layout passed.",
                        label, bounds.ToRectangle(), dpi);
                }
            }
            Console.WriteLine("{0} local monitor(s) checked.", screens.Length);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
