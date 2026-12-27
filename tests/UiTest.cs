// UI test: opens the real main window on a synthetic installation in tests\work_ui, works through the local-file,
// delete, savegame and campaign functions and saves screenshots there. Offline: the "GitHub" block list is a local JSON file (BlocksApiUrl).
// Private members of MainForm are reached by reflection: after renaming one, adjust the names used here.
// Message boxes are answered by a background thread (Watch) and collected in "dialogs". DCS must not be running.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MissionManager;

static class UiTest
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);

    const int Ok = 2, Yes = 6, No = 7;      // a box with only OK closes with 2 (cancel)
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly string dir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string blocksDir = Path.Combine(dir, "blocks"), target = Path.Combine(dir, "MissionScripting.lua");
    static readonly List<string> dialogs = new List<string>();
    static volatile int answer = No;        // for "Delete ...?" questions
    static MainForm form;
    static int fails;

    static void Check(string what, bool ok) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }
    static object Field(string name) { return typeof(MainForm).GetField(name, Hidden).GetValue(form); }
    static void Call(string method, params object[] args) { typeof(MainForm).GetMethod(method, Hidden).Invoke(form, args); }
    static object Card(string file) { return ((IList)Field("cardList"))[Index(file)]; }
    static int Index(string file) { return ((List<Block>)Field("blocks")).FindIndex(b => b.FileName == file); }
    static bool Badge(string file) { object c = Card(file); return ((string)c.GetType().GetProperty("Badge").GetValue(c, null)).Length > 0; }
    static bool On(string file) { object c = Card(file); return (bool)c.GetType().GetProperty("On").GetValue(c, null); }
    static void Switch(string file, bool on) { object c = Card(file); c.GetType().GetProperty("On").SetValue(c, on, null); }
    static Control DeleteBtn { get { return (Control)Field("deleteBtn"); } }
    static string StateLine { get { return ((Control)Field("stateLabel")).Text; } }
    static void Pick(string file) { Call("Pick", Index(file)); }
    static void Pump(int ms) { DateTime end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); Thread.Sleep(10); } }

    // like a mouse click: focus first, then Click; ignored while disabled
    static void ClickDelete()
    {
        if (!DeleteBtn.Enabled) return;
        DeleteBtn.Focus();
        typeof(Control).GetMethod("OnClick", Hidden).Invoke(DeleteBtn, new object[] { EventArgs.Empty });
        Pump(200);
    }

    static void Sync()
    {
        Call("StartBlockSync", true);
        for (int i = 0; i < 100 && (bool)Field("syncing"); i++) Pump(50);
        Pump(200);
    }

    static void Shot(string name)
    {
        Pump(200);
        using (Bitmap b = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(b, new Rectangle(Point.Empty, form.Size)); b.Save(Path.Combine(dir, name)); }
    }

    static void Watch()
    {
        uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        while (true)
        {
            Thread.Sleep(80);
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "#32770", null)) != IntPtr.Zero)
            {
                uint pid; GetWindowThreadProcessId(h, out pid);
                if (pid != me) continue;
                string text = ""; IntPtr s = IntPtr.Zero;
                while ((s = FindWindowEx(h, s, "Static", null)) != IntPtr.Zero) { StringBuilder sb = new StringBuilder(2000); GetWindowText(s, sb, 2000); text += sb; }
                lock (dialogs) dialogs.Add(text);
                PostMessage(h, 0x111, (IntPtr)(text.StartsWith("Delete ") || text.StartsWith("Move ") || text.StartsWith("Rename ") || text.StartsWith("Restore ") || text.StartsWith("Replace ") ? answer : Ok), IntPtr.Zero);   // WM_COMMAND
                Thread.Sleep(300);
            }
        }
    }

    static bool Asked(string part) { lock (dialogs) return dialogs.Exists(d => d.Contains(part)); }

    static readonly string saved = Path.Combine(dir, "saved");
    static string Status { get { return ((StatusLine)Field("status")).Message; } }

    // an installed block with a newer version in blocks\ and a savegame at the old place: offer, No, Yes
    static void Saves()
    {
        string file = Path.Combine(blocksDir, "kept.lua"), save = Path.Combine(saved, "kept_1.txt"), moved = Path.Combine(saved, "persistence", "Kept", "kept_1.txt");
        Switch("kept.lua", true); Call("DoApply"); Pump(200);
        File.WriteAllText(save, "campaign");
        File.WriteAllText(file, "--Kept begin (test block)\r\n-- saves: kept_*.txt -> persistence/Kept\r\n--Kept end\r\n");
        Call("LoadAll"); Pump(100); Call("ShowTab", "Persistence"); Shot("savegames.png");
        Control button = ((StatusLine)Field("status")).Button, text = null; foreach (Control c in button.Parent.Controls) if (c is Label) text = c;
        Check("savegames: offered", Status.Contains("old folder: Kept (1)") && button.Visible && button.Text == "Move...");
        Check("savegames: offer is readable", TextRenderer.MeasureText(text.Text, text.Font, new Size(text.Width, 0), TextFormatFlags.WordBreak).Height <= text.Height);
        Switch("kept.lua", false); Call("UpdateInfo"); Check("savegames: an own switch change comes first", Status.StartsWith("Unsaved")); Switch("kept.lua", true); Call("UpdateInfo");
        answer = No; Call("MoveSaves"); Pump(200);
        Check("savegames: No = nothing moved, offer stays", Asked("older version of Kept") && File.Exists(save) && !File.Exists(moved) && button.Visible);
        answer = Yes; Call("MoveSaves"); Pump(200);
        Check("savegames: Yes = moved, block updated", !File.Exists(save) && File.Exists(moved) && File.ReadAllText(target).Contains("persistence/Kept") && Status.StartsWith("1 savegame was moved"));
        Shot("savegames_moved.png");
    }

    // ---- tabs Campaigns and Savegames

    static object Of(object page, string name) { return page.GetType().GetField(name, Hidden).GetValue(page); }
    static void Do(object page, string method, params object[] args) { page.GetType().GetMethod(method, Hidden | BindingFlags.Public).Invoke(page, args); Pump(150); }
    static string Says(object page) { return ((StatusLine)Of(page, "status")).Message; }
    static bool Enabled(object page, string button) { return ((Control)Of(page, button)).Enabled; }
    static Situation OnMap(object page) { object step = Of(page, "step"); return (Situation)step.GetType().GetField("Now").GetValue(step); }

    static void Campaigns()
    {
        TabStrip tabs = (TabStrip)Field("tabs"); object page = Field("campaignPage"), saves = Field("savegamePage");
        string block = Path.Combine(blocksDir, "4s.lua"), home = Path.Combine(saved, "persistence", "4S"), save = Path.Combine(home, "4S_Black_Sea_Shanty_mp.txt"), missions = Path.Combine(saved, "Missions");
        Check("tabs: no Campaigns without a 4S mission", tabs.Names.Count == 2 && !tabs.Names.Contains("Campaigns"));
        Directory.CreateDirectory(missions); File.WriteAllText(Path.Combine(missions, "4S_Black_Sea_Shanty_mp.miz"), "mission");
        File.WriteAllText(block, "--4S_save begin (test block)\r\n-- saves: 4S_*.txt -> persistence/4S\r\n--4S_save end\r\n");
        Call("LoadAll"); Call("ShowTab", "Campaigns"); Pump(200);
        Check("campaigns: tab appears with the mission", tabs.Picked == "Campaigns" && ((Control)page).Visible && ((List<Campaign>)Of(page, "campaigns")).Count == 1);
        Check("campaigns: no start without the block, way to the tab Persistence", Says(page).Contains("4S_save is not in") && !Enabled(page, "startBtn"));
        Switch("4s.lua", true); Call("DoApply"); Pump(300);
        Check("campaigns: balanced start is loaded and ready", OnMap(page).Title == "Balanced" && Enabled(page, "startBtn") && !Enabled(page, "deleteBtn") && !Enabled(page, "undoBtn")); Shot("campaigns.png");
        Do(page, "GivePlace", "Gali"); Check("campaigns: click gives the place to NATO", OnMap(page).Owner["Gali"] == "blue" && Enabled(page, "undoBtn"));
        Do(page, "GivePlace", "Gagra"); Check("campaigns: impossible click changes nothing and says why", OnMap(page).Owner["Gagra"] == "red" && Says(page).Contains("no connection to Kutaisi"));
        Do(page, "Undo"); Check("campaigns: undo", OnMap(page).Owner["Gali"] == "neutral" && !Enabled(page, "undoBtn"));
        Do(page, "ClearMap"); Check("campaigns: clear leaves the home bases", OnMap(page).Count("neutral") == OnMap(page).Owner.Count - 2);
        Do(page, "GivePlace", "Zugdidi"); InputDialog.Ask = delegate { return "My start"; }; Do(page, "SavePreset"); Shot("preset.png");
        Check("campaigns: own preset saved, chosen, can be deleted", ((List<Preset>)Of(page, "presets")).Count == 4 && OnMap(page).Title == "My start" && Enabled(page, "deleteBtn"));
        InputDialog.Ask = delegate { return "Balanced"; }; Do(page, "SavePreset"); Check("campaigns: name of a fixed preset refused", Says(page).Contains("fixed preset"));
        Do(page, "StartClicked"); Check("campaigns: started", File.Exists(save) && File.ReadAllText(save).Contains("start=My start") && !Enabled(page, "startBtn"));
        Do(page, "PickPreset", ((List<Preset>)Of(page, "presets"))[0]); Do(page, "StartClicked");
        Check("campaigns: a running campaign needs a second click", Says(page).StartsWith("Replace the running") && File.ReadAllText(save).Contains("start=My start"));
        Do(page, "StartClicked"); Check("campaigns: replaced", File.ReadAllText(save).Contains("start=NATO advantage"));
        Do(page, "PickPreset", ((List<Preset>)Of(page, "presets"))[3]); answer = No; Do(page, "DeletePreset"); bool kept = ((List<Preset>)Of(page, "presets")).Count == 4; answer = Yes; Do(page, "DeletePreset");
        Check("campaigns: preset deleted only after Yes", kept && ((List<Preset>)Of(page, "presets")).Count == 3);

        Call("ShowTab", "Savegames"); saves.GetType().GetField("slot", Hidden).SetValue(saves, new SaveSlot(home, "4S_Black_Sea_Shanty_mp")); Do(saves, "Reload");
        List<Backup> l = (List<Backup>)Of(saves, "backups"); Check("savegames: the replaced campaign is listed with its comment", l.Count == 1 && l[0].Comment.Contains("NATO advantage"));
        InputDialog.Ask = delegate { return "before the flight"; }; Do(saves, "StoreSlot"); l = (List<Backup>)Of(saves, "backups"); Check("savegames: backup with a comment", l.Count == 2 && l.Exists(b => b.Comment == "before the flight"));
        InputDialog.Ask = delegate { return null; }; Do(saves, "StoreSlot"); Check("savegames: cancel = no backup", ((List<Backup>)Of(saves, "backups")).Count == 2);
        saves.GetType().GetField("backup", Hidden).SetValue(saves, l.Find(b => b.Comment.Contains("NATO advantage"))); answer = No; Do(saves, "RestoreBackup"); Check("savegames: No = not restored", File.ReadAllText(save).Contains("start=NATO advantage"));
        answer = Yes; Do(saves, "RestoreBackup"); Check("savegames: Yes = restored, the state before is kept", File.ReadAllText(save).Contains("start=My start") && ((List<Backup>)Of(saves, "backups")).Count == 3); Shot("backups.png");
        List<string> bin = new List<string>(); Savegames.Trash = p => { bin.Add(p); File.Delete(p); }; Action<int> choose = i => { saves.GetType().GetField("backup", Hidden).SetValue(saves, ((List<Backup>)Of(saves, "backups"))[i]); Do(saves, "ShowState"); };
        choose(0); answer = No; Do(saves, "DeleteBackup"); bool stays = bin.Count == 0 && Enabled(saves, "dropBtn"); answer = Yes; Do(saves, "DeleteBackup");
        Check("delete: backup only after Yes", stays && Asked("Delete this backup of Black Sea Shanty") && bin.Count == 1 && ((List<Backup>)Of(saves, "backups")).Count == 2 && !Enabled(saves, "dropBtn"));
        string text = File.ReadAllText(save); answer = No; Do(saves, "DeleteSlot"); stays = File.Exists(save); answer = Yes; Do(saves, "DeleteSlot");
        Check("delete: savegame only after Yes, backups stay", stays && Asked("The 2 backups stay") && !File.Exists(save) && ((List<Backup>)Of(saves, "backups")).Count == 2 && Says(saves).Contains("deleted"));
        Check("delete: without a savegame the button is for the backups", ((Control)Of(saves, "dropSaveBtn")).Text == "Delete all backups..." && !Enabled(saves, "storeBtn")); Shot("deleted.png");
        Do(saves, "DeleteSlot"); Check("delete: all backups, entry gone", bin.Count == 4 && ((List<SaveSlot>)Of(saves, "slots")).Count == 1); File.WriteAllText(save, text); Do(saves, "Reload");
        Size full = form.Size; form.Size = form.MinimumSize; Pump(200); Shot("backups_small.png"); Call("ShowTab", "Campaigns"); Pump(200); Shot("campaigns_small.png");
        Check("small window: no horizontal scroll bar", !((ScrollableControl)Of(page, "list")).HorizontalScroll.Visible); Renamed(page, home, missions); Pump(200); Shot("fog_small.png"); form.Size = full; Pump(200); Shot("fog.png"); Call("ShowTab", "Persistence"); Pump(200);
    }

    // the new _sp mission is installed and there is a savegame of _sp_dyn: rename, then the switch for Fog of War
    static void Renamed(object page, string home, string missions)
    {
        string miz = Path.Combine(missions, "4S_Black_Sea_Shanty_sp.miz"), old = Path.Combine(home, "4S_Black_Sea_Shanty_sp_dyn.txt"), now = Path.Combine(home, "4S_Black_Sea_Shanty_sp.txt");
        using (FileStream f = new FileStream(miz, FileMode.Create)) using (System.IO.Compression.ZipArchive z = new System.IO.Compression.ZipArchive(f, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (StreamWriter w = new StreamWriter(z.CreateEntry("mission").Open())) w.Write("mission = {\n[\"optionsView\"] = \"optview_onlyallies\",\n}");
            using (StreamWriter w = new StreamWriter(z.CreateEntry("l10n/DEFAULT/dictionary").Open())) w.Write("Version 1.13.0");
        }
        File.WriteAllText(old, "version=1\ntheatre=Caucasus\n"); Call("LoadAll"); Call("ShowTab", "Campaigns");
        List<CampaignVersion> l = ((Dictionary<string, List<CampaignVersion>>)Of(page, "versions"))["4S_Black_Sea_Shanty"]; page.GetType().GetField("version", Hidden).SetValue(page, l.Find(v => v.Key == "sp")); Do(page, "Fill");
        Check("rename: offered, start waits", Says(page).Contains("was called _sp_dyn") && !Enabled(page, "startBtn") && ((StatusLine)Of(page, "status")).Button.Text == "Rename...");
        answer = No; Call("MoveSaves"); Pump(200); Check("rename: No = nothing changed", Asked("_sp_dyn is now _sp") && File.Exists(old) && !File.Exists(now));
        answer = Yes; Call("MoveSaves"); Pump(200); Check("rename: Yes = renamed", !File.Exists(old) && File.ReadAllText(now).Contains("slots=dynamic") && Status.Contains("now called _sp"));
        MiniToggle fog = (MiniToggle)Of(page, "fog"); Label text = (Label)Of(page, "fogText"); string marks = text.Text;
        Check("fog: off and usable", fog.Enabled && !fog.On && marks.StartsWith("Off:") && Enabled(page, "startBtn"));
        typeof(MiniToggle).GetMethod("OnClick", Hidden).Invoke(fog, new object[] { EventArgs.Empty }); Pump(100);
        Check("fog: the click changes the mission, text and state follow", fog.On && Campaign.FogOfWar(miz) == true && text.Text.StartsWith("On:") && Says(page).Contains("campaign goes on") && File.Exists(now));
        foreach (string n in new[] { "about", "fogText", "running" }) { Label q = (Label)Of(page, n); Check("text fits: " + n, TextRenderer.MeasureText(q.Text, q.Font, new Size(q.Width, 0), TextFormatFlags.WordBreak).Height <= q.Height); }
    }

    static void Setup()
    {
        Directory.CreateDirectory(saved);
        Directory.CreateDirectory(blocksDir);
        foreach (string n in new[] { "Kept", "Gone", "Own" })
            File.WriteAllText(Path.Combine(blocksDir, n.ToLowerInvariant() + ".lua"), "--" + n + " begin (test block)\r\nlocal x = 1\r\n--" + n + " end\r\n");
        string keptPath = Path.Combine(blocksDir, "kept.lua"), sha = Hash.GitBlob(File.ReadAllBytes(keptPath));
        File.WriteAllText(target, "dofile('Scripts/ScriptingSystem.lua')\r\n\r\n" + Core.Anchor + "\r\ndo\r\nend\r\n");
        // GitHub has only kept.lua; gone.lua was downloaded earlier, own.lua never came from there
        string listing = Path.Combine(dir, "listing.json");
        File.WriteAllText(listing, "[{\"name\":\"kept.lua\",\"type\":\"file\",\"sha\":\"" + sha + "\",\"download_url\":\"" + new Uri(keptPath).AbsoluteUri + "\"}]");
        File.WriteAllLines(Path.Combine(dir, "blocks.state"), new[] { "kept.lua=" + sha, "gone.lua=" + sha });
        File.WriteAllLines(Path.Combine(dir, "settings.ini"), new[] { "[MissionManager]", "MissionScriptingPath=" + target,
            "CheckForUpdates=false", "SavedGamesPath=" + saved, "BlocksApiUrl=" + new Uri(listing).AbsoluteUri });
    }

    // The Support button opens the window; its two buttons lead to the right pages (no browser is started here); Esc closes it.
    static void Support()
    {
        List<string> opened = new List<string>(); SupportDialog.Open = delegate(string u) { opened.Add(u); }; bool shown = false, readable = true; MethodInfo click = typeof(Control).GetMethod("OnClick", Hidden);
        RoundButton button = null; foreach (Control c in ((Control)Field("header")).Controls) if (c.Text.EndsWith(" Support")) button = (RoundButton)c;
        Check("support button is in the header", button != null && button.Visible); if (button == null) return;
        foreach (Control c in button.Parent.Controls) if (c != button && c.Visible && c.Bounds.IntersectsWith(button.Bounds)) Check("support button covers " + c.Text, false);
        System.Windows.Forms.Timer t = new System.Windows.Forms.Timer(); t.Interval = 400;
        t.Tick += delegate
        {
            t.Stop(); SupportDialog d = null; foreach (Form f in Application.OpenForms) if (f is SupportDialog) d = (SupportDialog)f; if (d == null) return; shown = true;
            foreach (Control c in new List<Control>(Cast(d.Controls))) { if (c is RoundButton) click.Invoke(c, new object[] { EventArgs.Empty }); if (c is Label && TextRenderer.MeasureText(c.Text, c.Font, new Size(c.Width, 0), TextFormatFlags.WordBreak).Height > c.Height) readable = false; }
            using (Bitmap b = new Bitmap(d.Width, d.Height)) { d.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); b.Save(Path.Combine(dir, "support.png")); }
            typeof(SupportDialog).GetMethod("OnKeyDown", Hidden).Invoke(d, new object[] { new KeyEventArgs(Keys.Escape) });
        };
        t.Start(); click.Invoke(button, new object[] { EventArgs.Empty });
        Check("support window: both links, whole text visible", shown && readable && string.Join(" ", opened.ToArray()) == "https://ko-fi.com/blitzkneisser https://buymeacoffee.com/blitzkneisser");
        Control update = (Control)Field("updateBtn"); int x = button.Left; Size full = form.Size; form.Size = form.MinimumSize; update.Visible = true; Pump(100); Shot("support_update.png"); Check("update button pushes the support button aside", button.Right <= update.Left && button.Left > 0);
        update.Visible = false; form.Size = full; Pump(100); Check("and back", button.Left == x);
    }
    static List<Control> Cast(Control.ControlCollection l) { List<Control> r = new List<Control>(); foreach (Control c in l) r.Add(c); return r; }

    [STAThread]
    static int Main()
    {
        Application.EnableVisualStyles();
        Setup();
        Thread t = new Thread(Watch); t.IsBackground = true; t.Start();
        form = new MainForm(); form.Show(); Pump(300);
        Support();

        Pick("gone.lua");
        Check("GitHub never checked: no label, delete off", !Badge("gone.lua") && !Badge("own.lua") && !DeleteBtn.Enabled);
        Sync();
        Check("after the check: gone.lua and own.lua are local files, kept.lua is not", Badge("gone.lua") && Badge("own.lua") && !Badge("kept.lua"));
        Pick("kept.lua");
        Check("block on GitHub cannot be deleted", !DeleteBtn.Enabled);
        Pick("own.lua");
        Check("own block: \"not on GitHub\", delete on", DeleteBtn.Enabled && StateLine.EndsWith(", not on GitHub"));
        Pick("gone.lua");
        Check("removed block: \"no longer on GitHub\", delete on", DeleteBtn.Enabled && StateLine.EndsWith("no longer on GitHub"));
        Shot("local_file.png");

        answer = No; ClickDelete();
        Check("answer No: file stays, card stays selected", File.Exists(Path.Combine(blocksDir, "gone.lua")) && (int)Field("selected") == Index("gone.lua"));

        // own.lua goes into MissionScripting.lua, then it is deleted while another switch change is still pending
        string before = File.ReadAllText(target);
        Switch("own.lua", true); Call("DoApply"); Pump(200);
        Check("own.lua is in MissionScripting.lua (needs DCS closed)", File.ReadAllText(target).Contains("--Own begin"));
        Switch("kept.lua", true);
        answer = Yes; Pick("own.lua"); ClickDelete();
        Check("delete of an active block says so", Asked("still in MissionScripting.lua"));
        Check("active block: file gone, MissionScripting.lua as before", !File.Exists(Path.Combine(blocksDir, "own.lua")) && File.ReadAllText(target) == before);
        Check("pending switch of the other card is kept, not applied", On("kept.lua"));

        Pick("gone.lua"); ClickDelete();
        Check("unused block: file gone, MissionScripting.lua untouched", Index("gone.lua") < 0 && !File.Exists(Path.Combine(blocksDir, "gone.lua")) && File.ReadAllText(target) == before);
        Check("copies in backup\\blocks", Directory.GetFiles(Path.Combine(dir, "backup", "blocks")).Length == 2);
        Sync();
        Check("next check does not bring them back", ((IList)Field("cardList")).Count == 1);
        Shot("after_delete.png");
        Saves();
        Campaigns();

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        foreach (string d in dialogs) if (fails > 0) Console.WriteLine("      dialog: " + d.Replace("\n", " | "));
        Environment.Exit(fails == 0 ? 0 : 1);
        return 0;
    }
}
