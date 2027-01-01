using System;
using System.Drawing;
using System.Windows.Forms;

namespace Eva.UI
{
    /// <summary>
    /// Unsichtbares Hauptfenster: empfängt "TaskbarCreated" (Explorer-Neustart) und dient als Besitzer
    /// für Menüs und Meldungsfenster.
    /// </summary>
    internal sealed class HiddenWindow : NativeWindow, IDisposable, IWin32Window
    {
        readonly uint _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        public event Action TaskbarCreated;

        public HiddenWindow()
        {
            CreateHandle(new CreateParams
            {
                Caption = "EVA",
                ExStyle = Native.WS_EX_TOOLWINDOW,
                X = -32000, Y = -32000, Width = 1, Height = 1
            });
        }

        protected override void WndProc(ref Message m)
        {
            if (_taskbarCreated != 0 && m.Msg == (int)_taskbarCreated)
            {
                Log.Info("Taskleiste neu erstellt (Explorer-Neustart)");
                TaskbarCreated?.Invoke();
            }
            base.WndProc(ref m);
        }

        public void Dispose() => DestroyHandle();
    }

    internal static class Ui
    {
        /// <summary>
        /// Meldungsfenster, immer als eigenes Fenster über allem (Windows lässt Hintergrund-Apps sonst nicht
        /// nach vorne). Keine MessageBox: deren Knöpfe folgen der Windows-Sprache, nicht der von EVA.
        /// </summary>
        public static DialogResult Message(IWin32Window owner, string text, string title, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            var choices = buttons == MessageBoxButtons.YesNo
                ? new[] { (L.T("common.yes"), DialogResult.Yes), (L.T("common.no"), DialogResult.No) }
                : new[] { ("OK", DialogResult.OK) };
            return Choice(owner, text, title, icon, choices);
        }

        /// <summary>
        /// Fenster mit eigenen Knöpfen, immer im Vordergrund. Der erste Knopf ist die Vorgabe,
        /// der letzte gilt bei Esc oder Schließen.
        /// </summary>
        public static DialogResult Choice(IWin32Window owner, string text, string title, MessageBoxIcon icon,
            params (string label, DialogResult result)[] buttons) =>
            Choice(owner, text, title, icon, 0, buttons);

        /// <summary>Wie oben, aber mit frei gewählter Vorgabe (z. B. "Abbrechen" bei gefährlichen Aktionen).</summary>
        public static DialogResult Choice(IWin32Window owner, string text, string title, MessageBoxIcon icon,
            int defaultIndex, params (string label, DialogResult result)[] buttons)
        {
            using (var dlg = new TopDialog(text, title, icon, buttons, defaultIndex))
            {
                if (owner is Form f && !f.IsDisposed && f.Visible) return dlg.ShowDialog(owner);
                return dlg.ShowDialog();
            }
        }

        sealed class TopDialog : Form
        {
            public TopDialog(string text, string title, MessageBoxIcon icon, (string label, DialogResult result)[] buttons, int defaultIndex)
            {
                Text = title;
                Icon = Branding.AppIcon;
                AutoScaleMode = AutoScaleMode.Dpi;
                Font = SystemFonts.MessageBoxFont;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = true;
                TopMost = true;
                AutoSize = true;
                AutoSizeMode = AutoSizeMode.GrowAndShrink;
                StartPosition = FormStartPosition.Manual;

                var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(14) };
                Icon sys = icon == MessageBoxIcon.Warning ? SystemIcons.Warning
                    : icon == MessageBoxIcon.Question ? SystemIcons.Question
                    : SystemIcons.Information;
                root.Controls.Add(new PictureBox { Image = sys.ToBitmap(), SizeMode = PictureBoxSizeMode.AutoSize, Margin = new Padding(0, 0, 12, 0) }, 0, 0);
                root.Controls.Add(new Label { Text = text, AutoSize = true, MaximumSize = new Size(460, 0) }, 1, 0);

                var flow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 14, 0, 0) };
                // Rechts-nach-links: letzter Knopf zuerst einfügen, damit die Reihenfolge links beginnt
                Button preferred = null, last = null, cancel = null;
                for (int i = buttons.Length - 1; i >= 0; i--)
                {
                    var b = new Button { Text = buttons[i].label, DialogResult = buttons[i].result, AutoSize = true, MinimumSize = new Size(88, 0) };
                    flow.Controls.Add(b);
                    if (i == defaultIndex) preferred = b;
                    if (i == buttons.Length - 1) last = b;
                    if (buttons[i].result == DialogResult.Cancel || buttons[i].result == DialogResult.No) cancel = b;
                }
                AcceptButton = preferred ?? last;
                // Esc = "Nein/Abbrechen/Später", sonst der letzte Knopf
                CancelButton = cancel ?? last;
                _first = preferred ?? last;
                root.Controls.Add(flow, 0, 1);
                root.SetColumnSpan(flow, 2);
                Controls.Add(root);
            }

            protected override void OnLoad(EventArgs e)
            {
                base.OnLoad(e);
                // Über dem EVA-Fenster, sonst mittig auf dem Bildschirm mit dem Mauszeiger
                Rectangle wa = Owner != null ? Screen.FromControl(Owner).WorkingArea : Screen.FromPoint(Cursor.Position).WorkingArea;
                Rectangle area = Owner != null ? Owner.Bounds : wa;
                int x = area.Left + (area.Width - Width) / 2, y = area.Top + (area.Height - Height) / 2;
                x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
                y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
                Location = new Point(x, y);
            }

            readonly Button _first;

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                Activate();
                _first?.Focus();
            }
        }

        /// <summary>Fenster nach vorne holen, auch wenn EVA gerade nicht im Vordergrund ist.</summary>
        public static void BringToFront(Form form)
        {
            if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
            form.Show();
            form.TopMost = true;
            form.Activate();
            form.TopMost = false;
        }
    }
}
