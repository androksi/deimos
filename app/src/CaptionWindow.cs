using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Deimos
{
    /// <summary>A plain black subtitle box: drag anywhere to move, drag an edge to resize.</summary>
    public sealed class CaptionWindow : Window
    {
        readonly TextBlock text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.SemiBold };
        readonly Canvas canvas = new Canvas { ClipToBounds = true, Margin = new Thickness(18, 10, 18, 12) };
        readonly Border box = new Border { CornerRadius = new CornerRadius(4) };
        readonly DockPanel bar = new DockPanel { VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
        readonly List<string> lines = new List<string>();
        readonly Dictionary<int, string> current = new Dictionary<int, string>();
        readonly DispatcherTimer idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        readonly CaptionSettings place; bool placed;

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

            var area = SystemParameters.WorkArea;
            if (place.Width < 1)
            {
                place.Width = Math.Min(860, area.Width * 0.7); place.Height = 112;
                place.Left = area.Left + (area.Width - place.Width) / 2;
                place.Top = Math.Max(area.Top, area.Bottom - 32 - (index + 1) * (place.Height + 10));
            }
            // A saved spot may be on a monitor that is no longer connected.
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            Width = place.Width; Height = place.Height;
            Left = Math.Max(vl, Math.Min(place.Left, vl + SystemParameters.VirtualScreenWidth - 80));
            Top = Math.Max(vt, Math.Min(place.Top, vt + SystemParameters.VirtualScreenHeight - 50));
            WindowStartupLocation = WindowStartupLocation.Manual;

            var name = new TextBlock { Text = Languages.Name(place.Language), FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            var close = new Border { Width = 32, Height = 26, Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Remove this caption", Child = new Path { Data = Geometry.Parse("M0,0 L8,8 M8,0 L0,8"), Stroke = Brushes.White, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            close.MouseLeftButtonDown += (s, e) => { e.Handled = true; Removed(); };
            DockPanel.SetDock(close, Dock.Right); bar.Children.Add(close); bar.Children.Add(name);
            bar.Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x2F, 0x33)); bar.Height = 26;

            Canvas.SetLeft(text, 0); Canvas.SetBottom(text, 0); canvas.Children.Add(text);
            canvas.SizeChanged += (s, e) => text.Width = canvas.ActualWidth;
            var grid = new Grid(); grid.Children.Add(canvas); grid.Children.Add(bar); box.Child = grid; Content = box;

            MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            MouseEnter += (s, e) => bar.Visibility = Visibility.Visible;
            MouseLeave += (s, e) => bar.Visibility = Visibility.Collapsed;
            LocationChanged += (s, e) => Remember(); SizeChanged += (s, e) => Remember();
            Loaded += (s, e) => placed = true;
            idle.Tick += (s, e) => { idle.Stop(); lines.Clear(); current.Clear(); Render(); };
            AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
            Waiting("Captions in " + Languages.Name(place.Language) + " appear here. Drag to move.");
        }

        void Remember() { if (!placed) return; place.Left = Left; place.Top = Top; place.Width = ActualWidth; place.Height = ActualHeight; Placed(); }

        public void Look(double size, double background)
        {
            text.FontSize = size; text.LineHeight = Math.Round(size * 1.3);
            box.Background = new SolidColorBrush(Color.FromArgb((byte)(255 * background), 0, 0, 0));
        }

        public void Waiting(string message) { lines.Clear(); current.Clear(); text.Text = message; text.Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xBB, 0xC0)); }

        /// <summary>Shows a phrase. Phrases still being spoken are rewritten in place until they are final.</summary>
        public void Show(int source, string phrase, bool final)
        {
            if (final) { current.Remove(source); lines.Add(phrase); if (lines.Count > 12) lines.RemoveAt(0); }
            else current[source] = phrase;
            Render(); idle.Stop(); idle.Start();
        }

        void Render() { text.Foreground = Brushes.White; text.Text = string.Join("\n", lines.Concat(current.Values)); }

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
