// Backups of savegames with a comment: every campaign (one .txt in persistence\<mission>\) has its copies in backups\ there, named
// <campaign>_<yyyyMMdd_HHmmss>.txt. The comments are in backups\comments.txt, one line "<file>=<comment>" each. No UI in here.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MissionManager
{
    public class Backup { public string File, Comment; public DateTime Time; }

    public class SaveSlot
    {
        public readonly string Folder, Stem;       // persistence\<mission>, name of the campaign without .txt
        public SaveSlot(string folder, string stem) { Folder = folder; Stem = stem; }
        public string File { get { return Path.Combine(Folder, Stem + ".txt"); } }
        public string BackupDir { get { return Path.Combine(Folder, "backups"); } }
        public bool Exists { get { return System.IO.File.Exists(File); } }

        static readonly Regex Stamp = new Regex(@"^(.+?)_(\d{8}_\d{6})(_.*)?\.txt$", RegexOptions.IgnoreCase);

        // Every campaign of the missions whose block names a savegame folder, also one that only has backups.
        public static List<SaveSlot> All(IEnumerable<Block> blocks, string saved)
        {
            List<SaveSlot> l = new List<SaveSlot>(); HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Block b in blocks)
            {
                SaveRule r = SaveRule.Of(b); if (r == null) continue;
                string home = Savegames.Home(saved, r.Folder); if (!Directory.Exists(home)) continue;
                List<string> stems = new List<string>();
                foreach (string p in Directory.GetFiles(home, "*.txt")) if (r.IsSave(Path.GetFileName(p))) stems.Add(Path.GetFileNameWithoutExtension(p));
                string dir = Path.Combine(home, "backups");
                if (Directory.Exists(dir))
                    foreach (string p in Directory.GetFiles(dir, "*.txt"))
                    { Match m = Stamp.Match(Path.GetFileName(p)); if (m.Success && r.IsSave(m.Groups[1].Value + ".txt")) stems.Add(m.Groups[1].Value); }
                stems.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string s in stems) if (seen.Add(Path.Combine(home, s))) l.Add(new SaveSlot(home, s));
            }
            return l;
        }

        // newest first
        public List<Backup> Backups()
        {
            List<Backup> l = new List<Backup>(); if (!Directory.Exists(BackupDir)) return l;
            Dictionary<string, string> notes = Comments();
            foreach (string p in Directory.GetFiles(BackupDir, "*.txt"))
            {
                Match m = Stamp.Match(Path.GetFileName(p)); DateTime t;
                if (!m.Success || !string.Equals(m.Groups[1].Value, Stem, StringComparison.OrdinalIgnoreCase)) continue;
                if (!DateTime.TryParseExact(m.Groups[2].Value, "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                Backup b = new Backup(); b.File = p; b.Time = t;
                if (!notes.TryGetValue(Path.GetFileName(p), out b.Comment)) b.Comment = m.Groups[3].Value == "_before_move" ? "Before the move to this folder" : "";
                l.Add(b);
            }
            l.Sort(delegate(Backup a, Backup b) { int c = b.Time.CompareTo(a.Time); return c != 0 ? c : string.CompareOrdinal(b.File, a.File); });
            return l;
        }

        public Backup Store(string comment) { return StoreAs(this, comment); }

        // a copy of this campaign among the backups of "to"
        public Backup StoreAs(SaveSlot to, string comment)
        {
            Directory.CreateDirectory(to.BackupDir); DateTime now = DateTime.Now;
            Backup b = new Backup(); b.Time = now; b.Comment = Clean(comment);
            b.File = Savegames.Free(Path.Combine(to.BackupDir, to.Stem + "_" + now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)), ".txt");
            Savegames.Copy(File, b.File);
            if (b.Comment != "") to.Note(b, b.Comment);
            return b;
        }

        // Puts a backup back. The campaign that is there now is backed up first, unless it is the same. Returns that new backup or null.
        public Backup Restore(Backup b)
        {
            if (Core.DcsRunning()) throw new ApplyException("DCS is running. Please close it first: a running mission would write its own save over the restored one.");
            if (!System.IO.File.Exists(b.File)) throw new ApplyException("The backup is no longer there:\n" + b.File);
            Backup kept = null;
            if (Exists)
            {
                if (Savegames.Same(File, b.File)) throw new ApplyException("The campaign is already exactly this backup.");
                kept = Store("Before restoring the backup of " + b.Time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + (b.Comment != "" ? " (" + b.Comment + ")" : ""));
            }
            System.IO.File.Copy(b.File, File, true);
            if (!Savegames.Same(File, b.File)) throw new IOException("The backup was not copied correctly: " + File);
            return kept;
        }

        // ---- delete (to the Recycle Bin)

        // The campaign itself; its backups stay.
        public void DeleteSave()
        {
            if (Core.DcsRunning()) throw new ApplyException("DCS is running. Please close it first: a running mission would write its savegame again.");
            if (!Exists) throw new ApplyException("The savegame is no longer there:\n" + File);
            Savegames.Trash(File);
        }

        public void Delete(Backup b)
        {
            if (System.IO.File.Exists(b.File)) Savegames.Trash(b.File);
            Forget(b);
        }

        // ---- comments

        string NoteFile { get { return Path.Combine(BackupDir, "comments.txt"); } }
        static string Clean(string t) { return Regex.Replace(t ?? "", @"\s+", " ").Trim(); }

        Dictionary<string, string> Comments()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (System.IO.File.Exists(NoteFile))
                foreach (string l in System.IO.File.ReadAllLines(NoteFile, Encoding.UTF8)) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); }
            return d;
        }

        public void Note(Backup b, string comment)
        {
            Dictionary<string, string> d = Comments(); d[Path.GetFileName(b.File)] = b.Comment = Clean(comment); WriteNotes(d);
        }
        public void Forget(Backup b) { Dictionary<string, string> d = Comments(); if (d.Remove(Path.GetFileName(b.File))) WriteNotes(d); }

        void WriteNotes(Dictionary<string, string> d)
        {
            List<string> l = new List<string>(); foreach (KeyValuePair<string, string> kv in d) l.Add(kv.Key + "=" + kv.Value);
            l.Sort(StringComparer.OrdinalIgnoreCase); System.IO.File.WriteAllLines(NoteFile, l.ToArray(), new UTF8Encoding(false));
        }
    }
}
