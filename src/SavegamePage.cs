// Tab "Savegames": the campaigns of all missions, their backups with comments, back up and restore. The file work is in Backups.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace MissionManager
{
    class SavegamePage : Panel
    {
        const int LeftX = 14, LeftW = 330;
        readonly MainForm app;
        readonly Label l1 = MainForm.MakeLabel("CAMPAIGNS", Theme.Orange, true), l2 = MainForm.MakeLabel("BACKUPS", Theme.Orange, true), empty = new Label();
        readonly RoundPanel slotPanel = new RoundPanel(), backupPanel = new RoundPanel();
        readonly CardList slotList = new CardList(), backupList = new CardList();
        readonly RoundButton storeBtn = new RoundButton("Back up...", true), restoreBtn = new RoundButton("Restore...", false), noteBtn = new RoundButton("Change comment...", false), folderBtn = new RoundButton("Open folder", false),
            dropSaveBtn = new RoundButton("Delete savegame...", false), dropBtn = new RoundButton("Delete...", false);
        readonly StatusLine status = new StatusLine();
        List<SaveSlot> slots = new List<SaveSlot>(); List<Backup> backups = new List<Backup>();
        SaveSlot slot; Backup backup; string result, problem;

        public SavegamePage(MainForm app)
        {
            this.app = app; BackColor = Theme.Back; ForeColor = Theme.Text;
            slotPanel.Padding = backupPanel.Padding = new Padding(8); slotPanel.Controls.Add(slotList); backupPanel.Controls.Add(empty); backupPanel.Controls.Add(backupList);
            empty.BackColor = Theme.Panel; empty.ForeColor = Theme.Dim; empty.Dock = DockStyle.Fill; empty.TextAlign = ContentAlignment.MiddleCenter;
            storeBtn.Font = new Font("Segoe UI", 9f, FontStyle.Bold); foreach (RoundButton b in new RoundButton[] { restoreBtn, noteBtn, folderBtn, dropSaveBtn, dropBtn }) b.Font = new Font("Segoe UI", 9f);
            storeBtn.Click += delegate { StoreSlot(); }; restoreBtn.Click += delegate { RestoreBackup(); }; noteBtn.Click += delegate { ChangeNote(); }; folderBtn.Click += delegate { OpenFolder(); }; dropSaveBtn.Click += delegate { DeleteSlot(); }; dropBtn.Click += delegate { DeleteBackup(); };
            Controls.AddRange(new Control[] { l1, l2, slotPanel, backupPanel, storeBtn, restoreBtn, noteBtn, folderBtn, dropSaveBtn, dropBtn, status });
        }

        // ---- names

        static Campaign CampaignOf(SaveSlot s) { return Campaign.All().Find(delegate(Campaign c) { return s.Stem.StartsWith(c.File + "_", StringComparison.OrdinalIgnoreCase); }); }

        // 4S_Black_Sea_Shanty_sp_dyn -> Black Sea Shanty _sp_dyn; a mission with a single save has the name of its folder
        public static string TitleOf(SaveSlot s)
        {
            Match m = Regex.Match(s.Stem, "^4S_(.+?)_((?:mp|sp)(?:_.+)?)$");
            if (m.Success) return m.Groups[1].Value.Replace('_', ' ') + "  _" + m.Groups[2].Value + (CampaignOf(s) != null && CampaignOf(s).Ended.Contains(m.Groups[2].Value) ? " (old)" : "");
            return Path.GetFileName(s.Folder) == "4S" ? s.Stem : Path.GetFileName(s.Folder).Replace('_', ' ');
        }

        string About(SaveSlot s, string file)
        {
            try
            {
                Campaign c = CampaignOf(s); Situation now = c != null ? c.Read(File.ReadAllText(file)) : null;
                return now != null && now.Owner.Count > 0 ? c.Summary(now) : Math.Max(1, new FileInfo(file).Length / 1024) + " KB";
            }
            catch (IOException) { return ""; }
        }

        // ---- show

        public void Reload()
        {
            string stem = slot != null ? slot.Stem : "", file = backup != null ? backup.File : "";
            slots = SaveSlot.All(app.Blocks, app.SavedDir); slot = slots.Find(delegate(SaveSlot s) { return s.Stem == stem; }); if (slot == null && slots.Count > 0) slot = slots[0];
            Cards(slotList, slots.Count, delegate(PickCard c, int i)
            {
                SaveSlot s = slots[i]; int n = s.Backups().Count; c.Title = TitleOf(s); c.Desc = s.Exists ? About(s, s.File) : "No running campaign"; c.Selected = s == slot;
                c.Note = (s.Exists ? "Saved " + File.GetLastWriteTime(s.File).ToString("yyyy-MM-dd HH:mm") + "  ·  " : "") + (n == 0 ? "no backup" : n == 1 ? "1 backup" : n + " backups");
            }, delegate(int i) { slot = slots[i]; backup = null; result = problem = null; Reload(); });
            backups = slot != null ? slot.Backups() : new List<Backup>(); backup = backups.Find(delegate(Backup b) { return b.File == file; });
            Cards(backupList, backups.Count, delegate(PickCard c, int i)
            {
                Backup b = backups[i]; c.Title = b.Comment != "" ? b.Comment : "(no comment)"; c.Desc = b.Time.ToString("yyyy-MM-dd HH:mm:ss") + "  ·  " + About(slot, b.File); c.Selected = b == backup;
            }, delegate(int i) { backup = backups[i]; result = problem = null; for (int k = 0; k < backupList.Controls.Count; k++) ((PickCard)backupList.Controls[k]).Selected = k == i; ShowState(); });
            l2.Text = slot != null ? "BACKUPS OF " + TitleOf(slot).ToUpperInvariant() : "BACKUPS";
            empty.Text = slots.Count == 0 ? "No savegames found in\n" + Path.Combine(app.SavedDir, "persistence") : "No backups yet.\n\"Back up...\" makes one, with a comment if you like."; empty.Visible = backups.Count == 0; if (empty.Visible) empty.BringToFront();
            ShowState();
        }

        void Cards(CardList list, int n, Action<PickCard, int> fill, Action<int> pick)
        {
            Point at = list.AutoScrollPosition; list.SuspendLayout(); while (list.Controls.Count > 0) list.Controls[0].Dispose();
            for (int i = 0; i < n; i++)
            {
                int k = i; PickCard c = new PickCard(); c.Margin = new Padding(0, 0, 0, 6); c.BackColor = Theme.Panel; fill(c, i); c.Height = c.Note != "" ? 84 : 62; c.TabStop = c.Selected || i == 0;
                c.Picked += delegate { BeginInvoke((Action)delegate { if (k < list.Controls.Count) pick(k); }); }; list.Controls.Add(c);
            }
            list.Fit(); list.ResumeLayout(); list.AutoScrollPosition = new Point(-at.X, -at.Y);
        }

        void ShowState()
        {
            storeBtn.Enabled = slot != null && slot.Exists; restoreBtn.Enabled = backup != null && !app.DcsRunning; noteBtn.Enabled = backup != null; folderBtn.Enabled = slot != null;
            string old = app.OldSaveText; dropBtn.Enabled = backup != null;
            // Without a savegame here the mission would take the one that still waits for its move or new name.
            dropSaveBtn.Text = slot != null && !slot.Exists ? "Delete all backups..." : "Delete savegame...";
            dropSaveBtn.Enabled = slot != null && (!slot.Exists || (!app.DcsRunning && old == ""));
            if (problem != null) status.Show(problem, Theme.Bad);
            else if (old != "") status.Show(old, Theme.Text, app.OldSaveButton, app.MoveSaves);
            else if (result != null) status.Show("✓  " + result, Theme.Good);
            else if (slot == null) status.Show("Savegames appear here after the first flight with a campaign that saves.", Theme.Dim);
            else if (app.DcsRunning) status.Show("DCS is running: backing up is possible, restoring and deleting a savegame only when it is closed.", Theme.Orange);
            else if (backup == null) status.Show(backups.Count > 0 ? "Choose a backup to restore it, change its comment or delete it." : "Each backup is a copy of the campaign. Restoring one keeps the present state as a new backup.", Theme.Dim);
            else status.Show("Restoring puts this backup in place of the running campaign, which is backed up first.", Theme.Text);
        }
        public void DcsChanged() { ShowState(); }

        // ---- actions

        void Do(string failed, Action work)
        {
            result = problem = null;
            try { work(); } catch (ApplyException e) { problem = e.Message; } catch (Exception e) { problem = failed + ": " + e.Message; }
            Reload();
        }

        void StoreSlot()
        {
            if (slot == null || !slot.Exists) return;
            string note = InputDialog.Ask(app, "Back up", "Comment for the backup of " + TitleOf(slot) + " (may stay empty):", "", "Back up"); if (note == null) return;
            Do("The backup could not be made", delegate { backup = slot.Store(note); result = "Backup of " + TitleOf(slot) + " made."; Log.Write("backup " + Path.GetFileName(backup.File)); });
        }

        void RestoreBackup()
        {
            if (backup == null) return; Backup b = backup;
            if (MessageBox.Show(app, "Restore this backup of " + TitleOf(slot) + "?\n\n" + b.Time.ToString("yyyy-MM-dd HH:mm") + "  " + (b.Comment != "" ? b.Comment : "(no comment)") +
                (slot.Exists ? "\n\nThe running campaign is backed up first." : ""), app.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Do("The backup could not be restored", delegate
            {
                Backup kept = slot.Restore(b); Log.Write("restored " + Path.GetFileName(b.File));
                result = TitleOf(slot) + " is back at " + b.Time.ToString("yyyy-MM-dd HH:mm") + "." + (kept != null ? " The state before is the newest backup." : "");
            });
        }

        void ChangeNote()
        {
            if (backup == null) return;
            string note = InputDialog.Ask(app, "Change comment", "Comment for the backup of " + backup.Time.ToString("yyyy-MM-dd HH:mm") + ":", backup.Comment, "Save"); if (note == null) return;
            Do("The comment could not be saved", delegate { slot.Note(backup, note); result = "Comment saved."; });
        }

        // The running campaign; for an entry without one, all its backups.
        void DeleteSlot()
        {
            if (slot == null) return; string name = TitleOf(slot); int n = backups.Count;
            if (slot.Exists)
            {
                if (!Sure("Delete the savegame of " + name + "?\n\n" + About(slot, slot.File) + ", saved " + File.GetLastWriteTime(slot.File).ToString("yyyy-MM-dd HH:mm") +
                    "\n\nThe mission then begins a new campaign. " + (n == 0 ? "There is no backup of this campaign." : n == 1 ? "The backup stays." : "The " + n + " backups stay."))) return;
                Do("The savegame could not be deleted", delegate { slot.DeleteSave(); Log.Write("deleted " + Path.GetFileName(slot.File)); result = "Savegame of " + name + " deleted (Recycle Bin)."; });
            }
            else
            {
                if (!Sure("Delete all backups of " + name + "?\n\n" + n + (n == 1 ? " backup" : " backups") + ". There is no running campaign, so the entry disappears from the list.")) return;
                Do("Not all backups could be deleted", delegate
                {
                    foreach (Backup b in new List<Backup>(backups)) { slot.Delete(b); Log.Write("deleted " + Path.GetFileName(b.File)); }
                    result = "Backups of " + name + " deleted (Recycle Bin).";
                });
            }
        }

        void DeleteBackup()
        {
            if (backup == null) return; Backup b = backup;
            if (!Sure("Delete this backup of " + TitleOf(slot) + "?\n\n" + b.Time.ToString("yyyy-MM-dd HH:mm") + "  " + (b.Comment != "" ? b.Comment : "(no comment)"))) return;
            Do("The backup could not be deleted", delegate { slot.Delete(b); backup = null; Log.Write("deleted " + Path.GetFileName(b.File)); result = "Backup deleted (Recycle Bin)."; });
        }

        bool Sure(string ask)
        {
            return MessageBox.Show(app, ask + "\n\nDeleted files go to the Recycle Bin.", app.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        void OpenFolder() { try { Process.Start(slot.Folder); } catch (Exception e) { problem = "The folder could not be opened: " + e.Message; ShowState(); } }

        // ---- layout

        void Arrange()
        {
            int w = ClientSize.Width, bottom = ClientSize.Height - 66, x = LeftX + LeftW + 16;
            l1.Location = new Point(LeftX, 12); slotPanel.SetBounds(LeftX, 34, LeftW, bottom - 34 - 52);
            l2.Location = new Point(x, 12); backupPanel.SetBounds(x, 34, w - x - 14, bottom - 34 - 52);
            int y = bottom - 42; storeBtn.SetBounds(x, y, 96, 32); restoreBtn.SetBounds(x + 104, y, 88, 32); noteBtn.SetBounds(x + 200, y, 138, 32); dropBtn.SetBounds(x + 346, y, 80, 32);
            dropSaveBtn.SetBounds(LeftX, y, 170, 32); folderBtn.SetBounds(LeftX + 178, y, 104, 32);
            status.SetBounds(LeftX, bottom, w - 2 * LeftX, 52);
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (status != null) Arrange(); }
    }
}
