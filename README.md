# BetterStaves

A Valheim BepInEx mod for six magic staves:

- Dundr uses blue gemstones instead of red gemstones for crafting and upgrades.
- Staff of Frost hides the launch and impact smoke while retaining projectile particles and other visuals.
- Staff of Fracturing reduces projectile impact sound volume by 75% and suppresses camera shake.
- Staff of Protection replaces the distorting bubble with a choice of four shield visuals, including a steady red body glow by default.
- Dead Raiser customizes the summoned creature's body, equipment appearance, and synchronized name using the features of SummonNPC.
- Trollstav summons at most one troll in the loaded area. Its health is 600 per staff upgrade level. Troll damage retains vanilla Blood Magic scaling. A successful summon grants 1.5 base Blood Magic experience, subject to normal skill-gain modifiers.

[Watch the BetterStaves video](https://youtu.be/dm6qn6DXxBc).

![Dead Raiser body types](https://i.imgur.com/hBaeOjh.png)

The other staff changes do not intentionally alter damage, protection, or other combat mechanics.

## Installation

Install with a Thunderstore-compatible mod manager, or install BepInExPack for Valheim and copy `BetterStaves.dll` into `BepInEx\plugins\BetterStaves`. Install the same mod version on the dedicated server and all clients for multiplayer. ServerSync is bundled; a separate ServerSync installation is not required. BetterStaves includes SummonNPC's Dead Raiser changes. If both are installed, SummonNPC 0.7.1 or later will be skipped and BetterStaves will load. Remove older versions of SummonNPC, which do not have this protection.

## Configuration

The configuration file is `BepInEx\config\com.thedefside.betterstaves.cfg`. Each of the sections `Dundr`, `Staff of Frost`, `Staff of Fracturing`, `Staff of Protection`, `Dead Raiser`, and `Trollstav` has an `Enabled` option. All six default to `true`. A dedicated server with the mod installed synchronizes and locks these settings for connected clients. Changes to the shield presentation apply to existing shield effects; newly spawned projectile effects use the current setting. Existing trolls retain their assigned health when Trollstav changes are disabled.

Under `Staff of Protection`, `Visual Style` selects `Glow` (default, steady red particles around the body), `Potion` (looping healing-potion trails without the pulsing flare), `Wisp` (a small red orb orbiting the character), or `Matte` (a translucent red bubble without distortion). This option is synchronized by the server and can be changed while a shield is active.

Under `Dead Raiser`, `Body Type` selects `Male` (default), `Female`, or the original `Skeleton`; changing it or `Enabled` requires a restart. `NPC Names` supplies a comma-separated list of names; leave it blank or `Default` (the default) to keep the game's random summon names. `Hair`, `Beard`, `Hair Color`, `Skin Color`, `Helmet Prefab`, `Chest Prefab`, `Legs Prefab`, and `Cape Prefab` control appearance. `Melee Weapon`, `Bow Prefab`, `ShieldWood Appearance`, and `ShieldBronzeBuckler Appearance` change visuals only; `Default` preserves the vanilla look. `Debug Logging` is local and is not synchronized. Other Dead Raiser settings are server-synchronized. Equipment choices are populated after the item database loads; reopen the Configuration Manager after entering the world to refresh its choices.

On first use, existing settings in `com.summonnpc.valheim.cfg` are used as defaults for the corresponding Dead Raiser options; values already set in BetterStaves take precedence. The old file is not modified. The summon retains vanilla AI, combat, and spawn limits.

## Build

The project references a local Steam Valheim installation and Gale Default profile by default:

```powershell
dotnet build .\BetterStaves.csproj -c Release
```

Set `ValheimManagedDir` and `BepInExCoreDir` as MSBuild properties if the game or BepInEx is installed elsewhere. The output is `bin\Release\netstandard2.1\BetterStaves.dll`. ServerSync is merged into the DLL; its license is in `lib\ServerSync.LICENSE.txt`.
