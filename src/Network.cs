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
    [DataContract]
    public class Category
    {
        public const string Always = "", Network = "network", Tailscale = "tailscale", Adapter = "adapter";

        [DataMember(Order = 0)] public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        [DataMember(Order = 1)] public string Name = "";
        [DataMember(Order = 2)] public string When = Always;
        [DataMember(Order = 3)] public string What = "";            // network or adapter names, separated by commas

        [OnDeserialized]
        void Fix(StreamingContext c)
        {
            if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            Name = Name ?? ""; When = When ?? Always; What = What ?? "";
        }

        public string[] Names { get { return What.Split(',').Select(s => s.Trim()).Where(s => s != "").ToArray(); } }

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
                default: why = ""; return true;
            }
        }

        /// <summary>Windows calls the same network "Home 2" after it has forgotten or doubted it.</summary>
        static bool SameNetwork(string windows, string wanted)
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
