using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Eva.Notify;
using Eva.Twitch;

namespace Eva
{
    /// <summary>
    /// Prüflauf ohne Oberfläche: EVA.exe --data DIR --selftest OUTDIR [--logins a,b]
    /// Fragt Twitch ab, erzeugt ein Banner, zeigt eine Testmeldung und schreibt OUTDIR\selftest.txt.
    /// </summary>
    internal static class SelfTest
    {
        public static int Run(Options opt)
        {
            Directory.CreateDirectory(opt.SelfTestDir);
            var report = new StringBuilder();
            void Line(string s) { report.AppendLine(s); Log.Info("[Selftest] " + s); }
            int failures = 0;

            try
            {
                Line("EVA " + Http.Version + ", " + OsInfo.Describe());
                var settings = SettingsStore.Load();
                L.Apply(settings.Language);
                var logins = settings.Channels.Select(c => c.Login).Concat(opt.SelfTestLogins).Distinct().ToList();
                Line("Kanäle: " + string.Join(", ", logins));

                var result = GqlClient.FetchAsync(logins, CancellationToken.None).GetAwaiter().GetResult();
                Line($"GQL: status={result.Status} error={result.Error}");
                if (result.Status != CheckStatus.Ok) failures++;
                foreach (var ch in result.Channels.Values)
                    Line($"  {ch.Login}: exists={ch.Exists} live={ch.IsLive} name={ch.DisplayName} game={ch.Game} " +
                         $"viewers={ch.Viewers} started={ch.StartedAtUtc:u} key={ch.StreamKey} img={(ch.ProfileImageUrl != null)}");

                var sample = result.Channels.Values.FirstOrDefault(c => c.IsLive) ??
                             result.Channels.Values.FirstOrDefault(c => c.Exists) ??
                             new ChannelInfo { Login = "lunak89" };
                string avatar = AvatarCache.GetFileAsync(sample.Login, sample.ProfileImageUrl, CancellationToken.None).GetAwaiter().GetResult();
                Line("Profilbild: " + (avatar ?? "keins"));
                string hero = HeroRenderer.Render(sample, avatar, true);
                string heroCopy = Path.Combine(opt.SelfTestDir, "hero_" + sample.Login + ".png");
                File.Copy(hero, heroCopy, true);
                Line("Banner: " + heroCopy);

                bool ready = Toasts.Init();
                Line("Toasts bereit: " + ready + ", Einstellung: " + (ready ? Toasts.SettingState() : "-"));
                if (ready)
                {
                    int before = Toasts.HistoryCount();
                    string xml = "<toast launch=\"https://www.twitch.tv/" + sample.Login + "\" activationType=\"protocol\">" +
                                 "<visual><binding template=\"ToastGeneric\"><text>EVA Selbsttest</text>" +
                                 "<text>" + System.Security.SecurityElement.Escape(sample.Name) + "</text>" +
                                 "<image placement=\"hero\" src=\"" + System.Security.SecurityElement.Escape(hero) + "\"/>" +
                                 "</binding></visual><audio silent=\"true\"/></toast>";
                    bool shown = Toasts.Show(xml, "selftest");
                    Thread.Sleep(1500);
                    int after = Toasts.HistoryCount();
                    Line($"Meldung gezeigt: {shown}, Verlauf vorher={before} nachher={after}");
                    if (!shown || after < 1) failures++;
                }
                else failures++;

                Line("Sound-Dateien: start=" + (Sounds.Find(SoundKind.Start) ?? "-") + " live=" + (Sounds.Find(SoundKind.Live) ?? "-") +
                     " lost=" + (Sounds.Find(SoundKind.ConnectionLost) ?? "-"));
                Line("Vollbild/Beschäftigt: " + QuietState.IsBusy());
            }
            catch (Exception ex)
            {
                Line("FEHLER: " + ex);
                failures++;
            }

            Line(failures == 0 ? "ERGEBNIS: OK" : "ERGEBNIS: " + failures + " Fehler");
            File.WriteAllText(Path.Combine(opt.SelfTestDir, "selftest.txt"), report.ToString(), new UTF8Encoding(false));
            return failures == 0 ? 0 : 1;
        }
    }
}
