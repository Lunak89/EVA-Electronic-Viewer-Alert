using System;
using System.IO;

namespace Eva
{
    /// <summary>Ablageorte. Einstellungen roamen (%APPDATA%), Cache, Protokoll und Token bleiben lokal.</summary>
    internal static class Paths
    {
        public static string AppDir { get; private set; }
        public static string RoamingDir { get; private set; }
        public static string LocalDir { get; private set; }

        /// <summary>Testmodus mit eigenem Datenordner: dann kein Autostart-Eintrag.</summary>
        public static bool IsCustom { get; private set; }

        public static string CacheDir => Path.Combine(LocalDir, "cache");
        public static string AvatarDir => Path.Combine(CacheDir, "avatars");
        public static string HeroDir => Path.Combine(CacheDir, "hero");
        public static string SettingsFile => Path.Combine(RoamingDir, "settings.json");
        public static string TokenFile => Path.Combine(LocalDir, "token.dat");
        public static string LogFile => Path.Combine(LocalDir, "eva.log");
        public static string LogoFile => Path.Combine(LocalDir, "eva_logo.png");
        public static string SoundsDir => Path.Combine(AppDir, "sounds");

        public static void Init(string customDir)
        {
            AppDir = AppDomain.CurrentDomain.BaseDirectory;
            if (!string.IsNullOrWhiteSpace(customDir))
            {
                IsCustom = true;
                string full = Path.GetFullPath(customDir);
                RoamingDir = Path.Combine(full, "roaming");
                LocalDir = Path.Combine(full, "local");
            }
            else
            {
                RoamingDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EVA");
                LocalDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EVA");
            }

            Directory.CreateDirectory(RoamingDir);
            Directory.CreateDirectory(LocalDir);
            Directory.CreateDirectory(AvatarDir);
            Directory.CreateDirectory(HeroDir);
        }
    }
}
