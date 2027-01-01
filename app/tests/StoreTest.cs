// Exercises first-run setup: unpacking the engine and the speech model, hash checks and cancellation.
using System; using System.IO; using System.Collections.Generic; using Deimos;
static class StoreTest {
  static int Main() {
    Console.WriteLine("root " + ModelStore.Root);
    string e = ModelStore.EnsureEngine(); Console.WriteLine("engine files " + Directory.GetFiles(e).Length);
    var seen = new List<string>();
    ModelStore.Ensure("v3", null, new string[0], (t, p) => { if (!seen.Contains(t)) { seen.Add(t); Console.WriteLine(t); } }, () => false);
    foreach (var f in Directory.GetFiles(ModelStore.Speech("v3"))) Console.WriteLine(Path.GetFileName(f) + " " + new FileInfo(f).Length);
    try { ModelStore.Ensure(null, null, new[] { "en-fr" }, (t, p) => { }, () => true); } catch (OperationCanceledException) { Console.WriteLine("cancel ok, ready=" + ModelStore.IsReady("en-fr")); }
    return 0;
  }
}
