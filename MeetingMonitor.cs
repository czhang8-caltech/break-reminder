using System;
using System.Collections.Generic;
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

        public MeetingStatus(bool? camera, bool? microphone)
        {
            CameraActive = camera == true;
            MicrophoneActive = microphone == true;
            CameraAvailable = camera.HasValue;
            MicrophoneAvailable = microphone.HasValue;
        }
    }

    internal sealed class MeetingMonitor : IDisposable
    {
        private const string ConsentStore = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
        private const int PollMilliseconds = 1000;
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
                    while (!stop.WaitOne(0))
                    {
                        bool? cameraActive = camera == null ? ReadConsentStore("webcam") : (bool?)camera.Active;
                        bool? microphoneActive = MicrophoneActivity.Read() ?? ReadConsentStore("microphone");
                        current = new MeetingStatus(cameraActive, microphoneActive);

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
                    foreach (string name in key.GetSubKeyNames())
                    {
                        if (name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase)) continue;
                        using (RegistryKey app = key.OpenSubKey(name))
                        {
                            if (IsActiveRecord(app, boot)) return true;
                        }
                    }

                    using (RegistryKey desktop = key.OpenSubKey("NonPackaged"))
                    {
                        if (desktop == null) return false;
                        HashSet<string> running = null;
                        foreach (string name in desktop.GetSubKeyNames())
                        {
                            using (RegistryKey app = desktop.OpenSubKey(name))
                            {
                                if (!IsActiveRecord(app, boot)) continue;
                            }

                            // A closed desktop app can leave a zero stop time after a crash.
                            if (running == null) running = RunningProcessNames();
                            var executable = Path.GetFileNameWithoutExtension(name.Replace('#', '\\'));
                            if (running.Contains(executable)) return true;
                        }
                    }

                    return false;
                }
            }
            catch (IOException) { return null; }
            catch (SecurityException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private static bool IsActiveRecord(RegistryKey app, long boot)
        {
            if (app == null) return false;
            object start = app.GetValue("LastUsedTimeStart");
            object stopTime = app.GetValue("LastUsedTimeStop");
            return start is long && (long)start > boot && stopTime is long && (long)stopTime == 0;
        }

        private static HashSet<string> RunningProcessNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int session;
            using (Process self = Process.GetCurrentProcess()) session = self.SessionId;
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    try
                    {
                        if (process.SessionId == session) names.Add(process.ProcessName);
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            return names;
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
        private const int SessionActive = 1;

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
                if (sessions.GetCount(out count) < 0) return null;
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl session = null;
                    try
                    {
                        int state;
                        if (sessions.GetSession(i, out session) >= 0 && session != null &&
                            session.GetState(out state) >= 0 && state == SessionActive) return true;
                    }
                    finally { Release(session); }
                }
                return false;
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
        private readonly CameraActivityCallback callback = new CameraActivityCallback();
        private IMFSensorActivityMonitor monitor;
        private bool initialized;
        private bool started;

        public bool Active { get { return callback.Active; } }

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
        private volatile bool active;
        internal bool Active { get { return active; } }

        int IMFSensorActivitiesReportCallback.OnActivitiesReport(IMFSensorActivitiesReport report)
        {
            try
            {
                if (report != null) active = HasStreamingProcess(report);
            }
            catch (COMException) { }
            return 0;
        }

        private static bool HasStreamingProcess(IMFSensorActivitiesReport report)
        {
            uint deviceCount;
            if (report.GetCount(out deviceCount) < 0) return false;
            for (uint d = 0; d < deviceCount; d++)
            {
                IMFSensorActivityReport device = null;
                try
                {
                    if (report.GetActivityReport(d, out device) < 0 || device == null) continue;
                    uint processCount;
                    if (device.GetProcessCount(out processCount) < 0) continue;
                    for (uint p = 0; p < processCount; p++)
                    {
                        IMFSensorProcessActivity process = null;
                        try
                        {
                            bool streaming;
                            if (device.GetProcessActivity(p, out process) >= 0 && process != null &&
                                process.GetStreamingState(out streaming) >= 0 && streaming) return true;
                        }
                        finally { if (process != null) Marshal.ReleaseComObject(process); }
                    }
                }
                finally { if (device != null) Marshal.ReleaseComObject(device); }
            }
            return false;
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
