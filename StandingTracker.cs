using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Xml;

namespace BreakReminder
{
    internal sealed class StandingTracker
    {
        private enum Transition { Working, ManualRest, CompletedWork }

        private const string DayFormat = "yyyy-MM-dd";
        private readonly string file;
        private DateTime day;
        private int seatedInCycle;
        private int completedStanding;
        private Transition transition;

        public StandingTracker(string fileName = null)
        {
            file = Path.GetFullPath(fileName ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BreakReminder", "standing.xml"));
            Load();
        }

        public bool CurrentStanding { get; private set; }
        public bool NextStanding { get; private set; }
        public bool PersistenceProblem { get; private set; }

        public int CompletedStanding(DateTime date)
        {
            return LocalDay(date) == day ? completedStanding : 0;
        }

        public bool ShouldSuggest(DateTime date, int goal)
        {
            return goal > 0 && LocalDay(date) == day && completedStanding < goal &&
                transition == Transition.CompletedWork && seatedInCycle == 2;
        }

        public void SetCurrentStanding(bool standing)
        {
            if (transition != Transition.Working || CurrentStanding == standing)
                return;
            CurrentStanding = standing;
            Save();
        }

        public void SetNextStanding(bool standing)
        {
            if (NextStanding == standing)
                return;
            // A restored break from an older release may have no recorded transition yet.
            if (transition == Transition.Working)
                transition = Transition.ManualRest;
            NextStanding = standing;
            Save();
        }

        public void BeginManualRest()
        {
            if (transition != Transition.Working)
                return;
            transition = Transition.ManualRest;
            Save();
        }

        public void CompleteWork(DateTime date)
        {
            if (transition != Transition.Working)
                return;
            RollDay(date);
            if (CurrentStanding)
            {
                if (completedStanding < int.MaxValue)
                    completedStanding++;
                seatedInCycle = 0;
            }
            else
                seatedInCycle = seatedInCycle == 2 ? 1 : seatedInCycle + 1;
            transition = Transition.CompletedWork;
            Save();
        }

        public void StartNextWork(DateTime date)
        {
            if (transition == Transition.Working)
                return;
            RollDay(date);
            CurrentStanding = NextStanding;
            NextStanding = false;
            transition = Transition.Working;
            Save();
        }

        public void ResetCurrentWork()
        {
            if (transition == Transition.Working && !CurrentStanding && !NextStanding)
                return;
            CurrentStanding = NextStanding = false;
            transition = Transition.Working;
            Save();
        }

        private void RollDay(DateTime date)
        {
            DateTime today = LocalDay(date);
            if (day == today)
                return;
            day = today;
            seatedInCycle = completedStanding = 0;
        }

        private static DateTime LocalDay(DateTime date)
        {
            return (date.Kind == DateTimeKind.Utc ? date.ToLocalTime() : date).Date;
        }

        private void Load()
        {
            try
            {
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
                using (var reader = XmlReader.Create(file, settings))
                {
                    reader.MoveToContent();
                    DateTime savedDay;
                    int seated;
                    int standing;
                    bool current;
                    bool next;
                    Transition savedTransition;
                    if (reader.Name != "standing" || reader.GetAttribute("version") != "1" || !reader.IsEmptyElement ||
                        !DateTime.TryParseExact(reader.GetAttribute("day"), DayFormat, CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out savedDay) ||
                        !int.TryParse(reader.GetAttribute("seated"), out seated) || seated < 0 || seated > 2 ||
                        !int.TryParse(reader.GetAttribute("completed"), out standing) || standing < 0 ||
                        !bool.TryParse(reader.GetAttribute("current"), out current) ||
                        !bool.TryParse(reader.GetAttribute("next"), out next) ||
                        !Enum.TryParse(reader.GetAttribute("transition"), out savedTransition) ||
                        !Enum.IsDefined(typeof(Transition), savedTransition) ||
                        (savedTransition == Transition.Working && next))
                        throw new XmlException("Invalid standing-session state.");
                    reader.Read();
                    if (reader.MoveToContent() != XmlNodeType.None)
                        throw new XmlException("Unexpected standing-session state content.");

                    day = savedDay;
                    seatedInCycle = seated;
                    completedStanding = standing;
                    CurrentStanding = current;
                    NextStanding = next;
                    transition = savedTransition;
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { PersistenceProblem = true; }
            catch (UnauthorizedAccessException) { PersistenceProblem = true; }
            catch (SecurityException) { PersistenceProblem = true; }
            catch (XmlException) { PersistenceProblem = true; }
        }

        private void Save()
        {
            string folder = Path.GetDirectoryName(file);
            string temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                Directory.CreateDirectory(folder);
                using (var writer = XmlWriter.Create(temporary))
                {
                    writer.WriteStartElement("standing");
                    writer.WriteAttributeString("version", "1");
                    writer.WriteAttributeString("day", day.ToString(DayFormat, CultureInfo.InvariantCulture));
                    writer.WriteAttributeString("seated", XmlConvert.ToString(seatedInCycle));
                    writer.WriteAttributeString("completed", XmlConvert.ToString(completedStanding));
                    writer.WriteAttributeString("current", XmlConvert.ToString(CurrentStanding));
                    writer.WriteAttributeString("next", XmlConvert.ToString(NextStanding));
                    writer.WriteAttributeString("transition", transition.ToString());
                    writer.WriteEndElement();
                }
                if (File.Exists(file))
                    File.Replace(temporary, file, null);
                else
                    File.Move(temporary, file);
                PersistenceProblem = false;
            }
            catch (IOException) { PersistenceProblem = true; }
            catch (UnauthorizedAccessException) { PersistenceProblem = true; }
            catch (SecurityException) { PersistenceProblem = true; }
            finally
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (SecurityException) { }
            }
        }
    }
}
