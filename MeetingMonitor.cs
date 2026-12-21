using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using Microsoft.Win32;

namespace BreakReminder
{
    internal sealed class MeetingStatus
    {
        public readonly bool CameraActive;
        public readonly bool MicrophoneActive;
        public readonly bool CameraAvailable;
        public readonly bool MicrophoneAvailable;
        public readonly long ObservationStarted;
        public readonly long LastUnsafeObservation;

        public MeetingStatus(bool? camera, bool? microphone, long observationStarted = 0, long lastUnsafeObservation = 0)
        {
            CameraActive = camera == true;
            MicrophoneActive = microphone == true;
            CameraAvailable = camera.HasValue;
            MicrophoneAvailable = microphone.HasValue;
            ObservationStarted = observationStarted;
            LastUnsafeObservation = lastUnsafeObservation;
        }
    }

    internal sealed class MeetingMonitor : IDisposable
    {
        private const string ConsentStore = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
        private const int PollMilliseconds = 500;
        private readonly object stopLock = new object();
        private ManualResetEvent stop = new ManualResetEvent(false);
        private volatile MeetingStatus current = new MeetingStatus(null, null);

        public MeetingMonitor()
        {
            var worker = new Thread(Poll);
            worker.IsBackground = true;
            worker.Name = "Break reminder device status";
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }

        public MeetingStatus Current { get { return current; } }

        public void Dispose()
        {
            lock (stopLock)
            {
                if (stop != null) stop.Set();
            }
        }

        private void Poll()
        {
            try
            {
                using (var camera = CameraActivity.TryStart())
                {
                    long lastUnsafeObservation = 0;
                    while (!stop.WaitOne(0))
                    {
                        long observationStarted = Stopwatch.GetTimestamp();
                        bool? microphoneActive = MicrophoneActivity.Read();
                        if (microphoneActive != true && ReadConsentStore("microphone") == true)
                            microphoneActive = true;

                        bool? cameraConsent = ReadConsentStore("webcam");
                        bool? cameraActive = camera == null ? cameraConsent : camera.Read();
                        if (cameraConsent == true) cameraActive = true;
                        if (cameraActive != false || microphoneActive != false)
                            lastUnsafeObservation = observationStarted;
                        current = new MeetingStatus(cameraActive, microphoneActive, observationStarted, lastUnsafeObservation);

                        if (stop.WaitOne(PollMilliseconds)) break;
                    }
                }
            }
            finally
            {
                lock (stopLock)
                {
                    stop.Dispose();
                    stop = null;
                }
            }
        }

        private static bool? ReadConsentStore(string capability)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(ConsentStore + capability))
                {
                    if (key == null) return null;
                    // Ignore unfinished records left behind before the current boot.
                    var boot = DateTime.UtcNow.AddMilliseconds(-(double)GetTickCount64()).AddMinutes(-1).ToFileTimeUtc();
                    bool partial = false;
                    foreach (string name in key.GetSubKeyNames())
                    {
                        if (name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase)) continue;
                        using (RegistryKey app = key.OpenSubKey(name))
                        {
                            long? start = ReadOpenStart(app, boot);
                            if (!start.HasValue) partial = true;
                            else if (start.Value != 0) return true;
                        }
                    }

                    using (RegistryKey desktop = key.OpenSubKey("NonPackaged"))
                    {
                        foreach (string name in desktop == null ? new string[0] : desktop.GetSubKeyNames())
                        {
                            long? start;
                            using (RegistryKey app = desktop.OpenSubKey(name))
                                start = ReadOpenStart(app, boot);

                            if (!start.HasValue)
                            {
                                partial = true;
                                continue;
                            }
                            if (start.Value == 0) continue;
                            // A process started after the record cannot own that recording.
                            var executable = Path.GetFileNameWithoutExtension(name.Replace('#', '\\'));
                            bool? running = HasMatchingProcess(executable, start.Value);
                            if (running == true) return true;
                            if (!running.HasValue) partial = true;
                        }
                    }

