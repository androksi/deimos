using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using SherpaOnnx;

namespace Deimos
{
    public sealed class CaptionUpdate { public int Source; public bool Final; public string Original; public Translation Translation; }

    /// <summary>Sound in, translated captions out. Events are raised on background threads.</summary>
    public sealed class CaptionEngine
    {
        public event Action<CaptionUpdate> Caption = delegate { };
        public event Action<string, double> Status = delegate { };   // text, 0..1 progress or -1
        public event Action<float> Level = delegate { };
        public event Action<string> Ended = delegate { };            // error message or null

        readonly string source, output, microphone, speechModel, translationModel;
        readonly object asrGate = new object();
        readonly HashSet<string> fetching = new HashSet<string>();
        OfflineRecognizer recognizer; Translator translator; string engineDir;
        volatile bool stop; volatile string[] targets; volatile string spoken, heard;

        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);

        public CaptionEngine(string source, string output, string microphone, string spoken, IEnumerable<string> targets, string speechModel, string translationModel)
        {
            this.speechModel = speechModel; this.translationModel = translationModel;
            this.source = source; this.output = output; this.microphone = microphone; this.spoken = spoken; this.targets = targets.ToArray();
        }

        Thread thread;

        /// <param name="before">Engines that must let go of their memory first.</param>
        public void Start(params CaptionEngine[] before) { thread = new Thread(() => { foreach (var e in before) e.Wait(15000); Run(); }) { IsBackground = true, Name = "engine" }; thread.Start(); }
        /// <summary>Waits for a stopped engine to release its native memory.</summary>
        public bool Wait(int ms) { return thread.Join(ms); }
        public void Stop() { stop = true; }

        /// <summary>Changes languages while running.</summary>
        public void Update(string spokenLanguage, IEnumerable<string> captionLanguages)
        {
            spoken = spokenLanguage; if (spokenLanguage != null) heard = null;
            targets = captionLanguages.ToArray();
            Fetch(ModelStore.PairsFor(spoken, targets, translationModel));
        }

        void Run()
        {
            string error = null;
            try
            {
                Status("Starting", -1);
                engineDir = ModelStore.EnsureEngine();
                ModelStore.Ensure(speechModel, translationModel, ModelStore.PairsFor(spoken, targets, translationModel), Status, () => stop);
                Status("Loading speech model", -1);
                Performance.KeepFast(Process.GetCurrentProcess());
                // Load by full path: Windows ships its own, older onnxruntime.dll.
                LoadLibrary(Path.Combine(engineDir, "onnxruntime.dll"));
                if (LoadLibrary(Path.Combine(engineDir, "sherpa-onnx-c-api.dll")) == IntPtr.Zero) throw new IOException("The speech engine could not be loaded.");
                recognizer = CreateRecognizer();
                Status("Loading translation model", -1);
                translator = new Translator(engineDir, ModelStore.Translation, translationModel == Models.Firefox ? null : ModelStore.Strong(translationModel), () => stop);
                using (var s = recognizer.CreateStream()) { s.AcceptWaveform(Listener.Rate, new float[Listener.Rate]); recognizer.Decode(s); }
                translator.Translate("ok", spoken ?? "en", null, targets);
                if (!stop)
                {
                    Status("Listening", -1);
                    var threads = new List<Thread>();
                    if (source != "mic") threads.Add(Listen(0, output, false));
                    if (source != "pc") threads.Add(Listen(1, microphone, true));
                    foreach (var t in threads) t.Join();
                }
            }
            catch (OperationCanceledException) { }
            catch (System.Net.WebException) { error = "Download failed. Check your internet connection and try again."; }
            catch (Exception e) { error = e.Message; }
            finally
            {
                lock (asrGate) { if (recognizer != null) recognizer.Dispose(); if (translator != null) translator.Dispose(); }
                Ended(error);
            }
        }

        string Find(string file) { return Directory.GetFiles(ModelStore.Speech(speechModel), file)[0]; }

