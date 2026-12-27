# AMMDD 0.6.12

**Automatic Modded Mission Dependency Downloader for Nuclear Option**

[Download AMMDD.zip](https://github.com/Leopodeo/AMMDD/releases/download/ammdd-v0.6.12/AMMDD.zip) · [Release notes](https://github.com/Leopodeo/AMMDD/releases/tag/ammdd-v0.6.12) · [NOInfantry Complete](https://github.com/Leopodeo/NOInfantry/releases/tag/noinfantry-v0.9.22)

AMMDD checks a mission’s required mods and audio before the game loads it. You can inspect each supported download, review the source and checksum, then decide what to install. **This release uses one BepInEx plugin DLL. The separate restart program has been removed.**

## Installation

1. Close Nuclear Option. Keep your settings in `BepInEx/config`.
2. **Replace the whole old `MissionModChecker` folder.** Merging folders or replacing only the DLL can leave the old `RestartNuclearOption.exe` behind.
3. For standalone AMMDD, extract `MissionModChecker` to `Nuclear Option/BepInEx/plugins`. The plugin is `MissionModChecker/MissionModChecker.dll`.
4. If you have NOInfantry 0.9.22 Complete, its `NOInfantry/MissionModChecker` folder already contains this release. Use one copy. [Bundled installation](BUNDLED_AMMDD.md)

Built for Nuclear Option 0.35.4 and [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) on Windows. AMMDD itself does not require the infantry mod.

## Playing a mission

- Choose a local or Steam Workshop mission in Single Player. If something is missing, choose **Review downloads**. You can retry failed downloads, skip one or go back before installing.
- Check the release source, version and hash. Mods can run code. Install only packages you trust. If AMMDD cannot verify a compatible package, use **Manual options**.
- Select **Install mods**, then **Quit & resume**. When the game has closed, press **Play** in Steam within 10 minutes. AMMDD checks the mission, requirements and loaded mods again before starting the same mission in single player. A changed mission, missing requirement or expired request stops automatic play.
- Select **Later** or press Escape to keep the files without queuing a mission. You can relaunch normally and pick any mission. Partial installs require you to finish the remaining steps manually.
- **Apply audio** verifies approved audio packs without restarting when the required editor plugin is already loaded.
- NOMM catalog lookup, package IDs and modpack export remain available. **NOMM page** opens the download page. If you configured the local NOMM path you can copy it. AMMDD no longer starts another application directly.

## Creating missions

Use **Required mods** in the mission editor parameters or press **F8**. Save the mission first. Choose the plugin ID, minimum version and optional release link. Use **Add audio pack** for a supported pack with a SHA-256 checksum. Save the requirements with the mission. Include the matching `.required-mods.json` file when sharing a folder. AMMDD adds that file to the game's Workshop upload list.

## Installation limits

Automatic installation accepts supported GitHub release assets. An ambiguous selection requires a direct link. Identical ZIP aliases with matching published hashes count as one download. The installer will not install a second copy of AMMDD from NOInfantry Complete. It rejects executable helpers, archive links, path traversal and conflicting plugin copies.

The two previously supported pinned updates still require the expected plugin ID, path, archive checksum and a newer version. If the OS prevents replacement, close the game and update that mod manually. AMMDD does not force files open or create background tasks.

## Build and verification

Run `pwsh -NoProfile -File ./Build.ps1` from this checkout with PowerShell 7 and the game installed. Use `-GamePath` for another install location. Supply `-Fixtures` to run the optional ZIP tests with local copies of NOInfantry-v0.7.49.5.zip, NOEditorTools-v0.8.4.zip and ConfigurationManager-18.4.1.zip. The game and test packages are local references. The only runtime output is `dist/BepInEx/plugins/MissionModChecker/MissionModChecker.dll`.

The release build passed 174 automated checks with those fixtures plus the game API checks. In an isolated test, the in-game button created a one-use request after a simulated install. The next launch opened the intended local mission and consumed the request. Live Workshop downloads and individual antivirus products were outside that test.

AI-assisted development, UI and testing. [Game attribution](GAME_ATTRIBUTION.md)
