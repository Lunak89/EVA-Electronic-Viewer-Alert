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
        /// Meldungsfenster. Mit sichtbarem EVA-Fenster als normale MessageBox, sonst als eigenes Fenster,
        /// das über allem liegt (Windows lässt Hintergrund-Apps sonst nicht nach vorne).
        /// </summary>
        public static DialogResult Message(IWin32Window owner, string text, string title, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            if (owner is Form f && !f.IsDisposed && f.Visible)
                return MessageBox.Show(owner, text, title, buttons, icon);
            using (var dlg = new TopDialog(text, title, buttons, icon))
                return dlg.ShowDialog();
        }

        sealed class TopDialog : Form
        {
            public TopDialog(string text, string title, MessageBoxButtons buttons, MessageBoxIcon icon)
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
                if (buttons == MessageBoxButtons.YesNo)
                {
                    var no = new Button { Text = L.German ? "Nein" : "No", DialogResult = DialogResult.No, AutoSize = true };
                    var yes = new Button { Text = L.German ? "Ja" : "Yes", DialogResult = DialogResult.Yes, AutoSize = true };
                    flow.Controls.Add(no);
                    flow.Controls.Add(yes);
                    AcceptButton = yes;
                    CancelButton = no;
                }
                else
                {
                    var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
                    flow.Controls.Add(ok);
                    AcceptButton = ok;
                    CancelButton = ok;
                }
                root.Controls.Add(flow, 0, 1);
                root.SetColumnSpan(flow, 2);
                Controls.Add(root);
            }

            protected override void OnLoad(EventArgs e)
            {
                base.OnLoad(e);
                Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
                Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                Activate();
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
