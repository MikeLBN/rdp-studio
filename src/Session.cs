// A remote PC in its own window. Windows' own Remote Desktop control (mstscax.dll) does the work; this sets its options.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RdpStudio
{
    [ComImport, Guid("336D5562-EFA8-482E-8CB3-C5C0FC7A7DB6"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    public interface IRdpEvents
    {
        [DispId(1)] void OnConnecting();
        [DispId(2)] void OnConnected();
        [DispId(3)] void OnLoginComplete();
        [DispId(4)] void OnDisconnected(int reason);
        [DispId(5)] void OnEnterFullScreenMode();
        [DispId(6)] void OnLeaveFullScreenMode();
        [DispId(8)] void OnRequestGoFullScreen();
        [DispId(9)] void OnRequestLeaveFullScreen();
        [DispId(10)] void OnFatalError(int code);
        [DispId(13)] void OnIdleTimeoutNotification();
        [DispId(14)] void OnRequestContainerMinimize();
        [DispId(15)] bool OnConfirmClose();
        [DispId(24)] void OnUserNameAcquired(string user);
    }

    [ComImport, Guid("302D8188-0052-4807-806A-362B628F9AC5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRdpExtended
    {
        void Put([MarshalAs(UnmanagedType.BStr)] string name, [In] ref object value);
        [return: MarshalAs(UnmanagedType.Struct)] object Get([MarshalAs(UnmanagedType.BStr)] string name);
    }

    // The methods up to the last one we use, in the order of the control's type library.
    [ComImport, Guid("4F6996D5-D7B1-412C-B0FF-063718566907"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRdpPrivate
    {
        void PutClearTextPassword([MarshalAs(UnmanagedType.BStr)] string v);
        void _02(); void _03(); void _04(); void _05(); void _06(); void _07(); void _08(); void _09(); void _10();
        void _11(); void _12();                                             // NotifyRedirectDeviceChange, SendKeys
        void PutParentWindow(IntPtr v); void _14();
        void PutShowRedirectionWarningDialog([MarshalAs(UnmanagedType.VariantBool)] bool v); void _16();
        void PutPromptForCredentials([MarshalAs(UnmanagedType.VariantBool)] bool v); void _18();
        void PutNegotiateSecurityLayer([MarshalAs(UnmanagedType.VariantBool)] bool v); void _20();
        void PutEnableCredSspSupport([MarshalAs(UnmanagedType.VariantBool)] bool v); void _22();
        void PutRedirectDynamicDrives([MarshalAs(UnmanagedType.VariantBool)] bool v); void _24();
        void PutRedirectDynamicDevices([MarshalAs(UnmanagedType.VariantBool)] bool v); void _26();
        void _27();                                                         // DeviceCollection
        IRdpDrives Drives();
        void PutWarnAboutSendingCredentials([MarshalAs(UnmanagedType.VariantBool)] bool v); void _30();
        void PutWarnAboutClipboardRedirection([MarshalAs(UnmanagedType.VariantBool)] bool v); void _32();
        void PutConnectionBarText([MarshalAs(UnmanagedType.BStr)] string v); void _34();
        void _35(); void _36(); void _37(); void _38(); void _39(); void _40();
        void PutWarnAboutPrinterRedirection([MarshalAs(UnmanagedType.VariantBool)] bool v); void _42();
        void PutAllowCredentialSaving([MarshalAs(UnmanagedType.VariantBool)] bool v); void _44();
        void PutPromptForCredsOnClient([MarshalAs(UnmanagedType.VariantBool)] bool v); void _46();
        void _47(); void _48(); void _49(); void _50();
        void PutUseMultimon([MarshalAs(UnmanagedType.VariantBool)] bool v);
    }

    [ComImport, Guid("7FF17599-DA2C-4677-AD35-F60C04FE1585"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRdpDrives
    {
        void Rescan([MarshalAs(UnmanagedType.VariantBool)] bool dynamic);
        IRdpDrive At(uint i);
        uint Count();
    }

    [ComImport, Guid("D28B5458-F694-47A8-8E61-40356A767E46"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRdpDrive
    {
        [return: MarshalAs(UnmanagedType.BStr)] string Name();
        void PutRedirected([MarshalAs(UnmanagedType.VariantBool)] bool v);
    }

    [ComImport, Guid("AE45252B-AAAB-4504-B681-649D6073A37A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRdpCameras
    {
        void Rescan(); void _2(); void _3(); void _4(); void _5(); void _6();
        void PutRedirectByDefault([MarshalAs(UnmanagedType.VariantBool)] bool v);
    }

    class RdpControl : AxHost
    {
        ConnectionPointCookie cookie;
        readonly object sink;
        public RdpControl(string clsid, object events) : base(clsid) { sink = events; }

        protected override void CreateSink() { try { cookie = new ConnectionPointCookie(GetOcx(), sink, typeof(IRdpEvents)); } catch (Exception) { } }
        protected override void DetachSink() { try { if (cookie != null) cookie.Disconnect(); } catch (Exception) { } }

        /// <summary>The newest version of the control this Windows has: 12, 11, 10 or 9.</summary>
        public static string Newest()
        {
            foreach (string id in new[] { "1DF7C823-B2D4-4B54-975A-F2AC5D7CF8B8", "A0C63C30-F08D-4AB4-907C-34905D770C7D", "8B918B82-7985-4C24-89DF-C33AD2BBFBCD" })
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey("CLSID\\{" + id + "}")) if (k != null) return id;
            throw new NotSupportedException("Windows' Remote Desktop control is missing on this PC.");
        }
    }

    [ClassInterface(ClassInterfaceType.None), ComVisible(true)]
    public class RdpEvents : IRdpEvents
    {
        internal SessionForm Form;
        public void OnConnecting() { }
        public void OnConnected() { Form.Later(Form.Connected); }
        public void OnLoginComplete() { Form.Later(Form.LoggedIn); }
        public void OnDisconnected(int reason) { Form.Later(() => Form.Disconnected(reason)); }
        public void OnEnterFullScreenMode() { Form.Later(() => Form.Screen_(true)); }
        public void OnLeaveFullScreenMode() { Form.Later(() => Form.Screen_(false)); }
        public void OnRequestGoFullScreen() { Form.Later(() => Form.Screen_(true)); }
        public void OnRequestLeaveFullScreen() { Form.Later(() => Form.Screen_(false)); }
        public void OnRequestContainerMinimize() { Form.Later(() => Form.WindowState = FormWindowState.Minimized); }
        public void OnFatalError(int code) { Form.Later(() => Form.Fatal(code)); }
        public void OnIdleTimeoutNotification() { Form.Later(Form.IdleTooLong); }
        public bool OnConfirmClose() { return true; }
        public void OnUserNameAcquired(string user) { }
    }

    public class SessionForm : Form
    {
        public static readonly Dictionary<string, SessionForm> Open = new Dictionary<string, SessionForm>();
        public static event Action OpenChanged;

        /// <summary>Options this version of Windows turned down, for the log in the tests and the message after connecting.</summary>
        public readonly List<string> Refused = new List<string>();
        public string State = "new";
        public readonly Pc Pc;

        readonly RdpControl rdp;
        readonly RdpEvents events = new RdpEvents();
        readonly Timer resized = new Timer { Interval = 400 };
        object ocx;
        bool loggedIn, full, all, maximized, closing, idle, signedOut, active;
        System.Drawing.Rectangle window;            // where the window goes when it leaves full screen
        string ended;

        public SessionForm(Pc pc)
        {
            Pc = pc.Copy();
            Text = Store.Label(pc) + " - " + Program.Name;
            using (var s = typeof(SessionForm).Assembly.GetManifestResourceStream("app.ico")) Icon = new System.Drawing.Icon(s);
            BackColor = System.Drawing.Color.Black;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            events.Form = this;
            rdp = new RdpControl(RdpControl.Newest(), events) { Dock = DockStyle.Fill };
            ((System.ComponentModel.ISupportInitialize)rdp).BeginInit();
            Controls.Add(rdp);
            ((System.ComponentModel.ISupportInitialize)rdp).EndInit();
            resized.Tick += (s, e) => { resized.Stop(); Follow(); };
            Resize += (s, e) => { if (WindowState != FormWindowState.Minimized) { resized.Stop(); resized.Start(); } };
            Activated += (s, e) => rdp.Focus();
            var button = new CaptionButton(this, () => !full && !closing, () => Screen_(true));
            Shown += (s, e) => button.Place();
            Disposed += (s, e) => button.Dispose();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.TitleBar(Handle); }

        internal void Later(Action a) { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); }

        public void Start(Screen where)
        {
            System.Drawing.Rectangle area = where.WorkingArea;
            int w, h;
            if (!RdpFile.Size(Pc["app:size"], out w, out h)) { w = area.Width * 4 / 5; h = area.Height * 4 / 5; }
            ClientSize = new System.Drawing.Size(Math.Min(w, where.Bounds.Width), Math.Min(h, where.Bounds.Height));
            int step = Open.Count % 8 * 32;                                     // or the second window hides the first one
            Location = new System.Drawing.Point(Math.Max(area.X, area.X + (area.Width - Width) / 2) + step, Math.Max(area.Y, area.Y + (area.Height - Height) / 2) + step);
            bool fullScreen = Pc["screen mode id"] == "2";
            all = fullScreen && Pc.On("use multimon");
            if (fullScreen) Fill(true);
            Show();
            rdp.CreateControl();
            ocx = rdp.GetOcx();
            Apply(ClientSize.Width & ~1, ClientSize.Height, fullScreen);
            Open[Pc.Id] = this;
            if (OpenChanged != null) OpenChanged();
            State = "connecting";
            ocx.GetType().InvokeMember("Connect", System.Reflection.BindingFlags.InvokeMethod, null, ocx, null);
        }

        // ---- options

        static object Get(object o, string name) { return o.GetType().InvokeMember(name, System.Reflection.BindingFlags.GetProperty, null, o, null); }

        void Set(object o, string name, object v)
        {
            Try(name, () => o.GetType().InvokeMember(name, System.Reflection.BindingFlags.SetProperty, null, o, new[] { v }));
        }

        /// <summary>An option this Windows doesn't know must not stop the connection.</summary>
        void Try(string name, Action a)
        {
            try { a(); }
            catch (Exception e) { Refused.Add(name + ": " + (e.InnerException ?? e).Message.Trim()); }
        }

        void Apply(int width, int height, bool fullScreen)
        {
            object adv = Get(ocx, "AdvancedSettings9"), sec = Get(ocx, "SecuredSettings3"), gate = Get(ocx, "TransportSettings4");
            var ns = (IRdpPrivate)ocx;
            var ext = (IRdpExtended)ocx;
            Action<string, object> extra = (n, v) => Try(n, () => ext.Put(n, ref v));
            Func<string, bool> on = Pc.On;

            Set(ocx, "Server", Pc.Host);
            if (Pc.Port != 3389) Set(adv, "RDPPort", Pc.Port);

            // sign-in
            Login login = Logins.For(Pc);
            string user = login != null ? login.User : Pc.User;
            if (user != "") Set(ocx, "UserName", user);
            string guard = Pc["app:guard"];
            bool ask = on("prompt for credentials") || (login == null && Logins.Mixed(Pc));      // else Windows takes the other user's password
            if (guard != "0") { extra("DisableCredentialsDelegation", true); extra(guard == "1" ? "RedirectedAuthentication" : "RestrictedLogon", true); }
            else if (login != null && !ask) Try("password", () => ns.PutClearTextPassword(login.Password));
            Try("AllowCredentialSaving", () => ns.PutAllowCredentialSaving(!on("public mode")));
            Try("PromptForCredentials", () => ns.PutPromptForCredentials(ask));
            Try("EnableCredSspSupport", () => ns.PutEnableCredSspSupport(on("enablecredsspsupport")));
            Set(adv, "AuthenticationLevel", (uint)Pc.Num("authentication level"));
            if (on("enablerdsaadauth")) extra("EnableRdsAadAuth", true);
            if (on("public mode")) Set(adv, "PublicMode", true);
            if (Pc["kdcproxyname"] != "") extra("KDCProxyName", Pc["kdcproxyname"]);
            if (on("administrative session") || guard == "2") Set(adv, "ConnectToAdministerServer", true);

            // The options are the person's own choice in this app, not a file from someone else, so there is nothing to warn about.
            extra("RedirectionWarningDialogVersion", 1u);
            Try("warnings", () => { ns.PutShowRedirectionWarningDialog(false); ns.PutWarnAboutSendingCredentials(false); ns.PutWarnAboutClipboardRedirection(false); ns.PutWarnAboutPrinterRedirection(false); });

            string gateway = Pc["gatewayhostname"], use = Pc["gatewayusagemethod"];
            if (gateway != "" && use != "0")
            {
                Set(gate, "GatewayHostname", gateway); Set(gate, "GatewayUsageMethod", uint.Parse(use)); Set(gate, "GatewayProfileUsageMethod", 1u);
                Set(gate, "GatewayCredsSource", 4u); Set(gate, "GatewayCredSharing", on("promptcredentialonce") ? 1u : 0u);
            }

            // display
            Set(ocx, "DesktopWidth", width); Set(ocx, "DesktopHeight", height);
            Set(ocx, "ColorDepth", Pc.Num("session bpp"));
            Set(ocx, "FullScreenTitle", Pc.Title);
            Try("ConnectionBarText", () => ns.PutConnectionBarText(Pc.Title));
            Set(adv, "DisplayConnectionBar", on("displayconnectionbar"));
            Set(adv, "PinConnectionBar", on("pinconnectionbar"));
            Set(adv, "SmartSizing", on("smart sizing"));
            Set(adv, "ContainerHandledFullScreen", 1);                          // or the control opens a window of its own and leaves this one empty
            if (all) { Try("UseMultimon", () => ns.PutUseMultimon(true)); if (Pc["selectedmonitors"] != "") extra("SelectedMonitors", Pc["selectedmonitors"].Replace(" ", "")); }
            uint scale = Scale();
            extra("DesktopScaleFactor", scale); extra("DeviceScaleFactor", Device(scale));

            // devices
            Set(adv, "RedirectClipboard", on("redirectclipboard"));
            Set(adv, "RedirectPrinters", on("redirectprinters"));
            Set(adv, "RedirectSmartCards", on("redirectsmartcards"));
            Set(adv, "RedirectPorts", on("redirectcomports"));
            Set(adv, "RedirectPOSDevices", on("redirectposdevices"));
            Set(adv, "RedirectDevices", on("devicestoredirect"));
            if (on("devicestoredirect")) Try("RedirectDynamicDevices", () => ns.PutRedirectDynamicDevices(true));
            if (on("camerastoredirect")) Try("cameras", () => ((IRdpCameras)Cameras()).PutRedirectByDefault(true));
            if (on("redirectlocation")) extra("EnableLocationRedirection", true);
            Drives(adv, ns);
            Set(sec, "AudioRedirectionMode", Pc.Num("audiomode"));
            Set(adv, "AudioQualityMode", (uint)Pc.Num("audioqualitymode"));
            Set(adv, "AudioCaptureRedirectionMode", on("audiocapturemode"));
            Set(sec, "KeyboardHookMode", Pc.Num("keyboardhook"));
            if (on("app:relativemouse")) extra("AllowRelativeMouseMode", true);
            if (on("app:ignoremouse")) extra("IgnoreServerGeneratedMouseMoves", true);

            // performance
            int speed = Pc.Num("connection type");
            Set(adv, "NetworkConnectionType", (uint)speed);
            Set(adv, "BandwidthDetection", speed == 7);
            Set(adv, "PerformanceFlags", Looks(Pc));
            Set(adv, "BitmapPersistence", on("bitmapcachepersistenable") && !on("public mode") ? 1 : 0);
            Set(adv, "Compress", on("compression") ? 1 : 0);
            Set(adv, "VideoPlaybackMode", (uint)Pc.Num("videoplaybackmode"));
            extra("EnableHardwareMode", on("app:hardware"));

            // connection
            Set(adv, "EnableAutoReconnect", on("autoreconnection enabled"));
            Set(adv, "MaxReconnectAttempts", Pc.Num("autoreconnect max retries"));
            if (Pc.Num("app:keepalive") > 0) Set(adv, "KeepAliveInterval", Pc.Num("app:keepalive") * 1000);
            if (Pc.Num("app:idleout") > 0) Set(adv, "MinutesToIdleTimeout", Pc.Num("app:idleout"));
            if (Pc["alternate shell"] != "") { Set(sec, "StartProgram", Pc["alternate shell"]); Set(sec, "WorkDir", Pc["shell working directory"]); }

            if (fullScreen) Set(ocx, "FullScreen", true);
        }

        /// <summary>The control's "what to leave out" bits.</summary>
        public static int Looks(Pc p)
        {
            return (p.On("disable wallpaper") ? 1 : 0) | (p.On("disable full window drag") ? 2 : 0) | (p.On("disable menu anims") ? 4 : 0) | (p.On("disable themes") ? 8 : 0)
                | (p.On("allow font smoothing") ? 0x80 : 0) | (p.On("allow desktop composition") ? 0x100 : 0);
        }

        void Drives(object adv, IRdpPrivate ns)
        {
            string want = Pc["drivestoredirect"];
            if (want == "") { Set(adv, "RedirectDrives", false); return; }
            string[] list = want.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToArray();
            if (list.Contains("*")) { Set(adv, "RedirectDrives", true); Try("RedirectDynamicDrives", () => ns.PutRedirectDynamicDrives(true)); return; }
            Try("drives", () =>
            {
                IRdpDrives d = ns.Drives();
                bool later = list.Any(x => x.Equals("DynamicDrives", StringComparison.OrdinalIgnoreCase));
                d.Rescan(later);
                ns.PutRedirectDynamicDrives(later);
                for (uint i = 0; i < d.Count(); i++)
                {
                    IRdpDrive one = d.At(i);
                    string name = one.Name().TrimEnd('\0', '\\', ':', ' ');
                    one.PutRedirected(list.Any(x => x.TrimEnd('\\', ':').Equals(name, StringComparison.OrdinalIgnoreCase)));
                }
            });
        }

        object Cameras()
        {
            // the slot after version 6 of this interface; asked for by its own ID, so an older control says no
            return ((IRdpPrivate7)ocx).Cameras();
        }

        uint Scale()
        {
            int s = Pc.Num("desktopscalefactor");
            if (s > 0) return (uint)s;
            using (var g = CreateGraphics()) return (uint)Math.Max(100, Math.Min(500, Math.Round(g.DpiX / 96 * 100)));
        }
        static uint Device(uint scale) { return scale >= 180 ? 180u : scale >= 140 ? 140u : 100u; }

        // ---- life of a session

        /// <summary>Minimized, the form has no size. The control would take that over and come back with its picture shifted.</summary>
        protected override void OnLayout(LayoutEventArgs e) { if (WindowState != FormWindowState.Minimized) base.OnLayout(e); }

        internal void Connected() { State = "connected"; }
        internal void LoggedIn() { State = "signed in"; loggedIn = true; if (!Pc.On("public mode")) Logins.For(Pc); Follow(); }

        internal void Screen_(bool on)
        {
            if (full == on) return;
            Fill(on);
            try { if ((bool)Get(ocx, "FullScreen") != on) Set(ocx, "FullScreen", on); } catch (Exception) { }
            rdp.Focus();
            Follow();
        }

        /// <summary>This window without its frame, over the whole screen or screens, and back.</summary>
        void Fill(bool on)
        {
            full = on;
            if (on)
            {
                System.Drawing.Rectangle area = Screen.FromControl(this).Bounds;
                if (all) area = Monitors(Pc["selectedmonitors"], Screen.AllScreens.Select(s => s.Bounds).ToArray());
                maximized = WindowState == FormWindowState.Maximized;
                window = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                Bounds = area;
            }
            else
            {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.Sizable;
                Bounds = window;
                if (maximized) WindowState = FormWindowState.Maximized;
            }
        }

        /// <summary>The space the chosen monitors take together, all of them when the list doesn't fit this PC.</summary>
        public static System.Drawing.Rectangle Monitors(string chosen, System.Drawing.Rectangle[] screens)
        {
            int n;
            int[] ids = chosen.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out n) ? n : -1).ToArray();
            if (ids.Length > 0 && ids.All(i => i >= 0 && i < screens.Length)) screens = ids.Select(i => screens[i]).ToArray();
            return screens.Aggregate(System.Drawing.Rectangle.Union);
        }

        /// <summary>Gives the remote PC the size of the window or screen it is shown on.</summary>
        void Follow()
        {
            if (!loggedIn || ocx == null || WindowState == FormWindowState.Minimized) return;
            if (all) { Set(Get(ocx, "AdvancedSettings9"), "SmartSizing", !full || Pc.On("smart sizing")); return; }        // keeps its monitors; in a window the picture is scaled
            if (!Pc.On("dynamic resolution")) return;
            System.Drawing.Size z = ClientSize;
            int w = Math.Max(200, z.Width) & ~1, h = Math.Max(200, z.Height);
            uint scale = Scale();
            try
            {
                if ((int)Get(ocx, "DesktopWidth") == w && (int)Get(ocx, "DesktopHeight") == h) return;
                ocx.GetType().InvokeMember("UpdateSessionDisplaySettings", System.Reflection.BindingFlags.InvokeMethod, null, ocx, new object[] { (uint)w, (uint)h, (uint)w, (uint)h, 0u, scale, Device(scale) });
            }
            catch (Exception) { try { Set(Get(ocx, "AdvancedSettings9"), "SmartSizing", true); } catch (Exception) { } }      // too old for it: scale the picture instead
        }

        internal void IdleTooLong() { idle = true; Hang(); }

        void Hang() { try { ocx.GetType().InvokeMember("Disconnect", System.Reflection.BindingFlags.InvokeMethod, null, ocx, null); } catch (Exception) { Done(); } }

        internal void Fatal(int code) { ended = "Windows' Remote Desktop control stopped (" + code + ")."; Done(); }

        internal void Disconnected(int reason)
        {
            int more = 0;
            try { more = Convert.ToInt32(Get(ocx, "ExtendedDisconnectReason")); } catch (Exception) { }
            State = "ended " + reason + "/" + more;
            if (idle) ended = "You were away for " + Say.Span(TimeSpan.FromMinutes(Pc.Num("app:idleout"))) + ".";
            else if (!closing)
            {
                ended = Why(reason, more, loggedIn, Untouched() > 60);
                if (ended == "")
                    try { ended = (ocx.GetType().InvokeMember("GetErrorDescription", System.Reflection.BindingFlags.InvokeMethod, null, ocx, new object[] { (uint)reason, (uint)more }) as string ?? "").Trim(); }
                    catch (Exception) { }
                if (ended == "") ended = "The connection ended (" + reason + "/" + more + ").";
            }
            signedOut = more == 2 || more == 12;
            Done();
        }

        /// <summary>Why a session ended by itself. Null: the person ended it. Empty: Windows has the words for it.</summary>
        /// <param name="away">Nobody touched this PC for a while, so nobody signed out by hand: a script or a rule did.</param>
        public static string Why(int reason, int more, bool loggedIn, bool away)
        {
            if (reason == 1) return null;
            if (!loggedIn && (reason == 3 || reason == 2 && more != 0) && (more <= 2 || more == 11 || more == 12)) return "The other PC ended it before you were signed in. It may already have as many people as its Windows allows. (" + reason + "/" + more + ")";
            switch (more)
            {
                case 1: return "Something on that PC disconnected you.";
                case 2: return "Something on that PC signed you out.";
                case 3: return "That PC's idle limit was reached.";
                case 4: return "That PC's time limit was reached.";
                case 5: return "This user connected from somewhere else.";
                case 11: case 12: return away ? "It happened while you were away." : null;
            }
            return reason == 2 ? null : reason == 3 && more == 0 ? "That PC ended the session." : "";
        }

        [StructLayout(LayoutKind.Sequential)] struct LastInput { public int Size, Time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput i);
        /// <summary>Seconds since the last key or mouse move on this PC.</summary>
        static int Untouched() { var i = new LastInput { Size = 8 }; return GetLastInputInfo(ref i) ? unchecked(Environment.TickCount - i.Time) / 1000 : 0; }

        void Done()
        {
            active = ActiveForm == this;
            loggedIn = false; closing = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // hang up first, then close when the control says it is done
            if (!closing && ocx != null && Convert.ToInt32(Get(ocx, "Connected")) != 0) { e.Cancel = true; closing = true; Hang(); }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            resized.Dispose();
            if (Open.ContainsKey(Pc.Id) && Open[Pc.Id] == this) Open.Remove(Pc.Id);
            if (OpenChanged != null) OpenChanged();
            string why = ended;
            if (!string.IsNullOrEmpty(why))
            {
                System.Drawing.Rectangle place = full ? window : WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                var state = WindowState == FormWindowState.Minimized ? System.Windows.WindowState.Minimized : WindowState == FormWindowState.Maximized ? System.Windows.WindowState.Maximized : System.Windows.WindowState.Normal;
                System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    new EndedWindow(Pc, signedOut, why, place, state) { ShowActivated = active || state == System.Windows.WindowState.Maximized }.Show();
                }));
            }
            else Program.ExitIfDone();
        }

        public void Front()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }
    }

    // Version 7 of the control's private interface: only used to reach the cameras.
    [ComImport, Guid("71B4A60A-FE21-46D8-A39B-8E32BA0C5ECC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRdpPrivate7
    {
        void _01(); void _02(); void _03(); void _04(); void _05(); void _06(); void _07(); void _08(); void _09(); void _10();
        void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19(); void _20();
        void _21(); void _22(); void _23(); void _24(); void _25(); void _26(); void _27(); void _28(); void _29(); void _30();
        void _31(); void _32(); void _33(); void _34(); void _35(); void _36(); void _37(); void _38(); void _39(); void _40();
        void _41(); void _42(); void _43(); void _44(); void _45(); void _46(); void _47(); void _48(); void _49(); void _50();
        void _51(); void _52(); void _53(); void _54(); void _55(); void _56(); void _57(); void _58(); void _59(); void _60();
        void _61(); void _62(); void _63(); void _64();
        [return: MarshalAs(UnmanagedType.IUnknown)] object Cameras();
    }
}
