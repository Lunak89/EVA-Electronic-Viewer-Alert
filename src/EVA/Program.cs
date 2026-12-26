using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

namespace Eva
{
    internal sealed class Options
    {
        /// <summary>Eigener Datenordner (Testmodus, kein Autostart-Eintrag).</summary>
        public string DataDir;
        /// <summary>Start durch Windows: kein Willkommensfenster.</summary>
        public bool Autostart;
        public string SelfTestDir;
        public List<string> SelfTestLogins = new List<string>();
        public int ExitAfterSeconds;
        public bool TestNotificationOnStart;
        public bool OpenSettings;
        /// <summary>Nach einem Update: auf das Ende der alten Version warten.</summary>
        public int WaitPid;
        /// <summary>Nach einem Update: bisherige Version (für die Erfolgsmeldung).</summary>
        public string UpdatedFrom;
        /// <summary>Aufruf über das Adressschema eva-open (Klick auf eine Meldung).</summary>
        public string OpenArg;
    }

    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            var opt = Parse(args);
            Paths.Init(opt.DataDir);
            Log.Info($"EVA {Twitch.Http.Version} startet. {OsInfo.Describe()}. Argumente: {string.Join(" ", args)}");

            if (opt.SelfTestDir != null) return SelfTest.Run(opt);

            // Klick auf eine Windows-Meldung (eva-open:kanal): Stream im gewählten Browser öffnen, dann beenden.
            if (opt.OpenArg != null)
            {
                string login = Open.Protocol.ParseLogin(opt.OpenArg);
                if (login == null) { Log.Warn("Ungültiger Aufruf: " + opt.OpenArg); return 1; }
                Notify.Notifier.OpenSettings = SettingsStore.Load();
                Notify.Notifier.OpenUrl("https://www.twitch.tv/" + login);
                return 0;
            }

            // Nach einem Update hält die alte Version noch die Sperre: kurz auf ihr Ende warten.
            if (opt.WaitPid > 0) Update.Updater.WaitForProcess(opt.WaitPid);

            string id = "EVA_ElectronicViewerAlert_" + Hash(Paths.LocalDir.ToLowerInvariant());
            using (var mutex = new Mutex(true, "Local\\" + id, out bool first))
            {
                if (!first)
                {
                    // EVA läuft schon: dort die Einstellungen öffnen.
                    try { using (var ev = EventWaitHandle.OpenExisting("Local\\" + id + "_show")) ev.Set(); } catch { }
                    return 0;
                }
                Update.Updater.CleanupAfterUpdate();
                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\" + id + "_show"))
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += (s, e) => Log.Error("Fehler im Fenster-Thread", e.Exception);
                    AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Error("Unbehandelter Fehler", e.ExceptionObject as Exception);
                    SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

                    // Einrichtung beim ersten Start bzw. beim Start aus einem temporären Ordner.
                    // Wurde EVA umkopiert, startet die Kopie und diese Instanz endet hier.
                    if (Setup.SetupFlow.Run(opt)) return 0;

                    using (var ctx = new EvaContext(opt, showEvent))
                        Application.Run(ctx);
                }
            }
            Log.Info("EVA beendet");
            return 0;
        }

        static Options Parse(string[] args)
        {
            var o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                string Next() => i + 1 < args.Length ? args[++i] : null;
                switch (a)
                {
                    case "--data": o.DataDir = Next(); break;
                    case "--autostart": o.Autostart = true; break;
                    case "--selftest": o.SelfTestDir = Next(); break;
                    case "--logins":
                        foreach (var l in (Next() ?? "").Split(','))
                            if (Channels.Normalize(l) is string n) o.SelfTestLogins.Add(n);
                        break;
                    case "--exit-after": int.TryParse(Next(), out o.ExitAfterSeconds); break;
                    case "--test-notification": o.TestNotificationOnStart = true; break;
                    case "--settings": o.OpenSettings = true; break;
                    case "--wait-pid": int.TryParse(Next(), out o.WaitPid); break;
                    case "--updated-from": o.UpdatedFrom = Next(); break;
                    case "--open": o.OpenArg = Next(); break;
                }
            }
            return o;
        }

        static string Hash(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char c in s) { h ^= c; h *= 16777619; }
                return h.ToString("x8");
            }
        }
    }
}
