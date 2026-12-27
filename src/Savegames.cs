// Savegames of the missions: a block may say in a comment where its saves were and where they are now, for example
//   -- saves: 4S_*.txt -> persistence/4S; not 4S_survey_*; backups 4S_save_backups
// "4S_*.txt" = files directly in Saved Games\DCS (the old place), "persistence/4S" = new folder below it, "not" = files that are
// no savegames, "backups" = old backup folder that moves too. The last two are optional. MainForm offers to move what it finds.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace MissionManager
{
    public class SaveRule
    {
        public string Files, Folder, NotFiles = "", OldBackups = "";

        // Block files come from the internet: only plain names, and only a folder below persistence\.
        static readonly Regex Rx = new Regex(@"^[ \t]*--[ \t]*saves:[ \t]*([\w\-*]+\.txt)[ \t]*->[ \t]*persistence/([\w\-]+)[ \t]*" +
            @"(?:;[ \t]*not[ \t]+([\w\-*.]+)[ \t]*)?(?:;[ \t]*backups[ \t]+([\w\-]+)[ \t]*)?$", RegexOptions.Multiline);

        // null when the block does not name an old place
        public static SaveRule Of(Block b)
        {
            Match m = Rx.Match(b.Body);
            if (!m.Success) return null;
            SaveRule r = new SaveRule();
            r.Files = m.Groups[1].Value; r.Folder = m.Groups[2].Value; r.NotFiles = m.Groups[3].Value; r.OldBackups = m.Groups[4].Value;
            return r;
        }

        static bool Like(string name, string pattern)
        {
            return pattern.Length > 0 && Regex.IsMatch(name, "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase);
        }

        public bool IsSave(string name) { return Like(name, Files) && !Like(name, NotFiles); }

        public List<string> OldFiles(string saved)
        {
            List<string> l = new List<string>();
            if (!Directory.Exists(saved)) return l;
            foreach (string p in Directory.GetFiles(saved))
                if (IsSave(Path.GetFileName(p))) l.Add(p);
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l;
        }
    }

    // savegames of one block at the old place
    public class OldSaves
    {
        public Block Block; public SaveRule Rule; public List<string> Files;
    }

    public static class Savegames
    {
        // Only for blocks that are in MissionScripting.lua (any version): without its block a mission has no saves to look after.
        public static List<OldSaves> Find(string scriptText, IList<Block> blocks, string saved)
        {
            List<OldSaves> l = new List<OldSaves>();
            foreach (Block b in blocks)
            {
                SaveRule r = SaveRule.Of(b);
                if (r == null || Core.StateOf(scriptText, b) == BlockState.Missing) continue;
                OldSaves o = new OldSaves(); o.Block = b; o.Rule = r; o.Files = r.OldFiles(saved);
                if (o.Files.Count > 0) l.Add(o);
            }
            return l;
        }

        // Updates older blocks first (they only know the old place), then moves. Every file is copied to backups\ before.
        // A save that already exists in the new folder is the newer one and stays. Returns the number of moved files.
        public static int Move(IList<OldSaves> list, string saved, string target, string scriptBackups)
        {
            if (Core.DcsRunning()) throw new ApplyException("DCS is running. Please close DCS and try again.\nNothing was moved.");
            List<Block> blocks = new List<Block>(); List<bool> on = new List<bool>();
            foreach (OldSaves o in list) { blocks.Add(o.Block); on.Add(true); }
            Core.Apply(target, blocks, on, scriptBackups);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss"); int n = 0;
            foreach (OldSaves o in list)
            {
                string home = Home(saved, o.Rule.Folder), backups = Path.Combine(home, "backups");
                Directory.CreateDirectory(backups);
                foreach (string p in o.Files)
                {
                    if (!File.Exists(p)) continue;
                    string dst = Path.Combine(home, Path.GetFileName(p));
                    Copy(p, Free(Path.Combine(backups, Path.GetFileNameWithoutExtension(p) + "_" + stamp + "_before_move"), ".txt"));
                    if (!File.Exists(dst)) Copy(p, dst);
                    File.Delete(p); n++;
                }
                string old = Path.Combine(saved, o.Rule.OldBackups);
                if (o.Rule.OldBackups.Length == 0 || !Directory.Exists(old)) continue;
                foreach (string p in Directory.GetFiles(old))
                {
                    string dst = Path.Combine(backups, Path.GetFileName(p));
                    if (!File.Exists(dst)) File.Move(p, dst);
                }
                if (Directory.GetFileSystemEntries(old).Length == 0) Directory.Delete(old);
            }
            return n;
        }

        public static string Home(string saved, string folder) { return Path.Combine(Path.Combine(saved, "persistence"), folder); }

        public static string Free(string stem, string ext)
        {
            string p = stem + ext; int n = 1;
            while (File.Exists(p)) p = stem + "_" + (n++) + ext;
            return p;
        }

        public static bool Same(string x, string y)
        {
            byte[] a = File.ReadAllBytes(x), b = File.ReadAllBytes(y); bool same = a.Length == b.Length;
            for (int i = 0; same && i < a.Length; i++) same = a[i] == b[i];
            return same;
        }

        public static void Copy(string from, string to)
        {
            File.Copy(from, to);
            if (!Same(from, to)) throw new IOException("The copy differs from the original: " + to);
        }

        // ---- delete = to the Recycle Bin

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileOp      // layout of 64-bit Windows; the program is a 64-bit process there, like DCS
        {
            public IntPtr Window; public uint Func; public string From, To; public ushort Flags;
            [MarshalAs(UnmanagedType.Bool)] public bool Aborted; public IntPtr Names; public string Title;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref FileOp op);

        // Replaced in the tests, so that they do not fill the Recycle Bin.
        public static Action<string> Trash = Recycle;

        public static void Recycle(string file)
        {
            file = Path.GetFullPath(file);
            if (Path.DirectorySeparatorChar == '/') File.Delete(file);      // only for tests outside Windows
            else
            {
                if (IntPtr.Size != 8) throw new ApplyException("Deleting needs 64-bit Windows.");
                FileOp op = new FileOp(); op.Func = 3; op.From = file + "\0"; op.Flags = 0x40 | 0x10 | 0x4 | 0x400;      // delete; allow undo, no questions, no windows
                int r = SHFileOperation(ref op); if (r != 0 || op.Aborted) throw new IOException("Windows did not delete the file (code " + r + "): " + file);
            }
            if (File.Exists(file)) throw new IOException("The file is still there: " + file);
        }

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

        // The folder DCS writes to, below the Saved Games folder of this Windows user.
        public static string Locate(string missionScripting) { return Locate(SavedGames(), missionScripting); }

        // A game: DCS, or DCS.<name> when <DCS>\dcs_variant.txt gives a name. The standalone dedicated server has names of its own (DCS.server,
        // DCS.release_server, DCS.dcs_serverrelease, or any DCS.<name> with -w <name>), and an installation may leave more than one of them.
        // For a server, or when the folder of the game does not exist: the DCS.<name> with the newest log, that is the one really in use.
        public static string Locate(string games, string missionScripting)
        {
            string normal = Path.Combine(games, "DCS" + Variant(missionScripting)), best = null; DateTime newest = DateTime.MinValue;
            if (!IsServer(missionScripting) && Directory.Exists(normal)) return normal;
            try
            {
                foreach (string d in Directory.GetDirectories(games, "DCS.*"))
                {
                    string name = Path.GetFileName(d), log = Path.Combine(d, "Logs", "dcs.log");
                    if (!name.StartsWith("DCS.", StringComparison.OrdinalIgnoreCase) || (name.Equals("DCS.openbeta", StringComparison.OrdinalIgnoreCase) && d != normal)) continue;
                    if (File.Exists(log) && File.GetLastWriteTimeUtc(log) > newest) { newest = File.GetLastWriteTimeUtc(log); best = d; }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (best != null) return best;
            foreach (string n in new string[] { "DCS" + Variant(missionScripting), "DCS.server", "DCS.release_server", "DCS.dcs_serverrelease" })      // never started yet
                if (n != "DCS" && Directory.Exists(Path.Combine(games, n))) return Path.Combine(games, n);
            return normal;
        }

        // The standalone server has bin\DCS_server.exe but no DCS.exe.
        public static bool IsServer(string missionScripting)
        {
            try
            {
                string dcs = Path.GetDirectoryName(Path.GetDirectoryName(missionScripting)), bin = Path.Combine(dcs, "bin");
                return !File.Exists(Path.Combine(bin, "DCS.exe")) && (File.Exists(Path.Combine(bin, "DCS_server.exe")) ||
                    (Path.GetFileName(dcs) + Variant(missionScripting)).IndexOf("server", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch { return false; }
        }

        static string SavedGames()
        {
            string games = null; IntPtr s = IntPtr.Zero;
            try
            {
                if (SHGetKnownFolderPath(new Guid("4C5C32FF-BB9D-43b0-B5B4-2D72E54EAAA4"), 0, IntPtr.Zero, out s) == 0) games = Marshal.PtrToStringUni(s);
                Marshal.FreeCoTaskMem(s);
            }
            catch { }
            if (string.IsNullOrEmpty(games)) games = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games");
            return games;
        }

        public static string Variant(string missionScripting)
        {
            try
            {
                string f = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(missionScripting)), "dcs_variant.txt");
                string v = File.Exists(f) ? File.ReadAllText(f).Trim() : "";
                return Regex.IsMatch(v, @"^[\w\-]+$") ? "." + v : "";
            }
            catch { return ""; }
        }
    }
}
