# Development notes

How the code is built up, which rules it must keep, and where to start for typical changes. What the program does for
its user is in the [README](../README.md); this file does not repeat it.

## Basics

- C# 5, WinForms, .NET Framework 4.x, compiled by the `csc.exe` that is part of Windows. No project file, no packages.
  So no `$"..."`, `?.`, `nameof`, `=> ` members or `out var`. A new source file must be added to `build.cmd`,
  `tests\ui.cmd` and, if it holds logic without UI, `tests\test.cmd`.
- The program is one exe that works in its own folder (`baseDir`). It writes nowhere else except the chosen
  `MissionScripting.lua` and, for savegames, backups and new campaigns, `Saved Games\DCS`; the switch for Fog of War changes the installed mission file.
- **History of the name:** MissionScripting Manager in `blitzkneisser/dcs-missionscripting-manager` until 1.4.0. Copies of that time ask the old
  address for updates and rely on GitHub's redirect: never create a repository with the old name. They replace their own exe, so the
  program also has to work as `MissionScriptingManager.exe`. The AppId of the installer stays the same for ever.

| File | Content |
|---|---|
| `src\Core.cs` | `Block` (parse a block file), `ScriptFile` (bytes, BOM, line endings), `Core` (state, compute, apply, delete), `Importer` |
| `src\Savegames.cs` | `SaveRule` (the `-- saves:` line of a block), `Savegames` (find and move savegames at the old place, folder of DCS in Saved Games) |
| `src\Backups.cs` | `SaveSlot` (one campaign: back up, restore, list), comments in `backups\comments.txt` |
| `src\Campaigns.cs` | 4S campaigns: data from `campaigns\` (built into the exe), the rule for a possible front (`Give`, `Settle`, `Possible`), own presets, installed missions, `Start`, renamed versions (`Rename`), the map view in the mission file (`SetFogOfWar`) |
| `src\Updater.cs` | `Settings`, `DcsLocator`, `Log`, `Http`, `Hash`, `Manifest` + `SelfUpdate` (app), `SyncState` + `BlockSync` (block files) |
| `src\MainForm.cs` | Main window: tabs and the tab Persistence. Layout in the constructor, then sections for tabs, window frame, updates, local files, content |
| `src\CampaignPage.cs`, `src\MapEditor.cs` | Tab Campaigns: choice, editor steps with undo, start; the map only draws and reports clicks |
| `src\SavegamePage.cs` | Tab Savegames |
| `src\InputDialog.cs` | Asks for one line of text |
| `src\ImportDialog.cs` | Import dialog |
| `src\Controls.cs` | `Theme` (all colours) and the self-drawn controls (`RoundButton`, `MissionCard`, ...) |
| `src\Support.cs` | Support button and window; the same file in all three apps except for the namespace |
| `src\Version.cs` | The only place for the version, and the GitHub addresses |

`Core.cs`, `Savegames.cs`, `Backups.cs`, `Campaigns.cs` and `Updater.cs` must not use WinForms: `tests\test.cmd` compiles them without the UI. Put logic there and
keep the forms and pages to showing things and asking questions.

## Files next to the exe

| File | Written by | Meaning |
|---|---|---|
| `blocks\*.lua` | sync, import, installer | one card each |
| `settings.ini` | `Settings` | path, update switch, optional test addresses |
| `blocks.state` | sync | `file=sha` of the version downloaded from GitHub: tells "unchanged" from "edited here" |
| `shipped.state` | `tools\package.ps1` | `file=sha,sha,...` all versions the repository ever had, so blocks from the installer count as downloaded |
| `remote.state` | sync | `file=sha` list of GitHub at the last successful check: decides what is a local file |
| `presets\<mission>\*.txt` | `Campaign.SavePreset` | own campaign presets, same format as a start savegame |
| `backup\` | `Core.Apply` | `MissionScripting_<time>.lua` before every write |
| `backup\blocks\` | `Core.DeleteBlockFile` | deleted block files |
| `update.log` | `Log` | update checks, deletions, errors of background work |

SHA here always means the git blob SHA (`Hash.GitBlob`), which is what the GitHub contents API lists. The three
`.state` files share one format and one reader (`SyncState`); lines starting with `#` are comments.

## Main flows

