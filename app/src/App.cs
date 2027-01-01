using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

[assembly: AssemblyTitle("Deimos")]
[assembly: AssemblyProduct("Deimos")]
[assembly: AssemblyVersion("0.2.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Deimos
{
    public sealed class App
    {
        readonly Settings settings = Settings.Load();
        readonly List<CaptionWindow> windows = new List<CaptionWindow>();
        readonly Window main;
        readonly ComboBox native, add, output, mic, spoken, speech, translation; readonly Panel list; readonly Button start; readonly Slider size, background;
        readonly RadioButton pc, microphone, both; readonly TextBlock status; readonly Border meter, meterFill, track, fill;
        readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        readonly List<CaptionEngine> started = new List<CaptionEngine>();
        CaptionEngine engine; bool filling, closing; float level;

        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "Deimos.Captions", out first))
            {
                if (!first) { var h = FindWindow(null, "Deimos"); ShowWindow(h, 9); SetForegroundWindow(h); return; }
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.Run(new App().main);
            }
        }

        T Find<T>(string name) { return (T)main.FindName(name); }

        App()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml")) main = (Window)XamlReader.Load(s);
            native = Find<ComboBox>("Native"); add = Find<ComboBox>("AddLanguage"); output = Find<ComboBox>("Output"); mic = Find<ComboBox>("Mic"); spoken = Find<ComboBox>("Spoken");
            speech = Find<ComboBox>("SpeechModel"); translation = Find<ComboBox>("TranslationModel"); list = Find<Panel>("CaptionList"); start = Find<Button>("StartButton"); size = Find<Slider>("TextSizeSlider"); background = Find<Slider>("BackgroundSlider");
            pc = Find<RadioButton>("SourcePc"); microphone = Find<RadioButton>("SourceMic"); both = Find<RadioButton>("SourceBoth");
            status = Find<TextBlock>("StatusText"); meter = Find<Border>("Meter"); meterFill = Find<Border>("MeterFill"); track = Find<Border>("ProgressTrack"); fill = Find<Border>("ProgressFill");

            // Never taller than the screen: the settings scroll and the Start button stays in view.
            main.MaxHeight = SystemParameters.WorkArea.Height;
            var captions = Find<ScrollViewer>("CaptionScroller");
            captions.PreviewMouseWheel += (s, e) =>
            {
                if (captions.ScrollableHeight > 0) return;
                e.Handled = true; ((UIElement)captions.Parent).RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
            };

            filling = true;
            native.ItemsSource = Languages.Caption; Select(native, settings.Native);
            var said = Languages.Spoken; said.Insert(0, new Language { Code = null, NameText = "Detect automatically" });
            spoken.ItemsSource = said; Select(spoken, settings.Spoken);
            speech.ItemsSource = Models.Speech; speech.SelectedItem = Models.SpeechOrDefault(settings.SpeechModel);
            translation.ItemsSource = Models.Translation; translation.SelectedItem = Models.TranslationOrDefault(settings.TranslationModel);
            size.Value = settings.TextSize; background.Value = settings.Background;
            (settings.Source == "mic" ? microphone : settings.Source == "both" ? both : pc).IsChecked = true;
            FillDevices(); FillCaptions(); ShowSource(); filling = false;

            native.SelectionChanged += (s, e) => { if (!filling) ChangeNative(((Language)native.SelectedItem).Code); };
            add.SelectionChanged += (s, e) => { var l = add.SelectedItem as Language; if (!filling && l != null) AddCaption(l.Code); };
            spoken.SelectionChanged += (s, e) => { if (filling) return; settings.Spoken = ((Language)spoken.SelectedItem).Code; Changed(); UpdateEngine(); };
            speech.SelectionChanged += (s, e) => { var m = (ModelChoice)speech.SelectedItem; if (filling || m == null) return; settings.SpeechModel = m.Id; ModelChanged(m); };
            translation.SelectionChanged += (s, e) => { var m = (ModelChoice)translation.SelectedItem; if (filling || m == null) return; settings.TranslationModel = m.Id; ModelChanged(m); };
            foreach (var box in new[] { speech, translation }) { var b = box; b.DropDownOpened += (s, e) => { filling = true; b.Items.Refresh(); filling = false; }; } // what is downloaded may have changed
            RoutedEventHandler source = (s, e) => { if (filling) return; settings.Source = pc.IsChecked == true ? "pc" : microphone.IsChecked == true ? "mic" : "both"; ShowSource(); Changed(); Restart(); };
            pc.Checked += source; microphone.Checked += source; both.Checked += source;
            output.SelectionChanged += (s, e) => { if (filling || output.SelectedItem == null) return; settings.OutputDevice = ((AudioDevice)output.SelectedItem).Id; Changed(); Restart(); };
            mic.SelectionChanged += (s, e) => { if (filling || mic.SelectedItem == null) return; settings.Microphone = ((AudioDevice)mic.SelectedItem).Id; Changed(); Restart(); };
            output.DropDownOpened += (s, e) => FillDevices(); mic.DropDownOpened += (s, e) => FillDevices();
            size.ValueChanged += (s, e) => { settings.TextSize = Math.Round(size.Value); Look(); Changed(); };
            background.ValueChanged += (s, e) => { settings.Background = background.Value; Look(); Changed(); };
            start.Click += (s, e) => { if (engine == null) Start(); else Stop(); };
            save.Tick += (s, e) => { save.Stop(); settings.Save(); };
            main.SourceInitialized += (s, e) => { int dark = 1; DwmSetWindowAttribute(new WindowInteropHelper(main).Handle, 20, ref dark, 4); };
            main.SizeChanged += (s, e) => { var w = SystemParameters.WorkArea; if (main.IsLoaded && main.Top + main.ActualHeight > w.Bottom && main.Top > w.Top) main.Top = Math.Max(w.Top, w.Bottom - main.ActualHeight); };
            main.Closing += (s, e) => { closing = true; if (engine != null) engine.Stop(); save.Stop(); settings.Save(); foreach (var w in windows.ToList()) w.Close(); main.Hide(); Shutdown(); };
            var beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            beat.Tick += (s, e) => { meterFill.Width = meter.Width * Math.Min(1, Math.Sqrt(level)); level *= 0.7f; }; beat.Start();
            Say("Ready");
        }

        static void Select(ComboBox box, string code) { box.SelectedItem = box.ItemsSource.Cast<Language>().FirstOrDefault(l => l.Code == code) ?? box.Items[0]; }
        void Changed() { save.Stop(); save.Start(); }
        void Say(string s) { status.Text = s; }

        void ModelChanged(ModelChoice m)
        {
            Changed();
            if (engine != null) Restart();
            else Say(m.Installed == null || m.Installed() ? "Ready" : "Ready. " + Models.Size(m.Download) + " will download when captions start.");
        }

        void FillDevices()
        {
            bool was = filling; filling = true;
            Fill(output, Audio.List(false), "Default sound device", settings.OutputDevice); Fill(mic, Audio.List(true), "Default microphone", settings.Microphone);
            filling = was;
        }

        static void Fill(ComboBox box, List<AudioDevice> devices, string standard, string selected)
        {
            devices.Insert(0, new AudioDevice { Id = null, Title = standard });
            box.ItemsSource = devices; box.SelectedItem = devices.FirstOrDefault(d => d.Id == selected) ?? devices[0];
        }

        void ShowSource()
        {
            output.Visibility = settings.Source == "mic" ? Visibility.Collapsed : Visibility.Visible;
            mic.Visibility = settings.Source == "pc" ? Visibility.Collapsed : Visibility.Visible;
        }

        void FillCaptions()
        {
            bool was = filling; filling = true;
            list.Children.Clear();
            foreach (var c in settings.Captions)
            {
                var item = c; string name = Languages.Name(c.Language);
                var tag = new StackPanel { Orientation = Orientation.Horizontal, Height = 32 };
                tag.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, settings.Captions.Count > 1 ? 0 : 12, 0) });
                if (settings.Captions.Count > 1)
                {
                    var remove = new Button { Style = (Style)main.FindResource("Remove"), ToolTip = "Remove " + name };
                    AutomationProperties.SetName(remove, "Remove " + name);
                    remove.Click += (s, e) => RemoveCaption(item.Language);
                    tag.Children.Add(remove);
                }
                list.Children.Add(new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 6, 6), Child = tag });
            }
            add.ItemsSource = Languages.Caption.Where(l => settings.Captions.All(c => c.Language != l.Code)).ToList(); add.SelectedIndex = -1;
            filling = was;
        }

        void ChangeNative(string code)
        {
            string old = settings.Native; settings.Native = code;
            if (settings.Captions.All(c => c.Language != code))
            {
                var c = settings.Captions.FirstOrDefault(x => x.Language == old);
                if (c == null) settings.Captions.Insert(0, new CaptionSettings { Language = code }); else c.Language = code; // keeps its place on screen
            }
            CaptionsChanged();
        }

        void AddCaption(string code) { settings.Captions.Add(new CaptionSettings { Language = code }); main.Dispatcher.BeginInvoke(new Action(() => { CaptionsChanged(); Find<ScrollViewer>("CaptionScroller").ScrollToEnd(); })); }
        void RemoveCaption(string code) { if (settings.Captions.Count > 1) settings.Captions.RemoveAll(c => c.Language == code); else if (engine != null) { Stop(); return; } CaptionsChanged(); }
        void CaptionsChanged() { FillCaptions(); Changed(); if (engine != null) { SyncWindows(); UpdateEngine(); } }

        void SyncWindows()
        {
            foreach (var w in windows.Where(w => engine == null || settings.Captions.All(c => c.Language != w.Code)).ToList()) { windows.Remove(w); w.Close(); }
            if (engine == null) return;
            for (int i = 0; i < settings.Captions.Count; i++)
            {
                var c = settings.Captions[i]; if (windows.Any(w => w.Code == c.Language)) continue;
                var win = new CaptionWindow(c, i); win.Placed += Changed; win.Removed += () => RemoveCaption(win.Code);
                windows.Add(win); win.Show();
            }
            Look();
        }

        void Look() { foreach (var w in windows) w.Look(settings.TextSize, settings.Background); }
        IEnumerable<string> Targets { get { return settings.Captions.Select(c => c.Language); } }
        void UpdateEngine() { if (engine != null) engine.Update(settings.Spoken, Targets); }

        void Restart() { if (engine == null) return; Detach(); Start(); }
        void Detach() { var old = engine; engine = null; if (old != null) old.Stop(); }

        void Start()
        {
            var me = new CaptionEngine(settings.Source, settings.OutputDevice, settings.Microphone, settings.Spoken, Targets, Models.SpeechOrDefault(settings.SpeechModel).Id, Models.TranslationOrDefault(settings.TranslationModel).Id);
            engine = me; started.RemoveAll(x => x.Wait(0)); var before = started.ToArray(); started.Add(me);
            Action<Action> ui = a => main.Dispatcher.BeginInvoke(new Action(() => { if (engine == me && !closing) a(); }));
            me.Caption += u => ui(() => { foreach (var w in windows) { string t; if (u.Translation.Text.TryGetValue(w.Code, out t)) w.Show(u.Source, t, u.Final); } });
            me.Status += (text, progress) => ui(() => { Say(progress < 0 ? text : string.Format("{0} ({1:P0})", text, progress)); Progress(progress); });
            me.Level += v => level = Math.Max(level, v);
            me.Ended += error => ui(() => { Stop(); if (error != null) Say(error); });
            start.Content = "Stop captions"; meter.Visibility = Visibility.Visible; SyncWindows(); me.Start(before);
        }

        // Exiting while an engine is still releasing native memory crashes the process, so let it finish first.
        void Shutdown()
        {
            var limit = System.Diagnostics.Stopwatch.StartNew();
            foreach (var x in started) if (!x.Wait((int)Math.Max(0, 5000 - limit.ElapsedMilliseconds))) System.Diagnostics.Process.GetCurrentProcess().Kill();
        }

        void Stop() { Detach(); SyncWindows(); start.Content = "Start captions"; meter.Visibility = Visibility.Collapsed; Progress(-1); Say("Ready"); }
        void Progress(double p) { track.Visibility = p < 0 ? Visibility.Collapsed : Visibility.Visible; if (p >= 0) fill.Width = Math.Max(0, 388 * p); }

        [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
    }
}
