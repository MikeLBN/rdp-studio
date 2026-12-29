// Every option the app shows: what it's called, what it does, its .rdp name and its default.
using System;
using System.Collections.Generic;
using System.Linq;

namespace RdpStudio
{
    public enum Kind { Switch, Inverted, Choice, Number, Text, Drives }

    public class Opt
    {
        /// <summary>The name in an .rdp file. Names that start with "app:" are ours and never go into one.</summary>
        public string Key, Page, Title, Sub, Def, Hint, Unit;
        public Kind Kind;
        public bool Hidden;                         // not in Windows' own Remote Desktop window
        public int Min, Max;
        public string[] Choices;                    // value, text, value, text...
        public bool InRdpFile { get { return !Key.StartsWith("app:"); } }
        public bool IsText { get { return Kind == Kind.Text || Kind == Kind.Drives; } }

        public bool Matches(string find)
        {
            string all = Title + " " + Sub + " " + Key + " " + (Choices == null ? "" : string.Join(" ", Choices));
            return find.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(w => all.IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0);
        }

        /// <summary>The value if it makes sense for this option, otherwise null.</summary>
        public string Clean(string v)
        {
            if (v == null) return null;
            v = v.Trim();
            int n;
            switch (Kind)
            {
                case Kind.Switch: case Kind.Inverted: return v == "0" || v == "1" ? v : null;
                case Kind.Choice: for (int i = 0; i < Choices.Length; i += 2) if (Choices[i] == v) return v; return null;
                case Kind.Number: return int.TryParse(v, out n) ? Math.Max(Min, Math.Min(Max, n)).ToString() : null;
                default: return v.Replace("\r", "").Replace("\n", "");
            }
        }
    }

    public static class Options
    {
        public const string Check = "Sign-in check", Display = "Display", Devices = "Devices", Speed = "Performance", Security = "Security", Connection = "Connection";
        public static readonly string[] Pages = { Check, Display, Devices, Speed, Security, Connection };
        public static readonly List<Opt> All = new List<Opt>();
        static readonly Dictionary<string, Opt> byKey = new Dictionary<string, Opt>(StringComparer.OrdinalIgnoreCase);
        static string page;

        public static Opt Get(string key) { Opt o; return byKey.TryGetValue(key, out o) ? o : null; }

        static Opt Add(Kind kind, string key, string def, string title, string sub, bool hidden = false)
        {
            var o = new Opt { Kind = kind, Key = key, Def = def, Title = title, Sub = sub, Hidden = hidden, Page = page };
            All.Add(o); byKey[key] = o;
            return o;
        }
        static void Switch(string key, bool def, string title, string sub, bool hidden = false) { Add(Kind.Switch, key, def ? "1" : "0", title, sub, hidden); }
        static void Inverted(string key, string title) { Add(Kind.Inverted, key, "0", title, ""); }
        static void Choice(string key, string def, string title, string sub, bool hidden, params string[] choices) { Add(Kind.Choice, key, def, title, sub, hidden).Choices = choices; }
        static void Number(string key, int def, int min, int max, string unit, string title, string sub, bool hidden) { Opt o = Add(Kind.Number, key, def.ToString(), title, sub, hidden); o.Min = min; o.Max = max; o.Unit = unit; }
        static void Text(string key, string hint, string title, string sub, bool hidden) { Add(Kind.Text, key, "", title, sub, hidden).Hint = hint; }

