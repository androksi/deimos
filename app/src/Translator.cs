using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace Deimos
{
    public sealed class Translation { public string From; public Dictionary<string, string> Text; public List<string> Missing; }

    /// <summary>Talks to the offline translation process.</summary>
    public sealed class Translator : IDisposable
    {
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly Process process; readonly IntPtr job;

        /// <param name="strong">Path of a strong model, or null to use only the light ones.</param>
        public Translator(string engineDir, string modelsDir, string strong, Func<bool> cancelled)
        {
            Directory.CreateDirectory(modelsDir);
            process = Process.Start(new ProcessStartInfo(Path.Combine(engineDir, "deimos-translator.exe"),
                "\"" + Path.Combine(engineDir, "translator.js") + "\" \"" + modelsDir + "\"" + (strong == null ? "" : " \"" + ModelStore.Runner + "\" \"" + strong + "\""))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 });
            // Windows closes the translator if this program ends for any reason.
            job = CreateJobObject(IntPtr.Zero, null);
            var info = new JobLimits { Flags = 0x2000 };
            SetInformationJobObject(job, 9, ref info, Marshal.SizeOf(typeof(JobLimits)));
            AssignProcessToJobObject(job, process.Handle);
            Performance.KeepFast(process);
            // A strong model takes seconds to load; stay ready to give up.
            var reading = System.Threading.Tasks.Task.Run(() => Read());
            try
            {
                while (!((IAsyncResult)reading).AsyncWaitHandle.WaitOne(100)) if (cancelled()) throw new OperationCanceledException();
                var hello = reading.GetAwaiter().GetResult();
                if (!(bool)hello["ready"]) throw new IOException("The translator could not start: " + hello["error"]);
                if (hello.ContainsKey("server")) using (var server = Process.GetProcessById(Convert.ToInt32(hello["server"]))) Performance.KeepFast(server);
            }
            catch { Dispose(); throw; }
        }

        Dictionary<string, object> Read()
        {
            string line = process.StandardOutput.ReadLine();
            if (line == null) throw new IOException("The translator stopped unexpectedly.");
            return json.Deserialize<Dictionary<string, object>>(line);
        }

        public Translation Translate(string text, string from, string previous, ICollection<string> targets)
        {
            lock (json)
            {
                var b = Encoding.UTF8.GetBytes(json.Serialize(new Dictionary<string, object> { { "text", text }, { "from", from }, { "previous", previous }, { "targets", targets } }) + "\n");
                process.StandardInput.BaseStream.Write(b, 0, b.Length); process.StandardInput.BaseStream.Flush();
                var r = Read();
                return new Translation
                {
                    From = (string)r["from"],
                    Text = ((Dictionary<string, object>)r["out"]).ToDictionary(k => k.Key, k => (string)k.Value),
                    Missing = ((System.Collections.IEnumerable)r["missing"]).Cast<string>().ToList()
                };
            }
        }

        public void Dispose() { try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } process.Dispose(); CloseHandle(job); }

        [StructLayout(LayoutKind.Sequential)]
        struct JobLimits
        {
            public long ProcessTime, JobTime; public uint Flags; public UIntPtr Min, Max; public uint Active; public UIntPtr Affinity; public uint Priority, Scheduling;
            public ulong Io1, Io2, Io3, Io4, Io5, Io6; public UIntPtr Memory1, Memory2, Memory3, Memory4;
        }
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string n);
        [DllImport("kernel32")] static extern bool SetInformationJobObject(IntPtr j, int c, ref JobLimits i, int size);
        [DllImport("kernel32")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    }

    public static class Performance
    {
        struct Throttle { public uint Version, ControlMask, StateMask; }
        [DllImport("kernel32")] static extern bool SetProcessInformation(IntPtr h, int cls, ref Throttle t, int size);

        /// <summary>Opts out of EcoQoS: in power-saving mode speech recognition is up to ten times slower.</summary>
        public static void KeepFast(Process p)
        {
            try { var t = new Throttle { Version = 1, ControlMask = 1 }; SetProcessInformation(p.Handle, 4, ref t, 12); p.PriorityClass = ProcessPriorityClass.AboveNormal; }
            catch (Exception) { } // not available on older Windows 10; only affects speed
        }
    }
}
