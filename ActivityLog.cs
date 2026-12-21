using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace BreakReminder
{
    public enum Movement { Unrecorded, None, Walk, Stretch, WalkAndStretch, Other }

    public enum WaterUnit { Cups, Milliliters }

    public sealed class ActivityEntry
    {
        public const int MaximumMovementMinutes = 300;
        public const int MaximumMovementNoteLength = 200;

        public Guid Id { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime EndedAt { get; set; }
        public double ActiveSeconds { get; set; }
        public string Category { get; set; }
        public string Note { get; set; }
        public bool WaterRecorded { get; set; }
        public decimal WaterAmount { get; set; }
        public WaterUnit WaterUnit { get; set; }
        public int CupSizeMilliliters { get; set; }
        public Movement Movement { get; set; }
        public int MovementMinutes { get; set; }
        public string MovementNote { get; set; }
        public int Deferrals { get; set; }
        public bool RestCompleted { get; set; }

        public ActivityEntry Copy()
        {
            return (ActivityEntry)MemberwiseClone();
        }
    }

    internal sealed class ActivityLog
    {
        private static readonly string DefaultFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BreakReminder", "activity.xml");
        private const string WallTimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff";
        private readonly string fileName;

        public ActivityLog(string fileName = null)
        {
            this.fileName = Path.GetFullPath(fileName ?? DefaultFile);
        }

        public ActivityEntry[] ReadAll()
        {
            bool exists;
            return ReadAll(out exists);
        }

        public void Save(ActivityEntry entry)
        {
            if (entry == null)
                throw new ArgumentNullException("entry");

            XElement updated = WriteEntry(entry);
            string directory = Path.GetDirectoryName(fileName);
            Directory.CreateDirectory(directory);

            // Keep the exclusive lock through the whole read, update, and replace.
            using (new FileStream(fileName + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            {
                bool exists;
                var entries = new List<ActivityEntry>(ReadAll(out exists));
                int index = entries.FindIndex(item => item.Id == entry.Id);
                var root = new XElement("activityLog", new XAttribute("version", "1"));
                for (int i = 0; i < entries.Count; i++)
                    root.Add(i == index ? updated : WriteEntry(entries[i]));
                if (index < 0)
                    root.Add(updated);
                if (root.Elements().Any(element => element.Attribute("movementMinutes") != null ||
                                                   element.Attribute("movementNote") != null))
                    root.SetAttributeValue("version", "2");

                string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        var settings = new XmlWriterSettings { Indent = true, NewLineHandling = NewLineHandling.Entitize };
                        using (var writer = XmlWriter.Create(stream, settings))
                            root.Save(writer);
                        stream.Flush(true);
                    }

                    if (exists)
                        File.Replace(temporary, fileName, null);
                    else
                        File.Move(temporary, fileName);
                }
                catch
                {
                    try { File.Delete(temporary); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    throw;
                }
            }
        }

        private ActivityEntry[] ReadAll(out bool exists)
        {
            FileStream stream;
            try
            {
                stream = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            }
            catch (FileNotFoundException)
            {
                exists = false;
                return new ActivityEntry[0];
            }
            catch (DirectoryNotFoundException)
            {
                exists = false;
                return new ActivityEntry[0];
            }

            exists = true;
            using (stream)
            {
                try
                {
                    var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
                    using (var reader = XmlReader.Create(stream, settings))
                    {
                        XElement root = XDocument.Load(reader).Root;
                        string version = root == null ? null : (string)root.Attribute("version");
                        if (root == null || root.Name != "activityLog" ||
                            (version != "1" && version != "2") || root.Attributes().Count() != 1 ||
                            root.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
                            throw new FormatException("Unsupported activity log format.");

                        var ids = new HashSet<Guid>();
                        var entries = new List<ActivityEntry>();
                        foreach (XElement element in root.Elements())
                        {
                            ActivityEntry entry = ReadEntry(element, version == "2");
                            if (!ids.Add(entry.Id))
                                throw new FormatException("The activity log contains a duplicate entry ID.");
                            entries.Add(entry);
                        }
                        return entries.ToArray();
                    }
                }
                catch (XmlException ex) { throw InvalidLog(ex); }
                catch (FormatException ex) { throw InvalidLog(ex); }
                catch (OverflowException ex) { throw InvalidLog(ex); }
                catch (ArgumentException ex) { throw InvalidLog(ex); }
            }
        }

        private InvalidDataException InvalidLog(Exception inner)
        {
            return new InvalidDataException("Could not read the activity log at " + fileName + ".", inner);
        }

        private static ActivityEntry ReadEntry(XElement element, bool hasMovementDetails)
        {
            XAttribute movementMinutes = hasMovementDetails ? element.Attribute("movementMinutes") : null;
            XAttribute movementNote = hasMovementDetails ? element.Attribute("movementNote") : null;
            int expectedAttributes = 13 + (movementMinutes == null ? 0 : 1) + (movementNote == null ? 0 : 1);
            if (element.Name != "entry" || element.Attributes().Count() != expectedAttributes || element.Nodes().Any())
                throw new FormatException("Invalid activity entry.");

            var entry = new ActivityEntry
            {
                Id = Guid.Parse(RequiredAttribute(element, "id")),
                StartedAt = ParseWallTime(RequiredAttribute(element, "started")),
                EndedAt = ParseWallTime(RequiredAttribute(element, "ended")),
                ActiveSeconds = XmlConvert.ToDouble(RequiredAttribute(element, "activeSeconds")),
                Category = RequiredAttribute(element, "category"),
                Note = RequiredAttribute(element, "note"),
                WaterRecorded = XmlConvert.ToBoolean(RequiredAttribute(element, "waterRecorded")),
                WaterAmount = XmlConvert.ToDecimal(RequiredAttribute(element, "waterAmount")),
                WaterUnit = ParseEnum<WaterUnit>(RequiredAttribute(element, "waterUnit")),
                CupSizeMilliliters = XmlConvert.ToInt32(RequiredAttribute(element, "cupSizeMilliliters")),
                Movement = ParseEnum<Movement>(RequiredAttribute(element, "movement")),
                MovementMinutes = movementMinutes == null ? 0 : XmlConvert.ToInt32(movementMinutes.Value),
                MovementNote = movementNote == null ? string.Empty : movementNote.Value,
                Deferrals = XmlConvert.ToInt32(RequiredAttribute(element, "deferrals")),
                RestCompleted = XmlConvert.ToBoolean(RequiredAttribute(element, "restCompleted"))
            };
            Validate(entry);
            return entry;
        }

        private static XElement WriteEntry(ActivityEntry entry)
        {
            Validate(entry);
            var element = new XElement("entry",
                new XAttribute("id", entry.Id.ToString("D")),
                new XAttribute("started", FormatWallTime(entry.StartedAt)),
                new XAttribute("ended", FormatWallTime(entry.EndedAt)),
                new XAttribute("activeSeconds", XmlConvert.ToString(entry.ActiveSeconds)),
                new XAttribute("category", entry.Category ?? string.Empty),
                new XAttribute("note", entry.Note ?? string.Empty),
                new XAttribute("waterRecorded", XmlConvert.ToString(entry.WaterRecorded)),
                new XAttribute("waterAmount", XmlConvert.ToString(entry.WaterAmount)),
                new XAttribute("waterUnit", entry.WaterUnit),
                new XAttribute("cupSizeMilliliters", XmlConvert.ToString(entry.CupSizeMilliliters)),
                new XAttribute("movement", entry.Movement),
                new XAttribute("deferrals", XmlConvert.ToString(entry.Deferrals)),
                new XAttribute("restCompleted", XmlConvert.ToString(entry.RestCompleted)));
            if (entry.MovementMinutes > 0)
                element.Add(new XAttribute("movementMinutes", XmlConvert.ToString(entry.MovementMinutes)));
            if (!string.IsNullOrEmpty(entry.MovementNote))
                element.Add(new XAttribute("movementNote", entry.MovementNote));
            return element;
        }

        private static void Validate(ActivityEntry entry)
        {
            if (entry.Id == Guid.Empty)
                throw new ArgumentException("An activity entry must have an ID.", "entry");
            if (entry.StartedAt == DateTime.MinValue || entry.EndedAt == DateTime.MinValue)
                throw new ArgumentException("An activity entry must have start and end times.", "entry");
            if (double.IsNaN(entry.ActiveSeconds) || entry.ActiveSeconds < 0 ||
                entry.ActiveSeconds > TimeSpan.MaxValue.TotalSeconds)
                throw new ArgumentException("Active seconds must represent a finite non-negative duration.", "entry");
            if (entry.WaterAmount < 0 || entry.WaterAmount > int.MaxValue || entry.CupSizeMilliliters < 0 ||
                entry.Deferrals < 0 || !Enum.IsDefined(typeof(WaterUnit), entry.WaterUnit) ||
                !Enum.IsDefined(typeof(Movement), entry.Movement))
                throw new ArgumentException("An activity entry contains an invalid water, movement, or deferral value.", "entry");
            if (entry.MovementMinutes < 0 || entry.MovementMinutes > ActivityEntry.MaximumMovementMinutes ||
                (entry.MovementNote != null && entry.MovementNote.Length > ActivityEntry.MaximumMovementNoteLength))
                throw new ArgumentException("An activity entry contains invalid movement details.", "entry");
        }

        private static string RequiredAttribute(XElement element, string name)
        {
            var attribute = element.Attribute(name);
            if (attribute == null)
                throw new FormatException("Missing activity entry field " + name + ".");
            return attribute.Value;
        }

        private static T ParseEnum<T>(string value) where T : struct
        {
            T result;
            if (!Enum.TryParse<T>(value, out result) || result.ToString() != value)
                throw new FormatException("Invalid " + typeof(T).Name + " value.");
            return result;
        }

        private static DateTime ParseWallTime(string value)
        {
            return DateTime.ParseExact(value, WallTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None);
        }

        private static string FormatWallTime(DateTime value)
        {
            return AsWallTime(value).ToString(WallTimeFormat, CultureInfo.InvariantCulture);
        }

        internal static DateTime AsWallTime(DateTime value)
        {
            if (value.Kind == DateTimeKind.Utc)
                value = value.ToLocalTime();
            return DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        }
    }

    internal sealed class ActivitySummary
    {
        public double ActiveSeconds { get; private set; }
        public Dictionary<string, double> SecondsByCategory { get; private set; }
        public int Blocks { get; private set; }
        public decimal WaterMilliliters { get; private set; }
        public decimal UncalibratedCups { get; private set; }
        public int WaterEntries { get; private set; }
        public int MovementEntries { get; private set; }
        public int MovedBreaks { get; private set; }
        public int MovementMinutes { get; private set; }
        public int Deferrals { get; private set; }
        public int CompletedBreaks { get; private set; }

        private ActivitySummary()
        {
            SecondsByCategory = new Dictionary<string, double>(StringComparer.Ordinal);
        }

        // Assign the entire block to the local day on which the work block ended.
        public static ActivitySummary Create(IEnumerable<ActivityEntry> entries, DateTime start, DateTime endExclusive)
        {
            var summary = new ActivitySummary();
            start = ActivityLog.AsWallTime(start);
            endExclusive = ActivityLog.AsWallTime(endExclusive);
            foreach (ActivityEntry entry in entries)
            {
                DateTime endedAt = ActivityLog.AsWallTime(entry.EndedAt);
                if (endedAt < start || endedAt >= endExclusive)
                    continue;

                summary.Blocks++;
                summary.ActiveSeconds += entry.ActiveSeconds;
                string category = string.IsNullOrWhiteSpace(entry.Category) ? "未分类" : entry.Category.Trim();
                double previous;
                summary.SecondsByCategory.TryGetValue(category, out previous);
                summary.SecondsByCategory[category] = previous + entry.ActiveSeconds;
                summary.Deferrals += entry.Deferrals;
                if (entry.RestCompleted)
                    summary.CompletedBreaks++;
                if (entry.Movement != Movement.Unrecorded)
                {
                    summary.MovementEntries++;
                    if (entry.Movement != Movement.None)
                    {
                        summary.MovedBreaks++;
                        if (entry.MovementMinutes > 0)
                            summary.MovementMinutes += entry.MovementMinutes;
                    }
                }

                if (!entry.WaterRecorded)
                    continue;

                summary.WaterEntries++;
                if (entry.WaterUnit == WaterUnit.Milliliters)
                    summary.WaterMilliliters += entry.WaterAmount;
                else if (entry.CupSizeMilliliters > 0)
                    summary.WaterMilliliters += entry.WaterAmount * entry.CupSizeMilliliters;
                else
                    summary.UncalibratedCups += entry.WaterAmount;
            }
            return summary;
        }
    }
}
