// Runs the engine without the UI and prints every event.
using System; using System.IO; using System.Linq; using System.Threading; using Deimos;
static class EngineTest {
  static void Main(string[] a) {
    Console.SetOut(TextWriter.Synchronized(new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true })); var clock = System.Diagnostics.Stopwatch.StartNew();
    var e = new CaptionEngine("pc", null, null, null, new[] { "pt", "en" }, a.Length > 1 ? a[1] : "v3", a.Length > 2 ? a[2] : "firefox"); var done = new ManualResetEvent(false); float top = 0;
    e.Status += (s, p) => { Console.WriteLine("status: " + s + " " + p.ToString("F2")); if (s == "Listening") { string q = Path.Combine(ModelStore.Root, "play.txt"); if (!File.Exists(q)) { File.WriteAllText(q + ".tmp", Path.GetFullPath(a[0])); File.Move(q + ".tmp", q); } }; };
    e.Level += v => top = Math.Max(top, v);
    Translation before = null; e.Caption += u => { Console.WriteLine(clock.Elapsed.TotalSeconds.ToString("F1").PadLeft(5) + " " + (u.Final ? "FINAL " : "      ") + u.Translation.From + " " + u.Original + " -> " + string.Join(" | ", u.Translation.Text.Select(k => k.Key + ": " + k.Value)) + (u.Translation.Missing.Count > 0 ? " missing " + string.Join(",", u.Translation.Missing) : "") + (u.Translation == before ? " (reused)" : "")); before = u.Translation; };
    e.Ended += m => { Console.WriteLine("ended: " + m); done.Set(); };
    e.Start(); done.WaitOne(a.Length > 3 ? int.Parse(a[3]) * 1000 : 14000); e.Stop(); done.WaitOne(5000); Console.WriteLine("peak level " + top);
  }
}
