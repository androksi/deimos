using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Deimos
{
    /// <summary>
    /// A plain black subtitle box: drag anywhere to move, drag an edge to resize.
    /// The newest phrase is white at the bottom; older ones are dimmer, set apart by a gap, and move up. Lines are never cut in half.
    /// </summary>
    public sealed class CaptionWindow : Window
    {
        static readonly FontFamily Font = new FontFamily("Segoe UI");
        static readonly Brush Newest = Brushes.White, Older = Frozen(0xBE, 0xC2, 0xC8);
        const int History = 2; // older phrases kept on screen; more than this is a wall of text
        readonly StackPanel stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        readonly Grid area = new Grid { ClipToBounds = true, Margin = new Thickness(18, 10, 18, 12) };
        readonly Border box = new Border { CornerRadius = new CornerRadius(4) };
        readonly DockPanel bar = new DockPanel { VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
        sealed class Phrase { public readonly SteadyText Steady = new SteadyText(); public readonly PacedText Paced = new PacedText(); }
        readonly List<Phrase> lines = new List<Phrase>();
        readonly Dictionary<int, Phrase> current = new Dictionary<int, Phrase>();
        readonly DispatcherTimer pace = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly DispatcherTimer idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        readonly CaptionSettings place; bool placed; string message; double size = 26;

        public event Action Removed = delegate { };
        public event Action Placed = delegate { };
        public string Code { get { return place.Language; } }

        public CaptionWindow(CaptionSettings place, int index)
        {
            this.place = place;
            Title = "Deimos - " + Languages.Name(place.Language);
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            MinWidth = 220; MinHeight = 56; Cursor = Cursors.SizeAll; UseLayoutRounding = true;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(8), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });

            var screen = SystemParameters.WorkArea;
            if (place.Width < 1)
            {
                place.Width = Math.Min(760, screen.Width * 0.7); place.Height = 144; // three lines at the standard text size
                place.Left = screen.Left + (screen.Width - place.Width) / 2;
                place.Top = Math.Max(screen.Top, screen.Bottom - 32 - (index + 1) * (place.Height + 10));
            }
            // A saved spot may be on a monitor that is no longer connected.
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            Width = place.Width; Height = place.Height;
            Left = Math.Max(vl, Math.Min(place.Left, vl + SystemParameters.VirtualScreenWidth - 80));
            Top = Math.Max(vt, Math.Min(place.Top, vt + SystemParameters.VirtualScreenHeight - 50));
            WindowStartupLocation = WindowStartupLocation.Manual;

            var name = new TextBlock { Text = Languages.Name(place.Language), FontFamily = Font, FontSize = 12, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            var close = new Border { Width = 32, Height = 26, Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Remove this caption", Child = new Path { Data = Geometry.Parse("M0,0 L8,8 M8,0 L0,8"), Stroke = Brushes.White, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            close.MouseLeftButtonDown += (s, e) => { e.Handled = true; Removed(); };
            DockPanel.SetDock(close, Dock.Right); bar.Children.Add(close); bar.Children.Add(name);
            bar.Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x2F, 0x33)); bar.Height = 26;

            area.Children.Add(stack); area.SizeChanged += (s, e) => Render();
            var grid = new Grid(); grid.Children.Add(area); grid.Children.Add(bar); box.Child = grid; Content = box;

            MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            MouseEnter += (s, e) => bar.Visibility = Visibility.Visible;
            MouseLeave += (s, e) => bar.Visibility = Visibility.Collapsed;
            LocationChanged += (s, e) => Remember(); SizeChanged += (s, e) => Remember();
            Loaded += (s, e) => placed = true;
            pace.Tick += (s, e) =>
            {
                double now = clock.Elapsed.TotalSeconds; var all = lines.Concat(current.Values).ToList();
                if (all.Count(p => p.Paced.Advance(now)) > 0) Render();
                if (all.All(p => p.Paced.Done)) pace.Stop();
            };
            Closed += (s, e) => { pace.Stop(); idle.Stop(); };
            idle.Tick += (s, e) => { idle.Stop(); lines.Clear(); current.Clear(); Render(); };
            Waiting("Captions in " + Languages.Name(place.Language) + " appear here. Drag to move.");
        }

        void Remember() { if (!placed) return; place.Left = Left; place.Top = Top; place.Width = ActualWidth; place.Height = ActualHeight; Placed(); }

        public void Look(double size, double background)
        {
            box.Background = new SolidColorBrush(Color.FromArgb((byte)(255 * background), 0, 0, 0));
            stack.Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = Math.Max(4, size * 0.3), Color = Colors.Black }; // keeps text readable when a bright video shines through
            this.size = size; Render();
        }

        public void Waiting(string message) { lines.Clear(); current.Clear(); this.message = message; Render(); }

        /// <summary>Shows a phrase. Phrases still being spoken grow in place until they are final.</summary>
        public void Show(int source, string phrase, bool final)
        {
            double now = clock.Elapsed.TotalSeconds; Phrase p;
            if (!current.TryGetValue(source, out p)) current[source] = p = new Phrase();
            if (!final) { p.Steady.Update(phrase, now); phrase = p.Steady.Text; }
            if (phrase.Length > 0) foreach (var older in lines) older.Paced.Finish();
            p.Paced.Set(phrase, now); if (!SystemParameters.ClientAreaAnimation) p.Paced.Finish(); // Windows is set to show no animations
            if (final) { current.Remove(source); lines.Add(p); if (lines.Count > History + 1) lines.RemoveAt(0); }
            message = null; Render(); idle.Stop(); idle.Start(); if (!p.Paced.Done) pace.Start();
        }

        void Render()
        {
            stack.Children.Clear(); if (area.ActualWidth < 1) return;
            if (message != null) { Fit(message, message.Length, Older, 0, area.ActualHeight, false); return; }
            var live = current.Values.Where(p => p.Paced.Text.Length > 0).ToList();
            double room = area.ActualHeight, gap = Math.Round(size * 0.5); int newest = Math.Max(1, live.Count);
            // From the newest up, for as long as whole lines fit. Only the phrase right before may lose its beginning.
            foreach (var phrase in lines.Concat(live).Reverse().Take(newest + History))
            {
                bool whole = newest < 0; var brush = newest-- > 0 ? Newest : Older;
                string text = phrase.Paced.Text; int end = text.Length;
                foreach (var sentence in SteadyText.Sentences(text).Reverse())
                {
                    int start = text.LastIndexOf(sentence, end - 1, StringComparison.Ordinal); end = Math.Max(1, start);
                    double used = Fit(sentence, phrase.Paced.Shown - start, brush, stack.Children.Count == 0 ? 0 : gap, room, whole);
                    if (used == 0) return;
                    room -= used;
                }
            }
        }

        /// <summary>Puts a text above the others, showing its last lines if not all fit and it need not be whole. Returns the height it took.</summary>
        /// <param name="shown">Characters that can be seen. The rest already takes its place, so that nothing moves when it appears.</param>
        double Fit(string words, int shown, Brush brush, double gap, double room, bool whole)
        {
            double line = Math.Round(size * 1.35);
            var text = new TextBlock { Foreground = brush, Width = area.ActualWidth, TextWrapping = TextWrapping.Wrap, FontFamily = Font, FontWeight = FontWeights.SemiBold, FontSize = size, LineHeight = line, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            shown = Math.Max(0, Math.Min(shown, words.Length));
            if (shown == words.Length) text.Text = words;
            else { text.Inlines.Add(new Run(words.Substring(0, shown))); text.Inlines.Add(new Run(words.Substring(shown)) { Foreground = Brushes.Transparent }); }
            AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
            text.Measure(new Size(area.ActualWidth, double.PositiveInfinity));
            double rows = Math.Round(text.DesiredSize.Height / line), fits = Math.Floor((room - gap) / line + 0.01);
            if (whole && fits < rows) return 0;
            if (fits < 1) { if (stack.Children.Count > 0) return 0; fits = 1; }
            double height = Math.Min(rows, fits) * line;
            var view = new Canvas { Width = area.ActualWidth, Height = height, ClipToBounds = true, Margin = new Thickness(0, 0, 0, stack.Children.Count == 0 ? 0 : gap) };
            Canvas.SetBottom(text, 0); view.Children.Add(text); stack.Children.Insert(0, view);
            return height + gap;
        }

        static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            // Clicking a caption must not take the keyboard away from the video or game; keep it out of Alt+Tab.
            var h = new WindowInteropHelper(this).Handle; SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000 | 0x80);
        }

        [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32")] static extern int SetWindowLong(IntPtr h, int i, int v);
    }
}
