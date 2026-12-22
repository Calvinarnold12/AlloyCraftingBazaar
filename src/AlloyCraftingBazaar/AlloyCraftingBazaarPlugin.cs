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
        public const string Version = "0.1.0";

        /// <summary>Addressables key of the DLC3 crafting station. Found in the game's addressables catalog.</summary>
        private const string MealPrepPrefabPath = "RoR2/DLC3/Interactables/MealPrep/MealPrep.prefab";

        /// <summary>SceneDef.baseSceneName of the Bazaar. Stays the same with or without BiggerBazaar.</summary>
        private const string BazaarSceneName = "bazaar";

        private ConfigEntry<int> coinCost;
        private ConfigEntry<float> posX, posY, posZ, yaw;
        private ConfigEntry<KeyCode> placeKey;

        /// <summary>The station we spawned this stage (server only). Tracked so F9 can replace it.</summary>
        private GameObject spawnedStation;

        private void Awake()
        {
            coinCost = Config.Bind("Crafting", "LunarCoinCost", 1,
                new ConfigDescription("Lunar coins charged per craft.", new AcceptableValueRange<int>(0, 100)));

            // Floats instead of a Vector3 entry so the config file stays easy to hand-edit.
            // The defaults are a first guess near BiggerBazaar's lunar coin exchange pod (-118.9, -23.4, -45.4),
            // so tune them in game with the PlaceKey.
            posX = Config.Bind("Placement", "X", -112f, "World X position of the station in the Bazaar.");
            posY = Config.Bind("Placement", "Y", -23.4f, "World Y position. Snapped down to the ground when possible.");
            posZ = Config.Bind("Placement", "Z", -40f, "World Z position of the station in the Bazaar.");
            yaw = Config.Bind("Placement", "Yaw", 0f, "Facing, in degrees around the vertical axis.");
            placeKey = Config.Bind("Placement", "PlaceKey", KeyCode.F9,
                "Host only, inside the Bazaar: moves the station to your current position and saves it.");

            // Stage.onServerStageBegin is used instead of SceneDirector.Start so we don't depend on the
            // order of BiggerBazaar's own SceneDirector hook.
            Stage.onServerStageBegin += OnServerStageBegin;
            On.RoR2.MealPrepController.BeginCookingServer += MealPrepController_BeginCookingServer;
        }

        private void OnDestroy()
        {
            Stage.onServerStageBegin -= OnServerStageBegin;
            On.RoR2.MealPrepController.BeginCookingServer -= MealPrepController_BeginCookingServer;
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
            yaw.Value = body.transform.eulerAngles.y;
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

            GameObject prefab;
            try
            {
                // The DLC assets ship with the base game, so this loads even without owning the DLC.
                prefab = Addressables.LoadAssetAsync<GameObject>(MealPrepPrefabPath).WaitForCompletion();
            }
            catch (Exception e)
            {
                Logger.LogError($"Could not load {MealPrepPrefabPath}: {e}");
                return;
            }
            if (!prefab)
            {
                Logger.LogError($"{MealPrepPrefabPath} loaded as null.");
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
