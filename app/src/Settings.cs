using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace Deimos
{
    public sealed class CaptionSettings
    {
        public string Language { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    public sealed class Settings
    {
        public string Native { get; set; }
        public List<CaptionSettings> Captions { get; set; }
        public string Source { get; set; }        // "pc", "mic" or "both"
        public string OutputDevice { get; set; }  // null = Windows default
        public string Microphone { get; set; }
        public string Spoken { get; set; }        // null = detect
        public string SpeechModel { get; set; }       // null = standard
        public string TranslationModel { get; set; }  // null = light
        public double TextSize { get; set; }
        public double Background { get; set; }

        static string FilePath { get { return Path.Combine(ModelStore.Root, "settings.json"); } }

        public static Settings Load()
        {
            try
            {
                var s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath));
                if (s != null && s.Native != null && s.Captions != null && s.Captions.Count > 0) return s;
            }
            catch (Exception) { }
            string ui = CultureInfo.InstalledUICulture.Name.StartsWith("zh") ? "zh-Hans" : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            if (!Languages.Caption.Any(l => l.Code == ui)) ui = "en";
            return new Settings { Native = ui, Source = "pc", TextSize = 26, Background = 0.75, Captions = new List<CaptionSettings> { new CaptionSettings { Language = ui } } };
        }

        public void Save() { try { File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this)); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
