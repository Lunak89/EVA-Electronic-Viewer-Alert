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

namespace Eva
{
    /// <summary>Steuert EVA: Abfrage alle 61 Sekunden, Meldungen, Infobereich und Taskleiste.</summary>
    internal sealed class EvaContext : ApplicationContext, ISettingsHost
    {
        const int PollMs = 61_000;
        const int BrokenThreshold = 3;
        const int OfflineThreshold = 2;

        enum Conn { Unknown, Ok, Offline, LoginNeeded }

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
        readonly RegisteredWaitHandle _showWait;

        readonly Dictionary<string, ChannelInfo> _info = new Dictionary<string, ChannelInfo>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _notified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool _firstCheckDone, _checking, _promptOpen, _connLostPlayed;
        int _broken, _offline;
        Conn _conn = Conn.Unknown;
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

            _showWait = ThreadPool.RegisterWaitForSingleObject(showEvent,
                (state, timedOut) => _ui.Post(_ => OpenSettings(), null), null, -1, false);

            if (_s.SoundsEnabled && !(_s.QuietWhenBusy && QuietState.IsBusy())) Sounds.Play(SoundKind.Start);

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
                    _broken = 0;
                    _offline = 0;
                    _connLostPlayed = false;
                    _conn = Conn.Ok;
                    foreach (var key in _info.Keys.Where(k => !logins.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList())
                        _info.Remove(key);
                    foreach (var ch in r.Channels.Values) _info[ch.Login] = ch;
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

                case CheckStatus.Broken:
                case CheckStatus.AuthLost:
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

        async Task NotifyNewStreamsAsync()
        {
            bool soundUsed = false;
            foreach (var entry in _s.Channels)
            {
                if (!_info.TryGetValue(entry.Login, out ChannelInfo ch) || !ch.IsLive) continue;
                if (!_notified.Add(ch.StreamKey)) continue;
                if (!entry.Notify) continue;
                if (!_firstCheckDone && !_s.NotifyAlreadyLiveOnStart) continue;
                Log.Info($"{ch.Login} ist live: {ch.Game} – {ch.Title}");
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

        void OnAuthChanged()
        {
            if (!_auth.IsLoggedIn && _auth.LostByTwitch) _notifier.ShowInfo(L.T("authlost"));
            if (_auth.IsLoggedIn && _conn == Conn.LoginNeeded) { _conn = Conn.Unknown; _broken = 0; CheckNow(); }
            _settingsForm?.RefreshAccount();
        }

        // ---------- Anzeige ----------

        List<ChannelInfo> LiveChannels() =>
            _s.Channels.Select(c => _info.TryGetValue(c.Login, out var i) ? i : null).Where(i => i != null && i.IsLive).ToList();

        void UpdateUi()
        {
            var live = LiveChannels();
            bool problem = _conn == Conn.Offline || _conn == Conn.LoginNeeded;

            string status;
            if (_conn == Conn.LoginNeeded) status = L.T("status.login");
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

            if (_conn == Conn.LoginNeeded)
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

            var live = LiveChannels();
            if (live.Count == 0)
            {
                string text = _conn == Conn.LoginNeeded ? L.T("status.login")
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
            _menu.Items.Add(new ToolStripMenuItem(L.T("menu.settings"), null, (s, e) => OpenSettings()));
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
                    var r = await GqlClient.FetchAsync(new[] { login }, CancellationToken.None);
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

        // ---------- ISettingsHost ----------

        public AppSettings Settings => _s;
        public TwitchAuth Auth => _auth;
        public HelixClient Helix => _checker.Helix;
        public ChannelInfo GetInfo(string login) => _info.TryGetValue(login, out var i) ? i : null;
        public void RequestCheck() => CheckNow();
        public void Login(IWin32Window owner) => ShowLogin(owner);
        public void OpenSoundFolder() => OpenFolder(Paths.SoundsDir);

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
