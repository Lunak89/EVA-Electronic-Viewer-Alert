using System;
using System.IO;
using System.Text;

namespace Eva
{
    /// <summary>Einfaches Protokoll in %LOCALAPPDATA%\EVA\eva.log. Nie Tokens protokollieren.</summary>
    internal static class Log
    {
        static readonly object Gate = new object();
        const long MaxSize = 1024 * 1024;

        public static void Info(string message) => Write("INFO", message);
        public static void Warn(string message) => Write("WARN", message);

        public static void Error(string message, Exception ex = null) =>
            Write("ERROR", ex == null ? message : message + ": " + ex);

        static void Write(string level, string message)
        {
            try
            {
                if (Uninstaller.Done) return;
                lock (Gate)
                {
                    string path = Paths.LogFile;
                    if (path == null) return;
                    var fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > MaxSize)
                    {
                        string old = Path.Combine(Paths.LocalDir, "eva.old.log");
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(path, old);
                    }
                    File.AppendAllText(path,
                        $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}",
                        new UTF8Encoding(false));
                }
            }
            catch
            {
                // Protokoll darf nie die App stoppen.
            }
        }
    }
}
