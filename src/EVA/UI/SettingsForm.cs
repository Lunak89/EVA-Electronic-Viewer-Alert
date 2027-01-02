using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Eva.Twitch;

namespace Eva.UI
{
    internal interface ISettingsHost
    {
        AppSettings Settings { get; }
        TwitchAuth Auth { get; }
        HelixClient Helix { get; }
        ChannelInfo GetInfo(string login);
        void SettingsChanged(bool channelsChanged, bool languageChanged);
        void TestNotification();
        void RequestCheck();
        void Login(IWin32Window owner);
        void OpenSoundFolder();
        void CheckForUpdatesManual();
        void Uninstall(IWin32Window owner);
    }

    internal sealed class SettingsForm : Form
    {
        readonly ISettingsHost _host;
        readonly bool _firstRun;
        DataGridView _grid;
        TextBox _txtAdd;
        Label _lblAccount;
        Button _btnLogin, _btnLogout;
        CheckBox _chkTaskbar, _chkTransparent, _chkAutostart, _chkStartNotify, _chkSounds, _chkQuiet, _chkUpdate;
        NumericUpDown _numOffset;
        ComboBox _cmbLang, _cmbBrowser;
        CheckBox _chkNewWindow, _chkAutoMuted;
        PictureBox _logo;
        Button _btnUninstall;
        ToolTip _tips;
        bool _loading;

        public SettingsForm(ISettingsHost host, bool firstRun)
        {
            _host = host;
            _firstRun = firstRun;
            Build();
        }

        AppSettings S => _host.Settings;

