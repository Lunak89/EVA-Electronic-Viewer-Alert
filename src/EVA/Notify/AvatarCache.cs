using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Eva.Twitch;

namespace Eva.Notify
{
    /// <summary>Profilbilder lokal zwischenspeichern (Windows-Meldungen brauchen lokale Dateien).</summary>
    internal static class AvatarCache
    {
        const int MaxBytes = 3 * 1024 * 1024;

        public static async Task<string> GetFileAsync(string login, string url, CancellationToken ct)
        {
            if (!IsAllowed(url)) return Existing(login);
            string ext = url.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
            string file = Path.Combine(Paths.AvatarDir, login + "_" + Hash8(url) + ext);
            if (File.Exists(file) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(file)).TotalDays < 3) return file;

            try
            {
                using (var resp = await Http.Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode) return File.Exists(file) ? file : Existing(login);
                    if (resp.Content.Headers.ContentLength > MaxBytes) return Existing(login);
                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (bytes.Length == 0 || bytes.Length > MaxBytes) return Existing(login);
                    using (var ms = new MemoryStream(bytes))
                    using (var img = Image.FromStream(ms))
                    {
                        if (img.Width > 2048 || img.Height > 2048) return Existing(login);
                    }
                    foreach (var old in Directory.GetFiles(Paths.AvatarDir, login + "_*"))
                        if (!string.Equals(old, file, StringComparison.OrdinalIgnoreCase)) TryDelete(old);
                    File.WriteAllBytes(file, bytes);
                    return file;
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Profilbild {login} nicht geladen: {ex.GetBaseException().Message}");
                return File.Exists(file) ? file : Existing(login);
            }
        }

        public static Bitmap Load(string file)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
            try
            {
                using (var fs = File.OpenRead(file))
                using (var img = Image.FromStream(fs))
                    return new Bitmap(img);
            }
            catch
            {
                return null;
            }
        }

        static bool IsAllowed(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out Uri u) && u.Scheme == Uri.UriSchemeHttps &&
            (u.Host == "static-cdn.jtvnw.net" || u.Host.EndsWith(".jtvnw.net", StringComparison.OrdinalIgnoreCase));

        static string Existing(string login) =>
            Directory.GetFiles(Paths.AvatarDir, login + "_*").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();

        static string Hash8(string s)
        {
            using (var sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").Substring(0, 8).ToLowerInvariant();
        }

        static void TryDelete(string f)
        {
            try { File.Delete(f); } catch { }
        }
    }
}
