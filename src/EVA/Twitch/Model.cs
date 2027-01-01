using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Reflection;

namespace Eva.Twitch
{
    internal static class TwitchApp
    {
        /// <summary>
        /// Client-ID der eigenen Twitch-App für die optionale Anmeldung (Weg A).
        /// Anlegen unter https://dev.twitch.tv/console, Client-Typ "Öffentlich" (Public).
        /// Die Client-ID ist kein Geheimnis und darf im Programm stehen. Leer = Anmeldung aus.
        /// </summary>
        public const string ClientId = "9h3pn8z4oxd7haq5vfbv0w7x1idsly";

        public const string Scopes = "user:read:follows";

        public static bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId);

        /// <summary>Ab so vielen Kanälen in der Liste ist die Anmeldung Pflicht.</summary>
        public const int LoginRequiredFrom = 20;

        /// <summary>Ohne eingerichtete Anmeldung (leere Client-ID) gilt die Grenze nicht.</summary>
        public static bool NeedsLogin(int channelCount) => IsConfigured && channelCount >= LoginRequiredFrom;
    }

    public sealed class ChannelInfo
    {
        public string Login;
        public string DisplayName;
        public string ProfileImageUrl;
        public bool Exists = true;
        public bool IsLive;
        public string StreamId;
        public string Title;
        public string Game;
        public DateTime? StartedAtUtc;
        public int Viewers;

        public string Url => "https://www.twitch.tv/" + Login;

        /// <summary>
        /// Twitchs Popout-Player ohne Ton. Die Kanalseite ignoriert "muted", der Player beachtet es
        /// (getestet 01.01.2027). Ohne Chat; den Ton schaltet man im Player ein.
        /// </summary>
        public string MutedPlayerUrl =>
            "https://player.twitch.tv/?channel=" + Uri.EscapeDataString(Login ?? "") + "&parent=twitch.tv&muted=true&player=popout";
        public string Name => string.IsNullOrEmpty(DisplayName) ? Login : DisplayName;

        /// <summary>Kennung eines Streams, gleich für GQL und Helix (Startzeit auf die Minute).</summary>
        public string StreamKey => Login + "|" + (StartedAtUtc?.ToString("yyyyMMddHHmm") ?? StreamId ?? "live");

        public ChannelInfo Clone() => (ChannelInfo)MemberwiseClone();
    }

    public enum CheckStatus
    {
        Ok,
        /// <summary>Netz weg, Zeitüberschreitung oder Serverfehler: vorübergehend.</summary>
        Offline,
        /// <summary>Antwort passt nicht mehr (z. B. GQL gesperrt oder geändert).</summary>
        Broken,
        /// <summary>Anmeldung ungültig und nicht erneuerbar.</summary>
        AuthLost,
        /// <summary>Zu viele Kanäle für die Abfrage ohne Anmeldung.</summary>
        LoginLimit
    }

    public sealed class CheckResult
    {
        public CheckStatus Status = CheckStatus.Ok;
        public string Source;
        public string Error;
        public Dictionary<string, ChannelInfo> Channels = new Dictionary<string, ChannelInfo>(StringComparer.OrdinalIgnoreCase);

        public static CheckResult Fail(CheckStatus status, string source, string error) =>
            new CheckResult { Status = status, Source = source, Error = error };
    }

    internal static class Http
    {
        public static readonly HttpClient Client = Create();

        public static string Version => Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        static HttpClient Create()
        {
            try
            {
                // .NET 4.8 nutzt standardmäßig die TLS-Vorgaben von Windows. Nur bei alten Vorgaben TLS 1.2 ergänzen.
                if (ServicePointManager.SecurityProtocol != SecurityProtocolType.SystemDefault)
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch { }

            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("EVA/" + Version + " (Windows)");
            return client;
        }

        public static string Short(string text, int max = 200)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Replace("\r", " ").Replace("\n", " ");
            return text.Length <= max ? text : text.Substring(0, max) + "…";
        }
    }
}
