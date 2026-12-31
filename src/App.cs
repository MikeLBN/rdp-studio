// Start-up, Windows 11 look (colors, Mica, dark title bar) and small dialogs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Path = System.Windows.Shapes.Path;

[assembly: AssemblyTitle(RdpStudio.Program.Name)]
[assembly: AssemblyProduct(RdpStudio.Program.Name)]
[assembly: AssemblyDescription(RdpStudio.Program.Name)]
[assembly: AssemblyVersion(RdpStudio.Program.Version)]
[assembly: AssemblyFileVersion(RdpStudio.Program.Version)]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace RdpStudio
{
    public static class Program
    {
        public const string Name = "RDP Studio";
        public const string File_ = "RDPStudio";                    // .exe and .json; also in the NAME file for the build
        public const string Repo = "MikeLBN/rdp-studio";
        public const string Version = "0.0.0";
        public static MainWindow Main_;

        [STAThread]
        public static int Main(string[] args)
        {
            string first = args.Length > 0 ? args[0] : "";
            if (first == "--update") return Updater.Silent();
            if (first == "--allow-checks") return AllowChecks.Apply(args.Contains("--local-accounts"));
            if (first == "--helper") return Helper.Serve();
            if (first == "--stop-checks") return AllowChecks.Undo();
            if (!Single.First(args, args.Contains("--updated") ? 15000 : 0)) return 0;
            Updater.CleanUp();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { e.Handled = true; Dialogs.Tell(null, "Something went wrong", e.Exception.Message); ExitIfDone(); };
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.ThreadException += (s, e) => Dialogs.Tell(null, "Something went wrong", e.Exception.Message);
            Theme.Start(app);
            Store.Load();
            if (Store.Problem != null) Dialogs.Tell(null, "Your list of PCs couldn't be read", Store.Problem);
            app.Dispatcher.BeginInvoke(new Action(() => { Take(args); if (args.Contains("--updated")) Window().Toast("Updated to v" + Version); }));
            Single.Listen(a => app.Dispatcher.BeginInvoke(new Action(() => Take(a))));
            return app.Run();
        }

        /// <summary>The catalog. It can exist without being shown, when a shortcut only wants a connection.</summary>
        public static MainWindow Window()
        {
            if (Main_ == null)
            {
                Main_ = new MainWindow();
                Main_.Closed += (s, e) => { Main_ = null; ExitIfDone(); };
            }
            return Main_;
        }

        public static void ShowMain()
        {
            MainWindow w = Window();
            w.Show();
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Activate();
        }

        /// <summary>A command line, from this start or a later one.</summary>
        static void Take(string[] args)
        {
            Command c = Command.Parse(args);
            if (c.Name == "") ShowMain(); else Window().FromShortcut(c);
        }

        /// <summary>The program stays until the last remote PC is closed, even when the main window is gone.</summary>
        public static void ExitIfDone()
        {
            if ((Main_ == null || !Main_.IsVisible && !Main_.Busy) && SessionForm.Open.Count == 0 && EndedWindow.Open.Count == 0 && Application.Current != null) Application.Current.Shutdown();
        }
    }

    public static class Theme
    {
        public static bool Dark;
        public static bool? Force;                 // screenshots
        static ResourceDictionary res;
        static readonly List<Window> windows = new List<Window>();

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Margins m);
        [StructLayout(LayoutKind.Sequential)] struct Margins { public int L, R, T, B; }

        public static void Start(Application app)
        {
            res = app.Resources;
            Apply();
            res.MergedDictionaries.Add((ResourceDictionary)LoadXaml("theme.xaml"));
        }

        public static object LoadXaml(string name)
        {
            using (Stream s = typeof(Theme).Assembly.GetManifestResourceStream(name)) using (var r = new StreamReader(s)) return XamlReader.Parse(r.ReadToEnd());
        }

        static int Reg(string key, string name, int def)
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\" + key, name, null);
            return v is int ? (int)v : def;
        }
        const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        static int Build()
        {
            object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "0");
            int n;
            return int.TryParse(v as string, out n) ? n : 0;
        }

        static void Set(string key, Color c) { var b = new SolidColorBrush(c); b.Freeze(); res[key] = b; }
        static void Set(string key, string dark, string light) { Set(key, (Color)ColorConverter.ConvertFromString(Dark ? dark : light)); }

        static Color Mix(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }
        static double Light(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255; }

        public static void Apply()
        {
            Dark = Force ?? Reg(Personalize, "AppsUseLightTheme", 1) == 0;
            Set("Bg", "#202020", "#F3F3F3");
            Set("Layer", "#4C3A3A3A", "#90FFFFFF");
            Set("Card", "#0DFFFFFF", "#B3FFFFFF");
            Set("Popup", "#2C2C2C", "#FCFCFC");
            Set("Stroke", "#2EFFFFFF", "#17000000");
            Set("Control", "#0FFFFFFF", "#CCFFFFFF");
            Set("ControlStroke", "#1FFFFFFF", "#24000000");
            Set("Strong", "#9A9A9A", "#868686");
            Set("Hover", "#0FFFFFFF", "#0A000000");
            Set("Press", "#08FFFFFF", "#12000000");
            Set("Selected", "#17FFFFFF", "#0F000000");
            Set("Text", "#FFFFFF", "#1B1B1B");
            Set("Text2", "#C5C5C5", "#5D5D5D");
            Set("Text3", "#8F8F8F", "#767676");
            Set("Good", "#6CCB5F", "#0F7B0F");
            Set("Bad", "#FF99A4", "#C42B1C");
            Set("Busy", "#F5B94C", "#9D5D00");

            int abgr = Reg(@"Software\Microsoft\Windows\DWM", "AccentColor", unchecked((int)0xFFD47800));
            Color a = Color.FromRgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16));
            // enough contrast against the window, whatever accent was picked
            for (int i = 0; i < 12 && (Dark ? Light(a) < 0.55 : Light(a) > 0.45); i++) a = Mix(a, Dark ? Colors.White : Colors.Black, 0.12);
            Set("Accent", a);
            Set("OnAccent", Light(a) > 0.5 ? Colors.Black : Colors.White);
            foreach (Window w in windows) Frame(w);
        }

        /// <summary>Windows 11: Mica behind the whole window. Older, or transparency off: a plain color.</summary>
        public static void Attach(Window w)
        {
            w.SetResourceReference(Control.ForegroundProperty, "Text");
            w.SetResourceReference(Control.BackgroundProperty, "Bg");
            w.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            w.FontSize = 14;
            w.UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal);
            w.SourceInitialized += (s, e) =>
            {
                windows.Add(w);
                Frame(w);
                HwndSource.FromHwnd(new WindowInteropHelper(w).Handle).AddHook(Hook);
            };
            w.Closed += (s, e) => windows.Remove(w);
        }

        static bool pending;
        static IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            // WM_SETTINGCHANGE (light / dark), WM_DWMCOLORIZATIONCOLORCHANGED (accent)
            if ((msg == 0x1A && lp != IntPtr.Zero && Marshal.PtrToStringUni(lp) == "ImmersiveColorSet") || msg == 0x320)
                if (!pending)
                {
                    pending = true;
                    Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { pending = false; Apply(); }));
                }
            return IntPtr.Zero;
        }

        /// <summary>Dark or light title bar, also for the windows that show a remote PC.</summary>
        public static void TitleBar(IntPtr h)
        {
            int dark = Dark ? 1 : 0;
            DwmSetWindowAttribute(h, Build() >= 18985 ? 20 : 19, ref dark, 4);
        }

        static void Frame(Window w)
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            int build = Build();
            TitleBar(h);
            bool mica = false;
            if (build >= 22621 && !SystemParameters.HighContrast && Reg(Personalize, "EnableTransparency", 1) != 0)
            {
                int two = 2;
                mica = DwmSetWindowAttribute(h, 38, ref two, 4) == 0;
            }
            var m = mica ? new Margins { L = -1, R = -1, T = -1, B = -1 } : new Margins();
            if (build >= 22621) DwmExtendFrameIntoClientArea(h, ref m);
            HwndSource src = HwndSource.FromHwnd(h);
            Color bg = ((SolidColorBrush)res["Bg"]).Color;
            src.CompositionTarget.BackgroundColor = mica ? Colors.Transparent : bg;
            if (mica) w.Background = Brushes.Transparent; else w.SetResourceReference(Control.BackgroundProperty, "Bg");
            if (build >= 22000)
            {
                int c = mica ? unchecked((int)0xFFFFFFFF) : bg.R | bg.G << 8 | bg.B << 16;     // -1 = default
                DwmSetWindowAttribute(h, 35, ref c, 4);
            }
        }
    }

    public static class UI
    {
        public static T Res<T>(string key) { return (T)Application.Current.FindResource(key); }

        public static Path Icon(string name)
        {
            return new Path { Style = Res<Style>("Icon"), Data = Res<Geometry>(name) };
        }

        public static TextBlock Text(string s, double size = 14, string brush = "Text", bool bold = false)
        {
            var t = new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            if (bold) t.FontWeight = FontWeights.SemiBold;
            return t;
        }

        public static Button Button(string text, string style, Action click, string icon = null)
        {
            var b = new Button();
            if (style != null) b.Style = Res<Style>(style);
            if (icon == null) b.Content = text;
            else
            {
                var p = new StackPanel { Orientation = Orientation.Horizontal };
                p.Children.Add(Icon(icon));
                if (text != "") p.Children.Add(new TextBlock { Text = text, Margin = new Thickness(8, 0, 0, 0) });
                b.Content = p;
            }
            b.Click += (s, e) => click();
            return b;
        }

        public static MenuItem Item(string text, string icon, string keys, bool enabled, Action click)
        {
            var m = new MenuItem { Header = text, Icon = Icon(icon), InputGestureText = keys, IsEnabled = enabled };
            m.Click += (s, e) => click();
            return m;
        }

        public static BitmapFrame AppIcon()
        {
            using (Stream s = typeof(UI).Assembly.GetManifestResourceStream("app.ico"))
                return BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
    }

    public static class Dialogs
    {
        public static void Tell(Window owner, string title, string text) { Show(owner, title, text, null, null); }
        public static bool Ask(Window owner, string title, string text, string ok, bool danger) { return Show(owner, title, text, ok, danger ? "Danger" : "Primary"); }

        /// <summary>Asks for one line of text. check returns what's wrong with it, or null. Null when canceled.</summary>
        public static string Prompt(Window owner, string title, string hint, string ok, Func<string, string> check)
        {
            TextBox box;
            Window w = CreatePrompt(owner, title, hint, ok, check, out box);
            return w.ShowDialog() == true ? box.Text.Trim() : null;
        }

        public static Window CreatePrompt(Window owner, string title, string hint, string ok, Func<string, string> check, out TextBox input)
        {
            Window w = null;
            var box = new TextBox { Tag = hint, Margin = new Thickness(0, 14, 0, 0) };
            TextBlock wrong = UI.Text("", 12, "Bad");
            wrong.Margin = new Thickness(0, 6, 0, 14);
            w = Create(owner, title, "", ok, "Primary", () => { wrong.Text = check(box.Text.Trim()) ?? ""; if (wrong.Text == "") w.DialogResult = true; }, box, wrong);
            box.TextChanged += (s, e) => wrong.Text = "";
            w.Loaded += (s, e) => box.Focus();
            input = box;
            return w;
        }

        static bool Show(Window owner, string title, string text, string ok, string style)
        {
            Window w = Create(owner, title, text, ok, style);
            return w.ShowDialog() == true;
        }

        public static Window Create(Window owner, string title, string text, string ok, string style, Action accept = null, params UIElement[] extra)
        {
            var w = new Window { Title = Program.Name, Width = 440, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = owner == null,
                WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner, Owner = owner, Icon = UI.AppIcon() };
            Theme.Attach(w);
            var p = new StackPanel { Margin = new Thickness(24, 16, 24, 20) };
            p.Children.Add(UI.Text(title, 20, "Text", true));
            TextBlock t = UI.Text(text);
            t.Margin = new Thickness(0, 10, 0, 22);
            if (text != "") p.Children.Add(t);
            foreach (UIElement x in extra) p.Children.Add(x);
            var g = new UniformGrid { Rows = 1 };
            if (ok != null)
            {
                Button b = UI.Button(ok, style, accept ?? (() => w.DialogResult = true));
                b.IsDefault = true; b.Margin = new Thickness(0, 0, 4, 0);
                g.Children.Add(b);
            }
            Button c = UI.Button(ok == null ? "OK" : "Cancel", ok == null ? "Primary" : null, () => w.Close());
            c.IsCancel = true; c.IsDefault = ok == null; c.Margin = new Thickness(4, 0, 0, 0);
            g.Children.Add(c);
            p.Children.Add(g);
            w.Content = new Border { Child = p };
            return w;
        }
    }
}
