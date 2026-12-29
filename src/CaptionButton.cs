// The full screen button in the title bar of a session window, left of Windows' own buttons.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using Wpf = System.Windows.Media;

namespace RdpStudio
{
    /// <summary>Windows has no room for a button of ours in its title bar, so this is a small window that sits on it and goes where the session goes.</summary>
    public class CaptionButton : Form
    {
        readonly Form on;
        readonly Func<bool> wanted;
        readonly bool dark = Theme.Dark;            // the title bar keeps the color it opened with
        readonly ToolTip tip = new ToolTip { ShowAlways = true };
        static Wpf.Geometry icon;
        bool hover, down;
        string drawn = "";

        public CaptionButton(Form on, Func<bool> wanted, Action click)
        {
            this.on = on; this.wanted = wanted;
            if (icon == null) icon = UI.Res<Wpf.Geometry>("iFull");
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            Text = AccessibleName = "Full screen";
            tip.SetToolTip(this, "Full screen (Ctrl+Alt+Break)");
            on.LocationChanged += (s, e) => Place();
            on.SizeChanged += (s, e) => { Place(); if (IsHandleCreated) BeginInvoke(new Action(Place)); };      // Windows moves its own buttons a moment later
            on.Activated += (s, e) => Place();
            on.Deactivate += (s, e) => Place();
            MouseMove += (s, e) => { if (!hover) { hover = true; Place(); } };
            MouseLeave += (s, e) => { hover = down = false; Place(); };
            MouseDown += (s, e) => { down = e.Button == MouseButtons.Left; Place(); };
            MouseUp += (s, e) => { bool go = down && ClientRectangle.Contains(e.Location); hover = down = false; Place(); if (go) { on.Activate(); click(); } };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.ExStyle |= 0x80000 | 0x8000000 | 0x80; return p; } }      // layered, never active, not in Alt+Tab
        protected override void WndProc(ref Message m) { if (m.Msg == 0x21) m.Result = (IntPtr)3; else base.WndProc(ref m); }                              // a click doesn't take the focus either
        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        /// <summary>Next to Windows' minimize button and as big as it, or gone when the window has no title bar.</summary>
        public void Place()
        {
            if (IsDisposed || on.IsDisposed || !on.IsHandleCreated) return;
            Box b, w;
            if (!wanted() || !on.Visible || DwmGetWindowAttribute(on.Handle, 5, out b, 16) != 0 || b.R <= b.L || !GetWindowRect(on.Handle, out w)) { if (Visible) Hide(); return; }
            // Windows' three buttons are 46 wide each, but the space it reports for them can be a little more
            int width = (int)Math.Round(46 * DpiOf(on) / 96), extra = b.R - b.L - 3 * width;
            int x = w.L + (extra >= 0 && extra < width / 2 ? b.R - 4 * width : b.L - width), y = w.T + b.T, bottom = w.T + b.B;
            if (on.WindowState == FormWindowState.Maximized) y = Math.Max(y, Screen.FromControl(on).Bounds.Top);
            if (!Visible) Show(on);
            Draw(x, y, width, bottom - y);
        }

        static int Dwm(string name) { object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", name, null); return v is int ? (int)v : 0; }

        void Draw(int x, int y, int w, int h)
        {
            if (w < 4 || h < 4) return;
            bool active = Form.ActiveForm == on, light = dark;                  // light: a white icon
            if (active && Dwm("ColorPrevalence") == 1) { int c = Dwm("AccentColor"); light = 0.299 * (c & 255) + 0.587 * (c >> 8 & 255) + 0.114 * (c >> 16 & 255) < 140; }
            var ink = light ? Wpf.Colors.White : Wpf.Colors.Black;
            ink.A = (byte)(active || hover ? 255 : 110);
            var back = ink; back.A = (byte)(down ? 12 : hover ? 24 : 1);        // 1: clicks go through what is fully transparent
            string look = x + "," + y + "," + w + "," + h + "," + ink + back;
            if (look == drawn) return;
            drawn = look;

            double size = Math.Round(16 * DpiOf(on) / 96.0);
            var v = new Wpf.DrawingVisual();
            using (Wpf.DrawingContext d = v.RenderOpen())
            {
                d.DrawRectangle(new Wpf.SolidColorBrush(back), null, new System.Windows.Rect(0, 0, w, h));
                d.PushTransform(new Wpf.TranslateTransform(Math.Round((w - size) / 2), Math.Round((h - size) / 2)));
                d.PushTransform(new Wpf.ScaleTransform(size / 16, size / 16));
                d.DrawGeometry(new Wpf.SolidColorBrush(ink), null, icon);
            }
            var r = new RenderTargetBitmap(w, h, 96, 96, Wpf.PixelFormats.Pbgra32);
            r.Render(v);
            var px = new byte[w * h * 4];
            r.CopyPixels(px, w * 4, 0);
            GCHandle pin = GCHandle.Alloc(px, GCHandleType.Pinned);
            IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                using (var b = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, pin.AddrOfPinnedObject())) bmp = b.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(dc, bmp);
                Point at = new Point(x, y), zero = new Point(0, 0); var dim = new Size(w, h); int blend = 0x01FF0000;           // per pixel
                UpdateLayeredWindow(Handle, screen, ref at, ref dim, dc, ref zero, 0, ref blend, 2);
            }
            finally { if (bmp != IntPtr.Zero) { SelectObject(dc, old); DeleteObject(bmp); } DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen); pin.Free(); }
        }

        static double DpiOf(Control c) { using (Graphics g = c.CreateGraphics()) return g.DpiX; }

        [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Box v, int size);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box b);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref Point at, ref Size size, IntPtr from, ref Point fromAt, int key, ref int blend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    }
}
