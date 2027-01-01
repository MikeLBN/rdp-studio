// Rules, files and names; pictures of every window; and (--live) a real session and sign-in check against this very machine.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using RdpStudio;

static class Tests
{
    static int bad, good;
    static void Ok(bool ok, string what) { if (ok) good++; else { bad++; Console.WriteLine("FAIL " + what); } }
    static void Eq(object a, object b, string what) { Ok(Equals(a, b), what + ": " + a + " should be " + b); }

    [STAThread]
    static int Main(string[] args)
    {
        if (Path.GetFileName(System.Reflection.Assembly.GetEntryAssembly().Location).StartsWith("tailscale")) return FakeTailscale(args);
        if (args.Contains("--tailscale")) return RealTailscale();
        Directory.CreateDirectory(@"build\shots");
        try
        {
            // Tests.exe --ask PC user password: the question from another machine
            if (args.Length == 4 && args[0] == "--ask")
            {
                Console.WriteLine(Tell(Checker.Query(args[1], args[2] == "-" ? null : new Login { User = args[2], Password = args[3] })));
                return 0;
            }
            if (args.Contains("--live")) Live(); else { Logic(); Pictures(); }
        }
        catch (Exception e) { bad++; Console.WriteLine("FAIL " + e); }
        Console.WriteLine(good + " passed, " + bad + " failed");
        return bad == 0 ? 0 : 1;
    }

    static Person P(string user, double? idleMin, bool active = true, bool? locked = false, string domain = "PC1", int id = 2)
    {
        return new Person { Id = id, User = user, Domain = domain, Active = active, Locked = locked, Idle = idleMin == null ? (TimeSpan?)null : TimeSpan.FromMinutes(idleMin.Value), Since = new DateTime(2026, 12, 29, 8, 2, 0) };
    }
    static CheckResult R(params Person[] p) { return new CheckResult { Reachable = true, Known = true, People = p.ToList() }; }

