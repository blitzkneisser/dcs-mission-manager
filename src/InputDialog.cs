// Asks for one line of text: the name of a preset, the comment of a backup.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace MissionManager
{
    class InputDialog : Form
    {
        readonly TextBox box = new TextBox();
        public string Value { get { return box.Text.Trim(); } }

        // null = cancelled. The tests put their own answer in.
        public static Func<IWin32Window, string, string, string, string, string> Ask = delegate(IWin32Window owner, string title, string text, string value, string button)
        {
            using (InputDialog d = new InputDialog(title, text, value, button)) return d.ShowDialog(owner) == DialogResult.OK ? d.Value : null;
        };

        public InputDialog(string title, string text, string value, string button)
        {
            Text = title; AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false; BackColor = Theme.Back; ForeColor = Theme.Text; Font = new Font("Segoe UI", 9.5f); ClientSize = new Size(460, 172);
            try { Icon = new Icon(typeof(InputDialog).Assembly.GetManifestResourceStream("app.ico")); } catch { }
            Label l = new Label(); l.Text = text; l.UseMnemonic = false; l.Bounds = new Rectangle(20, 16, 420, 40);
            RoundPanel p = new RoundPanel(); p.Fill = Theme.Field; p.Radius = 18; p.Bounds = new Rectangle(20, 62, 420, 38); p.Padding = new Padding(14, 10, 14, 6);
            box.BorderStyle = BorderStyle.None; box.BackColor = Theme.Field; box.ForeColor = Theme.Text; box.Dock = DockStyle.Fill; box.MaxLength = 200; box.Text = value; p.Controls.Add(box);
            RoundButton ok = new RoundButton(button, true), cancel = new RoundButton("Cancel", false);
            ok.Bounds = new Rectangle(210, 118, 120, 38); cancel.Bounds = new Rectangle(340, 118, 100, 38);
            ok.Click += delegate { DialogResult = DialogResult.OK; }; cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DialogResult = DialogResult.OK; } else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; }
            };
            Controls.AddRange(new Control[] { p, l, ok, cancel });
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); box.Focus(); box.SelectAll(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.StyleWindow(Handle); Theme.RoundCorners(Handle); }
    }
}
