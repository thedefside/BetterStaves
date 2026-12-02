# BetterStaves

A Valheim BepInEx mod for four magic staves:

- Dundr uses blue gemstones instead of red gemstones for crafting and upgrades.
- Staff of Frost hides the launch and impact smoke while retaining projectile particles and other visuals.
- Staff of Fracturing reduces projectile impact sound volume by 75% and suppresses camera shake.
- Staff of Protection replaces the distorting bubble with a choice of four shield visuals, including a steady red body glow by default.

[Watch the BetterStaves video](https://youtu.be/dm6qn6DXxBc).

The staff changes do not intentionally alter damage, protection, or other combat mechanics.

## Installation

Install with a Thunderstore-compatible mod manager, or install BepInExPack for Valheim and copy `BetterStaves.dll` into `BepInEx\plugins\BetterStaves`. Install the same mod version on the dedicated server and all clients for multiplayer. ServerSync is bundled; a separate ServerSync installation is not required.

## Configuration

The configuration file is `BepInEx\config\com.thedefside.betterstaves.cfg`. Each of the sections `Dundr`, `Staff of Frost`, `Staff of Fracturing`, and `Staff of Protection` has an `Enabled` option. All four default to `true`. A dedicated server with the mod installed synchronizes and locks these settings for connected clients. Changes to the shield presentation apply to existing shield effects; newly spawned projectile effects use the current setting.

Under `Staff of Protection`, `Visual Style` selects `Glow` (default, steady red particles around the body), `Potion` (looping healing-potion trails without the pulsing flare), `Wisp` (a small red orb orbiting the character), or `Matte` (a translucent red bubble without distortion). This option is synchronized by the server and can be changed while a shield is active.

## Build

The project references a local Steam Valheim installation and Gale Default profile by default:

```powershell
dotnet build .\BetterStaves.csproj -c Release
```

Set `ValheimManagedDir` and `BepInExCoreDir` as MSBuild properties if the game or BepInEx is installed elsewhere. The output is `bin\Release\netstandard2.1\BetterStaves.dll`. ServerSync is merged into the DLL; its license is in `lib\ServerSync.LICENSE.txt`.
