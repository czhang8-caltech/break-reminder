using System.Diagnostics;

namespace BreakReminder
{
    internal enum MeetingHold { Clear, InUse, Unavailable, QuietPeriod }

    internal sealed class MeetingProtection
    {
        private static readonly long MaxObservationAge = Stopwatch.Frequency * 2;
        private static readonly long QuietPeriod = Stopwatch.Frequency * 8;
        private long minimumTimestamp;
        private long lastUnsafe;
        private long quietSince;
        private long lastQuietObservation;
        private long restRequested;
        private long firstRestObservation;

        public void Reset(long now)
        {
            minimumTimestamp = now;
            lastUnsafe = now;
            restRequested = 0;
            ClearQuietPeriod();
        }

        public MeetingHold Evaluate(MeetingStatus observation, long now)
        {
            if (observation == null || observation.ObservationStarted <= 0 ||
                observation.ObservationStarted < minimumTimestamp || observation.ObservationStarted > now ||
                now - observation.ObservationStarted > MaxObservationAge)
            {
                ClearQuietPeriod();
                return MeetingHold.Unavailable;
            }
            if (observation.LastUnsafeObservation > lastUnsafe)
            {
                lastUnsafe = observation.LastUnsafeObservation;
                ClearQuietPeriod();
            }
            if (observation.CameraActive || observation.MicrophoneActive)
            {
                ClearQuietPeriod();
                return MeetingHold.InUse;
            }
            if (!observation.CameraAvailable || !observation.MicrophoneAvailable)
            {
                ClearQuietPeriod();
                return MeetingHold.Unavailable;
            }
            long timestamp = observation.ObservationStarted;
            if (quietSince == 0 || timestamp - lastQuietObservation > MaxObservationAge)
            {
                quietSince = timestamp;
                firstRestObservation = 0;
            }
            lastQuietObservation = timestamp;
            return timestamp - quietSince >= QuietPeriod ? MeetingHold.Clear : MeetingHold.QuietPeriod;
        }

        public void BeginRestCheck(long now)
        {
            restRequested = now;
            firstRestObservation = 0;
        }

        public bool CanPresentRest(MeetingStatus observation, long now)
        {
            if (Evaluate(observation, now) != MeetingHold.Clear || restRequested == 0 ||
                observation.ObservationStarted <= restRequested)
                return false;
            if (firstRestObservation == 0)
                firstRestObservation = observation.ObservationStarted;
            return observation.ObservationStarted > firstRestObservation;
        }

        private void ClearQuietPeriod()
        {
            quietSince = 0;
            lastQuietObservation = 0;
            firstRestObservation = 0;
        }
    }
}
