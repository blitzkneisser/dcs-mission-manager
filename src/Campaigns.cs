// Campaigns of the Small Scale Skirmish Series (4S): places, links and fixed presets of every mission (campaigns\*.json, built into the
// exe), the rule for a possible front, the user's own presets, installed missions, and starting a campaign. No UI in here.
//
// A preset is a campaign save that names only the owner of every place (and maybe attack forces under way): the mission loads it like
// any other save. The user's own presets are such files in presets\<mission>\ next to the exe.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MissionManager
{
    public class Place
    {
        public string Name, Kind, Level; public double X, Z; public bool Home;      // X = north, Z = east (metres); Level = defence when held
    }

    // Who holds which place, plus the attack forces ("convoy|..." lines of a save) that set out with the campaign.
    public class Situation
    {
        public string Title = "";
        public Dictionary<string, string> Owner = new Dictionary<string, string>();      // place -> blue, red, neutral
        public List<string> Convoys = new List<string>();

        public Situation Copy()
        {
            Situation s = new Situation(); s.Title = Title; s.Owner = new Dictionary<string, string>(Owner); s.Convoys = new List<string>(Convoys); return s;
        }
        public int Count(string side) { int n = 0; foreach (string o in Owner.Values) if (o == side) n++; return n; }
        public bool SameOwners(Situation s)
        {
            if (s.Owner.Count != Owner.Count) return false;
            foreach (KeyValuePair<string, string> kv in Owner) { string o; if (!s.Owner.TryGetValue(kv.Key, out o) || o != kv.Value) return false; }
            return true;
        }
        // An attack force only makes sense while its side holds the place it comes from and not yet the target.
        public List<string> ValidConvoys()
        {
            List<string> l = new List<string>();
            foreach (string c in Convoys)
            {
                string[] p = c.Split('|'); string from, to;
                if (p.Length > 4 && Owner.TryGetValue(p[3], out from) && Owner.TryGetValue(p[4], out to) && from == p[1] && to != p[1]) l.Add(c);
            }
            return l;
        }
    }

    public class Preset
    {
        public Situation Situation; public string Text = "", File;     // File: null = fixed preset, cannot be deleted
        public string Title { get { return Situation.Title; } }
        public bool Own { get { return File != null; } }
    }

    public class CampaignVersion
    {
        public string Key, Text, Mission; public Version Number;      // Mission: path of the .miz, null when only a save exists
        public string Former; public Version Since;                   // the version had another name before "Since"; older files with today's name are another version
    }

    public class Campaign
    {
        public string File, Name, Theatre, Needs; public Version Fog;      // Fog: first version that leaves out its own marks under "Fog of War"
        public double North, South, West, East;                  // section of the ground picture
        public List<Place> Places = new List<Place>();
        public List<string[]> Links = new List<string[]>();      // roads: attacks use them
        public List<string[]> OtherLinks = new List<string[]>(); // air links and connections behind the front: count for the rule only
        public List<Preset> Fixed = new List<Preset>();
        public Dictionary<string, string> Sides = new Dictionary<string, string>();
        public List<string> Ended = new List<string>();          // names of savegames whose version no longer exists
        public List<CampaignVersion> Versions = new List<CampaignVersion>();
        readonly Dictionary<string, List<string>> next = new Dictionary<string, List<string>>();

        public Place Find(string name) { return Places.Find(delegate(Place p) { return p.Name == name; }); }
        public string Side(string side) { string s; return Sides.TryGetValue(side, out s) ? s : "Neutral"; }
        public string Home(string side) { foreach (Place p in Places) if (p.Home && Fixed[0].Situation.Owner[p.Name] == side) return p.Name; return ""; }
        public string Summary(Situation s) { return Side("blue") + " " + s.Count("blue") + ", " + Side("red") + " " + s.Count("red") + ", neutral " + s.Count("neutral"); }

        // ---- data

        static string S(IDictionary<string, object> d, string k) { return (string)d[k]; }
        static double N(IDictionary<string, object> d, string k) { return Convert.ToDouble(d[k]); }
        static IDictionary<string, object> D(object o) { return (IDictionary<string, object>)o; }

        public static Campaign Parse(string json)
        {
            IDictionary<string, object> d = D(new JavaScriptSerializer().DeserializeObject(json)), map = D(d["map"]);
            Campaign c = new Campaign(); c.File = S(d, "file"); c.Name = S(d, "name"); c.Theatre = S(d, "theatre"); c.Needs = S(d, "needs"); c.Fog = new Version(S(d, "fog")); foreach (object o in (IEnumerable)d["ended"]) c.Ended.Add((string)o);
            c.North = N(map, "north"); c.South = N(map, "south"); c.West = N(map, "west"); c.East = N(map, "east");
            foreach (KeyValuePair<string, object> kv in D(d["sides"])) c.Sides[kv.Key] = (string)kv.Value;
            foreach (object o in (IEnumerable)d["zones"])
            {
                Place p = new Place(); p.Name = S(D(o), "name"); p.Kind = S(D(o), "kind"); p.Level = S(D(o), "level"); p.X = N(D(o), "x"); p.Z = N(D(o), "z"); p.Home = (bool)D(o)["home"];
                c.Places.Add(p); c.next[p.Name] = new List<string>();
            }
            c.ReadLinks((IEnumerable)d["links"], c.Links); c.ReadLinks((IEnumerable)d["other_links"], c.OtherLinks);
            foreach (object o in (IEnumerable)d["variants"]) { CampaignVersion v = new CampaignVersion(); v.Key = S(D(o), "key"); v.Text = S(D(o), "text"); if (D(o).ContainsKey("former")) { v.Former = S(D(o), "former"); v.Since = new Version(S(D(o), "since")); } c.Versions.Add(v); }
            foreach (object o in (IEnumerable)d["presets"])
            {
                Preset p = new Preset(); p.Situation = new Situation(); p.Situation.Title = S(D(o), "title"); p.Text = S(D(o), "text");
                foreach (KeyValuePair<string, object> kv in D(D(o)["owners"])) foreach (object n in (IEnumerable)kv.Value) p.Situation.Owner[(string)n] = kv.Key;
                foreach (object n in (IEnumerable)D(o)["convoys"]) p.Situation.Convoys.Add((string)n);
                c.Fixed.Add(p);
            }
            return c;
        }

        void ReadLinks(IEnumerable from, List<string[]> to)
        {
            foreach (object o in from)
            {
                List<string> l = new List<string>(); foreach (object n in (IEnumerable)o) l.Add((string)n);
                to.Add(l.ToArray()); next[l[0]].Add(l[1]); next[l[1]].Add(l[0]);
            }
        }

        // ---- the rule: every place of a side is connected to its home base through places of that side, and neutral places lie between
        //      the two sides. A neutral place that only one side can reach would be a hole behind its front.

        // places that hang together with "start" and pass the test
        HashSet<string> Reach(string start, Predicate<string> inside)
        {
            HashSet<string> seen = new HashSet<string>(); if (!inside(start)) return seen;
            Queue<string> q = new Queue<string>(); q.Enqueue(start); seen.Add(start);
            while (q.Count > 0) foreach (string n in next[q.Dequeue()]) if (inside(n) && seen.Add(n)) q.Enqueue(n);
            return seen;
        }

        // Changes "s" so that the rule holds: cut off places become neutral, holes go to the side around them.
        void Settle(Situation s)
        {
            foreach (string side in new string[] { "blue", "red" })
            {
                HashSet<string> held = Reach(Home(side), delegate(string n) { return s.Owner[n] == side; });
                foreach (Place p in Places) if (s.Owner[p.Name] == side && !held.Contains(p.Name)) s.Owner[p.Name] = "neutral";
            }
            HashSet<string> done = new HashSet<string>();
            foreach (Place p in Places)
            {
                if (s.Owner[p.Name] != "neutral" || done.Contains(p.Name)) continue;
                HashSet<string> area = Reach(p.Name, delegate(string n) { return s.Owner[n] == "neutral"; }), around = new HashSet<string>();
                foreach (string a in area) { done.Add(a); foreach (string n in next[a]) if (s.Owner[n] != "neutral") around.Add(s.Owner[n]); }
                if (around.Count == 1) foreach (string side in around) foreach (string a in area) s.Owner[a] = side;
            }
        }

        public bool Possible(Situation s)
        {
            foreach (Place p in Places) if (!s.Owner.ContainsKey(p.Name)) return false;
            if (s.Owner[Home("blue")] != "blue" || s.Owner[Home("red")] != "red") return false;
            Situation t = s.Copy(); Settle(t); return t.SameOwners(s);
        }

        // Gives a place to a side (or "neutral"). Returns the new situation with everything that follows from it, or null and the reason.
        public Situation Give(Situation s, string place, string side, out string why)
        {
            why = ""; Place p = Find(place);
            if (p.Home) { why = place + " is the home base of " + Side(s.Owner[place]) + " and cannot change."; return null; }
            if (s.Owner[place] == side) { why = place + (side == "neutral" ? " is already neutral." : " already belongs to " + Side(side) + "."); return null; }
            Situation t = s.Copy(); t.Owner[place] = side;
            if (side != "neutral" && !Reach(Home(side), delegate(string n) { return t.Owner[n] == side; }).Contains(place))
            { why = place + " has no connection to " + Home(side) + " through places of " + Side(side) + "."; return null; }
            Settle(t);
            if (t.Owner[place] != side) { why = place + " cannot be neutral: it lies behind the front of " + Side(t.Owner[place]) + "."; return null; }
            return t;
        }

        // everything neutral except the home bases
        public Situation Empty()
        {
            Situation s = new Situation(); s.Title = "Home bases only";
            foreach (Place p in Places) s.Owner[p.Name] = p.Home ? Fixed[0].Situation.Owner[p.Name] : "neutral";
            return s;
        }

        // ---- text of a start savegame (core\cp_save.lua of the missions reads it)

        public string Write(Situation s)
        {
            StringBuilder b = new StringBuilder("version=1\ntheatre=" + Theatre + "\n" + Mark + "\nstart=" + Clean(s.Title) + "\n");
            foreach (Place p in Places) { string o = s.Owner[p.Name]; b.Append("zone|" + p.Name + "|" + o + "|" + (o == "neutral" ? "none" : p.Level) + "\n"); }
            foreach (string c in s.ValidConvoys()) b.Append(c + "\n");
            return b.ToString();
        }

        // null when the text is no save for this map. Places it does not name are missing in Owner, unknown ones are left out.
        public Situation Read(string text)
        {
            Situation s = new Situation(); bool map = false;
            foreach (string raw in text.Split('\n'))
            {
                string l = raw.TrimEnd('\r');
                if (l == "theatre=" + Theatre) map = true;
                else if (l.StartsWith("start=")) s.Title = l.Substring(6).Trim();
                else if (l.StartsWith("convoy|")) s.Convoys.Add(l);
                else if (l.StartsWith("zone|"))
                {
                    string[] p = l.Split('|');
                    if (p.Length > 2 && (p[2] == "blue" || p[2] == "red" || p[2] == "neutral") && Find(p[1]) != null) s.Owner[p[1]] = p[2];
                }
            }
            return map ? s : null;
        }

        static string Clean(string t) { return Regex.Replace(t, @"[|\r\n]", " ").Trim(); }

        // ---- own presets

        public List<Preset> Presets(string presetsDir)
        {
            List<Preset> l = new List<Preset>(Fixed); string dir = Path.Combine(presetsDir, File);
            if (!Directory.Exists(dir)) return l;
            string[] files = Directory.GetFiles(dir, "*.txt"); Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
                try
                {
                    Preset p = new Preset(); p.Situation = Read(System.IO.File.ReadAllText(f, Encoding.UTF8)); p.File = f;
                    if (p.Situation == null) continue;
                    if (p.Situation.Title == "") p.Situation.Title = Path.GetFileNameWithoutExtension(f);
                    p.Text = Possible(p.Situation) ? Summary(p.Situation) : "Does not fit the places of this version.";
                    l.Add(p);
                }
                catch (IOException) { }
            return l;
        }

        public Preset FindPreset(string presetsDir, string title)
        {
            return Presets(presetsDir).Find(delegate(Preset p) { return string.Equals(p.Title, Clean(title), StringComparison.OrdinalIgnoreCase); });
        }

        // An own preset with the same name is replaced; the name of a fixed one is refused.
        public Preset SavePreset(string presetsDir, Situation s, string title)
        {
            title = Clean(title);
            if (title == "") throw new ApplyException("Please give the preset a name.");
            if (title.Length > 60) throw new ApplyException("The name is too long (60 characters at most).");
            if (!Possible(s)) throw new ApplyException("This is not a possible situation.");
            Preset old = FindPreset(presetsDir, title);
            if (old != null && !old.Own) throw new ApplyException("\"" + old.Title + "\" is a fixed preset. Please use another name.");
            string dir = Path.Combine(presetsDir, File), path = old != null ? old.File : null;
            if (path == null)
            {
                string stem = Regex.Replace(title, @"[^\w\- ]", "_").Trim(); int n = 2; path = Path.Combine(dir, stem + ".txt");
                if (Regex.IsMatch(stem, @"^(con|prn|aux|nul|com\d|lpt\d)$", RegexOptions.IgnoreCase)) path = Path.Combine(dir, "_" + stem + ".txt");
                while (System.IO.File.Exists(path)) path = Path.Combine(dir, stem + "_" + n++ + ".txt");
            }
            Situation t = s.Copy(); t.Title = title; t.Convoys = s.ValidConvoys();
            Directory.CreateDirectory(dir); System.IO.File.WriteAllText(path, Write(t), new UTF8Encoding(false));
            return FindPreset(presetsDir, title);
        }

        public static void DeletePreset(Preset p)
        {
            if (!p.Own) throw new ApplyException("\"" + p.Title + "\" is a fixed preset and cannot be deleted.");
            System.IO.File.Delete(p.File);
        }

        // ---- versions on this computer

        public string SavePath(string saved, string version) { return Path.Combine(Savegames.Home(saved, "4S"), File + "_" + version + ".txt"); }
        public string OldPath(string saved, string version) { return Path.Combine(saved, File + "_" + version + ".txt"); }      // until 2026-12-27

        // The versions that are installed (4S_<mission>_<version>.miz, also with a version number behind it) or have a savegame.
        // A renamed version is listed with its former name as long as only the old mission file is there.
        public List<CampaignVersion> Installed(string saved, IEnumerable<string> missions)
        {
            List<CampaignVersion> l = new List<CampaignVersion>();
            foreach (CampaignVersion v in Versions)
            {
                CampaignVersion f = Newest(v, v.Key, missions), b = v.Former != null ? Newest(v, v.Former, missions) : null;
                if (f.Mission == null && b != null && (b.Mission != null || HasSave(saved, v.Former))) l.Add(b);
                else if (f.Mission != null || (v.Former == null ? HasSave(saved, v.Key) : Running(saved, v) != null)) l.Add(f);
            }
            return l;
        }
        bool HasSave(string saved, string key) { return System.IO.File.Exists(SavePath(saved, key)) || System.IO.File.Exists(OldPath(saved, key)); }

        CampaignVersion Newest(CampaignVersion v, string key, IEnumerable<string> missions)
        {
            CampaignVersion f = new CampaignVersion(); f.Key = key; f.Text = v.Text; bool renamed = v.Former != null && key == v.Key;
            if (renamed) { f.Former = v.Former; f.Since = v.Since; }
            Regex rx = new Regex("^" + Regex.Escape(File + "_" + key) + @"([ _.\-]*v?\d[\w.\-]*)?\.miz$", RegexOptions.IgnoreCase);
            foreach (string m in missions)
            {
                if (!rx.IsMatch(Path.GetFileName(m))) continue;
                Version n = MissionVersion(m); if (renamed && (n == null || n < v.Since)) continue;
                if (f.Mission == null || (n != null && (f.Number == null || n > f.Number))) { f.Mission = m; f.Number = n; }
            }
            return f;
        }

        // The savegame this version goes on with, or null (core\cp_save.lua of the missions chooses the same way).
        public string Running(string saved, CampaignVersion v)
        {
            string[] now = { SavePath(saved, v.Key), OldPath(saved, v.Key) }; string p = Array.Find(now, System.IO.File.Exists);
            if (v.Former == null || (p != null && Marked(p))) return p;      // an unmarked one belongs to the old version
            return Array.Find(new string[] { SavePath(saved, v.Former), OldPath(saved, v.Former) }, System.IO.File.Exists);
        }

        // ---- renamed version: _sp was called _sp_dyn until 2026-12-27, and _sp was another version with fixed slots before. Savegames
        //      of today's version carry the line Mark, that tells the two apart.

        const string Mark = "slots=dynamic";
        static readonly Encoding Bytes = Encoding.GetEncoding(28591);      // every byte stays what it is
        static bool Marked(string file) { return ("\n" + System.IO.File.ReadAllText(file, Bytes).Replace("\r", "")).Contains("\n" + Mark + "\n"); }

        SaveSlot Slot(string saved, string key) { return new SaveSlot(Path.GetDirectoryName(SavePath(saved, key)), File + "_" + key); }

        // Is there anything with the former name? Only once the renamed mission is installed: the old one still looks for it.
        // oldPlace: also ask for a savegame that has yet to move to the folder of today.
        public CampaignVersion ToRename(string saved, IEnumerable<string> missions, bool oldPlace)
        {
            return Installed(saved, missions).Find(delegate(CampaignVersion v)
            { return v.Former != null && v.Mission != null && (FormerFiles(saved, v) > 0 || (oldPlace && (System.IO.File.Exists(OldPath(saved, v.Former)) || System.IO.File.Exists(OldPath(saved, v.Key))))); });
        }
        int FormerFiles(string saved, CampaignVersion v)
        {
            SaveSlot s = Slot(saved, v.Former), now = Slot(saved, v.Key); int n = 0; 
            foreach (Backup b in now.Backups()) if (!Marked(b.File)) n++;
            return n + (s.Exists ? 1 : 0) + (now.Exists && !Marked(now.File) ? 1 : 0) + s.Backups().Count;
        }

        // Gives the savegame and its backups the new name. What the version that had this name before left behind goes to "<name>_fixed".
        // Returns the number of renamed files.
        public int Rename(string saved, CampaignVersion v)
        {
            if (Core.DcsRunning()) throw new ApplyException("DCS is running. Please close it first. Nothing was renamed.");
            SaveSlot now = Slot(saved, v.Key), before = Slot(saved, v.Former), old = Slot(saved, v.Key + "_fixed"); int n = 0;
            foreach (Backup b in now.Backups()) if (!Marked(b.File)) { Rename(now, b, old, false); n++; }
            // the old savegame itself, and the copy the mission makes of it when it finds it first
            foreach (SaveSlot q in new SaveSlot[] { now, old })
                if (q.Exists && !Marked(q.File)) { q.StoreAs(old, "Old version _" + v.Key + " with fixed slots"); System.IO.File.Delete(q.File); n++; }
            foreach (Backup b in before.Backups()) { Rename(before, b, now, true); n++; }
            if (before.Exists)
            {
                Backup kept = before.StoreAs(now, "Before " + "_" + v.Former + " was renamed to _" + v.Key); string p = kept.File, note = kept.Comment;
                string marked = Savegames.Free(Path.Combine(now.BackupDir, Path.GetFileNameWithoutExtension(p)), ".new"); Rename(p, marked, true); System.IO.File.Move(marked, p); now.Note(kept, note);
                if (!now.Exists) Rename(before.File, now.File, true); else System.IO.File.Delete(before.File);      // the mission has already gone on with the new name
                n++;
            }
            return n;
        }

        static void Rename(SaveSlot from, Backup b, SaveSlot to, bool mark)
        {
            string file = b.File, name = Path.GetFileNameWithoutExtension(file).Substring(from.Stem.Length); Directory.CreateDirectory(to.BackupDir);
            string p = Savegames.Free(Path.Combine(to.BackupDir, to.Stem + name), ".txt"); Rename(file, p, mark);
            from.Forget(b); b.File = p; if (b.Comment != "") to.Note(b, b.Comment);
        }

        static void Rename(string from, string to, bool mark)
        {
            string t = System.IO.File.ReadAllText(from, Bytes); DateTime time = System.IO.File.GetLastWriteTime(from);
            if (mark && !Marked(from)) { int i = t.IndexOf('\n') + 1; t = i > 0 ? t.Insert(i, Mark + "\n") : t + "\n" + Mark + "\n"; }
            if (System.IO.File.Exists(to)) throw new IOException("There is already a file with this name: " + to);
            System.IO.File.WriteAllText(to, t, Bytes);
            if (System.IO.File.ReadAllText(to, Bytes) != t) throw new IOException("The file was not written correctly: " + to);
            System.IO.File.SetLastWriteTime(to, time); System.IO.File.Delete(from);
        }

        // ---- enemies on the F10 map: the DCS setting "Fog of War" or the marks of the mission. The setting is part of the mission file;
        //      the scripts read it at the start and leave out their marks. The savegame has nothing to do with it.

        const string ViewMarks = "optview_onlyallies", ViewFog = "optview_allies";
        static readonly Regex View = new Regex(@"(\[""optionsView""\]\s*=\s*"")(\w+)("")");

        static string MissionText(ZipArchive z)
        {
            ZipArchiveEntry e = z.GetEntry("mission"); if (e == null) throw new IOException("This is not a DCS mission file.");
            using (StreamReader r = new StreamReader(e.Open(), Bytes)) return r.ReadToEnd();
        }

        // true = Fog of War, false = marks, null = something else is set, or the file cannot be read
        public static bool? FogOfWar(string miz)
        {
            try
            {
                using (FileStream f = new FileStream(miz, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (ZipArchive z = new ZipArchive(f, ZipArchiveMode.Read))
                { MatchCollection m = View.Matches(MissionText(z)); return m.Count != 1 ? null : m[0].Groups[2].Value == ViewFog ? true : m[0].Groups[2].Value == ViewMarks ? (bool?)false : null; }
            }
            catch (Exception e) { Log.Write("map view: " + Path.GetFileName(miz) + ": " + e.Message); return null; }
        }

        // Changes a copy, checks it and puts it in place of the mission file. Everything else in the file stays as it is.
        public static void SetFogOfWar(string miz, bool on)
        {
            if (Core.DcsRunning()) throw new ApplyException("DCS is running. Please close it first.");
            string tmp = miz + ".new", text; System.IO.File.Copy(miz, tmp, true);
            try
            {
                using (FileStream f = new FileStream(tmp, FileMode.Open, FileAccess.ReadWrite)) using (ZipArchive z = new ZipArchive(f, ZipArchiveMode.Update))
                {
                    text = MissionText(z); if (View.Matches(text).Count != 1) throw new ApplyException("The map view of this mission file cannot be changed.");
                    text = View.Replace(text, "${1}" + (on ? ViewFog : ViewMarks) + "${3}"); z.GetEntry("mission").Delete();
                    using (StreamWriter w = new StreamWriter(z.CreateEntry("mission", CompressionLevel.Optimal).Open(), Bytes)) w.Write(text);
                }
                using (ZipArchive a = ZipFile(miz), b = ZipFile(tmp))
                {
                    bool same = a.Entries.Count == b.Entries.Count && MissionText(b) == text;
                    foreach (ZipArchiveEntry e in a.Entries) if (e.FullName != "mission") { ZipArchiveEntry q = b.GetEntry(e.FullName); same = same && q != null && SameContent(e, q); }
                    if (!same) throw new IOException("The changed mission file is not complete.");
                }
                System.IO.File.Replace(tmp, miz, null);
            }
            finally { if (System.IO.File.Exists(tmp)) System.IO.File.Delete(tmp); }
        }
        static ZipArchive ZipFile(string p) { return new ZipArchive(new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read), ZipArchiveMode.Read); }
        static bool SameContent(ZipArchiveEntry a, ZipArchiveEntry b)
        {
            if (a.Length != b.Length) return false;
            using (MemoryStream x = new MemoryStream(), y = new MemoryStream())
            {
                using (Stream s = a.Open()) s.CopyTo(x); using (Stream s = b.Open()) s.CopyTo(y);
                byte[] p = x.ToArray(), q = y.ToArray(); for (int i = 0; i < p.Length; i++) if (p[i] != q[i]) return false;
                return p.Length == q.Length;
            }
        }

        // The 4S missions in the folder Missions, and those a server has in its mission list: they may be anywhere on the computer.
        public static List<string> MissionFiles(string folder, string saved)
        {
            List<string> l = MissionFiles(folder);
            try
            {
                string f = Path.Combine(saved, "Config", "serverSettings.lua"); if (!System.IO.File.Exists(f)) return l;
                foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(f, Encoding.UTF8), @"""((?:[^""\\\r\n]|\\.)+\.miz)""", RegexOptions.IgnoreCase))
                    try
                    {
                        string p = Path.GetFullPath(Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1"));
                        if (Path.GetFileName(p).StartsWith("4S_", StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(p) &&
                            !l.Exists(delegate(string o) { return string.Equals(Path.GetFullPath(o), p, StringComparison.OrdinalIgnoreCase); })) l.Add(p);
                    }
                    catch (ArgumentException) { }
                    catch (NotSupportedException) { }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return l;
        }

        public static List<string> MissionFiles(string folder)
        {
            List<string> l = new List<string>(); Queue<string> q = new Queue<string>(); q.Enqueue(folder);
            while (q.Count > 0)
            {
                string d = q.Dequeue();
                try { l.AddRange(Directory.GetFiles(d, "4S_*.miz")); foreach (string s in Directory.GetDirectories(d)) q.Enqueue(s); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return l;
        }

        static readonly Dictionary<string, Version> known = new Dictionary<string, Version>();      // path and time -> version

        // "Version 1.12.0" is the last line of the briefing; null when it cannot be read
        public static Version MissionVersion(string miz)
        {
            Version v = null; string key = miz;
            try
            {
                key = miz + "|" + System.IO.File.GetLastWriteTimeUtc(miz).Ticks; if (known.TryGetValue(key, out v)) return v;
                using (FileStream f = new FileStream(miz, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (ZipArchive z = new ZipArchive(f, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry e = z.GetEntry("l10n/DEFAULT/dictionary");
                    if (e != null) using (StreamReader r = new StreamReader(e.Open(), Encoding.UTF8))
                        foreach (Match m in Regex.Matches(r.ReadToEnd(), @"\bVersion (\d+\.\d+\.\d+)\b")) System.Version.TryParse(m.Groups[1].Value, out v);
                }
            }
            catch (Exception e) { Log.Write("mission version: " + Path.GetFileName(miz) + ": " + e.Message); }
            known[key] = v; return v;
        }

        // ---- start

        // Puts the situation in place of the running campaign, which is backed up first. Returns the backup, or null when there was no campaign.
        public Backup Start(string saved, string version, Situation s)
        {
            if (!Possible(s)) throw new ApplyException("This is not a possible situation.");
            if (Core.DcsRunning()) throw new ApplyException("DCS is running. Please close it first: a running mission would write its own save over the new campaign.");
            if (System.IO.File.Exists(OldPath(saved, version))) throw new ApplyException("The savegame of this version is still in the old folder. Move it first (tab Savegames).");
            CampaignVersion v = Versions.Find(delegate(CampaignVersion q) { return q.Key == version; });
            if (v != null && v.Former != null && (FormerFiles(saved, v) > 0 || System.IO.File.Exists(OldPath(saved, v.Former))))
                throw new ApplyException("The savegames of this version still have its former name _" + v.Former + ". Rename them first.");
            SaveSlot slot = Slot(saved, version);
            Backup kept = System.IO.File.Exists(slot.File) ? slot.Store("Before the new campaign \"" + Clean(s.Title) + "\"") : null;
            string text = Write(s); Directory.CreateDirectory(slot.Folder);
            System.IO.File.WriteAllText(slot.File, text, new UTF8Encoding(false));
            if (System.IO.File.ReadAllText(slot.File, Encoding.UTF8) != text) throw new IOException("The new campaign was not written correctly: " + slot.File);
            return kept;
        }

        // ---- built-in data

        static List<Campaign> all;
        public static List<Campaign> All()
        {
            if (all != null) return all;
            List<Campaign> l = new List<Campaign>(); Assembly a = typeof(Campaign).Assembly;
            string[] names = a.GetManifestResourceNames(); Array.Sort(names, StringComparer.Ordinal);
            foreach (string n in names)
                if (n.StartsWith("4S_") && n.EndsWith(".json"))
                    using (StreamReader r = new StreamReader(a.GetManifestResourceStream(n), Encoding.UTF8)) l.Add(Parse(r.ReadToEnd()));
            return all = l;
        }
    }
}
