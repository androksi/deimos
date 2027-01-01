// Runs the engine without the UI and prints every event.
using System; using System.IO; using System.Linq; using System.Threading; using Deimos;
static class EngineTest {
  static void Main(string[] a) {
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    var e = new CaptionEngine("pc", null, null, null, new[] { "pt", "en" }); var done = new ManualResetEvent(false); float top = 0;
    e.Status += (s, p) => { Console.WriteLine("status: " + s + " " + p.ToString("F2")); if (s == "Listening") { string q = Path.Combine(ModelStore.Root, "play.txt"); if (!File.Exists(q)) { File.WriteAllText(q + ".tmp", Path.GetFullPath(a[0])); File.Move(q + ".tmp", q); } }; };
    e.Level += v => top = Math.Max(top, v);
    e.Caption += u => Console.WriteLine((u.Final ? "FINAL " : "      ") + u.Translation.From + " " + u.Original + " -> " + string.Join(" | ", u.Translation.Text.Select(k => k.Key + ": " + k.Value)) + (u.Translation.Missing.Count > 0 ? " missing " + string.Join(",", u.Translation.Missing) : ""));
    e.Ended += m => { Console.WriteLine("ended: " + m); done.Set(); };
    e.Start(); done.WaitOne(14000); e.Stop(); done.WaitOne(5000); Console.WriteLine("peak level " + top);
  }
}
