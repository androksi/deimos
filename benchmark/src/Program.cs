using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using SherpaOnnx;

namespace Deimos
{
    static class Program
    {
        const int Rate = 16000;
        static string root, model;
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        static Process translator;
        static StreamWriter log;

        static string Opt(string[] a, string k, string d) { int i = Array.IndexOf(a, "--" + k); return i < 0 ? d : a[i + 1]; }

        static int Main(string[] a)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            root = Path.GetFullPath(Opt(a, "data", "downloads"));
            model = Path.Combine(root, Opt(a, "model", @"asr\sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8"));
            string mode = a[0];
            int threads = int.Parse(Opt(a, "threads", "4"));
            string provider = Opt(a, "provider", "cpu");
            log = new StreamWriter(Opt(a, "log", "results/last-run.log"), false, new UTF8Encoding(false)) { AutoFlush = true };

            if (Opt(a, "qos", "high") == "high") HighQoS();
            var sw = Stopwatch.StartNew();
            var rec = CreateRecognizer(threads, provider);
            Print("asr_load_ms=" + sw.ElapsedMilliseconds + " threads=" + threads + " provider=" + (provider == "cpu" ? "default" : "low-memory"));
            if (mode == "decode") { Decode(rec, Opt(a, "wavs", "").Split(';')); return 0; }

            StartTranslator(Opt(a, "node", "node"));
            var targets = Opt(a, "targets", "pt").Split(',');
            string from = Opt(a, "from", null);
            var live = new LivePipeline(rec, from, targets, double.Parse(Opt(a, "interval", "0.6"), System.Globalization.CultureInfo.InvariantCulture));
            // Warm up so the first caption is not penalised.
            using (var s = rec.CreateStream()) { s.AcceptWaveform(Rate, new float[Rate]); rec.Decode(s); }
            foreach (var l in Opt(a, "warm", from ?? "ru,es,pt,en").Split(',')) Translate("ok", l, targets);

            if (mode == "stream") live.RunFile(Opt(a, "wavs", "").Split(';'), double.Parse(Opt(a, "gap", "1.5"), System.Globalization.CultureInfo.InvariantCulture));
            else live.RunLoopback(Opt(a, "wavs", "").Split(';'));
            translator.StandardInput.Close();
            return 0;
        }

        [System.Runtime.InteropServices.DllImport("kernel32")] static extern bool SetProcessInformation(IntPtr h, int cls, ref Throttle t, int size);
        struct Throttle { public uint Version, ControlMask, StateMask; }

        /// <summary>Tells Windows not to run this background process in power-saving mode (EcoQoS).</summary>
        static void HighQoS()
        {
            var t = new Throttle { Version = 1, ControlMask = 1, StateMask = 0 };
            SetProcessInformation(Process.GetCurrentProcess().Handle, 4, ref t, 12);
            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.AboveNormal;
        }

        public static void Print(string s) { Console.WriteLine(s); log.WriteLine(s); }

        static OfflineRecognizer CreateRecognizer(int threads, string provider)
        {
            var c = new OfflineRecognizerConfig();
            c.FeatConfig.SampleRate = Rate; c.FeatConfig.FeatureDim = 80;
            c.ModelConfig.Transducer.Encoder = Directory.GetFiles(model, "encoder*.onnx")[0];
            c.ModelConfig.Transducer.Decoder = Directory.GetFiles(model, "decoder*.onnx")[0];
            c.ModelConfig.Transducer.Joiner = Directory.GetFiles(model, "joiner*.onnx")[0];
            c.ModelConfig.Tokens = Path.Combine(model, "tokens.txt");
            c.ModelConfig.ModelType = "nemo_transducer";
            c.ModelConfig.NumThreads = threads;
            c.ModelConfig.Provider = provider == "low" ? "cpu:" + Path.GetFullPath("src/ort.config") : provider;
            c.DecodingMethod = "greedy_search";
            return new OfflineRecognizer(c);
        }

