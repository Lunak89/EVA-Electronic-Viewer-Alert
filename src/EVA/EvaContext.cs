using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Eva.Notify;
using Eva.Twitch;
using Eva.UI;
using Eva.Update;

namespace Eva
{
    /// <summary>Steuert EVA: Abfrage alle 61 Sekunden, Meldungen, Infobereich und Taskleiste.</summary>
    internal sealed class EvaContext : ApplicationContext, ISettingsHost
    {
        const int PollMs = 61_000;
        const int BrokenThreshold = 3;
        const int OfflineThreshold = 2;

        enum Conn { Unknown, Ok, Offline, LoginNeeded, LoginLimit }

        readonly Options _opt;
        readonly SynchronizationContext _ui;
        readonly AppSettings _s;
        readonly TwitchAuth _auth = new TwitchAuth();
        readonly LiveChecker _checker;
        readonly NotifyIcon _tray;
        readonly ContextMenuStrip _menu;
        readonly HiddenWindow _hidden;
        readonly TaskbarDisplay _bar;
        readonly Notifier _notifier;
        readonly System.Windows.Forms.Timer _poll;
        readonly System.Windows.Forms.Timer _updTimer;
        readonly RegisteredWaitHandle _showWait;
        ReleaseInfo _pendingUpdate;
        bool _updBusy, _updPromptOpen;

        readonly Dictionary<string, ChannelInfo> _info = new Dictionary<string, ChannelInfo>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _notified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool _firstCheckDone, _checking, _promptOpen, _connLostPlayed, _limitPrompted;
        int _broken, _offline;
        Conn _conn = Conn.Unknown;
        string _lastSource;
        SettingsForm _settingsForm;
        Icon _trayIcon;

        public EvaContext(Options opt, EventWaitHandle showEvent)
        {
            _opt = opt;
            _ui = SynchronizationContext.Current;
            _s = SettingsStore.Load();
            L.Apply(_s.Language);
            _auth.Load();
            _auth.Changed += () => _ui.Post(_ => OnAuthChanged(), null);
            _checker = new LiveChecker(_auth);

            _hidden = new HiddenWindow();
            _hidden.TaskbarCreated += () => _bar?.Reattach();

            _menu = new ContextMenuStrip();
            _menu.Opening += (s, e) => BuildMenu();

            _tray = new NotifyIcon { ContextMenuStrip = _menu, Visible = true };
            _tray.MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                    typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(_tray, null);
            };
            _notifier = new Notifier(_tray, _ui);
            Notifier.OpenSettings = _s;
            Notifier.IsLoggedIn = () => _auth.IsLoggedIn;
            Notifier.ProtocolReady = Open.Protocol.Register(opt);

            Toasts.Init();

            _bar = new TaskbarDisplay();
            _bar.Clicked += (pos, button) => ShowMenuAt(pos);
            _bar.SetStyle(_s.TaskbarTransparent, _s.TaskbarOffset);
            _bar.SetEnabled(_s.TaskbarDisplay);

            Autostart.Apply(_s.Autostart);
            UpdateUi();

            // Testschalter EVA_TEST_POLL_MS: kürzeres Intervall für automatische Tests
            int pollMs = int.TryParse(Environment.GetEnvironmentVariable("EVA_TEST_POLL_MS"), out int t) && t >= 2000 ? t : PollMs;
            _poll = new System.Windows.Forms.Timer { Interval = pollMs };
            _poll.Tick += (s, e) => CheckNow();
            _poll.Start();

            // Update-Prüfung: alle 10 Minuten nachsehen, ob eine Prüfung fällig ist (höchstens einmal am Tag).
            _updTimer = new System.Windows.Forms.Timer { Interval = Updater.IsTest ? 5000 : 10 * 60 * 1000 };
            _updTimer.Tick += (s, e) => { UpdateTick(); ReconnectTick(); };
            Delay(8000, ReconnectTick);
            _updTimer.Start();
            Delay(Updater.IsTest ? 3000 : 120_000, UpdateTick);
            if (opt.UpdatedFrom != null)
                Delay(2500, () => _notifier.ShowInfo(L.F("update.done", opt.UpdatedFrom, Updater.Display(Updater.Current))));