        void Build()
        {
            SuspendLayout();
            Controls.Clear();
            Text = L.T("settings.title");
            Icon = Branding.AppIcon;
            AutoScaleMode = AutoScaleMode.Dpi;
            // Maße im Code gelten für 100 %, siehe DpiFix. Beim Neuaufbau (Sprachwechsel) gilt das erneut.
            AutoScaleDimensions = new SizeF(96f, 96f);
            Font = DpiFix.UiFont(this);
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(640, 520);
            Size = new Size(720, _firstRun ? 700 : 640);
            _tips?.Dispose();
            _tips = new ToolTip { AutoPopDelay = 15000 };
            ShowInTaskbar = true;
            KeyPreview = true;

            // Reiter statt einer langen Seite, damit das Fenster auch auf kleinen Bildschirmen passt
            var top = new Panel { Dock = DockStyle.Top, Height = 66, Padding = new Padding(12, 12, 12, 0) };
            var header = BuildHeader();
            header.Dock = DockStyle.Fill;
            top.Controls.Add(header);

            var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 5) };
            var tabWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 0) };
            tabWrap.Controls.Add(tabs);

            var channelsPage = Page("tab.channels");
            var channels = BuildChannels();
            channels.Dock = DockStyle.Fill;
            channelsPage.Controls.Add(channels);
            if (_firstRun)
            {
                channelsPage.Controls.Add(new Label
                {
                    Text = L.T("settings.welcome"),
                    Dock = DockStyle.Top,
                    AutoSize = true,
                    MaximumSize = new Size(640, 0),
                    Padding = new Padding(0, 0, 0, 8)
                });
            }
            tabs.TabPages.Add(channelsPage);
            tabs.TabPages.Add(PageWith("tab.display", BuildDisplay()));
            tabs.TabPages.Add(PageWith("tab.open", BuildOpen()));
            tabs.TabPages.Add(PageWith("tab.account", BuildAccount()));
            var root = tabWrap;
            // Knöpfe immer sichtbar am unteren Rand, der Rest scrollt bei Bedarf
            var buttons = BuildButtons();
            buttons.Dock = DockStyle.Bottom;
            buttons.Padding = new Padding(12, 6, 12, 10);
            Controls.Add(buttons);
            Controls.Add(top);
            Controls.Add(root);
            root.BringToFront();
            ResumeLayout(true);

            LoadValues();
        }

        TabPage Page(string key) =>
            new TabPage(L.T(key)) { Padding = new Padding(10), UseVisualStyleBackColor = true, AutoScroll = true };

        TabPage PageWith(string key, Control content)
        {
            var p = Page(key);
            content.Dock = DockStyle.Top;
            p.Controls.Add(content);
            return p;
        }

        Control BuildHeader()
        {
            var panel = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = Branding.Bg, Margin = new Padding(0, 0, 0, 6) };
            _logo = new PictureBox { Image = Branding.DrawLogo(40 * DeviceDpi / 96), SizeMode = PictureBoxSizeMode.CenterImage, Width = 52, Dock = DockStyle.Left };
            var logo = _logo;
            // Die Versionsnummer misst ihre Breite selbst, der Titel kürzt notfalls mit "…" (schmale Fenster)
            var title = new Label
            {
                Text = L.T("app.name"),
                ForeColor = Branding.Green,
                Font = DpiFix.Font(this, Branding.MonoFont, 14f, FontStyle.Bold),
                AutoSize = false,
                AutoEllipsis = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var version = new Label
            {
                Text = "v" + Http.Version,
                ForeColor = Branding.GreenDim,
                Font = DpiFix.Font(this, Branding.MonoFont, 9f),
                AutoSize = false,
                Width = 70,
                Dock = DockStyle.Right,
                TextAlign = ContentAlignment.MiddleRight
            };
            // Breite vor jedem Anordnen nach der aktuellen Schrift messen (ändert sich mit der Skalierung des Bildschirms)
            panel.Layout += (s, e) =>
            {
                int w = TextRenderer.MeasureText(version.Text, version.Font).Width + version.Font.Height / 2;
                if (version.Width != w) version.Width = w;
            };
            panel.Controls.Add(title);
            panel.Controls.Add(version);
            panel.Controls.Add(logo);
            return panel;
        }

        Control BuildChannels()
        {
            var group = new GroupBox
            {
                Text = L.T("settings.channels"),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
                Padding = new Padding(8),
                Size = new Size(660, 300),
                MinimumSize = new Size(0, 300)
            };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
            // Spalte auf die Breite begrenzen, sonst ragt die Tabelle nach einem Skalierungswechsel rechts heraus
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = SystemColors.Window,
                AccessibleName = L.T("settings.channels")
            };
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "login", HeaderText = L.T("col.channel"), ReadOnly = true, FillWeight = 28 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "status", HeaderText = L.T("col.status"), ReadOnly = true, FillWeight = 32 });
            _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "notify", HeaderText = L.T("col.notify"), FillWeight = 18, ToolTipText = L.T("col.notify.tip") });
            _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "auto", HeaderText = L.T("col.autoopen"), FillWeight = 22, ToolTipText = L.T("col.autoopen.tip") });
            _grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.CellValueChanged += OnGridValueChanged;
            _grid.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) { RemoveSelected(); e.Handled = true; } };

            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
            var bar2 = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 0) };
            var lbl = new Label { Text = L.T("settings.addlabel"), AutoSize = true, Margin = new Padding(0, 7, 4, 0) };
            _txtAdd = new TextBox { Width = 190, AccessibleName = L.T("settings.addlabel") };
            _txtAdd.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { AddChannel(); e.SuppressKeyPress = true; } };
            var btnAdd = new Button { Text = L.T("settings.add"), AutoSize = true };
            btnAdd.Click += (s, e) => AddChannel();
            var btnRemove = new Button { Text = L.T("settings.remove"), AutoSize = true };
            btnRemove.Click += (s, e) => RemoveSelected();
            var btnImport = new Button { Text = L.T("settings.import"), AutoSize = true };
            btnImport.Click += (s, e) => ImportFollows();
            bar.Controls.AddRange(new Control[] { lbl, _txtAdd, btnAdd, btnRemove });
            bar2.Controls.Add(btnImport);

            layout.Controls.Add(_grid, 0, 0);
            layout.Controls.Add(bar, 0, 1);
            layout.Controls.Add(bar2, 0, 2);
            group.Controls.Add(layout);
            return group;
        }

        Control BuildDisplay()
        {
            var group = new GroupBox { Text = L.T("settings.display"), Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };

            _chkTaskbar = Check("settings.taskbar");
            _chkTransparent = Check("settings.transparent");
            _chkTransparent.Margin = new Padding(20, 0, 3, 3);
            var offsetRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(20, 0, 3, 3), WrapContents = false };
            offsetRow.Controls.Add(new Label { Text = L.T("settings.offset"), AutoSize = true, Margin = new Padding(0, 5, 4, 0) });
            _numOffset = new NumericUpDown { Minimum = 0, Maximum = 2000, Increment = 10, Width = 80, AccessibleName = L.T("settings.offset") };
            _numOffset.ValueChanged += (s, e) => { if (!_loading) { S.TaskbarOffset = (int)_numOffset.Value; _host.SettingsChanged(false, false); } };
            offsetRow.Controls.Add(_numOffset);

            _chkAutostart = Check("settings.autostart");
            _chkStartNotify = Check("settings.startnotify");
            var soundRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            _chkSounds = Check("settings.sounds");
            var btnSoundFolder = new Button { Text = L.T("settings.soundfolder"), AutoSize = true, Margin = new Padding(12, 0, 3, 3) };
            btnSoundFolder.Click += (s, e) => _host.OpenSoundFolder();
            soundRow.Controls.Add(_chkSounds);
            soundRow.Controls.Add(btnSoundFolder);
            _chkQuiet = Check("settings.quiet");
            _tips.SetToolTip(_chkQuiet, L.T("settings.quiet.tip"));
            _tips.SetToolTip(_numOffset, L.T("settings.offset.tip"));

            var langRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0), Padding = new Padding(0, 0, 0, 6) };
            langRow.Controls.Add(new Label { Text = L.T("settings.language"), AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            _cmbLang = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, AccessibleName = "Sprache / Language" };
            _cmbLang.Items.Add(L.T("lang.auto"));
            foreach (var language in L.Languages) _cmbLang.Items.Add(language.name);
            _cmbLang.SelectedIndexChanged += (s, e) => OnLanguageChanged();
            langRow.Controls.Add(_cmbLang);

            // Knopf in eigener Zeile darunter: neben dem langen Text ragte er aus dem Fenster
            var updateRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.TopDown, Margin = new Padding(0) };
            _chkUpdate = Check("settings.autoupdate");
            _tips.SetToolTip(_chkUpdate, L.T("settings.autoupdate.tip"));
            var btnUpdate = new Button { Text = L.T("settings.checkupdate"), AutoSize = true, Margin = new Padding(20, 0, 3, 3) };
            btnUpdate.Click += (s, e) => _host.CheckForUpdatesManual();
            updateRow.Controls.Add(_chkUpdate);
            updateRow.Controls.Add(btnUpdate);
            _chkUpdate.CheckedChanged += (s, e) => Apply(() => S.AutoUpdateCheck = _chkUpdate.Checked);

            _chkTaskbar.CheckedChanged += (s, e) => Apply(() => S.TaskbarDisplay = _chkTaskbar.Checked);
            _chkTransparent.CheckedChanged += (s, e) => Apply(() => S.TaskbarTransparent = _chkTransparent.Checked);
            _chkAutostart.CheckedChanged += (s, e) => Apply(() => S.Autostart = _chkAutostart.Checked);
            _chkStartNotify.CheckedChanged += (s, e) => Apply(() => S.NotifyAlreadyLiveOnStart = _chkStartNotify.Checked);
            _chkSounds.CheckedChanged += (s, e) => Apply(() => S.SoundsEnabled = _chkSounds.Checked);
            _chkQuiet.CheckedChanged += (s, e) => Apply(() => S.QuietWhenBusy = _chkQuiet.Checked);

            flow.Controls.AddRange(new Control[] { _chkTaskbar, _chkTransparent, offsetRow, _chkAutostart, _chkStartNotify, soundRow, _chkQuiet, updateRow, langRow });
            group.Controls.Add(flow);
            return group;
        }

        Control BuildOpen()
        {
            var group = new GroupBox { Text = L.T("settings.open"), Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0, 0, 0, 6) };
            row.Controls.Add(new Label { Text = L.T("settings.browser"), AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            _cmbBrowser = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300, AccessibleName = L.T("settings.browser") };
            _cmbBrowser.Items.Add(L.T("settings.browser.default"));
            foreach (var b in Open.BrowserLauncher.Installed()) _cmbBrowser.Items.Add(b);
            _cmbBrowser.SelectedIndexChanged += (s, e) =>
                Apply(() => S.Browser = _cmbBrowser.SelectedItem is Open.BrowserInfo bi ? bi.Id : "");
            row.Controls.Add(_cmbBrowser);
            _chkNewWindow = Check("settings.newwindow");
            _tips.SetToolTip(_chkNewWindow, L.T("settings.newwindow.tip"));
            _chkNewWindow.CheckedChanged += (s, e) => Apply(() => S.OpenInNewWindow = _chkNewWindow.Checked);
            _chkNewWindow.Margin = new Padding(0, 6, 3, 3);
            _chkAutoMuted = Check("settings.automuted");
            _tips.SetToolTip(_chkAutoMuted, L.T("settings.automuted.tip"));
            _chkAutoMuted.CheckedChanged += (s, e) => OnAutoMutedChanged();
            flow.Controls.Add(row);
            flow.Controls.Add(_chkNewWindow);
            flow.Controls.Add(_chkAutoMuted);
            group.Controls.Add(flow);
            return group;
        }

        /// <summary>Stumm starten ist eine neue Funktion und braucht eine Anmeldung: beim Einschalten dazu auffordern.</summary>
        void OnAutoMutedChanged()
        {
            if (_loading) return;
            if (_chkAutoMuted.Checked && !_host.Auth.IsLoggedIn)
            {
                if (!TwitchApp.IsConfigured)
                    Ui.Message(this, L.T("settings.notconfigured"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                else if (Ui.Message(this, L.T("settings.automuted.needlogin"), L.T("limit.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    _host.Login(this);
                    RefreshAccount();
                }
                if (!_host.Auth.IsLoggedIn)
                {
                    _loading = true;
                    _chkAutoMuted.Checked = false;
                    _loading = false;
                    return;
                }
            }
            Apply(() => S.AutoOpenMuted = _chkAutoMuted.Checked);
        }

        Control BuildAccount()
        {
            var group = new GroupBox { Text = L.T("settings.account"), Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            _lblAccount = new Label { AutoSize = true, MaximumSize = new Size(640, 0), Margin = new Padding(0, 2, 0, 6) };
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            _btnLogin = new Button { Text = L.T("settings.login"), AutoSize = true };
            _btnLogin.Click += (s, e) => { _host.Login(this); RefreshAccount(); };
            _btnLogout = new Button { Text = L.T("settings.logout"), AutoSize = true };
            _btnLogout.Click += async (s, e) => { _btnLogout.Enabled = false; await _host.Auth.LogoutAsync(); RefreshAccount(); };
            var link = new LinkLabel { Text = L.T("settings.whatcan"), AutoSize = true, Margin = new Padding(12, 8, 3, 3) };
            link.LinkClicked += (s, e) =>
                Ui.Message(this, L.F("login.explain", TwitchApp.LoginRequiredFrom), L.T("settings.whatcan"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            row.Controls.AddRange(new Control[] { _btnLogin, _btnLogout, link });
            flow.Controls.Add(_lblAccount);
            flow.Controls.Add(row);
            group.Controls.Add(flow);
            return group;
        }

        Control BuildButtons()
        {
            var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 8, 0, 0) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // Links, abgesetzt von den übrigen Knöpfen: EVA entfernen mit rotem Totenkopf
            var uninstall = new Button
            {
                Text = L.T("settings.uninstall"),
                AutoSize = true,
                Image = Branding.SkullImage(DeviceDpi),
                TextImageRelation = TextImageRelation.ImageBeforeText,
                ImageAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(4, 0, 4, 0),
                AccessibleName = L.T("uninstall.title")
            };
            _btnUninstall = uninstall;
            _tips.SetToolTip(uninstall, L.T("settings.uninstall.tip"));
            uninstall.Click += (s, e) => _host.Uninstall(this);

            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0) };
            var close = new Button { Text = L.T("settings.close"), AutoSize = true, DialogResult = DialogResult.Cancel };
            close.Click += (s, e) => Close();
            var test = new Button { Text = L.T("settings.test"), AutoSize = true };
            test.Click += (s, e) => _host.TestNotification();
            flow.Controls.Add(close);
            flow.Controls.Add(test);
            CancelButton = close;

            table.Controls.Add(uninstall, 0, 0);
            table.Controls.Add(flow, 1, 0);
            return table;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Fokus ins Eingabefeld, nicht auf "EVA entfernen"
            _txtAdd.Focus();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Skalierung des Bildschirms mit dem Mauszeiger, mittig und nicht höher als der Bildschirm
            // (z. B. Laptops mit 768 Pixeln Höhe). Nach einer Anpassung einmal neu aufbauen: Die eigenen Schriften
            // im Kopf stimmen sonst erst nach dem nächsten Bildschirmwechsel.
            if (DpiFix.Apply(this))
            {
                Build();
                DpiFix.Apply(this);
            }
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            // Bilder wachsen nicht von selbst mit
            if (_logo != null && !_logo.IsDisposed) _logo.Image = Branding.DrawLogo(40 * e.DeviceDpiNew / 96);
            if (_btnUninstall != null && !_btnUninstall.IsDisposed) _btnUninstall.Image = Branding.SkullImage(e.DeviceDpiNew);
        }

        CheckBox Check(string key) => new CheckBox { Text = L.T(key), AutoSize = true, Margin = new Padding(0, 0, 3, 3) };

        void Apply(Action change)
        {
            if (_loading) return;
            change();
            _chkTransparent.Enabled = _chkTaskbar.Checked;
            _numOffset.Enabled = _chkTaskbar.Checked;
            _host.SettingsChanged(false, false);
        }

        void LoadValues()
        {
            _loading = true;
            _chkTaskbar.Checked = S.TaskbarDisplay;
            _chkTransparent.Checked = S.TaskbarTransparent;
            _chkTransparent.Enabled = S.TaskbarDisplay;
            _numOffset.Value = Math.Max(0, Math.Min(2000, S.TaskbarOffset));
            _numOffset.Enabled = S.TaskbarDisplay;
            _chkAutostart.Checked = S.Autostart;
            _chkStartNotify.Checked = S.NotifyAlreadyLiveOnStart;
            _chkSounds.Checked = S.SoundsEnabled;
            _chkQuiet.Checked = S.QuietWhenBusy;
            _chkUpdate.Checked = S.AutoUpdateCheck;
            _chkNewWindow.Checked = S.OpenInNewWindow;
            _chkAutoMuted.Checked = S.AutoOpenMuted;
            _cmbBrowser.SelectedIndex = 0;
            for (int i = 1; i < _cmbBrowser.Items.Count; i++)
                if (_cmbBrowser.Items[i] is Open.BrowserInfo bi && string.Equals(bi.Id, S.Browser, StringComparison.OrdinalIgnoreCase))
                    _cmbBrowser.SelectedIndex = i;
            // Eintrag 0 ist "Automatisch", danach folgen die Sprachen in der Reihenfolge von L.Languages
            _cmbLang.SelectedIndex = L.Languages.Select(l => l.code).ToList().IndexOf(S.Language) + 1;
            _loading = false;
            FillGrid();
            RefreshAccount();
        }

        void FillGrid()
        {
            _loading = true;
            _grid.Rows.Clear();
            foreach (var c in S.Channels)
                _grid.Rows.Add(c.Login, StatusText(c.Login), c.Notify, c.AutoOpen);
            _loading = false;
        }

        string StatusText(string login)
        {
            var i = _host.GetInfo(login);
            if (i == null) return L.T("st.unknown");
            if (!i.Exists) return L.T("st.notfound");
            if (!i.IsLive) return L.T("st.offline");
            return L.T("st.live") + (string.IsNullOrEmpty(i.Game) ? "" : " – " + i.Game);
        }

        public void RefreshStatus()
        {
            if (IsDisposed) return;
            foreach (DataGridViewRow row in _grid.Rows)
            {
                string login = row.Cells["login"].Value as string;
                if (login != null) row.Cells["status"].Value = StatusText(login);
            }
        }

        public void RefreshAccount()
        {
            if (IsDisposed) return;
            var auth = _host.Auth;
            if (!TwitchApp.IsConfigured)
            {
                _lblAccount.Text = L.T("settings.notlogged") + " " + L.T("settings.notconfigured");
                _btnLogin.Enabled = false;
                _btnLogout.Visible = false;
                return;
            }
            bool reconnect = !auth.IsLoggedIn && S.ReconnectNeeded;
            bool blocked = !auth.IsLoggedIn && TwitchApp.NeedsLogin(S.Channels.Count);
            _lblAccount.Text = auth.IsLoggedIn ? L.F("settings.logged", auth.Login)
                : blocked ? L.F("settings.limit", TwitchApp.LoginRequiredFrom)
                : reconnect ? L.T("settings.reconnect")
                : L.T("settings.notlogged") + " " + L.T("settings.notlogged.hint");
            _lblAccount.ForeColor = reconnect || blocked ? Color.FromArgb(0xB0, 0x50, 0x00) : SystemColors.ControlText;
            _btnLogin.Text = L.T(reconnect ? "settings.reconnect.button" : "settings.login");
            _btnLogin.Visible = !auth.IsLoggedIn;
            _btnLogin.Enabled = true;
            _btnLogout.Visible = auth.IsLoggedIn;
            _btnLogout.Enabled = true;
        }

        void OnGridValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_loading || e.RowIndex < 0) return;
            var row = _grid.Rows[e.RowIndex];
            string login = row.Cells["login"].Value as string;
            var entry = S.Channels.FirstOrDefault(c => c.Login == login);
            if (entry == null) return;
            entry.Notify = row.Cells["notify"].Value is bool n && n;
            entry.AutoOpen = row.Cells["auto"].Value is bool a && a;
            _host.SettingsChanged(false, false);
        }

        void AddChannel()
        {
            string raw = _txtAdd.Text.Trim();
            if (raw.Length == 0) return;
            string login = Channels.Normalize(raw);
            if (login == null)
            {
                Ui.Message(this, L.F("settings.invalid", raw), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (S.Channels.Any(c => c.Login == login))
            {
                Ui.Message(this, L.F("settings.exists", login), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!_host.Auth.IsLoggedIn && TwitchApp.NeedsLogin(S.Channels.Count + 1))
            {
                if (Ui.Message(this, L.F("limit.add", TwitchApp.LoginRequiredFrom), L.T("limit.title"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                _host.Login(this);
                RefreshAccount();
                if (!_host.Auth.IsLoggedIn) return;
            }
            S.Channels.Add(new ChannelEntry { Login = login });
            _txtAdd.Clear();
            FillGrid();
            _host.SettingsChanged(true, false);
        }

        void RemoveSelected()
        {
            var logins = _grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Cells["login"].Value as string).Where(l => l != null).ToList();
            if (logins.Count == 0) return;
            S.Channels.RemoveAll(c => logins.Contains(c.Login));
            FillGrid();
            RefreshAccount();
            _host.SettingsChanged(true, false);
        }

        void ImportFollows()
        {
            if (!TwitchApp.IsConfigured)
            {
                Ui.Message(this, L.T("settings.notconfigured"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!_host.Auth.IsLoggedIn)
            {
                if (Ui.Message(this, L.T("settings.import.needlogin"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                _host.Login(this);
                RefreshAccount();
                if (!_host.Auth.IsLoggedIn) return;
            }
            using (var f = new ImportFollowsForm(_host.Helix, S.Channels.Select(c => c.Login)))
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.Selected.Count == 0) return;
                foreach (var login in f.Selected)
                    if (!S.Channels.Any(c => c.Login == login)) S.Channels.Add(new ChannelEntry { Login = login });
            }
            FillGrid();
            _host.SettingsChanged(true, false);
        }

        void OnLanguageChanged()
        {
            if (_loading) return;
            S.Language = _cmbLang.SelectedIndex > 0 ? L.Languages.ElementAt(_cmbLang.SelectedIndex - 1).code : "auto";
            _host.SettingsChanged(false, true);
            Build(); // Texte in neuer Sprache
        }
    }
}
