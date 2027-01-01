// The windows around the catalog: a connection's options, a category, the question about who is signed in, and this PC.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace RdpStudio
{
    /// <summary>A drop-down entry: what you see, what is stored.</summary>
    public class Choice
    {
        public string Text, Value;
        public override string ToString() { return Text; }

        public static ComboBox Box(string value, Action<string> changed, params string[] valueText)
        {
            var c = new ComboBox { MinWidth = 190 };
            for (int i = 0; i < valueText.Length; i += 2) c.Items.Add(new Choice { Value = valueText[i], Text = valueText[i + 1] });
            c.SelectedItem = c.Items.Cast<Choice>().FirstOrDefault(x => x.Value == value) ?? c.Items[0];
            c.SelectionChanged += (s, e) => { if (c.SelectedItem != null) changed(((Choice)c.SelectedItem).Value); };
            return c;
        }

        /// <summary>A drop-down you can also type in.</summary>
        public static ComboBox Free(string text, IEnumerable<string> items, Action<string> changed)
        {
            var c = new ComboBox { IsEditable = true, MinWidth = 190, IsTextSearchEnabled = false, StaysOpenOnEdit = true };
            foreach (string i in items) c.Items.Add(i);
            c.Text = text;
            c.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((s, e) => changed(c.Text)));
            return c;
        }
    }

    /// <summary>Cards and rows, shared by the windows below.</summary>
    public static class Cards
    {
        public static Border Card(params UIElement[] rows)
        {
            var p = new StackPanel();
            foreach (UIElement r in rows)
            {
                if (p.Children.Count > 0) { var line = new Border { Height = 1, Margin = new Thickness(-16, 4, -16, 4) }; line.SetResourceReference(Border.BackgroundProperty, "ControlStroke"); p.Children.Add(line); }
                p.Children.Add(r);
            }
            var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16, 6, 16, 6), Child = p };
            b.SetResourceReference(Border.BackgroundProperty, "Card");
            b.SetResourceReference(Border.BorderBrushProperty, "ControlStroke");
            return b;
        }

        public static DockPanel Row(string label, string hint, FrameworkElement control, string badge = null)
        {
            var p = new DockPanel { Margin = new Thickness(0, 6, 0, 6), MinHeight = 32 };
            control.VerticalAlignment = VerticalAlignment.Center;
            control.Margin = new Thickness(16, 0, 0, 0);
            DockPanel.SetDock(control, Dock.Right);
            p.Children.Add(control);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock title = UI.Text(label);
            if (badge != null)
            {
                var tag = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = UI.Text(badge, 11, "Accent"), ToolTip = "Windows' own Remote Desktop window doesn't show this one" };
                tag.SetResourceReference(Border.BackgroundProperty, "Selected");
                title.Inlines.Add(new System.Windows.Documents.InlineUIContainer(tag) { BaselineAlignment = BaselineAlignment.Center });
            }
            t.Children.Add(title);
            if (!string.IsNullOrEmpty(hint)) { TextBlock h = UI.Text(hint, 12, "Text2"); h.Margin = new Thickness(0, 1, 0, 0); t.Children.Add(h); }
            p.Children.Add(t);
            return p;
        }

        public static CheckBox Switch(string label, bool on, Action<bool> changed)
        {
            var c = new CheckBox { Style = UI.Res<Style>("Switch"), IsChecked = on };
            System.Windows.Automation.AutomationProperties.SetName(c, label);
            c.Click += (s, e) => changed(c.IsChecked == true);
            return c;
        }

        public static Border Foot(UIElement left, params Button[] buttons)
        {
            var foot = new DockPanel { Margin = new Thickness(24, 14, 24, 18) };
            foreach (Button b in buttons.Reverse()) { b.MinWidth = 100; b.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(b, Dock.Right); foot.Children.Add(b); }
            foot.Children.Add(left ?? new Border());
            var rule = new Border { Child = foot, BorderThickness = new Thickness(0, 1, 0, 0) };
            rule.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            DockPanel.SetDock(rule, Dock.Bottom);
            return rule;
        }
    }

    public class EditorWindow : Window
    {
        const string General = "Connection details";
        const string Kept = "\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022";

        readonly Pc real, pc;
        readonly ListBox index = new ListBox { Margin = new Thickness(4, 8, 4, 8), Width = 200 };
        readonly StackPanel body = new StackPanel { Margin = new Thickness(24, 14, 24, 24) };
        readonly ScrollViewer scroll;
        readonly TextBox find = new TextBox { Tag = "Find an option", Margin = new Thickness(24, 14, 24, 0) };
        readonly TextBlock error = UI.Text("", 12, "Bad");
        readonly PasswordBox password = new PasswordBox { MinWidth = 260 };
        bool passwordTouched;

        public EditorWindow(Window owner, Pc edit, bool isNew)
        {
            real = edit; pc = edit.Copy();
            Owner = owner;
            Title = pc.IsDefaults ? "Defaults for every PC" : isNew ? "New connection" : "Edit " + pc.Title;
            Icon = UI.AppIcon();
            Width = Math.Min(860, SystemParameters.WorkArea.Width - 20); Height = Math.Min(720, SystemParameters.WorkArea.Height - 20); MinWidth = 680; MinHeight = 420;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Theme.Attach(this);

            Dots();
            password.PasswordChanged += (s, e) => passwordTouched = true;
            password.GotKeyboardFocus += (s, e) => { if (!passwordTouched) { password.Clear(); passwordTouched = false; } };
            password.LostKeyboardFocus += (s, e) => { if (!passwordTouched) Dots(); };
            passwordTouched = false;

            string[] icons = { "iPc", "iPersonClock", "iDisplay", "iDevices", "iSpeed", "iShield", "iConnect" };
            string[] pages = new[] { General }.Concat(Options.Pages).ToArray();
            for (int i = pc.IsDefaults ? 1 : 0; i < pages.Length; i++)
            {
                var face = new StackPanel { Orientation = Orientation.Horizontal, Height = 36 };
                face.Children.Add(UI.Icon(icons[i]));
                TextBlock t = UI.Text(pages[i]); t.Margin = new Thickness(12, 0, 0, 0);
                face.Children.Add(t);
                index.Items.Add(new ListBoxItem { Content = face, Tag = pages[i] });
            }
            index.SelectionChanged += (s, e) => { if (index.SelectedItem != null) { find.Clear(); Fill(); } };
            find.TextChanged += (s, e) => { if (find.Text.Trim() != "") index.SelectedIndex = -1; else if (index.SelectedIndex < 0) index.SelectedIndex = 0; Fill(); };

            Button save = UI.Button("Save", "Primary", Save), cancel = UI.Button("Cancel", null, Close);
            save.IsDefault = true; cancel.IsCancel = true;
            scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            var right = new DockPanel();
            DockPanel.SetDock(find, Dock.Top); right.Children.Add(find); right.Children.Add(scroll);
            var layer = new Border { Child = right, BorderThickness = new Thickness(1, 1, 0, 0), CornerRadius = new CornerRadius(8, 0, 0, 0) };
            layer.SetResourceReference(Border.BackgroundProperty, "Layer"); layer.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            var root = new DockPanel();
            DockPanel.SetDock(index, Dock.Left);
            root.Children.Add(Cards.Foot(error, save, cancel)); root.Children.Add(index); root.Children.Add(layer);
            Content = root;
            index.SelectedIndex = 0;
        }

        public void Page(string name) { index.SelectedItem = index.Items.Cast<ListBoxItem>().First(i => (string)i.Tag == name); }

        void Fill()
        {
            if (scroll == null) return;
            body.Children.Clear();
            scroll.ScrollToTop();
            string word = find.Text.Trim();
            if (word != "")
            {
                bool any = false;
                foreach (string p in Options.Pages)
                {
                    UIElement[] rows = Options.All.Where(o => o.Page == p && o.Matches(word)).Select(o => Row(o)).ToArray();
                    if (rows.Length == 0) continue;
                    any = true; Head(p); body.Children.Add(Cards.Card(rows));
                }
                if (!any) { TextBlock t = UI.Text("No option matches \"" + word + "\".", 14, "Text2"); t.Margin = new Thickness(0, 14, 0, 0); body.Children.Add(t); }
                return;
            }
            string page = (string)((ListBoxItem)index.SelectedItem).Tag;
            Head(page);
            if (page == General) { Details(); return; }
            if (page == Options.Check) Note(pc.User != "" ? "This connection has a user name, so it only looks at " + pc.User + ". Anyone else there is left to Windows." : "Asks the other PC who is signed in before it connects, so nobody is interrupted by accident. Windows Server lets several people work at once, so there it just connects. A connection with a user name only looks at that user.");
            body.Children.Add(Cards.Card(Options.All.Where(o => o.Page == page).Select(o => Row(o)).ToArray()));
        }

        void Head(string s) { TextBlock t = UI.Text(s, 20, "Text", true); t.Margin = new Thickness(0, 6, 0, 12); body.Children.Add(t); }
        void Note(string s) { TextBlock t = UI.Text(s, 12, "Text2"); t.Margin = new Thickness(0, -6, 0, 12); body.Children.Add(t); }

        /// <summary>The password saved for this PC and this user. A user name that only got its PC's name in front keeps it.</summary>
        Login Saved()
        {
            return Logins.Find(pc) ?? (pc.User != "" && pc.Address.Equals(real.Address, StringComparison.OrdinalIgnoreCase) && Logins.Match(pc.User, real.User) ? Logins.Find(real) : null);
        }

        void Dots() { password.Password = !pc.IsDefaults && Saved() != null ? Kept : ""; passwordTouched = false; }

        void Details()
        {
            var address = new TextBox { Text = pc.Address, Tag = "Name or IP address", MinWidth = 260 };
            address.TextChanged += (s, e) => { pc.Address = address.Text.Trim(); error.Text = ""; if (!passwordTouched) Dots(); };
            var name = new TextBox { Text = pc.Name, Tag = "Optional", MinWidth = 260 };
            name.TextChanged += (s, e) => pc.Name = name.Text.Trim();
            var user = new TextBox { Text = pc.User, Tag = "Windows asks when empty", MinWidth = 260 };
            user.TextChanged += (s, e) => { pc.User = user.Text.Trim(); if (!passwordTouched) Dots(); };
            var cats = new List<string> { "", "None" };
            foreach (Category c in Store.Categories) { cats.Add(c.Id); cats.Add(c.Name); }
            body.Children.Add(Cards.Card(
                Cards.Row("PC", "Add :port if it isn't the usual 3389.", address),
                Cards.Row("Name", "What the tile says.", name),
                Cards.Row("Category", "", Choice.Box(pc.Category, v => pc.Category = v, cats.ToArray()))));
            var tail = Choice.Free(pc.Tail, new string[0], v => { pc.Tail = v.Trim().Split(' ').Last(); error.Text = ""; });
            tail.MinWidth = 260;
            Task.Run(() => Tailscale.Pcs()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { foreach (string n in t.Result) tail.Items.Add(n); })));
            var rule = new Border();
            Action rules = () => rule.Child = pc.Routes == null ? null : new RuleBox(pc.Routes, () => error.Text = "");
            var which = new StackPanel();
            which.Children.Add(Cards.Row("Which address", "", Choice.Box(pc.Routes == null ? "" : "own", v => { pc.Routes = v == "" ? null : pc.Routes ?? Route.Default(); rules(); }, "", "Like its category", "own", "Its own rule")));
            which.Children.Add(rule);
            body.Children.Add(new Border { Height = 12 });
            body.Children.Add(Cards.Card(
                Cards.Row("Tailscale address", "The same PC on your tailnet. Optional.", tail),
                which));
            rules();
            var gap = new Border { Height = 12 };
            body.Children.Add(gap);
            password.IsEnabled = true;
            var old = password.Parent as DockPanel;
            if (old != null) old.Children.Remove(password);
            body.Children.Add(Cards.Card(
                Cards.Row("User name", "Also PC\\user, or name@example.com for a Microsoft account.", user),
                Cards.Row("Password", "For this user on this PC. Kept in Windows Credential Manager, not in this program's file. Leave it empty and Windows asks.", password)));
            Loaded += (s, e) => { if (address.Text == "") address.Focus(); };
        }

        FrameworkElement Row(Opt o)
        {
            FrameworkElement c;
            string v = pc[o.Key];
            Button undo = null;
            Action changed = () => { if (undo != null) undo.Visibility = pc.Set.ContainsKey(o.Key) ? Visibility.Visible : Visibility.Collapsed; };
            Action<string> set = x => { pc[o.Key] = x; changed(); };
            switch (o.Kind)
            {
                case Kind.Switch: c = Cards.Switch(o.Title, v == "1", on => set(on ? "1" : "0")); break;
                case Kind.Inverted: c = Cards.Switch(o.Title, v == "0", on => set(on ? "0" : "1")); break;
                case Kind.Choice: c = Choice.Box(v, set, o.Choices); c.MinWidth = 240; break;
                case Kind.Number:
                    var n = new TextBox { Text = v, Width = 64 };
                    n.TextChanged += (s, e) => { if (o.Clean(n.Text) != null) set(n.Text); };
                    n.LostKeyboardFocus += (s, e) => n.Text = pc[o.Key];
                    var np = new StackPanel { Orientation = Orientation.Horizontal };
                    TextBlock unit = UI.Text(o.Unit, 14, "Text2"); unit.Margin = new Thickness(8, 0, 0, 0);
                    np.Children.Add(n); np.Children.Add(unit); c = np; break;
                case Kind.Drives: c = Drives(v, set); break;
                default:
                    var t = new TextBox { Text = v, Tag = o.Hint, MinWidth = 240, MaxWidth = 320 };
                    t.TextChanged += (s, e) => set(t.Text);
                    c = t;
                    if (o.Key == "selectedmonitors")
                    {
                        var p = new StackPanel { Orientation = Orientation.Horizontal };
                        t.MinWidth = 90;
                        Button b = UI.Button("Show numbers", null, () => Process.Start(new ProcessStartInfo("mstsc.exe", "/l") { UseShellExecute = false }).Dispose());
                        b.Margin = new Thickness(8, 0, 0, 0);
                        p.Children.Add(t); p.Children.Add(b); c = p;
                    }
                    break;
            }
            System.Windows.Automation.AutomationProperties.SetName(c, o.Title);
            var both = new StackPanel { Orientation = Orientation.Horizontal };
            undo = UI.Button("", "Ghost", () => { pc.Set.Remove(o.Key); double y = scroll.VerticalOffset; Fill(); scroll.ScrollToVerticalOffset(y); }, "iUndo");
            undo.ToolTip = pc.IsDefaults ? "Back to how it was at first" : "Back to the default";
            undo.Margin = new Thickness(0, 0, 4, 0);
            both.Children.Add(undo); both.Children.Add(c);
            changed();
            FrameworkElement row = Cards.Row(o.Title, o.Sub, both, o.Hidden && o.Page != Options.Check ? "Hidden in Windows" : null);
            return row;
        }

        static FrameworkElement Drives(string v, Action<string> set)
        {
            var on = new HashSet<string>(v.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim().TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            var w = new WrapPanel { MaxWidth = 330, HorizontalAlignment = HorizontalAlignment.Right };
            var names = new List<string> { "*" };
            names.AddRange(DriveInfo.GetDrives().Select(d => d.Name.TrimEnd('\\')));
            names.AddRange(on.Where(x => x != "*" && !x.Equals("DynamicDrives", StringComparison.OrdinalIgnoreCase) && !names.Contains(x, StringComparer.OrdinalIgnoreCase)));
            names.Add("DynamicDrives");
            foreach (string d in names)
            {
                string drive = d;
                var b = new ToggleButton { Style = UI.Res<Style>("Chip"), Content = d == "*" ? "All" : d == "DynamicDrives" ? "Plugged in later" : d, IsChecked = on.Contains(d) };
                b.Click += (s, e) =>
                {
                    if (b.IsChecked == true) on.Add(drive); else on.Remove(drive);
                    set(string.Join(";", on.OrderBy(x => x).Select(x => x == "*" || x == "DynamicDrives" ? x : x + "\\")));
                };
                w.Children.Add(b);
            }
            return w;
        }

        void Save()
        {
            if (!pc.IsDefaults)
            {
                if (pc.Address == "") { Page(General); error.Text = "Type the PC's name or address."; return; }
                if (Uri.CheckHostName(pc.Host) == UriHostNameType.Unknown) { Page(General); error.Text = "\"" + pc.Address + "\" isn't a PC's name or address."; return; }
                if (pc.Tail != "" && Uri.CheckHostName(Pc.HostOf(pc.Tail)) == UriHostNameType.Unknown) { Page(General); error.Text = "\"" + pc.Tail + "\" isn't an address."; return; }
                if (pc.Routes != null && !RuleBox.Clean(pc.Routes)) { Page(General); error.Text = "Pick an address for the rule."; return; }
                string size = pc["app:size"]; int w, h;
                if (size != "" && !RdpFile.Size(size, out w, out h)) { Page(Options.Display); error.Text = "Type the window size like 1600x900."; return; }
                if (passwordTouched && password.Password != "" && pc.User == "") { Page(General); error.Text = "A saved password needs a user name."; return; }
                Login login = Saved();
                if (passwordTouched && password.Password != "") Logins.Save(pc, password.Password);
                else if (passwordTouched) Logins.Delete(pc);
                else if (login != null && Logins.For(pc) == null) Logins.Save(pc, login.Password);
            }
            Pc before = real.Copy();
            real.Take(pc);
            if (!pc.IsDefaults && before.Address != "" && !(before.Address + "|" + before.User).Equals(pc.Address + "|" + pc.User, StringComparison.OrdinalIgnoreCase)) Logins.Drop(before, false);
            if (Owner != null) DialogResult = true; else Close();
        }
    }

    /// <summary>A rule for the address: line by line which network means which address, and what happens otherwise.</summary>
    public class RuleBox : StackPanel
    {
        readonly List<Route> rule;
        readonly Action changed;

        public RuleBox(List<Route> rule, Action changed) { this.rule = rule; this.changed = changed; Show(); }

        /// <summary>Drops empty lines. False: no address is left.</summary>
        public static bool Clean(List<Route> rule)
        {
            for (int i = rule.Count - 2; i >= 0; i--) if (rule[i].On.Trim(' ', ',') == "") rule.RemoveAt(i);
            return rule.Any(r => r.Use != "");
        }

        void Show()
        {
            Children.Clear();
            if (rule.Count == 0 || rule[rule.Count - 1].On != "") rule.Add(new Route { Use = "" });          // the last line is always "otherwise"
            IEnumerable<string> names = Net.Now.Networks.Concat(Net.Known(3)).Concat(Net.Now.Adapters).Distinct(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rule.Count - 1; i++)
            {
                Route r = rule[i];
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                ComboBox on = Choice.Free(r.On, names, v => { r.On = v.Trim(); changed(); }), use = Choice.Box(r.Use, v => { r.Use = v; changed(); }, Route.Usual, "PC address", Route.Tail, "Tailscale address");
                on.MinWidth = on.MaxWidth = 170; use.MinWidth = 160; use.Margin = new Thickness(8, 0, 4, 0);
                System.Windows.Automation.AutomationProperties.SetName(on, "Network or adapter"); System.Windows.Automation.AutomationProperties.SetName(use, "Address");
                Button x = UI.Button("", "Ghost", () => { rule.Remove(r); Show(); changed(); }, "iTrash"); x.ToolTip = "Remove";
                line.Children.Add(on); line.Children.Add(use); line.Children.Add(x);
                Children.Add(Cards.Row(i == 0 ? "On" : "Or on", i == 0 ? "Wi-Fi, network or adapter" : "", line));
            }
            Route rest = rule[rule.Count - 1];
            ComboBox last = Choice.Box(rest.Use, v => { rest.Use = v; changed(); }, Route.Usual, "PC address", Route.Tail, "Tailscale address", "", "Nothing, gray it out");
            last.MinWidth = 160;
            Children.Add(Cards.Row("Otherwise", "", last));
            Button add = UI.Button("Add a network", "Ghost", () => { rule.Insert(rule.Count - 1, new Route()); Show(); changed(); }, "iPlus");
            add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(8, 0, 0, 8);
            Children.Add(add);
        }
    }

    public class CategoryWindow : Window
    {
        public Category Result;

        public CategoryWindow(Window owner, Category c)
        {
            Result = c ?? new Category();
            string when = Result.When, what = Result.What, icon = Result.Icon;
            List<Route> routes = Result.Routes.Count > 0 ? Route.Copy(Result.Routes) : Route.Default();
            Owner = owner;
            Title = c == null ? "New category" : "Edit category";
            Icon = UI.AppIcon(); Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            Theme.Attach(this);
            var body = new StackPanel { Margin = new Thickness(24, 14, 24, 18) };
            TextBlock head = UI.Text(Title, 20, "Text", true), now = UI.Text("", 12, "Text2"), error = UI.Text("", 12, "Bad");
            head.Margin = new Thickness(0, 0, 0, 12); now.Margin = new Thickness(0, 10, 0, 0);
            var name = new TextBox { Text = Result.Name, Tag = "LAN, Work, Tailscale…", MinWidth = 260 };
            var icons = new ListBox { Width = 326, ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel))) };
            ScrollViewer.SetVerticalScrollBarVisibility(icons, ScrollBarVisibility.Disabled);
            foreach (string i in Category.Icons)
            {
                string label = i == "Pc" ? "PC" : i == "Connect" ? "Plug" : i;
                var item = new ListBoxItem { Tag = i, ToolTip = label, Padding = new Thickness(10), Margin = new Thickness(2), Content = new System.Windows.Shapes.Path { Style = UI.Res<Style>("Icon"), Data = UI.Res<System.Windows.Media.Geometry>("i" + i) } };
                System.Windows.Automation.AutomationProperties.SetName(item, label);
                icons.Items.Add(item);
            }
            bool auto = false;          // the icon follows Available when until one is picked
            icons.SelectionChanged += (s, e) => { if (!auto && icons.SelectedItem != null) icon = (string)((ListBoxItem)icons.SelectedItem).Tag; };
            var slot = new Border();
            Action show = null;
            show = () =>
            {
                auto = true; icons.SelectedIndex = Array.IndexOf(Category.Icons, Category.IconFor(icon, when)); auto = false;
                bool network = when == Category.Network, adapter = when == Category.Adapter, rule = when == Category.Rule;
                slot.Visibility = network || adapter || rule ? Visibility.Visible : Visibility.Collapsed;
                Action state = () =>
                {
                    string why;
                    bool ok = new Category { When = when, What = what, Routes = routes }.Available(Net.Now, out why);
                    now.Text = when == Category.Always ? "" : (network || adapter) && what.Trim() == "" ? (network ? "Connected now: " + (Net.Now.Networks.Count == 0 ? "nothing" : string.Join(", ", Net.Now.Networks)) : "")
                        : "Right now: " + why + (ok ? ", so it's available." : ", so it's grayed out.");
                };
                if (rule) slot.Child = new RuleBox(routes, () => { error.Text = ""; state(); });
                if (network || adapter)
                {
                    IEnumerable<string> names = network ? Net.Now.Networks.Concat(Net.Known(3)).Distinct(StringComparer.OrdinalIgnoreCase)
                        : System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Where(i => i.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback).Select(i => i.Name);
                    ComboBox box = Choice.Free(what, names, v => { what = v; error.Text = ""; state(); });
                    box.MinWidth = 260;
                    slot.Child = Cards.Row(network ? "Network" : "Adapter", network ? "Wi-Fi or cable, by the name Windows shows for it. Several: separate them with commas." : "By the name in Windows' network settings.", box);
                }
                state();
            };
            ComboBox kind = Choice.Box(when, v => { if (v != when) what = ""; when = v; show(); }, Category.Always, "Always", Category.Network, "Connected to a network", Category.Tailscale, "Connected to Tailscale", Category.Adapter, "Connected to another VPN or adapter", Category.Rule, "A rule picks the address");
            kind.MinWidth = 260;
            var rows = new StackPanel();
            rows.Children.Add(Cards.Row("Name", "", name)); rows.Children.Add(Cards.Row("Icon", "", icons)); rows.Children.Add(Cards.Row("Available when", "Otherwise its connections are grayed out.", kind)); rows.Children.Add(slot);
            body.Children.Add(head); body.Children.Add(Cards.Card(rows)); body.Children.Add(now);
            Button save = UI.Button("Save", "Primary", () =>
            {
                string n = name.Text.Trim();
                if (n == "") { error.Text = "Give the category a name."; return; }
                if (Store.Categories.Any(x => x != c && x.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase))) { error.Text = "There is already a category called " + n + "."; return; }
                if ((when == Category.Network || when == Category.Adapter) && what.Trim(' ', ',') == "") { error.Text = "Pick or type the " + (when == Category.Network ? "network" : "adapter") + "."; return; }
                if (when == Category.Rule && !RuleBox.Clean(routes)) { error.Text = "Pick an address for the rule."; return; }
                Result.Name = n; Result.When = when; Result.What = what.Trim(); Result.Icon = icon; Result.Routes = when == Category.Rule ? routes : new List<Route>();
                DialogResult = true;
            }), cancel = UI.Button("Cancel", null, Close);
            save.IsDefault = true; cancel.IsCancel = true;
            var root = new DockPanel();
            root.Children.Add(Cards.Foot(error, save, cancel)); root.Children.Add(body);
            Content = root;
            show();
            Loaded += (s, e) => name.Focus();
        }
    }

    /// <summary>Someone is using the PC: who, for how long not, and what to do.</summary>
    public class RoomWindow : Window
    {
        public string Room;
        public bool Accepted;

        public RoomWindow(Window owner, Pc pc, List<Person> who, bool own, string room)
        {
            Room = room;
            Owner = owner;
            Title = Program.Name;
            Icon = UI.AppIcon(); Width = 500; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = owner == null;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            Theme.Attach(this);
            Person p = who[0];
            var body = new StackPanel { Margin = new Thickness(24, 16, 24, 18) };
            body.Children.Add(UI.Text(own ? "You're already signed in to " + pc.Title : p.User + " is signed in to " + pc.Title, 20, "Text", true));
            string s1 = Say.State(p);
            s1 = char.ToUpper(s1[0]) + s1.Substring(1) + (p.Idle == null ? ". Windows doesn't say when it was last used" : "") + (p.Since == null ? "." : ". Signed in since " + p.Since.Value.ToString("ddd, MMM d, HH:mm", System.Globalization.CultureInfo.GetCultureInfo("en-US")) + ".");
            if (who.Count > 1) s1 += " " + (who.Count - 1) + " more signed in.";
            TextBlock t = UI.Text(s1, 14, "Text2");
            t.Margin = new Thickness(0, 8, 0, 14);
            body.Children.Add(t);
            Button go = UI.Button("Connect", "Primary", () => { Accepted = true; Close(); }), cancel = UI.Button("Cancel", null, Close);
            if (!own)
            {
                var list = new ListBox { Margin = new Thickness(-4, 0, -4, 0) };
                string[] v = { "disconnect", "Disconnect " + p.User, "Their programs stay open and wait for them.",
                    "windows", "Let Windows ask " + p.User, "They have 30 seconds to say no. No answer means yes.",
                    "signout", "Sign " + p.User + " out", "Closes their programs. Unsaved work is lost." };
                for (int i = 0; i < v.Length; i += 3)
                {
                    var sp = new StackPanel { Margin = new Thickness(0, 9, 0, 10) };
                    sp.Children.Add(UI.Text(v[i + 1])); sp.Children.Add(UI.Text(v[i + 2], 12, v[i] == "signout" ? "Bad" : "Text2"));
                    list.Items.Add(new ListBoxItem { Content = sp, Tag = v[i] });
                }
                list.SelectionChanged += (s, e) => { Room = (string)((ListBoxItem)list.SelectedItem).Tag; go.Style = UI.Res<Style>(Room == "signout" ? "Danger" : "Primary"); go.Content = Room == "disconnect" ? "Disconnect and connect" : Room == "signout" ? "Sign out and connect" : "Connect"; };
                list.SelectedItem = list.Items.Cast<ListBoxItem>().First(i => (string)i.Tag == room);
                body.Children.Add(list);
            }
            else body.Children.Add(UI.Text("Connecting moves that session here, with everything that is open. The screen there locks."));
            go.IsDefault = true; cancel.IsCancel = true;
            var root = new DockPanel();
            root.Children.Add(Cards.Foot(null, go, cancel)); root.Children.Add(body);
            Content = root;
        }
    }

    /// <summary>A shortcut that connects to one PC.</summary>
    /// <summary>Takes the place of a session that ended by itself, with a way back.</summary>
    public class EndedWindow : Window
    {
        public static readonly Dictionary<string, EndedWindow> Open = new Dictionary<string, EndedWindow>();
        public static void Drop(string id) { EndedWindow w; if (Open.TryGetValue(id, out w)) w.Close(); }

        public readonly Button Again;

        public EndedWindow(Pc pc, bool signedOut, string why, System.Drawing.Rectangle place, WindowState state)
        {
            Drop(pc.Id); Open[pc.Id] = this;
            Title = Store.Label(pc) + " - " + Program.Name; Icon = UI.AppIcon(); MinWidth = 380; MinHeight = 240; Width = 700; Height = 450;
            Theme.Attach(this);
            SourceInitialized += (s, e) => { if (place.Width > 0) SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, IntPtr.Zero, place.X, place.Y, place.Width, place.Height, 0x14); };
            WindowState = state;
            var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 460, Margin = new Thickness(24) };
            TextBlock head = UI.Text((signedOut ? "Signed out of " : "Disconnected from ") + pc.Title, 20, "Text", true), text = UI.Text(why, 14, "Text2");
            head.TextAlignment = text.TextAlignment = TextAlignment.Center; text.Margin = new Thickness(0, 6, 0, 20);
            Again = UI.Button("Reconnect", "Primary", () => { });
            Again.Click += async (s, e) =>
            {
                // the same way as its tile
                Pc now = Store.Pcs.FirstOrDefault(p => p.Id == pc.Id);
                if (now == null) { text.Text = "This connection was deleted."; Again.IsEnabled = false; return; }
                Way w = Way.Of(now);
                if (!w.Ok) { text.Text = w.Why + "."; return; }
                Again.IsEnabled = false;
                await Program.Window().Connect(now);
                Again.IsEnabled = true;             // it didn't work out: the button is still there
            };
            Button close = UI.Button("Close", null, Close);
            Again.IsDefault = true; close.IsCancel = true; Again.MinWidth = close.MinWidth = 120; close.Margin = new Thickness(8, 0, 0, 0);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(Again); row.Children.Add(close);
            body.Children.Add(head); body.Children.Add(text); body.Children.Add(row);
            Content = body;
            Closed += (s, e) => { if (Open.ContainsKey(pc.Id) && Open[pc.Id] == this) Open.Remove(pc.Id); Program.ExitIfDone(); };
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int flags);
    }

    public class ShortcutWindow : Window
    {
        public ShortcutWindow(Window owner, Pc pc)
        {
            Owner = owner;
            Title = "Create a shortcut";
            Icon = UI.AppIcon(); Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            Theme.Attach(this);
            bool force = false; string where = "desktop", kind = "", on = Net.Now.Networks.FirstOrDefault() ?? "";
            Func<string> via = () => kind != "-lan=" ? kind : on.Trim(' ', ',', '"') == "" ? "-lan" : "-lan=\"" + on.Trim(' ', ',', '"') + "\"";
            string room = pc["app:room"];
            var name = new TextBox { Text = pc.Title, MinWidth = 260 };
            var command = new TextBox { IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 13 };
            TextBlock error = UI.Text("", 12, "Bad");
            Action show = () => { command.Text = Program.File_ + ".exe " + Command.For(pc, Store.Pcs, force, via()); };
            name.TextChanged += (s, e) => error.Text = "";
            var body = new StackPanel { Margin = new Thickness(24, 14, 24, 20) };
            TextBlock head = UI.Text("Shortcut to " + pc.Title, 20, "Text", true); head.Margin = new Thickness(0, 0, 0, 12);
            body.Children.Add(head);
            var address = new StackPanel();
            if (pc.Tail != "")
            {
                ComboBox net = Choice.Free(on, Net.Now.Networks.Concat(Net.Known(3)).Concat(Net.Now.Adapters).Distinct(StringComparer.OrdinalIgnoreCase), v => { on = v; show(); });
                net.MinWidth = 260;
                DockPanel pick = Cards.Row("PC address on", "Wi-Fi, network or adapter", net); pick.Visibility = Visibility.Collapsed;
                address.Children.Add(Cards.Row("Address", "", Choice.Box("", v => { kind = v; pick.Visibility = v == "-lan=" ? Visibility.Visible : Visibility.Collapsed; show(); },
                    "", "Like the connection", "-lan=", "By network, else Tailscale", "-lan", "Always the PC address", "-tailscale", "Always Tailscale")));
                address.Children.Add(pick);
            }
            body.Children.Add(Cards.Card(new UIElement[] {
                Cards.Row("Name", "", name),
                address,
                Cards.Row("Put it", "", Choice.Box(where, v => where = v, "desktop", "On the desktop", "start", "In the Start menu", "choose", "Somewhere else…")),
                Cards.Row("Connect without asking", pc.User != "" ? "Skips every question. Anyone else there is left to Windows." : "Whoever is using it is " + (room == "signout" ? "signed out, and unsaved work is lost." : room == "windows" ? "asked by Windows, with 30 seconds to say no." : "disconnected. Their programs stay open.") + " That's what this connection's sign-in check is set to.", Cards.Switch("Connect without asking", false, v => { force = v; show(); })) }.Where(x => x != address || address.Children.Count > 0).ToArray()));
            TextBlock label = UI.Text("Command line", 12, "Text2"); label.Margin = new Thickness(0, 14, 0, 6);
            body.Children.Add(label); body.Children.Add(command);
            Button go = UI.Button("Create", "Primary", () =>
            {
                string n = string.Concat(name.Text.Trim().Split(Path.GetInvalidFileNameChars())).TrimEnd('.', ' ');
                if (n == "") { error.Text = "Give the shortcut a name."; return; }
                string file = Path.Combine(Environment.GetFolderPath(where == "start" ? Environment.SpecialFolder.Programs : Environment.SpecialFolder.DesktopDirectory), n + ".lnk");
                if (where == "choose")
                {
                    var d = new Microsoft.Win32.SaveFileDialog { Filter = "Shortcut|*.lnk", FileName = n + ".lnk", DereferenceLinks = false };
                    if (d.ShowDialog(this) != true) return;
                    file = d.FileName;
                }
                else if (File.Exists(file) && !Dialogs.Ask(this, "Replace " + n + "?", "There is already a shortcut with that name.", "Replace", false)) return;
                try { Shortcut.Create(file, Command.For(pc, Store.Pcs, force, via()), "Connect to " + pc.Title + " with " + Program.Name); DialogResult = true; }
                catch (Exception e) { error.Text = "It couldn't be saved there: " + e.Message; }
            }), cancel = UI.Button("Cancel", null, Close);
            go.IsDefault = true; cancel.IsCancel = true;
            var root = new DockPanel();
            root.Children.Add(Cards.Foot(error, go, cancel)); root.Children.Add(body);
            Content = root;
            show();
        }
    }

    /// <summary>Shown while a shortcut checks who is signed in, because there is no tile to show it on.</summary>
    public class WaitWindow : Window
    {
        public bool Canceled;

        public WaitWindow(Pc pc, string what)
        {
            Title = Program.Name; Icon = UI.AppIcon(); Width = 380; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Theme.Attach(this);
            var body = new DockPanel { Margin = new Thickness(24, 16, 24, 20) };
            Button cancel = UI.Button("Cancel", null, Close); cancel.IsCancel = true; cancel.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(cancel, Dock.Right);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(UI.Text(pc.Title, 16, "Text", true)); t.Children.Add(UI.Text(what, 12, "Text2"));
            body.Children.Add(cancel); body.Children.Add(t);
            Content = body;
            Closed += (s, e) => Canceled = true;
        }
    }

    /// <summary>Set up the PC this runs on, so others can ask it who is signed in.</summary>
    public class AllowWindow : Window
    {
        public bool LocalAccounts = true;

        public AllowWindow(Window owner, bool on)
        {
            Owner = owner;
            Title = "This PC";
            Icon = UI.AppIcon(); Width = 540; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            Theme.Attach(this);
            LocalAccounts = !Domain();
            var body = new StackPanel { Margin = new Thickness(24, 14, 24, 20) };
            body.Children.Add(UI.Text(on ? "This PC tells others who is signed in" : "Let other PCs ask who is signed in here", 20, "Text", true));
            TextBlock t = UI.Text(on ? "Turning it off removes the helper and the firewall rule, and puts the old settings back."
                : "Windows normally keeps this to itself. Do this on each PC you connect to, not on the one you connect from.");
            t.Margin = new Thickness(0, 10, 0, 14);
            body.Children.Add(t);
            if (!on)
            {
                body.Children.Add(Cards.Card(
                    Cards.Row("What changes", "Windows answers questions about sessions from the network (AllowRemoteRPC), and the firewall lets PCs on the local network and on Tailscale reach it (TCP 445). Only administrators of this PC get an answer.", new Border()),
                    Cards.Row("A small helper", "Windows doesn't keep track of how long someone at the PC itself has been away. A copy of this program in Program Files starts with every sign-in and answers that. It sleeps in between.", new Border()),
                    Cards.Row("For accounts that exist only on this PC", "Needed without a company domain. It gives this PC's own administrator accounts full rights over the network (LocalAccountTokenFilterPolicy), so they need good passwords.", Cards.Switch("Local accounts", LocalAccounts, v => LocalAccounts = v))));
            }
            Button go = UI.Button(on ? "Turn off" : "Allow", "Primary", () => DialogResult = true), cancel = UI.Button("Cancel", null, Close);
            go.IsDefault = true; cancel.IsCancel = true;
            TextBlock note = UI.Text("Needs an administrator", 12, "Text2");
            var root = new DockPanel();
            root.Children.Add(Cards.Foot(note, go, cancel)); root.Children.Add(body);
            Content = root;
        }

        static bool Domain()
        {
            try { return System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().DomainName != "" && Environment.GetEnvironmentVariable("USERDNSDOMAIN") != null; }
            catch (Exception) { return false; }
        }
    }
}
