using System.Collections.Generic;
using System.Globalization;

namespace Eva
{
    /// <summary>Texte auf Deutsch und Englisch. "auto" folgt der Windows-Sprache.</summary>
    internal static class L
    {
        public static bool German { get; private set; } = true;

        public static void Apply(string setting)
        {
            if (setting == "de") German = true;
            else if (setting == "en") German = false;
            else German = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
        }

        public static string T(string key) =>
            Texts.TryGetValue(key, out string[] v) ? (German ? v[0] : v[1]) : key;

        public static string F(string key, params object[] args) => string.Format(T(key), args);

        static readonly Dictionary<string, string[]> Texts = new Dictionary<string, string[]>
        {
            ["app.name"] = new[] { "EVA – Electronic Viewer Alert", "EVA – Electronic Viewer Alert" },

            // Status
            ["status.nobody"] = new[] { "Niemand live", "Nobody live" },
            ["status.one"] = new[] { "1 Kanal live", "1 channel live" },
            ["status.many"] = new[] { "{0} Kanäle live", "{0} channels live" },
            ["status.offline"] = new[] { "Keine Verbindung zu Twitch", "No connection to Twitch" },
            ["status.login"] = new[] { "Anmeldung nötig", "Sign-in required" },
            ["status.starting"] = new[] { "Startet …", "Starting …" },
            ["status.nochannels"] = new[] { "Keine Kanäle eingetragen", "No channels added" },

            // Menü
            ["menu.test"] = new[] { "Benachrichtigung testen", "Test notification" },
            ["menu.check"] = new[] { "Jetzt prüfen", "Check now" },
            ["menu.settings"] = new[] { "Einstellungen …", "Settings …" },
            ["menu.logs"] = new[] { "Protokollordner öffnen", "Open log folder" },
            ["menu.exit"] = new[] { "Beenden", "Exit" },

            // Taskleiste
            ["bar.offline"] = new[] { "offline", "offline" },
            ["bar.live"] = new[] { "EVA: LIVE", "EVA: LIVE" },
            ["bar.livemany"] = new[] { "EVA: {0} LIVE", "EVA: {0} LIVE" },
            ["bar.noconn"] = new[] { "kein Netz", "no network" },
            ["bar.login"] = new[] { "Login nötig", "sign in" },
            ["bar.nochannels"] = new[] { "keine Kanäle", "no channels" },

            // Meldung
            ["toast.live"] = new[] { "{0} ist live", "{0} is live" },
            ["toast.test"] = new[] { "TEST: {0} ist live", "TEST: {0} is live" },
            ["toast.testline"] = new[] { "So sieht eine EVA-Meldung aus.", "This is what an EVA alert looks like." },
            ["toast.watch"] = new[] { "Ansehen", "Watch" },
            ["toast.close"] = new[] { "Schließen", "Close" },
            ["hero.incoming"] = new[] { ">> EINGEHENDE ÜBERTRAGUNG", ">> INCOMING TRANSMISSION" },
            ["hero.test"] = new[] { ">> TESTÜBERTRAGUNG", ">> TEST TRANSMISSION" },
            ["hero.footer"] = new[] { "E.V.A. // ELECTRONIC VIEWER ALERT", "E.V.A. // ELECTRONIC VIEWER ALERT" },
            ["hero.viewers"] = new[] { "{0} Zuschauer", "{0} viewers" },

            // Einstellungen
            ["settings.title"] = new[] { "EVA – Einstellungen", "EVA – Settings" },
            ["settings.welcome"] = new[]
            {
                "Willkommen bei EVA. Trag hier die Kanäle ein, die du nicht verpassen willst. " +
                "EVA läuft danach im Infobereich und in der Taskleiste und meldet sich, sobald jemand live geht.",
                "Welcome to EVA. Add the channels you don't want to miss. " +
                "EVA then runs in the notification area and on the taskbar and alerts you as soon as someone goes live."
            },
            ["settings.channels"] = new[] { "Kanäle", "Channels" },
            ["tab.channels"] = new[] { "Kanäle", "Channels" },
            ["tab.display"] = new[] { "Anzeige", "Display" },
            ["tab.open"] = new[] { "Stream öffnen", "Opening streams" },
            ["tab.account"] = new[] { "Twitch-Konto", "Twitch account" },
            ["col.channel"] = new[] { "Kanal", "Channel" },
            ["col.status"] = new[] { "Status", "Status" },
            ["col.notify"] = new[] { "Live-Alarm", "Live alert" },
            ["col.autoopen"] = new[] { "Auto-Öffnen", "Auto-open" },
            ["col.autoopen.tip"] = new[] { "Stream beim Live-Start automatisch im Browser öffnen", "Open the stream in the browser automatically when it goes live" },
            ["col.notify.tip"] = new[] { "Windows-Meldung zeigen, wenn der Kanal live geht", "Show a Windows notification when the channel goes live" },
            ["settings.addlabel"] = new[] { "Kanalname oder Link:", "Channel name or link:" },
            ["settings.add"] = new[] { "Hinzufügen", "Add" },
            ["settings.remove"] = new[] { "Entfernen", "Remove" },
            ["settings.import"] = new[] { "Twitch-Follows importieren …", "Import Twitch follows …" },
            ["settings.import.needlogin"] = new[]
            {
                "Für den Import meldest du dich einmal bei Twitch an. Jetzt anmelden?",
                "To import, sign in to Twitch once. Sign in now?"
            },
            ["settings.invalid"] = new[] { "„{0}“ ist kein gültiger Twitch-Kanalname.", "\"{0}\" is not a valid Twitch channel name." },
            ["settings.exists"] = new[] { "„{0}“ ist schon in der Liste.", "\"{0}\" is already in the list." },
            ["settings.display"] = new[] { "Anzeige und Verhalten", "Display and behavior" },
            ["settings.taskbar"] = new[] { "Anzeige in der Taskleiste", "Show on the taskbar" },
            ["settings.transparent"] = new[] { "Transparenter Hintergrund", "Transparent background" },
            ["settings.offset"] = new[] { "Nach links verschieben (Pixel):", "Move left (pixels):" },
            ["settings.autostart"] = new[] { "Mit Windows starten", "Start with Windows" },
            ["settings.startnotify"] = new[] { "Beim Start melden, wer schon live ist", "On start, notify about channels that are already live" },
            ["settings.sounds"] = new[] { "Töne abspielen", "Play sounds" },
            ["settings.soundfolder"] = new[] { "Sound-Ordner öffnen", "Open sound folder" },
            ["settings.quiet"] = new[]
            {
                "Bei Vollbild still bleiben: kein Ton, nichts automatisch öffnen",
                "Stay quiet in full screen: no sound, nothing opens automatically"
            },
            ["settings.quiet.tip"] = new[]
            {
                "Gilt bei Spielen, Filmen und Präsentationen im Vollbild. Die Windows-Meldung erscheint trotzdem im Info-Center.",
                "Applies to full-screen games, videos and presentations. The Windows notification still goes to the Action Center."
            },
            ["settings.offset.tip"] = new[]
            {
                "Schiebt die Anzeige nach links, falls sie etwas in der Taskleiste verdeckt.",
                "Moves the display to the left if it covers something on the taskbar."
            },
            ["settings.language"] = new[] { "Sprache / Language:", "Sprache / Language:" },
            ["lang.auto"] = new[] { "Automatisch (Windows)", "Automatic (Windows)" },
            ["lang.de"] = new[] { "Deutsch", "Deutsch" },
            ["lang.en"] = new[] { "English", "English" },
            ["settings.account"] = new[] { "Twitch-Konto (optional)", "Twitch account (optional)" },
            ["settings.notlogged"] = new[] { "Nicht angemeldet. EVA funktioniert auch ohne Anmeldung.", "Not signed in. EVA also works without signing in." },
            ["settings.logged"] = new[] { "Angemeldet als {0}. EVA darf nur deine gefolgten Kanäle lesen.", "Signed in as {0}. EVA can only read the channels you follow." },
            ["settings.login"] = new[] { "Mit Twitch anmelden …", "Sign in with Twitch …" },
            ["settings.logout"] = new[] { "Abmelden", "Sign out" },
            ["settings.whatcan"] = new[] { "Was darf EVA?", "What can EVA do?" },
            ["settings.test"] = new[] { "Benachrichtigung testen", "Test notification" },
            ["settings.close"] = new[] { "Schließen", "Close" },
            ["settings.notconfigured"] = new[]
            {
                "In dieser EVA-Version ist die Twitch-Anmeldung noch nicht eingerichtet.",
                "Twitch sign-in is not set up in this EVA version yet."
            },
            ["st.live"] = new[] { "LIVE", "LIVE" },
            ["st.offline"] = new[] { "offline", "offline" },
            ["st.notfound"] = new[] { "nicht gefunden", "not found" },
            ["st.unknown"] = new[] { "–", "–" },

            // Anmeldung
            ["login.title"] = new[] { "Mit Twitch anmelden (optional)", "Sign in with Twitch (optional)" },
            ["login.explain"] = new[]
            {
                "Warum anmelden?\n" +
                "EVA kann dann die Kanäle übernehmen, denen du auf Twitch folgst. Und falls Twitch die Abfrage " +
                "ohne Anmeldung einmal sperrt, läuft EVA damit weiter.\n\n" +
                "Was EVA darf:\n" +
                "Nur die Liste der Kanäle lesen, denen du folgst.\n\n" +
                "Was EVA nicht darf:\n" +
                "Chatten, Kanälen folgen oder entfolgen, Abos oder Zahlungsdaten sehen. Dein Passwort sieht EVA nie.\n\n" +
                "So läuft es:\n" +
                "Die Anmeldung passiert in deinem Browser direkt auf twitch.tv. Gib dort nur einen Code ein, " +
                "der hier in diesem Fenster steht. Twitch zeigt dir dort den Namen der App und genau dieses eine Recht an.\n\n" +
                "Zurücknehmen:\n" +
                "Jederzeit mit „Abmelden“ in EVA oder auf twitch.tv unter Einstellungen > Verbindungen.",

                "Why sign in?\n" +
                "EVA can then import the channels you follow on Twitch. And if Twitch ever blocks checking " +
                "without signing in, EVA keeps working.\n\n" +
                "What EVA can do:\n" +
                "Only read the list of channels you follow.\n\n" +
                "What EVA cannot do:\n" +
                "Chat, follow or unfollow channels, see subscriptions or payment details. EVA never sees your password.\n\n" +
                "How it works:\n" +
                "You sign in in your own browser directly on twitch.tv. Only enter a code that is shown in this window. " +
                "Twitch shows you the app name and exactly this one permission.\n\n" +
                "Undo:\n" +
                "Any time with \"Sign out\" in EVA or on twitch.tv under Settings > Connections."
            },
            ["login.start"] = new[] { "Weiter zu Twitch", "Continue to Twitch" },
            ["login.code"] = new[] { "Dein Code:", "Your code:" },
            ["login.codehint"] = new[]
            {
                "Twitch wurde im Browser geöffnet. Prüfe, dass dort genau dieser Code steht, und bestätige.",
                "Twitch was opened in your browser. Check that it shows exactly this code, then confirm."
            },
            ["login.open"] = new[] { "Twitch-Seite erneut öffnen", "Open Twitch page again" },
            ["login.copy"] = new[] { "Code kopieren", "Copy code" },
            ["login.waiting"] = new[] { "Warte auf deine Bestätigung bei Twitch …", "Waiting for your confirmation on Twitch …" },
            ["login.success"] = new[] { "Angemeldet als {0}.", "Signed in as {0}." },
            ["login.failed"] = new[] { "Anmeldung fehlgeschlagen: {0}", "Sign-in failed: {0}" },
            ["login.expired"] = new[] { "Der Code ist abgelaufen. Bitte noch einmal versuchen.", "The code expired. Please try again." },
            ["login.cancel"] = new[] { "Abbrechen", "Cancel" },
            ["login.close"] = new[] { "Schließen", "Close" },

            // Import
            ["import.title"] = new[] { "Twitch-Follows importieren", "Import Twitch follows" },
            ["import.loading"] = new[] { "Lade gefolgte Kanäle …", "Loading followed channels …" },
            ["import.count"] = new[] { "{0} gefolgte Kanäle, {1} davon schon in deiner Liste. Wähle aus, für welche EVA einen Live-Alarm geben soll.", "{0} followed channels, {1} of them already in your list. Choose which ones should get a live alert." },
            ["import.filter"] = new[] { "Suchen:", "Search:" },
            ["import.all"] = new[] { "Alle", "All" },
            ["import.none"] = new[] { "Keine", "None" },
            ["import.ok"] = new[] { "Übernehmen", "Add selected" },
            ["import.error"] = new[] { "Konnte die Follows nicht laden: {0}", "Could not load follows: {0}" },

            // Hinweise
            ["prompt.broken.title"] = new[] { "EVA braucht eine Anmeldung", "EVA needs a sign-in" },
            ["prompt.broken"] = new[]
            {
                "Twitch hat den Zugang ohne Anmeldung geändert. Derzeit funktioniert EVA nur mit einer Anmeldung bei Twitch.\n\n" +
                "Die Anmeldung läuft direkt auf twitch.tv. EVA sieht dein Passwort nie und darf nur die Liste der Kanäle lesen, " +
                "denen du folgst.\n\nJetzt anmelden?",
                "Twitch changed access without signing in. For now, EVA only works with a Twitch sign-in.\n\n" +
                "You sign in directly on twitch.tv. EVA never sees your password and can only read the list of channels you follow.\n\n" +
                "Sign in now?"
            },
            ["prompt.broken.noconfig"] = new[]
            {
                "Twitch hat den Zugang ohne Anmeldung geändert. Diese EVA-Version kann gerade nicht prüfen, wer live ist. " +
                "Bitte schau, ob es eine neue Version von EVA gibt.",
                "Twitch changed access without signing in. This EVA version currently cannot check who is live. " +
                "Please check whether a new EVA version is available."
            },
            ["reconnect.title"] = new[] { "Bitte neu verbinden", "Please reconnect" },
            ["reconnect.text"] = new[]
            {
                "Deine Anmeldung bei Twitch ist abgelaufen oder wurde zurückgenommen.\n\n" +
                "EVA prüft solange ohne Anmeldung weiter. Funktionen, die eine Anmeldung brauchen, gehen erst wieder, " +
                "wenn du dich neu verbindest.",
                "Your Twitch sign-in has expired or was revoked.\n\n" +
                "EVA keeps checking without it for now. Features that need a sign-in only work again after you reconnect."
            },
            ["reconnect.now"] = new[] { "Jetzt neu verbinden", "Reconnect now" },
            ["reconnect.later"] = new[] { "Später", "Later" },
            ["reconnect.never"] = new[] { "Nicht mehr fragen", "Don't ask again" },
            ["menu.reconnect"] = new[] { "Bitte neu verbinden …", "Please reconnect …" },
            ["settings.reconnect"] = new[]
            {
                "Bitte neu verbinden: Deine Twitch-Anmeldung ist abgelaufen oder wurde zurückgenommen.",
                "Please reconnect: your Twitch sign-in has expired or was revoked."
            },
            ["settings.reconnect.button"] = new[] { "Neu verbinden …", "Reconnect …" },
            ["connlost"] = new[] { "EVA erreicht Twitch gerade nicht. Ich versuche es weiter.", "EVA can't reach Twitch right now. I'll keep trying." },

            // Updates
            ["menu.update"] = new[] { "Nach Updates suchen", "Check for updates" },
            ["settings.autoupdate"] = new[]
            {
                "Einmal am Tag nach Updates suchen (fragt vor dem Installieren)",
                "Check for updates once a day (asks before installing)"
            },
            ["settings.autoupdate.tip"] = new[]
            {
                "EVA fragt dafür nur die öffentliche Release-Seite von EVA auf GitHub ab. Es werden keine Daten über dich gesendet.",
                "EVA only checks EVA's public release page on GitHub. No data about you is sent."
            },
            ["settings.checkupdate"] = new[] { "Jetzt suchen", "Check now" },
            ["update.title"] = new[] { "Neue EVA-Version", "New EVA version" },
            ["update.available"] = new[]
            {
                "EVA {0} ist verfügbar. Du hast {1}.\n\n" +
                "Beim Aktualisieren lädt EVA die neue Version von GitHub (github.com/Lunak89), prüft die Prüfsumme und startet neu. " +
                "Deine Einstellungen und eigenen Töne bleiben erhalten.",
                "EVA {0} is available. You have {1}.\n\n" +
                "When updating, EVA downloads the new version from GitHub (github.com/Lunak89), checks its checksum and restarts. " +
                "Your settings and your own sounds are kept."
            },
            ["update.now"] = new[] { "Jetzt aktualisieren", "Update now" },
            ["update.notes"] = new[] { "Was ist neu?", "What's new?" },
            ["update.later"] = new[] { "Später", "Later" },
            ["update.latest"] = new[] { "Du hast die neueste Version ({0}).", "You have the latest version ({0})." },
            ["update.checkfailed"] = new[] { "EVA konnte nicht nach Updates suchen: {0}", "EVA could not check for updates: {0}" },
            ["update.downloading"] = new[] { "Lade EVA {0} …", "Downloading EVA {0} …" },
            ["update.failed"] = new[]
            {
                "Das Update ist fehlgeschlagen: {0}\n\nEVA läuft mit der bisherigen Version weiter. Du kannst die neue Version auch selbst herunterladen. Download-Seite öffnen?",
                "The update failed: {0}\n\nEVA keeps running the current version. You can also download the new version yourself. Open the download page?"
            },
            ["update.notwritable"] = new[]
            {
                "EVA darf seinen eigenen Ordner nicht ändern:\n{0}\n\nLade die neue Version bitte selbst herunter. Download-Seite öffnen?",
                "EVA is not allowed to change its own folder:\n{0}\n\nPlease download the new version yourself. Open the download page?"
            },
            ["update.manualonly"] = new[]
            {
                "Diese Version kann EVA nicht selbst installieren, weil GitHub keine Prüfsumme dafür liefert. Download-Seite öffnen?",
                "EVA cannot install this version by itself because GitHub provides no checksum for it. Open the download page?"
            },
            ["update.done"] = new[] { "EVA wurde von v{0} auf {1} aktualisiert.", "EVA was updated from v{0} to {1}." },

            // Einrichtung
            ["setup.title"] = new[] { "EVA einrichten", "Set up EVA" },
            ["setup.temp"] = new[]
            {
                "EVA läuft gerade aus einem temporären Ordner, vermutlich direkt aus der ZIP-Datei:\n{0}\n\n" +
                "Diesen Ordner löscht Windows oder das Entpackprogramm wieder. Dann findet der Autostart EVA nicht mehr, und Updates klappen nicht.",
                "EVA is currently running from a temporary folder, probably straight from the ZIP file:\n{0}\n\n" +
                "Windows or the unzip program deletes this folder again. Autostart then can't find EVA, and updates fail."
            },
            ["setup.intro"] = new[] { "Wie soll EVA eingerichtet werden? Adminrechte sind dafür nicht nötig.", "How should EVA be set up? No admin rights needed." },
            ["setup.copy"] = new[] { "EVA hierhin kopieren und von dort starten:", "Copy EVA here and start it from there:" },
            ["setup.copy.hint"] = new[]
            {
                "Das ist der übliche Ort für Programme, die ohne Adminrechte laufen. Finden kannst du EVA über das Startmenü oder die Windows-Suche.",
                "This is the usual place for programs that run without admin rights. You find EVA via the Start menu or Windows search."
            },
            ["setup.autostart"] = new[] { "Mit Windows starten", "Start with Windows" },
            ["setup.startmenu"] = new[] { "Eintrag im Startmenü (auch für die Windows-Suche)", "Start menu entry (also for Windows search)" },
            ["setup.desktop"] = new[] { "Verknüpfung auf dem Desktop", "Desktop shortcut" },
            ["setup.ok"] = new[] { "Einrichten", "Set up" },
            ["setup.skip"] = new[] { "Ohne Einrichtung starten", "Start without setup" },
            ["setup.skip.temp"] = new[] { "Trotzdem von hier starten", "Start from here anyway" },
            ["setup.failed"] = new[] { "EVA konnte nicht kopiert werden: {0}\n\nEVA startet erst einmal von hier.", "EVA could not be copied: {0}\n\nEVA starts from here for now." },
            ["menu.folder"] = new[] { "EVA-Ordner öffnen", "Open EVA folder" },

            // Stream öffnen
            ["settings.open"] = new[] { "Stream öffnen", "Opening streams" },
            ["settings.browser"] = new[] { "Browser:", "Browser:" },
            ["settings.browser.default"] = new[] { "Windows-Standardbrowser", "Windows default browser" },
            ["settings.newwindow"] = new[] { "Als neues Fenster öffnen (statt als neuer Tab)", "Open as a new window (instead of a new tab)" },
            ["settings.newwindow.tip"] = new[]
            {
                "Klappt mit Chrome, Edge, Firefox, Brave, Vivaldi und Opera. Bei anderen Browsern öffnet sich ein Tab.",
                "Works with Chrome, Edge, Firefox, Brave, Vivaldi and Opera. Other browsers open a tab."
            },

            // Entfernen
            ["settings.uninstall"] = new[] { "EVA entfernen …", "Remove EVA …" },
            ["settings.uninstall.tip"] = new[]
            {
                "Entfernt Autostart, Einstellungen, Zwischenspeicher und Registry-Eintrag. Die Datei EVA.exe löschst du danach selbst.",
                "Removes autostart, settings, cache and registry entry. You delete EVA.exe yourself afterwards."
            },
            ["uninstall.title"] = new[] { "EVA entfernen", "Remove EVA" },
            ["uninstall.intro"] = new[] { "Damit entfernst du EVA von diesem PC:", "This removes EVA from this PC:" },
            ["uninstall.item.autostart"] = new[] { "Autostart-Eintrag", "Autostart entry" },
            ["uninstall.item.settings"] = new[] { "Einstellungen und Kanalliste", "Settings and channel list" },
            ["uninstall.item.cache"] = new[] { "Zwischenspeicher und Protokoll", "Cache and log" },
            ["uninstall.item.registry"] = new[] { "Einträge für Windows-Meldungen in der Registry", "Registry entries for Windows notifications" },
            ["uninstall.item.shortcuts"] = new[] { "Verknüpfungen im Startmenü und auf dem Desktop", "Shortcuts in the Start menu and on the desktop" },
            ["uninstall.item.login"] = new[] { "Twitch-Anmeldung (wird bei Twitch widerrufen)", "Twitch sign-in (revoked at Twitch)" },
            ["uninstall.outro"] = new[]
            {
                "Danach beendet sich EVA, und der Explorer zeigt dir den Ordner mit EVA.exe. Den löschst du selbst.\n\nDas lässt sich nicht rückgängig machen.",
                "EVA then exits, and Explorer shows you the folder with EVA.exe. You delete it yourself.\n\nThis cannot be undone."
            },
            ["uninstall.yes"] = new[] { "EVA entfernen", "Remove EVA" },
            ["uninstall.no"] = new[] { "Abbrechen", "Cancel" },
            ["uninstall.done"] = new[]
            {
                "EVA ist entfernt.\n\nNach dem Schließen dieser Meldung beendet sich EVA. Lösche dann noch den Ordner mit EVA.exe, der Explorer zeigt ihn dir:\n{0}",
                "EVA has been removed.\n\nEVA exits when you close this message. Then delete the folder with EVA.exe, Explorer shows it to you:\n{0}"
            },
            ["uninstall.partial"] = new[]
            {
                "Nicht alles ließ sich entfernen:\n{0}\n\nDu kannst das von Hand löschen.",
                "Not everything could be removed:\n{0}\n\nYou can delete it by hand."
            },
        };
    }
}
