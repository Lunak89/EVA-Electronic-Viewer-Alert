using System;
using Microsoft.Win32;

namespace Eva.Open
{
    /// <summary>
    /// Eigenes Adressschema "eva-open:kanal", damit Klicks auf die Windows-Meldung über EVA laufen
    /// und den gewählten Browser nutzen. Nur im Benutzerzweig, ohne Adminrechte.
    /// </summary>
    internal static class Protocol
    {
        public const string Scheme = "eva-open";
        const string Key = @"Software\Classes\" + Scheme;

        public static bool Register(Options opt)
        {
            try
            {
                string exe = System.Windows.Forms.Application.ExecutablePath;
                string data = string.IsNullOrEmpty(opt.DataDir) ? "" : $"--data \"{opt.DataDir}\" ";
                using (var k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    k.SetValue(null, "URL:EVA – Stream öffnen");
                    k.SetValue("URL Protocol", "");
                    using (var icon = k.CreateSubKey("DefaultIcon")) icon.SetValue(null, $"\"{exe}\",0");
                    using (var cmd = k.CreateSubKey(@"shell\open\command"))
                        cmd.SetValue(null, $"\"{exe}\" {data}--open \"%1\"");
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Adressschema nicht registriert: " + ex.Message);
                return false;
            }
        }

        public static void Unregister()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(Key, false); }
            catch (Exception ex) { Log.Warn("Adressschema nicht entfernt: " + ex.Message); }
        }

        public static string UrlFor(string login) => Scheme + ":" + login;

        /// <summary>Kanalname aus "eva-open:name" (auch "eva-open://name/"), sonst null.</summary>
        public static string ParseLogin(string arg)
        {
            if (string.IsNullOrWhiteSpace(arg)) return null;
            string s = arg.Trim();
            if (!s.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase)) return null;
            s = s.Substring(Scheme.Length + 1).Trim('/', ' ');
            return Channels.Normalize(s);
        }
    }
}
