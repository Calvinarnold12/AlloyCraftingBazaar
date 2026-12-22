# AlloyCraftingBazaar

A Risk of Rain 2 mod that adds the Alloyed Collective (DLC3) Meal Prep crafting station to the Bazaar. It works like the Chef's station, and each craft costs lunar coins.

## Features

- Spawns the game's own Meal Prep station in the Bazaar, with all Alloyed Collective recipes.
- Charges lunar coins per craft (default 1) to the player who confirms it. A craft that can't go through, such as missing ingredients, costs nothing.
- Works in multiplayer. Only the host needs the mod, because the server spawns the station and takes the payment.
- Compatible with [BiggerBazaar](https://thunderstore.io/package/MagnusMagnuson/BiggerBazaar/). It's an optional soft dependency and only affects load order.
- Skips the station when Alloyed Collective isn't enabled for the run.

## Configuration

The config file is `BepInEx/config/com.drago.AlloyCraftingBazaar.cfg`.

| Section | Key | Default | Description |
|---|---|---|---|
| Crafting | `LunarCoinCost` | 1 | Lunar coins charged per craft (0 to 100). |
| Placement | `X`, `Y`, `Z` | -112, -23.4, -40 | Station position in the Bazaar. Y snaps to the ground. |
| Placement | `Yaw` | 0 | Facing in degrees. |
| Placement | `PlaceKey` | F9 | Host only, in the Bazaar: moves the station to where you stand and saves the spot. |

The default position is a first guess and needs tuning in game. Use `PlaceKey` for that.

## Development

### Requirements

- Risk of Rain 2 with the Alloyed Collective DLC installed.
- [.NET SDK](https://dotnet.microsoft.com/download) 6.0 or newer.
- A Thunderstore Mod Manager profile with **BepInExPack** and **HookGenPatcher** installed. Launch the game once so HookGenPatcher generates `MMHOOK_RoR2.dll`.
- Optional: **BiggerBazaar** in the profile, to test compatibility.

### Setup

1. Clone the repo.
2. Copy `local.props.example` to `local.props` and set `GameDir` and `ProfileDir`. This file is git-ignored, so everyone uses their own paths.
3. Set `DeployToProfile` to `true` if you want every build to copy the DLL into your profile.
4. Build:

   ```powershell
   dotnet build src/AlloyCraftingBazaar -c Release
   ```

With `DeployToProfile` set, the DLL lands in `<profile>/BepInEx/plugins/drago-AlloyCraftingBazaar`. Close the game before building, or the DLL will be locked.

### Testing

The mod has no automated tests, because it only runs inside the game. A quick manual loop with DebugToolkit, opened with Ctrl+Alt+`:

```
god
give_lunar 10
next_stage bazaar
noclip
```

Then use F9 to place the station, give yourself ingredients with `give_item <item> <count>`, and craft. Check that:

- The station appears in a reachable spot and doesn't overlap BiggerBazaar's chests or its coin exchange pod.
- One craft takes exactly `LunarCoinCost` lunar coins.
- With too few coins the craft is refused and the ingredients stay in your inventory.
- In multiplayer, only the crafting player pays.

Failures show in `BepInEx/LogOutput.log` under `AlloyCraftingBazaar`.

### Project layout

```
src/AlloyCraftingBazaar/   Plugin code and .csproj
thunderstore/              Package files: manifest.json, README.md, icon.png
build.ps1                  Builds and creates dist/AlloyCraftingBazaar-<version>.zip
local.props.example        Template for per-developer paths
```

### How it works

1. `Stage.onServerStageBegin` fires on the server. In the Bazaar scene (`bazaar`), the plugin loads `RoR2/DLC3/Interactables/MealPrep/MealPrep.prefab` through Addressables and spawns it with `NetworkServer.Spawn`.
2. The prefab brings the whole crafting flow with it (`CraftingController`, `MealPrepController`, the UI and the recipes).
3. A hook on `MealPrepController.BeginCookingServer` runs first for the station we spawned. It checks the ingredients, then the player's lunar coins. It deducts the cost with `NetworkUser.DeductLunarCoins` only when the craft can go through, then calls the original method.
4. The plugin adds a `BazaarCraftingStation` marker to its station so the hook leaves other Meal Prep stations alone.

### Releasing

1. Bump `<Version>` in `AlloyCraftingBazaar.csproj` and `Version` in `AlloyCraftingBazaarPlugin.cs`. `build.ps1` fails if they differ.
2. Run `./build.ps1`. It writes `dist/AlloyCraftingBazaar-<version>.zip`, ready to upload to Thunderstore or to import as a local mod.

### Contributing

- Work on a branch and open a pull request into `main`.
- Keep game-specific facts in code comments, such as why a particular hook or event is used, since there's no other documentation for them.
- Don't commit decompiled game code. It's copyrighted, and `_decomp/` is git-ignored for that reason.
- Don't commit `local.props`.

## License

No license has been chosen yet. Until one is added, all rights are reserved by default.
