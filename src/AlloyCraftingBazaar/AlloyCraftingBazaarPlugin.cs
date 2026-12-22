using System;
using BepInEx;
using BepInEx.Configuration;
using RoR2;
using RoR2.ExpansionManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Networking;

namespace AlloyCraftingBazaar
{
    /// <summary>
    /// Adds the Alloyed Collective (DLC3) Meal Prep crafting station to the Bazaar.
    /// Each craft costs lunar coins from the player who confirms it.
    ///
    /// How it works:
    ///  1. When a Bazaar stage starts on the server, we instantiate the game's own MealPrep prefab at a
    ///     configurable position and NetworkServer.Spawn it.
    ///  2. The prefab already contains the whole crafting flow (UI, recipes, cooking animation, item drop).
    ///     We only add a coin charge by hooking MealPrepController.BeginCookingServer.
    ///
    /// Design notes:
    ///  - Only the host needs this plugin. Spawning and charging both run on the server, and clients
    ///    see the vanilla prefab, so they need no extra assets.
    ///  - The coin hologram, prompt text and outline (StationVisuals) are local cosmetics. Players who
    ///    don't have the mod won't see them.
    ///  - BiggerBazaar is a soft dependency (load order only). It hooks PurchaseInteraction, and the
    ///    Meal Prep station is not one, so the two mods don't touch each other's logic. The only possible
    ///    conflict is physical overlap with its chests, which is why the position is configurable.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency("com.MagnusMagnuson.BiggerBazaar", BepInDependency.DependencyFlags.SoftDependency)]
    public class AlloyCraftingBazaarPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.drago.AlloyCraftingBazaar";
        public const string Name = "AlloyCraftingBazaar";

        // Must match <Version> in AlloyCraftingBazaar.csproj. build.ps1 checks this.
        public const string Version = "1.0.0";

        /// <summary>
        /// Addressables GUID of the DLC3 crafting station, from StreamingAssets/lrapi_returns.json
        /// (the game's GUID-to-path map). Newer assets are keyed by GUID, so this is tried first.
        /// Note: the strings in aa/catalog.json are internal bundle paths, not load keys.
        /// </summary>
        private const string MealPrepPrefabGuid = "68cd1474cfdb64d47b7437661fa24aa8";

        /// <summary>Path key of the same prefab, used as a fallback if the GUID ever stops resolving.</summary>
        private const string MealPrepPrefabPath = "RoR2/DLC3/MealPrep/MealPrep.prefab";

        /// <summary>SceneDef.baseSceneName of the Bazaar. Stays the same with or without BiggerBazaar.</summary>
        private const string BazaarSceneName = "bazaar";

        private ConfigEntry<int> coinCost;
        private ConfigEntry<float> posX, posY, posZ, yaw;
        private ConfigEntry<KeyCode> placeKey;
        private ConfigEntry<bool> outlineEnabled;
        private ConfigEntry<float> outlineStrength;
        private ConfigEntry<string> outlineColor;

        /// <summary>The station we spawned this stage (server only). Tracked so F9 can replace it.</summary>
        private GameObject spawnedStation;

