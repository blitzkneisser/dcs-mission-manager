// Self-drawn controls for the dark, rounded look (plain WinForms + GDI+, builds with csc of .NET 4.x).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MissionManager
{
    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(0x1A, 0x1B, 0x1E);
        public static readonly Color Panel = Color.FromArgb(0x26, 0x28, 0x2C);
        public static readonly Color Card = Color.FromArgb(0x2E, 0x30, 0x35);
        public static readonly Color CardHover = Color.FromArgb(0x36, 0x38, 0x3E);
        public static readonly Color Field = Color.FromArgb(0x14, 0x15, 0x17);
        public static readonly Color Border = Color.FromArgb(0x3F, 0x42, 0x48);
        public static readonly Color Text = Color.FromArgb(0xE2, 0xE3, 0xE5);
        public static readonly Color Dim = Color.FromArgb(0x96, 0x99, 0x9E);
        public static readonly Color Orange = Color.FromArgb(0xF7, 0x93, 0x1E);
        public static readonly Color OrangeHot = Color.FromArgb(0xFF, 0xA9, 0x45);
        public static readonly Color OrangeDown = Color.FromArgb(0xD8, 0x7A, 0x0E);
        public static readonly Color OrangeDim = Color.FromArgb(0x5E, 0x3E, 0x18);
        public static readonly Color Good = Color.FromArgb(0x7C, 0xC4, 0x6C);
        public static readonly Color Bad = Color.FromArgb(0xFF, 0x6B, 0x5E);
        public static readonly Color Ink = Color.FromArgb(0x1A, 0x1A, 0x1A);

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref int l);
        public static void TabWidth(TextBox t, int dialogUnits) { try { int v = dialogUnits; SendMessage(t.Handle, 0xCB, (IntPtr)1, ref v); t.Invalidate(); } catch { } }

        // Dark mode, no DWM corner rounding (the form clips itself) and dark caption colour (Windows 10 20H1+ / 11; ignored elsewhere).
        public static void StyleWindow(IntPtr h)
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4);
                int round = 1; DwmSetWindowAttribute(h, 33, ref round, 4);           // DWMWA_WINDOW_CORNER_PREFERENCE = DONOTROUND (own 16 px region instead)
                int caption = Back.R | (Back.G << 8) | (Back.B << 16); DwmSetWindowAttribute(h, 35, ref caption, 4);
                int border = Border.R | (Border.G << 8) | (Border.B << 16); DwmSetWindowAttribute(h, 34, ref border, 4);
            }
            catch { }
        }

        // Standard Windows 11 rounding for normal (bordered) windows such as dialogs.
        public static void RoundCorners(IntPtr h) { try { int r = 2; DwmSetWindowAttribute(h, 33, ref r, 4); } catch { } }

        public static void DarkScrollbars(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
    }

    // Rounded panel: fills a rounded rectangle, children sit inside the padding.
    class RoundPanel : Panel
    {
        public Color Fill = Theme.Panel, Edge = Theme.Border;
        public int Radius = 12;
        public RoundPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Padding = new Padding(10);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outside = Parent != null ? Parent.BackColor : Theme.Back;
            e.Graphics.Clear(outside);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius))
            {
                using (SolidBrush b = new SolidBrush(Fill)) e.Graphics.FillPath(b, p);
                if (Edge != Color.Empty) using (Pen pen = new Pen(Edge)) e.Graphics.DrawPath(pen, p);
            }
        }
    }

    // Rounded flat button with hover / pressed / disabled states.
    class RoundButton : Control
    {
        public bool Primary;
        bool chosen; Color dot = Color.Empty;
        public bool Chosen { get { return chosen; } set { chosen = value; Invalidate(); } }   // one of several choices is active: orange frame
        public Color Dot { get { return dot; } set { dot = value; Invalidate(); } }           // coloured point before the text
        bool hover, down;
        public RoundButton(string text, bool primary)
        {
            Text = text; Primary = primary; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Font = new Font("Segoe UI", 9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { down = true; Focus(); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || k == Keys.Enter || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill, edge, fg;
            if (Primary)
            {
                fill = !Enabled ? Theme.OrangeDim : down ? Theme.OrangeDown : hover ? Theme.OrangeHot : Theme.Orange;
                edge = fill; fg = Enabled ? Theme.Ink : Theme.Dim;
            }
            else
            {
                fill = !Enabled ? Theme.Panel : down ? Theme.OrangeDim : hover ? Theme.CardHover : Theme.Card;
                edge = (hover || chosen) && Enabled ? Theme.Orange : Theme.Border; if (chosen && Enabled && !down) fill = Theme.CardHover; fg = Enabled ? Theme.Text : Theme.Dim;
            }
            using (GraphicsPath p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Height / 2f - 2))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                using (Pen pen = new Pen(edge, Focused && ShowFocusCues ? 2f : 1f)) g.DrawPath(pen, p);
            }
            Rectangle room = ClientRectangle;
            if (dot != Color.Empty) { using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, 12, Height / 2f - 5, 10, 10); room = new Rectangle(20, 0, Width - 24, Height); }
            TextRenderer.DrawText(g, Text, Font, room, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    // One mission: rounded card with title, note and an orange toggle switch on the right.
    class MissionCard : Control
    {
        public string Title = "", Desc = "", Note = "";
        string badge = "";
        public string Badge { get { return badge; } set { badge = value; Invalidate(); } }   // small label behind the title, e.g. LOCAL FILE
        public Color NoteColor = Theme.Dim;
        bool on, selected, hover, hoverSwitch, locked;
        public bool Locked { get { return locked; } set { locked = value; Invalidate(); } }   // shown dimmed, switch cannot be changed
        public event EventHandler Toggled, Picked;

        public MissionCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Height = 80; Cursor = Cursors.Hand; Font = new Font("Segoe UI Semibold", 10f);
        }
        public bool On { get { return on; } set { on = value; Invalidate(); } }
        public bool Selected { get { return selected; } set { selected = value; Invalidate(); } }

        Rectangle SwitchRect { get { return new Rectangle(Width - 62, (Height - 24) / 2, 46, 24); } }

        public void Toggle()
        {
            if (!Enabled || locked) return;
            on = !on; Invalidate();
            if (Toggled != null) Toggled(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hs = SwitchRect.Contains(e.Location);
            if (!hover || hs != hoverSwitch) { hover = true; hoverSwitch = hs; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; hoverSwitch = false; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e); Focus();
            if (Picked != null) Picked(this, EventArgs.Empty);
            if (SwitchRect.Contains(e.Location)) Toggle();
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (!SwitchRect.Contains(e.Location)) Toggle(); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) Toggle();
            else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up) { if (Parent != null) Parent.SelectNextControl(this, e.KeyCode == Keys.Down, true, false, false); }
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if (Picked != null) Picked(this, EventArgs.Empty); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), 10))
            {
                using (SolidBrush b = new SolidBrush(hover && Enabled ? Theme.CardHover : Theme.Card)) g.FillPath(b, p);
                using (Pen pen = new Pen(selected ? Theme.Orange : Theme.Border, selected ? 1.6f : 1f)) g.DrawPath(pen, p);
            }

            // toggle switch
            Rectangle s = SwitchRect;
            Color track = !Enabled || locked ? Theme.Panel : on ? (hoverSwitch ? Theme.OrangeHot : Theme.Orange) : (hoverSwitch ? Theme.Border : Theme.Field);
            using (GraphicsPath p = Theme.Round(s, s.Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(track)) g.FillPath(b, p);
                using (Pen pen = new Pen(on ? track : Theme.Border)) g.DrawPath(pen, p);
            }
            int k = s.Height - 6;
            Rectangle knob = new Rectangle(on ? s.Right - k - 3 : s.X + 3, s.Y + 3, k, k);
            using (SolidBrush b = new SolidBrush(on ? Theme.Ink : Theme.Dim)) g.FillEllipse(b, knob);
            g.SmoothingMode = SmoothingMode.None;

            int tx = 16, tw = s.X - tx - 10;
            int titleW = tw;
            if (badge.Length > 0)
                using (Font tiny = new Font("Segoe UI Semibold", 7f))
                {
                    int bw = TextRenderer.MeasureText(badge, tiny).Width + 8;
                    titleW = Math.Min(TextRenderer.MeasureText(Title, Font).Width, tw - bw - 4);
                    Rectangle br = new Rectangle(tx + titleW + 4, 12, bw, 16);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (GraphicsPath p = Theme.Round(br, 8)) using (Pen pen = new Pen(Theme.Orange)) g.DrawPath(pen, p);
                    g.SmoothingMode = SmoothingMode.None;
                    TextRenderer.DrawText(g, badge, tiny, br, Theme.Orange, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            TextRenderer.DrawText(g, Title, Font, new Rectangle(tx, 9, titleW, 22), Enabled && !locked ? Theme.Text : Theme.Dim,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using (Font small = new Font("Segoe UI", 8.5f))
            {
                TextRenderer.DrawText(g, Desc, small, new Rectangle(tx, 32, tw, 18), Enabled && !locked ? Theme.Text : Theme.Dim, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, Note, small, new Rectangle(tx, 51, tw, 18), NoteColor, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }

    // One choice (preset, campaign, backup): rounded card with title, wrapped text and an optional status line; orange frame and dot when picked.
    class PickCard : Control
    {
        public string Title = "", Desc = "", Note = "";
        bool selected, hover;
        public event EventHandler Picked;

        public PickCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand; Font = new Font("Segoe UI Semibold", 10f);
        }
        public bool Selected { get { return selected; } set { selected = value; TabStop = value; Invalidate(); } }

        void Pick() { if (Enabled && Picked != null) Picked(this, EventArgs.Empty); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Focus(); Pick(); } }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) Pick();
            else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)      // next card of the same group
            {
                int i = Parent.Controls.IndexOf(this) + (e.KeyCode == Keys.Down ? 1 : -1);
                PickCard c = i >= 0 && i < Parent.Controls.Count ? Parent.Controls[i] as PickCard : null;
                if (c != null) { c.Focus(); c.Pick(); }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), 10))
            {
                using (SolidBrush b = new SolidBrush(hover ? Theme.CardHover : Theme.Card)) g.FillPath(b, p);
                using (Pen pen = new Pen(selected ? Theme.Orange : Theme.Border, selected ? 1.6f : 1f)) g.DrawPath(pen, p);
            }
            RectangleF ring = new RectangleF(Width - 32, 12, 16, 16);
            using (SolidBrush b = new SolidBrush(selected ? Theme.Orange : Theme.Field)) g.FillEllipse(b, ring);
            using (Pen pen = new Pen(selected ? Theme.Orange : Theme.Border)) g.DrawEllipse(pen, ring);
            if (selected) using (SolidBrush b = new SolidBrush(Theme.Ink)) g.FillEllipse(b, ring.X + 5, ring.Y + 5, 6, 6);
            g.SmoothingMode = SmoothingMode.None;
            int tw = Width - 32, noteH = Note.Length > 0 ? 20 : 0;
            TextRenderer.DrawText(g, Title, Font, new Rectangle(14, 9, tw - 24, 22), Theme.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using (Font small = new Font("Segoe UI", 8.5f))
            {
                TextRenderer.DrawText(g, Desc, small, new Rectangle(14, 32, tw, Height - 40 - noteH), Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (noteH > 0) TextRenderer.DrawText(g, Note, small, new Rectangle(14, Height - 27, tw, 18), Theme.Dim, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }

    // Scrolling list of cards: cards are as wide as the list, also when the scroll bar appears.
    class CardList : FlowLayoutPanel
    {
        public CardList() { Dock = DockStyle.Fill; FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoScroll = true; BackColor = Theme.Panel; }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkScrollbars(this); }
        protected override void OnResize(EventArgs e) { Fit(); base.OnResize(e); }
        public void Fit()
        {
            int high = 0; foreach (Control c in Controls) high += c.Height + c.Margin.Vertical;
            int w = Width - 2 - (high > Height ? SystemInformation.VerticalScrollBarWidth : 0);
            foreach (Control c in Controls) c.Width = Math.Max(120, w);
        }
    }

    // Tabs below the title bar; the picked one is orange and underlined.
    class TabStrip : Control
    {
        public readonly List<string> Names = new List<string>();
        int picked, hover = -1;
        public event EventHandler Changed;
        public TabStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Font = new Font("Segoe UI Semibold", 10.5f); BackColor = Theme.Back;
        }
        public string Picked { get { return picked < Names.Count ? Names[picked] : ""; } }
        public void Pick(string name)
        {
            int i = Names.IndexOf(name); if (i < 0) return;
            picked = i; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty);
        }
        // shows other tabs; the picked one stays when it is still there
        public void Set(params string[] names)
        {
            string now = Picked; Names.Clear(); Names.AddRange(names); picked = Math.Max(0, Names.IndexOf(now)); Invalidate();
        }
        Rectangle Tab(int i)
        {
            int x = 0; for (int k = 0; k < i; k++) x += Wide(k);
            return new Rectangle(x, 0, Wide(i), Height);
        }
        int Wide(int i) { return TextRenderer.MeasureText(Names[i], Font).Width + 28; }
        int At(Point p) { for (int i = 0; i < Names.Count; i++) if (Tab(i).Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = At(e.Location); if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); int i = At(e.Location); if (i >= 0 && i != picked) Pick(Names[i]); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); int i = picked + (e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Left ? -1 : 0);
            if (i != picked && i >= 0 && i < Names.Count) Pick(Names[i]);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor);
            using (Pen line = new Pen(Theme.Border)) g.DrawLine(line, 0, Height - 1, Width, Height - 1);
            for (int i = 0; i < Names.Count; i++)
            {
                Rectangle t = Tab(i);
                TextRenderer.DrawText(g, Names[i], Font, t, i == picked ? Theme.Orange : i == hover ? Theme.Text : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                if (i == picked) using (SolidBrush b = new SolidBrush(Theme.Orange)) g.FillRectangle(b, t.X + 8, Height - 3, t.Width - 16, 3);
            }
        }
    }

    // Status line at the bottom of a tab: a message and, if something can be done about it, a button.
    class StatusLine : RoundPanel
    {
        readonly Label text = new Label();
        public readonly RoundButton Button = new RoundButton("", true);
        Action action;
        public StatusLine()
        {
            text.TextAlign = ContentAlignment.MiddleLeft; text.BackColor = Theme.Panel; text.UseMnemonic = false; text.Font = new Font("Segoe UI", 9.5f);
            Button.Font = new Font("Segoe UI", 9f, FontStyle.Bold); Button.BackColor = Theme.Panel; Button.Visible = false;
            Button.Click += delegate { if (action != null) action(); };
            Controls.Add(Button); Controls.Add(text);
        }
        public string Message { get { return text.Text; } }
        public void Show(string message, Color color) { Show(message, color, null, null); }
        public void Show(string message, Color color, string button, Action click)
        {
            text.Text = message; text.ForeColor = color; action = click; Button.Visible = button != null; Button.Text = button ?? "";
            Edge = button != null ? Theme.Orange : color == Theme.Bad || color == Theme.Orange ? color : Theme.Border; PerformLayout(); Invalidate(); Button.Invalidate();
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e); if (text == null) return;
            Button.SetBounds(Width - 124, (Height - 30) / 2, 112, 30);
            text.SetBounds(16, 5, Width - 32 - (Button.Text != "" ? 116 : 0), Height - 10);
        }
    }

    // Small switch with a label, e.g. "Check for updates on start".
    class MiniToggle : Control
    {
        bool on, hover;
        public event EventHandler Changed;
        public MiniToggle(string text)
        {
            Text = text; Cursor = Cursors.Hand; Font = new Font("Segoe UI", 8.5f);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(TextRenderer.MeasureText(text, Font).Width + 40, 20);
        }
        public bool On { get { return on; } set { on = value; Invalidate(); } }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); on = !on; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle s = new Rectangle(1, (Height - 14) / 2, 26, 14);
            using (GraphicsPath p = Theme.Round(s, 7))
            {
                using (SolidBrush b = new SolidBrush(on ? (hover ? Theme.OrangeHot : Theme.Orange) : Theme.Field)) g.FillPath(b, p);
                using (Pen pen = new Pen(on ? Theme.Orange : (hover ? Theme.Orange : Theme.Border))) g.DrawPath(pen, p);
            }
            int k = 10; Rectangle knob = new Rectangle(on ? s.Right - k - 2 : s.X + 2, s.Y + 2, k, k);
            using (SolidBrush b = new SolidBrush(on ? Theme.Ink : Theme.Dim)) g.FillEllipse(b, knob);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, Text, Font, new Point(s.Right + 6, (Height - Font.Height) / 2), hover ? Theme.Text : Theme.Dim);
        }
    }

    // Minimize / close button of the own title bar.
    class CaptionButton : Control
    {
        readonly bool close; bool hover, down;
        public CaptionButton(bool isClose)
        {
            close = isClose; Size = new Size(34, 28); Cursor = Cursors.Hand; BackColor = Theme.Panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            if (hover)
            {
                Color c = close ? (down ? Color.FromArgb(0xB0, 0x20, 0x20) : Color.FromArgb(0xD9, 0x3A, 0x30)) : (down ? Theme.OrangeDim : Theme.CardHover);
                using (GraphicsPath p = Theme.Round(new RectangleF(1, 1, Width - 2, Height - 2), 7)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
            }
            Color fg = hover ? Color.White : Theme.Dim;
            float cx = Width / 2f, cy = Height / 2f;
            using (Pen pen = new Pen(fg, 1.6f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                if (close) { g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5); g.DrawLine(pen, cx + 5, cy - 5, cx - 5, cy + 5); }
                else g.DrawLine(pen, cx - 6, cy, cx + 6, cy);
            }
        }
    }

    // Header strip = own title bar: icon, title in orange, subtitle, thin orange line below; drag moves the window.
    class Header : Control
    {
        public string Sub = "";
        public int Radius = 16;
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        public Header() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true); Height = 74; BackColor = Theme.Panel; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Form f = FindForm();
            if (e.Button == MouseButtons.Left && f != null) { ReleaseCapture(); SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } // WM_NCLBUTTONDOWN, HTCAPTION
        }

        // Let the window's resize border through at the top, left and right edge.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84)
            {
                Point p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
                if (p.Y < 6 || p.X < 6 || p.X > Width - 6) { m.Result = (IntPtr)(-1); return; } // HTTRANSPARENT
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = new GraphicsPath())
            {
                float d = Radius * 2;
                p.AddArc(0, 0, d, d, 180, 90); p.AddArc(Width - d - 1, 0, d, d, 270, 90);
                p.AddLine(Width - 1, Height, 0, Height); p.CloseFigure();
                using (SolidBrush b = new SolidBrush(BackColor)) g.FillPath(b, p);
            }
            g.SmoothingMode = SmoothingMode.None;
            Icon ico = FindForm() != null ? FindForm().Icon : null;
            int x = 18;
            if (ico != null) using (Icon i = new Icon(ico, 40, 40)) { g.DrawIcon(i, new Rectangle(20, 16, 40, 40)); x = 70; }
            using (Font f = new Font("Segoe UI Semibold", 15f))
                TextRenderer.DrawText(g, "MISSION MANAGER", f, new Point(x - 2, 12), Theme.Orange);
            using (Font f = new Font("Segoe UI", 9f))
                TextRenderer.DrawText(g, Sub, f, new Point(x, 42), Theme.Dim);
            using (SolidBrush b = new SolidBrush(Theme.Orange)) g.FillRectangle(b, 0, Height - 2, Width, 2);
        }
    }
}