- **Load** (`LoadAll`): reads `blocks\` and `MissionScripting.lua`, creates the cards anew. `blocks`, `states` and
  `cardList` are parallel lists with the same index. `LoadAll` resets the switches; use `ReloadKeepingSwitches` when
  the user may have unsaved switch changes.
- **Apply** (`DoApply` > `Core.Apply` > `Core.Compute`): only blocks in the passed list are touched. Order: compute,
  stop if nothing changes, refuse while DCS runs, backup, write.
- **Block sync** (`StartBlockSync`): runs on a thread pool thread. `BlockSync.Plan` decides per file (table below),
  results go back through `Ui(...)`. It never deletes a local file.
- **Local files** (`UpdateLocal`): `BlockSync.IsLocalOnly` = name missing in `remote.state`. An empty or missing list
  means "never checked" and marks nothing. `blocks.state` only chooses the wording "no longer on GitHub" / "not on GitHub".
- **Delete** (`DeleteSelected`): only for local files, not during a sync. If the block is in `MissionScripting.lua`,
  `Core.Apply` runs for this one block first; only then the file moves to `backup\blocks\`. If the first step fails,
  nothing is deleted. If another block file has the same markers, `MissionScripting.lua` is left alone.
- **Savegames** (`Savegames.Find`, `MoveSaves`): only for blocks that are in `MissionScripting.lua` and whose file has a `-- saves:` line.
  `Savegames.Move` updates an older block first, because that one only knows the old place, then copies to `backups\` and moves.
- **Folder of DCS** (`Savegames.Locate`): a game uses `DCS` or the name in `dcs_variant.txt`. The standalone server (`IsServer`: no `bin\DCS.exe`)
  has other names and may leave several folders, so the newest `Logs\dcs.log` decides. `MainForm.Missions` also reads the mission list in
  `Config\serverSettings.lua`. The folder and the result are written to `update.log`.
- **Campaigns** (`CampaignPage.Reload` > `Campaign.Installed`): the tab exists only when a mission file or a savegame is found. A click on the
  map goes through `Campaign.Give`, which returns the new situation or the reason why not; `Settle` then makes cut off places neutral and
  gives holes behind a front to the side around them. `Campaign.Start` backs up through `SaveSlot.Store` and writes the save.
- **Renamed version** (`former` and `since` in the campaign data): a mission file with today's name counts only from version `since` on.
  `Campaign.Rename` runs with **Move...** / **Rename...** (`MainForm.MoveSaves`), only once the new mission is installed. The line
  `slots=dynamic` tells savegames of today's `_sp` from those of the older one; `core\cp_save.lua` of the missions follows the same rules.
- **Fog of War** (`Campaign.SetFogOfWar`): changes `optionsView` in a copy of the `.miz`, compares all other files in it, then swaps the two.
  The mission reads the setting at the start and leaves out its marks (from version `fog` in the campaign data on).
- **App update** (`CheckAppUpdate`, `SelfUpdate.Install`): `manifest.json` of the latest release, SHA256 check, the
  running exe is renamed to `.old` and removed at the next start.

| Local file | On GitHub | `blocks.state` | Sync action |
|---|---|---|---|
| missing | any | any | `Add` |
| same SHA | same | same / other or none | `UpToDate` / `Adopt` |
| other SHA | newer | none | `SkipOwn` (own or imported block) |
| other SHA | newer | equals local | `Update` |
| other SHA | newer | differs from local | `AskLocalChange` |
| exists | missing | any | none, shown as local file |

The status line shows one message at a time; the order of the `if` chain in `UpdateInfo` is the priority.

## Rules to keep

- `MissionScripting.lua` is written only by `Core.Apply`, only after a click of the user, always with a backup.
  Everything outside the blocks stays byte for byte.
- The first and last line of a block identify it in installed files. **Never change the markers of a published
  block:** the old version could then no longer be found, updated or removed.
- Files in `blocks\` are compared byte for byte. `.gitattributes` keeps git from changing their line endings.
- A file pushed to `blocks\` on `main` reaches all users at their next check, without a release. A file removed or
  renamed there stays on their computers as a local file.
- A `-- saves:` line comes from the internet: `SaveRule` accepts only plain file names and a folder directly below `persistence\`.
- User files are never deleted without a question, and deleted ones stay in `backup\`.
- No personal paths or real DCS files in this public repository (`tests\fixtures` is ignored by git).

- A 4S savegame, backup or preset is only written by `Campaigns.cs` and `Backups.cs`. Deleting (`SaveSlot.DeleteSave`, `Delete`) goes to the Recycle Bin and only after a question. The running campaign is always backed up before it is replaced.

## Typical changes

- **Campaign data** (`campaigns\*.json`, `*.jpg`): generated from the sources of the missions, do not edit by hand. New files there are built in
  by `build.cmd` and both test scripts without a change. `needs` is the first mission version that has all places.
- **New mission block:** add `blocks\<name>.lua` (begin and end marker, see README), list it in the README, run
  `tests\test.cmd`, push. No version change.
- **Savegames of a mission move:** new version of the block that writes to the new folder, still reads the old one, and has a line
  `-- saves: <files> -> persistence/<folder>` (syntax in `src\Savegames.cs`). No change in the program.
- **New button in the main window:** create and place it in the `MainForm` constructor, add it to `Controls.AddRange`,
  set `Anchor` (the window can be resized, `AutoScaleMode` is off). Logic goes to `Core.cs` or `BlockSync`.
- **New hint on a card:** property on `MissionCard` (`Controls.cs`), drawn in `OnPaint`, set in `LoadAll` or
  `UpdateLocal`.
- **New setting:** `settings.Get(key, default)` / `Set` + `Save`; add it to the README.
- **New file next to the exe:** add it to the table above, to `.gitignore`, and decide in
  `installer\MissionManager.iss` whether uninstalling removes it.
- **Release:** version in `src\Version.cs`, `release-notes\v<version>.md`, both tests, commit, push, then push the tag
  `v<version>`. The workflow does the rest. `build.cmd setup` makes the same files locally but empties `dist\` first.

## Tests

- `tests\test.cmd`: logic in `Core.cs`, `Savegames.cs`, `Backups.cs`, `Campaigns.cs` and `Updater.cs`, also run by the release workflow.
- `tests\ui.cmd`: opens the real window on a synthetic installation in `tests\work_ui`, offline, and checks labels,
  delete button, savegame offer, questions, campaigns and backups. Needs a desktop and DCS closed. It saves screenshots there. It reaches private members
  of `MainForm` and the pages by name, so renaming them means changing `tests\UiTest.cs`.
- To try update sources by hand, set `BlocksApiUrl` / `UpdateManifestUrl` in `settings.ini`; `file:///` addresses work.
