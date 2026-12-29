// Starting from a shortcut: what the command line means, one running copy, and making the shortcut itself.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace RdpStudio
{
    /// <summary>RDPStudio.exe -mediapc -lan="Home" -force: by its own address on Home, over Tailscale elsewhere.</summary>
    public class Command
    {
        public string Name = "";                    // the connection, empty: just open the catalog
        public List<Route> Rule;                    // which address to use, when the shortcut has its own rule
        public bool Force;                          // whoever is signed in there, don't ask

        static readonly string[] Own = { "force", "connect", "updated", "lan", "tailscale" };

        public static Command Parse(string[] args)
        {
            var c = new Command();
            string via = null;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].Trim(), word = a.TrimStart('-');
                bool dash = a.StartsWith("-");
                if (dash && word.Equals("force", StringComparison.OrdinalIgnoreCase)) c.Force = true;
                else if (dash && word.Equals("updated", StringComparison.OrdinalIgnoreCase)) { }
                else if (dash && word.Equals("connect", StringComparison.OrdinalIgnoreCase)) { if (i + 1 < args.Length) c.Name = args[++i].Trim(); }
                else if (dash && (word + "=").StartsWith("lan=", StringComparison.OrdinalIgnoreCase))
                {
                    via = word;
                    c.Rule = new List<Route> { new Route { On = word.Length > 4 ? word.Substring(4).Trim(' ', '"') : "" } };
                    if (c.Rule[0].On != "") c.Rule.Add(new Route { Use = Route.Tail });
                }
                else if (dash && word.Equals("tailscale", StringComparison.OrdinalIgnoreCase)) { via = word; c.Rule = new List<Route> { new Route { Use = Route.Tail } }; }
                else c.Name = (c.Name + " " + word).Trim();                 // "-media pc" without quotes comes in two pieces
            }
            if (c.Name == "" && via != null) { c.Name = via; c.Rule = null; }        // a connection called "LAN"
            return c;
        }

        /// <summary>What counts when names are compared: "Media PC", "media-pc" and "mediapc" are the same.</summary>
        public static string Short(string name)
        {
            return new string(name.ToLowerInvariant().Where(x => char.IsLetterOrDigit(x) || x == '.' || x == ':').ToArray());
        }

        /// <summary>Every connection the name fits best: the exact name first, then without spaces and punctuation, then the address.</summary>
        public static List<Pc> Find(IEnumerable<Pc> pcs, string name)
        {
            var tries = new Func<Pc, bool>[]
            {
                p => p.Id == name,
                p => p.Title.Equals(name, StringComparison.CurrentCultureIgnoreCase),
                p => Short(name) != "" && Short(p.Title) == Short(name),
                p => p.Address.Equals(name, StringComparison.OrdinalIgnoreCase) || (p.Tail != "" && p.Tail.Equals(name, StringComparison.OrdinalIgnoreCase))
            };
            return tries.Select(t => pcs.Where(t).ToList()).FirstOrDefault(l => l.Count > 0) ?? new List<Pc>();
        }

        /// <summary>The shortest command line that means this connection and no other.</summary>
        public static string For(Pc pc, IEnumerable<Pc> pcs, bool force, string via = "")
        {
            string s = Short(pc.Title), a;
            if (s != "" && !Own.Contains(s) && Find(pcs, s).Count == 1 && Find(pcs, s)[0] == pc) a = "-" + s;
            else if (!pc.Title.Contains("\"") && Find(pcs, pc.Title).Count == 1) a = "-connect \"" + pc.Title + "\"";
            else a = "-connect " + pc.Id;
            return a + (via == "" ? "" : " " + via) + (force ? " -force" : "");
        }
    }

    /// <summary>One copy per folder: two would write over each other's list of PCs. A second start hands its command line to the first.</summary>
    public static class Single
    {
        static Mutex mutex;
        static string Name
        {
            get
            {
                using (var h = SHA256.Create())
                    return Program.File_ + ".app." + System.Diagnostics.Process.GetCurrentProcess().SessionId + "." + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(Updater.ExePath.ToLowerInvariant())), 0, 6).Replace("-", "");
            }
        }
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);

        /// <summary>True: this is the only copy and it goes on. False: the running one took over.</summary>
        public static bool First(string[] args, int wait)
        {
            try
            {
                bool made;
                mutex = new Mutex(true, "Local\\" + Name, out made);
                if (made) return true;
                try { if (mutex.WaitOne(wait)) return true; } catch (AbandonedMutexException) { return true; }
                AllowSetForegroundWindow(-1);
                using (var pipe = new NamedPipeClientStream(".", Name, PipeDirection.Out))
                {
                    pipe.Connect(3000);
                    byte[] b = Encoding.UTF8.GetBytes(string.Join("\n", args));
                    pipe.Write(b, 0, b.Length);
                }
                return false;
            }
            catch (Exception) { return true; }                               // the other one can't be reached: better two than none
        }

        public static void Listen(Action<string[]> take)
        {
            var t = new Thread(() =>
            {
                var who = new PipeSecurity();
                who.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
                while (true)
                {
                    try
                    {
                        using (var pipe = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None, 4096, 0, who))
                        {
                            pipe.WaitForConnection();
                            using (var r = new StreamReader(pipe, Encoding.UTF8)) take(r.ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
                        }
                    }
                    catch (IOException) { Thread.Sleep(300); }
                    catch (UnauthorizedAccessException) { return; }
                }
            });
            t.IsBackground = true;
            t.Start();
        }
    }

    public static class Shortcut
    {
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLink
        {
            void _1(); void _2(); void _3(); void _4();
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void _6();
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
            void _8();
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
            void _10(); void _11(); void _12(); void _13(); void _14();
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int index);
            void _16(); void _17();
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
        }

        public static void Create(string file, string arguments, string about)
        {
            var link = (IShellLink)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
            link.SetPath(Updater.ExePath);
            link.SetArguments(arguments);
            link.SetWorkingDirectory(Path.GetDirectoryName(Updater.ExePath));
            link.SetIconLocation(Updater.ExePath, 0);
            link.SetDescription(about);
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(file, true);
        }
    }
}
