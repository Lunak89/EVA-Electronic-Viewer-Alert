using System;
using System.Diagnostics;
using System.Windows.Forms;
using Eva.UI;

namespace Eva.Setup
{
    internal static class SetupFlow
    {
        /// <summary>
        /// Zeigt die Einrichtung, wenn nötig. True = EVA wurde umkopiert und die Kopie gestartet,
        /// diese Instanz soll sich beenden.
        /// </summary>
        public static bool Run(Options opt)
        {
            var s = SettingsStore.Load();
            L.Apply(s.Language);
            bool fromTemp = Installer.RunsFromTemp;
            if (!fromTemp && (s.SetupDone || opt.Autostart)) return false;

            Log.Info($"Einrichtung anzeigen (temporärer Ordner={fromTemp}, Ordner={Paths.AppDir})");
            // Bestehende Nutzer (Update auf 0.3) behalten ihre Autostart-Wahl als Vorgabe
            bool autostartDefault = s.FirstRunDone ? s.Autostart : true;
            using (var f = new SetupForm(fromTemp, autostartDefault))
            {
                if (f.ShowDialog() != DialogResult.OK)
                {
                    Log.Info("Einrichtung übersprungen");
                    if (!fromTemp)
                    {
                        s.SetupDone = true;
                        s.Autostart = false;
                        SettingsStore.Save(s);
                    }
                    return false;
                }

                string exe = Application.ExecutablePath;
                bool relaunch = false;
                if (f.Copy)
                {
                    try
                    {
                        exe = Installer.CopyToTarget();
                        relaunch = true;
                    }
                    catch (Exception ex)
                    {
                        Log.Error("Einrichtung: Kopieren fehlgeschlagen", ex);
                        Ui.Message(null, L.F("setup.failed", ex.Message), L.T("setup.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        exe = Application.ExecutablePath;
                    }
                }

                if (f.StartMenu) Installer.CreateShortcut(Installer.StartMenuShortcut, exe);
                if (f.Desktop) Installer.CreateShortcut(Installer.DesktopShortcut, exe);

                s.Autostart = f.AutostartChecked;
                s.SetupDone = true;
                SettingsStore.Save(s);
                Log.Info($"Einrichtung: kopiert={relaunch}, Autostart={s.Autostart}, Startmenü={f.StartMenu}, Desktop={f.Desktop}");

                if (!relaunch) return false;

                // Die Kopie wartet, bis diese Instanz die Sperre freigibt, und setzt dann Autostart auf ihren Pfad.
                string args = $"--wait-pid {Process.GetCurrentProcess().Id}";
                if (!string.IsNullOrEmpty(opt.DataDir)) args = $"--data \"{opt.DataDir}\" " + args;
                try
                {
                    Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(exe) });
                    Log.Info("Einrichtung: EVA aus dem neuen Ordner gestartet");
                    return true;
                }
                catch (Exception ex)
                {
                    Log.Error("Einrichtung: neue EVA nicht gestartet", ex);
                    return false;
                }
            }
        }
    }
}