        private void Awake()
        {
            coinCost = Config.Bind("Crafting", "LunarCoinCost", 1,
                new ConfigDescription("Lunar coins charged per craft.", new AcceptableValueRange<int>(0, 100)));

            // Floats instead of a Vector3 entry so the config file stays easy to hand-edit.
            // Default spot: on the ledge next to the Newt, chosen in game with the PlaceKey. It sits about
            // 3 m from BiggerBazaar's lunar coin exchange pod at (-118.9, -23.4, -45.4) without overlapping it.
            // Changing these defaults only affects new installs. Existing configs keep their saved values.
            posX = Config.Bind("Placement", "X", -116.69f, "World X position of the station in the Bazaar.");
            posY = Config.Bind("Placement", "Y", -23.08f, "World Y position. Snapped down to the ground when possible.");
            posZ = Config.Bind("Placement", "Z", -47.49f, "World Z position of the station in the Bazaar.");
            yaw = Config.Bind("Placement", "Yaw", 0f, "Facing, in degrees around the vertical axis.");
            placeKey = Config.Bind("Placement", "PlaceKey", KeyCode.F9,
                "Host only, inside the Bazaar: moves the station to your current position and saves it.");

            outlineEnabled = Config.Bind("Visuals", "AlwaysShowOutline", true,
                "Keep an outline in the lunar coin color around the station at all times.");
            outlineColor = Config.Bind("Visuals", "OutlineColor", "2F6BFF",
                "Outline color as a hex RGB value, e.g. 2F6BFF (deep lunar blue). The lunar coin text color is too pale to read as an outline.");
            outlineStrength = Config.Bind("Visuals", "OutlineStrength", 1.5f,
                new ConfigDescription("Outline intensity. 1 is the game's normal hover outline.", new AcceptableValueRange<float>(0.1f, 5f)));

            // Stage.onServerStageBegin is used instead of SceneDirector.Start so we don't depend on the
            // order of BiggerBazaar's own SceneDirector hook.
            Stage.onServerStageBegin += OnServerStageBegin;
            On.RoR2.MealPrepController.BeginCookingServer += MealPrepController_BeginCookingServer;
            On.RoR2.CraftingController.Awake += CraftingController_Awake;
        }

        private void OnDestroy()
        {
            Stage.onServerStageBegin -= OnServerStageBegin;
            On.RoR2.MealPrepController.BeginCookingServer -= MealPrepController_BeginCookingServer;
            On.RoR2.CraftingController.Awake -= CraftingController_Awake;
        }

        /// <summary>
        /// Runs on every machine with the mod, host and clients, whenever a crafting station is created.
        /// The vanilla Bazaar has no crafting station, so any station that appears in the Bazaar is ours.
        /// That lets clients add the visuals without any networking. The server-only marker component
        /// isn't synced, so it can't be used here.
        /// </summary>
        private void CraftingController_Awake(On.RoR2.CraftingController.orig_Awake orig, CraftingController self)
        {
            orig(self);
            if (!IsBazaar() || self.GetComponent<StationVisuals>()) return;

            var visuals = self.gameObject.AddComponent<StationVisuals>();
            visuals.coinCost = Mathf.Max(0, coinCost.Value);
            visuals.outlineEnabled = outlineEnabled.Value;
            visuals.outlineStrength = outlineStrength.Value;
            // Fall back to the default blue if the config holds an invalid hex string.
            visuals.outlineColor = ColorUtility.TryParseHtmlString("#" + outlineColor.Value.TrimStart('#'), out Color c)
                ? c
                : new Color32(0x2F, 0x6B, 0xFF, 0xFF);
        }

        /// <summary>
        /// Development helper: lets the host drop the station where they stand and saves that spot to the config.
        /// Not needed for normal play.
        /// </summary>
        private void Update()
        {
            if (placeKey.Value == KeyCode.None || !Input.GetKeyDown(placeKey.Value)) return;
            if (!NetworkServer.active || !IsBazaar()) return;

            var localUser = LocalUserManager.GetFirstLocalUser();
            var body = localUser?.cachedBody;
            if (!body) return;

            Vector3 p = body.footPosition;
            posX.Value = p.x;
            posY.Value = p.y;
            posZ.Value = p.z;
            // The body's own transform never rotates (it always reads 0), so take the facing from
            // CharacterDirection, which is the direction the character model faces.
            yaw.Value = body.characterDirection ? body.characterDirection.yaw : body.transform.eulerAngles.y;
            Config.Save();

            SpawnStation();
            Logger.LogInfo($"Station moved to {p} yaw {yaw.Value}");
        }

        private static bool IsBazaar()
        {
            var scene = SceneCatalog.mostRecentSceneDef;
            return scene && scene.baseSceneName == BazaarSceneName;
        }

        private void OnServerStageBegin(Stage stage)
        {
            // The previous stage's objects are already gone, so drop our stale reference.
            spawnedStation = null;
            if (!stage.sceneDef || stage.sceneDef.baseSceneName != BazaarSceneName) return;
            SpawnStation();
        }

