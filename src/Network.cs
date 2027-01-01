// Categories and their conditions: which network this PC is on, and whether Tailscale or another VPN is connected.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace RdpStudio
{
    /// <summary>One line of a rule: on this network, use that address.</summary>
    [DataContract]
    public class Route
    {
        public const string Usual = "pc", Tail = "tail";
        [DataMember(Order = 0)] public string On = "";              // network or adapter names, separated by commas; empty: otherwise
        [DataMember(Order = 1)] public string Use = Usual;

        [OnDeserialized]
        void Fix(StreamingContext c) { On = On ?? ""; Use = Use ?? Usual; }

        public static List<Route> Copy(List<Route> l) { return l == null ? null : l.Select(r => new Route { On = r.On, Use = r.Use }).ToList(); }
        public static string[] Split(string names) { return names.Split(',').Select(s => s.Trim()).Where(s => s != "").ToArray(); }

        /// <summary>Here by its own address, elsewhere over Tailscale.</summary>
        public static List<Route> Default() { return new List<Route> { new Route { On = Net.Now.Networks.FirstOrDefault() ?? "" }, new Route { Use = Tail } }; }

        /// <summary>The first line that fits now, or null.</summary>
        public static Route Pick(List<Route> rule, Net net, out string why)
        {
            why = "";
            foreach (Route r in rule)
            {
                if (r.On == "") { if (r.Use == "") break; return r; }
                string hit = Split(r.On).FirstOrDefault(n => net.Networks.Any(x => Category.SameNetwork(x, n)) || net.Adapters.Contains(n, StringComparer.OrdinalIgnoreCase));
                if (hit != null) { why = "Connected to " + hit; return r; }
            }
            why = "Not connected to " + string.Join(" or ", rule.SelectMany(r => Split(r.On)).Distinct(StringComparer.OrdinalIgnoreCase));
            return null;
        }
    }

    /// <summary>How a connection reaches its PC right now.</summary>
    public class Way
    {
        public bool Ok = true, Start;               // Start: Tailscale has to be started first
        public string Why = "", Address;

        /// <summary>rule: a shortcut's own one. Otherwise the connection's, otherwise its category's.</summary>
        public static Way Of(Pc pc, List<Route> rule = null)
        {
            var w = new Way { Address = pc.Address };
            Category c = Store.CategoryOf(pc);
            rule = rule ?? pc.Routes ?? (c != null && c.When == Category.Rule ? c.Routes : null);
            if (rule == null) { w.Ok = c == null || c.Available(Net.Now, out w.Why); return w; }
            Route r = Route.Pick(rule, Net.Now, out w.Why);
            if (r == null) { w.Ok = false; return w; }
            if (r.Use != Route.Tail) return w;
            if (pc.Tail == "") { w.Ok = false; w.Why = "No Tailscale address yet"; return w; }
            if (!Net.Now.Tailscale && !Tailscale.Installed) { w.Ok = false; w.Why = "Tailscale isn't installed"; return w; }
            w.Address = pc.Tail; w.Start = !Net.Now.Tailscale; w.Why = w.Start ? "Starts Tailscale first" : "Over Tailscale";
            return w;
        }
    }

    [DataContract]
    public class Category
    {
        public const string Always = "", Network = "network", Tailscale = "tailscale", Adapter = "adapter", Rule = "rule";

        [DataMember(Order = 0)] public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        [DataMember(Order = 1)] public string Name = "";
        [DataMember(Order = 2)] public string When = Always;
        [DataMember(Order = 3)] public string What = "";            // network or adapter names, separated by commas

        [DataMember(Order = 4)] public List<Route> Routes = new List<Route>();       // for Rule: which address its PCs are reached by

        [DataMember(Order = 5)] public string Icon = "";            // one of Icons, or "" for the one that fits When

        public static readonly string[] Icons = { "Folder", "Home", "Briefcase", "Building", "Shop", "Server", "Pc", "Laptop", "TV", "Games", "People", "Globe", "Connect", "Cloud", "Wrench", "Star" };
        public static string IconFor(string icon, string when) { return Icons.Contains(icon) ? icon : when == Network ? "Globe" : when == Always ? "Folder" : "Connect"; }
        /// <summary>The name of its icon in theme.xaml.</summary>
        public string IconKey { get { return "i" + IconFor(Icon, When); } }

        [OnDeserialized]
        void Fix(StreamingContext c)
        {
            if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            Icon = Icon ?? ""; Name = Name ?? ""; When = When ?? Always; What = What ?? ""; Routes = Routes ?? new List<Route>();
        }

        public string[] Names { get { return Route.Split(What); } }

        /// <summary>Whether its PCs can be used now, and why (or why not).</summary>
        public bool Available(Net net, out string why)
        {
            string any = string.Join(" or ", Names), hit;
            switch (When)
            {
                case Network:
                    hit = Names.FirstOrDefault(n => net.Networks.Any(x => SameNetwork(x, n)));
                    why = hit != null ? "Connected to " + hit : "Not connected to " + any;
                    return hit != null;
                case Tailscale:
                    why = net.Tailscale ? "Tailscale is connected" : "Tailscale isn't connected";
                    return net.Tailscale;
                case Adapter:
                    hit = Names.FirstOrDefault(n => net.Adapters.Contains(n, StringComparer.OrdinalIgnoreCase));
                    why = hit != null ? hit + " is connected" : any + " isn't connected";
                    return hit != null;
                case Rule:
                    Route r = Route.Pick(Routes, net, out why);
                    if (r == null) return false;
                    if (r.Use != Route.Tail) return true;
                    bool can = net.Tailscale || RdpStudio.Tailscale.Installed;
                    why = net.Tailscale ? "Over Tailscale" : can ? "Starts Tailscale when needed" : "Tailscale isn't installed";
                    return can;
                default: why = ""; return true;
            }
        }

        /// <summary>Windows calls the same network "Home 2" after it has forgotten or doubted it.</summary>
        public static bool SameNetwork(string windows, string wanted)
        {
            return Regex.IsMatch(windows, "^" + Regex.Escape(wanted) + @"( \d+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
    }

    /// <summary>What this PC is connected to right now.</summary>
    public class Net
    {
        public List<string> Networks = new List<string>(), Adapters = new List<string>();
        public bool Tailscale;

        public static Net Now = new Net();
        public static event Action Changed;
        static Dispatcher ui;
        static int turn;

        /// <summary>Windows tells us when something changes; nothing runs in between.</summary>
        public static void Start()
        {
            ui = Dispatcher.CurrentDispatcher;
            NetworkChange.NetworkAddressChanged += (s, e) => Look();
            NetworkChange.NetworkAvailabilityChanged += (s, e) => Look();
            Look();
        }

        /// <summary>Looks a few times, because Windows needs a moment to work out which network it is on.</summary>
        static async void Look()
        {
            int mine = System.Threading.Interlocked.Increment(ref turn);
            foreach (int wait in new[] { 0, 1500, 4000, 10000 })
            {
                await Task.Delay(wait).ConfigureAwait(false);
                if (mine != turn) return;
                Net n = await Task.Run(() => Read()).ConfigureAwait(false);
                if (mine != turn) return;
                await ui.InvokeAsync(() =>
                {
                    bool same = n.Tailscale == Now.Tailscale && n.Networks.SequenceEqual(Now.Networks) && n.Adapters.SequenceEqual(Now.Adapters);
                    Now = n;
                    if (!same && Changed != null) Changed();
                });
            }
        }

        public static Net Read()
        {
            var n = new Net { Networks = Known(1) };
            foreach (NetworkInterface i in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (i.OperationalStatus != OperationalStatus.Up || i.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                n.Adapters.Add(i.Name);
                // the adapter can stay when Tailscale is stopped, but its 100.64.0.0/10 address goes away
                if (i.Description.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) >= 0 || i.Name.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) >= 0)
                    n.Tailscale |= i.GetIPProperties().UnicastAddresses.Any(a =>
                    {
                        byte[] b = a.Address.GetAddressBytes();
                        return a.Address.AddressFamily == AddressFamily.InterNetwork && b[0] == 100 && (b[1] & 0xC0) == 64;
                    });
            }
            n.Networks.Sort(); n.Adapters.Sort();
            return n;
        }

        /// <summary>Network names as Windows' settings show them: 1 = connected now, 3 = all it knows. Works for Wi-Fi and cable, and doesn't need the location permission.</summary>
        public static List<string> Known(int which)
        {
            var names = new List<string>();
            try
            {
                dynamic list = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
                foreach (dynamic n in (IEnumerable)list.GetNetworks(which)) names.Add((string)n.GetName());
            }
            catch (Exception) { }           // the service is off: no names
            return names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
}
