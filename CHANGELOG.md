# Changelog

## 1.2.0

- Integrate SummonNPC's Dead Raiser appearance and naming options under one synchronized configuration section.
- SummonNPC 0.7.1 or later is skipped when BetterStaves is installed.
- `NPC Names` now defaults to `Default`, which keeps the game's random summon names; a custom list still overrides them.

## 1.1.0

- Add configurable Trollstav changes: one summoned troll, health based on staff level, and experience for successful summons. Vanilla Blood Magic damage scaling is unchanged.

## 1.0.1

- Limit Frost and Protection visual changes to their effect objects, addressing multiplayer summon visibility issues.
- Use a generated glow texture for Protection's Glow and Wisp styles to avoid conflicts with texture overrides.

## 1.0.0

- Add independently configurable improvements for Dundr and the Staves of Frost, Fracturing, and Protection.
- Synchronize settings from dedicated servers using bundled ServerSync.
- Hide frost launch and impact smoke while retaining projectile particles and other visuals.
- Restore Fracturing explosion sounds at 25% volume while keeping camera shake disabled.
- Replace the Protection bubble with a steady red body glow by default, with potion trails, an orbiting red wisp, or a matte bubble available as alternatives.
