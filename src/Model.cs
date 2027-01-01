// The list of PCs, their settings and where they're kept: one file next to the program.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace RdpStudio
{
    [DataContract]
    public class Pc
    {
        public const string DefaultsId = "defaults";
        [DataMember(Order = 0)] public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        [DataMember(Order = 1)] public string Name = "";
        [DataMember(Order = 2)] public string Address = "";
        [DataMember(Order = 3)] public string User = "";
        [DataMember(Order = 5)] public string Category = "";
        [DataMember(Order = 6)] public string Tail = "";                 // the same PC's address over Tailscale
        [DataMember(Order = 7, EmitDefaultValue = false)] public List<Route> Routes;               // its own rule for the address; null: its category's
        /// <summary>Only what differs from the defaults.</summary>
        [DataMember(Order = 4)] public Dictionary<string, string> Set = new Dictionary<string, string>();

        public string Main;                         // set on a copy that uses another address: the usual one, which passwords are kept under
        public CheckResult Last;                    // the latest answer, not saved
        public bool Checking;
        public string Asked;                        // the address the latest answer is about

        public Pc Copy()
        {
            return new Pc { Id = Id, Name = Name, Address = Address, User = User, Category = Category, Tail = Tail, Main = Main, Routes = Route.Copy(Routes), Set = new Dictionary<string, string>(Set) };
        }
        public void Take(Pc p) { Name = p.Name; Address = p.Address; User = p.User; Category = p.Category; Tail = p.Tail; Routes = Route.Copy(p.Routes); Set = new Dictionary<string, string>(p.Set); }

        /// <summary>The same connection by another address. It keeps its options, its password and its place in the catalog.</summary>
        public Pc At(string address)
        {
            Pc p = Copy(); p.Last = Last;
            if (address != Address) { p.Main = Main ?? Address; p.Address = address; }
            return p;
        }

        public bool IsDefaults { get { return Id == DefaultsId; } }
        public string Title { get { return Name != "" ? Name : Main ?? Address; } }

        /// <summary>The computer without the port. Handles name:port, 1.2.3.4:port and [ipv6]:port.</summary>
        public string Host { get { return HostOf(Address); } }
        public static string HostOf(string address)
        {
            {
                string a = address.Trim();
                if (a.StartsWith("[")) { int e = a.IndexOf(']'); return e > 0 ? a.Substring(1, e - 1) : a; }
                int c = a.IndexOf(':');
                return c >= 0 && a.LastIndexOf(':') == c ? a.Substring(0, c) : a;
            }
        }
        public int Port
        {
            get
            {
                string a = Address.Trim(), rest = a.StartsWith("[") ? a.Substring(a.IndexOf(']') + 1) : a;
                int c = rest.LastIndexOf(':'), n;
                return c >= 0 && rest.IndexOf(':') == c && int.TryParse(rest.Substring(c + 1), out n) && n > 0 && n < 65536 ? n : 3389;
            }
        }

        /// <summary>This PC's own value, else the one for every PC, else the built-in one.</summary>
        public string this[string key]
        {
            get
            {
                Opt o = Options.Get(key);
                string v;
                if (Set.TryGetValue(key, out v) && (v = o.Clean(v)) != null) return v;
                if (!IsDefaults && Store.Defaults.Set.TryGetValue(key, out v) && (v = o.Clean(v)) != null) return v;
                return o.Def;
            }
            set
            {
                Set.Remove(key);
                string v = Options.Get(key).Clean(value);
                if (v != null && v != this[key]) Set[key] = v;
            }
        }
        public bool On(string key) { return this[key] == "1"; }
        public int Num(string key) { return int.Parse(this[key]); }

        [OnDeserialized]
        void Fix(StreamingContext c)
        {
            if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            Name = Name ?? ""; Address = Address ?? ""; User = User ?? ""; Category = Category ?? ""; Tail = Tail ?? "";
            var known = new Dictionary<string, string>();
            foreach (var p in Set ?? known) if (Options.Get(p.Key) != null) known[p.Key] = p.Value;
            Set = known;
        }
    }

    [DataContract]
    public class Data
    {
        [DataMember(Order = 0)] public Pc Defaults = new Pc { Id = Pc.DefaultsId };
        [DataMember(Order = 1)] public List<Pc> Pcs = new List<Pc>();
        [DataMember(Order = 2)] public List<Category> Categories = new List<Category>();
        [DataMember(Order = 3)] public double Width;
        [DataMember(Order = 4)] public double Height;
        [DataMember(Order = 5)] public bool Collapsed;              // the sidebar shows only icons
    }

    public static class Store
    {
        public static Data Data = new Data();
        public static Pc Defaults { get { return Data.Defaults; } }
        public static List<Pc> Pcs { get { return Data.Pcs; } }
        public static List<Category> Categories { get { return Data.Categories; } }
        public static Category CategoryOf(Pc pc) { return Categories.FirstOrDefault(c => c.Id == pc.Category); }
        /// <summary>The name on the tile, with the user when another connection has the same name.</summary>
        public static string Label(Pc pc) { return pc.User != "" && Pcs.Any(p => p.Id != pc.Id && p.Title == pc.Title) ? pc.Title + " (" + pc.User + ")" : pc.Title; }
        public static string Problem;
        public static string FilePath { get { return Path.Combine(Path.GetDirectoryName(Updater.ExePath), Program.File_ + ".json"); } }

        static DataContractJsonSerializer Json() { return new DataContractJsonSerializer(typeof(Data), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }); }

        public static void Load()
        {
            if (!File.Exists(FilePath)) return;
            try { Data = Parse(File.ReadAllBytes(FilePath)); }
            catch (Exception e)
            {
                // never write over a file that couldn't be read
                string kept = FilePath + ".damaged-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(FilePath, kept, true);
                Problem = e.Message + "\n\nThe file was kept as " + Path.GetFileName(kept) + ".";
            }
        }

        public static Data Parse(byte[] json)
        {
            Data d;
            using (var m = new MemoryStream(json)) d = (Data)Json().ReadObject(m);
            d.Defaults = d.Defaults ?? new Pc();
            d.Defaults.Id = Pc.DefaultsId;
            d.Categories = (d.Categories ?? new List<Category>()).Where(c => c != null).ToList();
            d.Pcs = (d.Pcs ?? new List<Pc>()).Where(p => p != null).ToList();
            return d;
        }

        public static byte[] Write(Data d)
        {
            using (var m = new MemoryStream())
            {
                using (var w = JsonReaderWriterFactory.CreateJsonWriter(m, Encoding.UTF8, false, true, "  ")) Json().WriteObject(w, d);
                return m.ToArray();
            }
        }

        public static void Save()
        {
            string fresh = FilePath + ".new";
            File.WriteAllBytes(fresh, Write(Data));
            if (File.Exists(FilePath)) File.Replace(fresh, FilePath, null); else File.Move(fresh, FilePath);
        }
    }

    /// <summary>Reads and writes the .rdp files of Windows' own client.</summary>
    public static class RdpFile
    {
        public static string Write(Pc pc)
        {
            var b = new StringBuilder();
            Action<string, string> s = (k, v) => { if (v != "") b.AppendLine(k + ":s:" + v); }, i = (k, v) => b.AppendLine(k + ":i:" + v);
            s("full address", pc.Address.Trim());
            s("username", pc.User);
            int w, h;
            if (Size(pc["app:size"], out w, out h)) { i("desktopwidth", w.ToString()); i("desktopheight", h.ToString()); }
            foreach (Opt o in Options.All.Where(o => o.InRdpFile))
            {
                string v = pc[o.Key];
                if (o.Key == "camerastoredirect" || o.Key == "devicestoredirect") s(o.Key, v == "1" ? "*" : "");
                else if (o.Key == "desktopscalefactor") { if (v != "0") i(o.Key, v); }
                else if (o.IsText) s(o.Key, v);
                else i(o.Key, v);
            }
            bool auto = pc["connection type"] == "7";
            i("networkautodetect", auto ? "1" : "0");
            i("bandwidthautodetect", "1");
            if (pc["gatewayusagemethod"] != "0") i("gatewayprofileusagemethod", "1");
            return b.ToString();
        }

        /// <summary>The file may come from anyone, so it can't switch on sharing that is off by default here: those are listed in asks.</summary>
        public static Pc Read(string text, out List<string> asks)
        {
            var pc = new Pc();
            asks = new List<string>();
            string w = null, h = null, drives = null;
            foreach (string line in text.Split('\n'))
            {
                string[] p = line.Trim().Split(new[] { ':' }, 3);
                if (p.Length < 3) continue;
                string key = p[0].Trim().ToLowerInvariant(), v = p[2].Trim();
                if (key == "full address") pc.Address = v;
                else if (key == "username") pc.User = v;
                else if (key == "desktopwidth") w = v;
                else if (key == "desktopheight") h = v;
                else if (key == "drivestoredirect") drives = v;
                else
                {
                    Opt o = Options.Get(key);
                    if (o == null || !o.InRdpFile) continue;
                    if (key == "camerastoredirect" || key == "devicestoredirect") v = v == "" ? "0" : "1";
                    if (o.Kind == Kind.Switch && o.Page == Options.Devices && v == "1" && o.Def == "0") { asks.Add(o.Title); continue; }
                    pc[key] = v;
                }
            }
            if (!string.IsNullOrEmpty(drives)) asks.Insert(0, Options.Get("drivestoredirect").Title);
            if (w != null && h != null) pc["app:size"] = w + "x" + h;
            return pc;
        }

        public static bool Size(string s, out int w, out int h)
        {
            w = h = 0;
            string[] p = s.ToLowerInvariant().Split('x', '×', '*');
            return p.Length == 2 && int.TryParse(p[0].Trim(), out w) && int.TryParse(p[1].Trim(), out h) && w >= 200 && w <= 8192 && h >= 200 && h <= 8192;
        }
    }
}
