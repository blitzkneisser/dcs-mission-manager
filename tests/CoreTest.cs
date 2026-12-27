// Console test for Core.cs and Updater.cs. Works only on copies in tests\work, never on the real DCS file.
// Usage: CoreTest.exe <blocks dir> <work dir>                         self-contained: writes a synthetic MissionScripting.lua
//        CoreTest.exe <blocks dir> <work dir> <file with block (installed)> <original without block> [<file with older block version>]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MissionManager;

static class CoreTest
{
    static int fails;
    static void Check(string what, bool ok) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) fails++; }
    static bool Same(string a, string b) { return File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b)); }
    static bool Throws(Action f) { try { f(); return false; } catch { return true; } }
    static string FileUrl(string path) { return new Uri(Path.GetFullPath(path)).AbsoluteUri; }

    static void UpdaterTests(string work)
    {
        // versions and manifest
        Check("version: 1.3.0 newer than 1.2.0", Manifest.IsNewer("1.3.0", "1.2.0"));
        Check("version: v1.10.0 newer than 1.9.9", Manifest.IsNewer("v1.10.0", "1.9.9"));
        Check("version: same / older / junk are not newer", !Manifest.IsNewer("1.2.0", "1.2.0") && !Manifest.IsNewer("1.1.9", "1.2.0") && !Manifest.IsNewer("abc", "1.2.0"));
        Manifest m = Manifest.Parse("{\"version\":\"1.3.0\",\"exe\":{\"url\":\"https://x/a.exe\",\"sha256\":\"AB\"},\"setup\":{\"url\":\"https://x/s.exe\",\"sha256\":\"CD\"},\"blocks\":[]}");
        Check("manifest parsed", m.Version == "1.3.0" && m.ExeUrl == "https://x/a.exe" && m.ExeSha256 == "AB" && m.SetupUrl == "https://x/s.exe");

        // hashes
        byte[] hello = System.Text.Encoding.ASCII.GetBytes("hello\n");
        Check("git blob sha of \"hello\\n\" (same as git hash-object)", Hash.GitBlob(hello) == "ce013625030ba8dba906f756967f9e9ca394464a");
        Check("sha256 matches, case ignored", Hash.Matches(hello, Hash.Sha256(hello).ToUpperInvariant()));
        Check("sha256 mismatch / empty rejected", !Hash.Matches(hello, Hash.Sha256(new byte[] { 1 })) && !Hash.Matches(hello, "") && !Hash.Matches(hello, null));

        // self update: wrong SHA is rejected and the exe stays, right SHA swaps it
        string up = Path.Combine(work, "selfupdate"); Directory.CreateDirectory(up);
        string exe = Path.Combine(up, "App.exe"), fresh = Path.Combine(up, "download.bin");
        File.WriteAllText(exe, "old version"); File.WriteAllText(fresh, "new version");
        Manifest bad = new Manifest(); bad.Version = "9.9.9"; bad.ExeUrl = FileUrl(fresh); bad.ExeSha256 = Hash.Sha256(new byte[] { 1, 2, 3 });
        Check("self update: SHA mismatch is rejected, exe unchanged", Throws(() => SelfUpdate.Install(bad, exe)) && File.ReadAllText(exe) == "old version" && !File.Exists(exe + ".new.ok"));
        Manifest good = new Manifest(); good.Version = "9.9.9"; good.ExeUrl = FileUrl(fresh); good.ExeSha256 = Hash.Sha256(File.ReadAllBytes(fresh));
        SelfUpdate.Install(good, exe);
        Check("self update: correct SHA replaces the exe, old one kept as .old", File.ReadAllText(exe) == "new version" && File.ReadAllText(exe + ".old") == "old version");
        SelfUpdate.CleanupOld(exe);
        Check("self update: cleanup removes .old and .new", !File.Exists(exe + ".old") && !File.Exists(exe + ".new"));

        // block listing of the GitHub contents API
        List<RemoteBlock> listing = BlockSync.ParseListing("[{\"name\":\"a.lua\",\"type\":\"file\",\"sha\":\"11\",\"download_url\":\"u1\"}," +
            "{\"name\":\"README.md\",\"type\":\"file\",\"sha\":\"22\",\"download_url\":\"u2\"},{\"name\":\"sub\",\"type\":\"dir\",\"sha\":\"33\",\"download_url\":null}]");
        Check("listing: only .lua files are taken", listing.Count == 1 && listing[0].File == "a.lua" && listing[0].Sha == "11");

        // update rules
        Func<string, string, RemoteBlock> R = (f, s) => { RemoteBlock b = new RemoteBlock(); b.File = f; b.Sha = s; b.Url = "u"; return b; };
        List<RemoteBlock> remote = new List<RemoteBlock> { R("new.lua", "n1"), R("same.lua", "s1"), R("adopt.lua", "a1"), R("own.lua", "o2"), R("repo.lua", "r2"), R("mine.lua", "m2") };
        Dictionary<string, string> local = new Dictionary<string, string> { { "same.lua", "s1" }, { "adopt.lua", "a1" }, { "own.lua", "o1" }, { "repo.lua", "r1" }, { "mine.lua", "mX" } };
        Dictionary<string, string> state = new Dictionary<string, string> { { "same.lua", "s1" }, { "repo.lua", "r1" }, { "mine.lua", "m1" } };
        Dictionary<string, SyncAction> plan = BlockSync.Plan(remote, local, state).ToDictionary(i => i.Remote.File, i => i.Action);
        Check("rule: block only on GitHub = Add", plan["new.lua"] == SyncAction.Add);
        Check("rule: same version, known = UpToDate", plan["same.lua"] == SyncAction.UpToDate);
        Check("rule: same content, not yet known = Adopt (no download)", plan["adopt.lua"] == SyncAction.Adopt);
        Check("rule: different file never downloaded = SkipOwn (own/imported block)", plan["own.lua"] == SyncAction.SkipOwn);
        Check("rule: unchanged since download, newer on GitHub = Update", plan["repo.lua"] == SyncAction.Update);
        Check("rule: changed locally, newer on GitHub = AskLocalChange", plan["mine.lua"] == SyncAction.AskLocalChange);

        // blocks that came with the installer: unchanged copy becomes updatable, edited copy stays the user's
        string shipped = Path.Combine(work, "shipped.state");
        File.WriteAllLines(shipped, new[] { "# test", "orig.lua=a0,aaa", "edited.lua=bbb", "known.lua=ccc" });
        Dictionary<string, string> st2 = new Dictionary<string, string> { { "known.lua", "zzz" } };
        Dictionary<string, string> loc2 = new Dictionary<string, string> { { "orig.lua", "a0" },{ "edited.lua", "b2" }, { "known.lua", "ccc" } };
        int adopted = BlockSync.AdoptShipped(st2, loc2, shipped);
        Dictionary<string, SyncAction> plan2 = BlockSync.Plan(new List<RemoteBlock> { R("orig.lua", "a2"), R("edited.lua", "b3") }, loc2, st2).ToDictionary(i => i.Remote.File, i => i.Action);
        Check("shipped: untouched (older) installer block gets updated, edited one is skipped, known state kept",
              adopted == 1 && st2["orig.lua"] == "a0" && plan2["orig.lua"] == SyncAction.Update && plan2["edited.lua"] == SyncAction.SkipOwn && st2["known.lua"] == "zzz");

        // block download checks the git blob SHA and the block format
        string bdir = Path.Combine(work, "sync_blocks"), src = Path.Combine(work, "remote_block.lua");
        File.WriteAllText(src, "--Test begin (x)\r\nlocal a = 1\r\n--Test end\r\n");
        RemoteBlock rb = R("test.lua", "0000"); rb.Url = FileUrl(src);
        Check("block download: SHA mismatch rejected, nothing written", Throws(() => BlockSync.Download(rb, bdir)) && !File.Exists(Path.Combine(bdir, "test.lua")));
        rb.Sha = Hash.GitBlob(File.ReadAllBytes(src));
        BlockSync.Download(rb, bdir);
        Check("block download: correct SHA written byte-exact", Same(src, Path.Combine(bdir, "test.lua")));
        File.WriteAllText(src, "no block markers here\r\n"); rb.Sha = Hash.GitBlob(File.ReadAllBytes(src));
        Check("block download: file without markers rejected", Throws(() => BlockSync.Download(rb, Path.Combine(work, "sync_bad"))) && !File.Exists(Path.Combine(work, "sync_bad", "test.lua")));

        // sync state round trip
        string sf = Path.Combine(work, "blocks.state");
        SyncState st = new SyncState(sf); st.Known["a.lua"] = "abc"; st.Save();
        Check("sync state saved and read back", new SyncState(sf).Known["a.lua"] == "abc");

        Check("sync state: comment line is not taken as an entry", new SyncState(sf).Known.Count == 1);

        // local files: marked when GitHub has no file with that name, never when the list is unknown
        string rf = Path.Combine(work, "remote.state");
        BlockSync.SaveRemote(rf, remote);
        Dictionary<string, string> rk = new SyncState(rf).Known;
        Check("local file: gone from GitHub = marked, still there (any case) = not marked",
              BlockSync.IsLocalOnly("shantysave.lua", rk) && !BlockSync.IsLocalOnly("SAME.lua", rk));
        Check("local file: GitHub never checked = nothing marked",
              !BlockSync.IsLocalOnly("shantysave.lua", new SyncState(Path.Combine(work, "missing.state")).Known) && !BlockSync.IsLocalOnly("x.lua", null));

        // settings keep unknown keys
        string ini = Path.Combine(work, "settings.ini");
        File.WriteAllText(ini, "[MissionManager]\r\nMissionScriptingPath=C:\\x\\MissionScripting.lua\r\nFoo=bar\r\n");
        Settings s1 = new Settings(ini); s1.Set("CheckForUpdates", "false"); s1.Save();
        Settings s2 = new Settings(ini);
        Check("settings: new key saved, old keys kept", !s2.GetBool("CheckForUpdates", true) && s2.Get("Foo", "") == "bar" && s2.Get("MissionScriptingPath", "") == "C:\\x\\MissionScripting.lua");
    }

    static void SavegameTests(string work, string blocksDir)
    {
        // the rule in the shipped blocks, and no way out of Saved Games\DCS
        List<Block> shipped = Core.LoadBlocks(blocksDir, new List<string>());
        SaveRule four = SaveRule.Of(shipped.First(b => b.FileName == "4s_save.lua")), hawg = SaveRule.Of(shipped.First(b => b.FileName == "hawgsave.lua"));
        Check("savegames: rules of the shipped blocks", four != null && four.Folder == "4S" && four.NotFiles == "4S_survey_*" && four.OldBackups == "4S_save_backups" &&
              hawg != null && hawg.Files == "tankbuster_save.txt" && hawg.Folder == "Tankbuster_Tuesday" && hawg.OldBackups == "");
        Func<string, SaveRule> rule = s => SaveRule.Of(Block.Parse("--T begin\nlocal a = 1\n\t-- saves: " + s + "\n--T end", "t.lua"));
        Check("savegames: only plain names below persistence\\", rule("a.txt -> persistence/A") != null && rule("../a.txt -> persistence/A") == null && rule("a.txt -> persistence/../A") == null &&
              rule("a.txt -> other/A") == null && rule("a.lua -> persistence/A") == null && rule("a.txt -> persistence/A; backups ..") == null && rule("C:/a.txt -> persistence/A") == null);

        string dir = Path.Combine(work, "saves"), saved = Path.Combine(dir, "DCS"), target = Path.Combine(dir, "MissionScripting.lua"), backups = Path.Combine(dir, "backup");
        string home = Path.Combine(saved, "persistence", "T"), oldBackups = Path.Combine(saved, "T_backups");
        Directory.CreateDirectory(oldBackups); Directory.CreateDirectory(home);
        Block now = Block.Parse("--T begin\nlocal a = 2\n-- saves: T_*.txt -> persistence/T; not T_no_*; backups T_backups\n--T end", "t.lua");
        Block other = Block.Parse("--O begin\n-- saves: other.txt -> persistence/O\n--O end", "o.lua");
        List<Block> blocks = new List<Block> { now, other };
        string head = "dofile('x')\r\n\r\n", tail = Core.Anchor + "\r\ndo\r\nend\r\n";
        File.WriteAllText(target, head + "--T begin\r\nlocal a = 1\r\n--T end\r\n\r\n" + tail);
        Action<string, string> put = (p, t) => File.WriteAllText(Path.Combine(saved, p), t); Func<string, string> get = p => File.ReadAllText(Path.Combine(saved, p));
        put("T_a.txt", "A"); put("T_b.txt", "B old"); put(Path.Combine("persistence", "T", "T_b.txt"), "B new"); put("T_no_1.txt", "N"); put("other.txt", "O"); put(Path.Combine("T_backups", "k.txt"), "K");
        List<OldSaves> found = Savegames.Find(File.ReadAllText(target), blocks, saved);
        Check("savegames: found for the installed block only", found.Count == 1 && found[0].Block == now && found[0].Files.Count == 2);
        Check("savegames: nothing without the block or the folder", Savegames.Find(head + tail, blocks, saved).Count == 0 && Savegames.Find(File.ReadAllText(target), blocks, Path.Combine(dir, "missing")).Count == 0);
        int n = Savegames.Move(found, saved, target, backups);
        Check("savegames: older block updated first, rest of the file as before", File.ReadAllText(target) == head + now.Body.Replace("\n", "\r\n") + "\r\n\r\n" + tail && Directory.GetFiles(backups).Length == 1);
        Check("savegames: moved, a newer save stays", n == 2 && get(Path.Combine("persistence", "T", "T_a.txt")) == "A" && get(Path.Combine("persistence", "T", "T_b.txt")) == "B new" && !File.Exists(Path.Combine(saved, "T_a.txt")) && !File.Exists(Path.Combine(saved, "T_b.txt")));
        string[] kept = Directory.GetFiles(Path.Combine(home, "backups")).Select(p => File.ReadAllText(p)).OrderBy(t => t, StringComparer.Ordinal).ToArray();
        Check("savegames: copy of each and the old backups in backups\\", string.Join("|", kept) == "A|B old|K" && !Directory.Exists(oldBackups));
        Check("savegames: other files left alone", get("T_no_1.txt") == "N" && get("other.txt") == "O");
        Check("savegames: second check finds nothing", Savegames.Find(File.ReadAllText(target), blocks, saved).Count == 0);
        put("T_a.txt", "A2"); found = Savegames.Find(File.ReadAllText(target), blocks, saved); File.Delete(target);
        Check("savegames: MissionScripting.lua missing = nothing moved", Throws(() => Savegames.Move(found, saved, target, backups)) && get("T_a.txt") == "A2");

        string dcs = Path.Combine(dir, "game"), ms = Path.Combine(dcs, "Scripts", "MissionScripting.lua"); Directory.CreateDirectory(dcs);
        bool none = Savegames.Variant(ms) == ""; File.WriteAllText(Path.Combine(dcs, "dcs_variant.txt"), "openbeta\r\n");
        Check("savegames: folder name from dcs_variant.txt", none && Savegames.Variant(ms) == ".openbeta" && Savegames.Locate(ms).EndsWith("DCS.openbeta"));
        ServerTests(Path.Combine(dir, "server"));
    }

    // standalone dedicated server: other folder names in Saved Games, missions anywhere
    static void ServerTests(string dir)
    {
        string games = Path.Combine(dir, "Saved Games"), dcs = Path.Combine(dir, "Any Name"), ms = Path.Combine(dcs, "Scripts", "MissionScripting.lua"), bin = Path.Combine(dcs, "bin");
        Directory.CreateDirectory(games); Directory.CreateDirectory(bin);
        Func<string> at = () => Path.GetFileName(Savegames.Locate(games, ms));
        Action<string, int> log = (n, day) => { string l = Path.Combine(games, n, "Logs", "dcs.log"); Directory.CreateDirectory(Path.GetDirectoryName(l)); File.WriteAllText(l, "x"); File.SetLastWriteTimeUtc(l, new DateTime(2026, 1, day)); };
        File.WriteAllText(Path.Combine(bin, "DCS.exe"), ""); Check("server: a game is no server, nothing there = DCS", !Savegames.IsServer(ms) && at() == "DCS");
        log("DCS", 20); log("DCS.server", 25); Check("server: a game keeps DCS, also with a newer server folder", at() == "DCS");
        File.Delete(Path.Combine(bin, "DCS.exe")); File.WriteAllText(Path.Combine(bin, "DCS_server.exe"), "");
        Check("server: recognised, DCS.server", Savegames.IsServer(ms) && at() == "DCS.server");
        log("DCS.release_server", 26); log("DCS.openbeta", 28); Check("server: several folders = the one with the newest log", at() == "DCS.release_server");
        log("DCS.my_instance", 27); Check("server: own name (-w)", at() == "DCS.my_instance");
        File.WriteAllText(Path.Combine(dcs, "dcs_variant.txt"), "dcs_serverrelease"); Check("server: the log decides, not the name in dcs_variant.txt", at() == "DCS.my_instance");
        Directory.Delete(games, true); Directory.CreateDirectory(Path.Combine(games, "DCS.server")); Check("server: never started = known name", at() == "DCS.server");
        Directory.CreateDirectory(Path.Combine(games, "DCS.dcs_serverrelease")); Check("server: never started, dcs_variant.txt first", at() == "DCS.dcs_serverrelease");
        Check("server: MissionScripting.lua not found, no folder DCS", Path.GetFileName(Savegames.Locate(games, "")) == "DCS.server");

        string saved = Path.Combine(games, "DCS.server"), own = Path.Combine(saved, "Missions"), far = Path.Combine(dir, "My Missions"); Directory.CreateDirectory(own); Directory.CreateDirectory(far); Directory.CreateDirectory(Path.Combine(saved, "Config"));
        string a = Path.GetFullPath(Path.Combine(own, "4S_Black_Sea_Shanty_mp.miz")), b = Path.GetFullPath(Path.Combine(far, "4S_Mind_the_Gap_mp.miz")); foreach (string p in new[] { a, b, Path.Combine(far, "Other.miz") }) File.WriteAllText(p, "m");
        Check("server: no serverSettings.lua", Campaign.MissionFiles(own, saved).Count == 1);
        Func<string, string> lua = p => p.Replace("\\", "\\\\");
        File.WriteAllText(Path.Combine(saved, "Config", "serverSettings.lua"), "cfg = {\r\n[\"missionList\"] = {\r\n[1] = \"" + lua(b) + "\",\r\n[2] = \"" + lua(a) + "\",\r\n[3] = \"" + b.Replace("\\", "/") + "\",\r\n[4] = \"" + lua(Path.Combine(far, "Other.miz")) + "\",\r\n[5] = \"" + lua(Path.Combine(far, "4S_gone.miz")) + "\",\r\n[6] = \"4S_<bad|name>.miz\",\r\n},\r\n[\"name\"] = \"x\",\r\n}\r\n");
        List<string> l2 = Campaign.MissionFiles(own, saved); Check("server: missions of the mission list, each once", l2.Count == 2 && l2.Contains(b));
        Check("server: both campaigns found", Campaign.All().Count(c => c.Installed(saved, l2).Count > 0) == 2);
    }

    static string Diff(Campaign c, Situation a, Situation b)
    {
        return string.Join(" ", c.Places.Where(p => a.Owner[p.Name] != b.Owner[p.Name]).Select(p => p.Name + "=" + b.Owner[p.Name]).OrderBy(t => t, StringComparer.Ordinal).ToArray());
    }

    static void CampaignTests(string work, string campaignsDir)
    {
        List<Campaign> all = Campaign.All();
        Check("campaigns: built into the program", string.Join(",", all.Select(c => c.File).ToArray()) == "4S_Black_Sea_Shanty,4S_Mind_the_Gap" && all.Count == Directory.GetFiles(campaignsDir, "*.json").Length);
        Campaign bss = all[0], mtg = all[1]; string why;
        Check("campaigns: every fixed preset is possible", all.All(c => c.Fixed.Count > 0 && c.Fixed.All(p => c.Possible(p.Situation) && !p.Own)));
        Check("campaigns: every link leads to known places", all.All(c => c.Links.Concat(c.OtherLinks).All(l => l.Length == 2 && c.Find(l[0]) != null && c.Find(l[1]) != null)));
        Check("campaigns: the cleared map is possible, only the home bases are held", all.All(c => c.Possible(c.Empty()) && c.Empty().Count("blue") == 1 && c.Empty().Count("red") == 1));
        Check("rule: Mind the Gap needs its connection behind the front", mtg.OtherLinks.Any(l => l.Contains("Giebelstadt")) && mtg.Fixed[0].Situation.Owner["Giebelstadt"] == "blue");

        Situation balanced = bss.Fixed[1].Situation, empty = bss.Empty();
        Check("rule: home base stays", bss.Give(balanced, "Kutaisi", "red", out why) == null && why.Contains("home base"));
        Check("rule: no connection to the home base = refused", bss.Give(balanced, "Gudauta", "blue", out why) == null && why.Contains("no connection to Kutaisi"));
        Check("rule: no hole behind the front", bss.Give(balanced, "Batumi", "neutral", out why) == null && why.Contains("behind the front"));
        Situation s = bss.Give(balanced, "Gali", "blue", out why);
        Check("rule: next place = only this one", Diff(bss, balanced, s) == "Gali=blue" && balanced.Owner["Gali"] == "neutral");
        s = bss.Give(bss.Give(empty, "Senaki-Kolkhi", "blue", out why), "Poti Port Depot", "blue", out why);
        Check("rule: a place cut off from the front goes with it", s.Owner["Batumi"] == "blue" && s.Owner["Kobuleti"] == "blue" && s.Owner["Lanchkhuti"] == "blue" && bss.Possible(s));
        s = bss.Give(balanced, "Gagra", "neutral", out why);
        Check("rule: what loses its connection becomes neutral", s.Owner["Pitsunda"] == "neutral" && s.Owner["Gudauta"] == "neutral" && bss.Possible(s));
        // whatever is clicked, the result is possible, and every fixed preset can be made from the cleared map
        Random rnd = new Random(4); bool ok = true; int done = 0;
        foreach (Campaign c in all)
        {
            Situation q = c.Empty();
            for (int i = 0; i < 3000; i++)
            {
                Situation t = c.Give(q, c.Places[rnd.Next(c.Places.Count)].Name, new[] { "blue", "red", "neutral" }[rnd.Next(3)], out why);
                if (t == null) { ok &= why.Length > 0; continue; }
                ok &= c.Possible(t); q = t; done++;
            }
            foreach (Preset p in c.Fixed)
            {
                q = c.Empty();
                for (int round = 0; round < 40 && !q.SameOwners(p.Situation); round++)
                    foreach (Place z in c.Places) { string o = p.Situation.Owner[z.Name]; if (o != "neutral") q = c.Give(q, z.Name, o, out why) ?? q; }
                ok &= q.SameOwners(p.Situation);
            }
        }
        Check("rule: 6000 random clicks (" + done + " accepted), all results possible; fixed presets can be made by hand", ok && done > 300);
        Situation broken = balanced.Copy(); broken.Owner["Gagra"] = "blue"; Check("rule: a cut off place is not possible", !bss.Possible(broken));
        broken = balanced.Copy(); broken.Owner.Remove("Gali"); Check("rule: a missing place is not possible", !bss.Possible(broken));

        // text of the save
        s = bss.Read(bss.Write(balanced)); Check("save: written and read again", s != null && s.SameOwners(balanced) && s.Title == "Balanced" && bss.Possible(s));
        Situation rus = bss.Fixed[2].Situation;
        Check("save: attack forces of the third start", rus.ValidConvoys().Count == 2 && bss.Write(rus).Split('\n').Count(l => l.StartsWith("convoy|")) == 2);
        s = bss.Give(rus, "Senaki-Kolkhi", "red", out why); Check("save: an attack force without a target is left out", s.ValidConvoys().Count == 1 && s.ValidConvoys()[0].StartsWith("convoy|blue|"));
        Check("save: of another map = not read", mtg.Read(bss.Write(balanced)) == null);

        // own presets
        string dir = Path.Combine(work, "presets"), saved = Path.Combine(work, "campaign_saves");
        Situation mine = bss.Give(balanced, "Gali", "blue", out why); Preset own = bss.SavePreset(dir, mine, " My | front: 1/2 ");
        Check("preset: saved and listed after the fixed ones", own.Own && own.Title == "My   front: 1/2" && bss.Presets(dir).Count == 4 && bss.Presets(dir)[3].Situation.SameOwners(mine) && mtg.Presets(dir).Count == 1);
        bss.SavePreset(dir, balanced, "my   FRONT: 1/2"); Check("preset: same name = replaced", bss.Presets(dir).Count == 4 && bss.Presets(dir)[3].Situation.SameOwners(balanced));
        bss.SavePreset(dir, mine, "My ! front_ 1_2"); Check("preset: names that give the same file name both stay", bss.Presets(dir).Count == 5);
        Check("preset: fixed ones cannot be replaced or deleted", Throws(() => bss.SavePreset(dir, mine, "balanced")) && Throws(() => Campaign.DeletePreset(bss.Fixed[0])) && Throws(() => bss.SavePreset(dir, mine, " ")) && Throws(() => bss.SavePreset(dir, broken, "x")));
        foreach (Preset p in bss.Presets(dir).Where(p => p.Own)) Campaign.DeletePreset(p); Check("preset: own ones deleted", bss.Presets(dir).Count == 3);

        // installed missions and their version
        string missions = Path.Combine(saved, "Missions", "Multi"); Directory.CreateDirectory(missions);
        Action<string, string> miz = (name, v) =>
        {
            using (FileStream f = new FileStream(Path.Combine(missions, name), FileMode.Create)) using (System.IO.Compression.ZipArchive z = new System.IO.Compression.ZipArchive(f, System.IO.Compression.ZipArchiveMode.Create))
            using (StreamWriter w = new StreamWriter(z.CreateEntry("l10n/DEFAULT/dictionary").Open())) w.Write("dictionary = { [\"a\"] = \"Text\\\nVersion " + v + "\" }");
        };
        Check("missions: nothing found = no campaign", bss.Installed(saved, Campaign.MissionFiles(saved)).Count == 0);
        miz("4S_Black_Sea_Shanty_mp.miz", "1.10.1"); miz("4S_Black_Sea_Shanty_mp_v1.13.0.miz", "1.13.0"); miz("4S_Black_Sea_Shanty_sp_dyn.miz", "1.12.0"); miz("4S_Black_Sea_Shanty_sp_dyn_fow.miz", "1.12.0"); miz("4S_Black_Sea_Shanty_sp.miz", "1.9.0"); File.WriteAllText(Path.Combine(missions, "4S_Mind_the_Gap_mp.miz"), "no zip");
        List<CampaignVersion> found = bss.Installed(saved, Campaign.MissionFiles(saved)), gap = mtg.Installed(saved, Campaign.MissionFiles(saved)); Func<string> keys = () => string.Join(" ", bss.Installed(saved, Campaign.MissionFiles(saved)).Select(v => v.Key + "=" + v.Number).ToArray());
        Check("missions: versions found, the newest file counts, the old _sp is none", keys() == "mp=1.13.0 sp_dyn=1.12.0");
        miz("4S_Black_Sea_Shanty_sp.miz", "1.13.0"); Check("missions: today's _sp takes the place of _sp_dyn", keys() == "mp=1.13.0 sp=1.13.0");
        RenameTests(bss); FogTests(missions);
        Check("missions: damaged file = version unknown", gap.Count == 1 && gap[0].Number == null && gap[0].Mission != null);

        // start: first without a campaign, then over a running one
        string file = bss.SavePath(saved, "mp"); Backup kept = bss.Start(saved, "mp", balanced);
        Check("start: new save, no backup without a campaign", kept == null && File.ReadAllText(file) == bss.Write(balanced) && bss.Installed(saved, new string[0]).Count == 1);
        File.WriteAllText(file, "running"); kept = bss.Start(saved, "mp", mine);
        Check("start: running campaign backed up with a comment", File.ReadAllText(kept.File) == "running" && kept.Comment.Contains("Balanced") && File.ReadAllText(file) == bss.Write(mine));
        File.WriteAllText(bss.OldPath(saved, "mp"), "old"); Check("start: refused while a save is in the old folder", Throws(() => bss.Start(saved, "mp", balanced)) && File.ReadAllText(file) == bss.Write(mine)); File.Delete(bss.OldPath(saved, "mp"));
        Check("start: impossible situation refused", Throws(() => bss.Start(saved, "mp", broken)) && File.ReadAllText(file) == bss.Write(mine));
        BackupTests(saved, bss);
    }

    // _sp was called _sp_dyn, and _sp was another version before
    static void RenameTests(Campaign bss)
    {
        string root = Path.Combine(Path.GetTempPath(), "mm_rename_" + Guid.NewGuid().ToString("N")), home = Savegames.Home(root, "4S"), dir = Path.Combine(home, "backups"), n = "4S_Black_Sea_Shanty_", bk = "backups" + Path.DirectorySeparatorChar; Directory.CreateDirectory(dir);
        CampaignVersion sp = new CampaignVersion { Key = "sp", Former = "sp_dyn", Since = new Version(1, 13, 0) }; DateTime time = new DateTime(2026, 12, 20, 10, 0, 0);
        Action<string, string> put = (name, text) => { string p = Path.Combine(home, name + ".txt"); File.WriteAllText(p, text); File.SetLastWriteTime(p, time); };
        Func<string, string> get = name => { string p = Path.Combine(home, name + ".txt"); return File.Exists(p) ? File.ReadAllText(p) : null; };
        Func<string, SaveSlot> slot = key => new SaveSlot(home, n + key); Func<string, string> marked = t => t.Insert(t.IndexOf('\n') + 1, "slots=dynamic\n");
        string run = "version=1\npoints|blue|21\nx=\u00e4\n", old = "version=1\npoints|blue|13\n";
        put(n + "sp_dyn", run); put(n + "sp", old); put(n + "sp_dyn_fow", "fow"); put(bk + n + "sp_dyn_20261201_120000", "version=1\nb1\n"); put(bk + n + "sp_20261101_120000", old); put(bk + n + "sp_dyn_fow_20261202_120000", "fowb");
        slot("sp_dyn").Note(slot("sp_dyn").Backups()[0], "my note");
        Check("rename: _sp goes on with the save of _sp_dyn, not with the old _sp", bss.Running(root, sp) == slot("sp_dyn").File);
        Check("rename: start refused before", Throws(() => bss.Start(root, "sp", bss.Fixed[0].Situation)) && get(n + "sp") == old);
        int c = bss.Rename(root, sp); List<Backup> l = slot("sp").Backups(), f = slot("sp_fixed").Backups();
        Check("rename: campaign has the new name, its time and the mark", c == 4 && get(n + "sp") == marked(run) && get(n + "sp_dyn") == null && File.GetLastWriteTime(slot("sp").File) == time && bss.Running(root, sp) == slot("sp").File);
        Check("rename: backups come along with their comments", l.Count == 2 && l.Any(b => b.Comment == "my note" && File.ReadAllText(b.File) == "version=1\nslots=dynamic\nb1\n") && l.Any(b => b.Comment.Contains("renamed") && File.ReadAllText(b.File) == marked(run)));
        Check("rename: the old _sp is in the backups only", get(n + "sp_fixed") == null && f.Count == 2 && f.All(b => File.ReadAllText(b.File) == old) && f.Any(b => b.Comment.Contains("fixed slots")));
        Check("rename: the test version is not touched", get(n + "sp_dyn_fow") == "fow" && slot("sp_dyn_fow").Backups().Count == 1 && slot("sp_dyn").Backups().Count == 0);
        Check("rename: nothing left to do, nothing left over", bss.Rename(root, sp) == 0 && Directory.GetFiles(dir, "*.new").Length == 0 && slot("sp").Backups().Count == 2);
        put(n + "sp_dyn", "version=1\nolder\n"); put(n + "sp_fixed", old); bss.Rename(root, sp);      // the mission was flown before the MissionManager came
        Check("rename: a campaign that has already gone on as _sp stays, the older save is a backup", get(n + "sp") == marked(run) && get(n + "sp_dyn") == null && slot("sp").Backups().Any(b => File.ReadAllText(b.File) == "version=1\nslots=dynamic\nolder\n") && get(n + "sp_fixed") == null && slot("sp_fixed").Backups().Count == 3);
        File.Delete(slot("sp").File); Check("rename: start afterwards", bss.Start(root, "sp", bss.Fixed[0].Situation) == null && bss.Running(root, sp) != null); Directory.Delete(root, true);
    }

    // the DCS map view in the mission file
    static void FogTests(string missions)
    {
        string p = Path.Combine(missions, "fog.miz"), text = "mission = {\n\t[\"forcedOptions\"] = {\n\t\t[\"optionsView\"] = \"optview_onlyallies\",\n\t},\n\t[\"x\"] = \"\u00e4\",\n}"; byte[] pic = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7)).ToArray();
        Action<string> make = t =>
        {
            using (FileStream f = new FileStream(p, FileMode.Create)) using (System.IO.Compression.ZipArchive z = new System.IO.Compression.ZipArchive(f, System.IO.Compression.ZipArchiveMode.Create))
            { using (StreamWriter w = new StreamWriter(z.CreateEntry("mission").Open())) w.Write(t); using (Stream s = z.CreateEntry("l10n/DEFAULT/a.jpg").Open()) s.Write(pic, 0, pic.Length); }
        };
        Func<string, byte[]> read = name => { using (FileStream f = File.OpenRead(p)) using (System.IO.Compression.ZipArchive z = new System.IO.Compression.ZipArchive(f)) using (Stream s = z.GetEntry(name).Open()) using (MemoryStream m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); } };
        Func<string> now = () => System.Text.Encoding.UTF8.GetString(read("mission")).TrimStart('\uFEFF');
        make(text); Check("fog: marks are the normal state", Campaign.FogOfWar(p) == false);
        Campaign.SetFogOfWar(p, true); Check("fog: on, only this value changed", Campaign.FogOfWar(p) == true && now() == text.Replace("optview_onlyallies", "optview_allies") && read("l10n/DEFAULT/a.jpg").SequenceEqual(pic));
        Campaign.SetFogOfWar(p, false); Check("fog: off again", Campaign.FogOfWar(p) == false && now() == text && !File.Exists(p + ".new"));
        make("mission = {}"); byte[] before = File.ReadAllBytes(p); Check("fog: mission without the setting is refused and stays", Campaign.FogOfWar(p) == null && Throws(() => Campaign.SetFogOfWar(p, true)) && File.ReadAllBytes(p).SequenceEqual(before) && !File.Exists(p + ".new"));
        File.WriteAllText(p, "no zip"); Check("fog: damaged file", Campaign.FogOfWar(p) == null); File.Delete(p);
    }

    static void BackupTests(string saved, Campaign bss)
    {
        List<Block> blocks = new List<Block> { Block.Parse("--A begin\n-- saves: 4S_*.txt -> persistence/4S; not 4S_survey_*\n--A end", "a.lua"), Block.Parse("--B begin\n-- saves: t.txt -> persistence/Other\n--B end", "b.lua"), Block.Parse("--C begin\n--C end", "c.lua") };
        string home = Savegames.Home(saved, "4S"), other = Savegames.Home(saved, "Other"); Directory.CreateDirectory(Path.Combine(other, "backups"));
        File.WriteAllText(Path.Combine(home, "4S_survey_x.txt"), "s"); File.WriteAllText(Path.Combine(home, "4S_Black_Sea_Shanty_sp_dyn_fow.txt"), "fow"); File.WriteAllText(Path.Combine(other, "backups", "t_20260101_120000_before_move.txt"), "T");
        List<SaveSlot> slots = SaveSlot.All(blocks, saved);
        Check("backups: campaigns of all missions, also one that only has a backup", string.Join(" ", slots.Select(q => q.Stem + (q.Exists ? "" : "-")).ToArray()) == "4S_Black_Sea_Shanty_mp 4S_Black_Sea_Shanty_sp_dyn_fow t-");
        Check("backups: copy from the move is recognised", slots[2].Backups().Count == 1 && slots[2].Backups()[0].Comment.StartsWith("Before the move") && slots[2].Backups()[0].Time == new DateTime(2026, 1, 1, 12, 0, 0));
        SaveSlot slot = slots[1]; Check("backups: none for this version, although another name begins the same", slot.Backups().Count == 0 && slots[0].Backups().Count == 1);
        Backup a = slot.Store("before Gudauta = \u00e4\r\n2nd line"), b = slot.Store("");
        List<Backup> l = slot.Backups();
        Check("backups: two in the same second, comment kept in one line", l.Count == 2 && a.File != b.File && l.Any(q => q.File == a.File && q.Comment == "before Gudauta = \u00e4 2nd line") && l.Any(q => q.File == b.File && q.Comment == ""));
        slot.Note(b, "second"); slot.Note(a, "first"); l = slot.Backups();
        Check("backups: comments changed, others stay", l.Any(q => q.File == a.File && q.Comment == "first") && l.Any(q => q.File == b.File && q.Comment == "second") && slots[0].Backups()[0].Comment.Contains("Balanced"));
        Check("backups: restoring the present state is refused", Throws(() => slot.Restore(a)) && slot.Backups().Count == 2);
        File.WriteAllText(slot.File, "later"); Backup kept = slot.Restore(a);
        Check("backups: restored, the state before is a backup", File.ReadAllText(slot.File) == "fow" && File.ReadAllText(kept.File) == "later" && kept.Comment.Contains("(first)") && slot.Backups().Count == 3);
        File.Delete(slot.File); Check("backups: restored without a running campaign", slot.Restore(a) == null && File.ReadAllText(slot.File) == "fow");
        List<string> bin = new List<string>(); Savegames.Trash = p => { bin.Add(p); File.Delete(p); };
        slot.Delete(a); l = slot.Backups(); Check("delete: one backup and its comment, others stay", bin.Count == 1 && bin[0] == a.File && l.Count == 2 && l.Any(q => q.Comment == "second") && !File.ReadAllText(Path.Combine(home, "backups", "comments.txt")).Contains("=first"));
        slot.DeleteSave(); Check("delete: savegame gone, backups stay", !slot.Exists && slot.Backups().Count == 2 && slots[0].Exists && Throws(() => slot.DeleteSave())); File.WriteAllText(slot.File, "fow");
        Savegames.Trash = Savegames.Recycle; string trash = Path.Combine(home, "MissionManager_test_\u00e4.txt"); File.WriteAllText(trash, "x"); Savegames.Recycle(trash); Check("delete: Recycle Bin of Windows", !File.Exists(trash)); Savegames.Trash = File.Delete;
        File.Delete(b.File); Check("backups: file gone = nothing changed", Throws(() => slot.Restore(b)) && File.ReadAllText(slot.File) == "fow");
    }

    static int Main(string[] a)
    {
        string blocksDir = a[0], work = a[1];
        if (Directory.Exists(work))
        {
            foreach (string p in Directory.GetFiles(work, "*", SearchOption.AllDirectories)) File.SetAttributes(p, FileAttributes.Normal);
            Directory.Delete(work, true);
        }
        Directory.CreateDirectory(work);
        string target = Path.Combine(work, "MissionScripting.lua");
        string backups = Path.Combine(work, "backup");
        List<string> err = new List<string>();
        List<Block> blocks = Core.LoadBlocks(blocksDir, err);
        Check("blocks loaded without errors (" + blocks.Count + ")", err.Count == 0 && blocks.Count > 0);
        Block hs = blocks.First(b => b.FileName == "hawgsave.lua");

        string withBlock, original, older;
        if (a.Length >= 4) { withBlock = a[2]; original = a[3]; older = a.Length > 4 ? a[4] : null; Console.WriteLine("---- fixtures: " + Path.GetDirectoryName(Path.GetFullPath(withBlock))); }
        else
        {
            // Synthetic file with the same structure as DCS's MissionScripting.lua; the "installed" version is built
            // the way the original HawgSave installer does it (block + blank line before the anchor), independent of Core.
            Console.WriteLine("---- fixtures: synthetic");
            string fx = Path.Combine(work, "fixtures"); Directory.CreateDirectory(fx);
            string orig = "--Initialization script (synthetic test fixture)\r\n\r\ndofile('Scripts/ScriptingSystem.lua')\r\n\r\n" + Core.Anchor + "\r\n" +
                          "--Test fixture, not the DCS file.\r\n\r\nlocal function sanitizeModule(name)\r\n\t_G[name] = nil\r\n\tpackage.loaded[name] = nil\r\nend\r\n\r\n" +
                          "do\r\n\tsanitizeModule('os')\r\n\tsanitizeModule('io')\r\n\tsanitizeModule('lfs')\r\n\t_G['require'] = nil\r\n\t_G['loadlib'] = nil\r\n\t_G['package'] = nil\r\nend\r\n";
            string with = orig.Replace(Core.Anchor, hs.Body.Replace("\n", "\r\n") + "\r\n\r\n" + Core.Anchor);
            string old = with.Replace("65536", "32768");
            original = Path.Combine(fx, "original.lua"); withBlock = Path.Combine(fx, "with_block.lua"); older = Path.Combine(fx, "older_block.lua");
            File.WriteAllText(original, orig); File.WriteAllText(withBlock, with); File.WriteAllText(older, old);
        }
        List<Block> one = new List<Block> { hs };
        List<bool> on = new List<bool> { true }, off = new List<bool> { false };

        // 1. copy of the current file (block installed): on -> off -> on -> off -> on
        File.Copy(withBlock, target);
        Check("state of copy = Installed", Core.StateOf(ScriptFile.Read(target).Text, hs) == BlockState.Installed);
        Check("on while on: nothing written", Core.Apply(target, one, on, backups) == null && Same(target, withBlock));
        string bk = Core.Apply(target, one, off, backups);
        Check("off: backup made and equals the file before", bk != null && Same(bk, withBlock));
        Check("off: bytes equal the original without block", Same(target, original));
        Check("off while off: nothing written", Core.Apply(target, one, off, backups) == null);
        Core.Apply(target, one, on, backups);
        Check("on: bytes equal the file the old installer wrote", Same(target, withBlock));
        Core.Apply(target, one, off, backups);
        Check("off again: bytes equal the original", Same(target, original));
        Core.Apply(target, one, on, backups);
        Check("on again: bytes equal the installer result", Same(target, withBlock));
        Check("CRLF kept, no lone LF", !File.ReadAllText(target).Replace("\r\n", "").Contains("\n"));
        Check("io/os/lfs still sanitized", File.ReadAllText(target).Contains("sanitizeModule('io')") && File.ReadAllText(target).Contains("_G['require'] = nil"));

        // 2. older block version gets replaced by the current one
        if (older != null)
        {
            File.Copy(older, target, true);
            Check("older file: state = InstalledOtherVersion", Core.StateOf(ScriptFile.Read(target).Text, hs) == BlockState.InstalledOtherVersion);
            Core.Apply(target, one, on, backups);
            Check("older file: updated to the current block = installer result", Same(target, withBlock));
            File.Copy(older, target, true);
            Core.Apply(target, one, off, backups);
            Check("older file: off gives the original", Same(target, original));
        }

        // 3. LF file and UTF-8 BOM stay as they are
        string lf = File.ReadAllText(original).Replace("\r\n", "\n");
        File.WriteAllText(target, lf, new System.Text.UTF8Encoding(true));
        byte[] before = File.ReadAllBytes(target);
        Core.Apply(target, one, on, backups);
        byte[] mid = File.ReadAllBytes(target);
        Check("LF+BOM file: BOM kept, no CR added", mid[0] == 0xEF && !mid.Contains((byte)13));
        Core.Apply(target, one, off, backups);
        Check("LF+BOM file: on/off gives identical bytes", File.ReadAllBytes(target).SequenceEqual(before));

        // 4. file without anchor: refuse, unchanged
        File.WriteAllText(target, "dofile('Scripts/ScriptingSystem.lua')\r\n");
        before = File.ReadAllBytes(target);
        bool refused = false;
        try { Core.Apply(target, one, on, backups); } catch (ApplyException) { refused = true; }
        Check("no anchor: refused and unchanged", refused && File.ReadAllBytes(target).SequenceEqual(before));

        // 5. read-only file: clear message, unchanged
        File.Copy(original, target, true);
        File.SetAttributes(target, FileAttributes.ReadOnly);
        string msg = null;
        try { Core.Apply(target, one, on, backups); } catch (ApplyException e) { msg = e.Message; }
        File.SetAttributes(target, FileAttributes.Normal);
        Check("read-only: message about rights, unchanged", msg != null && msg.Contains("write access") && Same(target, original));

        // 6. import: detection, already present, differs, broken pairs, round trip
        List<string> warn = new List<string>();
        List<FoundBlock> fb = Importer.Find(ScriptFile.Read(withBlock).Text, blocks, blocksDir, warn);
        Check("import: 1 block found in the installed file, no warnings", fb.Count == 1 && warn.Count == 0 && fb[0].Block.Short == "HawgSave");
        Check("import: same content as blocks\\hawgsave.lua = AlreadyPresent", fb[0].State == ImportState.AlreadyPresent && fb[0].TargetFile == "hawgsave.lua");
        Check("import: nothing found in the original file", Importer.Find(ScriptFile.Read(original).Text, blocks, blocksDir, warn).Count == 0 && warn.Count == 0);
        if (older != null)
        {
            fb = Importer.Find(ScriptFile.Read(older).Text, blocks, blocksDir, warn);
            Check("import: older version = Differs, target hawgsave.lua", fb.Count == 1 && fb[0].State == ImportState.Differs && fb[0].TargetFile == "hawgsave.lua");
        }

        string importDir = Path.Combine(work, "blocks_import");
        Directory.CreateDirectory(importDir);
        fb = Importer.Find(ScriptFile.Read(withBlock).Text, new List<Block>(), importDir, warn);
        Check("import: unknown block in an empty blocks dir = New, hawgsave.lua", fb.Count == 1 && fb[0].State == ImportState.New && fb[0].TargetFile == "hawgsave.lua");
        string written = Importer.Write(fb[0], importDir);
        Check("import: written file is byte-equal to blocks\\hawgsave.lua", Same(written, Path.Combine(blocksDir, "hawgsave.lua")));
        List<Block> imp = Core.LoadBlocks(importDir, err);
        File.Copy(withBlock, target, true);
        Core.Apply(target, imp, off, backups);
        bool rtOff = Same(target, original);
        Core.Apply(target, imp, on, backups);
        Check("import round trip: imported block off/on gives original / installer result", rtOff && Same(target, withBlock));
        fb = Importer.Find(ScriptFile.Read(withBlock).Text, imp, importDir, warn);
        Check("import: after import the block counts as AlreadyPresent", fb.Count == 1 && fb[0].State == ImportState.AlreadyPresent);

        string broken = "x = 1\r\n--Foo begin (a)\r\nprint(1)\r\n--Bar begin\r\nprint(2)\r\n--Bar end\r\n--Foo end\r\n" +
                        "--Baz end\r\n--Qux begin\r\nprint(3)\r\n--Quux end\r\n--Ok begin (fine)\r\nprint(4)\r\n--OK END\r\n--Open begin\r\nprint(5)\r\n";
        warn = new List<string>();
        fb = Importer.Find(broken, new List<Block>(), null, warn);
        Check("broken pairs: only the good block imported", fb.Count == 1 && fb[0].Block.Short == "Ok" && fb[0].Block.Description == "fine");
        Check("broken pairs: nested, stray end, wrong end, unfinished = 4 warnings", warn.Count == 4);
        foreach (string w in warn) Console.WriteLine("      warning: " + w);
        Check("broken pairs: raw text keeps CRLF", fb.Count == 1 && fb[0].Raw == "--Ok begin (fine)\r\nprint(4)\r\n--OK END");

        // 7. delete: block leaves MissionScripting.lua, other text stays, the block file is moved to the backup folder
        string delDir = Path.Combine(work, "blocks_delete"), delBackup = Path.Combine(work, "backup", "blocks");
        Directory.CreateDirectory(delDir);
        foreach (string p in Directory.GetFiles(blocksDir, "*.lua")) File.Copy(p, Path.Combine(delDir, Path.GetFileName(p)));
        string gone = "--Gone begin (removed on GitHub)\r\nlocal a = 1\r\n--Gone end\r\n";
        File.WriteAllText(Path.Combine(delDir, "gone.lua"), gone);
        List<Block> all = Core.LoadBlocks(delDir, err);
        int gi = all.FindIndex(b => b.FileName == "gone.lua");
        File.Copy(withBlock, target, true);
        Core.Apply(target, new List<Block> { all[gi] }, on, backups);
        bool wasIn = Core.StateOf(ScriptFile.Read(target).Text, all[gi]) == BlockState.Installed;
        Core.Apply(target, new List<Block> { all[gi] }, off, backups);
        Check("delete: only this block leaves MissionScripting.lua, HawgSave stays byte-exact", wasIn && Same(target, withBlock));
        string moved = Core.DeleteBlockFile(delDir, "gone.lua", delBackup);
        Check("delete: file gone from blocks, exact copy in the backup folder", !File.Exists(Path.Combine(delDir, "gone.lua")) && File.ReadAllText(moved) == gone);
        Check("delete: the other block files stay", Directory.GetFiles(delDir).Length == all.Count - 1);
        Check("delete: file already gone = no error", Core.DeleteBlockFile(delDir, "gone.lua", delBackup) == null);
        File.WriteAllText(Path.Combine(delDir, "gone.lua"), gone);
        Check("delete: same name again keeps both copies", Core.DeleteBlockFile(delDir, "gone.lua", delBackup) != moved && File.Exists(moved));
        Check("delete: two files with the same markers are recognised",
              Core.SharesMarkers(new List<Block> { hs, all[gi], Block.Parse(gone, "copy.lua") }, 1) && !Core.SharesMarkers(all, gi));

        SavegameTests(work, blocksDir);
        CampaignTests(work, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(blocksDir)), "campaigns"));
        UpdaterTests(work);

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        return fails == 0 ? 0 : 1;
    }
}