        static void Decode(OfflineRecognizer rec, string[] wavs)
        {
            foreach (var w in wavs)
            {
                var x = ReadWav(w); var times = new List<long>(); string text = "";
                for (int i = 0; i < 8; i++)
                {
                    var sw = Stopwatch.StartNew();
                    using (var s = rec.CreateStream()) { s.AcceptWaveform(Rate, x); rec.Decode(s); text = s.Result.Text; }
                    times.Add(sw.ElapsedMilliseconds);
                }
                Print(string.Format("{0} audio={1:F1}s decode_ms={2} | {3}", Path.GetFileName(w), x.Length / 16000.0, string.Join(",", times), text));
            }
            var p = Process.GetCurrentProcess(); p.Refresh();
            Print("private_mb=" + p.PrivateMemorySize64 / 1048576 + " working_set_mb=" + p.WorkingSet64 / 1048576);
        }

        static void StartTranslator(string node)
        {
            var i = new ProcessStartInfo(node, "src/translator.js \"" + root + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
            translator = Process.Start(i); translator.StandardOutput.ReadLine();
        }

        public static Process Translator { get { return translator; } }

        public static Dictionary<string, object> Translate(string text, string from, string[] targets)
        {
            var q = new Dictionary<string, object> { { "text", text }, { "targets", targets } };
            if (from != null) q["from"] = from;
            var b = Encoding.UTF8.GetBytes(Json.Serialize(q) + "\n");
            translator.StandardInput.BaseStream.Write(b, 0, b.Length); translator.StandardInput.BaseStream.Flush();
            return Json.Deserialize<Dictionary<string, object>>(translator.StandardOutput.ReadLine());
        }

        public static float[] ReadWav(string path)
        {
            var b = File.ReadAllBytes(path); int ch = 1, rate = Rate, bits = 16, tag = 1;
            for (int p = 12; p + 8 <= b.Length;)
            {
                string id = Encoding.ASCII.GetString(b, p, 4); int n = BitConverter.ToInt32(b, p + 4); p += 8;
                if (id == "fmt ") { tag = BitConverter.ToUInt16(b, p); ch = BitConverter.ToUInt16(b, p + 2); rate = BitConverter.ToInt32(b, p + 4); bits = BitConverter.ToUInt16(b, p + 14); }
                if (id == "data")
                {
                    if (bits != 16) throw new Exception("unsupported wav " + tag + "/" + bits);
                    n = Math.Min(n, b.Length - p); int frames = n / (2 * ch); var x = new float[frames];
                    for (int i = 0; i < frames; i++) x[i] = BitConverter.ToInt16(b, p + i * 2 * ch) / 32768f;
                    if (rate == Rate) return x;
                    var y = new float[(long)frames * Rate / rate];
                    for (int i = 0; i < y.Length; i++) { double t = (double)i * rate / Rate; int k = (int)t; float u = x[k], v = k + 1 < frames ? x[k + 1] : u; y[i] = (float)(u + (v - u) * (t - k)); }
                    return y;
                }
                p += n + (n & 1);
            }
            throw new Exception("no data in " + path);
        }
    }

    sealed class LivePipeline
    {
        const int Rate = 16000, Window = 512;
        readonly OfflineRecognizer rec; readonly string from; readonly string[] targets; readonly double interval;
        readonly BlockingCollection<float[]> queue = new BlockingCollection<float[]>();
        readonly Stopwatch clock = new Stopwatch();
        readonly List<double> wordLag = new List<double>(), finalLag = new List<double>(), asrMs = new List<double>(), mtMs = new List<double>();
        readonly List<KeyValuePair<int, double>> shown = new List<KeyValuePair<int, double>>();
        readonly VoiceActivityDetector vad;
        readonly List<float> speech = new List<float>(), pending = new List<float>();
        long fed, speechStart, lastPartialAt; bool talking;

        public LivePipeline(OfflineRecognizer r, string from, string[] targets, double interval)
        {
            rec = r; this.from = from; this.targets = targets; this.interval = interval;
            var c = new VadModelConfig();
            c.SileroVad.Model = Path.Combine(Path.GetFullPath("downloads"), @"vad\silero_vad.onnx");
            c.SileroVad.Threshold = 0.5f; c.SileroVad.MinSilenceDuration = 0.4f; c.SileroVad.MinSpeechDuration = 0.25f;
            c.SileroVad.WindowSize = Window; c.SileroVad.MaxSpeechDuration = 10f;
            c.SampleRate = Rate; c.NumThreads = 1;
            vad = new VoiceActivityDetector(c, 60);
        }

