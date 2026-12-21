using System;
using System.Globalization;
using System.IO;
using System.Security;

namespace BreakReminder
{
    internal sealed class DeferralPolicy
    {
        private const int MaximumDeferrals = 3;
        private readonly string stateFile;

        public DeferralPolicy(string stateFile = null)
        {
            this.stateFile = Path.GetFullPath(stateFile ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BreakReminder", "ordinary-deferrals.txt"));

            int savedCount;
            try
            {
                if (int.TryParse(File.ReadAllText(this.stateFile), NumberStyles.None,
                    CultureInfo.InvariantCulture, out savedCount))
                    Count = Math.Min(savedCount, MaximumDeferrals);
                else
                    PersistenceProblem = true;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { PersistenceProblem = true; }
            catch (UnauthorizedAccessException) { PersistenceProblem = true; }
            catch (SecurityException) { PersistenceProblem = true; }
        }

        public int Count { get; private set; }
        public int Remaining { get { return MaximumDeferrals - Count; } }
        public bool PersistenceProblem { get; private set; }

        public static bool CanUse(bool challengeCompleted, int remaining)
        {
            return challengeCompleted && remaining > 0;
        }

        public bool TryUse(bool challengeCompleted)
        {
            if (!CanUse(challengeCompleted, Remaining))
                return false;
            Count++;
            Save();
            return true;
        }

        public void CompleteRest()
        {
            if (Count == 0 && !PersistenceProblem) return;
            Count = 0;
            Save();
        }

        private void Save()
        {
            string temporaryFile = stateFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(stateFile));
                File.WriteAllText(temporaryFile, Count.ToString(CultureInfo.InvariantCulture));
                if (File.Exists(stateFile))
                    File.Replace(temporaryFile, stateFile, null);
                else
                    File.Move(temporaryFile, stateFile);
                PersistenceProblem = false;
            }
            catch (IOException) { PersistenceProblem = true; }
            catch (UnauthorizedAccessException) { PersistenceProblem = true; }
            catch (SecurityException) { PersistenceProblem = true; }
            finally
            {
                try { File.Delete(temporaryFile); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (SecurityException) { }
            }
        }
    }
}