    static void Logic()
    {
        var pc = new Pc { Address = "pc1" };
        Func<CheckResult, Act> act = r => Rules.Decide(pc, r, "PC1\\mike").Act;
        Eq(act(R()), Act.Connect, "nobody there");
        Eq(act(R(P("anna", 5, false))), Act.Connect, "only a disconnected session");
        Eq(act(R(P("anna", 59.9))), Act.Ask, "just under the limit");
        Eq(act(R(P("anna", 60))), Act.Connect, "at the limit");
        Eq(Rules.Decide(pc, R(P("anna", 60)), "mike").Room, "disconnect", "the gentle way is the default");
        Eq(Rules.Decide(pc, R(P("anna", 60)), "mike").Others.Count, 1, "who is disconnected");
        Eq(act(R(P("anna", null))), Act.Ask, "idle time unknown is not away");
        Eq(act(R(P("anna", 90), P("ben", 1))), Act.Ask, "one away, one not");
        Eq(act(new CheckResult { Reachable = true }), Act.Ask, "unknown is never free");
        Eq(act(R(P("Mike", 0))), Act.Connect, "my own session");
        Eq(Rules.Decide(pc, R(P("Mike", 0)), "mike").Others.Count, 0, "my own session isn't disconnected first");
        Eq(act(new CheckResult { Reachable = true, Known = true, Server = true, People = { P("anna", 0) } }), Act.Connect, "server has room");
        pc["app:own"] = "0"; Eq(act(R(P("mike", 0))), Act.Ask, "my own session, asked for"); pc["app:own"] = "1";
        Eq(act(R(P("anna", 1, true, true))), Act.Ask, "locked doesn't count at first");
        pc["app:lockedaway"] = "1"; Eq(act(R(P("anna", 1, true, true))), Act.Connect, "locked counts as away");
        pc["app:whenaway"] = "stop"; Eq(act(R(P("anna", 600))), Act.Stop, "never while someone is signed in");
        pc["app:whenunknown"] = "stop"; Eq(act(new CheckResult { Reachable = true }), Act.Stop, "unknown: don't");
        pc["app:check"] = "0"; Eq(act(new CheckResult { Reachable = true }), Act.Connect, "check off");

        Ok(Rules.Same(P("mike", 0), "mike") && Rules.Same(P("mike", 0), ".\\Mike") && Rules.Same(P("mike", 0, true, null, "CORP"), "mike@corp.example.com"), "same user");
        Ok(!Rules.Same(P("mike", 0), "OTHER\\mike") && !Rules.Same(P("mike", 0), "") && !Rules.Same(P("anna", 0), "mike"), "different user");
        Eq(Say.Span(TimeSpan.FromMinutes(72)), "1 h 12 min", "span"); Eq(Say.Span(TimeSpan.FromHours(49)), "2 days 1 h", "span"); Eq(Say.Span(TimeSpan.FromSeconds(20)), "less than a minute", "span");

        Eq(new Pc { Address = "a:3390" }.Port, 3390, "port"); Eq(new Pc { Address = "[fe80::1]:3390" }.Host, "fe80::1", "ipv6"); Eq(new Pc { Address = "fe80::1" }.Host, "fe80::1", "ipv6"); Eq(new Pc { Address = "fe80::1" }.Port, 3389, "ipv6 port");

        // defaults, own values, saving
        Store.Data = new Data(); Store.Defaults["app:idle"] = "30";
        var one = new Pc { Address = "x" }; Eq(one["app:idle"], "30", "from the defaults");
        one["app:idle"] = "45"; Eq(one["app:idle"], "45", "own value"); one["app:idle"] = "30"; Ok(!one.Set.ContainsKey("app:idle"), "same as the default isn't stored");
        one["app:idle"] = "abc"; Eq(one["app:idle"], "30", "nonsense is ignored"); one["audiomode"] = "2";
        Store.Categories.Add(new Category { Name = "LAN", When = Category.Network, What = "Home", Icon = "Home" }); one.Category = Store.Categories[0].Id; Store.Pcs.Add(one);
        Data d = Store.Parse(Store.Write(Store.Data));
        Eq(d.Pcs[0]["audiomode"], "2", "saved and read"); Eq(d.Defaults.Set["app:idle"], "30", "saved defaults"); Eq(d.Pcs[0].Category, d.Categories[0].Id, "saved category"); Eq(d.Categories[0].IconKey, "iHome", "saved icon"); Eq(Category.Icons.Length + "", "16", "icons to pick from");
        Eq(Store.Parse(Encoding.UTF8.GetBytes("{\"Categories\":[{\"Name\":\"a\",\"When\":\"network\"}]}")).Categories[0].IconKey, "iGlobe", "a category from before icons");
        Data old = Store.Parse(Encoding.UTF8.GetBytes("{\"Pcs\":[{\"Address\":\"a\"}]}")); Ok(old.Pcs[0].Id != "" && old.Pcs[0].Name == "" && old.Categories.Count == 0 && old.Defaults.IsDefaults, "a file with parts missing");
        Store.Data = new Data();

        // .rdp files
        var f = new Pc { Address = "pc:3390", User = "me" }; f["drivestoredirect"] = "C:\\;"; f["app:size"] = "1600x900"; f["redirectclipboard"] = "0"; f["alternate shell"] = "C:\\a b.exe";
        string text = RdpFile.Write(f); List<string> asks; Pc g = RdpFile.Read(text, out asks);
        Ok(text.Contains("full address:s:pc:3390\r\n") && text.Contains("desktopwidth:i:1600") && !text.Contains("app:"), "rdp text");
        Eq(g.Address, "pc:3390", "rdp address"); Eq(g["redirectclipboard"], "0", "rdp value"); Eq(g["alternate shell"], "C:\\a b.exe", "rdp text value"); Eq(g["app:size"], "1600x900", "rdp size");
        Eq(g["drivestoredirect"], "", "drives from a file stay off"); Eq(string.Join(",", asks), "Drives", "and are named");
        foreach (int[] e in new[] { new[] { 1, 0 }, new[] { 2, 0 }, new[] { 2, 11 }, new[] { 2, 12 } }) Eq(SessionForm.Why(e[0], e[1], true, false), null, "ended by hand");
        foreach (int[] e in new[] { new[] { 3, 0 }, new[] { 3, 1 }, new[] { 3, 2 }, new[] { 3, 3 }, new[] { 3, 4 }, new[] { 3, 5 } }) Ok(SessionForm.Why(e[0], e[1], true, false).Length > 5, "ended by itself " + e[1]);
        Ok(SessionForm.Why(2, 12, true, true) != null && SessionForm.Why(516, 0, true, false) == "" && SessionForm.Why(2, 12, false, false).Contains("before you were signed in"), "signed out while away, a dropped connection, never signed in");
        Eq(SessionForm.Looks(new Pc()), 0x180, "default looks");
        Ok(Options.All.All(o => o.Clean(o.Def) == o.Def), "defaults are valid"); Eq(Options.All.Select(o => o.Key).Distinct().Count(), Options.All.Count, "keys are unique");
        Console.WriteLine("options: " + Options.All.Count + ", hidden in Windows: " + Options.All.Count(o => o.Hidden && o.Page != Options.Check) + ", rules: " + Options.All.Count(o => o.Page == Options.Check));

        // shortcuts
        Func<string, string> cmd = l => { Command c = Command.Parse(l.Split('|')); return c.Name + (c.Force ? " !" : ""); };
        Eq(cmd("-mediapc|-force"), "mediapc !", "his example"); Eq(cmd("-FORCE|-media|pc"), "media pc !", "a name in two pieces"); Eq(cmd("--connect|Media PC"), "Media PC", "the old way"); Eq(cmd("--updated"), "", "no name");
        var list = new List<Pc> { new Pc { Name = "Media PC", Address = "a" }, new Pc { Name = "Force", Address = "b" }, new Pc { Address = "192.168.1.20" }, new Pc { Name = "Twin 1", Address = "c" }, new Pc { Name = "Twin-1", Address = "d" }, new Pc { Name = "Same", Address = "e" }, new Pc { Name = "Same", Address = "f" }, new Pc { Name = "Ż\u00f3\u0142w", Address = "g" } };
        Eq(Command.For(list[0], list, true), "-mediapc -force", "short name"); Eq(Command.For(list[1], list, false), "-connect \"Force\"", "a name that is a switch"); Eq(Command.For(list[2], list, false), "-192.168.1.20", "an address"); Eq(Command.For(list[3], list, false), "-connect \"Twin 1\"", "nearly the same name"); Eq(Command.For(list[5], list, false), "-connect " + list[5].Id, "exactly the same name");
        foreach (Pc x in list) { Command c = Command.Parse(Command.For(x, list, true).Replace("-connect ", "-connect|").Replace("\"", "").Replace(" -force", "|-force").Split('|')); Ok(c.Force && Command.Find(list, c.Name).Count == 1 && Command.Find(list, c.Name)[0] == x, "finds " + x.Title); }
        Eq(Command.Find(list, "media-pc").Count, 1, "typed another way"); Eq(Command.Find(list, "nosuch").Count, 0, "unknown"); Eq(Command.Find(list, "same").Count, 2, "two fit");
        var fp = new Pc { Address = "x" }; fp["app:whenactive"] = "stop";
        Decision fd = Rules.Decide(fp, R(P("anna", 0)), "mike", true); Ok(fd.Act == Act.Connect && fd.Others.Count == 1 && fd.Room == "disconnect", "force makes room without asking");
        fd = Rules.Decide(fp, new CheckResult { Reachable = true }, "mike", true); Ok(fd.Act == Act.Connect && fd.Others.Count == 0, "force when it can't tell"); Eq(Rules.Decide(fp, R(P("mike", 0)), "mike", true).Others.Count, 0, "force and my own session");

        // several users on one PC
        Store.Data = new Data(); const string win = "TERMSRV/unit.test";
        Func<string, Pc> add = u => { var x = new Pc { Address = "unit.test", User = u }; Store.Pcs.Add(x); return x; };
        Func<Pc, string> pw = x => { Login l = Logins.For(x); return l == null ? "-" : l.User + ":" + l.Password; };
        Pc an = add("anna"), be = add("ben"), no = add("");
        Logins.Put(win, "PC\\ben", "old"); Eq(pw(an) + " " + pw(be) + " " + pw(no), "- PC\\ben:old -", "Windows' entry counts for its own user only"); Ok(Logins.Mixed(an) && Logins.Mixed(no) && !Logins.Mixed(be), "who would be mixed up");
        Logins.Save(an, "a1"); Eq(pw(an) + " " + pw(be), "anna:a1 PC\\ben:old", "each its own"); Logins.Put(win, "anna", "a2"); Eq(pw(an) + " " + pw(be), "anna:a2 PC\\ben:old", "typed in Windows' window: newer, and the other one stays");
        Logins.Save(an, "a3"); Eq(pw(an), "anna:a3", "typed here: newer again"); Pc an2 = add("ANNA"); Eq(pw(an2), "anna:a3", "a duplicate");
        var port = new Pc { Address = "unit.test:3390", User = "ben" }; Logins.Save(port, "p"); Eq(pw(port) + " " + pw(be), "ben:p PC\\ben:old", "another port is another PC");
        Store.Pcs.Remove(an2); Logins.Drop(an2, true); Eq(pw(an), "anna:a3", "deleting the duplicate"); Store.Pcs.Remove(an); Logins.Drop(an, true); Eq(pw(an) + " " + pw(be), "- PC\\ben:old", "deleting one user");
        Logins.Delete(be); Logins.Delete(port); Ok(Logins.Get(win) == null && pw(be) == "-" && pw(port) == "-", "nothing left"); Eq(Store.Label(be), "unit.test (ben)", "tiles with the same name");
        Ok(Logins.Match(".\\anna", "Anna") && Logins.Match("a\\anna", "anna") && !Logins.Match("a\\anna", "b\\anna") && !Logins.Match("anna", "ben"), "same user or not");

        // a tile is about its own user
        Func<string, CheckResult, string> tile = (u, res) => { string kd; var x = new Pc { Address = "10.0.0.5", Tail = "100.64.0.7", User = u, Last = res }; return Say.Status(x, out kd) + " " + kd; };
        CheckResult two = R(P("master", 0), P("standard", 90)); two.People[1].Domain = two.People[0].Domain = "SERVER"; two.People[1].Active = false;
        Eq(tile("master", two), "master, using it now busy", "the one who is there"); foreach (string u in new[] { "standard", ".\\Standard", "SERVER\\standard", "10.0.0.5\\standard", "100.64.0.7\\standard", "standard@server" }) Eq(tile(u, two), "standard, signed in, disconnected ok", u);
        two.People.RemoveAt(1); Eq(tile("standard", two), "Not signed in ok", "nothing about the other one"); Eq(tile("WORK\\master", two), "Not signed in ok", "another domain's master"); Eq(tile("", two), "master, using it now busy", "no user name: about the PC"); Eq(tile("", R()), "Nobody signed in ok", "nobody");
        two.People[0].User = "maste"; Eq(tile("master@example.com", two), "maste, using it now busy", "an e-mail address"); Eq(tile("other@example.com", two), "Not signed in ok", "someone else's");
        // and so are the questions: others are never asked about and never disconnected
        var std = new Pc { Address = "x", User = "standard" }; Func<CheckResult, bool, string> go = (res, force) => { Decision q = Rules.Decide(std, res, "standard", force); return q.Act + " " + q.Others.Count + " " + q.Room; };
        foreach (CheckResult res in new[] { R(P("master", 0)), R(P("master", 90), P("ben", 0)), R(P("standard", 0)), R(), new CheckResult { Reachable = true } }) { Eq(go(res, false), "Connect 0 windows", "connects"); Eq(go(res, true), "Connect 0 windows", "-force"); }
        std["app:own"] = "0"; Eq(go(R(P("master", 0)), false), "Connect 0 windows", "not about master"); Eq(go(R(P("master", 0), P("standard", 1)), false), "Ask 0 windows", "about standard"); Eq(go(R(P("standard", 90)), false), "Connect 0 windows", "standard is away"); Eq(go(new CheckResult { Reachable = true }, false), "Ask 0 windows", "can't tell");

        // monitors
        Func<int, int, int, int, System.Drawing.Rectangle> box = (bx, by, bw, bh) => new System.Drawing.Rectangle(bx, by, bw, bh); var m3 = new[] { box(0, 0, 100, 80), box(-50, 0, 50, 80), box(100, 0, 100, 90) };
        Eq(SessionForm.Monitors("1,0", m3), box(-50, 0, 150, 80), "two of three"); Eq(SessionForm.Monitors("", m3), box(-50, 0, 250, 90), "all"); Eq(SessionForm.Monitors("7", m3), box(-50, 0, 250, 90), "one that isn't there");

        // the address by network
        Func<string, Command> cl = l => Command.Parse(l.Split('|'));
        Command c1 = cl("-mediapc|-lan=Home 5G|-force"); Ok(c1.Name == "mediapc" && c1.Force && c1.Rule.Count == 2 && c1.Rule[0].On == "Home 5G" && c1.Rule[1].Use == Route.Tail, "a shortcut's own rule");
        Ok(cl("-mediapc|-lan").Rule.Count == 1 && cl("-mediapc|-tailscale").Rule[0].Use == Route.Tail && cl("-lan").Name == "lan" && cl("-lan").Rule == null, "always one address, and a connection called LAN");
        Store.Data = new Data(); var cat = new Category { Name = "Home PCs", When = Category.Rule, Routes = { new Route { On = "Home, Dock" }, new Route { Use = Route.Tail } } }; Store.Categories.Add(cat);
        var media = new Pc { Name = "Media PC", Address = "192.168.1.10", Tail = "100.64.0.5", User = "anna", Category = cat.Id }; Store.Pcs.Add(media);
        Eq(Command.For(media, Store.Pcs, true, "-lan=\"Home\""), "-mediapc -lan=\"Home\" -force", "its command line");
        Directory.CreateDirectory(@"build\fake"); string state = @"build\fake\state.txt"; File.Copy(System.Reflection.Assembly.GetEntryAssembly().Location, @"build\fake\tailscale.exe", true); File.Copy(@"build\" + Program.File_ + ".exe", @"build\fake\" + Program.File_ + ".exe", true);
        string folder = Tailscale.Folder; var real = Tailscale.Connected;
        Func<Pc, string> at = p => { Way w = Way.Of(p); return (w.Ok ? "" : "no ") + w.Address + (w.Start ? " start" : "") + ", " + w.Why; };
        Net.Now = new Net { Networks = { "Home 2" } }; Eq(at(media), "192.168.1.10, Connected to Home", "at home"); Net.Now = new Net { Adapters = { "dock" } }; Eq(at(media), "192.168.1.10, Connected to Dock", "by adapter");
        Net.Now = new Net { Networks = { "Cafe" }, Tailscale = true }; Eq(at(media), "100.64.0.5, Over Tailscale", "elsewhere");
        Net.Now = new Net(); Tailscale.Folder = "nowhere"; Eq(at(media), "no 192.168.1.10, Tailscale isn't installed", "no Tailscale"); string y; Ok(!cat.Available(Net.Now, out y), "category grayed out"); Eq(Tailscale.Ensure(() => false), "Tailscale isn't installed on this PC.", "says so");
        Tailscale.Folder = Path.GetFullPath(@"build\fake"); Eq(at(media), "100.64.0.5 start, Starts Tailscale first", "Tailscale is off"); Ok(cat.Available(Net.Now, out y), "category available");
        media.Tail = ""; Eq(at(media), "no 192.168.1.10, No Tailscale address yet", "no second address"); media.Tail = "100.64.0.5"; cat.Routes[1].Use = ""; Eq(at(media), "no 192.168.1.10, Not connected to Home or Dock", "nothing otherwise");
        media.Routes = new List<Route> { new Route { Use = Route.Tail } }; Eq(at(media), "100.64.0.5 start, Starts Tailscale first", "its own rule wins");
        Data back = Store.Parse(Store.Write(Store.Data)); Ok(back.Pcs[0].Tail == "100.64.0.5" && back.Pcs[0].Routes[0].Use == Route.Tail && back.Categories[0].Routes[0].On == "Home, Dock" && back.Pcs[0].Main == null, "saved and read");
        Tailscale.Connected = () => File.ReadAllText(state) == "Running";
        File.WriteAllText(state, "Stopped"); Eq(Tailscale.Ensure(() => false), null, "turned on"); Eq(File.ReadAllText(state), "Running", "with tailscale up"); Eq(string.Join(",", Tailscale.Pcs()), "mediapc 100.64.0.5", "the PCs it knows");
        File.WriteAllText(state, "Refuses"); Eq(Tailscale.Ensure(() => false), "Tailscale says: access denied", "it refuses"); File.WriteAllText(state, "NeedsLogin"); Ok(Tailscale.Ensure(() => false).Contains("sign in"), "needs a sign-in"); File.WriteAllText(state, "Starting"); Ok(Tailscale.Ensure(() => false, 3).Contains("didn't connect in 3"), "too slow"); Eq(Tailscale.Ensure(() => true), "", "canceled");
        Tailscale.Folder = folder; Tailscale.Connected = real;
        // one password for one PC, whichever address
        Logins.Save(media, "m1"); Pc over = media.At(media.Tail); Ok(over.Host == "100.64.0.5" && over.Title == "Media PC" && Logins.For(over).Password == "m1", "the same password over Tailscale");
        Logins.Put("TERMSRV/100.64.0.5", "ben", "b"); Ok(Logins.Mixed(over) && !Logins.Mixed(media) && Logins.For(over).Password == "m1", "another user's entry there"); Logins.Put("TERMSRV/100.64.0.5", "PC\\anna", "m2"); Eq(Logins.For(media).Password, "m2", "typed when it went over Tailscale");
        Logins.Delete(media); Ok(Logins.Get("TERMSRV/100.64.0.5") == null && Logins.For(over) == null, "all forgotten");

        // conditions
        string why; var n = new Net { Networks = { "Home 2" }, Adapters = { "Ethernet" } };
        Ok(new Category { When = "network", What = "Work, Home" }.Available(n, out why), "one of two networks, renamed by Windows"); Eq(why, "Connected to Home", "why");
        Ok(!new Category { When = "network", What = "Hom" }.Available(n, out why) && !new Category { When = "network", What = "" }.Available(n, out why), "other network");
        Ok(!new Category { When = "tailscale" }.Available(n, out why), "no Tailscale"); Eq(why, "Tailscale isn't connected", "why not");
        Ok(new Category { When = "adapter", What = "ethernet" }.Available(n, out why) && new Category().Available(n, out why), "adapter, always");
        Net here = Net.Read(); Console.WriteLine("this machine: networks [" + string.Join(", ", here.Networks) + "], known [" + string.Join(", ", Net.Known(3)) + "], adapters [" + string.Join(", ", here.Adapters) + "], Tailscale " + here.Tailscale);

        var rel = Updater.Parse("{\"tag_name\":\"v1.0.7\",\"body\":\"x\",\"assets\":[{\"name\":\"" + Program.File_ + ".exe\",\"browser_download_url\":\"https://github.com/" + Program.Repo + "/releases/download/v1.0.7/a.exe\",\"digest\":\"sha256:" + new string('a', 64) + "\"}]}");
        Eq(rel.Version.ToString(), "1.0.7", "release");
    }

    // ---- pictures

    static void Shot(Window w, string name) { Part((FrameworkElement)w.Content, name); }

    static void Part(FrameworkElement v, string name)
    {
        v.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
        var b = new RenderTargetBitmap((int)v.ActualWidth, (int)v.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (DrawingContext c = dv.RenderOpen())
        {
            var r = new Rect(0, 0, v.ActualWidth, v.ActualHeight);
            c.DrawRectangle((Brush)Application.Current.Resources["Bg"], null, r);
            c.DrawRectangle(new VisualBrush(v) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = r }, null, r);
        }
        b.Render(dv);
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b));
        using (var f = File.Create(@"build\shots\" + name + ".png")) e.Save(f);
    }

    static void Screen(string name)
    {
        var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        using (var i = new System.Drawing.Bitmap(b.Width, b.Height)) { using (var g = System.Drawing.Graphics.FromImage(i)) g.CopyFromScreen(0, 0, 0, 0, i.Size); i.Save(@"build\shots\" + name + ".png"); }
    }

    static void Demo()
    {
        Store.Data = new Data();
        var lan = new Category { Name = "LAN", When = Category.Network, What = "Home", Icon = "Home" };
        var tail = new Category { Name = "Tailscale", When = Category.Tailscale };
        Store.Categories.Add(lan); Store.Categories.Add(tail);
        Action<string, string, Category, CheckResult> add = (n, a, c, r) => Store.Pcs.Add(new Pc { Name = n, Address = a, Category = c == null ? "" : c.Id, Last = r });
        add("Living room", "192.168.1.20", lan, R(P("anna", 0.2))); Store.Pcs[0].Tail = "100.101.102.105";
        add("Workshop", "192.168.1.21", lan, R(P("ben", 84, true, true)));
        add("Media server", "192.168.1.10", lan, R());
        add("Laptop", "192.168.1.34", lan, new CheckResult());
        add("Parents' PC", "100.101.102.103", tail, null);
        add("Holiday home", "100.101.102.104", tail, null);
        add("Test server", "test.example.com", null, new CheckResult { Reachable = true, Problem = "Its firewall doesn't let other PCs ask." });
        Net.Now = new Net { Networks = { "Home" }, Adapters = { "Wi-Fi" } };
    }

    static void Pictures()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Start(app);
        foreach (bool dark in new[] { false, true })
        {
            Theme.Force = dark; Theme.Apply();
            string x = dark ? "-dark" : "-light";
            Demo();
            var w = new MainWindow(true) { Width = 1040, Height = 700 };
            w.Show(); Shot(w, "catalog" + x);
            Button side = (Button)((Grid)w.Content).FindName("bSide"); Action press = () => side.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            press(); Ok(Store.Data.Collapsed && Store.Parse(File.ReadAllBytes(Store.FilePath)).Collapsed, "a collapsed sidebar is remembered"); Shot(w, "sidebar" + x); press(); Ok(!Store.Data.Collapsed, "and expands again"); File.Delete(Store.FilePath);
            ContextMenu m = w.Menu(Store.Pcs[0], true); m.PlacementTarget = w; m.IsOpen = true; Part(m, "menu" + x); m.IsOpen = false;
            foreach (string page in dark ? new[] { "Connection details", Options.Check, Options.Display } : Options.Pages)
            {
                var e = new EditorWindow(null, Store.Pcs[0], false); e.Show(); e.Page(page); Shot(e, "edit-" + page.Replace(" ", "-").ToLower() + x); e.Close();
            }
            var c = new CategoryWindow(null, Store.Categories[0]); c.Show(); Shot(c, "category" + x); c.Close();
            c = new CategoryWindow(null, new Category { Name = "Home PCs", When = Category.Rule }); c.Show(); Shot(c, "rule" + x); c.Close();
            var r = new RoomWindow(null, Store.Pcs[0], new List<Person> { P("anna", 12) }, false, "disconnect"); r.Show(); Shot(r, "ask" + x); r.Close();
            var sc = new ShortcutWindow(null, Store.Pcs[0]); sc.Show(); Shot(sc, "shortcut" + x); sc.Close();
            var t = new AllowWindow(null, false); t.Show(); Shot(t, "this-pc" + x); t.Close();
            if (!dark)
            {
                string f = Path.GetFullPath(@"build\Old file.rdp"); File.WriteAllText(f, "full address:s:192.168.1.50\r\naudiomode:i:2\r\n", Encoding.Unicode);
                string lan = Store.Categories[0].Id; int had = Store.Pcs.Count; w.Import(new[] { f, f, "nosuch.rdp" }, lan);
                Ok(Store.Pcs.Count == had + 1 && Store.Pcs[had].Category == lan && Store.Pcs[had]["audiomode"] == "2", "dropped files are added once, to the category"); Shot(w, "dropped");
            }
            if (!dark) { Store.Data = new Data(); w.Draw(); Shot(w, "empty"); }
            else { w.Topmost = true; w.Activate(); Wait(1500, () => false); Screen("screen-dark"); }
            w.Close();
        }
        Ok(true, "every window opens");
    }

    static bool Wait(int ms, Func<bool> done)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            if (done()) return true;
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
            System.Windows.Forms.Application.DoEvents();
            Thread.Sleep(20);
        }
        return done();
    }

