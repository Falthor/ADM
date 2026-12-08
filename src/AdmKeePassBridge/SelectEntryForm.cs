using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AdmKeePassBridge
{
    /// <summary>Lets the user pick, inside KeePass, the entry ADM will use for a PSM server.</summary>
    internal sealed class SelectEntryForm : Form
    {
        private readonly List<EntryChoice> _choices;
        private readonly TextBox _search = new TextBox { Dock = DockStyle.Top };
        private readonly ListBox _list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };

        public SelectEntryForm(List<EntryChoice> choices)
        {
            _choices = choices;

            Text = Texts.T("PickTitle");
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(520, 480);
            MinimizeBox = false;
            ShowInTaskbar = false;

            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 90 };
            var cancel = new Button { Text = Texts.T("Cancel"), DialogResult = DialogResult.Cancel, Width = 90 };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 36 };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);

            Controls.Add(_list);
            Controls.Add(_search);
            Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = cancel;

            _search.TextChanged += (s, e) => Refill();
            _list.DoubleClick += (s, e) => { if (_list.SelectedItem != null) { DialogResult = DialogResult.OK; } };
            Refill();
        }

        public EntryChoice Selected => _list.SelectedItem as EntryChoice;

        private void Refill()
        {
            var filter = _search.Text.Trim();
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var choice in _choices.Where(c => filter.Length == 0 || c.Path.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) >= 0))
            {
                _list.Items.Add(choice);
            }

            if (_list.Items.Count > 0)
            {
                _list.SelectedIndex = 0;
            }

            _list.EndUpdate();
        }
    }
}
