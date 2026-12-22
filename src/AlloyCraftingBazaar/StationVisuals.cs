using RoR2;
using RoR2.Hologram;
using UnityEngine;

namespace AlloyCraftingBazaar
{
    /// <summary>
    /// Client-side cosmetics for the Bazaar crafting station:
    ///  - a floating lunar coin cost hologram, the same one shops use;
    ///  - a lunar coin cost in the "press E" prompt text;
    ///  - an always-on outline in a configurable color (deep lunar blue by default).
    ///
    /// None of this is networked. Each machine that has the mod adds it locally (see
    /// AlloyCraftingBazaarPlugin.CraftingController_Awake). Players without the mod still see and
    /// use the vanilla station, just without these extras.
    ///
    /// The displayed cost comes from this machine's config. The host's config decides the real charge,
    /// so if a client's LunarCoinCost differs, their hologram shows the wrong number.
    /// </summary>
    public class StationVisuals : MonoBehaviour
    {
        /// <summary>Set by the plugin before Start runs.</summary>
        public int coinCost = 1;
        public bool outlineEnabled = true;
        public float outlineStrength = 1.5f;
        public Color outlineColor = new Color32(0x2F, 0x6B, 0xFF, 0xFF);

        private void Start()
        {
            var crafting = GetComponent<CraftingController>();
            CostTypeDef lunarCost = CostTypeCatalog.GetCostTypeDef(CostTypeIndex.LunarCoin);
            Color lunarColor = lunarCost != null ? lunarCost.GetCostColor(forWorldDisplay: false) : new Color(0.3f, 0.6f, 1f);

            if (crafting && coinCost > 0)
            {
                // contextString is a language token. Resolve it now and append the cost. Language.GetString
                // returns unknown strings unchanged, so the combined text displays as-is.
                string baseText = Language.GetString(crafting.contextString);
                string hex = ColorUtility.ToHtmlStringRGB(lunarColor);
                crafting.contextString = $"{baseText} <color=#{hex}>({coinCost} Lunar Coin{(coinCost == 1 ? "" : "s")})</color>";

                AddCostHologram(crafting);
            }

            if (outlineEnabled)
            {
                ApplyOutline(outlineColor);
            }
        }

        private void AddCostHologram(CraftingController crafting)
        {
            // Put the hologram on its own child so it can't collide with any projector the prefab may have.
            // It sits just above the top of the station's visible mesh.
            var holder = new GameObject("CoinCostHologram");
            holder.transform.SetParent(transform, worldPositionStays: false);
            holder.transform.position = GetTopOfRenderers() + Vector3.up * 1f;

            // The provider must exist before the projector, because HologramProjector.Awake looks it up once.
            var provider = holder.AddComponent<CoinCostHologramProvider>();
            provider.crafting = crafting;
            provider.coinCost = coinCost;

            var projector = holder.AddComponent<HologramProjector>();
            projector.displayDistance = 20f;
        }

        private void ApplyOutline(Color color)
        {
            // The prefab's own Highlight draws the hover outline. Forcing it on keeps the outline visible
            // all the time. Nothing in vanilla turns isOn back off for this object.
            var highlight = GetComponentInChildren<Highlight>();
            if (!highlight) return;
            highlight.highlightColor = Highlight.HighlightColor.custom;
            highlight.CustomColor = color;
            highlight.strength = outlineStrength;
            highlight.isOn = true;
        }

        private Vector3 GetTopOfRenderers()
        {
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return transform.position + Vector3.up * 2f;
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return new Vector3(b.center.x, b.max.y, b.center.z);
        }
    }

    /// <summary>Feeds the vanilla CostHologramContent prefab a lunar coin cost.</summary>
    public class CoinCostHologramProvider : MonoBehaviour, IHologramContentProvider
    {
        public CraftingController crafting;
        public int coinCost;

        // Hide while cooking, the same way the station's interaction is disabled then.
        public bool ShouldDisplayHologram(GameObject viewer) => crafting && crafting.available;

        public GameObject GetHologramContentPrefab() => LegacyResourcesAPI.Load<GameObject>("Prefabs/CostHologramContent");

        public void UpdateHologramContent(GameObject hologramContentObject, Transform viewerBody)
        {
            if (hologramContentObject.TryGetComponent<CostHologramContent>(out var content))
            {
                content.costType = CostTypeIndex.LunarCoin;
                content.displayValue = coinCost;
            }
        }
    }
}
