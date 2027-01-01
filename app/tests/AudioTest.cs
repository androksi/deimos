// Opens each kind of capture for two seconds and reports only how much sound data arrived. Nothing is kept.
using System; using System.Diagnostics; using Deimos;
static class AudioTest {
  static void Main() {
    foreach (bool mic in new[] { false, true }) {
      Console.WriteLine((mic ? "microphones: " : "outputs: ") + Audio.List(mic).Count);
      long n = 0; string problem = null; var sw = Stopwatch.StartNew();
      Audio.Capture(null, mic, s => n += s.Length, p => problem = p, () => sw.ElapsedMilliseconds > 2000);
      Console.WriteLine("  seconds captured " + (n / 16000.0).ToString("F2") + " problem=" + (problem ?? "none"));
    }
  }
}
