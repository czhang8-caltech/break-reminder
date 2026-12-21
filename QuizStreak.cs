using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace BreakReminder
{
    internal sealed class QuizStreak
    {
        private const int MaxFileBytes = 64;
        private readonly string fileName;
        private bool loaded;
        // These preserve answers given before a temporarily inaccessible file can be read.
        private int initialRun;
        private bool hadWrongAnswer;

        public int Current { get; private set; }
        public int Best { get; private set; }
        public bool PersistenceProblem { get; private set; }

        public QuizStreak(string fileName = null)
        {
            this.fileName = Path.GetFullPath(fileName ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BreakReminder", "quiz-streak.txt"));
            TryLoad();
        }

        public void Record(bool correct)
        {
            if (!loaded) TryLoad();

            Current = correct ? Add(Current, 1) : 0;
            Best = Math.Max(Best, Current);

            if (!loaded)
            {
                if (!correct) hadWrongAnswer = true;
                if (!hadWrongAnswer) initialRun = Current;
                return;
            }

            Save();
        }

        private void TryLoad()
        {
            int savedCurrent = 0;
            int savedBest = 0;
            try
            {
                using (var stream = File.Open(fileName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    var buffer = new char[MaxFileBytes + 1];
                    if (stream.Length > MaxFileBytes ||
                        !TryParse(new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length)),
                            out savedCurrent, out savedBest))
                    {
                        // Start fresh on the next submission if the saved counters are invalid.
                        PersistenceProblem = true;
                        savedCurrent = savedBest = 0;
                    }
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { PersistenceProblem = true; return; }
            catch (UnauthorizedAccessException) { PersistenceProblem = true; return; }

            int combinedRun = Add(savedCurrent, initialRun);
            if (!hadWrongAnswer) Current = combinedRun;
            Best = Math.Max(Best, Math.Max(savedBest, combinedRun));
            loaded = true;
        }

        private static bool TryParse(string text, out int current, out int best)
        {
            current = best = 0;
            var fields = text.Trim().Split(' ');
            return text.Length <= MaxFileBytes && fields.Length == 2 &&
                int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out current) &&
                int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out best) && current <= best;
        }

        private static int Add(int current, int amount)
        {
            return (int)Math.Min(int.MaxValue, (long)current + amount);
        }

        private void Save()
        {
            var tempFile = fileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool createdTemp = false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(fileName));
                var bytes = Encoding.UTF8.GetBytes(string.Format(CultureInfo.InvariantCulture, "{0} {1}", Current, Best));
                using (var stream = new FileStream(tempFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    createdTemp = true;
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(fileName)) File.Replace(tempFile, fileName, null);
                else File.Move(tempFile, fileName);
                createdTemp = false;
                PersistenceProblem = false;
            }
            catch (IOException) { PersistenceProblem = true; }
            catch (UnauthorizedAccessException) { PersistenceProblem = true; }
            finally
            {
                if (createdTemp)
                {
                    try { File.Delete(tempFile); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
    }
}
