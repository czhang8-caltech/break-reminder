using System;
using System.IO;
using System.Xml;
using Microsoft.Win32;

namespace BreakReminder
{
    internal sealed class Preferences
    {
        public const int MaxWorkMinutes = 180;
        public const int MaxRestMinutes = 30;
        public const int MaxIdleMinutes = 30;
        public int WorkMinutes = 50;
        public int RestMinutes = 3;
        public int IdleMinutes = 5;
        public bool PauseForDevices = true;

        private static readonly string DefaultFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BreakReminder", "settings.xml");
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "BreakReminder";

        public static Preferences Load(string fileName = null)
        {
            var preferences = new Preferences();
            try
            {
                using (var reader = XmlReader.Create(fileName ?? DefaultFile))
                {
                    reader.MoveToContent();
                    if (reader.Name != "breakReminder")
                        return preferences;
                    preferences.WorkMinutes = ReadMinutes(reader.GetAttribute("workMinutes"), 50, MaxWorkMinutes);
                    preferences.RestMinutes = ReadMinutes(reader.GetAttribute("restMinutes"), 3, MaxRestMinutes);
                    preferences.IdleMinutes = ReadMinutes(reader.GetAttribute("idleMinutes"), 5, MaxIdleMinutes, 0);
                    bool autoPause;
                    if (bool.TryParse(reader.GetAttribute("pauseForDevices"), out autoPause))
                        preferences.PauseForDevices = autoPause;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (XmlException) { }
            return preferences;
        }

        public void Save(string fileName = null)
        {
            fileName = Path.GetFullPath(fileName ?? DefaultFile);
            string folder = Path.GetDirectoryName(fileName);
            Directory.CreateDirectory(folder);
            string temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var writer = XmlWriter.Create(temporary, new XmlWriterSettings { Indent = true }))
                {
                    writer.WriteStartElement("breakReminder");
                    writer.WriteAttributeString("workMinutes", XmlConvert.ToString(WorkMinutes));
                    writer.WriteAttributeString("restMinutes", XmlConvert.ToString(RestMinutes));
                    writer.WriteAttributeString("idleMinutes", XmlConvert.ToString(IdleMinutes));
                    writer.WriteAttributeString("pauseForDevices", XmlConvert.ToString(PauseForDevices));
                    writer.WriteEndElement();
                }
                if (File.Exists(fileName))
                    File.Replace(temporary, fileName, null);
                else
                    File.Move(temporary, fileName);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        public static bool StartsAtLogin()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(RunName) != null;
        }

        public static void SetStartAtLogin(bool enabled, string executable)
        {
            if (enabled)
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                    key.SetValue(RunName, "\"" + executable + "\"", RegistryValueKind.String);
                return;
            }
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (key != null)
                    key.DeleteValue(RunName, false);
        }

        private static int ReadMinutes(string value, int fallback, int maximum, int minimum = 1)
        {
            int minutes;
            return int.TryParse(value, out minutes) && minutes >= minimum && minutes <= maximum
                ? minutes : fallback;
        }
    }
}
