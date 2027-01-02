using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Eva.Notify;
using Eva.Twitch;

namespace Eva.UI
{
    /// <summary>
    /// Anmeldung per Gerätecode. Erklärt vorab, was EVA darf und was nicht.
    /// Der Code wird angezeigt, damit Nutzer ihn mit der Twitch-Seite vergleichen können.
    /// </summary>
    internal sealed class LoginForm : Form
    {
        readonly TwitchAuth _auth;
        CancellationTokenSource _cts;
        DeviceCode _dc;
        readonly Label _lblStatus, _lblCode;
        readonly Panel _codePanel;
        readonly Button _btnStart, _btnCancel;

        public LoginForm(TwitchAuth auth)
        {
            _auth = auth;
            Text = L.T("login.title");
            Icon = Branding.AppIcon;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ShowInTaskbar = false;

            var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(14), Dock = DockStyle.Fill };

            var explain = new Label { Text = L.F("login.explain", Twitch.TwitchApp.LoginRequiredFrom), AutoSize = true, MaximumSize = new Size(520, 0), Margin = new Padding(0, 0, 0, 10) };

            _codePanel = new Panel { AutoSize = true, Visible = false, BackColor = Branding.Bg, Padding = new Padding(10), Margin = new Padding(0, 0, 0, 8) };
            var codeFlow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Branding.Bg };
            codeFlow.Controls.Add(new Label { Text = L.T("login.code"), AutoSize = true, ForeColor = Branding.GreenDim });
            _lblCode = new Label
            {
                AutoSize = true,
                ForeColor = Branding.Green,
                Font = new Font(Branding.MonoFont, 22f, FontStyle.Bold),
                AccessibleName = L.T("login.code")
            };
            codeFlow.Controls.Add(_lblCode);
            codeFlow.Controls.Add(new Label { Text = L.T("login.codehint"), AutoSize = true, MaximumSize = new Size(480, 0), ForeColor = Color.White });
            var codeButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Branding.Bg };
            var btnOpen = new Button { Text = L.T("login.open"), AutoSize = true, BackColor = SystemColors.Control };
            btnOpen.Click += (s, e) => { if (_dc != null) Notifier.OpenUrl(_dc.VerificationUri); };
            var btnCopy = new Button { Text = L.T("login.copy"), AutoSize = true, BackColor = SystemColors.Control };
            btnCopy.Click += (s, e) => { if (_dc != null) try { Clipboard.SetText(_dc.UserCode); } catch { } };
            codeButtons.Controls.Add(btnOpen);
            codeButtons.Controls.Add(btnCopy);
            codeFlow.Controls.Add(codeButtons);
            _codePanel.Controls.Add(codeFlow);

            _lblStatus = new Label { AutoSize = true, MaximumSize = new Size(520, 0), Margin = new Padding(0, 0, 0, 8) };

            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
            _btnCancel = new Button { Text = L.T("login.cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
            _btnStart = new Button { Text = L.T("login.start"), AutoSize = true };
            _btnStart.Click += async (s, e) => await StartAsync();
            buttons.Controls.Add(_btnCancel);
            buttons.Controls.Add(_btnStart);
            AcceptButton = _btnStart;
            CancelButton = _btnCancel;

            root.Controls.Add(explain);
            root.Controls.Add(_codePanel);
            root.Controls.Add(_lblStatus);
            root.Controls.Add(buttons);
            Controls.Add(root);

            if (!TwitchApp.IsConfigured)
            {
                _lblStatus.Text = L.T("settings.notconfigured");
                _btnStart.Enabled = false;
            }
        }

        async Task StartAsync()
        {
            _btnStart.Enabled = false;
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            try
            {
                _dc = await _auth.StartDeviceFlowAsync(_cts.Token);
                _lblCode.Text = _dc.UserCode;
                _codePanel.Visible = true;
                _lblStatus.Text = L.T("login.waiting");
                Notifier.OpenUrl(_dc.VerificationUri);

                string login = await _auth.CompleteDeviceFlowAsync(_dc, _cts.Token);
                _lblStatus.Text = L.F("login.success", login);
                _codePanel.Visible = false;
                _btnCancel.Text = L.T("login.close");
                await Task.Delay(1500);
                if (!IsDisposed)
                {
                    DialogResult = DialogResult.OK;
                    Close();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Log.Warn("Anmeldung fehlgeschlagen: " + ex.Message);
                if (IsDisposed) return;
                _lblStatus.Text = ex is TimeoutException ? L.T("login.expired") : L.F("login.failed", ex.Message);
                _codePanel.Visible = false;
                _btnStart.Enabled = true;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (DpiFix.Apply(this)) _lblCode.Font = DpiFix.Font(this, Branding.MonoFont, 22f, FontStyle.Bold);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _cts?.Cancel();
            base.OnFormClosing(e);
        }
    }
}