    // ---- the real thing. Two throwaway users on the build machine; it is thrown away after the run too.

    static int Run(string exe, string args)
    {
        using (Process p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })) { p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); p.WaitForExit(); return p.ExitCode; }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(int flags, int x, int y, int data, IntPtr extra);
    /// <summary>A copy of this program called tailscale.exe, which says what state.txt next to it says.</summary>
    static int FakeTailscale(string[] args)
    {
        string f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "state.txt"), state = File.ReadAllText(f);
        if (args[0] == "status") { Console.WriteLine("{\n  \"Version\": \"1\",\n  \"BackendState\": \"" + state.Replace("Refuses", "Stopped") + "\",\n  \"Self\": { \"HostName\": \"me\", \"TailscaleIPs\": [\"100.64.0.1\"] },\n  \"Peer\": {\n    \"nodekey:1\": {\n      \"HostName\": \"mediapc\",\n      \"TailscaleIPs\": [\n        \"100.64.0.5\",\n        \"fd7a::5\"\n      ]\n    }\n  }\n}"); return 0; }
        if (args[0] != "up" || args.Length != 1) return 2;
        if (state == "Refuses") { Console.Error.WriteLine("access denied"); return 1; }
        File.WriteAllText(f, "Running"); return 0;
    }

    /// <summary>With the real Tailscale installed: what it says here, where nobody is signed in to it.</summary>
    static int RealTailscale()
    {
        Console.WriteLine("installed: " + Tailscale.Installed + ", connected: " + Tailscale.Connected());
        foreach (string s in new[] { "as installed", "service stopped" })
        {
            if (s != "as installed") Run("net", "stop Tailscale");
            var t = Stopwatch.StartNew(); Console.WriteLine("REAL TAILSCALE, " + s + ": " + (Tailscale.Ensure(() => false, 25) ?? "connected") + " (" + t.Elapsed.TotalSeconds.ToString("0") + " s)");
        }
        return 0;
    }
    static string Tell(CheckResult r)
    {
        return (r.Known ? "known" : "NOT KNOWN: " + r.Problem) + (r.Server ? ", server" : "") + string.Concat(r.People.Select(p => " | " + p.Id + " " + p.User + "@" + p.Domain + " " + p.Station + " active=" + p.Active + " locked=" + p.Locked + " idle=" + p.Idle + " since=" + p.Since));
    }

    static void Live()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") { Console.WriteLine("only on the build machine"); return; }
        // a window that waits for an answer would hold everything up: show it and stop
        new Thread(() => { Thread.Sleep(420 * 1000); Console.WriteLine("FAIL stuck: " + Desk.Windows(Process.GetCurrentProcess().Id) + Desk.Bar(0, n => { })); Screen("live-stuck"); Environment.Exit(1); }) { IsBackground = true }.Start();
        const string ts = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Terminal Server", host = "127.0.0.2";
        string pass = "Aa1!" + Guid.NewGuid().ToString("N").Substring(0, 9), pass2 = "Bb2!" + Guid.NewGuid().ToString("N").Substring(0, 9);
        foreach (string u in new[] { "rdptest1", "rdptest2" }) { Eq(Run("net", "user " + u + " " + (u == "rdptest1" ? pass : pass2) + " /add"), 0, "user " + u); Run("net", "localgroup \"Remote Desktop Users\" " + u + " /add"); }
        Run("net", "localgroup Administrators rdptest1 /add");
        Registry.SetValue(ts, "fDenyTSConnections", 0); Run("sc", "start TermService");
        Console.WriteLine("before: AllowRemoteRPC=" + Registry.GetValue(ts, "AllowRemoteRPC", null) + ", token filter=" + Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "LocalAccountTokenFilterPolicy", null));
        Console.WriteLine("port 3389: " + Checker.Port(host, 3389, 3000) + ", 445: " + Checker.Port(host, 445, 3000));
        string ip = System.Net.Dns.GetHostAddresses(Environment.MachineName).First(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToString();
        var admin = new Login { User = ".\\rdptest1", Password = pass }; var plain = new Login { User = "rdptest2", Password = pass2 };
        Console.WriteLine("own address: " + Tell(Checker.Query(ip, admin)));
        // the machine under another name, so that Windows takes the way over the network
        File.AppendAllText(Environment.SystemDirectory + "\\drivers\\etc\\hosts", "\r\n" + ip + " otherpc\r\n");
        Registry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Lsa", "DisableLoopbackCheck", 1);
        Registry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "DisableStrictNameChecking", 1);

        string exe = Path.GetFullPath(@"build\" + Program.File_ + ".exe"); Eq(Run(exe, "--stop-checks"), 0, "undo without a rule");
        Registry.SetValue(ts, "AllowRemoteRPC", 0);
        Eq(Run(exe, "--allow-checks --local-accounts"), 0, "allow checks"); Ok(AllowChecks.IsOn && (int)Registry.GetValue(ts, "AllowRemoteRPC", 0) == 1, "allow checks is on");
        Eq(Run(exe, "--allow-checks --local-accounts"), 0, "allow checks twice"); Eq(Run(exe, "--stop-checks"), 0, "undo"); Ok(!AllowChecks.IsOn && (int)Registry.GetValue(ts, "AllowRemoteRPC", 1) == 0, "undo puts the old value back");
        Run(exe, "--allow-checks --local-accounts");
        int here = Process.GetCurrentProcess().SessionId;
        Ok(Wait(10000, () => Helper.Ask(".", here) != null), "the helper answers");
        Thread.Sleep(3000); TimeSpan? before = Helper.Ask(ip, here); mouse_event(1, 9, 4, 0, IntPtr.Zero); Thread.Sleep(300); TimeSpan? then = Helper.Ask(ip, here);
        Console.WriteLine("helper: idle " + before + ", after a mouse move " + then + ", as the other user " + Tell(Checker.Query("otherpc", admin)));
        Ok(before != null && then != null && before.Value.TotalSeconds >= 3 && then.Value.TotalSeconds < 2, "the helper knows about the mouse");
        foreach (Process p in Process.GetProcessesByName(Program.File_)) Console.WriteLine("helper process: " + p.MainModule.FileName + ", " + p.WorkingSet64 / 1048576 + " MB in memory, " + p.PrivateMemorySize64 / 1048576 + " MB reserved, " + p.TotalProcessorTime.TotalMilliseconds + " ms of processor time");

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Force = true; Theme.Start(app);
        Store.Data = new Data();
        var pc = new Pc { Name = "This machine", Address = host, User = "rdptest1" };
        pc["screen mode id"] = "1"; pc["app:size"] = "1000x620"; pc["authentication level"] = "0"; pc["redirectprinters"] = "0"; pc["drivestoredirect"] = "C:\\;"; pc["camerastoredirect"] = "1"; pc["app:relativemouse"] = "1"; pc["kdcproxyname"] = ""; pc["app:ignoremouse"] = "1"; pc["redirectlocation"] = "1"; pc["selectedmonitors"] = "0";
        Store.Pcs.Add(pc);
        Logins.Save(pc, pass); Eq(Logins.For(pc).Password, pass, "credential manager");
        var s = new SessionForm(pc);
        s.Start(System.Windows.Forms.Screen.PrimaryScreen);
        bool inside = Wait(60000, () => s.State == "signed in" || s.State.StartsWith("ended"));
        Console.WriteLine("session: " + s.State + "; turned down: " + (s.Refused.Count == 0 ? "nothing" : string.Join(" / ", s.Refused)));
        Ok(inside && s.State == "signed in", "a real session signs in");
        Wait(20000, () => false); Screen("live-session");
        CheckResult r = Checker.Query(ip, admin); Console.WriteLine("with the session open: " + Tell(r));
        Person me = r.People.FirstOrDefault(p => p.User == "rdptest1" && p.Active);
        Ok(me != null, "the check sees the session");
        string kk; Pc t1 = pc.Copy(), t2 = pc.Copy(); t2.User = "rdptest2"; t1.Last = t2.Last = r; Console.WriteLine("tiles: " + Say.Status(t1, out kk) + " / " + Say.Status(t2, out kk));
        Ok(Say.Status(t1, out kk).StartsWith("rdptest1, ") && Say.Status(t2, out kk) == "Not signed in", "each tile reports its own user"); Eq(Rules.Decide(t2, r, "rdptest2").Act, Act.Connect, "no question about the first user");
        if (me != null)
        {
            Ok(me.Idle != null, "and how long it has been idle");
            s.ClientSize = new System.Drawing.Size(900, 560); Wait(4000, () => false); Screen("live-resized");
            var self = new Pc { Address = ip }; string wrong = Checker.MakeRoom(self, new List<Person> { me }, false); Eq(wrong, null, "disconnecting it");
            Ok(Wait(15000, () => s.State.StartsWith("ended")), "the session notices"); Console.WriteLine("session: " + s.State);
            r = Checker.Query(ip, admin); Console.WriteLine("after: " + Tell(r));
            Ok(r.People.Any(p => p.User == "rdptest1" && !p.Active), "still signed in, disconnected");
            Eq(Checker.MakeRoom(self, r.People.Where(p => p.User == "rdptest1").ToList(), true), null, "signing it out");
            r = Checker.Query(ip, admin); Console.WriteLine("after signing out: " + Tell(r)); Ok(r.People.All(p => p.User != "rdptest1"), "signed out");
            // it ended by itself: Reconnect brings it back, now in full screen, and a sign-out there ends up in a window again
            Ok(EndedWindow.Open.Count == 1, "a way back"); Screen("live-ended");
            pc["screen mode id"] = "2"; Button again = EndedWindow.Open.Values.First().Again; again.Dispatcher.BeginInvoke(new Action(() => again.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent))));
            Ok(Wait(60000, () => SessionForm.Open.ContainsKey(pc.Id) && SessionForm.Open[pc.Id].State == "signed in"), "Reconnect connects"); Eq(EndedWindow.Open.Count, 0, "and its window is gone"); Wait(6000, () => false);
            s = SessionForm.Open[pc.Id]; Eq(Checker.MakeRoom(self, Checker.Query(ip, admin).People.Where(p => p.User == "rdptest1").ToList(), true), null, "signing it out again");
            Ok(Wait(20000, () => EndedWindow.Open.Count == 1), "a way back from full screen"); Console.WriteLine("full screen session: " + s.State); Wait(1500, () => false); Screen("live-ended-full");
            pc["screen mode id"] = "1"; EndedWindow.Drop(pc.Id);
        }
        // the program itself, started the way a shortcut does
        string lnk = Path.GetFullPath(@"build\This machine.lnk"); Shortcut.Create(lnk, "-thismachine -force", "test"); Ok(new FileInfo(lnk).Length > 300, "a shortcut file");
        File.WriteAllBytes(Path.ChangeExtension(exe, ".json"), Store.Write(Store.Data));
        Func<Process[]> mine = () => Process.GetProcessesByName(Program.File_).Where(p => { try { return p.MainModule.FileName.Equals(exe, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; } }).ToArray();       // one may be closing just now
        Process.Start(exe, "-thismachine -force");
        Wait(35000, () => false); Screen("live-shortcut"); Console.WriteLine("from a shortcut: " + Tell(Checker.Query(ip, admin)) + ", windows: " + string.Join(", ", mine().Select(p => p.MainWindowTitle)));
        Ok(Checker.Query(ip, admin).People.Any(p => p.User == "rdptest1" && p.Active), "a shortcut connects without the catalog");
        Process.Start(exe, ""); Wait(5000, () => false); Eq(mine().Length, 1, "a second start goes to the first");
        Process.Start(exe, "-nosuch"); Wait(3000, () => false); Screen("live-unknown"); Eq(mine().Length, 1, "still one");
        foreach (Process p in mine()) { p.Kill(); p.WaitForExit(5000); }

        // full screen: one window, whatever happens to it
        foreach (Process p in mine()) { p.Kill(); p.WaitForExit(5000); }
        Action<int> ms = n => Wait(n, () => false);
        int self_ = Process.GetCurrentProcess().Id; System.Drawing.Rectangle whole = System.Windows.Forms.Screen.PrimaryScreen.Bounds; string filled = " " + whole.X + "," + whole.Y + " " + whole.Width + "x" + whole.Height;
        Pc big = pc.Copy(); big.Id = "big"; big.Name = "Big"; big["screen mode id"] = "2"; big["pinconnectionbar"] = "1"; big["keyboardhook"] = "0";      // Windows ignores Ctrl+Alt+Break from a program while keys go to the other PC
        big.Address = "nas.invalid"; big.Tail = host; Logins.Save(big, pass);       // by its second address, with the password kept under the first
        s = new SessionForm(big.At(host)); s.Start(System.Windows.Forms.Screen.PrimaryScreen); Wait(40000, () => s.State == "signed in"); ms(5000);
        Screen("live-full"); Eq(Desk.Windows(self_), "Big - " + Program.Name + filled, "full screen is one window"); Console.WriteLine("bar: " + Desk.Bar(0, ms) + ", turned down: " + string.Join(" / ", s.Refused));
        Action<string, bool> now = (what, isFull) => { ms(3000); string l = Desk.Windows(self_); Console.WriteLine(what + ": " + l); Ok(l.StartsWith("Big") && !l.Contains("|") && l.EndsWith(filled) == isFull, what); };
        Ok(Desk.Bar(2, ms).Contains("clicked"), "the bar is there"); now("restore on the bar", false); Screen("live-full-left");
        Ok(Desk.Over("Full screen", ms), "the button in the title bar"); Screen("live-full-button"); Desk.Press(ms); now("the button goes full screen", true); Ok(!Desk.IsWindowVisible(Desk.FindWindow(null, "Full screen")), "and is gone there");
        Desk.Bar(2, ms); now("leaving again", false); s.WindowState = System.Windows.Forms.FormWindowState.Maximized; ms(1500); Screen("live-full-maximized"); s.WindowState = System.Windows.Forms.FormWindowState.Normal; ms(1000);
        Desk.Break(ms); now("Ctrl+Alt+Break goes back", true); Desk.Break(ms); now("Ctrl+Alt+Break leaves", false); Desk.Break(ms); now("and back again", true); Screen("live-full-back");
        Desk.Bar(3, ms); ms(2500); Eq(s.WindowState, System.Windows.Forms.FormWindowState.Minimized, "minimize on the bar"); s.Front(); now("back from the taskbar", true); Screen("live-full-again");
        Desk.Bar(1, ms); Wait(12000, () => s.State.StartsWith("ended")); ms(1000); Eq(Desk.Windows(self_), "", "closed on the bar, nothing is left behind"); Screen("live-full-ended");
        big["use multimon"] = "1"; big["selectedmonitors"] = "0"; Store.Pcs.Add(big); File.WriteAllBytes(Path.ChangeExtension(exe, ".json"), Store.Write(Store.Data)); Store.Pcs.Remove(big);
        // by the rule of the shortcut: on this adapter the usual address, which is the one that works
        string here_ = Net.Read().Adapters.First(); big.Address = host; big.Tail = "100.64.0.9"; big.Routes = new List<Route> { new Route { Use = Route.Tail } }; File.WriteAllBytes(Path.ChangeExtension(exe, ".json"), Store.Write(new Data { Pcs = { big } }));
        Process fs = Process.Start(exe, "-big -lan=\"nosuch, " + here_ + "\" -force"); ms(20000); Screen("live-full-shortcut"); Eq(Desk.Windows(fs.Id), "Big - " + Program.Name + filled, "full screen from a shortcut, with all monitors on");

        // two users on one PC, one connection each, with Windows' own entry for the PC holding the second one
        const string win = "TERMSRV/" + host; 
        Action clean = () => { foreach (Process p in mine()) { p.Kill(); p.WaitForExit(5000); } Checker.MakeRoom(new Pc { Address = ip }, Checker.Query(ip, admin).People.Where(p => p.User.StartsWith("rdptest")).ToList(), true); Wait(3000, () => false); };
        Func<string> who = () => string.Join(",", Checker.Query(ip, admin).People.Where(p => p.Active && p.User.StartsWith("rdptest")).Select(p => p.User).OrderBy(u => u));
        clean();
        Pc second = pc.Copy(); second.Id = "second"; second.User = "rdptest2"; second.Name = "Second"; pc.Name = "First"; Store.Pcs.Add(second);
        File.WriteAllBytes(Path.ChangeExtension(exe, ".json"), Store.Write(Store.Data));
        Logins.Put(win, "rdptest1", pass); Logins.Put(win, "rdptest2", pass2);
        foreach (string n in new[] { "first", "second" })
        {
            Process.Start(exe, "-" + n + " -force"); Wait(40000, () => who() != ""); Eq(who(), n == "first" ? "rdptest1" : "rdptest2", n + " signs in as its own user"); clean();
        }
        // both at once. This Windows has room for two people, and the desktop of the build machine is one of them, so one of the two can't stay, and has to say so
        Process.Start(exe, "-first -force"); Process.Start(exe, "-second -force"); Wait(20000, () => false); Wait(35000, () => Desk.IsWindowVisible(Desk.FindWindow(null, Program.Name))); Wait(1000, () => false); Screen("live-both");
        Ok(new[] { "First - " + Program.Name, "Second - " + Program.Name, Program.Name }.Count(n => Desk.IsWindowVisible(Desk.FindWindow(null, n))) >= 2 && mine().Length == 1, "both at once: two windows, or one and why the other is gone");
        Console.WriteLine("both at once: " + Tell(Checker.Query(ip, admin)));
        clean(); Logins.Delete(pc);
        Process.Start(exe, "-first -force"); Wait(20000, () => who() != ""); Screen("live-no-password"); Eq(who(), "", "without its own password it asks, and doesn't sign in as the other user");
        foreach (Process p in mine()) { p.Kill(); p.WaitForExit(5000); }
        Logins.Delete(second); Ok(Logins.Get(win) == null && Logins.Find(pc) == null && Logins.Find(second) == null, "passwords removed");
        Eq(Run(exe, "--stop-checks"), 0, "undo at the end"); Ok(!Directory.Exists(@"C:\Program Files\" + Program.Name) && Helper.Ask(".", here) == null, "nothing of the helper stays");
    }
}