            _showWait = ThreadPool.RegisterWaitForSingleObject(showEvent,
                (state, timedOut) => _ui.Post(_ => OpenSettings(), null), null, -1, false);

            // Start-Ton nur beim Start von Hand, nicht beim Autostart mit der Windows-Anmeldung oder nach einem Update
            if (!opt.Autostart && _s.SoundsEnabled && !(_s.QuietWhenBusy && QuietState.IsBusy())) Sounds.Play(SoundKind.Start);

            // Erste Abfrage kurz nach dem Start, damit Fenster und Taskleiste zuerst stehen.
            Delay(1500, CheckNow);

            if (!_s.FirstRunDone && !opt.Autostart) Delay(300, () => OpenSettings(true));
            else if (opt.OpenSettings) Delay(300, () => OpenSettings());
            if (opt.TestNotificationOnStart) Delay(4000, TestNotification);
            if (opt.ExitAfterSeconds > 0) Delay(opt.ExitAfterSeconds * 1000, ExitEva);
        }

        void Delay(int ms, Action action)
        {
            var t = new System.Windows.Forms.Timer { Interval = ms };
            t.Tick += (s, e) => { t.Stop(); t.Dispose(); action(); };
            t.Start();
        }

        // ---------- Abfrage ----------

        public async void CheckNow()
        {
            if (_checking) return;
            _checking = true;
            try
            {
                var logins = _s.Channels.Select(c => c.Login).ToList();
                CheckResult r = await _checker.CheckAsync(logins, CancellationToken.None);
                await HandleResultAsync(r, logins);
            }
            catch (Exception ex)
            {
                Log.Error("Abfrage", ex);
            }
            finally
            {
                _checking = false;
            }
        }

