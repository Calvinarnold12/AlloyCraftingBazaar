# AlloyCraftingBazaar

A Risk of Rain 2 mod that adds the Alloyed Collective (DLC3) Meal Prep crafting station to the Bazaar. It works like the Chef's station, and each craft costs lunar coins.

## Features

- Spawns the game's own Meal Prep station in the Bazaar, with all Alloyed Collective recipes.
- Charges lunar coins per craft (default 1) to the player who confirms it. A craft that can't go through, such as missing ingredients, costs nothing.
- Shows the price with a lunar coin cost hologram and a cost in the interact prompt, and keeps an outline on the station.
- Built for multiplayer. Only the host needs the mod, because the server spawns the station and takes the payment. The hologram, prompt text and outline are local, so only players with the mod see them. Multiplayer hasn't been tested with a second player yet.
- Compatible with [BiggerBazaar](https://thunderstore.io/package/MagnusMagnuson/BiggerBazaar/). It's an optional soft dependency and only affects load order.
- Skips the station when Alloyed Collective isn't enabled for the run.

## Configuration

The config file is `BepInEx/config/com.drago.AlloyCraftingBazaar.cfg`.

| Section | Key | Default | Description |
|---|---|---|---|
| Crafting | `LunarCoinCost` | 1 | Lunar coins charged per craft (0 to 100). |
| Placement | `X`, `Y`, `Z` | -116.69, -23.08, -47.49 | Station position in the Bazaar, on the ledge next to the Newt. Y snaps to the ground. |
| Placement | `Yaw` | 0 | Facing in degrees. |
| Placement | `PlaceKey` | F9 | Host only, in the Bazaar: moves the station to where you stand, facing the way you face, and saves the spot. |
| Visuals | `AlwaysShowOutline` | true | Keep the outline on at all times. |
| Visuals | `OutlineColor` | 2F6BFF | Outline color as hex RGB. |
| Visuals | `OutlineStrength` | 1.5 | Outline intensity. 1 is the game's hover outline. |

Changing a default in code only affects new installs. Existing config files keep their saved values.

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

With `DeployToProfile` set, the DLL lands in `<profile>/BepInEx/plugins/<DeployFolderName>`. Set `DeployFolderName` in `local.props` to the folder your mod manager created, for example `Calvtar-AlloyCraftingBazaar`. Otherwise BepInEx finds two copies and skips one. Close the game before building, or the DLL will be locked.

### Testing

The mod has no automated tests, because it only runs inside the game. A quick manual loop with DebugToolkit, opened with Ctrl+Alt+`:

```
god
give_lunar 10
next_stage bazaar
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

1. `Stage.onServerStageBegin` fires on the server. In the Bazaar scene (`bazaar`), the plugin loads the Meal Prep prefab through Addressables and spawns it with `NetworkServer.Spawn`. It loads by GUID `68cd1474cfdb64d47b7437661fa24aa8`, with path `RoR2/DLC3/MealPrep/MealPrep.prefab` as a fallback. Both come from `StreamingAssets/lrapi_returns.json`. The paths inside `aa/catalog.json` are internal bundle paths, and they don't work as load keys.
2. The prefab brings the whole crafting flow with it (`CraftingController`, `MealPrepController`, the UI and the recipes).
3. A hook on `MealPrepController.BeginCookingServer` runs first for the station we spawned. It checks the ingredients, then the player's lunar coins. It deducts the cost with `NetworkUser.DeductLunarCoins` only when the craft can go through, then calls the original method.
4. The plugin adds a `BazaarCraftingStation` marker to its station so the hook leaves other Meal Prep stations alone.
5. A hook on `CraftingController.Awake` adds `StationVisuals` on every machine with the mod, whenever a crafting station appears in the Bazaar. The vanilla Bazaar has none, so any station there is ours. `StationVisuals` adds the cost hologram (vanilla `CostHologramContent` with `CostTypeIndex.LunarCoin`), appends the cost to the prompt, and forces the prefab's `Highlight` on.

### Releasing

1. Bump `<Version>` in `AlloyCraftingBazaar.csproj` and `Version` in `AlloyCraftingBazaarPlugin.cs`. `build.ps1` fails if they differ.
2. Add an entry to `thunderstore/CHANGELOG.md`.
3. Run `./build.ps1`. It writes `dist/AlloyCraftingBazaar-<version>.zip` with the DLL, manifest, README, changelog, license and icon.
4. Upload the zip at <https://thunderstore.io/package/create/>. Thunderstore never lets you replace an uploaded version, so test before uploading.
5. Tag the commit, for example `git tag v1.0.0`, and push the tag.

`thunderstore/README.md` is the page players see on Thunderstore. This README is for developers.

### Contributing

- Work on a branch and open a pull request into `main`.
- Keep game-specific facts in code comments, such as why a particular hook or event is used, since there's no other documentation for them.
- Don't commit decompiled game code. It's copyrighted, and `_decomp/` is git-ignored for that reason.
- Don't commit `local.props`.

## License

[MIT](LICENSE). The license covers this repo's code only. The mod loads the crafting station from the game at runtime and doesn't redistribute any game assets.