        /// <summary>Loads a GameObject by Addressables key. Returns null (instead of throwing) if the key is unknown.</summary>
        private GameObject LoadPrefab(string key)
        {
            try
            {
                GameObject result = Addressables.LoadAssetAsync<GameObject>(key).WaitForCompletion();
                if (!result) Logger.LogWarning($"Addressables key '{key}' loaded as null.");
                return result ? result : null;
            }
            catch (Exception e)
            {
                Logger.LogWarning($"Addressables key '{key}' failed to load: {e.Message}");
                return null;
            }
        }

        /// <summary>Spawns (or respawns) the station at the configured position. Server only.</summary>
        private void SpawnStation()
        {
            if (!NetworkServer.active || !Run.instance) return;

            // Respawn instead of moving: a spawned networked object's transform doesn't resync to clients.
            if (spawnedStation)
            {
                NetworkServer.Destroy(spawnedStation);
                spawnedStation = null;
            }

            // The DLC assets ship with the base game, so this loads even without owning the DLC.
            GameObject prefab = LoadPrefab(MealPrepPrefabGuid) ?? LoadPrefab(MealPrepPrefabPath);
            if (!prefab)
            {
                Logger.LogError($"Could not load the Meal Prep prefab (GUID {MealPrepPrefabGuid}, path {MealPrepPrefabPath}).");
                return;
            }

            // Respect the run's expansion setting. Recipes are additionally filtered by entitlement
            // inside the game (CraftableCatalog.FilterByEntitlement), so players only see what they own.
            var requirement = prefab.GetComponent<ExpansionRequirementComponent>();
            if (requirement && requirement.requiredExpansion && !Run.instance.IsExpansionEnabled(requirement.requiredExpansion))
            {
                Logger.LogInfo("Alloyed Collective is not enabled for this run; no crafting station spawned.");
                return;
            }

            Vector3 position = new Vector3(posX.Value, posY.Value, posZ.Value);

            // Snap to the ground so a slightly-off configured Y doesn't leave the station floating or buried.
            if (Physics.Raycast(position + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 30f, LayerIndex.world.mask))
            {
                position = hit.point;
            }

            spawnedStation = Instantiate(prefab, position, Quaternion.Euler(0f, yaw.Value, 0f));
            // Marker so our coin hook only affects this station, not Chef's stations on other stages.
            spawnedStation.AddComponent<BazaarCraftingStation>();
            NetworkServer.Spawn(spawnedStation);

            Logger.LogInfo($"Spawned crafting station at {position}.");
        }

        /// <summary>
        /// Server-side gate for every craft. The vanilla method takes the ingredients and starts the cooking
        /// state; we run first and only let it proceed when the player can pay.
        /// </summary>
        private void MealPrepController_BeginCookingServer(
            On.RoR2.MealPrepController.orig_BeginCookingServer orig,
            MealPrepController self,
            Interactor activator,
            PickupIndex[] itemsToTake,
            PickupIndex reward,
            int count)
        {
            // Stations we didn't spawn (e.g. on other stages) keep vanilla behaviour.
            if (!self.GetComponent<BazaarCraftingStation>())
            {
                orig(self, activator, itemsToTake, reward, count);
                return;
            }

            CharacterBody body = activator ? activator.GetComponent<CharacterBody>() : null;
            NetworkUser user = body ? Util.LookUpBodyNetworkUser(body) : null;
            if (!body || !body.inventory || !user) return;

            // Mirror the vanilla ingredient check so a craft that would fail never costs a coin.
            if (!self.IsAffordable(itemsToTake, body)) return;

            uint cost = (uint)Mathf.Max(0, coinCost.Value);
            if (user.lunarCoins < cost)
            {
                // Broadcast because there is no simple per-player chat call on the server.
                Chat.SendBroadcastChat(new Chat.SimpleChatMessage
                {
                    baseToken = "<style=cEvent>{0} needs {1} lunar coin(s) to use the crafting station.</style>",
                    paramTokens = new[] { user.GetNetworkPlayerName().GetResolvedName(), cost.ToString() }
                });
                return;
            }

            // Charge first, then craft. DeductLunarCoins updates the server value and tells the owning client.
            if (cost > 0) user.DeductLunarCoins(cost);
            orig(self, activator, itemsToTake, reward, count);
        }
    }

    /// <summary>Server-side marker on the station spawned by this mod. Carries no data.</summary>
    public class BazaarCraftingStation : MonoBehaviour { }
}
