using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Xml;

namespace BreakReminder
{
    internal sealed class QuestionHistory
    {
        private const int MaxKeyLength = 2048;
        private readonly string file;
        private readonly Dictionary<string, DateTime> shown = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private bool loaded;
        private bool preserveOriginal;

        public QuestionHistory(string fileName = null)
        {
            file = Path.GetFullPath(fileName ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BreakReminder", "question-history.xml"));
        }

        public bool PersistenceProblem { get; private set; }

        public bool HasSeen(string key, DateTime nowUtc)
        {
            ValidateKey(key);
            DateTime cutoff = Cutoff(nowUtc);
            EnsureLoaded(cutoff);
            DateTime previous;
            return shown.TryGetValue(key, out previous) && previous > cutoff;
        }

        public void RecordShown(string key, DateTime nowUtc)
        {
            if (HasSeen(key, nowUtc))
                return;

            DateTime cutoff = Cutoff(nowUtc);
            foreach (string old in shown.Where(entry => entry.Value <= cutoff).Select(entry => entry.Key).ToArray())
                shown.Remove(old);
            shown[key] = AsUtc(nowUtc);
            if (!preserveOriginal)
                Save();
        }

        private static DateTime Cutoff(DateTime now)
        {
            DateTime utc = AsUtc(now);
            return utc.Year == 1 && utc.Month <= 3 ? DateTime.MinValue : utc.AddMonths(-3);
        }

        private static DateTime AsUtc(DateTime date)
        {
            return date.Kind == DateTimeKind.Local ? date.ToUniversalTime() : DateTime.SpecifyKind(date, DateTimeKind.Utc);
        }

        private static void ValidateKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > MaxKeyLength)
                throw new ArgumentException("Invalid challenge key.", "key");
            XmlConvert.VerifyXmlChars(key);
        }

        private void EnsureLoaded(DateTime cutoff)
        {
            if (loaded)
                return;
            loaded = true;
            try
            {
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
                using (var reader = XmlReader.Create(file, settings))
                {
                    reader.MoveToContent();
                    if (reader.Name != "questionHistory" || reader.AttributeCount != 1 || reader.GetAttribute("version") != "1")
                        throw new XmlException("Invalid question history.");
                    if (!reader.IsEmptyElement)
                    {
                        reader.ReadStartElement();
                        while (reader.MoveToContent() == XmlNodeType.Element)
                        {
                            if (reader.Name != "shown" || reader.AttributeCount != 2 || !reader.IsEmptyElement)
                                throw new XmlException("Invalid challenge exposure.");
                            string key = reader.GetAttribute("key");
                            ValidateKey(key);
                            DateTime date = XmlConvert.ToDateTime(reader.GetAttribute("utc"), XmlDateTimeSerializationMode.Utc);
                            DateTime previous;
                            if (date > cutoff && (!shown.TryGetValue(key, out previous) || date > previous))
                                shown[key] = date;
                            reader.Read();
                        }
                        reader.ReadEndElement();
                    }
                    else
                        reader.Read();
                    if (reader.MoveToContent() != XmlNodeType.None)
                        throw new XmlException("Unexpected content after question history.");
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception error)
            {
                if (!(error is IOException) && !(error is UnauthorizedAccessException) && !(error is SecurityException) &&
                    !(error is XmlException) && !(error is FormatException) && !(error is ArgumentException) &&
                    !(error is OverflowException))
                    throw;
                preserveOriginal = PersistenceProblem = true;
            }
        }

        private void Save()
        {
            string folder = Path.GetDirectoryName(file);
            string temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                Directory.CreateDirectory(folder);
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { NewLineHandling = NewLineHandling.Entitize }))
                    {
                        writer.WriteStartElement("questionHistory");
                        writer.WriteAttributeString("version", "1");
                        foreach (var entry in shown)
                        {
                            writer.WriteStartElement("shown");
                            writer.WriteAttributeString("key", entry.Key);
                            writer.WriteAttributeString("utc", XmlConvert.ToString(entry.Value, XmlDateTimeSerializationMode.Utc));
                            writer.WriteEndElement();
                        }
                        writer.WriteEndElement();
                    }
                    stream.Flush(true);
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
