using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Eva.Twitch;

namespace Eva.Update
{
    internal sealed class ReleaseInfo
    {
        public Version Version;
        public string Tag;
        public string PageUrl;
        public string AssetName;
        public string AssetUrl;
        public long AssetSize;
        /// <summary>SHA-256 der ZIP laut GitHub (Kleinbuchstaben), null wenn GitHub keinen Wert liefert.</summary>
        public string Sha256;
    }

    /// <summary>
    /// Update über GitHub-Releases. Ablauf ohne Hilfsprogramme: ZIP laden, Prüfsumme vergleichen,
    /// nur bekannte Dateien auspacken, laufende EVA.exe in EVA.exe.old umbenennen, neue Datei einsetzen, neu starten.
    /// Eigene Töne im Ordner "sounds" werden nie überschrieben.
    /// </summary>
    internal static class Updater
    {
        public const string Owner = "Lunak89";
        public const string Repo = "EVA-Electronic-Viewer-Alert";
        const long MaxZipBytes = 30L * 1024 * 1024;
        const long MaxEntryBytes = 30L * 1024 * 1024;

        static readonly Regex AssetRx = new Regex(@"^EVA-\d+\.\d+\.\d+\.zip$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex SoundRx = new Regex(@"^sounds/[A-Za-z0-9_.\-]+\.(wav|mp3|txt)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Sha256Rx = new Regex("^sha256:([0-9a-f]{64})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string ReleasesPage => $"https://github.com/{Owner}/{Repo}/releases";
        static string DownloadPrefix => $"/{Owner}/{Repo}/releases/download/";

        /// <summary>
        /// Testquelle (nur im Testmodus mit eigenem Datenordner): EVA_TEST_UPDATE_API=http://127.0.0.1:PORT/latest.json
        /// </summary>
        static string TestApi =>
            Paths.IsCustom && Environment.GetEnvironmentVariable("EVA_TEST_UPDATE_API") is string s &&
            s.StartsWith("http://127.0.0.1:", StringComparison.Ordinal) ? s : null;

        public static bool IsTest => TestApi != null;

        static string ApiUrl => TestApi ?? $"https://api.github.com/repos/{Owner}/{Repo}/releases/latest";

        public static string UpdateDir => Path.Combine(Paths.LocalDir, "update");

        public static Version Current
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        public static string Display(Version v) => "v" + v.ToString(3);

        // ---------- Prüfen ----------

        /// <summary>Neueste veröffentlichte Version (ohne Entwürfe und Vorabversionen). info=null: keine Releases.</summary>
        public static async Task<(ReleaseInfo info, string error)> FetchLatestAsync(CancellationToken ct)
        {
            int code;
            string text;
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, ApiUrl))
                {
                    req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                    req.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
                    using (var resp = await Http.Client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        code = (int)resp.StatusCode;
                        text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is WebException)
            {
                return (null, ex.GetBaseException().Message);
            }

            if (code == 404) return (null, null);
            if (code != 200) return (null, "HTTP " + code);

            object root;
            try { root = J.Parse(text); }
            catch (Exception ex) { return (null, "JSON: " + ex.Message); }

            if (J.Get(root, "draft") is bool d && d) return (null, null);
            if (J.Get(root, "prerelease") is bool p && p) return (null, null);

            string tag = J.Str(root, "tag_name");
            Version version = ParseVersion(tag);
            if (version == null) return (null, "Versionsnummer unlesbar: " + tag);

            var info = new ReleaseInfo { Version = version, Tag = tag, PageUrl = SafePage(J.Str(root, "html_url")) };
            foreach (object a in J.Arr(root, "assets") ?? new object[0])
            {
                string name = J.Str(a, "name");
                if (name == null || !AssetRx.IsMatch(name)) continue;
                info.AssetName = name;
                info.AssetUrl = J.Str(a, "browser_download_url");
                info.AssetSize = J.Get(a, "size") is object s ? Convert.ToInt64(s) : 0;
                var m = Sha256Rx.Match(J.Str(a, "digest") ?? "");
                info.Sha256 = m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
                break;
            }
            return (info, null);
        }

        public static Version ParseVersion(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            string s = tag.Trim().TrimStart('v', 'V');
            int cut = s.IndexOfAny(new[] { '-', '+' });
            if (cut >= 0) s = s.Substring(0, cut);
            if (!Version.TryParse(s, out Version v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        static string SafePage(string url) =>
            url != null && IsAllowedPage(url) ? url : ReleasesPage;

        static bool IsAllowedPage(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out Uri u) && u.Scheme == Uri.UriSchemeHttps && u.Host == "github.com" &&
            u.AbsolutePath.StartsWith($"/{Owner}/{Repo}/", StringComparison.OrdinalIgnoreCase);

        static bool IsAllowedAsset(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri u)) return false;
            if (IsTest) return u.Scheme == Uri.UriSchemeHttp && u.Host == "127.0.0.1";
            return u.Scheme == Uri.UriSchemeHttps && u.Host == "github.com" &&
                   u.AbsolutePath.StartsWith(DownloadPrefix, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Öffnet nur die Release-Seiten von EVA auf GitHub.</summary>
        public static void OpenPage(string url)
        {
            string target = url != null && IsAllowedPage(url) ? url : ReleasesPage;
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Error("Browser nicht geöffnet", ex); }
        }

        /// <summary>Darf EVA in seinen eigenen Ordner schreiben? (Nicht bei z. B. C:\Program Files)</summary>
        public static bool AppDirWritable()
        {
            string probe = Path.Combine(Paths.AppDir, ".eva_write_test_" + Process.GetCurrentProcess().Id);
            try
            {
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // ---------- Laden und prüfen ----------

        /// <summary>Lädt die ZIP, prüft Größe und SHA-256 und packt nur erlaubte Dateien in einen Zwischenordner.</summary>
        public static async Task<string> DownloadAndStageAsync(ReleaseInfo r, CancellationToken ct)
        {
            if (r.AssetUrl == null) throw new InvalidOperationException("Keine EVA-ZIP im Release");
            if (r.Sha256 == null) throw new InvalidOperationException("Keine Prüfsumme im Release");
            if (!IsAllowedAsset(r.AssetUrl)) throw new InvalidOperationException("Unerwartete Download-Adresse: " + r.AssetUrl);
            if (r.AssetSize <= 0 || r.AssetSize > MaxZipBytes) throw new InvalidOperationException("Unerwartete Dateigröße: " + r.AssetSize);

            CleanUpdateDir();
            Directory.CreateDirectory(UpdateDir);
            string zip = Path.Combine(UpdateDir, r.AssetName);
            string staging = Path.Combine(UpdateDir, "neu");
            Directory.CreateDirectory(staging);

            Log.Info($"Update: lade {r.AssetUrl}");
            using (var resp = await Http.Client.GetAsync(r.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode) throw new InvalidOperationException("HTTP " + (int)resp.StatusCode);
                using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var dst = File.Create(zip))
                {
                    var buffer = new byte[81920];
                    long total = 0;
                    int n;
                    while ((n = await src.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
                    {
                        total += n;
                        if (total > MaxZipBytes) throw new InvalidOperationException("Download zu groß");
                        await dst.WriteAsync(buffer, 0, n, ct).ConfigureAwait(false);
                    }
                }
            }

            long size = new FileInfo(zip).Length;
            if (size != r.AssetSize) throw new InvalidOperationException($"Größe passt nicht ({size} statt {r.AssetSize})");
            string hash = Sha256File(zip);
            if (!string.Equals(hash, r.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Prüfsumme passt nicht");
            Log.Info("Update: Prüfsumme stimmt (" + hash + ")");

            using (var archive = ZipFile.OpenRead(zip))
            {
                foreach (var entry in archive.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    if (name.EndsWith("/")) continue;
                    bool allowed = name == "EVA.exe" || name == "EVA.exe.config" || name == "LIESMICH.txt" || SoundRx.IsMatch(name);
                    if (!allowed)
                    {
                        Log.Warn("Update: Datei übersprungen (nicht erwartet): " + name);
                        continue;
                    }
                    if (entry.Length > MaxEntryBytes) throw new InvalidOperationException("Datei zu groß: " + name);
                    string target = Path.Combine(staging, name.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, true);
                }
            }

            string newExe = Path.Combine(staging, "EVA.exe");
            if (!File.Exists(newExe)) throw new InvalidOperationException("EVA.exe fehlt in der ZIP");
            var fvi = FileVersionInfo.GetVersionInfo(newExe);
            Version fileVersion = ParseVersion(fvi.FileVersion);
            if (fvi.ProductName == null || fvi.ProductName.IndexOf("EVA", StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("Die Datei ist keine EVA.exe");
            if (fileVersion == null || fileVersion != r.Version)
                throw new InvalidOperationException($"Version der EVA.exe ({fvi.FileVersion}) passt nicht zum Release ({Display(r.Version)})");

            File.Delete(zip);
            return staging;
        }

        static string Sha256File(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }

        // ---------- Einsetzen ----------

        /// <summary>
        /// Tauscht die Dateien. Bei einem Fehler wird der alte Stand wiederhergestellt.
        /// Danach muss der Aufrufer die neue EVA.exe starten und sich selbst beenden.
        /// </summary>
        public static void Apply(string staging)
        {
            string exe = Application.ExecutablePath;
            string config = exe + ".config";
            string oldExe = exe + ".old";
            string oldConfig = config + ".old";

            TryDelete(oldExe);
            TryDelete(oldConfig);

            bool exeMoved = false, configMoved = false;
            try
            {
                File.Move(exe, oldExe);
                exeMoved = true;
                File.Copy(Path.Combine(staging, "EVA.exe"), exe);

                string newConfig = Path.Combine(staging, "EVA.exe.config");
                if (File.Exists(newConfig))
                {
                    if (File.Exists(config)) { File.Move(config, oldConfig); configMoved = true; }
                    File.Copy(newConfig, config);
                }
            }
            catch
            {
                // Alten Stand wiederherstellen
                try
                {
                    if (exeMoved)
                    {
                        if (File.Exists(exe)) File.Delete(exe);
                        File.Move(oldExe, exe);
                    }
                    if (configMoved)
                    {
                        if (File.Exists(config)) File.Delete(config);
                        File.Move(oldConfig, config);
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Update: alter Stand nicht wiederhergestellt", ex);
                }
                throw;
            }

            // Ab hier ist das Programm getauscht. Begleitdateien sind nur ein Zusatz.
            CopyIfPresent(Path.Combine(staging, "LIESMICH.txt"), Path.Combine(Paths.AppDir, "LIESMICH.txt"), true);
            string stagedSounds = Path.Combine(staging, "sounds");
            if (Directory.Exists(stagedSounds))
            {
                Directory.CreateDirectory(Paths.SoundsDir);
                foreach (string f in Directory.GetFiles(stagedSounds))
                {
                    string name = Path.GetFileName(f);
                    bool isText = name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
                    // Töne nur ergänzen, nie ersetzen: Nutzer legen dort eigene Dateien mit gleichem Namen ab.
                    CopyIfPresent(f, Path.Combine(Paths.SoundsDir, name), isText);
                }
            }
            Log.Info("Update: Dateien getauscht");
        }

        static void CopyIfPresent(string src, string dst, bool overwrite)
        {
            try
            {
                if (!File.Exists(src)) return;
                if (File.Exists(dst) && !overwrite) return;
                File.Copy(src, dst, overwrite);
            }
            catch (Exception ex)
            {
                Log.Warn("Update: " + Path.GetFileName(dst) + " nicht kopiert: " + ex.Message);
            }
        }

        /// <summary>Startet die neue EVA.exe. Sie wartet, bis dieser Prozess beendet ist.</summary>
        public static void StartNewVersion(Options opt)
        {
            string args = $"--autostart --wait-pid {Process.GetCurrentProcess().Id} --updated-from {Current.ToString(3)}";
            if (!string.IsNullOrEmpty(opt.DataDir)) args = $"--data \"{opt.DataDir}\" " + args;
            Process.Start(new ProcessStartInfo(Application.ExecutablePath, args)
            {
                UseShellExecute = false,
                WorkingDirectory = Paths.AppDir
            });
            Log.Info("Update: neue Version gestartet");
        }

        // ---------- Aufräumen beim Start ----------

        /// <summary>Wartet auf das Ende der alten Version (nach einem Update).</summary>
        public static void WaitForProcess(int pid)
        {
            if (pid <= 0) return;
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    if (!p.WaitForExit(20000)) Log.Warn("Update: alte Version beendet sich nicht (PID " + pid + ")");
                }
            }
            catch (ArgumentException)
            {
                // Prozess ist schon beendet
            }
            catch (Exception ex)
            {
                Log.Warn("Update: Warten auf alte Version: " + ex.Message);
            }
        }

        /// <summary>Entfernt Reste eines früheren Updates.</summary>
        public static void CleanupAfterUpdate()
        {
            string exe = Application.ExecutablePath;
            TryDelete(exe + ".old");
            TryDelete(exe + ".config.old");
            CleanUpdateDir();
        }

        static void CleanUpdateDir()
        {
            try
            {
                if (Directory.Exists(UpdateDir)) Directory.Delete(UpdateDir, true);
            }
            catch (Exception ex)
            {
                Log.Warn("Update-Ordner nicht geleert: " + ex.Message);
            }
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { Log.Warn("Nicht gelöscht: " + Path.GetFileName(path) + ": " + ex.Message); }
        }
    }
}
