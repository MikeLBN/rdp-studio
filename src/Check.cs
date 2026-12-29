// Who is signed in on the other PC, what the rules say about it, and making room.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace RdpStudio
{
    public class Person
    {
        public int Id;
        public string User = "", Domain = "", Station = "";
        public bool Active;                         // false: signed in, but disconnected
        public bool? Locked;                        // null: Windows doesn't say
        public TimeSpan? Idle;
        public DateTime? Since;
    }

    public class CheckResult
    {
        public bool Reachable, Known, Server, Denied;
        public List<Person> People = new List<Person>();
        public string Problem = "";                 // why it isn't known, in plain words
        public DateTime At = DateTime.Now;
    }

    public enum Act { Connect, Ask, Stop }

    public class Decision
    {
        public Act Act;
        public List<Person> Others = new List<Person>();        // who would be interrupted
        public bool Away;
        public string Room = "windows";
    }

    public static class Rules
    {
        /// <summary>Not knowing is never the same as nobody being there: it always goes by the "can't tell" rule.</summary>
        public static Decision Decide(Pc pc, CheckResult r, string me, bool force = false)
        {
            var d = new Decision { Room = pc["app:room"] };
            if (pc.User != "")
            {
                // a connection with a user name is about that user alone: others are Windows' business, and nobody is disconnected by us
                d.Room = "windows";
                if (force || !pc.On("app:check") || pc.On("app:own")) return d;
                if (!r.Known) { d.Act = Parse(pc["app:whenunknown"]); return d; }
                List<Person> there = r.People.Where(p => p.Active && Own(pc, p)).ToList();
                if (there.Count == 0) return d;
                d.Away = there.All(p => Away(pc, p));
                d.Act = Parse(pc[d.Away ? "app:whenaway" : "app:whenactive"]);
                return d;
            }
            if (force)
            {
                // -force: never asks, and makes room the way this connection is set to
                if (r.Known && !r.Server) d.Others = r.People.Where(p => p.Active && !Same(p, me)).ToList();
                if (d.Others.Count == 0) d.Room = "windows";
                return d;
            }
            if (!pc.On("app:check")) { d.Room = "windows"; return d; }
            if (!r.Known) { d.Act = Parse(pc["app:whenunknown"]); d.Room = "windows"; return d; }
            // someone who is signed in but disconnected loses nothing when another person connects
            List<Person> active = r.People.Where(p => p.Active).ToList();
            if (r.Server || active.Count == 0) { d.Room = "windows"; return d; }       // Windows Server has room for more
            d.Others = active.Where(p => !Same(p, me)).ToList();
            List<Person> count = pc.On("app:own") ? d.Others : active;
            if (count.Count == 0) return d;
            d.Away = count.All(p => Away(pc, p));
            d.Act = Parse(pc[d.Away ? "app:whenaway" : "app:whenactive"]);
            return d;
        }

        static bool Away(Pc pc, Person p)
        {
            return (p.Locked == true && pc.On("app:lockedaway")) || (p.Idle != null && p.Idle.Value.TotalMinutes >= pc.Num("app:idle"));
        }

        static Act Parse(string v) { return v == "connect" ? Act.Connect : v == "stop" ? Act.Stop : Act.Ask; }

        /// <summary>Whether this is the user set up in the connection. More forgiving than Same, because nobody gets disconnected by it.</summary>
        public static bool Own(Pc pc, Person p)
        {
            if (Same(p, pc.User)) return true;
            string user = pc.User.Trim(), domain = "";
            int b = user.IndexOf('\\'), a;
            if (b >= 0) { domain = user.Substring(0, b); user = user.Substring(b + 1); }
            if ((a = user.IndexOf('@')) > 0)
            {
                // an account with an e-mail address: Windows names it after the start of it, often only five letters
                user = user.Substring(0, a);
                return p.User != "" && (p.User.Equals(user, StringComparison.OrdinalIgnoreCase) || p.User.Length == 5 && user.StartsWith(p.User, StringComparison.OrdinalIgnoreCase));
            }
            // the PC written as its address instead of its name
            return new[] { pc.Address, pc.Main ?? "", pc.Tail }.Any(x => x != "" && Pc.HostOf(x).Equals(domain, StringComparison.OrdinalIgnoreCase)) && user.Equals(p.User, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>me is "user", "PC\user", ".\user" or "user@domain".</summary>
        public static bool Same(Person p, string me)
        {
            if (string.IsNullOrEmpty(me) || p.User == "") return false;
            string domain = "", user = me.Trim();
            int b = user.IndexOf('\\'), a = user.IndexOf('@');
            if (b >= 0) { domain = user.Substring(0, b); user = user.Substring(b + 1); }
            else if (a >= 0) { domain = user.Substring(a + 1).Split('.')[0]; user = user.Substring(0, a); }
            if (user.Length > 20) user = user.Substring(0, 20);                      // Windows cuts it there
            return string.Equals(user, p.User, StringComparison.OrdinalIgnoreCase)
                && (domain == "" || domain == "." || p.Domain == "" || string.Equals(domain, p.Domain, StringComparison.OrdinalIgnoreCase));
        }
    }

    public static class Say
    {
        public static string Span(TimeSpan t)
        {
            int m = (int)t.TotalMinutes;
            if (m < 1) return "less than a minute";
            if (m < 60) return m == 1 ? "1 minute" : m + " minutes";
            int h = m / 60, d = h / 24;
            if (h < 24) return h + " h" + (m % 60 == 0 ? "" : " " + m % 60 + " min");
            return (d == 1 ? "1 day" : d + " days") + (h % 24 == 0 ? "" : " " + h % 24 + " h");
        }

        /// <summary>"using it now", "away for 1 h 5 min, screen locked".</summary>
        public static string State(Person p)
        {
            if (!p.Active) return "signed in, disconnected";
            string s = p.Idle == null ? "signed in" : p.Idle.Value.TotalMinutes < 1 ? "using it now" : "away for " + Span(p.Idle.Value);
            return s + (p.Locked == true ? ", locked" : "");
        }

        public static string Status(Pc pc, out string kind)
        {
            CheckResult r = pc.Last;
            kind = "";
            if (pc.Checking) return "Checking…";
            if (r == null) return pc.Address;
            if (!r.Reachable) return "Not answering";
            if (!r.Known) { kind = "unknown"; return "On, can't tell who's signed in"; }
            // a tile with a user name is about that user, one without is about the PC
            List<Person> people = pc.User == "" ? r.People : r.People.Where(x => Rules.Own(pc, x)).ToList();
            Person p = people.OrderByDescending(x => x.Active).FirstOrDefault();
            if (p == null) { kind = "ok"; return pc.User == "" ? "Nobody signed in" : "Not signed in"; }
            kind = p.Active ? "busy" : "ok";
            int more = people.Count - 1;
            return p.User + ", " + State(p) + (more > 0 ? " (+" + more + ")" : "");
        }
    }

    /// <summary>Asks Windows on the other PC, the same way "query user" does.</summary>
    public static class Checker
    {
        public static bool Port(string host, int port, int ms)
        {
            try
            {
                using (var c = new TcpClient(AddressFamily.InterNetworkV6))
                {
                    c.Client.DualMode = true;
                    return c.ConnectAsync(host, port).Wait(ms) && c.Connected;
                }
            }
            catch (Exception) { return false; }
        }

        public static Task<CheckResult> Run(Pc pc)
        {
            string host = pc.Host;
            int port = pc.Port;
            Login login = Logins.For(pc);
            return Task.Run(() =>
            {
                var r = new CheckResult { Reachable = Port(host, port, 3000) };
                if (!r.Reachable) { r.Problem = "It isn't answering on port " + port + ". It may be off, asleep, or have Remote Desktop turned off."; return r; }
                if (!Port(host, 445, 2000)) { r.Problem = "Its firewall doesn't let other PCs ask."; return r; }
                // Windows can take minutes to give up on a PC that goes quiet
                var work = Task.Run(() => Query(host, login));
                if (!work.Wait(15000)) { r.Problem = "It took too long to answer."; return r; }
                if (pc.User != "") work.Result.People.RemoveAll(p => !Rules.Own(pc, p));        // the others are never shown or asked about
                return work.Result;
            });
        }

        /// <summary>Runs as the saved user for that PC, so it works without a domain. No saved password: as the current user.</summary>
        static T As<T>(string host, Login login, Func<T> work)
        {
            if (login == null || login.Password == "") return work();
            string user = login.User, domain = host;
            int b = user.IndexOf('\\');
            if (b >= 0) { domain = user.Substring(0, b) == "." ? host : user.Substring(0, b); user = user.Substring(b + 1); }
            else if (user.IndexOf('@') > 0) domain = null;
            IntPtr token;
            // type 9: this PC keeps acting as itself, only the network sees the other user
            if (!LogonUser(user, domain, login.Password, 9, 3, out token)) throw new Win32Exception();
            try { using (WindowsIdentity.Impersonate(token)) return work(); }
            finally { CloseHandle(token); }
        }

        public static CheckResult Query(string host, Login login)
        {
            var r = new CheckResult { Reachable = true };
            try
            {
                As(host, login, () => { Read(host, r); return 0; });
                r.Known = true;
            }
            catch (Win32Exception e)
            {
                r.People.Clear();
                r.Denied = e.NativeErrorCode == 5 || e.NativeErrorCode == 1326 || e.NativeErrorCode == 1385;
                r.Problem = e.NativeErrorCode == 1326 ? "It didn't accept the saved user name or password."
                    : r.Denied ? "It doesn't let " + (login == null ? "your Windows account" : login.User) + " ask."
                    : e.NativeErrorCode == 1722 || e.NativeErrorCode == 1702 ? "It isn't set up to answer other PCs."
                    : e.Message + " (" + e.NativeErrorCode + ")";
            }
            return r;
        }

        static void Read(string host, CheckResult r)
        {
            IntPtr info;
            if (NetServerGetInfo("\\\\" + host, 101, out info) == 0)
            {
                r.Server = (((ServerInfo)Marshal.PtrToStructure(info, typeof(ServerInfo))).Type & 0x8018) != 0;       // server or domain controller
                NetApiBufferFree(info);
            }
            Open(host, h =>
            {
                IntPtr list; int n;
                if (!WTSEnumerateSessions(h, 0, 1, out list, out n)) throw new Win32Exception();
                try
                {
                    int size = Marshal.SizeOf(typeof(SessionInfo));
                    for (int i = 0; i < n; i++)
                    {
                        var s = (SessionInfo)Marshal.PtrToStructure(list + i * size, typeof(SessionInfo));
                        if (s.State > 5) continue;                                  // listeners and the like
                        Person p = One(h, s.Id);
                        if (p.User == "" && s.State == 0) throw new Win32Exception(5);         // someone is there, but it won't say who
                        if (p.User == "") continue;
                        p.Station = s.Station ?? "";
                        // Windows only knows the last input of remote sessions; for someone at the PC itself, our helper there says
                        if (p.Active && p.Idle == null) p.Idle = Helper.Ask(host, p.Id);
                        r.People.Add(p);
                    }
                }
                finally { WTSFreeMemory(list); }
            });
        }

        static Person One(IntPtr h, int id)
        {
            IntPtr b; int size;
            if (!WTSQuerySessionInformation(h, id, 25, out b, out size)) throw new Win32Exception();          // WTSSessionInfoEx
            try
            {
                var x = (InfoEx)Marshal.PtrToStructure(b, typeof(InfoEx));
                return new Person
                {
                    Id = id, User = x.User ?? "", Domain = x.Domain ?? "", Active = x.State != 4,
                    Locked = x.Flags == 0 ? true : x.Flags == 1 ? false : (bool?)null,
                    // both times come from the other PC, so its clock may be wrong
                    Idle = x.LastInput > 0 && x.Now > 0 ? TimeSpan.FromTicks(Math.Max(0, x.Now - x.LastInput)) : (TimeSpan?)null,
                    Since = x.Logon > 0 ? DateTime.FromFileTime(x.Logon) : (DateTime?)null
                };
            }
            finally { WTSFreeMemory(b); }
        }

        /// <summary>Disconnects or signs out these people. Returns what went wrong, or null.</summary>
        public static string MakeRoom(Pc pc, List<Person> who, bool signOut)
        {
            string host = pc.Host;
            Login login = Logins.For(pc);
            try
            {
                As(host, login, () =>
                {
                    Open(host, h =>
                    {
                        foreach (Person p in who)
                        {
                            Person now = One(h, p.Id);
                            if (now.User != p.User || now.Domain != p.Domain) throw new InvalidOperationException("Someone else has signed in since. Try again.");
                            if (!(signOut ? WTSLogoffSession(h, p.Id, true) : !now.Active || WTSDisconnectSession(h, p.Id, true))) throw new Win32Exception();
                        }
                    });
                    return 0;
                });
                return null;
            }
            catch (Win32Exception e) { return e.NativeErrorCode == 5 ? "That takes an administrator of the other PC." : e.Message; }
            catch (InvalidOperationException e) { return e.Message; }
        }

        static void Open(string host, Action<IntPtr> work)
        {
            IntPtr h = WTSOpenServerEx(host);
            if (h == IntPtr.Zero) throw new Win32Exception();
            try { work(h); } finally { WTSCloseServer(h); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SessionInfo { public int Id; public string Station; public int State; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ServerInfo { public int Platform; public string Name; public int Major, Minor, Type; public string Comment; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InfoEx
        {
            public int Level, Pad, Id, State, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 33)] public string Station;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 21)] public string User;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 18)] public string Domain;
            public long Logon, Connect, Disconnect, LastInput, Now;
            public int BytesIn, BytesOut, FramesIn, FramesOut, CompressedIn, CompressedOut;
        }

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr WTSOpenServerEx(string name);
        [DllImport("wtsapi32.dll")] static extern void WTSCloseServer(IntPtr h);
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool WTSEnumerateSessions(IntPtr h, int zero, int version, out IntPtr list, out int count);
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool WTSQuerySessionInformation(IntPtr h, int id, int what, out IntPtr buffer, out int size);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
        [DllImport("wtsapi32.dll", SetLastError = true)] static extern bool WTSDisconnectSession(IntPtr h, int id, bool wait);
        [DllImport("wtsapi32.dll", SetLastError = true)] static extern bool WTSLogoffSession(IntPtr h, int id, bool wait);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetServerGetInfo(string server, int level, out IntPtr info);
        [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr p);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LogonUser(string user, string domain, string password, int type, int provider, out IntPtr token);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    }

    /// <summary>Runs in the session of whoever signs in to a PC that allows checks, and tells administrators how long nobody touched it.
    /// It sleeps until it is asked.</summary>
    public static class Helper
    {
        const string Task_ = Program.Name + " helper";
        static string PipeName(int session) { return Program.File_ + ".idle." + session; }
        static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Program.Name); } }
        static string Exe { get { return Path.Combine(Folder, Program.File_ + ".exe"); } }

        [StructLayout(LayoutKind.Sequential)] struct LastInput { public int Size; public uint Time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput i);

        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        public static int Serve()
        {
            int session = Process.GetCurrentProcess().SessionId;
            bool first;
            using (new Mutex(true, "Local\\" + PipeName(session), out first))
            {
                if (!first) return 0;
                var who = new PipeSecurity();
                who.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
                who.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
                who.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinRemoteDesktopUsersSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
                SetProcessWorkingSetSize(new IntPtr(-1), new IntPtr(-1), new IntPtr(-1));       // hands back the memory it only needed to start
                while (true)
                {
                    try
                    {
                        using (var pipe = new NamedPipeServerStream(PipeName(session), PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 64, who))
                        {
                            pipe.WaitForConnection();
                            var i = new LastInput { Size = 8 };
                            GetLastInputInfo(ref i);
                            byte[] b = Encoding.ASCII.GetBytes(unchecked((uint)Environment.TickCount - i.Time) + "\n");
                            pipe.Write(b, 0, b.Length);
                            pipe.WaitForPipeDrain();
                        }
                    }
                    catch (IOException) { Thread.Sleep(200); }          // the one asking went away
                }
            }
        }

        /// <summary>Null when there is no helper, or it doesn't answer.</summary>
        public static TimeSpan? Ask(string host, int session)
        {
            try
            {
                using (var pipe = new NamedPipeClientStream(host, PipeName(session), PipeDirection.In, PipeOptions.None, TokenImpersonationLevel.Identification))
                {
                    pipe.Connect(1500);
                    using (var r = new StreamReader(pipe)) { uint ms; return uint.TryParse(r.ReadLine(), out ms) ? TimeSpan.FromMilliseconds(ms) : (TimeSpan?)null; }
                }
            }
            catch (Exception) { return null; }
        }

        static dynamic Tasks()
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            s.Connect();
            return s.GetFolder("\\");
        }

        /// <summary>A copy in Program Files, because it runs for everyone who signs in and so nobody else may be able to change it.</summary>
        public static void Install()
        {
            Remove();
            Directory.CreateDirectory(Folder);
            File.Copy(Updater.ExePath, Exe, true);
            string xml = "<Task version='1.2' xmlns='http://schemas.microsoft.com/windows/2004/02/mit/task'><RegistrationInfo><Description>Tells " + Program.Name + " on your other PCs how long this one hasn't been used.</Description></RegistrationInfo>"
                + "<Triggers><LogonTrigger /></Triggers><Principals><Principal id='u'><GroupId>S-1-5-32-545</GroupId><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>"
                + "<Settings><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd></IdleSettings></Settings>"
                + "<Actions Context='u'><Exec><Command>\"" + System.Security.SecurityElement.Escape(Exe) + "\"</Command><Arguments>--helper</Arguments></Exec></Actions></Task>";
            dynamic task = Tasks().RegisterTask(Task_, xml, 6, null, null, 4, null);
            try { task.RunEx(null, 4, Process.GetCurrentProcess().SessionId, null); } catch (Exception) { }       // else from the next sign-in
        }

        public static void Remove()
        {
            try { Tasks().DeleteTask(Task_, 0); } catch (Exception) { }
            foreach (Process p in Process.GetProcessesByName(Program.File_))
                using (p) try { if (p.MainModule.FileName.Equals(Exe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); } } catch (Exception) { }
            if (File.Exists(Exe)) File.Delete(Exe);
            if (Directory.Exists(Folder) && Directory.GetFileSystemEntries(Folder).Length == 0) Directory.Delete(Folder);
        }
    }

    public class Login { public string User = "", Password = ""; public long Written; }

    /// <summary>Windows Credential Manager. Passwords are never in our file. Windows' own client keeps one sign-in per PC (TERMSRV/pc),
    /// so ours are kept apart, one for each user of a PC. Windows' entry is only read, and only for the user it belongs to.</summary>
    public static class Logins
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Cred { public int Flags, Type; public string Target, Comment; public long Written; public int Size; public IntPtr Blob; public int Persist, Attributes; public IntPtr Attribute; public string Alias, User; }
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredRead(string target, int type, int flags, out IntPtr cred);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredWrite(ref Cred cred, int flags);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredDelete(string target, int type, int flags);
        [DllImport("advapi32.dll")] static extern void CredFree(IntPtr p);

        static string Windows(string host) { return "TERMSRV/" + host; }
        /// <summary>Every name and address of the same PC: Windows remembers a password for each one apart.</summary>
        static string[] Hosts(Pc pc) { return new[] { pc.Host, Pc.HostOf(pc.Main ?? ""), Pc.HostOf(pc.Tail) }.Where(h => h != "").Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); }
        /// <summary>With the port, because behind one address each port can be another PC.</summary>
        static string Own(Pc at) { Pc pc = at.Main == null ? at : new Pc { Address = at.Main, User = at.User }; return (Program.File_ + "/" + pc.Host + (pc.Port == 3389 ? "" : ":" + pc.Port) + "/" + pc.User).ToLowerInvariant(); }

        public static Login Get(string target)
        {
            IntPtr p;
            if (!CredRead(target, 1, 0, out p)) return null;
            try
            {
                var c = (Cred)Marshal.PtrToStructure(p, typeof(Cred));
                var l = new Login { Written = c.Written, User = c.User ?? "", Password = c.Blob == IntPtr.Zero ? "" : Marshal.PtrToStringUni(c.Blob, c.Size / 2) };
                return l.User == "" || l.Password == "" ? null : l;
            }
            finally { CredFree(p); }
        }

        /// <summary>"anna" can be "PC\anna", but "PC\anna" isn't "WORK\anna".</summary>
        public static bool Match(string a, string b)
        {
            int x = a.IndexOf('\\'), y = b.IndexOf('\\');
            if (a.StartsWith(".\\")) { a = a.Substring(2); x = -1; }
            if (b.StartsWith(".\\")) { b = b.Substring(2); y = -1; }
            if (x >= 0 && y < 0) a = a.Substring(x + 1);
            if (y >= 0 && x < 0) b = b.Substring(y + 1);
            return a.Equals(b, StringComparison.OrdinalIgnoreCase);
        }

        static IEnumerable<Pc> Others(Pc pc) { return Store.Pcs.Where(p => p.Id != pc.Id && Hosts(p).Intersect(Hosts(pc), StringComparer.OrdinalIgnoreCase).Any()); }

        /// <summary>Windows' entry for this PC, unless it is another user's. Without a user name here: unless another connection has that user.</summary>
        static Login Shared(Pc pc, out bool someoneElses)
        {
            Login best = null;
            someoneElses = false;
            foreach (string h in Hosts(pc))
            {
                Login l = Get(Windows(h));
                if (l == null) continue;
                if (pc.User != "" ? !Match(pc.User, l.User) : Others(pc).Any(p => p.User != "" && Match(p.User, l.User))) { if (h == pc.Host) someoneElses = true; }
                else if (best == null || l.Written > best.Written) best = l;
            }
            return best;
        }

        /// <summary>True when Windows, left to itself, would sign this connection in as someone else.</summary>
        public static bool Mixed(Pc pc) { bool b; Shared(pc, out b); return b; }

        public static Login Find(Pc pc)
        {
            bool b;
            Login own = pc.User == "" || pc.Host == "" ? null : Get(Own(pc)), shared = Shared(pc, out b);
            return own == null || (shared != null && shared.Written > own.Written) ? shared : own;       // newer there: typed when Windows asked
        }

        /// <summary>Like Find, and keeps a copy of what was only in Windows' entry, before another user takes its place there.</summary>
        public static Login For(Pc pc)
        {
            Login l = Find(pc), own = l == null || pc.User == "" ? l : Get(Own(pc));
            if (l != null && (own == null || own.Password != l.Password)) try { Put(Own(pc), l.User, l.Password); } catch (Win32Exception) { }
            return l;
        }

        public static void Save(Pc pc, string password) { Put(Own(pc), pc.User, password); }

        public static void Put(string target, string user, string password)
        {
            byte[] b = Encoding.Unicode.GetBytes(password);
            IntPtr m = Marshal.AllocHGlobal(Math.Max(1, b.Length));
            try
            {
                Marshal.Copy(b, 0, m, b.Length);
                var c = new Cred { Type = 1, Target = target, User = user, Blob = m, Size = b.Length, Persist = 2 };
                if (!CredWrite(ref c, 0)) throw new Win32Exception();
            }
            finally { for (int i = 0; i < b.Length; i++) Marshal.WriteByte(m, i, 0); Marshal.FreeHGlobal(m); Array.Clear(b, 0, b.Length); }
        }

        public static void Remove(string target) { CredDelete(target, 1, 0); }

        /// <summary>Forgets this user's password for this PC, and no other user's.</summary>
        public static void Delete(Pc pc)
        {
            bool b;
            Login l = Shared(pc, out b);
            foreach (string h in Hosts(pc)) { Login x = Get(Windows(h)); if (l != null && x != null && Match(x.User, l.User)) Remove(Windows(h)); }
            if (pc.User != "") Remove(Own(pc));
        }

        /// <summary>For a connection that is gone, or has another user or address now: forgets its password, unless another connection needs it.</summary>
        public static void Drop(Pc pc, bool gone)
        {
            if (gone && !Others(pc).Any(p => pc.User == "" ? p.User == "" : p.User != "" && Match(p.User, pc.User))) Delete(pc);
            else if (pc.User != "" && Others(pc).All(p => Own(p) != Own(pc))) Remove(Own(pc));
        }
    }

    /// <summary>Run on the PC that should answer: lets administrators on the local network ask who is signed in. Undo puts back what was there.</summary>
    public static class AllowChecks
    {
        const string Rule = Program.Name + " sign-in check", TailscaleRule = Rule + " (Tailscale)";
        const string Ts = @"SYSTEM\CurrentControlSet\Control\Terminal Server", Sys = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
        const string Rpc = "AllowRemoteRPC", Uac = "LocalAccountTokenFilterPolicy";

        public static bool IsAdmin { get { using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); } }

        static dynamic Firewall() { return Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")); }

        /// <summary>The note on our firewall rule remembers the old values, so nothing else is left behind.</summary>
        static string Note()
        {
            try { return (string)Firewall().Rules.Item(Rule).Description; } catch (Exception) { return null; }
        }
        public static bool IsOn { get { return Note() != null; } }

        static string Get(string key, string name)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(key)) { object v = k == null ? null : k.GetValue(name); return v is int ? v.ToString() : "none"; }
        }
        static void Put(string key, string name, string v)
        {
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(key)) if (v == "none") k.DeleteValue(name, false); else k.SetValue(name, int.Parse(v), RegistryValueKind.DWord);
        }

        public static int Apply(bool localAccounts)
        {
            try
            {
                string note = Note() ?? Rpc + "=" + Get(Ts, Rpc) + ";" + Uac + "=" + Get(Sys, Uac);
                dynamic fw = Firewall();
                foreach (string n in new[] { Rule, TailscaleRule }) try { fw.Rules.Remove(n); } catch (Exception) { }
                foreach (bool tail in new[] { false, true })
                {
                    dynamic r = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule"));
                    r.Name = tail ? TailscaleRule : Rule; r.Description = note; r.Protocol = 6; r.LocalPorts = "445"; r.Direction = 1; r.Action = 1; r.Enabled = true;
                    // the local network where Windows trusts it, and Tailscale's own addresses
                    if (tail) { r.LocalAddresses = "100.64.0.0/10,fd7a:115c:a1e0::/48"; r.RemoteAddresses = "100.64.0.0/10,fd7a:115c:a1e0::/48"; r.Profiles = 7; }
                    else { r.RemoteAddresses = "LocalSubnet"; r.Profiles = 3; }
                    fw.Rules.Add(r);
                }
                Put(Ts, Rpc, "1");
                if (localAccounts) Put(Sys, Uac, "1");
                Helper.Install();
                return 0;
            }
            catch (Exception) { return 1; }
        }

        public static int Undo()
        {
            try
            {
                string note = Note();
                if (note == null) return 0;
                foreach (string s in note.Split(';'))
                {
                    string[] p = s.Split('=');
                    if (p.Length == 2 && p[0] == Rpc) Put(Ts, Rpc, p[1]);
                    if (p.Length == 2 && p[0] == Uac) Put(Sys, Uac, p[1]);
                }
                Helper.Remove();
                foreach (string n in new[] { Rule, TailscaleRule }) Firewall().Rules.Remove(n);
                return 0;
            }
            catch (Exception) { return 1; }
        }

        /// <summary>True: done. False: the user said no to Windows' question.</summary>
        public static bool Elevate(string args)
        {
            try
            {
                using (Process p = Process.Start(new ProcessStartInfo(Updater.ExePath, args) { Verb = "runas", UseShellExecute = true }))
                {
                    p.WaitForExit();
                    if (p.ExitCode != 0) throw new InvalidOperationException("Windows didn't accept the change.");
                    return true;
                }
            }
            catch (Win32Exception e) { if (e.NativeErrorCode == 1223) return false; throw; }
        }
    }
}
