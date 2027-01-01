using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Eva.Twitch
{
    /// <summary>Offizielle Twitch-API (Helix), nur nach Anmeldung.</summary>
    internal sealed class HelixClient
    {
        const string Base = "https://api.twitch.tv/helix/";
        readonly TwitchAuth _auth;
        readonly Dictionary<string, (string display, string image, DateTime at)> _users =
            new Dictionary<string, (string, string, DateTime)>(StringComparer.OrdinalIgnoreCase);

        public HelixClient(TwitchAuth auth) { _auth = auth; }

        public async Task<CheckResult> FetchAsync(IList<string> logins, CancellationToken ct)
        {
            var result = new CheckResult { Source = "helix" };

            // Profilnamen und -bilder höchstens alle 12 Stunden neu holen.
            var missing = logins.Where(l => !_users.TryGetValue(l, out var u) || (DateTime.UtcNow - u.at).TotalHours > 12).ToList();
            for (int i = 0; i < missing.Count; i += 100)
            {
                var chunk = missing.Skip(i).Take(100);
                var (status, root, error) = await GetAsync("users?" + string.Join("&", chunk.Select(l => "login=" + Uri.EscapeDataString(l))), ct).ConfigureAwait(false);
                if (status != CheckStatus.Ok) return CheckResult.Fail(status, "helix", error);
                foreach (object u in J.Arr(root, "data") ?? new object[0])
                {
                    string login = J.Str(u, "login");
                    if (login != null) _users[login] = (J.Str(u, "display_name"), J.Str(u, "profile_image_url"), DateTime.UtcNow);
                }
                foreach (var l in chunk)
                    if (!_users.ContainsKey(l)) _users[l] = (null, null, DateTime.UtcNow);
            }

            foreach (var login in logins)
            {
                _users.TryGetValue(login, out var u);
                result.Channels[login] = new ChannelInfo
                {
                    Login = login,
                    DisplayName = u.display,
                    ProfileImageUrl = u.image,
                    Exists = u.display != null || u.image != null
                };
            }

            for (int i = 0; i < logins.Count; i += 100)
            {
                var chunk = logins.Skip(i).Take(100);
                string query = "streams?first=100&" + string.Join("&", chunk.Select(l => "user_login=" + Uri.EscapeDataString(l)));
                var (status, root, error) = await GetAsync(query, ct).ConfigureAwait(false);
                if (status != CheckStatus.Ok) return CheckResult.Fail(status, "helix", error);
                foreach (object s in J.Arr(root, "data") ?? new object[0])
                {
                    string login = J.Str(s, "user_login");
                    if (login == null || !result.Channels.TryGetValue(login, out ChannelInfo info)) continue;
                    info.IsLive = true;
                    info.Exists = true;
                    info.StreamId = J.Str(s, "id");
                    info.DisplayName = J.Str(s, "user_name") ?? info.DisplayName;
                    info.Game = J.Str(s, "game_name");
                    info.Title = J.Str(s, "title");
                    info.Viewers = J.Int(s, "viewer_count");
                    info.StartedAtUtc = J.Date(s, "started_at");
                }
            }
            return result;
        }

        public async Task<List<(string login, string name)>> GetFollowsAsync(CancellationToken ct)
        {
            var list = new List<(string, string)>();
            string userId = _auth.UserId;
            if (string.IsNullOrEmpty(userId)) throw new InvalidOperationException(L.T("error.notsignedin"));
            string cursor = null;
            for (int page = 0; page < 50; page++)
            {
                string q = "channels/followed?first=100&user_id=" + Uri.EscapeDataString(userId) +
                           (cursor != null ? "&after=" + Uri.EscapeDataString(cursor) : "");
                var (status, root, error) = await GetAsync(q, ct).ConfigureAwait(false);
                if (status != CheckStatus.Ok) throw new InvalidOperationException(error ?? status.ToString());
                foreach (object f in J.Arr(root, "data") ?? new object[0])
                {
                    string login = J.Str(f, "broadcaster_login");
                    if (Channels.IsValid(login)) list.Add((login, J.Str(f, "broadcaster_name") ?? login));
                }
                cursor = J.Str(J.Get(root, "pagination"), "cursor");
                if (string.IsNullOrEmpty(cursor)) break;
            }
            return list;
        }

        async Task<(CheckStatus status, object root, string error)> GetAsync(string path, CancellationToken ct, bool retried = false)
        {
            string token = await _auth.GetAccessTokenAsync(ct).ConfigureAwait(false);
            if (token == null) return (CheckStatus.AuthLost, null, L.T("error.nosession"));

            int code;
            string text;
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, Base + path))
                {
                    req.Headers.TryAddWithoutValidation("Client-Id", TwitchApp.ClientId);
                    req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
                    using (var resp = await Http.Client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        code = (int)resp.StatusCode;
                        text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is WebException)
            {
                return (CheckStatus.Offline, null, ex.GetBaseException().Message);
            }

            if (code == 401)
            {
                if (!retried && await _auth.RefreshAsync(token, ct).ConfigureAwait(false))
                    return await GetAsync(path, ct, true).ConfigureAwait(false);
                return (CheckStatus.AuthLost, null, "HTTP 401");
            }
            if (code == 429 || code >= 500) return (CheckStatus.Offline, null, "HTTP " + code);
            if (code != 200) return (CheckStatus.Broken, null, "HTTP " + code + " " + Http.Short(text));
            try { return (CheckStatus.Ok, J.Parse(text), null); }
            catch (Exception ex) { return (CheckStatus.Broken, null, "JSON: " + ex.Message); }
        }
    }

    internal sealed class LiveChecker
    {
        readonly TwitchAuth _auth;
        public HelixClient Helix { get; }

        public LiveChecker(TwitchAuth auth)
        {
            _auth = auth;
            Helix = new HelixClient(auth);
        }

        public async Task<CheckResult> CheckAsync(IList<string> logins, CancellationToken ct)
        {
            if (logins.Count == 0) return new CheckResult { Source = "none" };
            if (_auth.IsLoggedIn)
            {
                // Angemeldet ausschließlich über die offizielle API (Lunaks Wunsch), kein Rückfall auf GQL.
                var r = await Helix.FetchAsync(logins, ct).ConfigureAwait(false);
                // AuthLost trotz bestehender Anmeldung = Erneuern gerade nicht möglich (z. B. Netz): vorübergehend
                if (r.Status == CheckStatus.Broken || (r.Status == CheckStatus.AuthLost && _auth.IsLoggedIn))
                {
                    Log.Warn($"Twitch-API: {r.Error} – nächster Versuch bei der nächsten Abfrage");
                    r.Status = CheckStatus.Offline;
                }
                // AuthLost: Twitch hat die Anmeldung zurückgewiesen, EVA ist danach abgemeldet
                // und fragt ab der nächsten Abfrage ohne Anmeldung ab.
                return r;
            }
            if (TwitchApp.NeedsLogin(logins.Count)) return CheckResult.Fail(CheckStatus.LoginLimit, "none", null);
            return await GqlClient.FetchAsync(logins, ct).ConfigureAwait(false);
        }
    }
}
