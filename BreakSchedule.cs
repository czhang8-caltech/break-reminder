using System;

namespace BreakReminder
{
    internal enum Phase { Work, Rest, Snooze }

    internal sealed class BreakSchedule
    {
        public Phase Phase { get; private set; }
        public double SecondsLeft { get; private set; }
        public int RestSeconds { get; private set; }
        private int workSeconds;

        public BreakSchedule(int workMinutes, int restMinutes)
        {
            Configure(workMinutes, restMinutes);
            Finish();
        }

        public void Configure(int workMinutes, int restMinutes)
        {
            int newWorkSeconds = workMinutes * 60;
            if (newWorkSeconds != workSeconds && Phase == Phase.Work)
                SecondsLeft = newWorkSeconds;
            workSeconds = newWorkSeconds;
            RestSeconds = restMinutes * 60;
            if (Phase == Phase.Rest)
                SecondsLeft = Math.Min(SecondsLeft, RestSeconds);
        }

        public void Advance(double seconds, bool paused, bool holdRestCompletion = false)
        {
            if (paused || seconds <= 0)
                return;
            SecondsLeft -= seconds;
            if (SecondsLeft > 0)
                return;
            if (Phase == Phase.Rest && holdRestCompletion)
            {
                SecondsLeft = 0;
                return;
            }
            if (Phase == Phase.Rest)
                Finish();
            else
                StartRest();
        }

        public void StartRest()
        {
            Phase = Phase.Rest;
            SecondsLeft = RestSeconds;
        }

        public void Finish()
        {
            Phase = Phase.Work;
            SecondsLeft = workSeconds;
        }

        public void Snooze(int seconds)
        {
            Phase = Phase.Snooze;
            SecondsLeft = seconds;
        }

        public void Resume(Phase phase, double seconds)
        {
            if (phase == Phase.Rest)
            {
                Snooze(60);
                return;
            }
            Phase = phase;
            SecondsLeft = Math.Min(seconds, phase == Phase.Work ? workSeconds : 300);
        }
    }
}
