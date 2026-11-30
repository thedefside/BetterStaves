# BetterStaves

A Valheim BepInEx mod for four magic staves:

- Dundr uses blue gemstones instead of red gemstones for crafting and upgrades.
- Staff of Frost hides the bright frost projectile impact visuals.
- Staff of Fracturing suppresses projectile impact sounds and camera shake.
- Staff of Protection hides the distorting bubble and adds a red glow.

The staff changes do not intentionally alter damage, protection, or other combat mechanics.

## Installation

Install with a Thunderstore-compatible mod manager, or install BepInExPack for Valheim and copy `BetterStaves.dll` into `BepInEx\plugins\BetterStaves`. Install the mod on the dedicated server and all clients for multiplayer. ServerSync is bundled; a separate ServerSync installation is not required.

## Configuration

The configuration file is `BepInEx\config\com.thedefside.betterstaves.cfg`. Each of the sections `Dundr`, `Staff of Frost`, `Staff of Fracturing`, and `Staff of Protection` has an `Enabled` option. All four default to `true`. A dedicated server with the mod installed synchronizes and locks these settings for connected clients. Changes to the shield presentation apply to existing shield effects; newly spawned projectile effects use the current setting.

## Build

The project references a local Steam Valheim installation and Gale Default profile by default:

```powershell
dotnet build .\BetterStaves.csproj -c Release
```

Set `ValheimManagedDir` and `BepInExCoreDir` as MSBuild properties if the game or BepInEx is installed elsewhere. The output is `bin\Release\netstandard2.1\BetterStaves.dll`. ServerSync is merged into the DLL; its license is in `lib\ServerSync.LICENSE.txt`.

## Testing

In game, check Dundr's crafting and upgrade costs; frost impacts; both Fracturing explosion sizes; and Protection on yourself and other friendly entities. Repeat with each option disabled. For multiplayer, verify the server's settings override clients and the effects are visible consistently to other players. Check BepInEx's log for warnings or errors.