        public void RunFile(string[] wavs, double gap)
        {
            var all = new List<float>(new float[Rate / 2]);
            foreach (var w in wavs) { all.AddRange(Program.ReadWav(w)); all.AddRange(new float[(int)(gap * Rate)]); }
            all.AddRange(new float[Rate]);
            var x = all.ToArray();
            var feeder = new Thread(() =>
            {
                for (int i = 0; i < x.Length; i += 800)
                {
                    int n = Math.Min(800, x.Length - i); var c = new float[n]; Array.Copy(x, i, c, 0, n);
                    double due = (i + n) * 1000.0 / Rate; // a chunk only exists once it has been "spoken"
                    while (clock.Elapsed.TotalMilliseconds < due) Thread.Sleep(5);
                    queue.Add(c);
                }
                queue.CompleteAdding();
            });
            Measure(feeder, x.Length / (double)Rate);
        }

        public void RunLoopback(string[] wavs)
        {
            // Privacy guard: never transcribe audio the user happens to be playing.
            double peak = 0; var g = Stopwatch.StartNew();
            LoopbackCapture.Run(s => { foreach (var v in s) peak = Math.Max(peak, Math.Abs(v)); }, () => g.ElapsedMilliseconds > 1500);
            if (peak > 0.001) { Program.Print("SKIPPED: something is already playing on this PC"); return; }
            bool done = false; float max = 0;
            var player = new Thread(() =>
            {
                Thread.Sleep(600);
                foreach (var w in wavs) { using (var p = new System.Media.SoundPlayer(w)) p.PlaySync(); Thread.Sleep(1500); }
                done = true;
            });
            var feeder = new Thread(() => { player.Start(); LoopbackCapture.Run(s => { foreach (var v in s) max = Math.Max(max, Math.Abs(v)); queue.Add(s); }, () => done); queue.CompleteAdding(); });
            Measure(feeder, 0);
            Program.Print("loopback_peak=" + max.ToString("F3"));
        }

        void Measure(Thread feeder, double seconds)
        {
            var me = Process.GetCurrentProcess(); var tr = Program.Translator; tr.Refresh();
            var c0 = me.TotalProcessorTime; var t0 = tr.TotalProcessorTime;
            clock.Start(); feeder.Start();
            foreach (var first in queue.GetConsumingEnumerable())
            {
                pending.AddRange(first); float[] more; while (queue.TryTake(out more)) pending.AddRange(more);
                Process16k();
            }
            vad.Flush(); DrainFinals();
            double wall = clock.Elapsed.TotalSeconds; me.Refresh(); tr.Refresh();
            double cpu = (me.TotalProcessorTime - c0).TotalSeconds, tcpu = (tr.TotalProcessorTime - t0).TotalSeconds;
            Program.Print("");
            Program.Print(string.Format("word_lag_s    median={0:F2} p90={1:F2} max={2:F2} (spoken -> translated on screen, n={3})", P(wordLag, .5), P(wordLag, .9), P(wordLag, 1), wordLag.Count));
            Program.Print(string.Format("final_lag_s   median={0:F2} max={1:F2} (end of phrase -> final translation)", P(finalLag, .5), P(finalLag, 1)));
            Program.Print(string.Format("asr_ms        median={0:F0} max={1:F0}   translate_ms median={2:F0} max={3:F0}", P(asrMs, .5), P(asrMs, 1), P(mtMs, .5), P(mtMs, 1)));
            Program.Print(string.Format("cpu_percent_of_pc asr={0:F1} translate={1:F1} (wall {2:F0}s)", 100 * cpu / wall / Environment.ProcessorCount, 100 * tcpu / wall / Environment.ProcessorCount, wall));
            Program.Print(string.Format("memory_mb private: app={0} translator={1} | working set: app={2} translator={3}", me.PrivateMemorySize64 / 1048576, tr.PrivateMemorySize64 / 1048576, me.WorkingSet64 / 1048576, tr.WorkingSet64 / 1048576));
        }