        async Task HandleResultAsync(CheckResult r, List<string> logins)
        {
            switch (r.Status)
            {
                case CheckStatus.Ok:
                    if (r.Source != _lastSource)
                    {
                        Log.Info($"Abfrage {(r.Source == "helix" ? "über Twitch-API (angemeldet)" : r.Source == "gql" ? "ohne Anmeldung" : r.Source)}, " +
                                 $"{r.Channels.Values.Count(c => c.IsLive)} von {r.Channels.Count} live");
                        _lastSource = r.Source;
                    }
                    _broken = 0;
                    _offline = 0;
                    _connLostPlayed = false;
                    _conn = Conn.Ok;
                    foreach (var key in _info.Keys.Where(k => !logins.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList())
                        _info.Remove(key);
                    foreach (var ch in r.Channels.Values) _info[ch.Login] = ch;
                    ApplyDemo();
                    await NotifyNewStreamsAsync();
                    _firstCheckDone = true;
                    break;

                case CheckStatus.Offline:
                    _offline++;
                    Log.Warn($"Twitch nicht erreichbar ({_offline}x): {r.Error}");
                    if (_offline >= OfflineThreshold && _conn != Conn.LoginNeeded)
                    {
                        _conn = Conn.Offline;
                        if (!_connLostPlayed && _s.SoundsEnabled && !(_s.QuietWhenBusy && QuietState.IsBusy()))
                        {
                            Sounds.Play(SoundKind.ConnectionLost);
                            _connLostPlayed = true;
                        }
                    }
                    break;

                case CheckStatus.AuthLost:
                    // Twitch hat die Anmeldung zurückgewiesen: sofort ohne Anmeldung weiterprüfen
                    Log.Warn("Twitch-Anmeldung ungültig: " + r.Error);
                    _ui.Post(_ => CheckNow(), null);
                    break;

                case CheckStatus.LoginLimit:
                    if (_conn != Conn.LoginLimit)
                        Log.Warn($"{logins.Count} Kanäle ohne Anmeldung: ab {TwitchApp.LoginRequiredFrom} wird erst nach der Anmeldung geprüft");
                    _conn = Conn.LoginLimit;
                    _info.Clear(); // keinen veralteten Live-Status anzeigen
                    _lastSource = null;
                    _offline = 0;
                    _broken = 0;
                    _ui.Post(_ => PromptLimit(), null);
                    break;

                case CheckStatus.Broken:
                    _broken++;
                    Log.Warn($"Abfrage ohne Anmeldung gestört ({_broken}x): {r.Error}");
                    if (_broken >= BrokenThreshold && !_auth.IsLoggedIn)
                    {
                        _conn = Conn.LoginNeeded;
                        // Hinweis erst nach der Anzeige-Aktualisierung zeigen, nicht blockierend
                        _ui.Post(_ => PromptLogin(), null);
                    }
                    break;
            }
            UpdateUi();
            _settingsForm?.RefreshStatus();
        }

        /// <summary>
        /// Vorführmodus für README-Bilder (nur mit --data): EVA_TEST_DEMO_LIVE=kanal zeigt diesen Kanal als live,
        /// mit seinem echten Titel und EVA_TEST_DEMO_GAME als Spiel.
        /// </summary>
        void ApplyDemo()
        {
            if (!Paths.IsCustom) return;
            string demo = Channels.Normalize(Environment.GetEnvironmentVariable("EVA_TEST_DEMO_LIVE"));
            if (demo == null || !_info.TryGetValue(demo, out ChannelInfo ch) || ch.IsLive) return;
            ch.IsLive = true;
            ch.Game = Environment.GetEnvironmentVariable("EVA_TEST_DEMO_GAME") ?? "Command & Conquer";
            ch.StartedAtUtc = _demoStart;
            ch.StreamId = "demo";
        }

        readonly DateTime _demoStart = DateTime.UtcNow;

        async Task NotifyNewStreamsAsync()
        {
            bool soundUsed = false;
            foreach (var entry in _s.Channels)
            {
                if (!_info.TryGetValue(entry.Login, out ChannelInfo ch) || !ch.IsLive) continue;
                if (!_notified.Add(ch.StreamKey)) continue;
                if (!_firstCheckDone && !_s.NotifyAlreadyLiveOnStart) continue;
                Log.Info($"{ch.Login} ist live: {ch.Game} – {ch.Title} (Live-Alarm={entry.Notify}, Auto-Öffnen={entry.AutoOpen})");
                if (!entry.Notify)
                {
                    // Auto-Öffnen gilt auch ohne Live-Alarm: Stream öffnen, aber keine Meldung und kein Ton
                    if (entry.AutoOpen && !(_s.QuietWhenBusy && QuietState.IsBusy()))
                        Notifier.AutoOpen(ch);
                    continue;
                }
                try
                {
                    await _notifier.ShowLiveAsync(ch.Clone(), _s, entry.AutoOpen, !soundUsed, false);
                    soundUsed = true;
                }
                catch (Exception ex)
                {
                    Log.Error("Meldung " + ch.Login, ex);
                }
            }
        }

        void PromptLogin()
        {
            if (_promptOpen || (DateTime.UtcNow - _s.LastLoginPromptUtc).TotalHours < 24) return;
            _s.LastLoginPromptUtc = DateTime.UtcNow;
            SettingsStore.Save(_s);
            _promptOpen = true;
            Log.Info("Hinweis: Abfrage ohne Anmeldung gestört, frage nach Anmeldung");
            try
            {
                if (!TwitchApp.IsConfigured)
                {
                    Ui.Message(_settingsForm, L.T("prompt.broken.noconfig"), L.T("prompt.broken.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (Ui.Message(_settingsForm, L.T("prompt.broken"), L.T("prompt.broken.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    ShowLogin(null);
            }
            finally
            {
                _promptOpen = false;
            }
        }

        /// <summary>Hinweis auf die Kanalgrenze, einmal je Programmlauf bzw. nach jeder Abmeldung.</summary>
        void PromptLimit()
        {
            // Bei Vollbild oder offenem Dialog: die nächste Abfrage versucht es wieder
            if (_limitPrompted || _promptOpen || _updPromptOpen || _auth.IsLoggedIn || QuietState.IsBusy()) return;
            _limitPrompted = true;
            _promptOpen = true;
            try
            {
                if (_s.ReconnectNeeded)
                {
                    // Nicht gleich danach noch "Bitte neu verbinden" zeigen
                    _s.ReconnectRemindAfterUtc = DateTime.UtcNow.AddHours(24);
                    SettingsStore.Save(_s);
                }
                Log.Info("Hinweis: Anmeldung wegen Kanalzahl nötig");
                if (Ui.Message(_settingsForm, L.F("limit.paused", _s.Channels.Count, TwitchApp.LoginRequiredFrom), L.T("limit.title"),
                        MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    ShowLogin(_settingsForm);
            }
            finally
            {
                _promptOpen = false;
            }
        }

        void OnAuthChanged()
        {
            // Testschalter: direkt nach der Anmeldung einmal erneuern (nur mit --data)
            if (_auth.IsLoggedIn && Paths.IsCustom && Environment.GetEnvironmentVariable("EVA_TEST_FORCE_REFRESH") == "1")
                _ = _auth.ForceRefreshForTestAsync();
            if (!_auth.IsLoggedIn && _auth.LostByTwitch)
            {
                _s.ReconnectNeeded = true;
                _s.ReconnectRemindAfterUtc = DateTime.MinValue;
                SettingsStore.Save(_s);
                _ui.Post(_ => ReconnectTick(), null);
            }
            else if (_s.ReconnectNeeded || _s.ReconnectNoAsk)
            {
                // Neu angemeldet oder selbst abgemeldet: Hinweis erledigt
                _s.ReconnectNeeded = false;
                _s.ReconnectNoAsk = false;
                SettingsStore.Save(_s);
            }
            if (_auth.IsLoggedIn) _limitPrompted = false;
            if (_auth.IsLoggedIn && (_conn == Conn.LoginNeeded || _conn == Conn.LoginLimit)) { _conn = Conn.Unknown; _broken = 0; CheckNow(); }
            else if (!_auth.IsLoggedIn && TwitchApp.NeedsLogin(_s.Channels.Count)) _ui.Post(_ => CheckNow(), null);
            _settingsForm?.RefreshAccount();
        }

        /// <summary>Fragt "Bitte neu verbinden", höchstens einmal in 24 Stunden und nicht bei Vollbild.</summary>
        void ReconnectTick()
        {
            if (!_s.ReconnectNeeded || _s.ReconnectNoAsk || _auth.IsLoggedIn || !TwitchApp.IsConfigured) return;
            if (_promptOpen || _updPromptOpen || DateTime.UtcNow < _s.ReconnectRemindAfterUtc) return;
            if (QuietState.IsBusy()) return; // später erneut (Timer)
            _promptOpen = true;
            try
            {
                _s.ReconnectRemindAfterUtc = DateTime.UtcNow.AddHours(24);
                SettingsStore.Save(_s);
                Log.Info("Hinweis: Bitte neu verbinden");
                bool limit = TwitchApp.NeedsLogin(_s.Channels.Count);
                if (limit) _limitPrompted = true;
                string text = limit ? L.F("reconnect.text.limit", TwitchApp.LoginRequiredFrom) : L.T("reconnect.text");
                var r = Ui.Choice(_settingsForm, text, L.T("reconnect.title"), MessageBoxIcon.Information,
                    (L.T("reconnect.now"), DialogResult.Yes),
                    (L.T("reconnect.later"), DialogResult.No),
                    (L.T("reconnect.never"), DialogResult.Ignore));
                if (r == DialogResult.Yes) ShowLogin(_settingsForm);
                else if (r == DialogResult.Ignore)
                {
                    _s.ReconnectNoAsk = true;
                    SettingsStore.Save(_s);
                }
            }
            finally
            {
                _promptOpen = false;
            }
        }

        // ---------- Anzeige ----------

        List<ChannelInfo> LiveChannels() =>
            _s.Channels.Select(c => _info.TryGetValue(c.Login, out var i) ? i : null).Where(i => i != null && i.IsLive).ToList();

        void UpdateUi()
        {
            var live = LiveChannels();
            bool problem = _conn == Conn.Offline || _conn == Conn.LoginNeeded || _conn == Conn.LoginLimit;

            string status;
            if (_conn == Conn.LoginNeeded) status = L.T("status.login");
            else if (_conn == Conn.LoginLimit) status = L.F("status.limit", TwitchApp.LoginRequiredFrom);
            else if (_conn == Conn.Offline) status = L.T("status.offline");
            else if (_s.Channels.Count == 0) status = L.T("status.nochannels");
            else if (!_firstCheckDone) status = L.T("status.starting");
            else if (live.Count == 0) status = L.T("status.nobody");
            else if (live.Count == 1) status = L.T("status.one");
            else status = L.F("status.many", live.Count);

            string tip = "EVA: " + status;
            if (live.Count > 0) tip += "\n" + string.Join(", ", live.Select(l => l.Name));
            _tray.Text = tip.Length > 63 ? tip.Substring(0, 62) + "…" : tip;

            var old = _trayIcon;
            _trayIcon = Branding.TrayIcon(SystemInformation.SmallIconSize.Width, live.Count, problem);
            _tray.Icon = _trayIcon;
            old?.Dispose();

            if (_conn == Conn.LoginNeeded || _conn == Conn.LoginLimit)
                _bar.SetContent("EVA", L.T("bar.login"), Branding.Amber, Branding.Amber);
            else if (_conn == Conn.Offline)
                _bar.SetContent("EVA", L.T("bar.noconn"), Branding.Amber, Branding.Amber);
            else if (_s.Channels.Count == 0)
                _bar.SetContent("EVA", L.T("bar.nochannels"), Branding.GreenDim, Branding.GreenDim);
            else if (live.Count == 0)
                _bar.SetContent("EVA", _firstCheckDone ? L.T("bar.offline") : "…", Branding.GreenDim, Branding.GreenDim);
            else if (live.Count == 1)
                _bar.SetContent(L.T("bar.live"), live[0].Name, Branding.Green, Branding.Green);
            else
                _bar.SetContent(L.F("bar.livemany", live.Count), live[0].Name + " +" + (live.Count - 1), Branding.Green, Branding.Green);
        }

        void BuildMenu()
        {
            _menu.Items.Clear();
            var header = new ToolStripMenuItem(L.T("app.name")) { Enabled = false };
            header.Font = new Font(header.Font, FontStyle.Bold);
            _menu.Items.Add(header);

            if (_s.ReconnectNeeded && !_auth.IsLoggedIn)
                _menu.Items.Add(new ToolStripMenuItem(L.T("menu.reconnect"), null, (s, e) => ShowLogin(_settingsForm)) { ForeColor = Color.DarkOrange });
            else if (_conn == Conn.LoginLimit)
                _menu.Items.Add(new ToolStripMenuItem(L.T("settings.login"), null, (s, e) => ShowLogin(_settingsForm)) { ForeColor = Color.DarkOrange });

            var live = LiveChannels();
            if (live.Count == 0)
            {
                string text = _conn == Conn.LoginNeeded ? L.T("status.login")
                    : _conn == Conn.LoginLimit ? L.F("status.limit", TwitchApp.LoginRequiredFrom)
                    : _conn == Conn.Offline ? L.T("status.offline")
                    : _s.Channels.Count == 0 ? L.T("status.nochannels")
                    : L.T("status.nobody");
                _menu.Items.Add(new ToolStripMenuItem(text) { Enabled = false });
            }
            foreach (var ch in live)
            {
                string label = "● " + ch.Name + (string.IsNullOrEmpty(ch.Game) ? "" : " – " + ch.Game);
                if (label.Length > 70) label = label.Substring(0, 69) + "…";
                string url = ch.Url;
                _menu.Items.Add(new ToolStripMenuItem(label, null, (s, e) => Notifier.OpenUrl(url)) { ForeColor = Color.DarkGreen });
            }

            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem(L.T("menu.test"), null, (s, e) => TestNotification()));
            _menu.Items.Add(new ToolStripMenuItem(L.T("menu.check"), null, (s, e) => CheckNow()));
            _menu.Items.Add(new ToolStripMenuItem(L.T("menu.update"), null, (s, e) => CheckForUpdates(true)));
            _menu.Items.Add(new ToolStripMenuItem(L.T("menu.settings"), null, (s, e) => OpenSettings()));
            // Vorläufig nur der Sound-Ordner, eigene Vorlagen kommen mit 0.5
            _menu.Items.Add(new ToolStripMenuItem(L.T("menu.sounds"), null, (s, e) => OpenSoundFolder()));
            _menu.Items.Add(new ToolStripMenuItem(L.T("menu.folder"), null, (s, e) => OpenFolder(Paths.AppDir)));
            _menu.Items.Add(new ToolStripMenuItem(L.T("menu.logs"), null, (s, e) => OpenFolder(Paths.LocalDir)));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem(L.T("menu.exit"), null, (s, e) => ExitEva()));
        }

        void ShowMenuAt(Point pos)
        {
            Native.SetForegroundWindow(_hidden.Handle);
            _menu.Show(pos);
        }

        static void OpenFolder(string dir)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true }); }
            catch (Exception ex) { Log.Error("Ordner nicht geöffnet", ex); }
        }

