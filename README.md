# AMMDD — Automatic Modded Mission Dependency Downloader

A standalone utility for Nuclear Option to check mission manifests, install approved dependencies including custom audio, and restart to load newly installed mods.

**[Download AMMDD 0.6.11](https://github.com/Leopodeo/AMMDD/releases/download/ammdd-v0.6.11/AMMDD.zip)** · [Release notes](https://github.com/Leopodeo/AMMDD/releases/tag/ammdd-v0.6.11)

Requires Nuclear Option 0.35 and [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6). Close the game and extract the `MissionModChecker` folder into `Nuclear Option/BepInEx/plugins`. AMMDD is also bundled with [NOInfantry Complete](https://github.com/Leopodeo/NOInfantry); avoid duplicate installations.

**AI disclosure:** AI-assisted code, UI and build. Compatibility playtest compiled against Steam build 27560655. 72 manifest/editor tests and 48 package checks passed; native install/restart flow still requires live confirmation.

## Building
Run `Build.ps1` in PowerShell 7, optionally setting `-GamePath` to your installed game. Game and BepInEx assemblies are local references, not distributed here. `RestartNuclearOption.cs` is the restart-helper source. Original [published source](https://github.com/Leopodeo/NOInfantry/tree/ammdd-v0.6.11/Development/BundledAMMDD). [Game attribution](GAME_ATTRIBUTION.md).
