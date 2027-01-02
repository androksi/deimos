// Checks that captions stay calm while a phrase is corrected. Give it an EngineTest log and a language to replay real captions.
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text.RegularExpressions; using Deimos;
static class SteadyTest {
  static int failed;
  static void Check(string name, string expected, string actual) { bool ok = expected == actual; if (!ok) failed++; Console.WriteLine((ok ? "ok    " : "FAIL  ") + name + (ok ? "" : "\n  expected: " + expected + "\n  actual:   " + actual)); }
  static string After(params string[] updates) { var s = new SteadyText(); double t = 0; foreach (var u in updates) s.Update(u, t += 0.6); return s.Text; }
  static string Slow(params string[] updates) { var s = new SteadyText(); double t = 0; foreach (var u in updates) s.Update(u, t += 2); return s.Text; }
  static string Paced(string phrase, params double[] times) { var p = new PacedText(); p.Set(phrase, 0); return string.Join("|", times.Select(t => { p.Advance(t); return p.Text.Substring(0, p.Shown); })); }
  static string Cut(string s) { return string.Join(" | ", SteadyText.Sentences(s)); }
  static int Main(string[] a) {
    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true });
    Check("a first guess waits", "", After("So yesterday I find"));
    Check("agreed words appear", "So yesterday I", After("So yesterday I find", "So yesterday I finally finished."));
    Check("a guessed full stop is not a different word", "I finished the game, and", After("I finished the game.", "I finished the game, and", "I finished the game, and honestly"));
    Check("one odd update changes nothing", "It comes out next Friday,", After("It comes out next Friday.", "It comes out next Friday, and", "Comes out next Friday, and they"));
    Check("a repeated correction is taken", "So, I finally finished the game", After("Well, I finished", "Well, I finished the", "So, I finally finished the game", "So, I finally finished the game today"));
    Check("never stuck when updates keep disagreeing", "It comes out next Friday,", After("It comes out", "It comes out next", "It goes out next Friday", "It comes out next Friday, and they"));
    Check("slow updates add words early but not the guessed end", "It comes out next Friday, and they are", Slow("It comes out next", "It comes out next Friday, and they are adding new maps."));
    Check("slow updates do not hold back a correction", "It goes out next Friday, and they are adding", Slow("It comes out next", "It comes out next Friday, and it is", "It goes out next Friday, and they are adding new maps."));
    Check("words appear one by one", "One|One two|One two three|One two three", Paced("One two three", 0, 0.13, 0.25, 9));
    Check("many words share the time", "a b c d e f g h i j k l m n o p q r s t", Paced("a b c d e f g h i j k l m n o p q r s t", 0.81));
    var p = new PacedText(); p.Set("It comes out next", 0); p.Advance(5); p.Set("It goes out next Friday then", 5); Check("seen words are corrected at once", "It goes out next Friday", p.Text.Substring(0, p.Shown));
    p.Set("Short", 5); Check("a shorter correction", "Short True", p.Text.Substring(0, p.Shown) + " " + p.Done);
    Check("no spaces between words", "\u6211\u6628\u5929", After("\u6211\u6628\u5929\u627E", "\u6211\u6628\u5929\u7EC8\u4E8E"));
    Check("sentences are separated", "I finally finished the game today. | It was great, really! | So what now?", Cut("I finally finished the game today. It was great, really! So what now?"));
    Check("short ones stay together", "Right. Yes. I know.", Cut("Right. Yes. I know."));
    Check("numbers and lower case do not end a sentence", "The new version is called 2.5 and costs approx. ten dollars.", Cut("The new version is called 2.5 and costs approx. ten dollars."));
    Check("Chinese sentences", "\u6211\u6628\u5929\u7EC8\u4E8E\u628A\u8FD9\u4E2A\u6E38\u620F\u901A\u5173\u4E86\u3002|\u4F60\u5462\uFF1F", string.Join("|", SteadyText.Sentences("\u6211\u6628\u5929\u7EC8\u4E8E\u628A\u8FD9\u4E2A\u6E38\u620F\u901A\u5173\u4E86\u3002\u4F60\u5462\uFF1F")));
    if (a.Length > 1) Replay(a[0], a[1]);
    return failed;
  }

  // Counts words that were on screen and then replaced, and how long words wait compared with showing everything at once.
  static void Replay(string log, string language) {
    var s = new SteadyText(); string raw = "", calm = ""; int rawChanged = 0, calmChanged = 0, words = 0; var lag = new List<double>(); var seen = new List<double>();
    foreach (var line in File.ReadAllLines(log)) {
      var m = Regex.Match(line, @"^\s*([\d.,]+) (FINAL)?.* (?:->|\|) " + language + @": (.*?)(?: \| \w\w(?:-\w+)?: .*)?$"); if (!m.Success) continue;
      double at = double.Parse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture); bool final = m.Groups[2].Success; string text = m.Groups[3].Value, next = text;
      if (!final) { s.Update(text, at); next = s.Text; }
      rawChanged += Changed(raw, text); calmChanged += Changed(calm, next);
      for (int i = seen.Count; i < Count(text); i++) seen.Add(at);
      for (int i = Count(calm); i < Math.Min(Count(next), seen.Count); i++) lag.Add(at - seen[i]);
      Console.WriteLine(at.ToString("F1").PadLeft(6) + (final ? " FINAL " : "       ") + next);
      raw = text; calm = next; if (final) { words += Count(text); raw = calm = ""; s = new SteadyText(); seen.Clear(); }
    }
    Console.WriteLine("words " + words + "; replaced on screen: " + rawChanged + " before, " + calmChanged + " now; extra wait " + lag.Average().ToString("F2") + " s average, " + lag.Max().ToString("F1") + " s longest");
  }
  static int Count(string s) { return s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length; }
  static int Changed(string old, string now) { var x = old.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); var y = now.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); int i = 0; while (i < x.Length && i < y.Length && x[i].Trim('.', ',') == y[i].Trim('.', ',')) i++; return x.Length - i; }
}
