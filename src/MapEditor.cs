// The map of a campaign: ground picture with all places in the colour of their owner, roads, and attack forces under way.
// It only draws and says which place was clicked; what a click does is decided in CampaignPage.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MissionManager
{
    class MapEditor : Control
    {
        public static readonly Color Blue = Color.FromArgb(24, 82, 205), Red = Color.FromArgb(190, 28, 34), Neutral = Color.FromArgb(84, 84, 84);
        static readonly Color Front = Color.FromArgb(214, 110, 0);

        Campaign campaign; Situation situation; Image ground; Bitmap scaled;
        string hover = "";
        public event Action<string> PlaceClicked, PlaceHover;     // name of the place; "" = none

        public MapEditor()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Theme.Panel;
        }

        public static Color ColorOf(string side) { return side == "blue" ? Blue : side == "red" ? Red : Neutral; }

        public void Show(Campaign c, Image picture, Situation s)
        {
            if (picture != ground) Drop();
            campaign = c; ground = picture; situation = s; Invalidate();
        }

        void Drop() { if (scaled != null) { scaled.Dispose(); scaled = null; } }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Drop(); }
        protected override void Dispose(bool disposing) { if (disposing) Drop(); base.Dispose(disposing); }

        // ---- geometry

        Rectangle Picture
        {
            get
            {
                if (ground == null) return Rectangle.Empty;
                float f = Math.Min(Width / (float)ground.Width, Height / (float)ground.Height);
                int w = Math.Max(1, (int)(ground.Width * f)), h = Math.Max(1, (int)(ground.Height * f));
                return new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
            }
        }

        bool Outside(Place p) { return p.X > campaign.North || p.X < campaign.South || p.Z < campaign.West || p.Z > campaign.East; }

        // a place outside the picture (a home base far behind the front) sits at its edge
        public PointF At(Place p)
        {
            Rectangle r = Picture;
            double x = r.X + (p.Z - campaign.West) / (campaign.East - campaign.West) * r.Width, y = r.Y + (campaign.North - p.X) / (campaign.North - campaign.South) * r.Height;
            return new PointF((float)Math.Max(r.X + 24, Math.Min(r.Right - 24, x)), (float)Math.Max(r.Y + 24, Math.Min(r.Bottom - 24, y)));
        }

        string Under(Point m)
        {
            if (campaign == null || ground == null) return "";
            string best = ""; double near = 17 * 17;
            foreach (Place p in campaign.Places) { PointF a = At(p); double d = (a.X - m.X) * (a.X - m.X) + (a.Y - m.Y) * (a.Y - m.Y); if (d < near) { near = d; best = p.Name; } }
            return best;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); string h = Under(e.Location); if (h == hover) return;
            hover = h; Cursor = h != "" ? Cursors.Hand : Cursors.Default; Invalidate(); if (PlaceHover != null) PlaceHover(h);
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover == "") return; hover = ""; Invalidate(); if (PlaceHover != null) PlaceHover(""); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); string p = Under(e.Location);
            if (e.Button == MouseButtons.Left && p != "" && PlaceClicked != null) PlaceClicked(p);
        }

        // ---- drawing

        static PointF[] Star(PointF c, float big, float small)
        {
            PointF[] p = new PointF[10];
            for (int i = 0; i < 10; i++) { double r = i % 2 == 0 ? big : small, a = i * Math.PI / 5; p[i] = new PointF((float)(c.X + r * Math.Sin(a)), (float)(c.Y - r * Math.Cos(a))); }
            return p;
        }

        static void Fill(Graphics g, Color c, PointF p, string kind, bool home, float s)
        {
            using (SolidBrush b = new SolidBrush(c)) using (Pen edge = new Pen(Color.White, 1.5f))
            {
                if (home) { PointF[] star = Star(p, 15 * s, 6.5f * s); g.FillPolygon(b, star); g.DrawPolygon(edge, star); return; }
                float r = (kind == "airfield" ? 10 : 7.5f) * s; RectangleF q = new RectangleF(p.X - r, p.Y - r, 2 * r, 2 * r);
                if (kind == "depot" || kind == "objective") { g.FillRectangle(b, q); g.DrawRectangle(edge, q.X, q.Y, q.Width, q.Height); }
                else { g.FillEllipse(b, q); g.DrawEllipse(edge, q); }
                if (kind == "airfield") using (Pen run = new Pen(Color.White, 2.6f)) g.DrawLine(run, p.X - 5 * s, p.Y + 3.5f * s, p.X + 5 * s, p.Y - 3.5f * s);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor);
            if (campaign == null || ground == null || situation == null || Width < 50 || Height < 50) return;
            Rectangle r = Picture;
            if (scaled == null)      // once per size, the picture is large
            {
                scaled = new Bitmap(r.Width, r.Height);
                using (Graphics q = Graphics.FromImage(scaled)) { q.InterpolationMode = InterpolationMode.HighQualityBicubic; q.PixelOffsetMode = PixelOffsetMode.HighQuality; q.DrawImage(ground, 0, 0, r.Width, r.Height); }
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (TextureBrush b = new TextureBrush(scaled)) using (GraphicsPath p = Theme.Round(new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), 8)) { b.TranslateTransform(r.X, r.Y); g.FillPath(b, p); }

            // roads: orange where two places of different owners meet; dashed = no road (helicopters, or connected behind the front)
            using (Pen road = new Pen(Color.FromArgb(120, 124, 128), 2f)) using (Pen hot = new Pen(Front, 4f)) using (Pen other = new Pen(Color.FromArgb(120, 124, 128), 1.6f))
            {
                other.DashStyle = DashStyle.Dash;
                foreach (string[] l in campaign.OtherLinks) g.DrawLine(other, At(campaign.Find(l[0])), At(campaign.Find(l[1])));
                foreach (string[] l in campaign.Links) g.DrawLine(situation.Owner[l[0]] == situation.Owner[l[1]] ? road : hot, At(campaign.Find(l[0])), At(campaign.Find(l[1])));
            }
            // attack forces that set out with the campaign
            foreach (string c in situation.ValidConvoys())
            {
                string[] p = c.Split('|'); PointF a = At(campaign.Find(p[3])), b = At(campaign.Find(p[4]));
                using (Pen arrow = new Pen(ColorOf(p[1]), 5f)) using (AdjustableArrowCap cap = new AdjustableArrowCap(3, 3)) { arrow.CustomEndCap = cap; g.DrawLine(arrow, a.X + (b.X - a.X) * .3f, a.Y + (b.Y - a.Y) * .3f, a.X + (b.X - a.X) * .68f, a.Y + (b.Y - a.Y) * .68f); }
            }
            List<RectangleF> taken = new List<RectangleF>(); float size = Math.Max(.75f, Math.Min(1f, r.Height / 480f));     // smaller symbols and names on a small map
            foreach (Place p in campaign.Places)
            {
                PointF a = At(p); string o = situation.Owner[p.Name];
                if (p.Name == hover) using (Pen ring = new Pen(Front, 3f)) g.DrawEllipse(ring, a.X - 18 * size, a.Y - 18 * size, 36 * size, 36 * size);
                else if (o == "neutral") using (Pen ring = new Pen(Neutral, 2f)) g.DrawEllipse(ring, a.X - 14 * size, a.Y - 14 * size, 28 * size, 28 * size);
                Fill(g, ColorOf(o), a, p.Kind, p.Home, size); taken.Add(new RectangleF(a.X - 11 * size, a.Y - 11 * size, 22 * size, 22 * size));
            }
            using (Font f = new Font("Segoe UI Semibold", 9f * Math.Max(.84f, size))) Labels(g, f, taken, r, size);
        }

        static float Covered(RectangleF t, RectangleF by) { RectangleF x = RectangleF.Intersect(t, by); return x.IsEmpty ? 0 : x.Width * x.Height / (t.Width * t.Height); }

        static PointF Nearest(RectangleF t, PointF p) { return new PointF(Math.Max(t.X, Math.Min(t.Right, p.X)), Math.Max(t.Y, Math.Min(t.Bottom, p.Y))); }
        static float Away(RectangleF t, PointF p) { PointF n = Nearest(t, p); return (float)Math.Sqrt((n.X - p.X) * (n.X - p.X) + (n.Y - p.Y) * (n.Y - p.Y)); }

        // names beside the symbols: the first spot with the least overlap; the later rounds know all other names. A name that finds
        // no free spot on a small map is left out until the mouse is on its place.
        void Labels(Graphics g, Font f, List<RectangleF> symbols, Rectangle r, float size)
        {
            Dictionary<string, RectangleF> put = new Dictionary<string, RectangleF>(); Dictionary<string, string> text = new Dictionary<string, string>();
            foreach (Place p in campaign.Places)
                text[p.Name] = !Outside(p) ? p.Name : p.Name + (p.X > campaign.North ? ", " + Math.Round((p.X - campaign.North) / 1000) + " km north" : "");
            List<PointF> roads = new List<PointF>();
            foreach (string[] l in campaign.Links) { PointF a = At(campaign.Find(l[0])), b = At(campaign.Find(l[1])); for (int i = 1; i < 20; i++) roads.Add(new PointF(a.X + (b.X - a.X) * i / 20, a.Y + (b.Y - a.Y) * i / 20)); }
            for (int round = 0; round < 3; round++)
                foreach (Place p in campaign.Places)
                {
                    PointF a = At(p); SizeF s = g.MeasureString(text[p.Name], f); float w = s.Width, h = s.Height - 2, best = float.MaxValue; RectangleF spot = RectangleF.Empty;
                    float o = (p.Home ? 16 : 13) * size;
                    List<PointF> spots = new List<PointF>();
                    foreach (float far in new float[] { 0, 9, 18 })     // further away only if there is no room close by
                        spots.AddRange(new PointF[] { new PointF(a.X + o + far, a.Y - h / 2), new PointF(a.X - o - far - w, a.Y - h / 2), new PointF(a.X + o - 4 + far, a.Y - h - 4 - far / 2), new PointF(a.X + o - 4 + far, a.Y + 4 + far / 2),
                                                      new PointF(a.X - o - far - w + 4, a.Y - h - 4 - far / 2), new PointF(a.X - o - far - w + 4, a.Y + 4 + far / 2), new PointF(a.X - w / 2, a.Y + o + far / 2), new PointF(a.X - w / 2, a.Y - o - h - far / 2) });
                    for (int i = 0; i < spots.Count; i++)
                    {
                        RectangleF t = new RectangleF(spots[i].X, spots[i].Y, w, h); float hit = i / 8 * .3f, own = Away(t, a);
                        foreach (RectangleF x in symbols) if (x.IntersectsWith(t)) hit += .4f + 4 * Covered(t, x);
                        // nearer to another place than to its own: reads as the name of that one
                        foreach (Place q in campaign.Places) if (q != p) { float d = Away(t, At(q)); if (d < own + 4) hit += .25f + (d < own ? .25f : 0); }
                        foreach (KeyValuePair<string, RectangleF> x in put) if (x.Key != p.Name && x.Value.IntersectsWith(t)) hit += .6f + 6 * Covered(t, x.Value);
                        foreach (PointF x in roads) if (t.Contains(x)) hit += .03f;
                        if (t.X < r.X + 2 || t.Right > r.Right - 2 || t.Y < r.Y + 2 || t.Bottom > r.Bottom - 2) hit += 9;
                        if (hit < best) { best = hit; spot = t; }
                    }
                    put[p.Name] = spot;
                }
            HashSet<string> left = new HashSet<string>();
            foreach (Place p in campaign.Places)
                foreach (Place q in campaign.Places)
                    if (p != q && !p.Home && p.Name != hover && !left.Contains(q.Name) && Covered(put[p.Name], put[q.Name]) > .15f) left.Add(p.Name);
            // a thin line to a name that stands away from its place, below all names
            foreach (Place p in campaign.Places)
            {
                RectangleF t = RectangleF.Inflate(put[p.Name], -3, -2); PointF a = At(p), n = Nearest(t, a); float d = Away(t, a), from = (p.Home ? 13 : 10) * size;
                if (left.Contains(p.Name) || d < 19 * size) continue;
                PointF start = new PointF(a.X + (n.X - a.X) * from / d, a.Y + (n.Y - a.Y) * from / d);
                using (Pen under = new Pen(Color.FromArgb(235, 255, 255, 255), 3.5f)) using (Pen line = new Pen(ColorOf(situation.Owner[p.Name]), 1.5f)) { g.DrawLine(under, start, n); g.DrawLine(line, start, n); }
            }
            foreach (Place p in campaign.Places)
                if (!left.Contains(p.Name)) using (GraphicsPath path = new GraphicsPath()) using (Pen halo = new Pen(Color.FromArgb(235, 255, 255, 255), 3.5f)) using (SolidBrush b = new SolidBrush(ColorOf(situation.Owner[p.Name])))
                {
                    path.AddString(text[p.Name], f.FontFamily, (int)f.Style, f.SizeInPoints * g.DpiY / 72f, put[p.Name].Location, StringFormat.GenericDefault);
                    halo.LineJoin = LineJoin.Round; g.DrawPath(halo, path); g.FillPath(b, path);
                }
        }
    }
}
