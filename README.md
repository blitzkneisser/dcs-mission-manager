# MissionManager

A small Windows tool for DCS World missions that keep their progress:

- **Campaigns**: start a campaign of the Small Scale Skirmish Series (4S: Black Sea Shanty, Mind the Gap) from a preset, or decide on a
  map who holds which place. This tab only appears when one of these missions is found.
- **Savegames**: back up campaigns with a comment, and restore them.
- **Persistence**: add or remove the save blocks of missions in `<DCS>\Scripts\MissionScripting.lua` with one switch per mission.

Until version 1.4.0 it was called MissionScripting Manager. Installed copies update to the new name by themselves; a copy updated
from inside the program keeps its old file name, the installer replaces it and its shortcuts.

![Screenshot](screenshot.png)

## Install

Download from the [latest release](https://github.com/blitzkneisser/dcs-mission-manager/releases/latest):

- **`MissionManager-Setup-<version>.exe`** (recommended): installs for the current user only, no admin
  rights needed, into `%LOCALAPPDATA%\Programs\MissionManager`, with a Start menu entry and an optional
  desktop icon. Uninstall via Windows Settings > Apps. Uninstalling or upgrading never deletes `settings.ini`,
  `backup\`, `presets\` or any block file (your own, imported or edited blocks stay).
- **`MissionManager-<version>-portable.zip`**: unzip anywhere and start `MissionManager.exe`.
- `MissionManager.exe`: the program alone (it downloads the blocks on first start).

Requires Windows 10/11 (.NET Framework 4.x is part of Windows).

**SmartScreen:** releases up to now are not code-signed (signing via SignPath is being set up, see
[Code signing policy](#code-signing-policy)), so Windows may show "Windows protected your PC" on the first start.
Click **More info** > **Run anyway**. Every download is listed with its SHA256 in the release's `manifest.json`
if you want to check it (`Get-FileHash <file>` in PowerShell).

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by
[SignPath Foundation](https://signpath.org).

- Only release files built by the GitHub Actions workflow (`.github/workflows/release.yml`) from the public
  source code of this repository are signed: `MissionManager.exe` and
  `MissionManager-Setup-<version>.exe`. Local builds are never signed.
- Every signing request is approved by hand.
- Team roles:
  - Committers (may change the source without further review): [blitzkneisser](https://github.com/blitzkneisser)
  - Reviewers (review contributions from others, e.g. pull requests): [blitzkneisser](https://github.com/blitzkneisser)
  - Approvers (approve each signing request): [blitzkneisser](https://github.com/blitzkneisser)

### Privacy

This program collects no personal data and sends no user data anywhere. The only network access is the update
check: when **Check for updates on start** is on (default; it can be switched off in the title bar) or when you
click **Get latest blocks** or **Update**, it downloads the release information (`manifest.json`), the list of
block files and the files themselves from GitHub (github.com, api.github.com, raw.githubusercontent.com). These
are plain downloads; like any web request they reveal your IP address and the app version (user agent) to
GitHub, see the [GitHub Privacy Statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).
Everything else (settings, backups, logs) stays on your computer.

## Campaigns

1. Close DCS. Pick the mission and its version (`_mp`: several players, `_sp`: one player on a local server). They are found in `Saved Games\DCS\Missions` and its subfolders, and in the mission list of a server.
   If the tab is missing, `update.log` next to the program names the DCS folder it looked in.
2. Pick a preset under **START**, or change it on the map: choose a side above the map, then click the places it gets.
   **Clear** makes everything neutral except the home bases, **Undo** takes back one step.
3. **Start campaign**. A running campaign of this version is backed up first (tab Savegames) and needs a second click.

Only possible situations can be made: every place of a side is connected to its home base through its own places, and neutral places lie
between the two sides, never behind a front. What follows from a click is changed with it and named in the status line. Orange lines are
roads between places of different owners, dashed lines connections without a road.

**Save preset...** keeps the situation on the map as your own preset, **Delete** removes one of your own. The presets of the missions
cannot be deleted or replaced. Own presets are text files in `presets\` next to the program.

The mission needs the block `4S_save` (tab Persistence), otherwise it could not load the campaign.

**DCS Fog of War instead of the marks** decides how enemies appear on the F10 map (missions from Black Sea Shanty 1.13.0 and Mind the Gap 1.6.0 on):

- Off: the mission marks enemy ground groups your side sees and aircraft on your radar.
- On: the marks are off, and DCS itself shows what your side detects.

The switch changes this one setting in the mission file at once. The running campaign goes on. In multiplayer the setting counts for everybody on
the server.

`_sp` was called `_sp_dyn` before these versions. When the new mission is installed and there are savegames with the former name, the program
offers to rename them with their backups (**Rename...**). The campaign goes on. Savegames of the older `_sp` with fixed slots move to the
backups as `_sp_fixed`.

## Savegames

The left list shows the campaigns of all missions whose block names a savegame folder, the right one the backups of the chosen campaign.

- **Back up...** copies the campaign, with a comment if you like. This also works while DCS is running.
- **Restore...** puts a backup in place of the running campaign, after a question. The present state is backed up first. DCS must be closed.
- **Change comment...** and **Open folder** do what they say. The backups are plain copies in `Saved Games\DCS\persistence\<mission>\backups`,
  the comments are in `comments.txt` there.
- **Delete savegame...** ends the running campaign: its savegame goes to the Recycle Bin, the backups stay, and the mission begins a new campaign.
  DCS must be closed. For an entry that only has backups the button deletes all of them.
- **Delete...** under the right list deletes the chosen backup. Both ask first, and deleted files go to the Recycle Bin. Nothing is ever deleted on its own.

## Persistence

1. Start MissionManager. The path to `MissionScripting.lua` is detected automatically (registry,
   Steam libraries, common install folders); if not, pick it with **Browse...**.
2. Turn the orange switch of a mission on or off (click the switch, double-click the card or press Space).
   A switch that is on at start means: the block is in the file right now. Clicking a card shows the block on the right.
3. Click **Apply**.

After a DCS update or repair (which restores the original file) just start the tool and click **Apply** again.

## What Apply does

- Refuses while `DCS.exe` or `DCS_server.exe` is running.
- Makes `backup\MissionScripting_<timestamp>.lua` before every write.
- Inserts blocks right before `--Sanitize Mission Scripting environment` (followed by one blank line, like the
  original installers) or removes them completely. An older version of a block is replaced by the current one.
- Keeps line endings (CRLF), BOM and the rest of the file byte for byte.
- `io`, `os`, `lfs` and `require` stay blocked for missions. Only what a block itself offers becomes available.
- Without write access (for example when DCS is installed under "Program Files") it shows a clear message
  ("Run as administrator").

`MissionScripting.lua` is only ever written when you click **Apply** or confirm deleting a block that is still in it
(see below), never by an update.

## Local files and deleting blocks

- A card with the label **LOCAL FILE** is a block file that this repository does not have: it was removed or renamed
  here, or it is your own or an imported block. The line above the preview says which ("no longer on GitHub" or
  "not on GitHub"). The label needs at least one successful check (at start or with **Get latest blocks**); after
  that the last known list is used, also offline.
- **Delete file** (above the preview) deletes the selected local file after a confirmation. If its block is still in
  `MissionScripting.lua`, it is removed there too (with a backup, and only while DCS is closed). Other switch changes
  are not applied by this.
- The deleted file is moved to `backup\blocks\`; **Import blocks...** brings it back.
- Blocks that are still on GitHub cannot be deleted, because the next check would download them again. Turn their
  switch off instead.

## Savegames at the old place

Savegames have a folder for each mission in `Saved Games\DCS\persistence`. When the tool finds savegames of an installed block directly in
`Saved Games\DCS`, where they were until 2026-12-27, the status line offers **Move...**. After a question it

- updates an older version of the block in `MissionScripting.lua` first (with a backup), because that one only knows the old folder;
- copies every file to `persistence\<mission>\backups\`, then moves it. A savegame that already exists in the new folder is kept.

Nothing is moved while DCS is running. Without moving, the new blocks still read a save at the old place as long as there is none in the new folder.

## Updates

- **Check for updates on start** (switch in the title bar, on by default) checks in the background, without
  delaying the window:
  - **App:** if a newer release exists, an orange **Update to v...** button appears in the title bar. It downloads
    the new exe, checks its SHA256 against the release's `manifest.json`, replaces the exe and restarts the tool.
    A download with a wrong checksum is rejected and nothing is changed.
  - **Blocks:** new and changed block files from the `blocks\` folder of this repository are downloaded
    (each checked against its git SHA).
- **Get latest blocks** does the block part on demand (also when the automatic check is off) and shows a summary,
  for example "1 updated, 1 new, 1 skipped (local changes)".
- Rules for block files:
  - a block that came from GitHub (or with the installer) and is unchanged here is updated;
  - a block you changed is only replaced after you confirm (with **Get latest blocks**; the automatic check skips
    it and the status line offers **Review**);
  - your own and imported blocks are never touched, even if GitHub has a file with the same name.
- Without internet the check fails silently; details are in `update.log` next to the exe.

## Configuration (text files, no rebuild needed)

- `blocks\*.lua`: one file per mission. First line = begin marker, last line = end marker, both Lua comments,
  for example `--HawgSave begin (Tankbuster Tuesday campaign save)` ... `--HawgSave end`.
  Every file becomes one card. The text in parentheses is shown as the description.
  - `hawgsave.lua`: campaign save of Tankbuster Tuesday
    (file `Saved Games\DCS\persistence\Tankbuster_Tuesday\tankbuster_save.txt`).
  - `4s_save.lua`: campaign save of the Small Scale Skirmish Series (4S): Black Sea Shanty and Mind the Gap
    (files `Saved Games\DCS\persistence\4S\4S_<mission>_<variant>.txt`; versions before the rename use `black_sea_shanty_<slot>.txt`).
  - **New mission** = put a new file into `blocks\` (or import it, see below) and start the tool.
    Blocks pushed to this repository reach all users with the next update check.
- `settings.ini` (next to the exe), all keys optional:
  - `MissionScriptingPath=...` path to MissionScripting.lua (empty = detect automatically; also set by **Browse...**)
  - `CheckForUpdates=true|false` the switch in the title bar
  - `SavedGamesPath=...` folder DCS writes to, if the detected one is wrong. Detected are `DCS`, the name in `dcs_variant.txt`, and for the
    standalone dedicated server the `DCS.<name>` with the newest log (`DCS.server`, `DCS.release_server`, ...). Needed for several servers on one computer
  - `MissionsPath=...` folder with the missions, if it is not `Missions` in that folder
  - `UpdateManifestUrl=...`, `BlocksApiUrl=...` other update sources (for testing or a fork)
- `presets\<mission>\*.txt`: your own campaign presets.
- `blocks.state` (written by the tool): which block files came from GitHub and in which version.
  `remote.state` (written by the tool): the block files on GitHub at the last check.
  `shipped.state` (comes with the installer and the ZIP): the block versions shipped with a release.

## Import blocks from an existing Lua file

**Import blocks...** reads any `.lua` file (the current MissionScripting.lua, a backup, the file of another
DCS installation) and finds all marked blocks: a line `--<Name> begin ...` up to the matching `--<Name> end`
(same name, case is ignored).

- The dialog lists every block found with a preview:
  - **new**: will be saved as `blocks\<name>.lua`, switched on by default.
  - **already present**: the same block is already in `blocks\`, shown dimmed.
  - **differs**: a block with the same markers but other content exists; it is only overwritten after confirmation.
- Imported blocks are written exactly as they are in the source file (same line endings) and appear as cards at once.
- Unfinished, nested or mismatched marker pairs are reported as warnings and not imported.
- If the configured MissionScripting.lua contains marked blocks without a file in `blocks\`, the status line
  says so at start and offers **Import now**.

## Build

How the code is organised and how to change it: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

- `build.cmd` builds `MissionManager.exe` with the C# compiler of .NET Framework 4.x that ships with
  Windows, so nothing has to be installed.
- `build.cmd setup` also packages a release into `dist\` with `tools\package.ps1`: standalone exe, portable ZIP,
  installer (needs [Inno Setup 6](https://jrsoftware.org/isinfo.php), `winget install JRSoftware.InnoSetup`;
  script in `installer\`) and `manifest.json`.
- Releases: bump `AppInfo.Version` in `src\Version.cs`, commit, push a tag `v<version>`. The GitHub Actions
  workflow `.github\workflows\release.yml` builds, tests, packages and publishes the release with the same scripts.
  Optional release notes: `release-notes\v<version>.md`.
- Code signing: when the SignPath secret and variables are set, the workflow has the exe and the setup signed by
  SignPath before it computes `manifest.json`; without them it publishes unsigned files. Setup steps:
  `.signpath/README.md`.
- `src\icon\make_icon.cmd` redraws the icon (only needed when it should change).

## Tests

`tests\ui.cmd` checks the main window (labels, deleting, moving savegames, campaigns, backups) on a synthetic installation in `tests\work_ui`.
`tests\test.cmd` works on copies in `tests\work` only, never on the real DCS file:

- Core: on/off/on with byte comparison, update of an older block version, LF + BOM file, missing anchor line,
  read-only file, import (detection, already present, differs, broken marker pairs, round trip),
  deleting a block file.
  It uses a synthetic MissionScripting.lua, so it runs anywhere (also in GitHub Actions). If `tests\fixtures`
  holds local copies of real files (`with_block.lua`, `original.lua`, `older_block.lua`, not in the repository),
  the same checks run on them too.
- Campaigns: the rule for a possible front (also with random clicks), presets, finding missions, starting; backups with comments, restoring.
- Updates: version compare, manifest parsing, SHA256 / git blob SHA, self-update rejects a wrong SHA and swaps the
  exe on a correct one, block update rules (new, update, unchanged, own block, locally changed, shipped blocks),
  local file detection, block download checks, settings and state files.

## Support

The app is free. **♥ Support** in the title bar shows two ways to support my work. The money pays for my AI subscriptions, which make
it possible for me to write new tools and missions: [Ko-fi](https://ko-fi.com/blitzkneisser) or
[Buy Me a Coffee](https://buymeacoffee.com/blitzkneisser). The app only opens the page in your browser when you click a button there.

## License

[MIT](LICENSE), Copyright (c) 2026 blitzkneisser.
