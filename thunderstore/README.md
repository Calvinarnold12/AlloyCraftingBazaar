# AlloyCraftingBazaar

Adds the Alloyed Collective Meal Prep crafting station to the Bazaar Between Time. It's the same station Chef uses, with all the same recipes. Each craft costs lunar coins.

## Features

- The Meal Prep crafting station stands on the ledge next to the Newt.
- Each craft costs **1 lunar coin** by default, charged to the player who confirms it. A craft that can't go through, for example because of missing ingredients, costs nothing.
- A floating lunar coin cost hologram and a cost in the interact prompt show the price.
- An always-on blue outline makes the station easy to spot.
- Compatible with [BiggerBazaar](https://thunderstore.io/package/MagnusMagnuson/BiggerBazaar/), but doesn't need it.

## Requirements

- The **Alloyed Collective** DLC, enabled for the run. Without it, no station spawns.

## Multiplayer

- **Only the host needs the mod** for the station to spawn and to charge coins.
- Each player pays for their own crafts.
- The cost hologram, prompt text and outline only show for players who have the mod installed. Players without it can still craft.

## Configuration

The config file is `BepInEx/config/com.drago.AlloyCraftingBazaar.cfg`. You can also edit it in your mod manager's config editor.

| Section | Key | Default | Description |
|---|---|---|---|
| Crafting | `LunarCoinCost` | 1 | Lunar coins per craft (0 to 100). |
| Placement | `X`, `Y`, `Z`, `Yaw` | Next to the Newt | Station position and facing. |
| Placement | `PlaceKey` | F9 | Host only, in the Bazaar: moves the station to where you stand and saves the spot. |
| Visuals | `AlwaysShowOutline` | true | Keep the outline on at all times. |
| Visuals | `OutlineColor` | 2F6BFF | Outline color as a hex value. |
| Visuals | `OutlineStrength` | 1.5 | Outline intensity. 1 is the game's normal hover outline. |

## Bugs and source

Report problems and find the source code on [GitHub](https://github.com/Calvinarnold12/AlloyCraftingBazaar). Please include your `BepInEx/LogOutput.log`.
