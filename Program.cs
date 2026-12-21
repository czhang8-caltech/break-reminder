using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("起身休息")]
[assembly: System.Reflection.AssemblyProduct("Break Reminder")]
[assembly: System.Reflection.AssemblyDescription("多显示器休息提醒")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace BreakReminder
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var mutex = new Mutex(false, @"Local\BreakReminder.Desktop.v1"))
            {
                bool ownsMutex;
                try { ownsMutex = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { ownsMutex = true; }

                if (!ownsMutex)
                {
                    MessageBox.Show("起身休息已经在系统托盘里运行。", "起身休息",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                try
                {
                    using (var app = new ReminderApp())
                        Application.Run(app);
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }

    internal sealed class ReminderApp : ApplicationContext
    {
        private const int SnoozeSeconds = 5 * 60;
        private const int ActiveDeviceGraceSeconds = 8;
        private readonly BreakSchedule schedule;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly List<OverlayForm> overlays = new List<OverlayForm>();
        private readonly System.Windows.Forms.Timer timer;
        private readonly NotifyIcon tray;
        private readonly Icon icon;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem statusItem;
        private readonly ToolStripMenuItem resumeItem;
        private Preferences preferences;
        private MeetingMonitor monitor;
        private DateTime manualPauseUntil;
        private double lastTick;
        private double lastDeviceUse = double.NegativeInfinity;
        private volatile bool locked;
        private volatile bool disconnected;
        private volatile bool suspended;
        private int resetTick;
        private bool settingsOpen;
        private bool inputPaused;
        private string displayLayout;

        public ReminderApp()
        {
            preferences = Preferences.Load();
            schedule = new BreakSchedule(preferences.WorkMinutes, preferences.RestMinutes);

            statusItem = new ToolStripMenuItem { Enabled = false };
            resumeItem = new ToolStripMenuItem("恢复计时", null, delegate { ResumeManually(); });
            menu = new ContextMenuStrip();
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("立即休息", null, delegate { StartRestManually(); });
            menu.Items.Add("暂停一小时", null, delegate { PauseManually(); });
            menu.Items.Add(resumeItem);
            menu.Items.Add("设置…", null, delegate { OpenSettings(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { ExitThread(); });
            menu.Opening += delegate { Refresh(false); };

            icon = MakeTrayIcon();
            tray = new NotifyIcon { Icon = icon, ContextMenuStrip = menu, Text = "起身休息", Visible = true };
            tray.DoubleClick += delegate { OpenSettings(); };
            ConfigureMonitoring();
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            timer = new System.Windows.Forms.Timer { Interval = 250 };
            timer.Tick += delegate { Refresh(true); };
            lastTick = clock.Elapsed.TotalSeconds;
            Refresh(false);
            timer.Start();
        }

        private void ConfigureMonitoring()
        {
            if (preferences.PauseForDevices)
            {
                if (monitor == null)
                    monitor = new MeetingMonitor();
                return;
            }
            if (monitor != null)
            {
                monitor.Dispose();
                monitor = null;
            }
            lastDeviceUse = double.NegativeInfinity;
        }

        private void Refresh(bool advance)
        {
            double now = clock.Elapsed.TotalSeconds;
            double seconds = now - lastTick;
            if (advance)
                lastTick = now;
            if (Interlocked.Exchange(ref resetTick, 0) != 0)
            {
                lastTick = now;
                seconds = 0;
            }

            MeetingStatus devices = monitor == null ? null : monitor.Current;
            bool cameraActive = devices != null && devices.CameraActive;
            bool micActive = devices != null && devices.MicrophoneActive;
            if (cameraActive || micActive)
                lastDeviceUse = now;

            bool devicePause = now - lastDeviceUse < ActiveDeviceGraceSeconds;
            bool manualPause = manualPauseUntil > DateTime.UtcNow;
            bool sessionPause = locked || disconnected || suspended;
            bool inputPause = schedule.Phase != Phase.Rest && InputIdle.IsIdle(preferences.IdleMinutes) == true;
            if (inputPaused && !inputPause)
            {
                lastTick = now;
                seconds = 0;
            }
            inputPaused = inputPause;
            bool paused = devicePause || manualPause || sessionPause || inputPause || settingsOpen;
            if (devicePause && schedule.Phase == Phase.Rest)
                schedule.Snooze(60);

            // Discard a discontinuity if Windows did not deliver a power notification.
            if (advance && seconds <= 4)
                schedule.Advance(seconds, paused);

            if (schedule.Phase == Phase.Rest && !paused)
                DisplayRest();
            else
                ClearOverlays();

            string remaining = FormatTime(schedule.SecondsLeft);
            string status;
            if (cameraActive && micActive)
                status = "已暂停 · 摄像头和麦克风使用中";
            else if (cameraActive)
                status = "已暂停 · 摄像头使用中";
            else if (micActive)
                status = "已暂停 · 麦克风使用中";
            else if (devicePause)
                status = "设备空闲后即将继续";
            else if (manualPause)
                status = "已暂停至 " + manualPauseUntil.ToLocalTime().ToString("HH:mm");
            else if (sessionPause || settingsOpen)
                status = "计时已暂停";
            else if (inputPause)
                status = "已暂停 · 键鼠无操作";
            else if (schedule.Phase == Phase.Rest)
                status = "休息剩余 " + remaining;
            else
                status = "距下次休息 " + remaining;

            string menuText = status;
            if (devices != null && (!devices.CameraAvailable || !devices.MicrophoneAvailable))
            {
                string unavailable = !devices.CameraAvailable && !devices.MicrophoneAvailable
                    ? "设备" : !devices.CameraAvailable ? "摄像头" : "麦克风";
                menuText += Environment.NewLine + unavailable + "检测暂不可用";
            }
            if (statusItem.Text != menuText)
                statusItem.Text = menuText;
            string text = "起身休息 · " + status;
            if (tray.Text != text)
                tray.Text = text;
            resumeItem.Enabled = manualPause;
        }

        private void DisplayRest()
        {
            Screen[] screens = Screen.AllScreens.OrderBy(s => s.DeviceName, StringComparer.Ordinal).ToArray();
            string layout = string.Join("|", screens.Select(screen => screen.DeviceName + screen.Bounds));
            if (layout != displayLayout)
            {
                ClearOverlays();
                Rectangle activeBounds = Screen.FromPoint(Cursor.Position).Bounds;
                try
                {
                    foreach (Screen screen in screens.OrderBy(s => s.Bounds == activeBounds))
                    {
                        Rectangle bounds = screen.Bounds;
                        var overlay = new OverlayForm(bounds, bounds == activeBounds, Snooze, FinishRest);
                        overlays.Add(overlay);
                        overlay.UpdateTime(schedule.SecondsLeft, schedule.RestSeconds);
                        overlay.Show();
                        overlay.Bounds = bounds;
                    }
                    displayLayout = layout;
                }
                catch (Exception ex)
                {
                    if (!(ex is InvalidOperationException) && !(ex is System.ComponentModel.Win32Exception))
                        throw;
                    ClearOverlays();
                    schedule.Snooze(SnoozeSeconds);
                    tray.ShowBalloonTip(3000, "起身休息", "暂时无法显示全屏提醒，5 分钟后重试。", ToolTipIcon.Warning);
                }
            }
            foreach (OverlayForm overlay in overlays)
                overlay.UpdateTime(schedule.SecondsLeft, schedule.RestSeconds);
        }

        private void ClearOverlays()
        {
            foreach (OverlayForm overlay in overlays)
                overlay.Dispose();
            overlays.Clear();
            displayLayout = null;
        }

        private void StartRestManually()
        {
            if (schedule.Phase == Phase.Rest)
                return;
            Refresh(false);
            if (locked || disconnected || suspended || manualPauseUntil > DateTime.UtcNow ||
                clock.Elapsed.TotalSeconds - lastDeviceUse < ActiveDeviceGraceSeconds)
            {
                tray.ShowBalloonTip(3000, "起身休息", "计时已暂停，恢复后可立即休息。", ToolTipIcon.Info);
                return;
            }
            schedule.StartRest();
            ResetElapsed();
            Refresh(false);
        }

        private void PauseManually()
        {
            manualPauseUntil = DateTime.UtcNow.AddHours(1);
            ResetElapsed();
            Refresh(false);
        }

        private void ResumeManually()
        {
            manualPauseUntil = DateTime.MinValue;
            ResetElapsed();
            Refresh(false);
        }

        private void Snooze()
        {
            if (schedule.Phase != Phase.Rest)
                return;
            schedule.Snooze(SnoozeSeconds);
            ResetElapsed();
            Refresh(false);
        }

        private void FinishRest()
        {
            if (schedule.Phase != Phase.Rest)
                return;
            schedule.Finish();
            ResetElapsed();
            Refresh(false);
        }

        private void OpenSettings()
        {
            if (settingsOpen)
                return;
            settingsOpen = true;
            Refresh(false);
            try
            {
                bool startup = Preferences.StartsAtLogin();
                using (var form = new SettingsForm(preferences, startup))
                {
                    if (form.ShowDialog() != DialogResult.OK)
                        return;
                    Preferences next = form.GetPreferences();
                    next.Save();
                    preferences = next;
                    schedule.Configure(next.WorkMinutes, next.RestMinutes);
                    ConfigureMonitoring();
                    if (startup != form.StartsAtLogin)
                        ChangeStartup(form.StartsAtLogin);
                }
            }
            catch (Exception ex)
            {
                if (!(ex is System.IO.IOException) && !(ex is UnauthorizedAccessException) &&
                    !(ex is System.Security.SecurityException))
                    throw;
                MessageBox.Show("无法读取或保存设置。\n" + ex.Message, "起身休息",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                settingsOpen = false;
                ResetElapsed();
                Refresh(false);
            }
        }

        private static void ChangeStartup(bool enabled)
        {
            try { Preferences.SetStartAtLogin(enabled, Application.ExecutablePath); }
            catch (Exception ex)
            {
                if (!(ex is System.IO.IOException) && !(ex is UnauthorizedAccessException) &&
                    !(ex is System.Security.SecurityException))
                    throw;
                MessageBox.Show("计时设置已保存，开机启动设置未能更新。\n" + ex.Message, "起身休息",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            switch (e.Reason)
            {
                case SessionSwitchReason.SessionLock: locked = true; break;
                case SessionSwitchReason.SessionUnlock: locked = false; break;
                case SessionSwitchReason.ConsoleDisconnect:
                case SessionSwitchReason.RemoteDisconnect: disconnected = true; break;
                case SessionSwitchReason.ConsoleConnect:
                case SessionSwitchReason.RemoteConnect: disconnected = false; break;
                default: return;
            }
            ResetElapsed();
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            switch (e.Mode)
            {
                case PowerModes.Suspend: suspended = true; break;
                case PowerModes.Resume: suspended = false; break;
                default: return;
            }
            ResetElapsed();
        }

        private void ResetElapsed() { Interlocked.Exchange(ref resetTick, 1); }

        private static string FormatTime(double seconds)
        {
            int whole = Math.Max(0, (int)Math.Ceiling(seconds));
            return (whole / 60).ToString(CultureInfo.InvariantCulture) + ":" +
                (whole % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                SystemEvents.SessionSwitch -= OnSessionSwitch;
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                ClearOverlays();
                if (monitor != null)
                    monitor.Dispose();
                tray.Visible = false;
                tray.Dispose();
                menu.Dispose();
                icon.Dispose();
            }
            base.Dispose(disposing);
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr handle);

        private static Icon MakeTrayIcon()
        {
            using (var image = new Bitmap(32, 32))
            using (var drawing = Graphics.FromImage(image))
            using (var ring = new Pen(Color.FromArgb(158, 234, 202), 3.4f))
            using (var fill = new SolidBrush(Color.FromArgb(16, 31, 37)))
            {
                drawing.SmoothingMode = SmoothingMode.AntiAlias;
                drawing.FillEllipse(fill, 1, 1, 30, 30);
                drawing.DrawEllipse(ring, 4, 4, 24, 24);
                ring.StartCap = ring.EndCap = LineCap.Round;
                drawing.DrawLines(ring, new[] { new Point(16, 8), new Point(16, 16), new Point(21, 19) });
                IntPtr handle = image.GetHicon();
                try
                {
                    using (Icon temporary = Icon.FromHandle(handle))
                        return (Icon)temporary.Clone();
                }
                finally { DestroyIcon(handle); }
            }
        }
    }
}
