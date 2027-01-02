using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Eva.Twitch;

namespace Eva.UI
{
    /// <summary>Gefolgte Kanäle per Häkchen auswählen. Bereits eingetragene werden ausgeblendet.</summary>
    internal sealed class ImportFollowsForm : Form
    {
        sealed class Item
        {
            public string Login, Name;
            public override string ToString() =>
                string.Equals(Name, Login, StringComparison.OrdinalIgnoreCase) ? Name : $"{Name} ({Login})";
        }

        readonly HelixClient _helix;
        readonly HashSet<string> _existing;
        readonly HashSet<string> _checked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<Item> _all = new List<Item>();
        readonly CheckedListBox _list;
        readonly TextBox _filter;
        readonly Label _info;
        readonly Button _ok;
        bool _filling;

        public List<string> Selected { get; } = new List<string>();

        public ImportFollowsForm(HelixClient helix, IEnumerable<string> existing)
        {
            _helix = helix;
            _existing = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            Text = L.T("import.title");
            Icon = Branding.AppIcon;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(560, 600);
            MinimumSize = new Size(480, 420);
            ShowInTaskbar = false;
            MinimizeBox = false;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
            // Spalte auf Fensterbreite begrenzen, sonst ragen die Knöpfe rechts heraus
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _info = new Label { Text = L.T("import.loading"), AutoSize = true, MaximumSize = new Size(500, 0), Margin = new Padding(0, 0, 0, 6) };

            var filterRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
            filterRow.Controls.Add(new Label { Text = L.T("import.filter"), AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            _filter = new TextBox { Width = 180, AccessibleName = L.T("import.filter") };
            _filter.TextChanged += (s, e) => Fill();
            var all = new Button { Text = L.T("import.all"), AutoSize = true };
            all.Click += (s, e) => SetAll(true);
            var none = new Button { Text = L.T("import.none"), AutoSize = true };
            none.Click += (s, e) => SetAll(false);
            filterRow.Controls.AddRange(new Control[] { _filter, all, none });

            _list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, AccessibleName = L.T("import.title") };
            _list.ItemCheck += (s, e) =>
            {
                if (_filling) return;
                var it = (Item)_list.Items[e.Index];
                if (e.NewValue == CheckState.Checked) _checked.Add(it.Login); else _checked.Remove(it.Login);
            };

            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
            var cancel = new Button { Text = L.T("login.cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
            _ok = new Button { Text = L.T("import.ok"), AutoSize = true, Enabled = false };
            _ok.Click += (s, e) =>
            {
                Selected.AddRange(_all.Where(i => _checked.Contains(i.Login)).Select(i => i.Login));
                DialogResult = DialogResult.OK;
                Close();
            };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(_ok);
            CancelButton = cancel;

            root.Controls.Add(_info);
            root.Controls.Add(filterRow);
            root.Controls.Add(_list);
            root.Controls.Add(buttons);
            Controls.Add(root);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            DpiFix.Apply(this);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                var follows = await _helix.GetFollowsAsync(CancellationToken.None);
                if (IsDisposed) return;
                int already = follows.Count(f => _existing.Contains(f.login));
                _all = follows.Where(f => !_existing.Contains(f.login))
                              .Select(f => new Item { Login = f.login, Name = f.name })
                              .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                              .ToList();
                _info.Text = L.F("import.count", follows.Count, already);
                _ok.Enabled = true;
                Fill();
            }
            catch (Exception ex)
            {
                Log.Warn("Follows nicht geladen: " + ex.Message);
                if (!IsDisposed) _info.Text = L.F("import.error", ex.Message);
            }
        }

        void Fill()
        {
            _filling = true;
            _list.BeginUpdate();
            _list.Items.Clear();
            string f = _filter.Text.Trim();
            foreach (var it in _all)
            {
                if (f.Length > 0 && it.Login.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (it.Name ?? "").IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _list.Items.Add(it, _checked.Contains(it.Login));
            }
            _list.EndUpdate();
            _filling = false;
        }

        void SetAll(bool on)
        {
            foreach (Item it in _list.Items)
                if (on) _checked.Add(it.Login); else _checked.Remove(it.Login);
            Fill();
        }
    }
}
