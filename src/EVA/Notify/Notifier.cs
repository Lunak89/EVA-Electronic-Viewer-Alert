using System;
using System.Diagnostics;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Eva.Twitch;

namespace Eva.Notify
{
    /// <summary>Baut die Live-Meldung (Banner, Text, Knöpfe), spielt Töne und öffnet Streams.</summary>
    internal sealed class Notifier
    {
        readonly NotifyIcon _tray;
        readonly SynchronizationContext _ui;
        string _balloonUrl;

        public Notifier(NotifyIcon tray, SynchronizationContext ui)
        {
            _tray = tray;
            _ui = ui;
            _tray.BalloonTipClicked += (s, e) => { if (_balloonUrl != null) OpenUrl(_balloonUrl); };
        }

        public async Task ShowLiveAsync(ChannelInfo ch, AppSettings s, bool autoOpen, bool playSound, bool isTest)
        {
            bool quiet = !isTest && s.QuietWhenBusy && QuietState.IsBusy();
            string avatar = await AvatarCache.GetFileAsync(ch.Login, ch.ProfileImageUrl, CancellationToken.None).ConfigureAwait(false);

            string hero = null;
            try { hero = await Task.Run(() => HeroRenderer.Render(ch, avatar, isTest)).ConfigureAwait(false); }
            catch (Exception ex) { Log.Error("Banner nicht erzeugt", ex); }

            bool played = playSound && s.SoundsEnabled && !quiet && Sounds.Play(SoundKind.Live);
            bool silent = played || !s.SoundsEnabled || quiet || !playSound;

            string title = L.F(isTest ? "toast.test" : "toast.live", ch.Name);
            string line2 = !string.IsNullOrEmpty(ch.Game) ? ch.Game : (isTest ? L.T("toast.testline") : "");
            string line3 = ch.Title ?? "";
            string xml = BuildXml(ch, title, line2, line3, hero, avatar, silent);

            bool shown = Toasts.Show(xml, "live-" + ch.Login);
            Log.Info($"Meldung {(isTest ? "(Test) " : "")}{ch.Login}: toast={shown}, ton={played}, still={quiet}");
            if (!shown)
            {
                string text = string.IsNullOrEmpty(line2) ? line3 : line2 + "\n" + line3;
                _ui.Post(_ =>
                {
                    _balloonUrl = ch.Url;
                    _tray.ShowBalloonTip(15000, title, string.IsNullOrWhiteSpace(text) ? ch.Url : text, ToolTipIcon.Info);
                }, null);
            }

            if (autoOpen && !quiet && !isTest) AutoOpen(ch);
        }

        /// <summary>Einfache Hinweis-Meldung ohne Banner und ohne Ton.</summary>
        public void ShowInfo(string text)
        {
            string xml =
                "<toast><visual><binding template=\"ToastGeneric\">" +
                $"<text>{Esc(L.T("app.name"))}</text><text>{Esc(text)}</text>" +
                "</binding></visual><audio silent=\"true\"/></toast>";
            if (!Toasts.Show(xml, "info"))
                _ui.Post(_ => { _balloonUrl = null; _tray.ShowBalloonTip(10000, L.T("app.name"), text, ToolTipIcon.Info); }, null);
        }

        static string BuildXml(ChannelInfo ch, string title, string line2, string line3, string hero, string avatar, bool silent)
        {
            var sb = new StringBuilder();
            string target = ClickTarget(ch);
            sb.Append($"<toast launch=\"{Esc(target)}\" activationType=\"protocol\" duration=\"long\" useButtonStyle=\"true\">");
            sb.Append("<visual><binding template=\"ToastGeneric\">");
            sb.Append($"<text>{Esc(title)}</text>");
            if (!string.IsNullOrEmpty(line2)) sb.Append($"<text>{Esc(line2)}</text>");
            if (!string.IsNullOrEmpty(line3)) sb.Append($"<text>{Esc(line3)}</text>");
            sb.Append($"<text placement=\"attribution\">{Esc("twitch.tv/" + ch.Login)}</text>");
            if (hero != null) sb.Append($"<image placement=\"hero\" src=\"{Esc(hero)}\"/>");
            if (avatar != null) sb.Append($"<image placement=\"appLogoOverride\" src=\"{Esc(avatar)}\"/>");
            sb.Append("</binding></visual>");
            sb.Append("<actions>");
            sb.Append($"<action content=\"{Esc(L.T("toast.watch"))}\" activationType=\"protocol\" arguments=\"{Esc(target)}\" hint-buttonStyle=\"Success\"/>");
            sb.Append($"<action content=\"{Esc(L.T("toast.close"))}\" activationType=\"system\" arguments=\"dismiss\"/>");
            sb.Append("</actions>");
            if (silent) sb.Append("<audio silent=\"true\"/>");
            sb.Append("</toast>");
            return sb.ToString();
        }

        static string Esc(string s) => SecurityElement.Escape(s ?? "");

        /// <summary>Einstellungen fürs Öffnen (Browser, neues Fenster). Setzt EvaContext bzw. der --open-Aufruf.</summary>
        public static AppSettings OpenSettings { get; set; }

        /// <summary>True, wenn das Adressschema eva-open registriert ist (dann laufen Klicks auf Meldungen über EVA).</summary>
        public static bool ProtocolReady { get; set; }

        /// <summary>Anmeldestatus für "Stumm starten". Setzt EvaContext.</summary>
        public static Func<bool> IsLoggedIn { get; set; }

        /// <summary>
        /// Adresse fürs Auto-Öffnen: mit "Stumm starten" und Anmeldung der Player ohne Ton, sonst die Kanalseite.
        /// Klicks auf "Ansehen" nutzen immer die Kanalseite.
        /// </summary>
        internal static string AutoOpenUrl(ChannelInfo ch, AppSettings s, bool loggedIn) =>
            s != null && s.AutoOpenMuted && loggedIn && Channels.IsValid(ch.Login) ? ch.MutedPlayerUrl : ch.Url;

        /// <summary>Öffnet einen Stream, der gerade live gegangen ist (Auto-Öffnen).</summary>
        public static void AutoOpen(ChannelInfo ch)
        {
            bool loggedIn = IsLoggedIn?.Invoke() ?? false;
            string url = AutoOpenUrl(ch, OpenSettings, loggedIn);
            if (url == ch.Url)
            {
                if (OpenSettings?.AutoOpenMuted == true && !loggedIn) Log.Info("Stumm starten braucht eine Anmeldung, öffne die Kanalseite");
                Log.Info("Öffne automatisch " + url);
                OpenUrl(url);
                return;
            }
            Log.Info("Öffne automatisch stumm " + url);
            Open.BrowserLauncher.Open(new Uri(url), OpenSettings);
        }

        /// <summary>Öffnet nur Twitch-Adressen, im gewählten Browser.</summary>
        public static void OpenUrl(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri u) || u.Scheme != Uri.UriSchemeHttps ||
                !(u.Host == "www.twitch.tv" || u.Host == "twitch.tv"))
            {
                Log.Warn("Adresse nicht geöffnet (kein twitch.tv): " + url);
                return;
            }
            Open.BrowserLauncher.Open(u, OpenSettings);
        }

        /// <summary>Ziel für Klicks in der Meldung: eva-open bei eigenen Öffnen-Einstellungen, sonst die Twitch-Adresse.</summary>
        static string ClickTarget(ChannelInfo ch) =>
            ProtocolReady && Open.BrowserLauncher.IsCustom(OpenSettings) ? Open.Protocol.UrlFor(ch.Login) : ch.Url;
    }
}
