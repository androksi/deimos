using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Deimos
{
    /// <summary>A model the user can pick, with what it is good for and what it costs.</summary>
    public sealed class ModelChoice
    {
        public string Id, NameText, AboutText, Memory; public long Download; public Func<bool> Installed, Recommended;
        public string Name { get { return NameText; } }
        public string Tag { get { return Recommended != null && Recommended() ? "  Recommended for this PC" : ""; } }
        public string About { get { return AboutText; } }
        public string Cost { get { return Memory + (Installed == null ? "" : Installed() ? ", already downloaded" : ", " + Models.Size(Download) + " download"); } }
        public override string ToString() { return NameText; }
    }

    public static class Models
    {
        public const string Firefox = "firefox";

        public static readonly List<ModelChoice> Speech = new List<ModelChoice>
        {
            Hear("redux", "Light", "Parakeet Redux. Uses the least memory, but makes more mistakes.", "0.5 GB of memory", false),
            Hear("v3", "Standard", "Parakeet v3. Good balance for most PCs.", "0.9 GB of memory", false),
            Hear("ultra", "Precise", "Parakeet Ultra. Fewest mistakes overall, also with noise in the background.", "0.9 GB of memory", true),
        };

        public static readonly List<ModelChoice> Translation = new List<ModelChoice>
        {
            new ModelChoice { Id = Firefox, NameText = "Light", AboutText = "Firefox Translations. Fast on any PC, but takes slang and sayings literally.", Memory = "0.2 GB of memory, about 35 MB per language", Recommended = () => !StrongFits },
            Write("hymt-1.8b", "Strong", "Hy-MT3 1.8B. More natural, and copes better with slang and sayings.", "1.7 GB of graphics memory", () => StrongFits),
            Write("hymt-7b", "Strongest", "Hy-MT3 7B. The most natural, but captions update less often. Leaves little room for games.", "4.5 GB of graphics memory", null),
        };

        static ModelChoice Hear(string id, string name, string about, string memory, bool best)
        {
            return new ModelChoice { Id = id, NameText = name, AboutText = about, Memory = memory, Download = ModelStore.SpeechSize(id), Installed = () => ModelStore.SpeechReady(id), Recommended = () => best };
        }

        static ModelChoice Write(string id, string name, string about, string memory, Func<bool> best)
        {
            return new ModelChoice { Id = id, NameText = name, AboutText = about, Memory = memory, Download = ModelStore.StrongSize(id), Installed = () => ModelStore.StrongReady(id), Recommended = best };
        }

        public static ModelChoice SpeechOrDefault(string id) { return Speech.FirstOrDefault(m => m.Id == id) ?? Speech[1]; }
        public static ModelChoice TranslationOrDefault(string id) { return Translation.FirstOrDefault(m => m.Id == id) ?? Translation[0]; }

        public static string Size(long bytes) { return bytes >= 1000000000 ? (bytes / 1e9).ToString("F1") + " GB" : (bytes / 1e6).ToString("F0") + " MB"; }

        static bool StrongFits { get { return GraphicsMemory >= 3500L << 20 && HasRuntime; } }

        /// <summary>The strong models run on llama.cpp, which needs Microsoft's Visual C++ runtime.</summary>
        public static bool HasRuntime
        {
            get { return new[] { "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll" }.All(f => File.Exists(Path.Combine(Environment.SystemDirectory, f))); }
        }

        static long graphics = -1;
        /// <summary>Memory of the largest dedicated graphics card, in bytes.</summary>
        static long GraphicsMemory
        {
            get
            {
                if (graphics >= 0) return graphics;
                graphics = 0;
                try
                {
                    using (var cards = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                        foreach (var name in cards.GetSubKeyNames().Where(n => n.All(char.IsDigit)))
                            using (var card = cards.OpenSubKey(name)) { var v = card.GetValue("HardwareInformation.qwMemorySize"); if (v is long) graphics = Math.Max(graphics, (long)v); }
                }
                catch (Exception) { } // only used for the recommendation
                return graphics;
            }
        }
    }
}