        static Options()
        {
            page = Check;
            Switch("app:check", true, "Check who is signed in first", "Asks the other PC before connecting. Windows itself connects first and asks later.", true);
            Number("app:idle", 60, 1, 10080, "minutes", "Count them as away after", "How long without a key press or mouse move.", true);
            Choice("app:whenaway", "connect", "When they're away", "Someone is signed in, but hasn't touched the PC for that long.", true, "connect", "Connect without asking", "ask", "Ask me", "stop", "Don't connect");
            Choice("app:whenactive", "ask", "When they're using it", "Someone was there more recently, or Windows doesn't say when.", true, "ask", "Ask me", "connect", "Connect without asking", "stop", "Don't connect");
            Choice("app:whenunknown", "ask", "When it can't tell", "The other PC doesn't answer the question.", true, "ask", "Ask me", "connect", "Connect without asking", "stop", "Don't connect");
            Choice("app:room", "disconnect", "How to make room", "Disconnecting keeps their programs open for when they come back. Signing out closes everything, and unsaved work is lost.", true,
                "disconnect", "Disconnect them", "signout", "Sign them out", "windows", "Let Windows ask them");
            Switch("app:own", true, "Take over my own session without asking", "Signing in as the same user continues where that session was, so nothing is lost.", true);
            Switch("app:lockedaway", false, "Count a locked screen as away", "", true);

            page = Display;
            Choice("screen mode id", "2", "Open as", "Ctrl+Alt+Break switches while connected.", false, "2", "Full screen", "1", "Window");
            Text("app:size", "Fits my screen", "Window size", "Width x height, for example 1600x900.", false);
            Switch("use multimon", false, "Use all my monitors", "In full screen.");
            Text("selectedmonitors", "All", "Use only some monitors", "Their numbers, main one first, for example 1,0. They have to be next to each other. Needs \"Use all my monitors\".", true);
            Switch("dynamic resolution", true, "Follow the window size", "Changes the resolution of the remote PC when the window is resized. Needs Windows 8.1 or newer there.", true);
            Switch("smart sizing", false, "Scale the picture to the window", "Shrinks or stretches it instead of showing scroll bars.", true);
            Choice("desktopscalefactor", "0", "Text and app size", "Scaling on the remote PC.", true, "0", "Same as here", "100", "100%", "125", "125%", "150", "150%", "175", "175%", "200", "200%", "250", "250%", "300", "300%", "400", "400%", "500", "500%");
            Choice("session bpp", "32", "Colors", "", false, "32", "Highest quality (32 bit)", "24", "True color (24 bit)", "16", "High color (16 bit)", "15", "High color (15 bit)");
            Switch("displayconnectionbar", true, "Connection bar in full screen", "The bar at the top with the PC's name.");
            Switch("pinconnectionbar", false, "Keep the bar visible", "Off: it slides away until the mouse touches the top edge.", true);

            page = Devices;
            Switch("redirectclipboard", true, "Clipboard", "Copy and paste between both PCs, files too.");
            Add(Kind.Drives, "drivestoredirect", "", "Drives", "The remote PC can read and change everything on them.");
            Switch("redirectprinters", true, "Printers", "Print from there on the printers here.");
            Choice("audiomode", "0", "Play sound", "", false, "0", "On this PC", "1", "On the remote PC", "2", "Nowhere");
            Choice("audioqualitymode", "0", "Sound quality", "", true, "0", "Automatic", "1", "Medium", "2", "Uncompressed");
            Switch("audiocapturemode", false, "Microphone", "Let the remote PC record from it.");
            Switch("camerastoredirect", false, "Cameras", "Let the remote PC use them.");
            Choice("keyboardhook", "2", "Send Alt+Tab and Windows key to", "", false, "2", "The remote PC, in full screen", "1", "The remote PC, always", "0", "This PC");
            Switch("redirectsmartcards", true, "Smart cards and Windows Hello for Business", "");
            Switch("devicestoredirect", false, "Phones, players and cameras", "Plug and Play devices that Remote Desktop supports.");
            Switch("redirectcomports", false, "Serial and parallel ports", "");
            Switch("redirectposdevices", false, "Point of service devices", "Bar code scanners and receipt printers that use Microsoft POS for .NET.", true);
            Switch("redirectlocation", false, "Location", "Let the remote PC see where this one is.");
            Switch("app:relativemouse", false, "Mouse mode for 3D apps and games", "Sends mouse movement instead of position. Needs Windows 11 24H2 here.", true);
            Switch("app:ignoremouse", false, "Don't let the remote PC move my mouse", "Ignores programs there that jump the pointer around.", true);

            page = Speed;
            Choice("connection type", "7", "Connection", "Sets how much Windows holds back. Automatic ignores the switches for looks below.", false, "7", "Automatic", "6", "LAN", "5", "WAN", "4", "Fast broadband", "3", "Satellite", "2", "Slow broadband", "1", "Modem");
            Inverted("disable wallpaper", "Desktop background");
            Switch("allow font smoothing", true, "Smooth fonts", "");
            Switch("allow desktop composition", true, "Transparency and window effects", "");
            Inverted("disable full window drag", "Show windows while dragging");
            Inverted("disable menu anims", "Menu and window animation");
            Inverted("disable themes", "Visual styles");
            Switch("bitmapcachepersistenable", true, "Keep pictures between sessions", "Faster next time. Windows stores them in your user folder.");
            Switch("compression", true, "Compress data", "On a fast LAN, off saves a little processor time.", true);
            Switch("videoplaybackmode", true, "Efficient video", "Sends videos as video instead of a stream of pictures.", true);
            Switch("app:hardware", true, "Use the graphics card", "Turn it off if the remote picture is black, torn or flickers.", true);

            page = Security;
            Choice("app:guard", "0", "Send my password to the remote PC", "Remote Credential Guard and Restricted Admin keep it here, so a hacked PC can't steal it. The remote PC has to allow them.", true,
                "0", "Yes, like Windows does", "1", "No: Remote Credential Guard", "2", "No: Restricted Admin");
            Choice("authentication level", "2", "If the PC can't prove who it is", "", false, "2", "Warn me", "1", "Don't connect", "0", "Connect anyway");
            Switch("prompt for credentials", false, "Always ask for my password", "Even when one is saved.");
            Switch("enablecredsspsupport", true, "Sign in before the session opens", "Network Level Authentication. Turn it off only for old or non-Windows servers that need it.", true);
            Switch("enablerdsaadauth", false, "Sign in with a Microsoft Entra account", "Opens Microsoft's sign-in page. For work or school PCs that support it.");
            Switch("public mode", false, "Shared PC mode", "Windows keeps no password, picture or setting of this connection here.", true);
            Choice("gatewayusagemethod", "0", "Remote Desktop Gateway", "A company server that lets you in from outside.", false, "0", "Don't use one", "2", "Only when I'm not on the local network", "1", "Always");
            Text("gatewayhostname", "gateway.example.com", "Gateway address", "", false);
            Switch("promptcredentialonce", true, "Same sign-in for the gateway and the PC", "");
            Text("kdcproxyname", "kdc.example.com", "Kerberos proxy", "Gets Kerberos tickets from outside the company network.", true);

            page = Connection;
            Switch("autoreconnection enabled", true, "Reconnect if the connection drops", "");
            Number("autoreconnect max retries", 20, 1, 200, "tries", "How often to try again", "", true);
            Number("app:keepalive", 0, 0, 3600, "seconds", "Keep the connection awake every", "Helps with VPNs and routers that drop quiet connections. 0 is off.", true);
            Number("app:idleout", 0, 0, 10080, "minutes", "Disconnect me when I'm away for", "So you don't block the PC for others. 0 is never.", true);
            Switch("administrative session", false, "Administrative session", "On a Remote Desktop server, connects for administration without using a license.", true);
            Text("alternate shell", "C:\\Tools\\app.exe", "Start only this program", "Instead of the desktop. Windows Server only, and it has to allow it.", true);
            Text("shell working directory", "C:\\Tools", "Start it in this folder", "", true);
        }
    }
}
