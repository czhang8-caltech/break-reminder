using System;
using System.Globalization;
using System.IO;

namespace BreakReminder
{
    internal sealed class EmergencyExitLimit
    {
        private const string DateFormat = "yyyy-MM-dd";
        private readonly string stateFile;
        private readonly Func<DateTime> localNow;
        private DateTime? currentDay;
        private int savedUses;
        private int pendingUses;
        private bool needsRead;
        private bool needsRepair;

        public EmergencyExitLimit(string stateFile = null, Func<DateTime> localNow = null)
        {
            this.stateFile = stateFile ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BreakReminder", "emergency-exits.txt");
            this.localNow = localNow ?? (() => DateTime.Now);
        }

        public bool PersistenceProblem { get; private set; }

        public int Remaining(int dailyLimit)
        {
            PrepareToday();
            return AvailableUses(dailyLimit);
        }

        public bool TryUse(int dailyLimit)
        {
            PrepareToday();
            if (AvailableUses(dailyLimit) == 0)
                return false;

            pendingUses++;
            Save();
            return true;
        }

        private int AvailableUses(int dailyLimit)
        {
            long remaining = (long)dailyLimit - savedUses - pendingUses;
            return (int)Math.Max(0L, remaining);
        }

        private void PrepareToday()
        {
            var today = localNow().Date;
            if (currentDay != today)
            {
                currentDay = today;
                savedUses = 0;
                pendingUses = 0;
                needsRead = true;
                needsRepair = false;
            }

            if (needsRead)
                Read();
            if (pendingUses != 0 || needsRepair)
                Save();
        }

        private void Read()
        {
            try
            {
                using (var stream = new FileStream(stateFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var reader = new StreamReader(stream))
                {
                    if (stream.Length > 128)
                    {
                        needsRepair = true;
                    }
                    else
                    {
                        DateTime day;
                        int uses;
                        if (DateTime.TryParseExact(reader.ReadLine(), DateFormat, CultureInfo.InvariantCulture,
                                DateTimeStyles.None, out day) &&
                            int.TryParse(reader.ReadLine(), NumberStyles.None, CultureInfo.InvariantCulture, out uses) &&
                            reader.ReadLine() == null)
                        {
                            if (day == currentDay)
                                savedUses = uses;
                        }
                        else
                        {
                            needsRepair = true;
                        }
                    }
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception exception)
            {
                if (!IsStorageError(exception))
                    throw;
                PersistenceProblem = true;
                return;
            }

            needsRead = false;
            PersistenceProblem = needsRepair;
        }

        private void Save()
        {
            // Preserve an unreadable record so a later retry can recover its prior count.
            if (needsRead)
                return;

            string temporaryFile = null;
            try
            {
                string destination = Path.GetFullPath(stateFile);
                string directory = Path.GetDirectoryName(destination);
                Directory.CreateDirectory(directory);
                temporaryFile = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                int totalUses = (int)Math.Min(int.MaxValue, (long)savedUses + pendingUses);
                File.WriteAllText(temporaryFile, currentDay.Value.ToString(DateFormat, CultureInfo.InvariantCulture) +
                    "\n" + totalUses.ToString(CultureInfo.InvariantCulture) + "\n");

                if (File.Exists(destination))
                    File.Replace(temporaryFile, destination, null);
                else
                    File.Move(temporaryFile, destination);

                temporaryFile = null;
                savedUses = totalUses;
                pendingUses = 0;
                needsRepair = false;
                PersistenceProblem = false;
            }
            catch (Exception exception)
            {
                if (!IsStorageError(exception))
                    throw;
                PersistenceProblem = true;
            }
            finally
            {
                if (temporaryFile != null)
                {
                    try { File.Delete(temporaryFile); }
                    catch (Exception exception)
                    {
                        if (!IsStorageError(exception))
                            throw;
                    }
                }
            }
        }

        private static bool IsStorageError(Exception exception)
        {
            return exception is IOException || exception is UnauthorizedAccessException ||
                exception is System.Security.SecurityException || exception is ArgumentException ||
                exception is NotSupportedException;
        }
    }
}
