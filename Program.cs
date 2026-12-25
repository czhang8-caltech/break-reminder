using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("起身休息")]
[assembly: System.Reflection.AssemblyProduct("Break Reminder")]
[assembly: System.Reflection.AssemblyDescription("多显示器休息提醒")]
[assembly: System.Reflection.AssemblyVersion("1.7.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.7.0.0")]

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
                    return;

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
        private readonly BreakSchedule schedule;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly List<OverlayForm> overlays = new List<OverlayForm>();
        private readonly System.Windows.Forms.Timer timer;
        private readonly NotifyIcon tray;
        private readonly Icon icon;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem statusItem;
        private readonly ToolStripMenuItem resumeItem;
        private readonly ToolStripMenuItem restNowItem;
        private readonly ToolStripMenuItem recordRestItem;
        private readonly ToolStripMenuItem editLastItem;
        private readonly ToolStripMenuItem standingItem;
        private readonly DeferralPolicy deferrals = new DeferralPolicy();
        private readonly EmergencyExitLimit emergencyExits = new EmergencyExitLimit();
        private readonly QuizStreak quiz = new QuizStreak();
        private readonly QuestionHistory questionHistory = new QuestionHistory();
        private readonly MeetingProtection meeting = new MeetingProtection();
        private readonly ActivityLog activity = new ActivityLog();
        private readonly CountdownStore countdown = new CountdownStore();
        private readonly CategoryCatalog categories = new CategoryCatalog();
        private readonly StandingTracker standing = new StandingTracker();
        private readonly Dictionary<Guid, ActivityEntry> unsavedActivity = new Dictionary<Guid, ActivityEntry>();
        private Preferences preferences;
        private ActivityEntry currentBlock;
        private ActivityEntry mostRecentBlock;
        private ActivityEntry requiredWorkRecord;
        private ActivityEntry pendingRestRecord;
        private ActivityEntry interruptedWorkDraft;
        private ActivityEntry interruptedRestDraft;
        private MeetingMonitor monitor;
        private DateTime manualPauseUntil;
        private double lastTick;
        private volatile bool locked;
        private volatile bool disconnected;
        private volatile bool suspended;
        private int resetTick;
        private int resetMeeting;
        private bool settingsOpen;
        private bool restDialogOpen;
        private bool countRestDuringDialog;
        private Form restDialog;
        private ActivityEditorMode restEditorMode;
        private DeferralChallenge.Round restChallenge;
        private bool challengeCompleted;
        private bool inputPaused;
        private bool overlayDisplayFailed;
        private bool countdownDirty;
        private bool countdownSaveFailed;
        private bool categoryHistoryImported;
        private bool categoryPersistenceProblem;
        private double nextCountdownCheckpoint;
        private bool exiting;
        private string displayLayout;

        private bool WaitingForWorkNote
        {
            get { return requiredWorkRecord != null && string.IsNullOrWhiteSpace(requiredWorkRecord.Note); }
        }

        public ReminderApp()
        {
            preferences = Preferences.Load();
            schedule = new BreakSchedule(preferences.WorkMinutes, preferences.RestMinutes);
            if (!RestoreCountdown() || preferences.StandingGoal == 0)
                standing.ResetCurrentWork();

            statusItem = new ToolStripMenuItem { Enabled = false };
            resumeItem = new ToolStripMenuItem("恢复计时", null, delegate { ResumeManually(); });
            recordRestItem = new ToolStripMenuItem("记录刚才休息的运动和饮水…", null, delegate { EditCompletedRest(); });
            editLastItem = new ToolStripMenuItem("补记最近一轮…", null, delegate { EditLastBlock(); });
            restNowItem = new ToolStripMenuItem("立即休息", null, delegate { StartRestManually(); });
            standingItem = new ToolStripMenuItem("这段站立办公", null, delegate { ToggleStandingMode(false); });
            menu = new ContextMenuStrip();
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(restNowItem);
            menu.Items.Add(standingItem);
            menu.Items.Add("暂停一小时", null, delegate { PauseManually(); });
            menu.Items.Add("暂停至手动恢复", null, delegate { PauseManually(true); });
            menu.Items.Add(resumeItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("活动回顾（日／周／月）…", null, delegate { OpenReview(); });
            menu.Items.Add(recordRestItem);
            menu.Items.Add(editLastItem);
            menu.Items.Add("管理活动分类…", null, delegate { OpenCategoryManager(); });
            menu.Items.Add("设置…", null, delegate { OpenSettings(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { ExitWithActivity(); });
            menu.Opening += delegate { Refresh(false); };

            icon = MakeTrayIcon();
            tray = new NotifyIcon { Icon = icon, ContextMenuStrip = menu, Text = "起身休息", Visible = true };
            tray.DoubleClick += delegate { OpenSettings(); };
            RestartMeetingMonitor();
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            timer = new System.Windows.Forms.Timer { Interval = 250 };
            timer.Tick += delegate { Refresh(true); };
            lastTick = clock.Elapsed.TotalSeconds;
            Refresh(false);
            timer.Start();
        }

        private void RestartMeetingMonitor()
        {
            if (monitor != null)
                monitor.Dispose();
            long now = Stopwatch.GetTimestamp();
            meeting.Reset(now);
            if (schedule.Phase == Phase.Rest)
                meeting.BeginRestCheck(now);
            monitor = new MeetingMonitor();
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

            bool manualPause = manualPauseUntil > DateTime.UtcNow;
            bool sessionPause = locked || disconnected || suspended;
            if (!sessionPause && Interlocked.Exchange(ref resetMeeting, 0) != 0)
                RestartMeetingMonitor();
            var devices = monitor.Current;
            MeetingHold deviceHold = meeting.Evaluate(devices, Stopwatch.GetTimestamp());
            bool devicePause = deviceHold != MeetingHold.Clear;
            bool inputPause = schedule.Phase != Phase.Rest && InputIdle.IsIdle(preferences.IdleMinutes) == true;
            if (inputPaused && !inputPause)
            {
                lastTick = now;
                seconds = 0;
            }
            inputPaused = inputPause;
            bool paused = devicePause || manualPause || sessionPause || inputPause || settingsOpen;
            if (schedule.Phase == Phase.Rest && (devicePause || sessionPause || manualPause))
                InterruptRest(devicePause);
            else if (restDialogOpen && restDialog is ActivityEditor && (devicePause || sessionPause || manualPause))
                InterruptRest(false);

            // Discard a discontinuity if Windows did not deliver a power notification.
            bool waitingForRestCheck = schedule.Phase == Phase.Rest && !CanPresentRest();
            bool restShown = schedule.Phase != Phase.Rest || displayLayout != null;
            if (advance && seconds > 0 && seconds <= 4 && !paused && !waitingForRestCheck &&
                restShown && (!restDialogOpen || countRestDuringDialog))
                AdvanceSchedule(seconds);

            if (!restDialogOpen)
            {
                if (schedule.Phase == Phase.Rest && !paused && CanPresentRest())
                    DisplayRest();
                else
                    ClearOverlays();
            }
            else if (countRestDuringDialog && schedule.Phase == Phase.Rest && !paused)
            {
                foreach (OverlayForm overlay in overlays)
                {
                    overlay.UpdateTime(schedule.SecondsLeft, schedule.RestSeconds);
                    if (restDialog is ActivityEditor)
                        UpdateOverlayActions(overlay);
                }
            }

            string remaining = FormatTime(schedule.SecondsLeft);
            string status;
            if (manualPause)
                status = manualPauseUntil == DateTime.MaxValue ? "已手动暂停 · 等待恢复" :
                    "已暂停至 " + manualPauseUntil.ToLocalTime().ToString("HH:mm");
            else if (deviceHold == MeetingHold.InUse)
                status = devices.CameraActive && devices.MicrophoneActive ? "已暂停 · 摄像头和麦克风使用中" :
                    (devices.CameraActive ? "已暂停 · 摄像头使用中" : "已暂停 · 麦克风使用中");
            else if (deviceHold == MeetingHold.Unavailable)
                status = "会议保护 · 设备状态待确认";
            else if (deviceHold == MeetingHold.QuietPeriod || waitingForRestCheck)
                status = "会议保护 · 正在确认设备空闲";
            else if (sessionPause || settingsOpen)
                status = "计时已暂停";
            else if (inputPause)
                status = "已暂停 · 键鼠无操作";
            else if (schedule.Phase == Phase.Rest)
                status = WaitingForWorkNote && schedule.SecondsLeft <= 0
                    ? "休息时间已到 · 等待工作记录" : "休息剩余 " + remaining;
            else
                status = "距下次休息 " + remaining;

            string menuText = status + Environment.NewLine + GetQuizSummary();
            if (devices != null && (!devices.CameraAvailable || !devices.MicrophoneAvailable))
            {
                string unavailable = !devices.CameraAvailable && !devices.MicrophoneAvailable
                    ? "设备" : !devices.CameraAvailable ? "摄像头" : "麦克风";
                menuText += Environment.NewLine + unavailable + "检测暂不可用";
            }
            if (unsavedActivity.Count > 0)
                menuText += Environment.NewLine + "有活动记录待保存";
            if (deferrals.PersistenceProblem || emergencyExits.PersistenceProblem)
                menuText += Environment.NewLine + "有退出额度暂不能跨重启保存";
            if (quiz.PersistenceProblem)
                menuText += Environment.NewLine + "答题连胜待保存";
            if (questionHistory.PersistenceProblem)
                menuText += Environment.NewLine + "出题记录暂不能跨重启保存";
            if (countdownSaveFailed)
                menuText += Environment.NewLine + "剩余计时待保存";
            if (categoryPersistenceProblem)
                menuText += Environment.NewLine + "分类列表暂无法保存或读取";
            if (standing.PersistenceProblem)
                menuText += Environment.NewLine + "站立办公记录待保存";
            bool standEnabled = preferences.StandingGoal > 0;
            if (standEnabled)
                menuText += Environment.NewLine + string.Format("今日站立办公 {0}/{1} 段",
                    standing.CompletedStanding(DateTime.Today), preferences.StandingGoal);
            if (overlayDisplayFailed)
                menuText += Environment.NewLine + "全屏提醒显示失败，将稍后重试";
            bool restRecordReady = preferences.TrackActivity && pendingRestRecord != null && schedule.Phase == Phase.Work;
            if (restRecordReady)
                menuText += Environment.NewLine + "休息结束 · 可补记运动和饮水";
            if (statusItem.Text != menuText)
                statusItem.Text = menuText;
            string text = "起身休息 · " + status + (restRecordReady ? " · 休息待记录" : "");
            if (tray.Text != text)
                tray.Text = text;
            resumeItem.Enabled = manualPause;
            restNowItem.Enabled = !devicePause && !sessionPause && !manualPause && schedule.Phase != Phase.Rest;
            bool inWork = schedule.Phase == Phase.Work;
            standingItem.Available = standEnabled;
            standingItem.Enabled = !devicePause && !sessionPause && !manualPause && !settingsOpen && !restDialogOpen;
            standingItem.Text = inWork ? "这段站立办公" : "下一段站立办公";
            standingItem.Checked = inWork ? standing.CurrentStanding : standing.NextStanding;
            recordRestItem.Available = restRecordReady;
            recordRestItem.Enabled = !devicePause && !sessionPause && !manualPause && !settingsOpen && !restDialogOpen;
            editLastItem.Enabled = preferences.TrackActivity &&
                (requiredWorkRecord == null || (!devicePause && !sessionPause && !manualPause));
            editLastItem.Text = WaitingForWorkNote ? "记录刚才的工作…" :
                interruptedWorkDraft != null || interruptedRestDraft != null ? "继续填写活动记录…" : "补记最近一轮…";
            if (advance && countdownDirty && now >= nextCountdownCheckpoint &&
                (schedule.Phase != Phase.Rest || manualPause) && !restDialogOpen && overlays.Count == 0)
                SaveCountdown();
        }

        private bool CanPresentRest()
        {
            return !locked && !disconnected && !suspended && manualPauseUntil <= DateTime.UtcNow &&
                meeting.CanPresentRest(monitor.Current, Stopwatch.GetTimestamp());
        }

        private void InterruptRest(bool deferUntilAfterMeeting)
        {
            bool hadOverlay = overlays.Any(overlay => overlay.Visible);
            var editor = restDialog as ActivityEditor;
            if (editor != null && !editor.IsDisposed && editor.Visible && editor.DialogResult == DialogResult.None)
            {
                if (restEditorMode == ActivityEditorMode.WorkOnly)
                    interruptedWorkDraft = editor.CaptureDraft();
                else if (restEditorMode == ActivityEditorMode.RestOnly)
                    interruptedRestDraft = editor.CaptureDraft();
            }
            if (restDialog != null && !restDialog.IsDisposed)
            {
                restDialog.DialogResult = DialogResult.Cancel;
                restDialog.Hide();
            }
            foreach (OverlayForm overlay in overlays)
                overlay.Hide();
            if (!restDialogOpen)
                ClearOverlays();
            if (hadOverlay && deferUntilAfterMeeting)
            {
                schedule.Snooze(60);
                ResetChallenge();
            }
        }

        private void AdvanceSchedule(double seconds)
        {
            Phase before = schedule.Phase;
            double previousSeconds = schedule.SecondsLeft;
            if (preferences.TrackActivity && before != Phase.Rest)
            {
                DateTime now = DateTime.Now;
                if (currentBlock != null && currentBlock.EndedAt.Date != now.Date)
                {
                    SaveCurrentBlock();
                    currentBlock = null;
                }
                var block = EnsureBlock();
                block.ActiveSeconds += Math.Min(seconds, schedule.SecondsLeft);
                block.EndedAt = now;
            }
            schedule.Advance(seconds, false, holdRestCompletion: WaitingForWorkNote);
            countdownDirty |= before != schedule.Phase || previousSeconds != schedule.SecondsLeft;
            if (before != Phase.Rest && schedule.Phase == Phase.Rest)
            {
                if (before == Phase.Work)
                {
                    requiredWorkRecord = preferences.TrackActivity ? currentBlock : null;
                    if (preferences.StandingGoal > 0)
                        standing.CompleteWork(DateTime.Now);
                }
                meeting.BeginRestCheck(Stopwatch.GetTimestamp());
                SaveCurrentBlock();
                if (requiredWorkRecord != null)
                    SaveCountdown();
            }
            else if (before == Phase.Rest && schedule.Phase == Phase.Work)
                CompleteRest();
            else if (before == Phase.Rest && previousSeconds > 0 && schedule.SecondsLeft <= 0 && WaitingForWorkNote)
                SaveCountdown();
        }

        private void CompleteRest()
        {
            standing.StartNextWork(DateTime.Now);
            deferrals.CompleteRest();
            ResetChallenge();
            if (restDialog != null && !restDialog.IsDisposed)
                restDialog.DialogResult = DialogResult.Cancel;
            if (preferences.TrackActivity)
            {
                var block = WorkRecordForRest();
                block.RestCompleted = true;
                SaveActivity(block);
                pendingRestRecord = block.Copy();
            }
            currentBlock = null;
            requiredWorkRecord = null;
            RequestCountdownCheckpoint();
        }

        private bool RestoreCountdown()
        {
            var checkpoint = countdown.Load();
            if (checkpoint == null)
                return false;
            manualPauseUntil = checkpoint.ManualPauseUntil;
            if (checkpoint.Phase == Phase.Work && checkpoint.WorkMinutes != preferences.WorkMinutes)
                return false;

            var block = checkpoint.Block;
            if (preferences.TrackActivity && (block != null || checkpoint.WorkNoteBlockId != Guid.Empty))
            {
                ActivityEntry[] entries = new ActivityEntry[0];
                try { entries = activity.ReadAll(); }
                catch (Exception ex)
                {
                    if (!IsActivityFileError(ex))
                        throw;
                }
                var workRecord = entries.FirstOrDefault(entry => entry.Id == checkpoint.WorkNoteBlockId);
                var saved = block == null ? null : entries.FirstOrDefault(entry => entry.Id == block.Id);
                // A newer completed rest makes an older in-progress checkpoint obsolete.
                if ((saved != null && saved.RestCompleted) || (workRecord != null && workRecord.RestCompleted))
                    return false;
                if (block != null)
                {
                    var merged = CountdownStore.MergeBlock(block, saved);
                    if (merged.Id == checkpoint.WorkNoteBlockId)
                        workRecord = merged;
                    if (merged.EndedAt.Date == DateTime.Today)
                    {
                        currentBlock = merged;
                        mostRecentBlock = merged.Copy();
                    }
                    else if (merged.ActiveSeconds >= 1 && (saved == null || merged.ActiveSeconds > saved.ActiveSeconds))
                        SaveActivity(merged);
                }
                requiredWorkRecord = workRecord;
            }
            schedule.Resume(checkpoint.Phase, checkpoint.SecondsLeft);
            RequestCountdownCheckpoint();
            return true;
        }

        private void RequestCountdownCheckpoint()
        {
            countdownDirty = true;
            nextCountdownCheckpoint = 0;
        }

        private void SaveCountdown()
        {
            try
            {
                countdown.Save(new CountdownCheckpoint
                {
                    Phase = schedule.Phase, SecondsLeft = schedule.SecondsLeft,
                    WorkMinutes = preferences.WorkMinutes, ManualPauseUntil = manualPauseUntil, Block = currentBlock,
                    WorkNoteBlockId = requiredWorkRecord == null ? Guid.Empty : requiredWorkRecord.Id
                });
                countdownDirty = false;
                countdownSaveFailed = false;
            }
            catch (Exception ex)
            {
                if (!IsActivityFileError(ex))
                    throw;
                countdownSaveFailed = true;
            }
            nextCountdownCheckpoint = clock.Elapsed.TotalSeconds + 15;
        }

        private void DisplayRest()
        {
            if (restChallenge == null)
                restChallenge = DeferralChallenge.Pick(preferences.Challenge, questionHistory);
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
                        var overlay = new OverlayForm(bounds, bounds == activeBounds, Snooze, StartChallenge,
                            delegate { TryEmergencyClose(); },
                            preferences.TrackActivity ? (Action)EditCurrentBlock : null, delegate { ToggleStandingMode(true); });
                        overlays.Add(overlay);
                        overlay.UpdateTime(schedule.SecondsLeft, schedule.RestSeconds);
                        UpdateOverlayActions(overlay);
                        if (!CanPresentRest())
                        {
                            InterruptRest(true);
                            return;
                        }
                        overlay.Show();
                        overlay.Bounds = bounds;
                    }
                    if (!CanPresentRest())
                    {
                        InterruptRest(true);
                        return;
                    }
                    displayLayout = layout;
                    overlayDisplayFailed = false;
                }
                catch (Exception ex)
                {
                    if (!(ex is InvalidOperationException) && !(ex is System.ComponentModel.Win32Exception))
                        throw;
                    ClearOverlays();
                    schedule.Snooze(SnoozeSeconds);
                    ResetChallenge();
                    RequestCountdownCheckpoint();
                    overlayDisplayFailed = true;
                }
            }
            foreach (OverlayForm overlay in overlays)
            {
                overlay.UpdateTime(schedule.SecondsLeft, schedule.RestSeconds);
                UpdateOverlayActions(overlay);
            }
        }

        private void UpdateOverlayActions(OverlayForm overlay, bool answering = false)
        {
            overlay.UpdateActions(ChallengeTitle(restChallenge.Mode), challengeCompleted, deferrals.Remaining,
                emergencyExits.Remaining(preferences.EmergencyDailyLimit), answering, GetQuizSummary(),
                workNotePending: WaitingForWorkNote, restElapsed: schedule.SecondsLeft <= 0);
            bool enabled = preferences.StandingGoal > 0;
            overlay.UpdateStanding(enabled && standing.ShouldSuggest(DateTime.Today, preferences.StandingGoal),
                enabled && standing.NextStanding);
        }

        private static string ChallengeTitle(ChallengeMode mode)
        {
            switch (mode)
            {
                case ChallengeMode.Quiz: return "趣味问答";
                case ChallengeMode.Vocabulary: return "英语单词";
                case ChallengeMode.Poetry: return "古诗闪记";
                default: return "随机数字";
            }
        }

        private string GetQuizSummary()
        {
            return "Quiz 首答连胜 " + quiz.Current + " · 最高 " + quiz.Best;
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
            if (IsSystemOrDevicePaused())
                return;
            schedule.StartRest();
            if (preferences.StandingGoal > 0)
                standing.BeginManualRest();
            meeting.BeginRestCheck(Stopwatch.GetTimestamp());
            if (currentBlock != null)
                SaveCurrentBlock();
            ResetElapsed();
            Refresh(false);
        }

        private void ToggleStandingMode(bool fromOverlay)
        {
            if (preferences.StandingGoal == 0 || settingsOpen || restDialogOpen || IsSystemOrDevicePaused())
                return;
            if (fromOverlay && (schedule.Phase != Phase.Rest || displayLayout == null || !CanPresentRest()))
                return;
            if (schedule.Phase == Phase.Work)
                standing.SetCurrentStanding(!standing.CurrentStanding);
            else
                standing.SetNextStanding(!standing.NextStanding);
            Refresh(false);
        }

        private void PauseManually(bool untilResumed = false)
        {
            manualPauseUntil = untilResumed ? DateTime.MaxValue : DateTime.UtcNow.AddHours(1);
            RequestCountdownCheckpoint();
            ResetElapsed();
            Refresh(false);
        }

        private void ResumeManually()
        {
            manualPauseUntil = DateTime.MinValue;
            RequestCountdownCheckpoint();
            ResetElapsed();
            Refresh(false);
        }

        private void Snooze()
        {
            if (schedule.Phase != Phase.Rest || restDialogOpen || WaitingForWorkNote || schedule.SecondsLeft <= 0 || IsSystemOrDevicePaused())
                return;
            if (deferrals.TryUse(challengeCompleted))
                RecordDeferral();
        }

        private void StartChallenge()
        {
            if (schedule.Phase != Phase.Rest || restDialogOpen || displayLayout == null || restChallenge == null || !CanPresentRest())
                return;
            var round = restChallenge;
            foreach (OverlayForm overlay in overlays)
                UpdateOverlayActions(overlay, true);
            RunRestDialog(delegate
            {
                bool shown = false;
                bool passed = DeferralChallenge.TryComplete(FindOverlayOwner(), round,
                    delegate(Form form) { restDialog = form; }, true, TryEmergencyClose, quiz.Record, CanPresentRest,
                    delegate
                    {
                        shown = true;
                        questionHistory.RecordShown(round.Key, DateTime.UtcNow);
                    });
                if (schedule.Phase == Phase.Rest && restChallenge == round)
                {
                    if (passed && CanPresentRest())
                        challengeCompleted = true;
                    if (shown)
                        restChallenge = null;
                }
                return passed;
            }, true);
        }

        private bool TryEmergencyClose()
        {
            if (schedule.Phase != Phase.Rest || !emergencyExits.TryUse(preferences.EmergencyDailyLimit))
                return false;
            if (restDialog != null && !restDialog.IsDisposed)
                restDialog.DialogResult = DialogResult.Cancel;
            RecordDeferral();
            return true;
        }

        private void ResetChallenge()
        {
            restChallenge = null;
            challengeCompleted = false;
        }

        private void RecordDeferral()
        {
            if (preferences.TrackActivity)
            {
                var block = EnsureBlock();
                if (block.Deferrals < int.MaxValue)
                    block.Deferrals++;
                SaveCurrentBlock();
            }
            schedule.Snooze(SnoozeSeconds);
            ResetChallenge();
            RequestCountdownCheckpoint();
            ResetElapsed();
            Refresh(false);
        }

        private bool IsSystemOrDevicePaused()
        {
            return locked || disconnected || suspended || manualPauseUntil > DateTime.UtcNow ||
                meeting.Evaluate(monitor.Current, Stopwatch.GetTimestamp()) != MeetingHold.Clear;
        }

        private Form FindOverlayOwner()
        {
            Rectangle pointerScreen = Screen.FromPoint(Cursor.Position).Bounds;
            return overlays.FirstOrDefault(form => form.ContainsFocus) ??
                overlays.FirstOrDefault(form => form.Bounds == pointerScreen) ?? overlays.FirstOrDefault();
        }

        private bool RunRestDialog(Func<bool> show, bool keepCounting = false)
        {
            restDialogOpen = true;
            countRestDuringDialog = keepCounting;
            try { return show(); }
            finally
            {
                restDialog = null;
                restDialogOpen = false;
                countRestDuringDialog = false;
                if (schedule.Phase == Phase.Rest && schedule.SecondsLeft <= 0 && !WaitingForWorkNote &&
                    displayLayout != null && CanPresentRest())
                {
                    schedule.Finish();
                    CompleteRest();
                }
                ResetElapsed();
                Refresh(false);
            }
        }

        private ActivityEntry EnsureBlock()
        {
            if (currentBlock == null)
            {
                DateTime now = DateTime.Now;
                currentBlock = new ActivityEntry { Id = Guid.NewGuid(), StartedAt = now, EndedAt = now };
            }
            return currentBlock;
        }

        private ActivityEntry WorkRecordForRest()
        {
            if (requiredWorkRecord != null && (currentBlock == null || currentBlock.Id != requiredWorkRecord.Id))
                return requiredWorkRecord;
            return EnsureBlock();
        }

        private void SaveCurrentBlock()
        {
            if (preferences.TrackActivity && currentBlock != null)
                SaveActivity(currentBlock);
        }

        private void SaveActivity(ActivityEntry entry)
        {
            if (currentBlock != null && currentBlock.Id == entry.Id)
                currentBlock = entry;
            var snapshot = entry.Copy();
            if (mostRecentBlock == null || mostRecentBlock.EndedAt <= snapshot.EndedAt || mostRecentBlock.Id == snapshot.Id)
                mostRecentBlock = snapshot;
            if (pendingRestRecord != null && pendingRestRecord.Id == snapshot.Id)
                pendingRestRecord = snapshot;
            if (requiredWorkRecord != null && requiredWorkRecord.Id == snapshot.Id)
                requiredWorkRecord = snapshot;
            unsavedActivity[snapshot.Id] = snapshot;
            FlushActivity();
        }

        private void FlushActivity()
        {
            foreach (ActivityEntry entry in unsavedActivity.Values.ToArray())
            {
                try
                {
                    activity.Save(entry);
                    unsavedActivity.Remove(entry.Id);
                }
                catch (Exception ex)
                {
                    if (!IsActivityFileError(ex))
                        throw;
                    if (ex is ArgumentException || ex is System.Xml.XmlException)
                        continue;
                    return;
                }
            }
        }

        private static bool IsActivityFileError(Exception ex)
        {
            return ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException ||
                ex is System.Security.SecurityException || ex is System.Xml.XmlException || ex is ArgumentException;
        }

        private ActivityEntry[] ReadActivity()
        {
            FlushActivity();
            ActivityEntry[] saved;
            try { saved = activity.ReadAll(); }
            catch (Exception ex)
            {
                if (!IsActivityFileError(ex))
                    throw;
                MessageBox.Show("暂时无法读取本地活动记录。原文件保留在设置目录。", "活动记录",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                saved = new ActivityEntry[0];
            }
            return saved.Where(entry => !unsavedActivity.ContainsKey(entry.Id))
                .Concat(unsavedActivity.Values).ToArray();
        }

        private void EditCurrentBlock()
        {
            if (!preferences.TrackActivity || schedule.Phase != Phase.Rest || restDialogOpen ||
                displayLayout == null || !CanPresentRest())
                return;
            var block = WorkRecordForRest();
            RunRestDialog(delegate { return ShowActivityEditor(block, FindOverlayOwner(), ActivityEditorMode.WorkOnly); },
                keepCounting: WaitingForWorkNote);
        }

        private void EditCompletedRest()
        {
            if (!preferences.TrackActivity || pendingRestRecord == null || settingsOpen || restDialogOpen ||
                schedule.Phase != Phase.Work || IsSystemOrDevicePaused())
                return;
            var block = pendingRestRecord;
            RunRestDialog(delegate { return ShowActivityEditor(block, null, ActivityEditorMode.RestOnly); });
        }

        private void EditLastBlock()
        {
            if (!preferences.TrackActivity || settingsOpen || restDialogOpen)
                return;
            if (schedule.Phase == Phase.Rest)
            {
                EditCurrentBlock();
                return;
            }
            if (requiredWorkRecord != null)
            {
                if (!IsSystemOrDevicePaused())
                    RunRestDialog(delegate { return ShowActivityEditor(WorkRecordForRest(), null, ActivityEditorMode.WorkOnly); });
                return;
            }
            RunTrayDialog(delegate
            {
                var draft = interruptedWorkDraft ?? interruptedRestDraft;
                var entry = draft == null ? mostRecentBlock : FindLatestBlock(draft.Id);
                if (entry == null)
                    entry = ReadActivity().OrderByDescending(item => item.EndedAt).FirstOrDefault();
                if (entry == null)
                    MessageBox.Show("休息提醒出现后，就可以给最近一轮补记活动。", "活动记录");
                else
                {
                    if (currentBlock != null && currentBlock.Id == entry.Id)
                        entry = currentBlock;
                    ShowActivityEditor(entry, null, ActivityEditorMode.Combined);
                }
            });
        }

        private ActivityEntry FindLatestBlock(Guid id)
        {
            if (currentBlock != null && currentBlock.Id == id)
                return currentBlock;
            if (pendingRestRecord != null && pendingRestRecord.Id == id)
                return pendingRestRecord;
            if (mostRecentBlock != null && mostRecentBlock.Id == id)
                return mostRecentBlock;
            return ReadActivity().FirstOrDefault(item => item.Id == id);
        }

        private void ImportCategoryHistory()
        {
            if (categoryHistoryImported)
                return;
            categories.Import(activity.ReadAll().Select(entry => entry.Category)
                .Concat(unsavedActivity.Values.Select(entry => entry.Category)));
            categoryHistoryImported = true;
        }

        private void OpenCategoryManager()
        {
            RunTrayDialog(delegate
            {
                try
                {
                    ImportCategoryHistory();
                }
                catch (Exception ex)
                {
                    if (!IsActivityFileError(ex))
                        throw;
                    categoryPersistenceProblem = true;
                }

                using (var editor = new CategoryManagerForm(categories))
                    editor.ShowDialog();
            });
        }

        private bool ShowActivityEditor(ActivityEntry entry, Form owner, ActivityEditorMode mode)
        {
            bool editWork = mode != ActivityEditorMode.RestOnly;
            bool editRest = mode != ActivityEditorMode.WorkOnly;
            var initial = entry.Copy();
            if (editWork && interruptedWorkDraft != null && interruptedWorkDraft.Id == entry.Id)
            {
                initial.Category = interruptedWorkDraft.Category;
                initial.Note = interruptedWorkDraft.Note;
            }
            if (editRest && interruptedRestDraft != null && interruptedRestDraft.Id == entry.Id)
            {
                initial.WaterRecorded = interruptedRestDraft.WaterRecorded;
                initial.WaterAmount = interruptedRestDraft.WaterAmount;
                initial.WaterUnit = interruptedRestDraft.WaterUnit;
                initial.CupSizeMilliliters = interruptedRestDraft.CupSizeMilliliters;
                initial.Movement = interruptedRestDraft.Movement;
                initial.MovementMinutes = interruptedRestDraft.MovementMinutes;
                initial.MovementNote = interruptedRestDraft.MovementNote;
            }
            string[] choices = null;
            if (editWork)
            {
                try
                {
                    ImportCategoryHistory();
                    choices = categories.Choices;
                    initial.Category = categories.Resolve(initial.Category);
                    categoryPersistenceProblem = false;
                }
                catch (Exception ex)
                {
                    if (!IsActivityFileError(ex))
                        throw;
                    categoryPersistenceProblem = true;
                }
            }
            bool requireNote = mode == ActivityEditorMode.WorkOnly && requiredWorkRecord != null && requiredWorkRecord.Id == entry.Id;
            using (var editor = new ActivityEditor(initial, preferences.CupMilliliters, mode, choices, requireNote))
            {
                if (restDialogOpen)
                {
                    restDialog = editor;
                    restEditorMode = mode;
                    if (mode == ActivityEditorMode.WorkOnly && schedule.Phase == Phase.Rest)
                        editor.EmergencyExit = TryEmergencyClose;
                    if (schedule.Phase == Phase.Rest ? !CanPresentRest() : IsSystemOrDevicePaused())
                        return false;
                }
                if (editor.ShowDialog(owner) != DialogResult.OK || editor.Result == null)
                    return false;
                var edited = editor.Result;
                if (editWork)
                {
                    try
                    {
                        categories.Remember(edited.Category);
                        edited.Category = categories.Resolve(edited.Category);
                        categoryPersistenceProblem = false;
                    }
                    catch (Exception ex)
                    {
                        if (!IsActivityFileError(ex))
                            throw;
                        categoryHistoryImported = false;
                        categoryPersistenceProblem = true;
                    }
                }
                SaveActivity(edited);
                if (editWork && interruptedWorkDraft != null && interruptedWorkDraft.Id == edited.Id)
                    interruptedWorkDraft = null;
                if (editRest)
                {
                    if (interruptedRestDraft != null && interruptedRestDraft.Id == edited.Id)
                        interruptedRestDraft = null;
                    if (pendingRestRecord != null && pendingRestRecord.Id == edited.Id)
                        pendingRestRecord = null;
                }
                return true;
            }
        }

        private void OpenReview()
        {
            RunTrayDialog(delegate
            {
                ActivityEntry[] entries = ReadActivity();
                Guid? inProgressId = null;
                if (currentBlock != null && currentBlock.ActiveSeconds > 0 && schedule.Phase != Phase.Rest)
                {
                    ActivityEntry snapshot = currentBlock.Copy();
                    inProgressId = snapshot.Id;
                    entries = entries.Where(entry => entry.Id != snapshot.Id).Concat(new[] { snapshot }).ToArray();
                }
                try
                {
                    entries = entries.Select(entry =>
                    {
                        string label = categories.Resolve(entry.Category);
                        if (label == entry.Category)
                            return entry;
                        ActivityEntry display = entry.Copy();
                        display.Category = label;
                        return display;
                    }).ToArray();
                }
                catch (Exception ex)
                {
                    if (!IsActivityFileError(ex))
                        throw;
                    categoryPersistenceProblem = true;
                }
                using (var report = new ReviewForm(entries, inProgressId, preferences.CupMilliliters, preferences.WaterGoalCups))
                    report.ShowDialog();
            });
        }

        private void RunTrayDialog(Action show)
        {
            if (settingsOpen || restDialogOpen)
                return;
            settingsOpen = true;
            Refresh(false);
            try { show(); }
            finally
            {
                settingsOpen = false;
                ResetElapsed();
                Refresh(false);
            }
        }

        private void OpenSettings()
        {
            if (settingsOpen || restDialogOpen)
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
                    if (preferences.TrackActivity && !next.TrackActivity)
                    {
                        if (currentBlock != null && currentBlock.ActiveSeconds >= 1)
                            SaveCurrentBlock();
                        currentBlock = null;
                        requiredWorkRecord = null;
                        pendingRestRecord = null;
                    }
                    preferences = next;
                    if (next.StandingGoal == 0)
                        standing.ResetCurrentWork();
                    schedule.Configure(next.WorkMinutes, next.RestMinutes);
                    RequestCountdownCheckpoint();
                    if (startup != form.StartsAtLogin || form.StartsAtLogin)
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
            Interlocked.Exchange(ref resetMeeting, 1);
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
            Interlocked.Exchange(ref resetMeeting, 1);
            ResetElapsed();
        }

        private void ResetElapsed() { Interlocked.Exchange(ref resetTick, 1); }

        private void ExitWithActivity()
        {
            if (currentBlock != null && currentBlock.ActiveSeconds >= 1)
                SaveCurrentBlock();
            else
                FlushActivity();
            if (unsavedActivity.Count > 0 &&
                MessageBox.Show("有活动记录暂时写不进去。现在退出会丢失这些记录。仍要退出吗？",
                    "起身休息", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            ClearOverlays();
            SaveCountdown();
            exiting = true;
            ExitThread();
        }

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
                if (countdownDirty)
                    SaveCountdown();
                if (!exiting)
                {
                    if (currentBlock != null && currentBlock.ActiveSeconds >= 1)
                        SaveCurrentBlock();
                    else
                        FlushActivity();
                }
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