                    return partial ? (bool?)null : false;
                }
            }
            catch (IOException) { return null; }
            catch (SecurityException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private static long? ReadOpenStart(RegistryKey app, long boot)
        {
            if (app == null) return null;
            object start = app.GetValue("LastUsedTimeStart");
            if (start == null) return 0; // Permission exists, with no recorded use.
            if (!(start is long) || (long)start < 0) return null;
            if ((long)start <= boot) return 0;
            object stopTime = app.GetValue("LastUsedTimeStop");
            if (!(stopTime is long) || (long)stopTime < 0) return null;
            return (long)stopTime == 0 ? (long)start : 0;
        }

        private static bool? HasMatchingProcess(string name, long recordingStarted)
        {
            if (String.IsNullOrEmpty(name)) return null;
            int session;
            using (Process self = Process.GetCurrentProcess()) session = self.SessionId;
            bool found = false;
            bool partial = false;
            foreach (Process process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    if (found) continue;
                    try
                    {
                        found = process.SessionId == session &&
                            process.StartTime.ToUniversalTime().ToFileTimeUtc() <= recordingStarted;
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { partial = true; }
                }
            }
            if (found) return true;
            return partial ? (bool?)null : false;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern ulong GetTickCount64();
    }

    // Poll Core Audio session metadata on each active capture endpoint. No stream is opened.
    internal static class MicrophoneActivity
    {
        private const int Capture = 1;
        private const uint DeviceActive = 1;
        private const uint ClassContextAll = 23;
        private const int SessionInactive = 0;
        private const int SessionActive = 1;
        private const int SessionExpired = 2;

        public static bool? Read()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection endpoints = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                if (enumerator.EnumAudioEndpoints(Capture, DeviceActive, out endpoints) < 0 || endpoints == null) return null;
                uint count;
                if (endpoints.GetCount(out count) < 0) return null;
                bool partial = false;
                for (uint index = 0; index < count; index++)
                {
                    bool? active = ReadEndpoint(endpoints, index);
                    if (active == true) return true;
                    if (!active.HasValue) partial = true;
                }
                if (partial) return null;
                return false;
            }
            catch (COMException) { return null; }
            catch (InvalidCastException) { return null; }
            finally
            {
                Release(endpoints);
                Release(enumerator);
            }
        }

        private static bool? ReadEndpoint(IMMDeviceCollection endpoints, uint index)
        {
            IMMDevice endpoint = null;
            object managerObject = null;
            IAudioSessionEnumerator sessions = null;
            try
            {
                Guid managerId = typeof(IAudioSessionManager2).GUID;
                if (endpoints.Item(index, out endpoint) < 0 || endpoint == null) return null;
                if (endpoint.Activate(ref managerId, ClassContextAll, IntPtr.Zero, out managerObject) < 0) return null;
                var manager = managerObject as IAudioSessionManager2;
                if (manager == null || manager.GetSessionEnumerator(out sessions) < 0 || sessions == null) return null;
                int count;
                if (sessions.GetCount(out count) < 0 || count < 0) return null;
                bool partial = false;
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl session = null;
                    try
                    {
                        int state;
                        if (sessions.GetSession(i, out session) < 0 || session == null ||
                            session.GetState(out state) < 0)
                        {
                            partial = true;
                            continue;
                        }
                        if (state == SessionActive) return true;
                        if (state != SessionInactive && state != SessionExpired) partial = true;
                    }
                    catch (COMException) { partial = true; }
                    finally { Release(session); }
                }
                return partial ? (bool?)null : false;
            }
            catch (COMException) { return null; }
            finally
            {
                Release(sessions);
                Release(managerObject);
                Release(endpoint);
            }
        }

        private static void Release(object instance)
        {
            if (instance != null) Marshal.ReleaseComObject(instance);
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint stateMask, out IMMDeviceCollection devices);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, uint classContext, IntPtr activation,
                [MarshalAs(UnmanagedType.IUnknown)] out object result);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            // The base interface's methods occupy the first two slots.
            [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, uint flags, out IAudioSessionControl session);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, uint flags, out IntPtr volume);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetSession(int index, out IAudioSessionControl session);
        }

        [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
            [PreserveSig] int GetState(out int state);
        }
    }

    // Reports contain streaming state only. Do not open a capture source or read buffers.
    internal sealed class CameraActivity : IDisposable
    {
        private const uint MediaFoundationVersion = 0x00020070;
        private const int WarmUpMilliseconds = 800;
        private readonly CameraActivityCallback callback = new CameraActivityCallback();
        private IMFSensorActivityMonitor monitor;
        private long startedAt;
        private bool initialized;
        private bool started;

        public bool? Read()
        {
            bool warmedUp = Stopwatch.GetTimestamp() - startedAt >= Stopwatch.Frequency * WarmUpMilliseconds / 1000;
            return callback.Read(warmedUp);
        }

        public static CameraActivity TryStart()
        {
            var camera = new CameraActivity();
            try
            {
                camera.initialized = MFStartup(MediaFoundationVersion, 0) >= 0;
                if (camera.initialized &&
                    MFCreateSensorActivityMonitor(camera.callback, out camera.monitor) >= 0 &&
                    camera.monitor != null && camera.monitor.Start() >= 0)
                {
                    camera.started = true;
                    camera.startedAt = Stopwatch.GetTimestamp();
                    return camera;
                }
            }
            catch (COMException) { }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            catch (InvalidCastException) { }

            camera.Dispose();
            return null;
        }

        public void Dispose()
        {
            if (monitor != null)
            {
                if (started) monitor.Stop();
                var shutdown = monitor as IMFShutdown;
                if (shutdown != null) shutdown.Shutdown();
                Marshal.ReleaseComObject(monitor);
                monitor = null;
            }
            if (initialized)
            {
                MFShutdown();
                initialized = false;
            }
        }

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFStartup(uint version, uint flags);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFShutdown();

        [DllImport("mfsensorgroup.dll", ExactSpelling = true)]
        private static extern int MFCreateSensorActivityMonitor(
            IMFSensorActivitiesReportCallback callback, out IMFSensorActivityMonitor monitor);

        [ComImport, Guid("D0CEF145-B3F4-4340-A2E5-7A5080CA05CB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFSensorActivityMonitor
        {
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
        }

        [ComImport, Guid("97EC2EA4-0E42-4937-97AC-9D6D328824E1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFShutdown
        {
            [PreserveSig] int Shutdown();
        }
    }

    // The callback and its interfaces are public so the .NET Framework COM wrapper can expose them.
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class CameraActivityCallback : IMFSensorActivitiesReportCallback
    {
        private enum ReportState { Waiting, Idle, Active, Unknown }
        private readonly object reportLock = new object();
        private volatile ReportState state;

        internal bool? Read(bool warmedUp)
        {
            ReportState latest = state;
            if (latest == ReportState.Active) return true;
            // Media Foundation can stay silent on a quiet system. An invalid report is distinct.
            if (!warmedUp || latest == ReportState.Unknown) return null;
            return false;
        }

        int IMFSensorActivitiesReportCallback.OnActivitiesReport(IMFSensorActivitiesReport report)
        {
            lock (reportLock)
            {
                try
                {
                    state = report == null ? ReportState.Unknown : ReadReport(report);
                }
                catch (COMException) { state = ReportState.Unknown; }
            }
            return 0;
        }

        private static ReportState ReadReport(IMFSensorActivitiesReport report)
        {
            uint deviceCount;
            if (report.GetCount(out deviceCount) < 0) return ReportState.Unknown;
            bool partial = false;
            for (uint d = 0; d < deviceCount; d++)
            {
                IMFSensorActivityReport device = null;
                try
                {
                    if (report.GetActivityReport(d, out device) < 0 || device == null)
                    {
                        partial = true;
                        continue;
                    }
                    uint processCount;
                    if (device.GetProcessCount(out processCount) < 0)
                    {
                        partial = true;
                        continue;
                    }
                    for (uint p = 0; p < processCount; p++)
                    {
                        IMFSensorProcessActivity process = null;
                        try
                        {
                            bool streaming;
                            if (device.GetProcessActivity(p, out process) < 0 || process == null ||
                                process.GetStreamingState(out streaming) < 0)
                            {
                                partial = true;
                                continue;
                            }
                            if (streaming) return ReportState.Active;
                        }
                        catch (COMException) { partial = true; }
                        finally { if (process != null && Marshal.IsComObject(process)) Marshal.ReleaseComObject(process); }
                    }
                }
                catch (COMException) { partial = true; }
                finally { if (device != null && Marshal.IsComObject(device)) Marshal.ReleaseComObject(device); }
            }
            return partial ? ReportState.Unknown : ReportState.Idle;
        }
    }

    [ComImport, ComVisible(true), Guid("DE5072EE-DBE3-46DC-8A87-B6F631194751"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSensorActivitiesReportCallback
    {
        [PreserveSig] int OnActivitiesReport(IMFSensorActivitiesReport report);
    }

    [ComImport, Guid("683F7A5E-4A19-43CD-B1A9-DBF4AB3F7777"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSensorActivitiesReport
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetActivityReport(uint index, out IMFSensorActivityReport report);
    }

    [ComImport, Guid("3E8C4BE1-A8C2-4528-90DE-2851BDE5FEAD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSensorActivityReport
    {
        [PreserveSig] int GetFriendlyName(IntPtr name, uint count, out uint written);
        [PreserveSig] int GetSymbolicLink(IntPtr link, uint count, out uint written);
        [PreserveSig] int GetProcessCount(out uint count);
        [PreserveSig] int GetProcessActivity(uint index, out IMFSensorProcessActivity process);
    }

    [ComImport, Guid("39DC7F4A-B141-4719-813C-A7F46162A2B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSensorProcessActivity
    {
        [PreserveSig] int GetProcessId(out uint processId);
        [PreserveSig] int GetStreamingState([MarshalAs(UnmanagedType.Bool)] out bool streaming);
    }
}
