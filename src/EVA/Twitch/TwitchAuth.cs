using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Eva.Twitch
{
    public sealed class TokenData
    {
        public string AccessToken { get; set; }
        public string RefreshToken { get; set; }
        public string Login { get; set; }
        public string UserId { get; set; }
        public DateTime ValidatedUtc { get; set; }
    }

    public sealed class DeviceCode
    {
        public string Code;
        public string UserCode;
        public string VerificationUri;
        public int ExpiresIn;
        public int Interval;
    }

    /// <summary>
    /// Weg A: optionale Anmeldung per Device Code Flow (öffentliche App, kein Client Secret).
    /// Tokens liegen mit Windows-DPAPI verschlüsselt im lokalen Profil.
    /// </summary>
    internal sealed class TwitchAuth
    {
        const string DeviceUrl = "https://id.twitch.tv/oauth2/device";
        const string TokenUrl = "https://id.twitch.tv/oauth2/token";
        const string ValidateUrl = "https://id.twitch.tv/oauth2/validate";
        const string RevokeUrl = "https://id.twitch.tv/oauth2/revoke";
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("EVA-Electronic-Viewer-Alert-Token-v1");

        readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
        TokenData _token;

        /// <summary>Wird bei An- und Abmeldung ausgelöst (beliebiger Thread).</summary>
        public event Action Changed;

        /// <summary>True, wenn Twitch die Anmeldung zurückgewiesen hat (nicht der Nutzer).</summary>
        public bool LostByTwitch { get; private set; }

        public bool IsLoggedIn => _token != null && TwitchApp.IsConfigured;
        public string Login => _token?.Login;
        public string UserId => _token?.UserId;

        public void Load()
        {
            try
            {
                if (!File.Exists(Paths.TokenFile)) return;
                byte[] raw = ProtectedData.Unprotect(File.ReadAllBytes(Paths.TokenFile), Entropy, DataProtectionScope.CurrentUser);
                _token = J.Deserialize<TokenData>(Encoding.UTF8.GetString(raw));
                Log.Info("Twitch-Anmeldung geladen für " + _token?.Login);
            }
            catch (Exception ex)
            {
                Log.Warn("Token nicht lesbar, wird verworfen: " + ex.Message);
                DeleteToken();
            }
        }

        void Save()
        {
            try
            {
                byte[] raw = Encoding.UTF8.GetBytes(J.Serialize(_token));
                File.WriteAllBytes(Paths.TokenFile, ProtectedData.Protect(raw, Entropy, DataProtectionScope.CurrentUser));
            }
            catch (Exception ex)
            {
                Log.Error("Token nicht gespeichert", ex);
            }
        }

        void DeleteToken()
        {
            _token = null;
            try { if (File.Exists(Paths.TokenFile)) File.Delete(Paths.TokenFile); } catch { }
        }

        public async Task<DeviceCode> StartDeviceFlowAsync(CancellationToken ct)
        {
            var (code, root) = await PostFormAsync(DeviceUrl, new Dictionary<string, string>
            {
                ["client_id"] = TwitchApp.ClientId,
                ["scopes"] = TwitchApp.Scopes
            }, ct).ConfigureAwait(false);

            if (code != 200)
                throw new InvalidOperationException(J.Str(root, "message") ?? ("HTTP " + code));

            return new DeviceCode
            {
                Code = J.Str(root, "device_code"),
                UserCode = J.Str(root, "user_code"),
                VerificationUri = J.Str(root, "verification_uri"),
                ExpiresIn = J.Int(root, "expires_in", 1800),
                Interval = Math.Max(1, J.Int(root, "interval", 5))
            };
        }

        /// <summary>Fragt Twitch, bis der Nutzer bestätigt hat. Liefert den Login-Namen.</summary>
        public async Task<string> CompleteDeviceFlowAsync(DeviceCode dc, CancellationToken ct)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(dc.ExpiresIn);
            int interval = dc.Interval;
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(interval * 1000, ct).ConfigureAwait(false);
                var (code, root) = await PostFormAsync(TokenUrl, new Dictionary<string, string>
                {
                    ["client_id"] = TwitchApp.ClientId,
                    ["scopes"] = TwitchApp.Scopes,
                    ["device_code"] = dc.Code,
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code"
                }, ct).ConfigureAwait(false);

                if (code == 200)
                {
                    var t = new TokenData
                    {
                        AccessToken = J.Str(root, "access_token"),
                        RefreshToken = J.Str(root, "refresh_token")
                    };
                    var v = await ValidateAsync(t.AccessToken, ct).ConfigureAwait(false);
                    if (v == null || !v.Value.valid)
                        throw new InvalidOperationException("Token-Prüfung fehlgeschlagen");
                    t.Login = v.Value.login;
                    t.UserId = v.Value.userId;
                    t.ValidatedUtc = DateTime.UtcNow;
                    _token = t;
                    LostByTwitch = false;
                    Save();
                    Log.Info("Twitch-Anmeldung erfolgreich: " + t.Login);
                    Changed?.Invoke();
                    return t.Login;
                }

                string msg = J.Str(root, "message") ?? "";
                if (code == 0 || msg.IndexOf("authorization_pending", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (msg.IndexOf("slow_down", StringComparison.OrdinalIgnoreCase) >= 0) { interval += 5; continue; }
                throw new InvalidOperationException(msg.Length > 0 ? msg : "HTTP " + code);
            }
            throw new TimeoutException(L.T("login.expired"));
        }

        /// <summary>Gültiges Access-Token oder null. Prüft höchstens stündlich bei Twitch (Twitch-Vorgabe).</summary>
        public async Task<string> GetAccessTokenAsync(CancellationToken ct)
        {
            var t = _token;
            if (t == null) return null;
            if ((DateTime.UtcNow - t.ValidatedUtc).TotalMinutes >= 60)
            {
                var v = await ValidateAsync(t.AccessToken, ct).ConfigureAwait(false);
                if (v == null) return t.AccessToken; // Netzproblem: weiter versuchen
                if (v.Value.valid)
                {
                    t.ValidatedUtc = DateTime.UtcNow;
                    Save();
                }
                else if (!await RefreshAsync(t.AccessToken, ct).ConfigureAwait(false))
                {
                    return null;
                }
            }
            return _token?.AccessToken;
        }

        /// <summary>Erneuert das Token. failedToken verhindert doppeltes Erneuern (Refresh-Tokens sind einmalig).</summary>
        public async Task<bool> RefreshAsync(string failedToken, CancellationToken ct)
        {
            await _lock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var t = _token;
                if (t == null) return false;
                if (t.AccessToken != failedToken) return true; // schon erneuert

                var (code, root) = await PostFormAsync(TokenUrl, new Dictionary<string, string>
                {
                    ["client_id"] = TwitchApp.ClientId,
                    ["grant_type"] = "refresh_token",
                    ["refresh_token"] = t.RefreshToken
                }, ct).ConfigureAwait(false);

                if (code == 200)
                {
                    t.AccessToken = J.Str(root, "access_token");
                    string rt = J.Str(root, "refresh_token");
                    if (!string.IsNullOrEmpty(rt)) t.RefreshToken = rt;
                    t.ValidatedUtc = DateTime.UtcNow;
                    Save();
                    Log.Info("Twitch-Token erneuert");
                    return true;
                }
                if (code == 400 || code == 401)
                {
                    Log.Warn("Twitch hat die Anmeldung zurückgewiesen (HTTP " + code + "): " + Http.Short(J.Str(root, "message") ?? ""));
                    DeleteToken();
                    LostByTwitch = true;
                    Changed?.Invoke();
                }
                return false;
            }
            finally
            {
                _lock.Release();
            }
        }

        /// <summary>Nur für Tests: Token sofort erneuern (prüft, ob die App als "Öffentlich" angelegt ist).</summary>
        public async Task<bool> ForceRefreshForTestAsync()
        {
            var t = _token;
            if (t == null) return false;
            bool ok = await RefreshAsync(t.AccessToken, CancellationToken.None).ConfigureAwait(false);
            Log.Info("Test: Token erneuern ohne Client Secret: " + (ok ? "OK" : "FEHLGESCHLAGEN"));
            return ok;
        }

        public async Task LogoutAsync()
        {
            var t = _token;
            DeleteToken();
            LostByTwitch = false;
            Changed?.Invoke();
            if (t == null || !TwitchApp.IsConfigured) return;
            try
            {
                await PostFormAsync(RevokeUrl, new Dictionary<string, string>
                {
                    ["client_id"] = TwitchApp.ClientId,
                    ["token"] = t.AccessToken
                }, CancellationToken.None).ConfigureAwait(false);
                Log.Info("Twitch-Token widerrufen");
            }
            catch (Exception ex)
            {
                Log.Warn("Widerruf fehlgeschlagen: " + ex.Message);
            }
        }

        /// <summary>null = Netzproblem, valid=false = Token ungültig.</summary>
        static async Task<(bool valid, string login, string userId)?> ValidateAsync(string token, CancellationToken ct)
        {
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, ValidateUrl))
                {
                    req.Headers.TryAddWithoutValidation("Authorization", "OAuth " + token);
                    using (var resp = await Http.Client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        int code = (int)resp.StatusCode;
                        string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (code == 401) return (false, null, null);
                        if (code != 200) return null;
                        object root = J.Parse(text);
                        return (true, J.Str(root, "login"), J.Str(root, "user_id"));
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is WebException)
            {
                return null;
            }
        }

        static async Task<(int code, object root)> PostFormAsync(string url, Dictionary<string, string> form, CancellationToken ct)
        {
            try
            {
                using (var content = new FormUrlEncodedContent(form))
                using (var resp = await Http.Client.PostAsync(url, content, ct).ConfigureAwait(false))
                {
                    string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    object root = null;
                    try { root = string.IsNullOrWhiteSpace(text) ? null : J.Parse(text); } catch { }
                    return ((int)resp.StatusCode, root);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested) || ex is WebException)
            {
                return (0, null);
            }
        }
    }
}
