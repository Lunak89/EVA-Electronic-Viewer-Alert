using System;
using System.Drawing;
using System.Windows.Forms;
using Eva.UI;

namespace Eva.Setup
{
    /// <summary>Einrichtung beim ersten Start oder beim Start aus einem temporären Ordner.</summary>
    internal sealed class SetupForm : Form
    {
        readonly CheckBox _copy, _autostart, _startMenu, _desktop;
        readonly Label _title, _path;
        // Nicht Visible abfragen: nach dem Schließen ist kein Element mehr sichtbar
        readonly bool _copyOffered;

        public bool Copy => _copyOffered && _copy.Checked;
        public bool AutostartChecked => _autostart.Checked;
        public bool StartMenu => _startMenu.Checked;
        public bool Desktop => _desktop.Checked;

        public SetupForm(bool fromTemp, bool autostartDefault)
        {
            Text = L.T("setup.title");
            Icon = Branding.AppIcon;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            TopMost = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            StartPosition = FormStartPosition.CenterScreen;

            var root = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(14) };

            var header = new Panel { Width = 520, Height = 48, BackColor = Branding.Bg, Margin = new Padding(0, 0, 0, 10) };
            _title = new Label
            {
                Text = L.T("app.name"),
                ForeColor = Branding.Green,
                Font = new Font(Branding.MonoFont, 13f, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0)
            };
            header.Controls.Add(_title);
            root.Controls.Add(header);

            if (fromTemp)
            {
                var warn = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, BackColor = Color.FromArgb(255, 244, 214), Padding = new Padding(8), Margin = new Padding(0, 0, 0, 10) };
                warn.Controls.Add(new PictureBox { Image = SystemIcons.Warning.ToBitmap(), SizeMode = PictureBoxSizeMode.AutoSize, Margin = new Padding(0, 0, 8, 0) }, 0, 0);
                warn.Controls.Add(new Label { Text = L.F("setup.temp", Paths.AppDir.TrimEnd('\\')), AutoSize = true, MaximumSize = new Size(450, 0) }, 1, 0);
                root.Controls.Add(warn);
            }

            root.Controls.Add(new Label { Text = L.T("setup.intro"), AutoSize = true, MaximumSize = new Size(520, 0), Margin = new Padding(0, 0, 0, 8) });

            _copyOffered = !Installer.RunsFromTarget;
            _copy = Check(L.T("setup.copy"), true);
            if (_copyOffered)
            {
                root.Controls.Add(_copy);
                _path = new Label { Text = Installer.TargetDir, AutoSize = true, MaximumSize = new Size(500, 0), Font = new Font(Branding.MonoFont, 8.5f), Margin = new Padding(20, 0, 0, 2) };
                root.Controls.Add(_path);
                root.Controls.Add(new Label { Text = L.T("setup.copy.hint"), AutoSize = true, MaximumSize = new Size(500, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(20, 0, 0, 8) });
            }

            _autostart = Check(L.T("setup.autostart"), autostartDefault);
            _startMenu = Check(L.T("setup.startmenu"), true);
            _desktop = Check(L.T("setup.desktop"), false);
            root.Controls.Add(_autostart);
            root.Controls.Add(_startMenu);
            root.Controls.Add(_desktop);

            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, MinimumSize = new Size(520, 0), Margin = new Padding(0, 12, 0, 0) };
            var skip = new Button { Text = L.T(fromTemp ? "setup.skip.temp" : "setup.skip"), AutoSize = true, DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = L.T("setup.ok"), AutoSize = true, DialogResult = DialogResult.OK, MinimumSize = new Size(110, 0) };
            buttons.Controls.Add(skip);
            buttons.Controls.Add(ok);
            root.Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = skip;

            Controls.Add(root);
            Shown += (s, e) => { Activate(); ok.Focus(); };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (DpiFix.Apply(this))
            {
                _title.Font = DpiFix.Font(this, Branding.MonoFont, 13f, FontStyle.Bold);
                if (_path != null) _path.Font = DpiFix.Font(this, Branding.MonoFont, 8.5f);
                DpiFix.Apply(this); // neu zentrieren, die Größe hat sich geändert
            }
        }

        // Kurze Texte: WinForms-Häkchen brechen nicht um
        static CheckBox Check(string text, bool on) =>
            new CheckBox { Text = text, Checked = on, AutoSize = true, Margin = new Padding(0, 2, 0, 4) };
    }
}
