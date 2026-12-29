using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>What Windows shows, and a hand on the mouse and keyboard.</summary>
static class Desk
{
    delegate bool Each(IntPtr h, IntPtr p);
    [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool EnumWindows(Each e, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Each e, IntPtr p);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box b);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);
    [DllImport("user32.dll")] static extern void mouse_event(int flags, int x, int y, int data, IntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string title);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr SendBox(IntPtr h, int m, IntPtr w, out Box b);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr Send(IntPtr h, int m, IntPtr w, IntPtr l);

    /// <summary>What a program has in the taskbar and Alt+Tab.</summary>
    public static string Windows(int pid)
    {
        var l = new List<string>();
        EnumWindows((h, x) =>
        {
            int p, ex = GetWindowLong(h, -20); Box b; GetWindowThreadProcessId(h, out p); GetWindowRect(h, out b);
            var t = new StringBuilder(200); GetWindowText(h, t, 200);
            if (p == pid && IsWindowVisible(h) && ((ex & 0x40000) != 0 || GetWindow(h, 4) == IntPtr.Zero && (ex & 0x80) == 0) && b.R > b.L && b.B > b.T)
                l.Add(t + " " + b.L + "," + b.T + " " + (b.R - b.L) + "x" + (b.B - b.T));
            return true;
        }, IntPtr.Zero);
        return string.Join(" | ", l);
    }

    /// <summary>Clicks on the bar at the top of our own full screen: 3 minimize, 2 restore, 1 close, counted from the right end. 0: only says what is there.</summary>
    public static string Bar(int button, Action<int> wait)
    {
        string told = "";
        int cx = -1, cy = -1;
        EnumWindows((h, x) =>
        {
            int p; GetWindowThreadProcessId(h, out p);
            if (p != Process.GetCurrentProcess().Id) return true;
            Each look = (c, y) =>
            {
                var n = new StringBuilder(100); GetClassName(c, n, 100);
                Box at, b; GetWindowRect(c, out at);
                if (n.ToString().StartsWith("BBar")) told += "; " + n + " " + at.L + "," + at.T + "-" + at.R + "," + at.B + (IsWindowVisible(c) ? "" : " hidden");
                if (n.ToString() != "ToolbarWindow32" || !IsWindowVisible(c)) return true;
                int count = (int)Send(c, 0x418, IntPtr.Zero, IntPtr.Zero);
                told += "; toolbar " + count + " at " + at.L + "," + at.T + "-" + at.R + "," + at.B;
                if (count == 3 && button > 0) { SendBox(c, 0x41D, (IntPtr)(count - button), out b); cx = at.L + (b.L + b.R) / 2; cy = at.T + (b.T + b.B) / 2; }
                return true;
            };
            look(h, IntPtr.Zero); EnumChildWindows(h, look, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
        if (cx >= 0) { SetCursorPos(cx, cy); wait(400); mouse_event(2, 0, 0, 0, IntPtr.Zero); wait(80); mouse_event(4, 0, 0, 0, IntPtr.Zero); told += "; clicked " + cx + "," + cy; }
        return told;
    }

    /// <summary>Puts the mouse on the window with this title.</summary>
    public static bool Over(string title, Action<int> wait) { IntPtr h = FindWindow(null, title); Box b; if (!IsWindowVisible(h) || !GetWindowRect(h, out b)) return false; SetCursorPos((b.L + b.R) / 2, (b.T + b.B) / 2); wait(1200); return true; }
    public static void Press(Action<int> wait) { mouse_event(2, 0, 0, 0, IntPtr.Zero); wait(80); mouse_event(4, 0, 0, 0, IntPtr.Zero); }

    /// <summary>Ctrl+Alt+Break.</summary>
    public static void Break(Action<int> wait)
    {
        keybd_event(0x11, 0x1D, 0, IntPtr.Zero); keybd_event(0x12, 0x38, 0, IntPtr.Zero); keybd_event(3, 0x46, 1, IntPtr.Zero); wait(100);
        keybd_event(3, 0x46, 3, IntPtr.Zero); keybd_event(0x12, 0x38, 2, IntPtr.Zero); keybd_event(0x11, 0x1D, 2, IntPtr.Zero);
    }
}
