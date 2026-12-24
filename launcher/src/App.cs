using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using IOPath = System.IO.Path;

[assembly: AssemblyTitle("Liberty Rebuilt")]
[assembly: AssemblyProduct("Liberty Rebuilt")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace LibertyRebuilt
{
    public static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
        public const string Name = "Liberty Rebuilt";

        [STAThread]
        public static int Main(string[] args)
        {
            bool first;
            using (var mutex = new Mutex(true, "LibertyRebuiltLauncher", out first))
            {
                if (args.Length > 0 && args[0] == "--updated")      // the previous version is still closing
                {
                    if (!first) try { first = mutex.WaitOne(15000); } catch (AbandonedMutexException) { first = true; }
                    args = new string[0];
                }
                if (!first)
                {
                    IntPtr h = FindWindow(null, Name);
                    if (h != IntPtr.Zero) { ShowWindow(h, 9); SetForegroundWindow(h); }
                    return 0;
                }
                L.Use(new TomlFile(Paths.LauncherConfig).Get("language", ""));
                if (Updater.Waiting() && !MainWindow.GameIsRunning() && Updater.Apply())
                {
                    Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--updated") { WorkingDirectory = Paths.Root, UseShellExecute = false });
                    return 0;
                }
                var app = new Application();
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                    app.Resources = (ResourceDictionary)XamlReader.Load(s);
                app.DispatcherUnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e)
                {
                    e.Handled = true;
                    MessageBox.Show(e.Exception.Message, Program.Name, MessageBoxButton.OK, MessageBoxImage.Error);
                };
                return app.Run(new MainWindow(args));
            }
        }
    }

    public sealed class MainWindow : Window
    {
        readonly Dictionary<string, RadioButton> nav = new Dictionary<string, RadioButton>();
        readonly ScrollViewer view = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        readonly Border frame = new Border();
        readonly Installer installer = new Installer();
        readonly TomlFile config = new TomlFile(Paths.GameConfig);
        readonly TomlFile own = new TomlFile(Paths.LauncherConfig);
        string page = "", tab = "Graphics", iso = "";
        Process game;
        DateTime gameStarted;
        Action refresh;       // Updates the numbers of the open page while the installer runs.

        public MainWindow(string[] args)
        {
            Title = Program.Name;
            Width = 1180; Height = 760; MinWidth = 900; MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Brush("Back"); Foreground = Brush("Text");
            FontFamily = new FontFamily("Bahnschrift SemiCondensed, Bahnschrift, Segoe UI"); FontSize = 16;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            UseLayoutRounding = true;
            Icon = MakeIcon(64);
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 48, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            frame.Child = Layout();
            Content = frame;
            StateChanged += delegate { frame.Padding = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0); };
            iso = own.Get("iso", "");
            installer.Changed += delegate { Dispatcher.BeginInvoke(new Action(delegate { if (refresh != null) refresh(); if (!installer.Running) Reopen(); })); };
            Updater.Changed += delegate { Dispatcher.BeginInvoke(new Action(delegate { if (page == "home" || (page == "settings" && tab == "Launcher")) Reopen(); })); };
            Closing += OnClosing;
            if (own.GetBool("check_updates", true)) Updater.Check();
            Open(args.Length > 0 && nav.ContainsKey(args[0]) ? args[0] : File.Exists(Paths.GameExe) ? "home" : "install");
            if (args.Length > 1) { tab = args[1]; Reopen(); }
        }

        void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!installer.Running) return;
            if (MessageBox.Show(this, L.T("The installation is running. Stop it and close the launcher?\nYou can continue later from the same place."), Program.Name, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) installer.Cancel();
            else e.Cancel = true;
        }

        // ---- Look -----------------------------------------------------------------------------------------------

        static Brush Brush(string name) { return (Brush)Application.Current.Resources[name]; }
        static Style Look(string name) { return (Style)Application.Current.Resources[name]; }

        static ImageSource MakeIcon(int size)
        {
            var d = new DrawingVisual();
            using (var c = d.RenderOpen())
            {
                c.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x12, 0x13, 0x16)), null, new Rect(0, 0, size, size), size * 0.18, size * 0.18);
                c.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0xF4, 0xA7, 0x2C)), null, new Rect(size * 0.12, size * 0.78, size * 0.76, size * 0.08), 1, 1);
                var text = new FormattedText("LR", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), size * 0.5, Brushes.White, 1);
                c.DrawText(text, new Point((size - text.Width) / 2, size * 0.05));
            }
            var b = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            b.Render(d); b.Freeze();
            return b;
        }

        // Another language: the frame of the window and the open page are built again.
        void UseLanguage(string code)
        {
            if (code.Length == 0) own.Remove("language"); else own.SetText("language", code);
            own.Save();
            L.Use(code);
            string open = page;
            page = "";
            nav.Clear();
            view.Content = null;
            ((Border)view.Parent).Child = null;
            frame.Child = Layout();
            Open(open);
        }

        UIElement Layout()
        {
            Application.Current.Resources["On"] = L.T("On");
            Application.Current.Resources["Off"] = L.T("Off");
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            root.RowDefinitions.Add(new RowDefinition());
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
            root.ColumnDefinitions.Add(new ColumnDefinition());

            var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(new Image { Source = MakeIcon(64), Width = 20, Height = 20, Margin = new Thickness(0, 0, 12, 0) });
            title.Children.Add(Text(Program.Name, 15, "Text", true));
            title.Children.Add(Text(L.T("Launcher"), 15, "Soft", false, new Thickness(8, 0, 0, 0)));
            Grid.SetColumnSpan(title, 2);
            root.Children.Add(title);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            buttons.Children.Add(CaptionButton("\uE921", L.T("Minimize"), delegate { WindowState = WindowState.Minimized; }));
            buttons.Children.Add(CaptionButton("\uE922", L.T("Maximize"), delegate { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }));
            var close = CaptionButton("\uE8BB", L.T("Close"), delegate { Close(); });
            close.Tag = "close";
            buttons.Children.Add(close);
            Grid.SetColumn(buttons, 1);
            root.Children.Add(buttons);

            var side = new DockPanel { Margin = new Thickness(8, 6, 8, 10), LastChildFill = false };
            foreach (var item in new[]
            {
                new[] { "home", L.T("Home"), "\uE80F" }, new[] { "install", L.T("Install"), "\uE896" }, new[] { "saves", L.T("Saves"), "\uE74E" },
                new[] { "mods", L.T("Mods"), "\uE8B7" }, new[] { "help", L.T("Help"), "\uE897" }, new[] { "about", L.T("About"), "\uE946" }, new[] { "settings", L.T("Settings"), "\uE713" }
            })
            {
                string id = item[0];
                var button = new RadioButton { Style = Look("Nav"), Content = item[1], Tag = item[2], GroupName = "nav", Margin = new Thickness(0, 0, 0, 2) };
                button.Checked += delegate { Open(id); };
                DockPanel.SetDock(button, id == "settings" ? Dock.Bottom : Dock.Top);
                nav[id] = button;
                side.Children.Add(button);
            }
            Grid.SetRow(side, 1);
            root.Children.Add(side);

            var content = new Border { Background = Brush("Panel"), BorderBrush = Brush("Line"), BorderThickness = new Thickness(1, 1, 0, 0), CornerRadius = new CornerRadius(8, 0, 0, 0), Child = view };
            Grid.SetRow(content, 1); Grid.SetColumn(content, 1);
            root.Children.Add(content);
            return root;
        }

        Button CaptionButton(string glyph, string name, Action click)
        {
            var b = new Button { Style = Look("Caption"), Content = glyph, ToolTip = name };
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.Click += delegate { click(); };
            return b;
        }

        static TextBlock Text(string s, double size, string brush, bool bold = false, Thickness margin = default(Thickness))
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = Brush(brush), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = margin, TextWrapping = TextWrapping.Wrap };
        }

        static Button Action(string label, bool primary, Action click, bool enabled = true)
        {
            var b = new Button { Style = Look(primary ? "Primary" : "Secondary"), Content = label, IsEnabled = enabled, Margin = new Thickness(0, 0, 10, 0) };
            b.Click += delegate { click(); };
            return b;
        }

        static StackPanel Row(params UIElement[] items)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var i in items) if (i != null) p.Children.Add(i);
            return p;
        }

        // A card with a title and a text on the left and a control on the right.
        static Border Card(string title, string about, UIElement control, string more = null, string badge = null)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(Text(title, 16, "Text", true));
            if (more != null)
                head.Children.Add(new TextBlock { Text = "\uE946", FontFamily = (FontFamily)Application.Current.Resources["Icons"], FontSize = 14, Foreground = Brush("Soft"), Margin = new Thickness(10, 3, 0, 0), ToolTip = new ToolTip { Content = new TextBlock { Text = more, TextWrapping = TextWrapping.Wrap, FontSize = 14 } } });
            if (badge != null)
                head.Children.Add(new Border { Background = Brush("AccentBack"), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 1, 10, 2), Margin = new Thickness(12, 0, 0, 0), Child = Text(badge, 13, "Accent", true) });
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 24, 0) };
            left.Children.Add(head);
            if (!string.IsNullOrEmpty(about)) left.Children.Add(Text(about, 14, "Soft", false, new Thickness(0, 3, 0, 0)));
            g.Children.Add(left);
            if (control != null)
            {
                var fe = (FrameworkElement)control;
                fe.VerticalAlignment = VerticalAlignment.Center;
                var last = control is StackPanel && ((StackPanel)control).Children.Count > 0 ? ((StackPanel)control).Children[((StackPanel)control).Children.Count - 1] as Button : control as Button;
                if (last != null) last.Margin = new Thickness(last.Margin.Left, 0, 0, 0);
                Grid.SetColumn(control, 1);
                g.Children.Add(control);
            }
            return new Border { Background = Brush("Card"), CornerRadius = new CornerRadius(6), Padding = new Thickness(24, 14, 24, 14), Margin = new Thickness(0, 0, 0, 8), Child = g };
        }

        static TextBlock Heading(string s) { return Text(s.ToUpper(), 17, "Accent", true, new Thickness(0, 18, 0, 10)); }

        StackPanel PageBody(string title, string about)
        {
            var p = new StackPanel { Margin = new Thickness(40, 32, 40, 32), MaxWidth = 1100 };
            p.Children.Add(Text(title.ToUpper(), 36, "Accent", true));
            p.Children.Add(Text(about, 15, "Soft", false, new Thickness(0, 2, 0, 14)));
            return p;
        }

        void Show(UIElement body) { view.Content = body; }

        void Open(string id)
        {
            if (page == id) return;
            page = id;
            nav[id].IsChecked = true;
            view.ScrollToTop();
            Reopen();
        }

        void Reopen()
        {
            refresh = null;
            config.Load();
            switch (page)
            {
                case "home": Show(Home()); break;
                case "install": Show(Install()); break;
                case "saves": Show(Saves()); break;
                case "mods": Show(Mods()); break;
                case "help": Show(Help()); break;
                case "about": Show(About()); break;
                case "settings": Show(SettingsPage()); break;
            }
        }

        static void Reveal(string path)
        {
            if (!Directory.Exists(path) && !File.Exists(path)) Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\""));
        }

        // ---- Home -----------------------------------------------------------------------------------------------

        static bool Installed { get { return File.Exists(Paths.GameExe) && File.Exists(Paths.Xex); } }

        public static bool GameIsRunning() { return Process.GetProcessesByName("liberty").Length > 0; }

        UIElement Home()
        {
            var p = new StackPanel();
            var hero = new Grid { Height = 400, ClipToBounds = true };
            hero.Children.Add(new Skyline());
            var front = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(40, 0, 40, 34) };
            front.Children.Add(Text("LIBERTY REBUILT", 58, "Text", true));
            front.Children.Add(Text(L.T("The Xbox 360 version of the game, statically recompiled for Windows"), 17, "Text", false, new Thickness(2, 0, 0, 22)));
            bool running = game != null || GameIsRunning();
            var play = Action(!Installed ? L.T("Install the game") : running ? L.T("The game is running") : L.T("Play"), true, delegate { if (Installed) Play(); else Open("install"); }, !Installed || (!running && !installer.Running));
            play.MinWidth = 190; play.FontSize = 20; play.Padding = new Thickness(26, 12, 26, 13);
            front.Children.Add(Row(play, Action(L.T("Settings"), false, delegate { Open("settings"); }), Action(L.T("Game folder"), false, delegate { Reveal(Paths.Root); })));
            hero.Children.Add(front);
            p.Children.Add(hero);

            var rest = new StackPanel { Margin = new Thickness(40, 20, 40, 32), MaxWidth = 1100 };
            Border update = UpdateCard();
            if (update != null) rest.Children.Add(update);
            if (Installed && !installer.Running && own.Get("built_from", "") != Updater.ProjectHash())
                rest.Children.Add(Card(L.T("Rebuild the game"), L.T("The update changed the fixes for the game. They work after a rebuild, which takes a few minutes."), Action(L.T("Rebuild"), true, delegate
                {
                    installer.Start(null, 0);
                    Open("install");
                }, !running)));
            string crash = own.Get("last_exit", "");
            if (crash.Length > 0)
                rest.Children.Add(Card(L.T("The last run ended with an error"), L.T("Exit code {0}. The reason is at the end of the log.", crash), Action(L.T("Open log"), false, OpenLastLog)));
            string state = L.T("Not installed"), about = L.T("You need your own disc image in the .iso format.");
            if (Installed)
            {
                state = L.T("Installed");
                try
                {
                    var info = XexInfo.FromFile(Paths.Xex);
                    about = L.T("Disc version {0} · Media ID {1} · {2} · built {3}", info.VersionText, info.MediaId.ToString("X8"), info.RegionText, File.GetLastWriteTime(Paths.GameExe).ToString("d MMMM, HH:mm"));
                    if (!info.IsTested) about += "\n" + L.T("Nobody has tried this version of the disc here yet. If something does not work, please report it on GitHub.");
                }
                catch (Exception e) { about = e.Message; }
            }
            rest.Children.Add(Card(state, about, Action(L.T("Install"), false, delegate { Open("install"); })));
            double hours = own.GetNumber("played_seconds", 0) / 3600;
            string last = own.Get("last_played", "");
            rest.Children.Add(Card(hours < 1 ? L.T("Played: {0} min", Math.Round(hours * 60)) : L.T("Played: {0} h", hours.ToString("0.0")), last.Length > 0 ? L.T("Last run: {0}", ShowTime(last)) : L.T("You have not started the game from here yet."), null));
            rest.Children.Add(Card(L.T("Shortcut"), L.T("The launcher on the desktop."), Action(L.T("Create shortcut"), false, MakeShortcut)));
            p.Children.Add(rest);
            return p;
        }

        static string ShowTime(string stored)
        {
            DateTime time;
            return DateTime.TryParseExact(stored, "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out time) ? time.ToString("d MMMM yyyy, HH:mm") : stored;
        }

        // null when there is nothing to say on the home page.
        Border UpdateCard()
        {
            if (Updater.State == UpdateState.Ready)
                return Card(L.T("Version {0} is ready", Updater.Version), L.T("The launcher restarts. Saves and settings stay as they are."), Row(
                    Action(L.T("What is new"), false, OpenRelease), Action(L.T("Restart and update"), true, InstallUpdate, !installer.Running && !GameIsRunning())));
            if (Updater.State == UpdateState.GitOnly)
                return Card(L.T("Version {0} is out", Updater.Version), L.T("This folder is a git repository, so the launcher does not replace its files. Run git pull."), Action(L.T("What is new"), false, OpenRelease));
            return null;
        }

        static void OpenRelease() { Process.Start(Updater.Site + "/releases/latest"); }

        void InstallUpdate()
        {
            if (installer.Running || GameIsRunning() || !Updater.Apply()) { Reopen(); return; }
            Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--updated") { WorkingDirectory = Paths.Root, UseShellExecute = false });
            Close();
        }

        static string UpdateText()
        {
            switch (Updater.State)
            {
                case UpdateState.Checking: return L.T("Checking…");
                case UpdateState.Downloading: return L.T("Downloading version {0}…", Updater.Version);
                case UpdateState.Latest: return L.T("You have the latest version.");
                case UpdateState.Ready: return L.T("Version {0} is downloaded and will be installed at the next start.", Updater.Version);
                case UpdateState.GitOnly: return L.T("Version {0} is out", Updater.Version);
                case UpdateState.Failed: return Updater.Error;
                default: return L.T("Not checked yet.");
            }
        }

        void Play()
        {
            if (GameIsRunning()) { Reopen(); return; }
            if (!File.Exists(Paths.GameConfig)) Defaults.Write();
            var start = new ProcessStartInfo(Paths.GameExe, "--title.game_root=\"" + Paths.GameFiles + "\"") { WorkingDirectory = Paths.Game, UseShellExecute = false };
            game = Process.Start(start);
            gameStarted = DateTime.Now;
            own.SetText("last_played", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
            own.Remove("last_exit");
            own.Save();
            game.EnableRaisingEvents = true;
            game.Exited += delegate { Dispatcher.BeginInvoke(new Action(OnGameEnded)); };
            if (own.GetBool("minimize", true)) WindowState = WindowState.Minimized;
            Reopen();
        }

        void OnGameEnded()
        {
            if (game == null) return;
            int code = 0;
            try { code = game.ExitCode; } catch (InvalidOperationException) { }
            game.Dispose(); game = null;
            own.SetRaw("played_seconds", ((long)(own.GetNumber("played_seconds", 0) + (DateTime.Now - gameStarted).TotalSeconds)).ToString(CultureInfo.InvariantCulture));
            if (code != 0) own.SetText("last_exit", "0x" + code.ToString("X8"));
            own.Save();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Reopen();
        }

        static void OpenLastLog()
        {
            var log = Directory.Exists(Paths.GameLogs) ? new DirectoryInfo(Paths.GameLogs).GetFiles("*.log").OrderByDescending(f => f.LastWriteTime).FirstOrDefault() : null;
            if (log == null) Reveal(Paths.GameLogs); else Process.Start("notepad.exe", "\"" + log.FullName + "\"");
        }

        void MakeShortcut()
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Program.Name + ".lnk"));
            link.TargetPath = Assembly.GetExecutingAssembly().Location;
            link.WorkingDirectory = Paths.Root;
            link.Save();
            MessageBox.Show(this, L.T("The shortcut “{0}” is on the desktop.", Program.Name), Program.Name);
        }

        // ---- Install --------------------------------------------------------------------------------------------

        UIElement Install()
        {
            var p = PageBody(L.T("Install"), L.T("The launcher takes the files from your disc image, translates the code of the game into C++ and builds a program for Windows on this computer."));
            bool busy = installer.Running;

            var path = new TextBox { Text = iso, Width = 380, Height = 36, VerticalContentAlignment = VerticalAlignment.Center, IsEnabled = !busy, Margin = new Thickness(0, 0, 10, 0) };
            path.TextChanged += delegate { iso = path.Text.Trim().Trim('"'); };
            bool files = File.Exists(Paths.Xex);
            p.Children.Add(Card(L.T("Disc image"), files ? L.T("The files of the game are extracted already. The image is needed only to extract them again or to change the version of the disc.") : L.T("The .iso file of your own copy of Grand Theft Auto IV for Xbox 360, any region."), Row(path, Action(L.T("Choose…"), false, delegate
            {
                var d = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Xbox 360 disc image (*.iso)|*.iso|All files|*.*"), Title = L.T("Disc image") };
                if (d.ShowDialog(this) == true) path.Text = d.FileName;
            }, !busy))));

            int cores = Environment.ProcessorCount;
            var threads = new ComboBox { Width = 220, IsEnabled = !busy };
            foreach (int n in new[] { cores, Math.Max(1, cores / 2), Math.Max(1, cores / 4) }.Distinct()) threads.Items.Add(new ComboBoxItem { Content = n == cores ? L.T("All threads ({0})", n) : L.T("{0} threads", n), Tag = n });
            threads.SelectedIndex = 0;
            p.Children.Add(Card(L.T("Load during the build"), L.T("Fewer threads take longer, but the computer stays usable."), threads));

            p.Children.Add(Heading(L.T("Progress")));
            var bar = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 4, 0, 8) };
            var status = Text("", 14, "Soft", false, new Thickness(0, 0, 0, 12));
            var actions = new Border { Margin = new Thickness(0, 0, 0, 16) };
            var error = Text("", 14, "Bad", false, new Thickness(0, 0, 0, 10));
            p.Children.Add(bar); p.Children.Add(status); p.Children.Add(error); p.Children.Add(actions);
            var marks = new List<TextBlock>();
            foreach (var step in installer.Steps)
            {
                var mark = new TextBlock { FontFamily = (FontFamily)Application.Current.Resources["Icons"], FontSize = 18 };
                marks.Add(mark);
                p.Children.Add(Card(L.T(step.Title), L.T(step.Detail), mark));
            }
            var buttons = Row(
                busy ? Action(L.T("Stop"), false, delegate { installer.Cancel(); })
                     : Action(Installed ? L.T("Build again") : L.T("Install the game"), true, delegate
                     {
                         own.SetText("iso", iso); own.Save();
                         installer.Start(iso.Length > 0 && File.Exists(iso) ? iso : files ? null : iso, (int)((ComboBoxItem)threads.SelectedItem).Tag);
                         Reopen();
                     }, !GameIsRunning() && (files || iso.Length > 0)),
                Action(L.T("Logs"), false, delegate { Reveal(Paths.Logs); }),
                !busy && Installed ? Action(L.T("Play"), false, delegate { Open("home"); }) : null);
            actions.Child = buttons;
            path.TextChanged += delegate { if (!installer.Running) ((Button)buttons.Children[0]).IsEnabled = !GameIsRunning() && (files || iso.Length > 0); };

            refresh = delegate
            {
                bool idle = !installer.Running && installer.Status == null;
                bar.Value = idle && Installed ? 1 : installer.Progress;
                error.Visibility = installer.Error == null ? Visibility.Collapsed : Visibility.Visible;
                status.Text = idle ? (Installed ? L.T("The game is installed.") : L.T("Not installed yet.")) : installer.Status;
                error.Text = installer.Error ?? "";
                for (int i = 0; i < marks.Count; i++)
                {
                    var state = idle && Installed ? StepState.Done : installer.Steps[i].State;
                    marks[i].Text = state == StepState.Done ? "\uE73E" : state == StepState.Running ? "\uE895" : state == StepState.Failed ? "\uE711" : "\uE738";
                    marks[i].Foreground = Brush(state == StepState.Done ? "Good" : state == StepState.Running ? "Accent" : state == StepState.Failed ? "Bad" : "Soft");
                }
            };
            refresh();
            return p;
        }

        // ---- Saves ----------------------------------------------------------------------------------------------

        static List<DirectoryInfo> FindSaves()
        {
            var found = new List<DirectoryInfo>();
            if (!Directory.Exists(Paths.User)) return found;
            foreach (string profile in Directory.GetDirectories(Paths.User))
            {
                string saves = IOPath.Combine(profile, "545407F2\\00000001");
                if (Directory.Exists(saves)) found.AddRange(new DirectoryInfo(saves).GetDirectories());
            }
            return found.OrderByDescending(d => d.LastWriteTime).ToList();
        }

        UIElement Saves()
        {
            var p = PageBody(L.T("Saves"), L.T("Saves are in the folder game\\user. Make a copy before you install again and before you add mods."));
            var saves = FindSaves();
            bool running = GameIsRunning();
            p.Children.Add(Row(
                Action(L.T("Make a copy"), true, delegate { string f = Backup("saves"); MessageBox.Show(this, L.T("The copy is ready:\n{0}", f), Program.Name); Reopen(); }, saves.Count > 0 && !running),
                Action(L.T("Restore from a copy…"), false, Restore, !running),
                Action(L.T("Open folder"), false, delegate { Reveal(Paths.User); })));
            if (running) p.Children.Add(Text(L.T("Close the game to copy or restore saves."), 14, "Accent", false, new Thickness(0, 10, 0, 0)));

            p.Children.Add(Heading(L.T("Saved games")));
            if (saves.Count == 0) p.Children.Add(Card(L.T("Nothing here yet"), L.T("A save appears here after you save in the game for the first time."), null));
            foreach (var s in saves)
            {
                long size = s.GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
                string folder = s.FullName;
                p.Children.Add(Card(s.Name, s.LastWriteTime.ToString("d MMMM yyyy, HH:mm") + " · " + Installer.Human(size), Action(L.T("Show"), false, delegate { Reveal(folder); })));
            }
            p.Children.Add(Heading(L.T("Copies")));
            var copies = Directory.Exists(Paths.Backups) ? new DirectoryInfo(Paths.Backups).GetFiles("*.zip").OrderByDescending(f => f.LastWriteTime).ToList() : new List<FileInfo>();
            if (copies.Count == 0) p.Children.Add(Card(L.T("No copies"), L.T("They are kept in the folder backups."), null));
            foreach (var c in copies.Take(12))
                p.Children.Add(Card(c.Name, c.LastWriteTime.ToString("d MMMM yyyy, HH:mm") + " · " + Installer.Human(c.Length), null));
            return p;
        }

        // The save folders of every profile, without the caches.
        static string Backup(string prefix)
        {
            Directory.CreateDirectory(Paths.Backups);
            string file = IOPath.Combine(Paths.Backups, prefix + "_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".zip");
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
                foreach (string f in Directory.GetFiles(Paths.User, "*", SearchOption.AllDirectories))
                {
                    string name = f.Substring(Paths.User.Length + 1);
                    if (!name.StartsWith("cache\\", StringComparison.OrdinalIgnoreCase)) zip.CreateEntryFromFile(f, name.Replace('\\', '/'));
                }
            return file;
        }

        void Restore()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Copy of the saves (*.zip)|*.zip"), InitialDirectory = Directory.Exists(Paths.Backups) ? Paths.Backups : Paths.Root };
            if (d.ShowDialog(this) != true) return;
            if (MessageBox.Show(this, L.T("Replace the current saves with the files from the copy?\nThe current saves go into a separate copy first."), Program.Name, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (FindSaves().Count > 0) Backup("before_restore");
            string root = IOPath.GetFullPath(Paths.User) + "\\";
            using (var zip = ZipFile.OpenRead(d.FileName))
            {
                foreach (var entry in zip.Entries)
                {
                    string target = IOPath.GetFullPath(IOPath.Combine(Paths.User, entry.FullName));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(L.T("This is not a copy of the saves: the archive has a forbidden path."));
                }
                foreach (var entry in zip.Entries.Where(e => e.Name.Length > 0))
                {
                    string target = IOPath.Combine(Paths.User, entry.FullName.Replace('/', '\\'));
                    Directory.CreateDirectory(IOPath.GetDirectoryName(target));
                    entry.ExtractToFile(target, true);
                }
            }
            Reopen();
        }

        // ---- Mods, help, about ----------------------------------------------------------------------------------

        UIElement Mods()
        {
            var p = PageBody(L.T("Mods"), L.T("Files in the folder mods replace files of the game. The original files do not change."));
            var s = Catalog.All.First(x => x.Key == "title.game_vfs_overlay");
            int count = Directory.Exists(Paths.Mods) ? Directory.GetFiles(Paths.Mods, "*", SearchOption.AllDirectories).Length : 0;
            p.Children.Add(SettingCard(s));
            p.Children.Add(Card(L.T("Files in the folder: {0}", count), Paths.Mods, Action(L.T("Open folder"), false, delegate { Directory.CreateDirectory(Paths.Mods); Reveal(Paths.Mods); })));
            p.Children.Add(Heading(L.T("How to add a mod")));
            p.Children.Add(Card(L.T("1. Repeat the path of the file"), L.T("For example, replaced vehicles go to mods\\xbox360\\models\\cdimages\\vehicles.img."), null));
            p.Children.Add(Card(L.T("2. Turn on the mods folder"), L.T("The change works from the next start of the game."), null));
            p.Children.Add(Card(L.T("Only mods for the Xbox 360 fit"), L.T("The .img and .rpf archives of the PC version are built differently, the game does not start with them."), null));
            return p;
        }

        UIElement Help()
        {
            var p = PageBody(L.T("Help"), L.T("What to do if something goes wrong."));
            p.Children.Add(Card(L.T("Log of the last run"), L.T("The reason of a crash is at the end of the file."), Action(L.T("Open"), false, OpenLastLog)));
            p.Children.Add(Card(L.T("Build logs"), L.T("codegen.log, configure.log and build.log."), Action(L.T("Open folder"), false, delegate { Reveal(Paths.Logs); })));
            p.Children.Add(Card(L.T("Shader cache"), L.T("Clear it if the picture has errors after an update of the graphics driver."), Action(L.T("Clear"), false, delegate
            {
                string shaders = IOPath.Combine(Paths.User, "cache\\shaders");
                if (Directory.Exists(shaders)) Directory.Delete(shaders, true);
                MessageBox.Show(this, L.T("The shader cache is empty. The first run stutters until it fills again."), Program.Name);
            }, !GameIsRunning())));
            p.Children.Add(Card(L.T("Reset the settings"), L.T("Back to the default values. Saves are not touched."), Action(L.T("Reset"), false, ResetSettings)));
            p.Children.Add(Heading(L.T("Keys in the game")));
            p.Children.Add(Card("F4", L.T("All settings on top of the game, some of them work at once."), null));
            p.Children.Add(Card("F3", L.T("Frame rate and technical details."), null));
            p.Children.Add(Card("Alt+F4", L.T("Close the game."), null));
            return p;
        }

        void ResetSettings()
        {
            if (MessageBox.Show(this, L.T("Reset all settings of the game to the default values?"), Program.Name, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (File.Exists(Paths.GameConfig)) File.Copy(Paths.GameConfig, Paths.GameConfig + ".bak", true);
            File.Delete(Paths.GameConfig);
            Defaults.Write();
            Reopen();
        }

        UIElement About()
        {
            var p = PageBody(L.T("About"), L.T("{0} {1} is an unofficial project for personal use.", Program.Name, Updater.Current));
            p.Children.Add(Card(L.T("Game files"), L.T("They come only from your own disc image. Neither they nor the program built from them may be passed on."), null));
            p.Children.Add(Card(L.T("Source code"), L.T("The launcher and the fixes, GPL-3.0."), Action("GitHub", false, delegate { Process.Start(Updater.Site); })));
            p.Children.Add(Card(L.T("ReXGlue SDK (LAR-RXSDK 0.15 build)"), L.T("PowerPC recompiler and runtime. The licenses are in the folder sdk\\licenses."), Action(L.T("Licenses"), false, delegate { Reveal(IOPath.Combine(Paths.Sdk, "licenses")); })));
            p.Children.Add(Card("LARecomp", L.T("The structure of the project and the look of the launcher follow it."), Action("GitHub", false, delegate { Process.Start("https://github.com/mzzvxm/LARecomp"); })));
            p.Children.Add(Card("LibertyRecomp", L.T("The fixes for more than 30 frames a second come from it."), Action("GitHub", false, delegate { Process.Start("https://github.com/OZORDI/LibertyRecomp"); })));
            p.Children.Add(Text(L.T("Grand Theft Auto is a trademark of Take-Two Interactive. This project is not affiliated with Rockstar Games or Take-Two Interactive."), 13, "Soft", false, new Thickness(0, 14, 0, 0)));
            return p;
        }

        // ---- Settings -------------------------------------------------------------------------------------------

        UIElement SettingsPage()
        {
            var p = PageBody(L.T("Settings"), L.T("Changes are saved at once in game\\liberty.toml and work from the next start of the game."));
            var tabs = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            var names = Catalog.All.Select(s => s.Tab).Distinct().ToList();
            names.Remove("Keyboard"); names.Insert(3, "Keyboard"); names.Add("Launcher");
            var body = new StackPanel();
            Action fill = delegate
            {
                body.Children.Clear();
                if (tab == "Launcher")
                {
                    body.Children.Add(Heading(L.T("Language")));
                    var languages = new ComboBox();
                    languages.Items.Add(new ComboBoxItem { Content = L.T("Same as Windows"), Tag = "" });
                    for (int i = 0; i < L.Codes.Length; i++) languages.Items.Add(new ComboBoxItem { Content = L.Names[i], Tag = L.Codes[i] });
                    languages.SelectedIndex = Array.IndexOf(L.Codes, own.Get("language", "")) + 1;
                    languages.SelectionChanged += delegate
                    {
                        string code = (string)((ComboBoxItem)languages.SelectedItem).Tag;
                        Dispatcher.BeginInvoke(new Action(delegate { UseLanguage(code); }));
                    };
                    body.Children.Add(Card(L.T("Language"), L.T("The language of the launcher."), languages));
                    body.Children.Add(Heading(L.T("Updates")));
                    var updates = new CheckBox { Style = Look("Switch"), IsChecked = own.GetBool("check_updates", true) };
                    RoutedEventHandler keep = delegate { own.SetBool("check_updates", updates.IsChecked == true); own.Save(); };
                    updates.Checked += keep; updates.Unchecked += keep;
                    body.Children.Add(Card(L.T("Check automatically"), L.T("The launcher asks GitHub for a new version at the start and downloads it. Nothing about you is sent."), updates));
                    bool asking = Updater.State == UpdateState.Checking || Updater.State == UpdateState.Downloading;
                    body.Children.Add(Card(L.T("Version {0}", Updater.Current), UpdateText(), Updater.State == UpdateState.Ready
                        ? Action(L.T("Restart and update"), true, InstallUpdate, !installer.Running && !GameIsRunning())
                        : Action(L.T("Check now"), false, Updater.Check, !asking)));
                    body.Children.Add(Heading(L.T("Window")));
                    var box = new CheckBox { Style = Look("Switch"), IsChecked = own.GetBool("minimize", true) };
                    RoutedEventHandler store = delegate { own.SetBool("minimize", box.IsChecked == true); own.Save(); };
                    box.Checked += store; box.Unchecked += store;
                    body.Children.Add(Card(L.T("Minimize when the game starts"), L.T("The window comes back when the game closes."), box));
                    body.Children.Add(Card(L.T("Reset the settings of the game"), L.T("Back to the default values."), Action(L.T("Reset"), false, ResetSettings)));
                    return;
                }
                string group = null;
                foreach (var s in Catalog.All.Where(x => x.Tab == tab))
                {
                    if (s.Group != group) { group = s.Group; body.Children.Add(Heading(L.T(group))); }
                    body.Children.Add(SettingCard(s));
                }
            };
            foreach (string name in names)
            {
                string id = name;
                var b = new RadioButton { Style = Look("Tab"), Content = L.T(name), GroupName = "tabs", IsChecked = tab == id };
                b.Checked += delegate { tab = id; fill(); };
                tabs.Children.Add(b);
            }
            p.Children.Add(tabs);
            fill();
            p.Children.Add(body);
            return p;
        }

        void Save(Setting s, string value)
        {
            config.Load();
            Catalog.Store(config, s, value);
            config.Save();
        }

        Border SettingCard(Setting s)
        {
            string value = Catalog.Read(config, s);
            switch (s.Kind)
            {
                case Kind.Switch:
                    var box = new CheckBox { Style = Look("Switch"), IsChecked = value == "true" };
                    RoutedEventHandler store = delegate { Save(s, box.IsChecked == true ? "true" : "false"); };
                    box.Checked += store; box.Unchecked += store;
                    return Card(L.T(s.Title), L.T(s.About), box, L.T(s.More), L.T(s.Badge));
                case Kind.Choice:
                    var combo = new ComboBox();
                    for (int i = 0; i < s.Values.Length; i++) combo.Items.Add(new ComboBoxItem { Content = L.T(s.Names[i]), Tag = s.Values[i] });
                    int at = Array.IndexOf(s.Values, value);
                    if (at < 0) { combo.Items.Add(new ComboBoxItem { Content = value, Tag = value }); at = combo.Items.Count - 1; }
                    combo.SelectedIndex = at;
                    combo.SelectionChanged += delegate { Save(s, (string)((ComboBoxItem)combo.SelectedItem).Tag); };
                    combo.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e) { if (!combo.IsDropDownOpen) { e.Handled = true; view.ScrollToVerticalOffset(view.VerticalOffset - e.Delta); } };
                    return Card(L.T(s.Title), L.T(s.About), combo, L.T(s.More), L.T(s.Badge));
                case Kind.Slider:
                    double number;
                    if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) number = double.Parse(s.Default, CultureInfo.InvariantCulture);
                    var label = Text("", 15, "Text", false, new Thickness(0, 0, 14, 0));
                    label.Width = 60; label.TextAlignment = TextAlignment.Right; label.VerticalAlignment = VerticalAlignment.Center;
                    var slider = new Slider { Minimum = s.Min, Maximum = s.Max, TickFrequency = s.Step, IsSnapToTickEnabled = true, SmallChange = s.Step, LargeChange = s.Step * 5, Value = number };
                    Action show = delegate { label.Text = (slider.Value * s.Scale).ToString(s.Scale == 1 ? "0.0" : "0") + s.Suffix; };
                    show();
                    var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                    later.Tick += delegate { later.Stop(); Save(s, slider.Value.ToString("0.0###", CultureInfo.InvariantCulture)); };
                    slider.ValueChanged += delegate { show(); later.Stop(); later.Start(); };
                    return Card(L.T(s.Title), L.T(s.About), Row(label, slider), L.T(s.More), L.T(s.Badge));
                default:
                    return KeyCard(s, value);
            }
        }

        static readonly Dictionary<Key, string> KeyNames = new Dictionary<Key, string>
        {
            { Key.Oem3, "Backtick" }, { Key.OemMinus, "Minus" }, { Key.OemPlus, "Plus" }, { Key.OemComma, "Comma" }, { Key.OemPeriod, "Period" }, { Key.Oem1, "Semicolon" }, { Key.Oem2, "Slash" },
            { Key.Oem5, "Backslash" }, { Key.Oem4, "LBracket" }, { Key.Oem6, "RBracket" }, { Key.Oem7, "Quote" }, { Key.Escape, "Escape" }, { Key.Return, "Return" }, { Key.Space, "Space" }, { Key.Tab, "Tab" },
            { Key.Back, "Backspace" }, { Key.Delete, "Delete" }, { Key.Insert, "Insert" }, { Key.Home, "Home" }, { Key.End, "End" }, { Key.PageUp, "PageUp" }, { Key.PageDown, "PageDown" }, { Key.Left, "Left" },
            { Key.Right, "Right" }, { Key.Up, "Up" }, { Key.Down, "Down" }, { Key.LeftShift, "Shift" }, { Key.RightShift, "Shift" }, { Key.LeftCtrl, "Control" }, { Key.RightCtrl, "Control" }, { Key.LeftAlt, "Alt" }, { Key.RightAlt, "Alt" }, { Key.CapsLock, "CapsLock" }
        };

        static string NameOf(Key key)
        {
            string name;
            if (KeyNames.TryGetValue(key, out name)) return name;
            if (key >= Key.A && key <= Key.Z) return key.ToString();
            if (key >= Key.D0 && key <= Key.D9) return ((int)(key - Key.D0)).ToString();
            if (key >= Key.NumPad0 && key <= Key.NumPad9) return "Numpad" + (int)(key - Key.NumPad0);
            if (key >= Key.F1 && key <= Key.F12) return key.ToString();
            return null;
        }

        static string Friendly(string binding)
        {
            if (binding.Length == 0) return L.T("Not assigned");
            var words = new Dictionary<string, string> { { "LMB", L.T("LMB") }, { "RMB", L.T("RMB") }, { "MMB", L.T("Mouse wheel") }, { "Mouse4", L.T("Mouse 4") }, { "Mouse5", L.T("Mouse 5") }, { "Space", L.T("Space") }, { "Return", "Enter" }, { "Escape", "Esc" }, { "Control", "Ctrl" }, { "Up", "↑" }, { "Down", "↓" }, { "Left", "←" }, { "Right", "→" } };
            return string.Join(" " + L.T("or") + " ", binding.Split(',').Select(b => { string w; return words.TryGetValue(b.Trim(), out w) ? w : b.Trim().Replace("Numpad", "Num "); }));
        }

        Border KeyCard(Setting s, string value)
        {
            var b = new Button { Style = Look("Secondary"), Content = Friendly(value), Width = 220 };
            bool waiting = false;
            Action<string> take = delegate(string name)
            {
                waiting = false;
                if (name != null) { value = name; Save(s, value); }
                b.Content = Friendly(value);
            };
            b.Click += delegate { if (!waiting) { waiting = true; b.Content = L.T("Press a key…"); b.Focus(); } };
            b.PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                if (!waiting) return;
                e.Handled = true;
                take(NameOf(e.Key == Key.System ? e.SystemKey : e.Key));
            };
            b.PreviewMouseDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (!waiting) return;
                e.Handled = true;
                take(e.ChangedButton == MouseButton.Left ? "LMB" : e.ChangedButton == MouseButton.Right ? "RMB" : e.ChangedButton == MouseButton.Middle ? "MMB" : e.ChangedButton == MouseButton.XButton1 ? "Mouse4" : "Mouse5");
            };
            b.LostKeyboardFocus += delegate { if (waiting) take(null); };
            var back = Action(L.T("Default"), false, delegate { value = s.Default; Save(s, value); b.Content = Friendly(value); });
            back.Margin = new Thickness(10, 0, 0, 0);
            return Card(L.T(s.Title), L.T(s.About), Row(b, back));
        }
    }

    // The picture of the home page: a city at dusk, drawn from a fixed seed.
    public sealed class Skyline : FrameworkElement
    {
        protected override void OnRender(DrawingContext c)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 1 || h < 1) return;
            var sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(0x1B, 0x22, 0x2E), 0));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(0x5A, 0x3E, 0x3A), 0.42));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(0xD6, 0x83, 0x34), 0.72));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(0xF2, 0xB8, 0x62), 1));
            c.DrawRectangle(sky, null, new Rect(0, 0, w, h));
            var glow = new RadialGradientBrush(Color.FromArgb(200, 0xFF, 0xE0, 0xA0), Color.FromArgb(0, 0xFF, 0xC0, 0x60));
            c.DrawEllipse(glow, null, new Point(w * 0.74, h * 0.62), 230, 170);

            Layer(c, w, h, 11, 0.40, 0.30, 30, 62, Color.FromRgb(0x8A, 0x57, 0x3A), 0);
            Layer(c, w, h, 29, 0.55, 0.32, 38, 84, Color.FromRgb(0x46, 0x33, 0x32), 0.10);
            Layer(c, w, h, 47, 0.74, 0.26, 52, 120, Color.FromRgb(0x1C, 0x1A, 0x20), 0.22);

            var shade = new LinearGradientBrush(Color.FromArgb(0, 0x0E, 0x10, 0x13), Color.FromArgb(255, 0x0E, 0x10, 0x13), 90);
            c.DrawRectangle(shade, null, new Rect(0, h * 0.35, w, h * 0.65 + 1));
        }

        static void Layer(DrawingContext c, double w, double h, int seed, double ground, double height, int narrow, int wide, Color color, double lights)
        {
            var random = new Random(seed);
            var body = new SolidColorBrush(color); body.Freeze();
            var light = new SolidColorBrush(Color.FromArgb(190, 0xFF, 0xD0, 0x82)); light.Freeze();
            for (double x = -10; x < 2600; )
            {
                double bw = random.Next(narrow, wide), top = h * (ground - height * random.NextDouble());
                int crown = random.Next(5);
                if (x < w)
                {
                    c.DrawRectangle(body, null, new Rect(x, top, bw + 1, h - top));
                    if (crown == 0) { c.DrawRectangle(body, null, new Rect(x + bw * 0.25, top - 14, bw * 0.5, 15)); c.DrawRectangle(body, null, new Rect(x + bw * 0.5 - 1, top - 44, 2, 32)); }
                    if (crown == 1) c.DrawRectangle(body, null, new Rect(x + bw * 0.15, top - 8, bw * 0.3, 9));
                }
                for (double y = top + 10; y < h; y += 11)
                    for (double lx = x + 6; lx < x + bw - 7; lx += 9)
                        if (random.NextDouble() < lights && x < w) c.DrawRectangle(light, null, new Rect(lx, y, 3, 5));
                x += bw + random.Next(0, 5);
            }
        }
    }
}
