// Stand-in for src/Audio.cs: feeds WAV files named in play.txt in real time, so the whole app can be tested silently.
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Threading;
namespace Deimos {
  public sealed class AudioDevice { public string Id, Title; public string Name { get { return Title; } } public override string ToString() { return Title; } }
  public static class Audio {
    public static List<AudioDevice> List(bool mic) { return new List<AudioDevice> { new AudioDevice { Id = "fake", Title = mic ? "Test microphone" : "Test speakers" } }; }
    public static void Capture(string id, bool mic, Action<float[]> onAudio, Action<string> onProblem, Func<bool> stop) {
      string cue = Path.Combine(ModelStore.Root, mic ? "play-mic.txt" : "play.txt"); short[] clip = null; int at = 0; long sent = 0; var clock = Stopwatch.StartNew(); onProblem(null);
      while (!stop()) {
        Thread.Sleep(20);
        if (clip == null && File.Exists(cue)) { var b = File.ReadAllBytes(File.ReadAllText(cue).Trim()); File.Delete(cue); int p = 12; while (BitConverter.ToInt32(b, p) != 0x61746164) p += 8 + BitConverter.ToInt32(b, p + 4); clip = new short[(b.Length - p - 8) / 2]; Buffer.BlockCopy(b, p + 8, clip, 0, clip.Length * 2); at = 0; }
        var s = new float[clock.ElapsedMilliseconds * 16 - sent]; sent += s.Length;
        if (clip != null) { for (int i = 0; i < s.Length && at < clip.Length; i++) s[i] = clip[at++] / 32768f; if (at >= clip.Length) clip = null; }
        onAudio(s);
      }
    }
  }
}
