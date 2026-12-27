// Tab "Campaigns": pick a mission and its version, load a preset, change it on the map if wanted, start it.
// Only possible situations can be made here; the rule and all file work are in Campaigns.cs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MissionManager
{
    class CampaignPage : Panel
    {
        const int LeftX = 14, LeftW = 306;
        readonly MainForm app;
        readonly Label missionLabel = MainForm.MakeLabel("MISSION", Theme.Orange, true), versionLabel = MainForm.MakeLabel("VERSION", Theme.Orange, true),
            startLabel = MainForm.MakeLabel("START", Theme.Orange, true), mapLabel = MainForm.MakeLabel("CLICK A PLACE TO GIVE IT TO", Theme.Orange, true);
        readonly Panel missionBox = new Panel(), versionBox = new Panel();
        readonly Label about = new Label(), running = new Label(), hint = new Label(), fogText = new Label(),
            fogLabel = MainForm.MakeLabel("ENEMIES ON THE F10 MAP", Theme.Orange, true);
        readonly MiniToggle fog = new MiniToggle("DCS Fog of War instead of the marks");
        readonly RoundPanel listPanel = new RoundPanel(), mapPanel = new RoundPanel();
        readonly CardList list = new CardList();
        readonly RoundButton saveBtn = new RoundButton("Save preset...", false), deleteBtn = new RoundButton("Delete", false),
            undoBtn = new RoundButton("Undo", false), clearBtn = new RoundButton("Clear", false), startBtn = new RoundButton("Start campaign", true);
        readonly RoundButton[] brushes = new RoundButton[3];
        static readonly string[] Side = { "blue", "neutral", "red" };
        readonly MapEditor map = new MapEditor();
        readonly StatusLine status = new StatusLine();
        readonly Dictionary<string, Image> grounds = new Dictionary<string, Image>();

        // one step of the editor: what is on the map and which preset it came from
        class Step { public Situation Now; public Preset From; public bool Edited; }
        readonly Stack<Step> undo = new Stack<Step>();
        Step step = new Step();

        List<Campaign> campaigns = new List<Campaign>();                                  // with something installed or saved
        readonly Dictionary<string, List<CampaignVersion>> versions = new Dictionary<string, List<CampaignVersion>>();
        List<Preset> presets = new List<Preset>();
        Campaign campaign; CampaignVersion version; string brush = "blue", result, problem; bool confirm; bool? fogNow;

        public CampaignPage(MainForm app)
        {
            this.app = app; BackColor = Theme.Back; ForeColor = Theme.Text;
            running.ForeColor = Theme.Dim; running.Font = new Font("Segoe UI", 8.5f); running.UseMnemonic = false;
            foreach (Label l in new Label[] { about, fogText }) { l.ForeColor = Theme.Dim; l.Font = new Font("Segoe UI", 8.5f); l.UseMnemonic = false; }
            about.ForeColor = Theme.Text; fog.BackColor = Theme.Back; fog.Changed += delegate { SwitchFog(); };
            hint.ForeColor = Theme.Dim; hint.Font = new Font("Segoe UI", 8.5f); hint.TextAlign = ContentAlignment.MiddleRight; hint.UseMnemonic = false; hint.AutoEllipsis = true;
            listPanel.Padding = new Padding(8); listPanel.Controls.Add(list);
            mapPanel.Padding = new Padding(10); map.Dock = DockStyle.Fill; mapPanel.Controls.Add(map);
            for (int i = 0; i < 3; i++)
            {
                string side = Side[i]; RoundButton b = brushes[i] = new RoundButton("", false); b.Font = new Font("Segoe UI", 9f); b.Dot = MapEditor.ColorOf(side);
                b.Click += delegate { brush = side; ShowBrush(); }; Controls.Add(b);
            }
            foreach (RoundButton b in new RoundButton[] { saveBtn, deleteBtn, undoBtn, clearBtn }) b.Font = new Font("Segoe UI", 9f);
            startBtn.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            map.PlaceClicked += GivePlace; map.PlaceHover += ShowHint;
            saveBtn.Click += delegate { SavePreset(); }; deleteBtn.Click += delegate { DeletePreset(); };
            undoBtn.Click += delegate { Undo(); }; clearBtn.Click += delegate { ClearMap(); }; startBtn.Click += delegate { StartClicked(); };
            Controls.AddRange(new Control[] { missionLabel, versionLabel, startLabel, mapLabel, missionBox, versionBox, about, running, fogLabel, fog, fogText, hint, listPanel, mapPanel, saveBtn, deleteBtn, undoBtn, clearBtn, status, startBtn });
        }

        // ---- data

        // Looks for missions and savegames again; keeps the choice and the map. Returns false when there is nothing to show.
        public bool Reload()
        {
            List<string> missions = Campaign.MissionFiles(app.MissionsDir); string file = campaign != null ? campaign.File : "", key = version != null ? version.Key : "";
            campaigns = new List<Campaign>(); versions.Clear();
            foreach (Campaign c in Campaign.All()) { List<CampaignVersion> v = c.Installed(app.SavedDir, missions); if (v.Count > 0) { campaigns.Add(c); versions[c.File] = v; } }
            if (campaigns.Count == 0) { campaign = null; return false; }
            Campaign same = campaigns.Find(delegate(Campaign c) { return c.File == file; });
            if (same == null) Newest(); else { campaign = same; version = versions[file].Find(delegate(CampaignVersion v) { return v.Key == key; }) ?? versions[file][0]; }
            if (step.Now == null || same == null) Load(campaign.Fixed[campaign.Fixed.Count > 1 ? 1 : 0]);      // three starts: the balanced one
            Fill(); return true;
        }

        // the campaign played last is the likely one
        void Newest()
        {
            DateTime best = DateTime.MinValue; campaign = campaigns[0]; version = versions[campaign.File][0];
            foreach (Campaign c in campaigns) foreach (CampaignVersion v in versions[c.File])
            { string p = Save(c, v); if (p != null && File.GetLastWriteTime(p) > best) { best = File.GetLastWriteTime(p); campaign = c; version = v; } }
        }

        string Save(Campaign c, CampaignVersion v) { return c.Running(app.SavedDir, v); }

        void Load(Preset p)
        {
            Step s = new Step(); s.From = p; s.Now = p.Situation.Copy(); undo.Clear(); step = s;
        }

        // ---- show

        void Fill()
        {
            Chips(missionBox, campaigns.Count, delegate(int i) { return campaigns[i].Name; }, delegate(int i) { return campaigns[i] == campaign; },
                delegate(int i) { if (campaigns[i] == campaign) return; campaign = campaigns[i]; version = versions[campaign.File][0]; Load(campaign.Fixed[campaign.Fixed.Count > 1 ? 1 : 0]); });
            List<CampaignVersion> l = versions[campaign.File];
            Chips(versionBox, l.Count, delegate(int i) { return "_" + l[i].Key; }, delegate(int i) { return l[i] == version; }, delegate(int i) { version = l[i]; });

            about.Text = version.Text; string save = Save(campaign, version), t = (version.Mission == null ? "Mission file not found" : version.Number != null ? "Mission v" + version.Number : "Mission of unknown version") + "\n";
            fogNow = version.Mission != null && version.Number != null && version.Number >= campaign.Fog ? Campaign.FogOfWar(version.Mission) : null;
            Situation now = null; try { if (save != null) now = campaign.Read(File.ReadAllText(save)); } catch (IOException) { }
            running.Text = t + (save == null ? "No campaign yet" : "Saved " + File.GetLastWriteTime(save).ToString("yyyy-MM-dd HH:mm") + (now != null ? "  ·  " + campaign.Summary(now) : ""));

            presets = campaign.Presets(app.PresetsDir);
            if (step.From != null && step.From.Own) step.From = presets.Find(delegate(Preset p) { return p.File == step.From.File; });
            list.SuspendLayout(); while (list.Controls.Count > 0) list.Controls[0].Dispose();
            foreach (Preset p in presets)
            {
                Preset q = p; PickCard c = new PickCard(); c.Title = p.Title; c.Desc = p.Text; c.Note = p.Own ? "Own preset" : ""; c.Height = p.Own ? 78 : 92; c.Margin = new Padding(0, 0, 0, 6); c.BackColor = Theme.Panel;
                c.Selected = step.From != null && step.From.Title == p.Title; c.TabStop = c.Selected;
                c.Picked += delegate { BeginInvoke((Action)delegate { PickPreset(q); }); }; list.Controls.Add(c);
            }
            list.Fit(); list.ResumeLayout();
            for (int i = 0; i < 3; i++) brushes[i].Text = Side[i] == "neutral" ? "Neutral" : campaign.Side(Side[i]);
            ShowBrush(); Arrange(); ShowMap();
        }

        void Chips(Panel box, int n, Func<int, string> name, Predicate<int> chosen, Action<int> choose)
        {
            while (box.Controls.Count > 0) box.Controls[0].Dispose();
            for (int i = 0; i < n; i++)
            {
                int k = i, w = (LeftW - 6 * (n - 1)) / n; RoundButton b = new RoundButton(name(i), false); b.Font = new Font("Segoe UI", 9f); b.Chosen = chosen(i); b.Bounds = new Rectangle(i * (w + 6), 0, w, 32);
                b.Click += delegate { BeginInvoke((Action)delegate { choose(k); Reset(); Fill(); }); }; box.Controls.Add(b);
            }
        }

        void ShowBrush() { for (int i = 0; i < 3; i++) brushes[i].Chosen = Side[i] == brush; }

        void ShowMap()
        {
            Image g;
            if (!grounds.TryGetValue(campaign.File, out g))
            {
                try { using (Stream s = GetType().Assembly.GetManifestResourceStream(campaign.File + ".jpg")) using (Image i = Image.FromStream(s)) g = new Bitmap(i); } catch (Exception e) { Log.Write("map picture: " + e.Message); }
                grounds[campaign.File] = g;
            }
            map.Show(campaign, g, step.Now); ShowHint(""); ShowState();
        }

        void ShowHint(string place)
        {
            Place p = place != "" ? campaign.Find(place) : null;
            hint.Text = p == null ? campaign.Summary(step.Now) : p.Name + ": " + campaign.Side(step.Now.Owner[p.Name]) + (p.Home ? ", home base" : ", " + Kind(p.Kind));
        }
        static string Kind(string k) { return k == "farp" ? "FARP" : k == "contested" ? "town" : k; }

        void Reset() { result = problem = null; confirm = false; }

        void ShowFog()
        {
            fog.On = fogNow == true; fog.Enabled = fogNow != null && !app.DcsRunning;
            fogText.Text = fogNow == null ? (version.Mission != null && version.Number != null && version.Number < campaign.Fog ? "The mission needs v" + campaign.Fog + " or newer to switch this." : "Cannot be switched in this mission file.")
                : fogNow == true ? "On: DCS shows on the map what your side detects. The marks of the mission are off."
                : "Off: the mission marks enemy ground groups your side sees and aircraft on your radar.";
        }

        // Changes the mission file at once; a running campaign goes on.
        void SwitchFog()
        {
            bool on = fog.On; Reset();
            try { Campaign.SetFogOfWar(version.Mission, on); Log.Write("Fog of War " + (on ? "on: " : "off: ") + Path.GetFileName(version.Mission)); }
            catch (ApplyException e) { problem = e.Message; }
            catch (Exception e) { problem = "The mission file could not be changed: " + e.Message; }
            fogNow = Campaign.FogOfWar(version.Mission); ShowState();
            if (problem == null) status.Show("✓  _" + version.Key + " now uses " + (on ? "the Fog of War of DCS" : "the marks of the mission") + ". Your campaign goes on.", Theme.Good);
        }

        void ShowState()
        {
            ShowFog(); bool dcs = app.DcsRunning, possible = campaign.Possible(step.Now); BlockState b = app.StateOf4S(); string save = Save(campaign, version);
            undoBtn.Enabled = undo.Count > 0; saveBtn.Enabled = possible; deleteBtn.Enabled = step.From != null && step.From.Own && !step.Edited;
            startBtn.Enabled = possible && !dcs && result == null && b == BlockState.Installed; startBtn.Text = confirm ? "Replace and start" : "Start campaign";
            Version needs = new Version(campaign.Needs);
            if (dcs) status.Show("DCS is running. Close it first, or it would overwrite the new campaign.", Theme.Bad);
            else if (problem != null) status.Show(problem, Theme.Orange);
            else if (result != null) status.Show("✓  " + result, Theme.Good);
            else if (b != BlockState.Missing && File.Exists(campaign.OldPath(app.SavedDir, version.Key)))       // the move also updates an older block
            { startBtn.Enabled = false; status.Show("The savegame of this version is still in the old folder. It has to move first.", Theme.Orange, "Move...", app.MoveSaves); }
            else if (b != BlockState.Missing && campaign.ToRename(app.SavedDir, new string[] { version.Mission ?? "" }, true) != null)
            { startBtn.Enabled = false; status.Show("_" + version.Key + " was called _" + version.Former + " before. Its savegames get the new name first, the campaign goes on.", Theme.Orange, app.OldSaveButton, app.MoveSaves); }
            else if (b != BlockState.Installed)
                status.Show(b == BlockState.Missing ? "The block 4S_save is not in MissionScripting.lua, so the mission could not load the campaign." : "MissionScripting.lua has an older version of the block 4S_save. Apply the new one first.",
                    Theme.Orange, "Persistence", delegate { app.ShowTab("Persistence"); });
            else if (!possible) status.Show("This preset does not fit the places of this version.", Theme.Bad);
            else if (version.Number != null && version.Number < needs) { startBtn.Enabled = false; status.Show("v" + version.Number + " of the mission is installed. These starts need v" + needs + " or newer.", Theme.Orange); }
            else if (confirm) status.Show("Replace the running _" + version.Key + " campaign? Click again to confirm. It is backed up first.", Theme.Orange);
            else status.Show(What() + (save != null ? " The running campaign is backed up, then replaced." : " There is no campaign in this version yet."), Theme.Text);
            startBtn.Invalidate();
        }

        string What() { return "\"" + step.Now.Title + "\": " + campaign.Summary(step.Now) + "."; }

        public void DcsChanged() { confirm = false; if (campaign != null) ShowState(); }

        // ---- edit

        void PickPreset(Preset p) { Reset(); Load(p); Fill(); }

        void Change(Situation s, Preset from, bool edited)
        {
            undo.Push(step); Step n = new Step(); n.Now = s; n.From = from; n.Edited = edited; step = n; Reset(); ShowCards(); ShowMap();
        }
        void ShowCards() { for (int i = 0; i < presets.Count && i < list.Controls.Count; i++) ((PickCard)list.Controls[i]).Selected = step.From != null && step.From.Title == presets[i].Title; }

        void GivePlace(string place)
        {
            string why; Situation s = campaign.Give(step.Now, place, brush, out why); Reset();
            if (s == null) { problem = why; ShowState(); return; }
            List<string> also = new List<string>();
            foreach (Place p in campaign.Places) if (p.Name != place && s.Owner[p.Name] != step.Now.Owner[p.Name]) also.Add(p.Name + " (" + campaign.Side(s.Owner[p.Name]) + ")");
            string from = step.From != null ? step.From.Title : null; s.Title = from != null ? from + " (changed)" : "Own situation";
            Change(s, step.From, true);
            if (also.Count > 0) status.Show("Changed with it, so that everything stays connected: " + string.Join(", ", also.ToArray()) + ".", Theme.Orange);
        }

        void ClearMap() { Change(campaign.Empty(), null, true); }
        void Undo() { if (undo.Count == 0) return; step = undo.Pop(); Reset(); ShowCards(); ShowMap(); }

        // ---- presets

        void SavePreset()
        {
            string old = step.From != null && step.From.Own ? step.From.Title : "", name = InputDialog.Ask(app, "Save preset", "Name of the preset for " + campaign.Name + ":", old, "Save");
            if (name == null) return;
            try
            {
                Preset p = campaign.FindPreset(app.PresetsDir, name);
                if (p != null && p.Own && MessageBox.Show(app, "Replace your preset \"" + p.Title + "\"?", app.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                p = campaign.SavePreset(app.PresetsDir, step.Now, name); Reset(); Load(p); Fill();
                status.Show("✓  Preset \"" + p.Title + "\" saved.", Theme.Good);
            }
            catch (ApplyException e) { problem = e.Message; ShowState(); }
            catch (Exception e) { problem = "The preset could not be saved: " + e.Message; ShowState(); }
        }

        void DeletePreset()
        {
            Preset p = step.From; if (p == null || !p.Own) return;
            if (MessageBox.Show(app, "Delete your preset \"" + p.Title + "\"?", app.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try { Campaign.DeletePreset(p); step.From = null; step.Edited = true; Reset(); Fill(); status.Show("✓  Preset \"" + p.Title + "\" deleted. Its situation is still on the map.", Theme.Good); }
            catch (Exception e) { problem = "The preset could not be deleted: " + e.Message; ShowState(); }
        }

        // ---- start

        void StartClicked()
        {
            if (Save(campaign, version) != null && !confirm) { Reset(); confirm = true; ShowState(); return; }
            confirm = false;
            try
            {
                Backup kept = campaign.Start(app.SavedDir, version.Key, step.Now);
                Log.Write("new campaign " + campaign.File + "_" + version.Key + ", start: " + step.Now.Title);
                string done = "_" + version.Key + " begins with \"" + step.Now.Title + "\"." + (kept != null ? " The old campaign is in the tab Savegames." : "") + " Start DCS and fly.";
                Fill(); result = done;
            }
            catch (ApplyException e) { problem = e.Message; }
            catch (Exception e) { problem = "The campaign could not be started: " + e.Message; }
            ShowState();
        }

        // ---- layout

        void Arrange()
        {
            int w = ClientSize.Width, h = ClientSize.Height, y = 12, bottom = h - 66, mx = LeftX + LeftW + 16;
            missionLabel.Visible = missionBox.Visible = campaigns.Count > 0;
            missionLabel.Location = new Point(LeftX, y); missionBox.SetBounds(LeftX, y + 20, LeftW, 32); y += 64;
            versionLabel.Location = new Point(LeftX, y); versionBox.SetBounds(LeftX, y + 20, LeftW, 32); about.SetBounds(LeftX, y + 56, LeftW, 32); running.SetBounds(LeftX, y + 92, LeftW, 34); y += 136;
            fogLabel.Location = new Point(LeftX, y); fog.Location = new Point(LeftX, y + 20); fogText.SetBounds(LeftX, y + 42, LeftW, 32); y += 86;
            startLabel.Location = new Point(LeftX, y); listPanel.SetBounds(LeftX, y + 20, LeftW, Math.Max(60, bottom - y - 20 - 46));
            saveBtn.SetBounds(LeftX, bottom - 40, 196, 30); deleteBtn.SetBounds(LeftX + 204, bottom - 40, LeftW - 204, 30);
            mapLabel.Location = new Point(mx, 12); int x = mx;
            for (int i = 0; i < 3; i++) { brushes[i].SetBounds(x, 32, 112, 32); x += 117; }
            clearBtn.SetBounds(w - 14 - 76, 32, 76, 32); undoBtn.SetBounds(clearBtn.Left - 82, 32, 76, 32);
            hint.SetBounds(mx + 230, 8, w - 14 - mx - 230, 22);
            mapPanel.SetBounds(mx, 72, w - mx - 14, bottom - 72 - 10);
            startBtn.SetBounds(w - 14 - 180, bottom + 6, 180, 40); status.SetBounds(LeftX, bottom, startBtn.Left - 14 - LeftX, 52);
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (startBtn != null) Arrange(); }
    }
}