        // ---------- Aktionen ----------

        public async void TestNotification()
        {
            try
            {
                string login = _s.Channels.FirstOrDefault()?.Login ?? "lunak89";
                ChannelInfo ch = _info.TryGetValue(login, out var known) ? known.Clone() : null;
                if (ch == null || ch.ProfileImageUrl == null)
                {
                    // Angemeldet über die offizielle API, sonst ohne Anmeldung
                    var r = await _checker.CheckAsync(new List<string> { login }, CancellationToken.None);
                    if (r.Channels.TryGetValue(login, out var fetched)) ch = fetched;
                }
                ch = ch ?? new ChannelInfo { Login = login };
                await _notifier.ShowLiveAsync(ch, _s, false, true, true);
            }
            catch (Exception ex)
            {
                Log.Error("Testmeldung", ex);
            }
        }

        void ShowLogin(IWin32Window owner)
        {
            using (var f = new LoginForm(_auth))
            {
                if (owner == null) f.StartPosition = FormStartPosition.CenterScreen;
                f.ShowDialog(owner);
            }
        }

        void OpenSettings() => OpenSettings(false);

        void OpenSettings(bool firstRun)
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                Ui.BringToFront(_settingsForm);
                return;
            }
            _settingsForm = new SettingsForm(this, firstRun);
            _settingsForm.FormClosed += (s, e) => _settingsForm = null;
            Ui.BringToFront(_settingsForm);
            if (firstRun)
            {
                _s.FirstRunDone = true;
                SettingsStore.Save(_s);
            }
        }

        void ExitEva()
        {
            Log.Info("Beenden angefordert");
            _poll.Stop();
            _settingsForm?.Close();
            ExitThread();
        }

        // ---------- Updates ----------

        /// <summary>Nur im Testmodus: Update-Dialoge automatisch bestätigen bzw. überspringen.</summary>
        static bool UpdateTestAuto =>
            Updater.IsTest && Environment.GetEnvironmentVariable("EVA_TEST_UPDATE_AUTOCONFIRM") == "1";

        void UpdateTick()
        {
            if (_updBusy || _updPromptOpen || !_s.AutoUpdateCheck) return;
            if (_pendingUpdate != null)
            {
                if (DateTime.UtcNow >= _s.UpdateRemindAfterUtc) PromptUpdate(_pendingUpdate, false);
                return;
            }
            if (!Updater.IsTest && (DateTime.UtcNow - _s.LastUpdateCheckUtc).TotalHours < 24) return;
            CheckForUpdates(false);
        }

        public async void CheckForUpdates(bool manual)
        {
            if (_updBusy) return;
            _updBusy = true;
            ReleaseInfo info = null;
            string error = null;
            try
            {
                (info, error) = await Updater.FetchLatestAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            finally
            {
                _updBusy = false;
            }

            _s.LastUpdateCheckUtc = DateTime.UtcNow;
            SettingsStore.Save(_s);

            if (error != null)
            {
                Log.Warn("Update-Prüfung: " + error);
                if (manual) Ui.Message(_settingsForm, L.F("update.checkfailed", error), L.T("update.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (info == null || info.Version <= Updater.Current)
            {
                _pendingUpdate = null;
                Log.Info($"Update-Prüfung: aktuell ({Updater.Display(Updater.Current)}, GitHub: {(info == null ? "kein Release" : Updater.Display(info.Version))})");
                if (manual) Ui.Message(_settingsForm, L.F("update.latest", Updater.Display(Updater.Current)), L.T("update.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Log.Info($"Update verfügbar: {Updater.Display(info.Version)} (installiert {Updater.Display(Updater.Current)})");
            _pendingUpdate = info;
            if (manual || DateTime.UtcNow >= _s.UpdateRemindAfterUtc) PromptUpdate(info, manual);
        }

        void PromptUpdate(ReleaseInfo info, bool manual)
        {
            if (_updPromptOpen) return;
            // Bei Vollbild (Spiel, Film) nicht stören: der Timer fragt später erneut.
            if (!manual && QuietState.IsBusy()) return;
            _updPromptOpen = true;
            try
            {
                DialogResult r;
                while (true)
                {
                    r = UpdateTestAuto ? DialogResult.Yes : Ui.Choice(_settingsForm,
                        L.F("update.available", Updater.Display(info.Version), Updater.Display(Updater.Current)),
                        L.T("update.title"), MessageBoxIcon.Information,
                        (L.T("update.now"), DialogResult.Yes),
                        (L.T("update.notes"), DialogResult.Retry),
                        (L.T("update.later"), DialogResult.No));
                    if (r != DialogResult.Retry) break;
                    Updater.OpenPage(info.PageUrl);
                }
                if (r == DialogResult.Yes)
                {
                    InstallUpdate(info);
                    return;
                }
                _s.UpdateRemindAfterUtc = DateTime.UtcNow.AddHours(24);
                SettingsStore.Save(_s);
                Log.Info("Update auf später verschoben");
            }
            finally
            {
                _updPromptOpen = false;
            }
        }

        async void InstallUpdate(ReleaseInfo info)
        {
            if (_updBusy) return;
            if (info.Sha256 == null || info.AssetUrl == null)
            {
                Log.Warn("Update ohne Prüfsumme oder ZIP: nur manueller Download");
                if (!UpdateTestAuto && Ui.Message(_settingsForm, L.T("update.manualonly"), L.T("update.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    Updater.OpenPage(info.PageUrl);
                return;
            }
            if (!Updater.AppDirWritable())
            {
                Log.Warn("Update: Programmordner nicht beschreibbar: " + Paths.AppDir);
                if (!UpdateTestAuto && Ui.Message(_settingsForm, L.F("update.notwritable", Paths.AppDir), L.T("update.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    Updater.OpenPage(info.PageUrl);
                return;
            }

            _updBusy = true;
            try
            {
                _notifier.ShowInfo(L.F("update.downloading", Updater.Display(info.Version)));
                string staging = await Updater.DownloadAndStageAsync(info, CancellationToken.None);
                Updater.Apply(staging);
            }
            catch (Exception ex)
            {
                _updBusy = false;
                Log.Error("Update fehlgeschlagen", ex);
                _s.UpdateRemindAfterUtc = DateTime.UtcNow.AddHours(24);
                SettingsStore.Save(_s);
                if (!UpdateTestAuto && Ui.Message(_settingsForm, L.F("update.failed", ex.Message), L.T("update.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    Updater.OpenPage(info.PageUrl);
                return;
            }

            try
            {
                Updater.StartNewVersion(_opt);
            }
            catch (Exception ex)
            {
                // Dateien sind getauscht. Die alte Version läuft weiter, beim nächsten Start kommt die neue.
                _updBusy = false;
                Log.Error("Update: neue Version nicht gestartet", ex);
                return;
            }
            ExitEva();
        }

        // ---------- Entfernen ----------

        public void Uninstall(IWin32Window owner)
        {
            var items = new List<string>
            {
                L.T("uninstall.item.autostart"),
                L.T("uninstall.item.settings"),
                L.T("uninstall.item.cache"),
                L.T("uninstall.item.registry"),
                L.T("uninstall.item.shortcuts")
            };
            if (_auth.IsLoggedIn) items.Add(L.T("uninstall.item.login"));
            string text = L.T("uninstall.intro") + "\n\n" + string.Join("\n", items.Select(i => "• " + i)) +
                          "\n\n" + L.T("uninstall.outro");

            // Vorgabe ist "Abbrechen" (Index 1), damit Enter nichts löscht
            var r = Ui.Choice(owner, text, L.T("uninstall.title"), MessageBoxIcon.Warning, 1,
                (L.T("uninstall.yes"), DialogResult.Yes),
                (L.T("uninstall.no"), DialogResult.No));
            if (r != DialogResult.Yes) return;

            // Nichts mehr abfragen oder schreiben, Taskleiste freigeben
            _poll.Stop();
            _updTimer.Stop();
            _bar.SetEnabled(false);

            List<string> problems = Uninstaller.Run(_auth);
            string exe = Application.ExecutablePath;
            string done = L.F("uninstall.done", Paths.AppDir);
            if (problems.Count > 0)
                Ui.Message(owner, L.F("uninstall.partial", string.Join("\n", problems)), L.T("uninstall.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Ui.Message(owner, done, L.T("uninstall.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);

            if (!Paths.IsCustom)
            {
                try { Process.Start("explorer.exe", "/select,\"" + exe + "\""); }
                catch { }
            }
            _settingsForm?.Close();
            ExitThread();
        }

        // ---------- ISettingsHost ----------

        public void CheckForUpdatesManual() => CheckForUpdates(true);

        public AppSettings Settings => _s;
        public TwitchAuth Auth => _auth;
        public HelixClient Helix => _checker.Helix;
        public ChannelInfo GetInfo(string login) => _info.TryGetValue(login, out var i) ? i : null;
        public void RequestCheck() => CheckNow();
        public void Login(IWin32Window owner) => ShowLogin(owner);
        public void OpenSoundFolder()
        {
            // Fehlt der Ordner, würde der Explorer sonst "Dokumente" zeigen
            try { System.IO.Directory.CreateDirectory(Paths.SoundsDir); }
            catch (Exception ex) { Log.Warn("Sound-Ordner nicht angelegt: " + ex.Message); }
            OpenFolder(Paths.SoundsDir);
        }

        public void SettingsChanged(bool channelsChanged, bool languageChanged)
        {
            SettingsStore.Save(_s);
            Autostart.Apply(_s.Autostart);
            _bar.SetStyle(_s.TaskbarTransparent, _s.TaskbarOffset);
            _bar.SetEnabled(_s.TaskbarDisplay);
            if (languageChanged)
            {
                L.Apply(_s.Language);
                try { Toasts.Register(); } catch { }
            }
            UpdateUi();
            if (channelsChanged) CheckNow();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _showWait?.Unregister(null);
                _poll?.Dispose();
                _updTimer?.Dispose();
                _bar?.Dispose();
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
                _menu?.Dispose();
                _trayIcon?.Dispose();
                _hidden?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
