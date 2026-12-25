using System;
using System.IO;
using System.Xml;

namespace BreakReminder
{
    internal sealed class CountdownCheckpoint
    {
        public Phase Phase { get; set; }
        public double SecondsLeft { get; set; }
        public int WorkMinutes { get; set; }
        public DateTime ManualPauseUntil { get; set; }
        public ActivityEntry Block { get; set; }
        public Guid WorkNoteBlockId { get; set; }
    }

    internal sealed class CountdownStore
    {
        private readonly string file;

        public CountdownStore(string file = null)
        {
            this.file = Path.GetFullPath(file ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BreakReminder", "countdown.xml"));
        }

        public CountdownCheckpoint Load()
        {
            try
            {
                using (var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
                {
                    reader.MoveToContent();
                    if (reader.Name != "countdown" || reader.GetAttribute("version") != "1")
                        return null;
                    Phase phase;
                    if (!Enum.TryParse(reader.GetAttribute("phase"), out phase) || !Enum.IsDefined(typeof(Phase), phase))
                        return null;
                    double seconds = XmlConvert.ToDouble(reader.GetAttribute("seconds"));
                    int workMinutes = XmlConvert.ToInt32(reader.GetAttribute("workMinutes"));
                    Guid workNoteBlockId = Guid.Empty;
                    if (phase != Phase.Work)
                        Guid.TryParseExact(reader.GetAttribute("workNoteBlockId"), "D", out workNoteBlockId);
                    bool waitingForWorkNote = phase == Phase.Rest && workNoteBlockId != Guid.Empty;
                    if (double.IsNaN(seconds) || seconds < 0 || (seconds == 0 && !waitingForWorkNote) ||
                        seconds > 60 * Preferences.MaxWorkMinutes ||
                        workMinutes < 1 || workMinutes > Preferences.MaxWorkMinutes)
                        return null;
                    return new CountdownCheckpoint
                    {
                        Phase = phase, SecondsLeft = seconds, WorkMinutes = workMinutes,
                        ManualPauseUntil = ReadPause(reader), Block = ReadBlock(reader), WorkNoteBlockId = workNoteBlockId
                    };
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Security.SecurityException) { return null; }
            catch (XmlException) { return null; }
            catch (FormatException) { return null; }
            catch (ArgumentException) { return null; }
            catch (OverflowException) { return null; }
        }

        private static DateTime ReadPause(XmlReader reader)
        {
            long ticks;
            return long.TryParse(reader.GetAttribute("manualPauseTicks"), out ticks) &&
                ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks
                ? new DateTime(ticks, DateTimeKind.Utc) : DateTime.MinValue;
        }

        private static ActivityEntry ReadBlock(XmlReader reader)
        {
            Guid id;
            if (!Guid.TryParse(reader.GetAttribute("blockId"), out id) || id == Guid.Empty)
                return null;
            DateTime started = XmlConvert.ToDateTime(reader.GetAttribute("started"), XmlDateTimeSerializationMode.RoundtripKind);
            DateTime ended = XmlConvert.ToDateTime(reader.GetAttribute("ended"), XmlDateTimeSerializationMode.RoundtripKind);
            double seconds = XmlConvert.ToDouble(reader.GetAttribute("activeSeconds"));
            if (ended < started || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                return null;
            return new ActivityEntry { Id = id, StartedAt = started, EndedAt = ended, ActiveSeconds = seconds };
        }

        public void Save(CountdownCheckpoint state)
        {
            string folder = Path.GetDirectoryName(file);
            Directory.CreateDirectory(folder);
            string temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var writer = XmlWriter.Create(temporary))
                {
                    writer.WriteStartElement("countdown");
                    writer.WriteAttributeString("version", "1");
                    writer.WriteAttributeString("phase", state.Phase.ToString());
                    writer.WriteAttributeString("seconds", XmlConvert.ToString(state.SecondsLeft));
                    writer.WriteAttributeString("workMinutes", XmlConvert.ToString(state.WorkMinutes));
                    writer.WriteAttributeString("manualPauseTicks", XmlConvert.ToString(state.ManualPauseUntil.Ticks));
                    if (state.Phase != Phase.Work && state.WorkNoteBlockId != Guid.Empty)
                        writer.WriteAttributeString("workNoteBlockId", state.WorkNoteBlockId.ToString("D"));
                    if (state.Block != null)
                    {
                        writer.WriteAttributeString("blockId", state.Block.Id.ToString("D"));
                        writer.WriteAttributeString("started", XmlConvert.ToString(state.Block.StartedAt,
                            XmlDateTimeSerializationMode.RoundtripKind));
                        writer.WriteAttributeString("ended", XmlConvert.ToString(state.Block.EndedAt,
                            XmlDateTimeSerializationMode.RoundtripKind));
                        writer.WriteAttributeString("activeSeconds", XmlConvert.ToString(state.Block.ActiveSeconds));
                    }
                    writer.WriteEndElement();
                }
                if (File.Exists(file))
                    File.Replace(temporary, file, null);
                else
                    File.Move(temporary, file);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        public static ActivityEntry MergeBlock(ActivityEntry checkpoint, ActivityEntry saved)
        {
            if (saved == null)
                return checkpoint.Copy();
            var result = saved.Copy();
            result.ActiveSeconds = Math.Max(checkpoint.ActiveSeconds, saved.ActiveSeconds);
            if (checkpoint.EndedAt > saved.EndedAt)
                result.EndedAt = checkpoint.EndedAt;
            return result;
        }
    }
}