        OfflineRecognizer CreateRecognizer()
        {
            var c = new OfflineRecognizerConfig();
            c.FeatConfig.SampleRate = Listener.Rate; c.FeatConfig.FeatureDim = 80;
            c.ModelConfig.Transducer.Encoder = Find("encoder*.onnx");
            c.ModelConfig.Transducer.Decoder = Find("decoder*.onnx");
            c.ModelConfig.Transducer.Joiner = Find("joiner*.onnx");
            c.ModelConfig.Tokens = Find("tokens.txt");
            c.ModelConfig.ModelType = "nemo_transducer";
            c.ModelConfig.NumThreads = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));
            c.ModelConfig.Provider = "cpu:" + Path.Combine(engineDir, speechModel == "redux" ? "ort-packed.config" : "ort.config") /* without packing, Redux is five times slower */;
            c.DecodingMethod = "greedy_search";
            return new OfflineRecognizer(c);
        }

        Thread Listen(int id, string device, bool mic)
        {
            var listener = new Listener(Path.Combine(engineDir, "silero_vad.onnx"), (audio, final) => Recognize(id, audio, final));
            var t = new Thread(() =>
            {
                try { listener.Run(() => stop); }
                catch (Exception e) { Status(e.Message, -1); stop = true; }
                finally { listener.Dispose(); }
            }) { IsBackground = true, Name = mic ? "mic" : "pc" };
            new Thread(() => Audio.Capture(device, mic, s =>
            {
                float peak = 0; foreach (var v in s) peak = Math.Max(peak, Math.Abs(v));
                Level(peak); listener.Add(s);
            }, p => Status(p ?? "Listening", -1), () => stop)) { IsBackground = true, Name = "capture" }.Start();
            t.Start(); return t;
        }

        sealed class Translated { public string Text, Spoken; public string[] Targets; public Translation Result; }
        readonly Translated[] latest = new Translated[2]; // one per source, each used by its own thread

        // A phrase often ends with the very text that was just translated.
        Translation Translate(int id, string text)
        {
            string from = spoken; var wanted = targets; var l = latest[id];
            if (l != null && l.Text == text && l.Spoken == from && l.Targets == wanted) return l.Result;
            var t = translator.Translate(text, from, heard, wanted);
            latest[id] = wanted.All(t.Text.ContainsKey) ? new Translated { Text = text, Spoken = from, Targets = wanted, Result = t } : null;
            return t;
        }

        void Recognize(int id, float[] audio, bool final)
        {
            string text;
            lock (asrGate)
            {
                if (stop) return;
                using (var s = recognizer.CreateStream()) { s.AcceptWaveform(Listener.Rate, audio); recognizer.Decode(s); text = s.Result.Text.Trim(); }
            }
            if (!text.Any(char.IsLetterOrDigit)) return;
            var t = Translate(id, text);
            if (spoken == null && final) heard = t.From;
            if (t.Missing.Count > 0) Fetch(t.Missing);
            Caption(new CaptionUpdate { Source = id, Final = final, Original = text, Translation = t });
        }

        void Fetch(IEnumerable<string> pairs)
        {
            List<string> todo;
            lock (fetching) { todo = pairs.Where(p => !ModelStore.IsReady(p) && fetching.Add(p)).ToList(); }
            if (todo.Count == 0) return;
            new Thread(() =>
            {
                try { ModelStore.Ensure(null, null, todo, Status, () => stop); if (!stop) Status("Listening", -1); }
                catch (OperationCanceledException) { }
                catch (Exception) { Status("Language download failed. Check your internet connection.", -1); Thread.Sleep(5000); }
                finally { lock (fetching) foreach (var p in todo) fetching.Remove(p); }
            }) { IsBackground = true, Name = "download" }.Start();
        }
    }

    /// <summary>Cuts a live stream into phrases and asks for a caption while the phrase is still being spoken.</summary>
    sealed class Listener : IDisposable
    {
        public const int Rate = 16000;
        const int Window = 512, Lead = Rate * 6 / 10; // the detector clips the first word, so keep 0.6 s before it
        readonly BlockingCollection<float[]> queue = new BlockingCollection<float[]>();
        readonly Action<float[], bool> recognize; readonly VoiceActivityDetector vad;
        readonly List<float> speech = new List<float>(), pending = new List<float>();
        long fed, speechStart, lastPartialAt; bool talking; float peak = 0.1f; double cost = 0.2;

        public Listener(string model, Action<float[], bool> recognize)
        {
            this.recognize = recognize;
            var c = new VadModelConfig { SampleRate = Rate, NumThreads = 1 };
            c.SileroVad.Model = model; c.SileroVad.Threshold = 0.5f; c.SileroVad.MinSilenceDuration = 0.4f;
            c.SileroVad.MinSpeechDuration = 0.25f; c.SileroVad.WindowSize = Window; c.SileroVad.MaxSpeechDuration = 10f;
            vad = new VoiceActivityDetector(c, 60);
        }

        public void Add(float[] s) { queue.Add(s); }
        public void Dispose() { vad.Dispose(); }

        public void Run(Func<bool> stop)
        {
            while (!stop())
            {
                float[] s; if (!queue.TryTake(out s, 100)) continue;
                do pending.AddRange(s); while (queue.TryTake(out s));
                // A PC far too slow to keep up skips ahead instead of drifting further behind.
                if (pending.Count > Rate * 20) pending.RemoveRange(0, pending.Count - Rate * 5);
                int i = 0;
                for (; i + Window <= pending.Count && !stop(); i += Window) Feed(Normalize(pending.GetRange(i, Window).ToArray()));
                pending.RemoveRange(0, Math.Min(i, pending.Count));
                if (talking && fed - lastPartialAt >= Rate * Math.Max(0.6, cost * 1.5)) { lastPartialAt = fed; Timed(speech.ToArray(), false); }
            }
        }

        void Timed(float[] audio, bool final) { var sw = Stopwatch.StartNew(); recognize(audio, final); cost = sw.Elapsed.TotalSeconds; }

        // Quiet players (video volume at 10%) are raised to a level the models handle well.
        float[] Normalize(float[] w)
        {
            float p = 0; foreach (var v in w) p = Math.Max(p, Math.Abs(v));
            peak = Math.Max(p, Math.Max(0.02f, peak * 0.998f));
            float gain = Math.Min(20f, Math.Max(1f, 0.5f / peak));
            if (gain > 1.01f) for (int i = 0; i < w.Length; i++) w[i] *= gain;
            return w;
        }

        void Feed(float[] w)
        {
            vad.AcceptWaveform(w); fed += Window; speech.AddRange(w);
            bool now = vad.IsSpeechDetected();
            if (now && !talking) { talking = true; Trim(Lead); speechStart = fed - speech.Count; lastPartialAt = fed; }
            if (!talking) Trim(Rate);
            while (!vad.IsEmpty())
            {
                var s = vad.Front(); vad.Pop();
                long end = s.Start + s.Samples.Length, first = Math.Min(s.Start, Math.Max(speechStart, s.Start - Lead));
                int off = (int)(first - (fed - speech.Count)), len = (int)(end - first);
                Timed(off >= 0 && off + len <= speech.Count ? speech.GetRange(off, len).ToArray() : s.Samples, true);
                talking = vad.IsSpeechDetected();
                Trim((int)Math.Max(0, fed - end)); speechStart = fed - speech.Count; lastPartialAt = fed;
            }
        }

        void Trim(int keep) { if (speech.Count > keep) speech.RemoveRange(0, speech.Count - keep); }
    }
}
