using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Eva.Open
{
    internal sealed class BrowserInfo
    {
        /// <summary>Schlüsselname unter StartMenuInternet, z. B. "Google Chrome" oder "FIREFOX.EXE".</summary>
        public string Id;
        public string Name;
        public string Exe;
        public override string ToString() => Name;
    }

    /// <summary>Öffnet Twitch-Adressen im gewählten Browser, auf Wunsch als neues Fenster.</summary>
    internal static class BrowserLauncher
    {
        const string ClientsKey = @"SOFTWARE\Clients\StartMenuInternet";

        /// <summary>Installierte Browser laut Windows (Benutzer und Computer), ohne Doppelte.</summary>
        public static List<BrowserInfo> Installed()
        {
            var list = new List<BrowserInfo>();
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using (var baseKey = RegistryKey.OpenBaseKey(hive == Registry.CurrentUser ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, view))
                        using (var clients = baseKey.OpenSubKey(ClientsKey))
                        {
                            if (clients == null) continue;
                            foreach (string id in clients.GetSubKeyNames())
                            {
                                using (var k = clients.OpenSubKey(id))
                                using (var cmd = k?.OpenSubKey(@"shell\open\command"))
                                {
                                    string exe = ExeFromCommand(cmd?.GetValue(null) as string);
                                    if (exe == null || !File.Exists(exe)) continue;
                                    // Twitch läuft im Internet Explorer nicht
                                    if (Path.GetFileName(exe).Equals("iexplore.exe", StringComparison.OrdinalIgnoreCase)) continue;
                                    if (list.Any(b => string.Equals(b.Exe, exe, StringComparison.OrdinalIgnoreCase))) continue;
                                    string name = (k.GetValue(null) as string) ?? id;
                                    list.Add(new BrowserInfo { Id = id, Name = name, Exe = exe });
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("Browserliste: " + ex.Message);
                    }
                }
            }
            return list.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Programmpfad des Windows-Standardbrowsers für https, oder null.</summary>
        static string DefaultBrowserExe()
        {
            try
            {
                using (var uc = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice"))
                {
                    string progId = uc?.GetValue("ProgId") as string;
                    if (string.IsNullOrEmpty(progId)) return null;
                    using (var cmd = Registry.ClassesRoot.OpenSubKey(progId + @"\shell\open\command"))
                        return ExeFromCommand(cmd?.GetValue(null) as string);
                }
            }
            catch
            {
                return null;
            }
        }

        static string ExeFromCommand(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return null;
            string c = Environment.ExpandEnvironmentVariables(command.Trim());
            string exe;
            if (c.StartsWith("\""))
            {
                int end = c.IndexOf('"', 1);
                exe = end > 1 ? c.Substring(1, end - 1) : null;
            }
            else
            {
                int idx = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                exe = idx > 0 ? c.Substring(0, idx + 4) : null;
            }
            return exe != null && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe : null;
        }

        /// <summary>Schalter für "neues Fenster" je nach Browser, null wenn unbekannt.</summary>
        static string NewWindowArg(string exe)
        {
            string name = Path.GetFileName(exe).ToLowerInvariant();
            switch (name)
            {
                case "firefox.exe":
                case "librewolf.exe":
                case "waterfox.exe":
                    return "-new-window";
                case "chrome.exe":
                case "msedge.exe":
                case "brave.exe":
                case "vivaldi.exe":
                case "opera.exe":
                case "launcher.exe": // Opera und Opera GX
                case "chromium.exe":
                    return "--new-window";
                default:
                    return null;
            }
        }

        /// <summary>True, wenn EVA selbst öffnen muss (eigener Browser oder neues Fenster).</summary>
        public static bool IsCustom(AppSettings s) => s != null && (!string.IsNullOrEmpty(s.Browser) || s.OpenInNewWindow);

        /// <summary>Öffnet eine bereits geprüfte https-Adresse.</summary>
        public static void Open(Uri url, AppSettings s)
        {
            if (IsCustom(s))
            {
                string exe = null;
                if (!string.IsNullOrEmpty(s.Browser))
                {
                    exe = Installed().FirstOrDefault(b => string.Equals(b.Id, s.Browser, StringComparison.OrdinalIgnoreCase))?.Exe;
                    if (exe == null) Log.Warn("Gewählter Browser nicht gefunden: " + s.Browser + ", nutze Standardbrowser");
                }
                if (exe == null) exe = DefaultBrowserExe();

                if (exe != null && File.Exists(exe))
                {
                    string flag = s.OpenInNewWindow ? NewWindowArg(exe) : null;
                    string args = (flag != null ? flag + " " : "") + "\"" + url.AbsoluteUri + "\"";
                    try
                    {
                        Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
                        Log.Info($"Geöffnet mit {Path.GetFileName(exe)} {(flag ?? "(Tab)")}: {url.AbsoluteUri}");
                        return;
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("Browser nicht gestartet (" + exe + "): " + ex.Message);
                    }
                }
            }

            try { Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Error("Browser nicht geöffnet", ex); }
        }
    }
}
