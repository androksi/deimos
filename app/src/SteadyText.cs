using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Deimos
{
    /// <summary>
    /// Calms down a phrase that is still being spoken. Its last words are guesses that often change half a second later,
    /// so a word is shown once two updates in a row agree on it, and words already on screen are only replaced the same way.
    /// When updates are slow or keep disagreeing the newest one wins, so captions never fall far behind.
    /// </summary>
    public sealed class SteadyText
    {
        const double Patience = 1.2;  // seconds without a new word before the newest wording is taken anyway
        const int Guessed = 2;        // words at the end that are then still left out
        const int GuessedSlow = 3;    // the same when updates are far apart, as waiting for the next one would take too long
        // Thai, Japanese and Chinese have no spaces between words, so they are compared letter by letter.
        const string Unspaced = @"\u0E00-\u0E7F\u3040-\u30FF\u3400-\u9FFF";
        static readonly Regex Word = new Regex(@"\s*(?:[" + Unspaced + @"]\p{M}*\p{P}*|[^\s" + Unspaced + "]+)");
        // A sentence ends here if the next one does not start in lower case. Very short ones stay with the next.
        static readonly Regex SentenceEnd = new Regex(@"(?<=.{25}[.!?\u2026]["")\u00BB\u201D]?)\s+(?!\p{Ll})|(?<=.{12}[\u3002\uFF01\uFF1F])(?!$)");

        string[] shown = new string[0], previous = new string[0]; double grown = -1, last = -1;

        public string Text { get { return string.Concat(shown).Trim(); } }

        /// <param name="now">Any clock, in seconds.</param>
        public void Update(string phrase, double now)
        {
            var next = Words(phrase);
            if (grown < 0) grown = now;
            bool slow = last >= 0 && now - last >= Patience; last = now;
            int count = Agreed(previous, next);
            // Between slow updates the next words are added without waiting for a second opinion.
            if (slow && Agreed(shown, next) == shown.Length) count = Math.Max(count, next.Length - GuessedSlow);
            else if (count <= shown.Length && now - grown >= Patience) count = Math.Max(count, next.Length - Guessed);
            if (count > shown.Length) grown = now;
            if (count >= shown.Length) shown = next.Take(count).ToArray();
            previous = next;
        }
        /// <summary>The words of a text, each with the space before it.</summary>
        public static string[] Words(string text) { return Word.Matches(text).Cast<Match>().Select(m => m.Value).ToArray(); }

        static int Agreed(string[] a, string[] b)
        {
            int n = 0; while (n < a.Length && n < b.Length && Key(a[n]) == Key(b[n])) n++;
            return n;
        }

        // "game." and "game," are the same word: punctuation at the end is part of the guess.
        static string Key(string word) { return new string(word.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }

        public static string[] Sentences(string phrase) { return SentenceEnd.Split(phrase).Where(s => s.Length > 0).ToArray(); }
    }
}
