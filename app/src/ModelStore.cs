using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace Deimos
{
    /// <summary>Finds, downloads and verifies everything that lives on disk.</summary>
    public static class ModelStore
    {
        sealed class Item { public string Url, Target, Sha; public long Size; public bool Resume; }

        static readonly Dictionary<string, object> catalog = Load();
        static readonly object gate = new object();
        static string root;

        /// <summary>A "models" folder next to the program is used when present; otherwise the user's local app data.</summary>
        public static string Root
        {
            get
            {
                if (root != null) return root;
                string here = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                root = Directory.Exists(Path.Combine(here, "models")) ? here
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Deimos");
                Directory.CreateDirectory(root);
                return root;
            }
        }

        static Dictionary<string, object> Entry(string group, string id) { return (Dictionary<string, object>)((Dictionary<string, object>)catalog[group])[id]; }
        static Item Single(Dictionary<string, object> e, string target) { return new Item { Url = (string)e["url"], Target = target, Sha = (string)e["sha256"], Size = Convert.ToInt64(e["size"]) }; }

        public static string Speech(string id) { return Path.Combine(Root, id == "v3" ? @"models\asr" : @"models\asr-" + id); }
        public static long SpeechSize(string id) { return Convert.ToInt64(Entry("speech", id)["size"]); }
        public static bool SpeechReady(string id) { return File.Exists(Path.Combine(Speech(id), "tokens.txt")); } // folders are moved into place whole

        /// <summary>Strong translation models: one file each, run by llama.cpp.</summary>
        public static string Strong(string id) { return Path.Combine(Root, @"models\strong", id + ".gguf"); }
        public static long StrongSize(string id) { return Convert.ToInt64(Entry("strong", id)["size"]); }
        public static bool StrongReady(string id) { return File.Exists(Strong(id)) && File.Exists(Runner); }
        public static string Runner { get { return Path.Combine(Root, (string)((Dictionary<string, object>)catalog["runner"])["folder"], "llama-server.exe"); } }
        public static string Translation { get { return Path.Combine(Root, @"models\translation"); } }

        static Dictionary<string, object> Load()
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("catalog.json")))
                return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(r.ReadToEnd());
        }

        static Dictionary<string, object> Pairs { get { return (Dictionary<string, object>)catalog["pairs"]; } }
        public static bool HasPair(string pair) { return Pairs.ContainsKey(pair); }

        /// <summary>Light translation models needed to caption `from` (null = not known yet) in every target.</summary>
        public static List<string> PairsFor(string from, IEnumerable<string> targets, string model)
        {
            // The strong models know every caption language except Bosnian.
            var need = new List<string>(); var other = targets.Where(t => t != from && (model == Models.Firefox || t == "bs")).ToList();
            if (from != null && from != "en" && other.Count > 0) need.Add(from + "-en");
            need.AddRange(other.Where(t => t != "en").Select(t => "en-" + t));
            return need.Where(HasPair).Distinct().ToList();
        }

        public static bool IsReady(string pair) { return File.Exists(Path.Combine(Translation, pair, "model.bin")); }

        /// <summary>Unpacks the native engine embedded in the exe. Returns its folder.</summary>
        public static string EnsureEngine()
        {
            var asm = Assembly.GetExecutingAssembly();
            string dir = Path.Combine(Root, "engine-" + asm.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 8));
            if (File.Exists(Path.Combine(dir, "ready"))) return dir;
            foreach (var old in Directory.GetDirectories(Root, "engine-*")) try { Directory.Delete(old, true); } catch (Exception) { }
            Directory.CreateDirectory(dir);
            using (var zip = new ZipArchive(asm.GetManifestResourceStream("engine.zip")))
                foreach (var e in zip.Entries)
                    using (var from = e.Open()) using (var to = File.Create(Path.Combine(dir, e.Name))) from.CopyTo(to);
            File.WriteAllText(Path.Combine(dir, "ready"), "");
            return dir;
        }

        /// <summary>Downloads whatever is missing. progress receives a label and a 0..1 fraction.</summary>
        public static void Ensure(string speech, string translation, IEnumerable<string> pairs, Action<string, double> progress, Func<bool> cancelled)
        {
            lock (gate)
            {
                if (speech != null && !SpeechReady(speech)) InstallSpeech(speech, progress, cancelled);
                if (translation != null && translation != Models.Firefox && !StrongReady(translation)) InstallStrong(translation, progress, cancelled);
                foreach (var pair in pairs.Where(p => !IsReady(p)).ToList())
                {
                    string code = pair.StartsWith("en-") ? pair.Substring(3) : pair.Substring(0, pair.Length - 3);
                    string label = "Downloading " + Languages.Name(code), dir = Path.Combine(Translation, pair), tmp = dir + ".part";
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                    Directory.CreateDirectory(tmp);
                    var items = ((System.Collections.IEnumerable)Pairs[pair]).Cast<Dictionary<string, object>>().Select(f => new Item
                    {
                        Url = (string)catalog["base"] + f["path"], Target = Path.Combine(tmp, f["type"] + ".bin"),
                        Sha = (string)f["sha256"], Size = Convert.ToInt64(f["size"])
                    }).ToList();
                    Download(items, label, progress, cancelled);
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    Directory.Move(tmp, dir);
                }
            }
        }

        static void NeedSpace(long bytes)
        {
            long free = new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace;
            if (free < bytes) throw new IOException("Not enough disk space: this model needs " + Models.Size(bytes) + " free.");
        }

        static void InstallStrong(string id, Action<string, double> progress, Func<bool> cancelled)
        {
            if (!Models.HasRuntime) throw new IOException("This translation model needs the free Microsoft Visual C++ Redistributable (x64). Install it, or choose the Light model.");
            if (!File.Exists(Runner))
            {
                string dir = Path.GetDirectoryName(Runner), tmp = dir + ".part", zip = Path.Combine(tmp, "runner.zip");
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                Directory.CreateDirectory(tmp);
                Download(new List<Item> { Single((Dictionary<string, object>)catalog["runner"], zip) }, "Downloading translation engine", progress, cancelled);
                using (var z = ZipFile.OpenRead(zip))
                    foreach (var e in z.Entries.Where(e => e.Name == "llama-server.exe" || e.Name.StartsWith("LICENSE") || (e.Name.EndsWith(".dll") && (!e.Name.EndsWith("-impl.dll") || e.Name == "llama-server-impl.dll"))))
                        e.ExtractToFile(Path.Combine(tmp, e.Name));
                File.Delete(zip);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.Move(tmp, dir);
            }
            if (File.Exists(Strong(id))) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Strong(id)));
            var item = Single(Entry("strong", id), Strong(id) + ".part"); item.Resume = true;
            NeedSpace(item.Size - (File.Exists(item.Target) ? new FileInfo(item.Target).Length : 0) + (200L << 20));
            Download(new List<Item> { item }, "Downloading translation model", progress, cancelled);
            File.Move(item.Target, Strong(id));
        }

        static void InstallSpeech(string id, Action<string, double> progress, Func<bool> cancelled)
        {
            var a = Entry("speech", id); string dir = Speech(id), tmp = dir + ".part";
            NeedSpace(SpeechSize(id) * 3);
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            string tar = Path.Combine(tmp, "asr.tar.bz2");
            Download(new List<Item> { Single(a, tar) }, "Downloading speech model", progress, cancelled);
            progress("Unpacking speech model", -1);
            var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"), "-xf asr.tar.bz2") { WorkingDirectory = tmp, UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(i)) { p.WaitForExit(); if (p.ExitCode != 0) throw new IOException("Could not unpack the speech model."); }
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.Move(Path.Combine(tmp, (string)a["folder"]), dir);
            Directory.Delete(tmp, true);
        }

        static void Download(List<Item> items, string label, Action<string, double> progress, Func<bool> cancelled)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            long total = items.Sum(i => i.Size), done = 0; var buf = new byte[1 << 16]; var tick = Stopwatch.StartNew();
            progress(label, 0);
            foreach (var item in items)
            {
                using (var sha = SHA256.Create())
                {
                    var req = (HttpWebRequest)WebRequest.Create(item.Url); req.Timeout = 30000; long have = 0; int n;
                    if (item.Resume && File.Exists(item.Target))
                    {
                        // Continue an interrupted download; what is already here still counts for the final check.
                        using (var f = File.OpenRead(item.Target))
                            while (f.Length < item.Size && (n = f.Read(buf, 0, buf.Length)) > 0) { if (cancelled()) throw new OperationCanceledException(); sha.TransformBlock(buf, 0, n, null, 0); have += n; }
                        if (have > 0) req.AddRange(have);
                    }
                    using (var res = (HttpWebResponse)req.GetResponse()) using (var s = res.GetResponseStream()) using (var f = new FileStream(item.Target, have > 0 ? FileMode.Append : FileMode.Create))
                    {
                        if (have > 0 && res.StatusCode != HttpStatusCode.PartialContent) { f.SetLength(0); sha.Initialize(); have = 0; }
                        done += have;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (cancelled()) throw new OperationCanceledException();
                            f.Write(buf, 0, n); sha.TransformBlock(buf, 0, n, null, 0); done += n;
                            if (tick.ElapsedMilliseconds > 150) { progress(label, Math.Min(1, (double)done / total)); tick.Restart(); }
                        }
                    }
                    sha.TransformFinalBlock(buf, 0, 0);
                    if (BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant() != item.Sha) { File.Delete(item.Target); throw new IOException(label + " failed: the file arrived damaged. Try again."); }
                }
            }
        }
    }
}
