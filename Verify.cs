using System;
using System.Drawing;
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
                CheckInputIdle();
                CheckSettings();
                CheckPreferenceFile();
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
            Assert(defaults.WorkMinutes == 50 && defaults.RestMinutes == 3 && defaults.IdleMinutes == 5 &&
                defaults.PauseForDevices, "Default preferences differ from the expected timing and pause options.");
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
            Console.WriteLine("Schedule: defaults, pause/resume, completion, snooze, and reconfiguration passed.");
        }

        private static void Expect(BreakSchedule schedule, Phase phase, double seconds)
        {
            Assert(schedule.Phase == phase && schedule.SecondsLeft == seconds,
                string.Format("Expected {0} with {1} seconds, got {2} with {3} seconds.",
                    phase, seconds, schedule.Phase, schedule.SecondsLeft));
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

        private static void CheckSettings()
        {
            var preferences = new Preferences
            {
                WorkMinutes = 35, RestMinutes = 4, IdleMinutes = 12, PauseForDevices = false
            };
            using (var settings = new SettingsForm(preferences, false))
            {
                Assert(!settings.Visible, "Settings appeared during verification.");
                var layout = settings.Controls.OfType<TableLayoutPanel>().Single();
                var values = layout.Controls.OfType<NumericUpDown>().ToArray();
                var toggles = layout.Controls.OfType<CheckBox>().ToArray();
                Assert(values.Length == 3 && values[0].Value == 35 && values[1].Value == 4 &&
                    values[2].Value == 12, "Settings did not initialize the three time controls.");
                Assert(values[0].Minimum == 1 && values[0].Maximum == Preferences.MaxWorkMinutes &&
                    values[1].Minimum == 1 && values[1].Maximum == Preferences.MaxRestMinutes &&
                    values[2].Minimum == 0 && values[2].Maximum == Preferences.MaxIdleMinutes,
                    "Settings have unexpected time limits.");
                Assert(toggles.Length == 2 && !toggles[0].Checked && !toggles[1].Checked,
                    "Settings did not initialize the two toggles.");
                values[0].Value = 45;
                values[1].Value = 8;
                values[2].Value = 0;
                toggles[0].Checked = true;
                toggles[1].Checked = true;
                Preferences changed = settings.GetPreferences();
                Assert(changed.WorkMinutes == 45 && changed.RestMinutes == 8 && changed.IdleMinutes == 0 &&
                    changed.PauseForDevices && settings.StartsAtLogin, "Settings values did not round-trip in memory.");
                Assert(settings.AcceptButton.DialogResult == DialogResult.OK &&
                    settings.CancelButton.DialogResult == DialogResult.Cancel,
                    "Settings accept and cancel actions are not set.");
            }
            Console.WriteLine("Settings: initial values, limits, edits, and dialog actions passed.");
        }

        private static void CheckPreferenceFile()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Verify-" + Guid.NewGuid() + ".xml");
            try
            {
                Preferences missing = Preferences.Load(path);
                Assert(missing.WorkMinutes == 50 && missing.RestMinutes == 3 && missing.IdleMinutes == 5 &&
                    missing.PauseForDevices,
                    "Missing settings did not load the defaults.");
                var settings = new Preferences
                {
                    WorkMinutes = 35, RestMinutes = 4, IdleMinutes = 12, PauseForDevices = false
                };
                settings.Save(path);
                Preferences saved = Preferences.Load(path);
                Assert(saved.WorkMinutes == 35 && saved.RestMinutes == 4 && saved.IdleMinutes == 12 &&
                    !saved.PauseForDevices,
                    "The initial settings save did not round-trip.");
                settings.WorkMinutes = 70;
                settings.RestMinutes = 6;
                settings.IdleMinutes = 0;
                settings.PauseForDevices = true;
                settings.Save(path);
                saved = Preferences.Load(path);
                Assert(saved.WorkMinutes == 70 && saved.RestMinutes == 6 && saved.IdleMinutes == 0 &&
                    saved.PauseForDevices,
                    "The replacement settings save did not round-trip.");
                File.WriteAllText(path, "<breakReminder workMinutes=\"0\" restMinutes=\"7\" />");
                saved = Preferences.Load(path);
                Assert(saved.WorkMinutes == 50 && saved.RestMinutes == 7 && saved.IdleMinutes == 5 &&
                    saved.PauseForDevices,
                    "Invalid settings did not fall back individually.");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            Console.WriteLine("Preferences: defaults, save, replacement, and invalid values passed.");
        }

        private static void CheckOverlays()
        {
            Screen[] screens = Screen.AllScreens;
            Assert(screens.Length > 0, "Windows enumerated no displays.");
            foreach (Screen screen in screens)
            {
                string label = screen.DeviceName;
                using (var overlay = new OverlayForm(screen.Bounds, screen.Primary, delegate { }, delegate { }))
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
