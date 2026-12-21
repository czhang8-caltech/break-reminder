using System;
using System.Runtime.InteropServices;

namespace BreakReminder
{
    internal static class InputIdle
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct LastInputInfo
        {
            public uint Size;
            public uint Tick;
        }

        private static readonly uint InfoSize = (uint)Marshal.SizeOf(typeof(LastInputInfo));

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetLastInputInfo(ref LastInputInfo info);

        public static bool? IsIdle(int minutes)
        {
            if (minutes == 0)
                return false;
            var info = new LastInputInfo { Size = InfoSize };
            if (!GetLastInputInfo(ref info))
                return null;
            return HasReachedThreshold(unchecked((uint)Environment.TickCount), info.Tick, minutes);
        }

        internal static bool HasReachedThreshold(uint now, uint lastInput, int minutes)
        {
            uint elapsed = unchecked(now - lastInput);
            // A slightly future system input timestamp should not cause an idle pause.
            return minutes > 0 && elapsed >= (uint)minutes * 60000u && elapsed < uint.MaxValue - 2000u;
        }
    }
}
