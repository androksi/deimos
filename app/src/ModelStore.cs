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
        sealed class Item { public string Url, Target, Sha; public long Size; }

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

        public static string Asr { get { return Path.Combine(Root, @"models\asr"); } }
        public static string Translation { get { return Path.Combine(Root, @"models\translation"); } }

        static Dictionary<string, object> Load()
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("catalog.json")))
                return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(r.ReadToEnd());
        }

        static Dictionary<string, object> Pairs { get { return (Dictionary<string, object>)catalog["pairs"]; } }
        public static bool HasPair(string pair) { return Pairs.ContainsKey(pair); }

        /// <summary>Translation models needed to caption `from` (null = not known yet) in every target.</summary>
        public static List<string> PairsFor(string from, IEnumerable<string> targets)
        {
            var need = new List<string>(); var other = targets.Where(t => t != from).ToList();
            if (from != null && from != "en" && other.Count > 0) need.Add(from + "-en");
            need.AddRange(other.Where(t => t != "en").Select(t => "en-" + t));
            return need.Where(HasPair).Distinct().ToList();
        }

        public static bool IsReady(string pair) { return File.Exists(Path.Combine(Translation, pair, "model.bin")); }
        static bool AsrReady { get { return File.Exists(Path.Combine(Asr, "tokens.txt")) && File.Exists(Path.Combine(Asr, "encoder.int8.weights")); } }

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
        public static void Ensure(bool asr, IEnumerable<string> pairs, Action<string, double> progress, Func<bool> cancelled)
        {
            lock (gate)
            {
                if (asr && !AsrReady) InstallAsr(progress, cancelled);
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

        static void InstallAsr(Action<string, double> progress, Func<bool> cancelled)
        {
            var a = (Dictionary<string, object>)catalog["asr"];
            string tmp = Path.Combine(Root, @"models\asr.part");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            string tar = Path.Combine(tmp, "asr.tar.bz2");
            Download(new List<Item> { new Item { Url = (string)a["url"], Target = tar, Sha = (string)a["sha256"], Size = Convert.ToInt64(a["size"]) } },
                "Downloading speech model", progress, cancelled);
            progress("Unpacking speech model", -1);
            var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"), "-xf asr.tar.bz2") { WorkingDirectory = tmp, UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(i)) { p.WaitForExit(); if (p.ExitCode != 0) throw new IOException("Could not unpack the speech model."); }
            if (Directory.Exists(Asr)) Directory.Delete(Asr, true);
            Directory.Move(Path.Combine(tmp, (string)a["folder"]), Asr);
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
                    var req = WebRequest.Create(item.Url); req.Timeout = 30000;
                    using (var res = req.GetResponse()) using (var s = res.GetResponseStream()) using (var f = File.Create(item.Target))
                    {
                        int n;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (cancelled()) throw new OperationCanceledException();
                            f.Write(buf, 0, n); sha.TransformBlock(buf, 0, n, null, 0); done += n;
                            if (tick.ElapsedMilliseconds > 150) { progress(label, Math.Min(1, (double)done / total)); tick.Restart(); }
                        }
                    }
                    sha.TransformFinalBlock(buf, 0, 0);
                    if (BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant() != item.Sha) throw new IOException(label + " failed: the file arrived damaged. Try again.");
                }
            }
        }
    }
}
