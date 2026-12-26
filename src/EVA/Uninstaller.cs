using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Eva.Notify;
using Eva.Twitch;
using Microsoft.Win32;

namespace Eva
{
    /// <summary>
    /// Entfernt alles, was EVA außerhalb seines Programmordners anlegt. EVA.exe selbst löscht der Nutzer:
    /// Ein Programm, das sich über ein Hilfsskript selbst löscht, wirkt auf Virenscanner verdächtig.
    /// </summary>
    internal static class Uninstaller
    {
        /// <summary>Nach dem Entfernen: nichts mehr schreiben (Protokoll, Einstellungen).</summary>
        public static bool Done { get; private set; }

        /// <summary>Liefert die Punkte, die nicht entfernt werden konnten.</summary>
        public static List<string> Run(TwitchAuth auth)
        {
            var problems = new List<string>();
            Log.Info("Entfernen gestartet");

            // 1) Twitch-Zugang bei Twitch widerrufen (falls angemeldet)
            if (auth.IsLoggedIn)
            {
                try
                {
                    if (!Task.Run(() => auth.LogoutAsync()).Wait(10000))
                        problems.Add("Twitch-Anmeldung: Zeitüberschreitung beim Widerruf");
                }
                catch (Exception ex)
                {
                    problems.Add("Twitch-Anmeldung: " + ex.GetBaseException().Message);
                }
            }

            // 2) Autostart-Eintrag
            if (Paths.IsCustom)
            {
                Log.Info("Testmodus: Autostart und Registry bleiben unverändert");
            }
            else
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                        if (k?.GetValue("EVA") != null) k.DeleteValue("EVA", false);
                }
                catch (Exception ex)
                {
                    problems.Add(@"HKCU\...\CurrentVersion\Run (EVA): " + ex.Message);
                }

                // 3) Meldungen im Info-Center, Registry-Eintrag für Name/Logo der Meldungen
                //    und der Eintrag, den Windows selbst für EVA-Meldungen anlegt
                Toasts.ClearHistory();
                foreach (string key in new[]
                {
                    @"Software\Classes\AppUserModelId\" + Toasts.Aumid,
                    @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\" + Toasts.Aumid
                })
                {
                    try { Registry.CurrentUser.DeleteSubKeyTree(key, false); }
                    catch (Exception ex) { problems.Add(@"HKCU\" + key + ": " + ex.Message); }
                }
            }

            // 4) Verknüpfungen und Adressschema eva-open (im Testmodus liegen die Verknüpfungen im Datenordner)
            Setup.Installer.RemoveShortcuts(problems);
            Open.Protocol.Unregister();

            // 5) Datenordner. Ab hier schreibt EVA nichts mehr.
            Log.Info("Entfernen: lösche " + Paths.RoamingDir + " und " + Paths.LocalDir);
            Done = true;
            DeleteDir(Paths.RoamingDir, problems);
            DeleteDir(Paths.LocalDir, problems);
            return problems;
        }

        static void DeleteDir(string dir, List<string> problems)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    return;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    if (attempt == 2) problems.Add(dir + ": " + ex.Message);
                    else System.Threading.Thread.Sleep(300);
                }
            }
        }
    }
}