        static double P(List<double> v, double p) { if (v.Count == 0) return double.NaN; var s = v.OrderBy(d => d).ToList(); return s[(int)Math.Min(s.Count - 1, p * s.Count)]; }

        void Process16k()
        {
            int i = 0;
            for (; i + Window <= pending.Count; i += Window)
            {
                var w = pending.GetRange(i, Window).ToArray();
                vad.AcceptWaveform(w); fed += Window; speech.AddRange(w);
                bool now = vad.IsSpeechDetected();
                if (now && !talking) { talking = true; Trim(Rate * 6 / 10); speechStart = fed - speech.Count; lastPartialAt = fed; }
                if (!talking) Trim(Rate);
                if (!vad.IsEmpty()) DrainFinals();
            }
            pending.RemoveRange(0, i);
            if (talking && fed - lastPartialAt >= interval * Rate) { lastPartialAt = fed; Caption(speech.ToArray(), speechStart, false); }
        }

        void Trim(int keep) { if (speech.Count > keep) speech.RemoveRange(0, speech.Count - keep); }

        void DrainFinals()
        {
            while (!vad.IsEmpty())
            {
                var s = vad.Front(); vad.Pop();
                // The VAD trims the first word; use our own buffer, which starts a little earlier.
                long end = s.Start + s.Samples.Length, first = Math.Min(s.Start, Math.Max(speechStart, s.Start - Rate * 6 / 10));
                int off = (int)(first - (fed - speech.Count)), len = (int)(end - first);
                if (off >= 0 && off + len <= speech.Count) Caption(speech.GetRange(off, len).ToArray(), first, true);
                else Caption(s.Samples, s.Start, true);
                talking = vad.IsSpeechDetected();
                Trim((int)Math.Max(0, fed - (s.Start + s.Samples.Length)));
                speechStart = fed - speech.Count; lastPartialAt = fed; shown.Clear();
            }
        }

        void Caption(float[] audio, long start, bool final)
        {
            var sw = Stopwatch.StartNew(); OfflineRecognizerResult r;
            using (var s = rec.CreateStream()) { s.AcceptWaveform(Rate, audio); rec.Decode(s); r = s.Result; }
            double asr = sw.Elapsed.TotalMilliseconds; string text = r.Text.Trim();
            if (text.Length == 0) return;
            sw.Restart(); var t = Program.Translate(text, from, targets); double mt = sw.Elapsed.TotalMilliseconds;
            double now = clock.Elapsed.TotalSeconds; asrMs.Add(asr); mtMs.Add(mt);
            var ends = WordEnds(r); shown.Add(new KeyValuePair<int, double>(ends.Count, now));
            if (final)
            {
                finalLag.Add(now - (start + audio.Length) / (double)Rate);
                for (int i = 0; i < ends.Count; i++)
                    wordLag.Add(shown.First(k => k.Key > i || k.Value == now).Value - (start / (double)Rate + ends[i]));
            }
            var o = (Dictionary<string, object>)t["out"];
            Program.Print(string.Format("[{0,6:F2}] {1} asr={2:F0}ms mt={3:F0}ms {4}: {5}", now, final ? "FINAL  " : "partial", asr, mt, t["from"], text));
            foreach (var k in o) Program.Print("           -> " + k.Key + ": " + k.Value);
        }

        static List<double> WordEnds(OfflineRecognizerResult r)
        {
            var e = new List<double>();
            for (int i = 0; i < r.Tokens.Length; i++)
            {
                bool starts = i == 0 || r.Tokens[i].StartsWith(" ") || r.Tokens[i].StartsWith("\u2581");
                if (starts) e.Add(r.Timestamps[i]); else if (r.Tokens[i].Any(char.IsLetterOrDigit)) e[e.Count - 1] = r.Timestamps[i];
            }
            return e;
        }
    }
}
