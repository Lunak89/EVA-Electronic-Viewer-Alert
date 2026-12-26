using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Eva.Setup
{
    /// <summary>
    /// Einrichtung ohne Installer und ohne Adminrechte: EVA nach %LOCALAPPDATA%\Programs\EVA kopieren,
    /// Startmenü- und Desktop-Verknüpfung anlegen. Im Testmodus (--data) landet alles im Datenordner.
    /// </summary>
    internal static class Installer
    {
        public const string ShortcutName = "EVA – Electronic Viewer Alert.lnk";

        static string TestRoot => Paths.IsCustom ? Path.Combine(Path.GetDirectoryName(Paths.LocalDir), "setup_test") : null;

        public static string TargetDir => TestRoot != null
            ? Path.Combine(TestRoot, "Programs", "EVA")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "EVA");

        public static string StartMenuShortcut => TestRoot != null
            ? Path.Combine(TestRoot, "StartMenu", ShortcutName)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName);

        public static string DesktopShortcut => TestRoot != null
            ? Path.Combine(TestRoot, "Desktop", ShortcutName)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);

        static string Norm(string p) => Path.GetFullPath(p).TrimEnd('\\') + "\\";

        public static bool RunsFromTarget =>
            string.Equals(Norm(Paths.AppDir), Norm(TargetDir), StringComparison.OrdinalIgnoreCase);

        /// <summary>Läuft EVA aus einem Ordner, den Windows oder ein Packprogramm wieder löscht?</summary>
        public static bool RunsFromTemp
        {
            get
            {
                // Testschalter (nur mit --data): so tun, als liefe EVA aus Temp, aber nicht die umkopierte EVA
                if (Environment.GetEnvironmentVariable("EVA_TEST_FAKE_TEMP") == "1" && Paths.IsCustom && !RunsFromTarget) return true;
                string dir = Norm(Paths.AppDir);
                string temp = Norm(Path.GetTempPath());
                string longTemp = Norm(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"));
                if (dir.StartsWith(temp, StringComparison.OrdinalIgnoreCase) || dir.StartsWith(longTemp, StringComparison.OrdinalIgnoreCase))
                    return true;
                // Typische Entpackordner, falls TEMP umgebogen ist
                return dir.IndexOf("\\Rar$EX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       dir.IndexOf("\\7zO", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       dir.IndexOf(".zip\\", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        /// <summary>
        /// Kopiert EVA in den Zielordner. Vorhandene Töne bleiben, eine neuere EVA.exe im Ziel wird nicht ersetzt.
        /// Liefert den Pfad der EVA.exe im Ziel.
        /// </summary>
        public static string CopyToTarget()
        {
            string target = TargetDir;
            Directory.CreateDirectory(target);
            string srcExe = Application.ExecutablePath;
            string dstExe = Path.Combine(target, "EVA.exe");

            Version mine = Assembly.GetExecutingAssembly().GetName().Version;
            Version theirs = null;
            if (File.Exists(dstExe))
            {
                try { theirs = Version.Parse(FileVersionInfo.GetVersionInfo(dstExe).FileVersion); } catch { }
            }

            if (theirs != null && theirs > mine)
            {
                Log.Info($"Einrichtung: im Ziel liegt schon die neuere Version {theirs}, nichts ersetzt");
            }
            else
            {
                File.Copy(srcExe, dstExe, true);
                CopyFile(srcExe + ".config", Path.Combine(target, "EVA.exe.config"), true);
                CopyFile(Path.Combine(Paths.AppDir, "LIESMICH.txt"), Path.Combine(target, "LIESMICH.txt"), true);
            }

            if (Directory.Exists(Paths.SoundsDir))
            {
                string dstSounds = Path.Combine(target, "sounds");
                Directory.CreateDirectory(dstSounds);
                foreach (string f in Directory.GetFiles(Paths.SoundsDir))
                {
                    string name = Path.GetFileName(f);
                    bool isText = name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
                    CopyFile(f, Path.Combine(dstSounds, name), isText);
                }
            }
            Log.Info("Einrichtung: kopiert nach " + target);
            return dstExe;
        }

        static void CopyFile(string src, string dst, bool overwrite)
        {
            try
            {
                if (!File.Exists(src)) return;
                if (File.Exists(dst) && !overwrite) return;
                File.Copy(src, dst, overwrite);
            }
            catch (Exception ex)
            {
                Log.Warn("Einrichtung: " + Path.GetFileName(dst) + " nicht kopiert: " + ex.Message);
            }
        }

        /// <summary>Verknüpfung über die Windows-Shell (WScript.Shell), ohne Skriptdatei.</summary>
        public static bool CreateShortcut(string lnkPath, string exe)
        {
            object shell = null, link = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(lnkPath));
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                shell = Activator.CreateInstance(t);
                link = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type lt = link.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { exe });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(exe) });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { exe + ",0" });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "EVA – Electronic Viewer Alert" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                Log.Info("Verknüpfung angelegt: " + lnkPath);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Verknüpfung nicht angelegt (" + lnkPath + "): " + ex.Message);
                return false;
            }
            finally
            {
                if (link != null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
            }
        }

        /// <summary>Entfernt beide Verknüpfungen (beim Entfernen von EVA).</summary>
        public static void RemoveShortcuts(System.Collections.Generic.List<string> problems)
        {
            foreach (string lnk in new[] { StartMenuShortcut, DesktopShortcut })
            {
                try { if (File.Exists(lnk)) File.Delete(lnk); }
                catch (Exception ex) { problems.Add(lnk + ": " + ex.Message); }
            }
        }

        public static void OpenFolder(string dir)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true }); }
            catch (Exception ex) { Log.Error("Ordner nicht geöffnet", ex); }
        }
    }
}
