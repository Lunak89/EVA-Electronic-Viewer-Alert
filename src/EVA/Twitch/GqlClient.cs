using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Eva.Twitch
{
    /// <summary>
    /// Weg B: Abfrage ohne Anmeldung über die Schnittstelle, die auch twitch.tv selbst nutzt.
    /// Inoffiziell. Fällt sie weg, meldet der Aufrufer "Anmeldung nötig".
    /// </summary>
    internal static class GqlClient
    {
        const string Url = "https://gql.twitch.tv/gql";
        const string WebClientId = "kimne78kx3ncx6brgo4mv6wki5h1ko";
        const string Query =
            "query EvaLive($logins:[String!]){users(logins:$logins){id login displayName profileImageURL(width:300) " +
            "broadcastSettings{title} stream{id createdAt viewersCount type game{name displayName}}}}";
        const int ChunkSize = 50;

        public static async Task<CheckResult> FetchAsync(IList<string> logins, CancellationToken ct)
        {
            // Testschalter: simuliert eine gesperrte Schnittstelle (Fallback-Hinweis prüfen)
            if (Environment.GetEnvironmentVariable("EVA_TEST_GQL_BROKEN") == "1")
                return CheckResult.Fail(CheckStatus.Broken, "gql", "Test: EVA_TEST_GQL_BROKEN=1");

            var result = new CheckResult { Source = "gql" };
            for (int start = 0; start < logins.Count; start += ChunkSize)
            {
                var chunk = logins.Skip(start).Take(ChunkSize).ToList();
                var body = J.Serialize(new Dictionary<string, object>
                {
                    ["query"] = Query,
                    ["variables"] = new Dictionary<string, object> { ["logins"] = chunk }
                });

                string text;
                int code;
                try
                {
                    using (var req = new HttpRequestMessage(HttpMethod.Post, Url))
                    {
                        req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                        req.Headers.TryAddWithoutValidation("Client-ID", WebClientId);
                        using (var resp = await Http.Client.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            code = (int)resp.StatusCode;
                            text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        }
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is WebException)
                {
                    return CheckResult.Fail(CheckStatus.Offline, "gql", ex.GetBaseException().Message);
                }

                if (code >= 500 || code == 429)
                    return CheckResult.Fail(CheckStatus.Offline, "gql", "HTTP " + code);
                if (code != 200)
                    return CheckResult.Fail(CheckStatus.Broken, "gql", "HTTP " + code + " " + Http.Short(text));

                object root;
                try { root = J.Parse(text); }
                catch (Exception ex) { return CheckResult.Fail(CheckStatus.Broken, "gql", "JSON: " + ex.Message); }

                var users = J.Arr(J.Get(root, "data"), "users");
                if (users == null)
                    return CheckResult.Fail(CheckStatus.Broken, "gql", "data.users fehlt: " + Http.Short(text));

                for (int i = 0; i < chunk.Count; i++)
                {
                    object u = i < users.Count ? users[i] : null;
                    var info = new ChannelInfo { Login = chunk[i] };
                    if (u == null)
                    {
                        info.Exists = false;
                    }
                    else
                    {
                        info.DisplayName = J.Str(u, "displayName");
                        info.ProfileImageUrl = J.Str(u, "profileImageURL");
                        info.Title = J.Str(J.Get(u, "broadcastSettings"), "title");
                        object s = J.Get(u, "stream");
                        if (s != null)
                        {
                            info.IsLive = true;
                            info.StreamId = J.Str(s, "id");
                            info.Viewers = J.Int(s, "viewersCount");
                            info.StartedAtUtc = J.Date(s, "createdAt");
                            object g = J.Get(s, "game");
                            info.Game = J.Str(g, "displayName") ?? J.Str(g, "name");
                        }
                    }
                    result.Channels[info.Login] = info;
                }
            }
            return result;
        }
    }
}
