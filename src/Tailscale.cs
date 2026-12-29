// Tailscale on this PC: is it there, bring it up when a connection needs it, and the addresses it knows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace RdpStudio
{
    public static class Tailscale
    {
        public static string Folder = Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale");
        public static Func<bool> Connected = () => Net.Read().Tailscale;
        static string Exe { get { return Path.Combine(Folder, "tailscale.exe"); } }
        public static bool Installed { get { return File.Exists(Exe); } }

        /// <summary>Its own command line, without a window. Null: no answer in time.</summary>
        static string Run(string args, int ms, out string error)
        {
            string wrong = "";
            using (var p = new Process { StartInfo = new ProcessStartInfo(Exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8 } })
            {
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) wrong += e.Data.Trim() + " "; };
                p.Start(); p.BeginErrorReadLine();
                Task<string> all = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(ms)) { try { p.Kill(); } catch (Exception) { } error = wrong.Trim(); return null; }
                p.WaitForExit();
                error = p.ExitCode == 0 ? "" : wrong.Trim() == "" ? "It ended with code " + p.ExitCode + "." : wrong.Trim();
                return all.Result;
            }
        }

        /// <summary>Running, Stopped, NeedsLogin, NeedsMachineAuth, Starting, NoState, or empty when its service doesn't answer.</summary>
        static string State()
        {
            string error, s = Run("status --json", 8000, out error);
            Match m = Regex.Match(s ?? "", "\"BackendState\"\\s*:\\s*\"(\\w+)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        /// <summary>Starts Tailscale and connects it when needed. Returns what went wrong, or null.</summary>
        public static string Ensure(Func<bool> canceled, int seconds = 45)
        {
            if (Connected()) return null;
            if (!Installed) return "Tailscale isn't installed on this PC.";
            string state = "", error;
            int same = 0;
            bool up = false, service = false;
            DateTime end = DateTime.Now.AddSeconds(seconds);
            // without its program in the notification area, Tailscale's service doesn't stay connected
            string tray = Path.Combine(Folder, "tailscale-ipn.exe");
            int here = Process.GetCurrentProcess().SessionId;
            if (File.Exists(tray) && !Process.GetProcessesByName("tailscale-ipn").Any(p => p.SessionId == here)) try { Process.Start(new ProcessStartInfo(tray) { UseShellExecute = true }).Dispose(); } catch (Exception) { }
            while (DateTime.Now < end)
            {
                if (canceled()) return "";
                if (Connected()) return null;
                string now = State();
                same = now == state ? same + 1 : 0; state = now;
                if (state == "Stopped" && !up)
                {
                    up = true;
                    // without options: it keeps the ones set in Tailscale
                    if (Run("up", 20000, out error) != null && error != "") return "Tailscale says: " + error;
                }
                else if (state == "NeedsMachineAuth" && same >= 2) return "An administrator of your tailnet has to approve this PC first.";
                else if (state == "NeedsLogin" && same >= 4) return "Tailscale needs you to sign in. Click its icon next to the clock, then Log in.";
                else if (state == "" && same >= 2 && !service)
                {
                    service = true;
                    try { using (Process p = Process.Start(new ProcessStartInfo("sc.exe", "start Tailscale") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) p.WaitForExit(20000); }
                    catch (System.ComponentModel.Win32Exception) { return "Tailscale's service is off, and starting it needs an administrator."; }
                    end = DateTime.Now.AddSeconds(seconds);
                }
                Task.Delay(700).Wait();
            }
            return state == "" ? "Tailscale's service doesn't answer." : "Tailscale didn't connect in " + seconds + " seconds. Is this PC online?";
        }

        /// <summary>The other PCs on the tailnet, as "name 100.x.y.z".</summary>
        public static List<string> Pcs()
        {
            var l = new List<string>();
            try
            {
                string error, s = Installed ? Run("status --json", 5000, out error) ?? "" : "";
                int peers = s.IndexOf("\"Peer\"", StringComparison.Ordinal);
                if (peers >= 0) foreach (Match m in Regex.Matches(s.Substring(peers), "\"HostName\"\\s*:\\s*\"([^\"]*)\"[\\s\\S]*?\"TailscaleIPs\"\\s*:\\s*\\[\\s*\"([^\"]+)\"")) l.Add(m.Groups[1].Value + " " + m.Groups[2].Value);
            }
            catch (Exception) { }
            l.Sort(StringComparer.CurrentCultureIgnoreCase);
            return l;
        }
    }
}
