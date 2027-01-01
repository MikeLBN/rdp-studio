// The catalog: categories on the left, PCs as tiles, and what happens when you click one.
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
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace RdpStudio
{
    public class NavItem
    {
        public string Id { get; set; }              // null: every PC
        public string Text { get; set; }
        public string Tip { get; set; }
        public string Count { get; set; }
        public bool Available { get; set; }
        public bool Small { get { return Store.Data.Collapsed; } }
        public Geometry Icon { get; set; }
    }

    public class MainWindow : Window
    {
        readonly Grid root;
        readonly ListBox all, nav;
        readonly TextBox search;
        readonly StackPanel groups, empty;
        readonly Border toast;
        readonly DispatcherTimer toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        readonly HashSet<string> busy = new HashSet<string>();
        string chosen;                              // category, null = all
        bool filling;

        T F<T>(string name) where T : class { return (T)root.FindName(name); }

        /// <summary>demo: for pictures. Looks at no network and asks no PC.</summary>
        public MainWindow(bool demo = false)
        {
            Title = Program.Name;
            Icon = UI.AppIcon();
            MinWidth = 720; MinHeight = 440;
            Width = Math.Min(Store.Data.Width > 0 ? Store.Data.Width : 1040, SystemParameters.WorkArea.Width - 40);
            Height = Math.Min(Store.Data.Height > 0 ? Store.Data.Height : 700, SystemParameters.WorkArea.Height - 40);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Theme.Attach(this);
            Content = root = (Grid)Theme.LoadXaml("main.xaml");
            all = F<ListBox>("all"); nav = F<ListBox>("nav"); search = F<TextBox>("search"); groups = F<StackPanel>("groups"); empty = F<StackPanel>("empty"); toast = F<Border>("toast");
            F<TextBlock>("updateText").Text = "v" + Program.Version;

            all.SelectionChanged += (s, e) => { if (!filling && all.SelectedItem != null) Choose(null); };
            nav.SelectionChanged += (s, e) => { if (!filling && nav.SelectedItem != null) Choose(((NavItem)nav.SelectedItem).Id); };
            nav.PreviewMouseRightButtonDown += (s, e) => e.Handled = true;          // a right-click opens the menu, it doesn't pick
            nav.PreviewMouseRightButtonUp += (s, e) =>
            {
                var at = ItemsControl.ContainerFromElement(nav, (DependencyObject)e.OriginalSource) as ListBoxItem;
                if (at != null) { CategoryMenu(Store.Categories.First(c => c.Id == ((NavItem)at.DataContext).Id)); e.Handled = true; }
            };
            F<Button>("bSide").Click += (s, e) => { Store.Data.Collapsed = !Store.Data.Collapsed; Save(); Side(); Draw(); };
            F<Button>("bNewCategory").Click += (s, e) => EditCategory(null);
            F<Button>("bNew").Click += (s, e) => New();
            F<Button>("bEmpty").Click += (s, e) => New();
            F<Button>("bRefresh").Click += (s, e) => Ask(true);
            F<Button>("bImport").Click += (s, e) => Import();
            F<Button>("bDefaults").Click += (s, e) => { if (new EditorWindow(this, Store.Defaults, false).ShowDialog() == true) Changed(); };
            F<Button>("bAllow").Click += (s, e) => ThisPc();
            F<Button>("bUpdate").Click += (s, e) => { if (update != null) InstallUpdate(); else CheckUpdate(true); };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); toast.Visibility = Visibility.Collapsed; };
            search.TextChanged += (s, e) => Draw();
            search.KeyDown += (s, e) => { if (e.Key == Key.Enter && search.Text.Trim() != "") { e.Handled = true; ConnectTo(search.Text.Trim()); } };
            PreviewKeyDown += (s, e) =>
            {
                bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
                if (e.Key == Key.F5) { e.Handled = true; Ask(true); }
                else if (ctrl && e.Key == Key.N) { e.Handled = true; New(); }
                else if (ctrl && e.Key == Key.F) { e.Handled = true; search.Focus(); search.SelectAll(); }
                else if (e.Key == Key.Escape && search.Text != "") { e.Handled = true; search.Clear(); }
            };
            AllowDrop = true;
            PreviewDragEnter += (s, e) => Over_(e, false); PreviewDragOver += (s, e) => Over_(e, false); PreviewDrop += (s, e) => Over_(e, true); PreviewDragLeave += (s, e) => Mark(null);
            Side();
            Draw();
            if (demo) return;

            Action network = () => { Draw(); Ask(false); }, sessions = Draw;
            Net.Changed += network;
            SessionForm.OpenChanged += sessions;
            Loaded += (s, e) => { Net.Start(); Ask(false); if (Program.Version != "0.0.0") CheckUpdate(false); };
            Closing += (s, e) => { if (WindowState == WindowState.Normal) { Store.Data.Width = Width; Store.Data.Height = Height; if (Store.Pcs.Count > 0) Save(); } };
            Closed += (s, e) => { Net.Changed -= network; SessionForm.OpenChanged -= sessions; };
        }

        // ---- drawing

        void Choose(string id) { chosen = id; Draw(); }

        /// <summary>The sidebar as wide as Collapsed says. Small: only icons, with their names as tooltips.</summary>
        void Side()
        {
            bool small = Store.Data.Collapsed;
            F<ColumnDefinition>("side").Width = new GridLength(small ? 56 : 220);
            foreach (string t in new[] { "catText", "updateText", "allowText", "defaultsText" }) F<TextBlock>(t).Visibility = small ? Visibility.Collapsed : Visibility.Visible;
            F<DockPanel>("catHead").Margin = small ? new Thickness(4, 4, 4, 0) : new Thickness(16, 10, 8, 2);
            Button plus = F<Button>("bNewCategory");
            plus.Height = small ? 36 : 28; plus.Padding = new Thickness(small ? 11 : 6, 0, small ? 11 : 6, 0);
            ScrollViewer.SetVerticalScrollBarVisibility(nav, small ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto);
            F<Button>("bSide").ToolTip = small ? "Expand the sidebar" : "Collapse the sidebar";
            F<Button>("bDefaults").ToolTip = (small ? "Defaults: options" : "Options") + " for every PC that doesn't have its own";
            F<Button>("bAllow").ToolTip = (small ? "This PC: let" : "Let") + " your other PCs ask this one who is signed in";
            F<Button>("bUpdate").ToolTip = update != null ? "You have v" + Program.Version + (small ? ", v" + update.Version + " is out" : "") : "Check for updates" + (small ? " (v" + Program.Version + ")" : "");
        }

        static bool Available(Category c, out string why) { why = ""; return c == null || c.Available(Net.Now, out why); }
        /// <summary>The connection by the address its rule picks now, for what doesn't start Tailscale by itself.</summary>
        static Pc Here(Pc pc) { Way w = Way.Of(pc); return w.Ok && !w.Start ? pc.At(w.Address) : pc; }

        public void Draw()
        {
            string find = search.Text.Trim(), why;
            if (chosen != null && Store.Categories.All(c => c.Id != chosen)) chosen = null;

            filling = true;
            all.ItemsSource = new[] { new NavItem { Text = "All connections", Tip = Store.Data.Collapsed ? "All connections" : null, Icon = UI.Res<Geometry>("iPc"), Count = Store.Pcs.Count + "", Available = true } };
            nav.ItemsSource = Store.Categories.Select(c =>
            {
                bool ok = Available(c, out why);
                return new NavItem { Id = c.Id, Text = c.Name, Tip = Store.Data.Collapsed ? c.Name + (why == "" ? "" : "\n" + why) : why == "" ? null : why, Available = ok, Count = Store.Pcs.Count(p => p.Category == c.Id) + "",
                    Icon = UI.Res<Geometry>(c.IconKey) };
            }).ToList();
            all.SelectedIndex = chosen == null ? 0 : -1;
            nav.SelectedIndex = Store.Categories.FindIndex(c => c.Id == chosen);
            filling = false;

            groups.Children.Clear();
            var parts = Store.Categories.Select(c => c).ToList();
            if (chosen != null) parts = parts.Where(c => c.Id == chosen).ToList();
            // what works now comes first
            foreach (Category c in parts.OrderBy(c => Available(c, out why) ? 0 : 1)) Group(c, Store.Pcs.Where(p => p.Category == c.Id), find);
            if (chosen == null)
            {
                IEnumerable<Pc> rest = Store.Pcs.Where(p => Store.CategoryOf(p) == null);
                if (rest.Any(p => Matches(p, find))) Group(null, rest, find);
            }

            bool nothing = !groups.Children.OfType<Border>().SelectMany(b => ((StackPanel)b.Child).Children.OfType<WrapPanel>()).Any(w => w.Children.Count > 0);
            empty.Visibility = nothing ? Visibility.Visible : Visibility.Collapsed;
            if (nothing && find != "") groups.Children.Clear();
            F<TextBlock>("emptyText").Text = find != "" ? "Press Enter to connect to " + find : chosen != null ? "Nothing in this category yet" : "No connections yet";
            F<Button>("bEmpty").Content = "New connection";
            if (nothing && find == "") F<TextBlock>("emptyText").Text += ". Add one, or drop .rdp files here.";
            F<Button>("bEmpty").Visibility = find != "" ? Visibility.Collapsed : Visibility.Visible;
        }

        static bool Matches(Pc p, string find)
        {
            return find == "" || (p.Name + " " + p.Address + " " + p.User).IndexOf(find, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        void Group(Category c, IEnumerable<Pc> pcs, string find)
        {
            Pc[] show = pcs.Where(p => Matches(p, find)).OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
            if (show.Length == 0 && find != "") return;
            string why;
            bool ok = Available(c, out why);
            var box = new StackPanel();
            groups.Children.Add(new Border { Child = box, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 0, 0, 0), Margin = new Thickness(-10, 0, 0, 0), Tag = c == null ? "" : c.Id });
            if (Store.Categories.Count > 0)
            {
                var head = new DockPanel { Margin = new Thickness(0, 14, 0, 10) };
                TextBlock name = UI.Text(c == null ? "No category" : c.Name, 16, "Text", true);
                name.VerticalAlignment = VerticalAlignment.Bottom;
                if (c != null)
                {
                    var icon = new System.Windows.Shapes.Path { Style = UI.Res<Style>("Icon"), Data = UI.Res<Geometry>(c.IconKey), Margin = new Thickness(0, 3, 9, 0), Opacity = ok ? 1 : 0.5 };
                    head.Children.Add(icon);
                }
                if (!ok) name.Opacity = 0.5;
                head.Children.Add(name);
                if (why != "")
                {
                    var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(14, 2, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                    dot.SetResourceReference(Shape.FillProperty, ok ? "Good" : "Text3");
                    TextBlock t = UI.Text(why, 12, "Text2");
                    t.Margin = new Thickness(0, 3, 0, 0);
                    head.Children.Add(dot); head.Children.Add(t);
                }
                box.Children.Add(head);
            }
            else box.Children.Add(new Border { Height = 12 });
            var wrap = new WrapPanel();
            foreach (Pc pc in show) { Way w = Way.Of(pc); wrap.Children.Add(Tile(pc, w.Ok, w.Why, w)); }
            box.Children.Add(wrap);
        }

        Button Tile(Pc pc, bool ok, string why, Way way)
        {
            bool open = SessionForm.Open.ContainsKey(pc.Id);
            string kind, status = Say.Status(pc, out kind);
            if (!ok || way.Start) { status = why; kind = ""; }
            if (busy.Contains(pc.Id)) { status = "Checking who is signed in…"; kind = ""; }
            if (open) { status = "Open"; kind = "open"; }

            var icon = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Left };
            icon.SetResourceReference(Border.BackgroundProperty, open ? "Accent" : "Selected");
            Path p = UI.Icon("iPc");
            p.Width = p.Height = 20; p.Stretch = Stretch.Uniform; p.HorizontalAlignment = HorizontalAlignment.Center;
            icon.Child = p;
            System.Windows.Documents.TextElement.SetForeground(icon, UI.Res<Brush>(open ? "OnAccent" : "Accent"));

            Button more = UI.Button("", "Ghost", () => { }, "iMore");
            more.HorizontalAlignment = HorizontalAlignment.Right; more.VerticalAlignment = VerticalAlignment.Top; more.ToolTip = "More";
            System.Windows.Automation.AutomationProperties.SetName(more, "More for " + pc.Title);

            var name = UI.Text(Store.Label(pc), 14, "Text", true);
            name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
            var line = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
            var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.SetResourceReference(Shape.FillProperty, !ok ? "Text3" : kind == "ok" ? "Good" : kind == "busy" ? "Busy" : kind == "open" ? "Accent" : "Text3");
            line.Children.Add(dot);
            TextBlock st = UI.Text(status, 12, "Text2");
            st.TextWrapping = TextWrapping.NoWrap; st.TextTrimming = TextTrimming.CharacterEllipsis;
            line.Children.Add(st);

            var g = new Grid { Height = 126 };
            var top = new Grid { Margin = new Thickness(14, 14, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            top.Children.Add(icon); top.Children.Add(more);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14, 0, 12, 13) };
            text.Children.Add(name); text.Children.Add(line);
            g.Children.Add(top); g.Children.Add(text);
            if (!ok) { icon.Opacity = 0.4; text.Opacity = 0.5; }

            var b = new Button { Style = UI.Res<Style>("Tile"), Content = g, Tag = pc.Id };
            System.Windows.Automation.AutomationProperties.SetName(b, Store.Label(pc) + ", " + status);
            string tip = way.Address + (pc.User == "" ? "" : "\n" + pc.User) + (ok && pc.Last != null && !pc.Last.Known ? "\n" + pc.Last.Problem : ok ? "\n" + status : "\n" + why);
            b.ToolTip = tip;
            b.Click += (s, e) =>
            {
                if (e.OriginalSource == more) { Show(Menu(pc, ok), more); return; }
                if (ok) Connect(pc); else Toast(why + ". " + pc.Title + " is available when that changes.");
            };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; Show(Menu(pc, ok), null); };
            return b;
        }

        // ---- menus

        void Show(ContextMenu m, UIElement at)
        {
            if (at != null) { m.PlacementTarget = at; m.Placement = PlacementMode.Bottom; } else m.Placement = PlacementMode.MousePoint;
            m.IsOpen = true;
        }

        public ContextMenu Menu(Pc pc, bool ok)
        {
            var m = new ContextMenu();
            bool open = SessionForm.Open.ContainsKey(pc.Id);
            m.Items.Add(UI.Item(open ? "Show" : ok ? "Connect" : "Connect anyway", "iConnect", "", !busy.Contains(pc.Id), () => Connect(pc)));
            Person busyOne = pc.Last == null ? null : pc.Last.People.FirstOrDefault(p => p.Active);
            if (busyOne != null) m.Items.Add(UI.Item("View " + busyOne.User + "'s screen", "iEye", "", true, () => Watch(pc, busyOne)));
            m.Items.Add(UI.Item("Edit", "iEdit", "", true, () => Edit(pc)));
            m.Items.Add(new Separator());
            foreach (Category c in Store.Categories.Where(c => c.Id != pc.Category))
            {
                string id = c.Id;
                m.Items.Add(UI.Item("Move to " + c.Name, c.IconKey, "", true, () => { pc.Category = id; Changed(); }));
            }
            if (Store.CategoryOf(pc) != null) m.Items.Add(UI.Item("Take out of " + Store.CategoryOf(pc).Name, "iFolder", "", true, () => { pc.Category = ""; Changed(); }));
            m.Items.Add(UI.Item("New category…", "iPlus", "", true, () => { Category c = EditCategory(null); if (c != null) { pc.Category = c.Id; Changed(); } }));
            m.Items.Add(new Separator());
            m.Items.Add(UI.Item("Duplicate", "iCopy", "", true, () => { Pc n = pc.Copy(); n.Id = Guid.NewGuid().ToString("N").Substring(0, 8); n.Name = pc.Title + " copy"; Store.Pcs.Add(n); Changed(); }));
            m.Items.Add(UI.Item("Create a shortcut", "iLink", "", true, () => { if (new ShortcutWindow(this, pc).ShowDialog() == true) Toast("Shortcut created."); }));
            m.Items.Add(UI.Item("Save as .rdp file", "iExport", "", true, () => Export(pc)));
            m.Items.Add(UI.Item("Open in Windows' own client", "iOpen", "", true, () => OpenStock(pc)));
            m.Items.Add(UI.Item("Delete", "iTrash", "", !open, () => Delete(pc)));
            return m;
        }

        void CategoryMenu(Category c)
        {
            var m = new ContextMenu();
            int i = Store.Categories.IndexOf(c);
            m.Items.Add(UI.Item("Edit", "iEdit", "", true, () => EditCategory(c)));
            m.Items.Add(UI.Item("Move up", "iUp", "", i > 0, () => { Store.Categories.RemoveAt(i); Store.Categories.Insert(i - 1, c); Changed(); }));
            m.Items.Add(UI.Item("Move down", "iDown", "", i < Store.Categories.Count - 1, () => { Store.Categories.RemoveAt(i); Store.Categories.Insert(i + 1, c); Changed(); }));
            m.Items.Add(UI.Item("Delete", "iTrash", "", true, () =>
            {
                if (!Dialogs.Ask(this, "Delete the category " + c.Name + "?", "Its connections stay, without a category.", "Delete", true)) return;
                foreach (Pc p in Store.Pcs.Where(p => p.Category == c.Id)) p.Category = "";
                Store.Categories.Remove(c); Changed();
            }));
            Show(m, null);
        }

        // ---- changing the catalog

        public void Save()
        {
            try { Store.Save(); }
            catch (Exception e) { Toast("Your changes couldn't be saved next to the program: " + e.Message); }
        }
        void Changed() { Save(); Draw(); }

        void New()
        {
            var pc = new Pc { Category = chosen ?? "", Address = Store.Pcs.Any(p => Matches(p, search.Text.Trim())) ? "" : search.Text.Trim() };
            if (new EditorWindow(this, pc, true).ShowDialog() != true) return;
            Store.Pcs.Add(pc); search.Clear(); Changed(); Look(pc);
        }

        void Edit(Pc pc)
        {
            if (new EditorWindow(this, pc, false).ShowDialog() != true) return;
            pc.Last = null;
            Changed(); Look(pc);
        }

        Category EditCategory(Category c)
        {
            var w = new CategoryWindow(this, c);
            if (w.ShowDialog() != true) return null;
            if (c == null) Store.Categories.Add(w.Result);
            Changed(); Ask(false);
            return w.Result;
        }

        void Delete(Pc pc)
        {
            if (!Dialogs.Ask(this, "Delete " + pc.Title + "?", "Its options and its saved password go too.", "Delete", true)) return;
            Store.Pcs.Remove(pc);
            Logins.Drop(pc, true);
            Changed();
        }

        void Import()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Remote Desktop files|*.rdp", Multiselect = true };
            if (d.ShowDialog(this) == true) Import(d.FileNames, chosen ?? "");
        }

        public void Import(string[] files, string category)
        {
            var asks = new List<string>();
            var bad = new List<string>();
            int added = 0, had = 0;
            foreach (string f in files)
            {
                try
                {
                    List<string> a;
                    Pc pc = RdpFile.Read(File.ReadAllText(f), out a);
                    if (pc.Address == "") { bad.Add(System.IO.Path.GetFileName(f) + " has no PC in it."); continue; }
                    pc.Name = System.IO.Path.GetFileNameWithoutExtension(f); pc.Category = category;
                    if (Store.Pcs.Any(p => p.Name == pc.Name && p.Address == pc.Address && p.User == pc.User && p.Category == category)) { had++; continue; }
                    Store.Pcs.Add(pc); added++;
                    asks.AddRange(a.Except(asks));
                }
                catch (Exception e) { bad.Add(System.IO.Path.GetFileName(f) + ": " + e.Message); }
            }
            Changed(); Ask(false);
            Category c = Store.Categories.FirstOrDefault(x => x.Id == category);
            Toast((added == 1 ? "Added 1 connection" : "Added " + added + " connections") + (c == null ? "." : " to " + c.Name + ".") + (had > 0 ? " " + had + " already there." : "") + (bad.Count > 0 ? " " + string.Join(" ", bad) : ""));
            if (asks.Count > 0) Dialogs.Tell(this, "Some sharing was left off", "The " + (files.Length == 1 ? "file also asks" : "files also ask") + " to share: " + string.Join(", ", asks).ToLowerInvariant() + ". If you trust where " + (files.Length == 1 ? "it" : "they") + " came from, turn that on under Edit, Devices.");
        }

        // ---- .rdp files dropped on the window

        Border under;

        static string[] Rdps(DragEventArgs e)
        {
            var f = e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
            return (f ?? new string[0]).Where(x => x.EndsWith(".rdp", StringComparison.OrdinalIgnoreCase)).ToArray();
        }

        /// <summary>The category under the mouse, on the right or in the sidebar. Anywhere else: the one that is open.</summary>
        string Target(DragEventArgs e, out Border box)
        {
            box = null;
            for (var x = e.OriginalSource as DependencyObject; x != null; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            {
                var item = x as ListBoxItem; var b = x as Border;
                if (item != null && item.DataContext is NavItem) return ((NavItem)item.DataContext).Id ?? "";
                if (b != null && b.Parent == groups) { box = b; return (string)b.Tag; }
            }
            return chosen ?? "";
        }

        void Over_(DragEventArgs e, bool drop)
        {
            e.Handled = true;
            string[] files = Rdps(e);
            e.Effects = files.Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
            Border box;
            string to = Target(e, out box);
            Mark(files.Length > 0 && !drop && Store.Categories.Count > 0 ? box : null);
            if (!drop || files.Length == 0) return;
            Activate();
            Dispatcher.BeginInvoke(new Action(() => Import(files, to)));        // Explorer waits until the drop is over
        }

        void Mark(Border b)
        {
            if (b == under) return;
            if (under != null) under.BorderBrush = Brushes.Transparent;
            if (b != null) b.SetResourceReference(Border.BorderBrushProperty, "Accent");
            under = b;
        }

        void Export(Pc pc)
        {
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "Remote Desktop file|*.rdp", FileName = string.Concat(pc.Title.Split(System.IO.Path.GetInvalidFileNameChars())) + ".rdp" };
            if (d.ShowDialog(this) != true) return;
            File.WriteAllText(d.FileName, RdpFile.Write(pc), System.Text.Encoding.Unicode);
            Toast("Saved. Windows shows a warning when you open it, because it isn't signed.");
        }

        /// <summary>Windows' own client reads the options from a file, and warns about every file that isn't signed.</summary>
        void OpenStock(Pc pc)
        {
            string f = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Program.File_ + "-" + pc.Id + ".rdp");
            Pc copy = Here(pc).Copy();
            if (Logins.Mixed(copy)) copy["prompt for credentials"] = "1";         // Windows would sign in with the other user's password
            File.WriteAllText(f, RdpFile.Write(copy), System.Text.Encoding.Unicode);
            Process p = Process.Start(new ProcessStartInfo("mstsc.exe", "\"" + f + "\"") { UseShellExecute = false });
            p.EnableRaisingEvents = true;
            p.Exited += (s, e) => { try { File.Delete(f); } catch (Exception) { } p.Dispose(); };
        }

        void Watch(Pc pc, Person p)
        {
            // a function of Windows' own client that its window doesn't show; the person is asked for permission
            Process.Start(new ProcessStartInfo("mstsc.exe", "/v:" + Here(pc).Host + " /shadow:" + p.Id + " /control") { UseShellExecute = false }).Dispose();
            Toast(p.User + " is asked for permission first.");
        }

        void ThisPc()
        {
            bool on = AllowChecks.IsOn;
            var w = new AllowWindow(this, on);
            if (w.ShowDialog() != true) return;
            try { if (AllowChecks.Elevate(on ? "--stop-checks" : "--allow-checks" + (w.LocalAccounts ? " --local-accounts" : ""))) Toast(on ? "This PC no longer answers. The old settings are back." : "Done. Your other PCs can now ask this one who is signed in."); }
            catch (Exception e) { Dialogs.Tell(this, "That didn't work", e.Message); }
        }

        // ---- who is there

        /// <summary>Asks every PC that can be reached now. Without all: only those not asked yet, so a wrong password isn't tried over and over.</summary>
        void Ask(bool again)
        {
            foreach (Pc pc in Store.Pcs.ToArray())
            {
                Way w = Way.Of(pc);
                if (pc.Asked != null && w.Address != pc.Asked) pc.Last = null;
                if (w.Ok && !w.Start && pc["gatewayusagemethod"] != "1" && (again || pc.Last == null || !pc.Last.Reachable)) Look(pc);
            }
        }

        async void Look(Pc pc)
        {
            Way w = Way.Of(pc);
            if (pc.Checking || pc.Address == "" || !w.Ok || w.Start) return;
            pc.Checking = true; Draw();
            pc.Asked = w.Address;
            try { pc.Last = await Checker.Run(pc.At(w.Address)); }
            finally { pc.Checking = false; Draw(); }
        }

        // ---- connecting

        /// <summary>For questions: null when the catalog isn't on screen, as after a shortcut.</summary>
        Window Over { get { return IsVisible ? this : null; } }
        public bool Busy { get { return busy.Count > 0; } }

        void ConnectTo(string text)
        {
            List<Pc> fits = Command.Find(Store.Pcs, text);
            if (fits.Count > 1) { Toast(fits.Count + " connections fit. Click the one you want."); return; }
            Pc pc = fits.Count > 0 ? fits[0] : Store.Pcs.Count(p => Matches(p, text)) == 1 ? Store.Pcs.First(p => Matches(p, text)) : null;
            if (pc == null)
            {
                pc = new Pc { Address = text, Category = chosen ?? "" };
                Store.Pcs.Add(pc); Save();
            }
            search.Clear();
            Connect(pc);
        }

        public async void FromShortcut(Command c)
        {
            List<Pc> fits = Command.Find(Store.Pcs, c.Name);
            if (fits.Count != 1)
            {
                if (Dialogs.Ask(Over, fits.Count == 0 ? "There is no connection called " + c.Name : fits.Count + " connections are called " + c.Name,
                    fits.Count == 0 ? "It may have been renamed or deleted. Its tile's ... menu makes a new shortcut." : "Give them different names, then make the shortcut again from the tile's ... menu.", "Open " + Program.Name, false)) Program.ShowMain();
                Program.ExitIfDone();
                return;
            }
            Pc pc = fits[0];
            if (!SessionForm.Open.ContainsKey(pc.Id) && !busy.Contains(pc.Id))
            {
                // -force doesn't skip this: on another network the same address can be someone else's PC
                if (!IsVisible) { busy.Add("network"); Net.Now = await Task.Run(() => Net.Read()); busy.Remove("network"); }
                Way w = Way.Of(pc, c.Rule);
                if (!w.Ok && !Dialogs.Ask(Over, pc.Title + " isn't available now", w.Why + ". On another network, the same address can belong to a different PC.", "Connect anyway", false)) { Program.ExitIfDone(); return; }
            }
            await Connect(pc, c.Force, c.Rule);
        }

        public async Task Connect(Pc pc, bool force = false, List<Route> rule = null)
        {
            SessionForm open;
            if (SessionForm.Open.TryGetValue(pc.Id, out open)) { open.Front(); return; }
            if (!busy.Add(pc.Id)) return;
            Draw();
            try
            {
                Pc at = await Reach(pc, rule);
                if (at != null && await MayConnect(at, force)) StartSession(at);
                if (at != null) pc.Last = at.Last;
            }
            catch (Exception e) { Dialogs.Tell(Over, "Couldn't connect to " + pc.Title, (e.InnerException ?? e).Message); }
            finally { busy.Remove(pc.Id); Draw(); Program.ExitIfDone(); }
        }

        /// <summary>The connection by the address to use now, with Tailscale started if it takes that. Null: it didn't work out, and they know why.</summary>
        async Task<Pc> Reach(Pc pc, List<Route> rule)
        {
            Way w = Way.Of(pc, rule);
            pc.Asked = w.Address;
            if (!w.Start) return pc.At(w.Address);
            var wait = new WaitWindow(pc, "Starting Tailscale…");
            if (IsVisible) { wait.Owner = this; wait.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            wait.Show(); wait.Activate();
            string wrong = await Task.Run(() => Tailscale.Ensure(() => wait.Canceled));
            if (wait.Canceled) return null;
            wait.Close();
            if (wrong != null) { Dialogs.Tell(Over, "Couldn't connect over Tailscale", wrong); return null; }
            return pc.At(w.Address);
        }

        /// <summary>The check and the rules. True when the way is free, was made free, or the person said to go ahead.</summary>
        async Task<bool> MayConnect(Pc pc, bool force)
        {
            bool gateway = pc["gatewayusagemethod"] != "0" && pc["gatewayhostname"] != "";
            CheckResult r = new CheckResult { Reachable = true, Problem = "It's behind a gateway." };
            if ((force || pc.On("app:check")) && pc["gatewayusagemethod"] != "1")
            {
                WaitWindow wait = IsVisible ? null : new WaitWindow(pc, "Checking who is signed in…");
                if (wait != null) { wait.Show(); wait.Activate(); }
                r = await Checker.Run(pc);
                pc.Last = r;
                if (wait != null) { if (wait.Canceled) return false; wait.Close(); }
                if (!r.Reachable && !gateway) return Dialogs.Ask(Over, pc.Title + " isn't answering", r.Problem, "Try anyway", false);
            }
            Login login = Logins.For(pc);
            string me = pc.User != "" ? pc.User : login != null ? login.User : Environment.UserName;
            Decision d = Rules.Decide(pc, r, me, force);
            if (d.Act == Act.Stop)
            {
                Dialogs.Tell(Over, "Not connected to " + pc.Title, r.Known ? Who(d, r) + " Your rules say not to connect then." : "It can't tell who is signed in, and your rules say not to connect then. " + r.Problem);
                return false;
            }
            string room = d.Room;
            if (d.Act == Act.Ask)
            {
                if (!r.Known) return AskUnknown(pc, r);
                var w = new RoomWindow(Over, pc, d.Others.Count > 0 ? d.Others : r.People.Where(p => p.Active).ToList(), d.Others.Count == 0, d.Room);
                w.ShowDialog();
                if (!w.Accepted) return false;
                room = w.Room;
            }
            if (d.Others.Count == 0 || room == "windows") return true;
            string wrong = await Task.Run(() => Checker.MakeRoom(pc, d.Others, room == "signout"));
            if (wrong == null || force) return true;                        // couldn't make room: Windows asks them when we connect
            return Dialogs.Ask(Over, "Couldn't " + (room == "signout" ? "sign out " : "disconnect ") + d.Others[0].User, wrong + "\n\nYou can still connect. Windows then asks " + d.Others[0].User + ", who has 30 seconds to say no.", "Connect", false);
        }

        static string Who(Decision d, CheckResult r)
        {
            Person p = d.Others.Concat(r.People.Where(x => x.Active)).First();
            return p.User + " is signed in, " + Say.State(p) + ".";
        }

        bool AskUnknown(Pc pc, CheckResult r)
        {
            return Dialogs.Ask(Over, "Can't tell who is signed in to " + pc.Title,
                r.Problem + (r.Problem.Contains("gateway") ? "" : " To make this work, open " + Program.Name + " on that PC once and choose This PC. If your account there differs from the one here, save its password under Edit.")
                + "\n\nIf someone is using it, connecting may interrupt them.", "Connect anyway", false);
        }

        void StartSession(Pc pc)
        {
            EndedWindow.Drop(pc.Id);
            var f = new SessionForm(pc);
            f.Start(IsVisible ? System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle) : System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position));
            f.Activate();
        }

        public void Toast(string s)
        {
            F<TextBlock>("toastText").Text = s;
            toast.Visibility = Visibility.Visible;
            toastTimer.Stop(); toastTimer.Start();
        }

        // ---- updates

        Release update;
        bool updating;

        async void CheckUpdate(bool asked)
        {
            if (updating) return;
            updating = true;
            if (asked) Toast("Checking for updates…");
            try
            {
                Release r = await Task.Run(() => Updater.Latest());
                if (r.Version > Updater.Current) { ShowUpdate(r); if (asked) InstallUpdate(); }
                else if (asked) Toast("You have the newest version.");
            }
            catch (Exception e) { if (asked) Toast("Couldn't check for updates: " + e.Message); }        // offline at start: say nothing
            finally { updating = false; }
        }

        public void ShowUpdate(Release r)
        {
            update = r;
            Button b = F<Button>("bUpdate");
            b.Style = UI.Res<Style>("Primary");
            F<TextBlock>("updateText").Text = "Update to v" + r.Version;
            Side();
        }

        async void InstallUpdate()
        {
            Release r = update;
            if (SessionForm.Open.Count > 0) { Toast("Close your open connections first, then update."); return; }
            string notes = r.Notes.Length > 600 ? r.Notes.Substring(0, 600).TrimEnd() + "…" : r.Notes;
            if (!Dialogs.Ask(this, "Update to v" + r.Version + "?", (notes == "" ? "" : notes + "\n\n") + Program.Name + " closes and opens again. Your connections stay.", "Update", false)) return;
            Button b = F<Button>("bUpdate");
            b.IsEnabled = false;
            F<TextBlock>("updateText").Text = "Updating…";
            try
            {
                if (await Task.Run(() => Updater.InstallHere(r)))
                {
                    Process.Start(new ProcessStartInfo(Updater.ExePath, "--updated") { UseShellExecute = false }).Dispose();
                    Application.Current.Shutdown();
                    return;
                }
                Toast("Canceled: this folder needs administrator permission.");
            }
            catch (Exception e) { Dialogs.Tell(this, "The update didn't work", e.Message + " You still have v" + Program.Version + "."); }
            b.IsEnabled = true;
            ShowUpdate(r);
        }
    }
}
