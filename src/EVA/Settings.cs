using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Eva
{
    public sealed class ChannelEntry
    {
        public string Login { get; set; }
        public bool Notify { get; set; } = true;
        public bool AutoOpen { get; set; }
    }

    public sealed class AppSettings
    {
        public int Version { get; set; } = 1;
        public string Language { get; set; } = "auto";
        public List<ChannelEntry> Channels { get; set; } = new List<ChannelEntry> { new ChannelEntry { Login = "lunak89" } };
        public bool Autostart { get; set; } = true;
        public bool TaskbarDisplay { get; set; } = true;
        public bool TaskbarTransparent { get; set; }
        public int TaskbarOffset { get; set; }
        public bool SoundsEnabled { get; set; } = true;
        public bool QuietWhenBusy { get; set; } = true;
        public bool NotifyAlreadyLiveOnStart { get; set; } = true;
        public bool FirstRunDone { get; set; }
        public DateTime LastLoginPromptUtc { get; set; } = DateTime.MinValue;
        public bool AutoUpdateCheck { get; set; } = true;
        public DateTime LastUpdateCheckUtc { get; set; } = DateTime.MinValue;
        /// <summary>Nach "Später" erst ab diesem Zeitpunkt wieder fragen.</summary>
        public DateTime UpdateRemindAfterUtc { get; set; } = DateTime.MinValue;
        /// <summary>Browser-Kennung aus der Windows-Liste, leer = Windows-Standardbrowser.</summary>
        public string Browser { get; set; } = "";
        /// <summary>Einrichtungsfrage (Ordner, Autostart, Verknüpfungen) beantwortet.</summary>
        public bool SetupDone { get; set; }
        /// <summary>Twitch hat die Anmeldung zurückgewiesen (abgelaufen oder widerrufen): "Bitte neu verbinden".</summary>
        public bool ReconnectNeeded { get; set; }
        public bool ReconnectNoAsk { get; set; }
        public DateTime ReconnectRemindAfterUtc { get; set; } = DateTime.MinValue;
        public bool OpenInNewWindow { get; set; }
        /// <summary>Auto-Öffnen startet den Twitch-Player stumm (nur mit Anmeldung, sonst Kanalseite).</summary>
        public bool AutoOpenMuted { get; set; }
    }

    internal static class Channels
    {
        static readonly Regex LoginRx = new Regex("^[a-z0-9_]{1,25}$", RegexOptions.CultureInvariant);

        public static bool IsValid(string login) => login != null && LoginRx.IsMatch(login);

        /// <summary>Akzeptiert "name", "@name" und Links wie https://www.twitch.tv/name.</summary>
        public static string Normalize(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string s = input.Trim();
            int idx = s.IndexOf("twitch.tv/", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) s = s.Substring(idx + "twitch.tv/".Length);
            s = s.TrimStart('@');
            int cut = s.IndexOfAny(new[] { '/', '?', '#', ' ' });
            if (cut >= 0) s = s.Substring(0, cut);
            s = s.ToLowerInvariant();
            return IsValid(s) ? s : null;
        }
    }

    internal static class SettingsStore
    {
        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(Paths.SettingsFile))
                {
                    var s = J.Deserialize<AppSettings>(File.ReadAllText(Paths.SettingsFile, Encoding.UTF8)) ?? new AppSettings();
                    Normalize(s);
                    return s;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Einstellungen unlesbar, nutze Standard", ex);
                try { File.Copy(Paths.SettingsFile, Paths.SettingsFile + ".broken", true); } catch { }
            }
            var fresh = new AppSettings();
            Normalize(fresh);
            return fresh;
        }

        public static void Save(AppSettings s)
        {
            if (Uninstaller.Done) return;
            try
            {
                string tmp = Paths.SettingsFile + ".tmp";
                File.WriteAllText(tmp, J.Serialize(s), new UTF8Encoding(false));
                if (File.Exists(Paths.SettingsFile)) File.Delete(Paths.SettingsFile);
                File.Move(tmp, Paths.SettingsFile);
            }
            catch (Exception ex)
            {
                Log.Error("Einstellungen nicht gespeichert", ex);
            }
        }

        static void Normalize(AppSettings s)
        {
            var list = new List<ChannelEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in s.Channels ?? new List<ChannelEntry>())
            {
                string login = Channels.Normalize(c?.Login);
                if (login == null || !seen.Add(login)) continue;
                c.Login = login;
                list.Add(c);
            }
            s.Channels = list;
            if (!L.IsAvailable(s.Language)) s.Language = "auto";
            s.TaskbarOffset = Math.Max(0, Math.Min(2000, s.TaskbarOffset));
        }
    }

    internal static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "EVA";

        public static void Apply(bool enabled)
        {
            if (Paths.IsCustom)
            {
                Log.Info("Autostart nicht geändert (Testmodus mit eigenem Datenordner)");
                return;
            }
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enabled) k.SetValue(ValueName, $"\"{Application.ExecutablePath}\" --autostart");
                    else if (k.GetValue(ValueName) != null) k.DeleteValue(ValueName, false);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Autostart nicht gesetzt", ex);
            }
        }
    }
}
