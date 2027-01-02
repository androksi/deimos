using System;
using System.Linq;

namespace Deimos
{
    /// <summary>Lets the words of a phrase appear one after another instead of in lumps. Words already seen are corrected in place.</summary>
    public sealed class PacedText
    {
        const double Step = 0.12, Longest = 0.8; // seconds between words, and for everything that is waiting

        string[] words = new string[0]; int visible; double next, step;

        public string Text { get; private set; }
        /// <summary>How many characters of the text can be seen so far.</summary>
        public int Shown { get; private set; }
        public bool Done { get { return visible >= words.Length; } }

        public PacedText() { Text = ""; }

        /// <param name="now">Any clock, in seconds.</param>
        public void Set(string phrase, double now)
        {
            bool idle = Done;
            Text = phrase.Trim(); words = SteadyText.Words(Text); visible = Math.Min(visible, words.Length);
            if (!Done) { step = Math.Min(Step, Longest / (words.Length - visible)); if (idle) next = now; }
            Advance(now); Count();
        }

        /// <summary>Returns whether another word can be seen.</summary>
        public bool Advance(double now)
        {
            int before = visible;
            while (!Done && now >= next) { visible++; next += step; }
            if (visible == before) return false;
            Count(); return true;
        }

        public void Finish() { visible = words.Length; Count(); }

        void Count() { Shown = Done ? Text.Length : words.Take(visible).Sum(w => w.Length); }
    }
}
