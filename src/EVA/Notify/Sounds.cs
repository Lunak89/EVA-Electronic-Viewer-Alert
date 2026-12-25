using System;
using System.IO;
using System.Text;
using System.Threading;

namespace Eva.Notify
{
    internal enum SoundKind { Start, Live, ConnectionLost }

    /// <summary>
    /// Spielt Dateien aus dem Ordner "sounds" neben EVA.exe (WAV oder MP3).
    /// Fehlt eine Datei, bleibt es still bzw. Windows nutzt seinen Standardton.
    /// </summary>
    internal static class Sounds
    {
        static int _counter;

        static string BaseName(SoundKind kind)
        {
            switch (kind)
            {
                case SoundKind.Start: return "eva_start";
                case SoundKind.Live: return "live";
                default: return "connection_lost";
            }
        }

        public static string Find(SoundKind kind)
        {
            foreach (string ext in new[] { ".wav", ".mp3" })
            {
                string p = Path.Combine(Paths.SoundsDir, BaseName(kind) + ext);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        /// <summary>Startet die Wiedergabe im Hintergrund. False, wenn keine Datei da ist.</summary>
        public static bool Play(SoundKind kind)
        {
            string path = Find(kind);
            if (path == null) return false;
            var t = new Thread(() => PlayBlocking(path)) { IsBackground = true, Name = "EVA-Sound" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            return true;
        }

        static void PlayBlocking(string path)
        {
            string alias = "eva" + Interlocked.Increment(ref _counter);
            try
            {
                int rc = Native.mciSendString($"open \"{path}\" type mpegvideo alias {alias}", null, 0, IntPtr.Zero);
                if (rc == 0)
                {
                    Native.mciSendString($"play {alias} wait", null, 0, IntPtr.Zero);
                    Native.mciSendString($"close {alias}", null, 0, IntPtr.Zero);
                    return;
                }
                Log.Warn($"MCI konnte {Path.GetFileName(path)} nicht öffnen (Code {rc})");
                if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                    using (var p = new System.Media.SoundPlayer(path)) p.PlaySync();
            }
            catch (Exception ex)
            {
                Log.Warn("Ton fehlgeschlagen: " + ex.Message);
            }
        }
    }

    internal static class QuietState
    {
        /// <summary>Vollbild-Spiel, Vollbild-Video oder Präsentation aktiv.</summary>
        public static bool IsBusy()
        {
            try
            {
                if (Native.SHQueryUserNotificationState(out int s) != 0) return false;
                return s == Native.QUNS_BUSY || s == Native.QUNS_RUNNING_D3D_FULL_SCREEN || s == Native.QUNS_PRESENTATION_MODE;
            }
            catch
            {
                return false;
            }
        }
    }
}
