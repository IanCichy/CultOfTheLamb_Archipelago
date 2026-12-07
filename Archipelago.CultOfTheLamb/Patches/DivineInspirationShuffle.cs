using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Lamb.UI;
using Lamb.UI.Assets;

// Harmony needs the constructed generic type. Both tree menus close it the same way, so one patch
// covers both and the prefix filters by the configuration the menu holds.
using TreeMenu = Lamb.UI.UIUpgradeTreeMenuBase<Lamb.UI.UIUpgradeUnlockOverlayController>;

namespace Archipelago.CultOfTheLamb.Patches;

// Can't break logic: a tier opens after a number of unlocks, not specific ones. The tier lists and
// each node's _upgrade field must change together, or the menu shows one upgrade but sells
// another. Central nodes stay put, since each must be bought to open the next tier, which also
// keeps Temple I to IV in order.
internal static class DivineInspirationShuffle
{
    internal const int ModeDefault = 0;
    internal const int ModeRandomExceptFirst = 1;
    internal const int ModeTrueRandom = 2;

    // These nodes hide until a system outside the tree unlocks (the node's requiresUpgrade, from
    // the F4 node dump). The gate is on the node, so anything moved in would stay hidden.
    internal static readonly HashSet<UpgradeSystem.Type> GatedSlots = new()
    {
        UpgradeSystem.Type.Building_Tailor,                     // TailorSystem
        UpgradeSystem.Type.Building_Shrine_Disciple_Boost,      // DiscipleSystem
        UpgradeSystem.Type.Building_Shrine_Disciple_Collection, // DiscipleSystem
        UpgradeSystem.Type.Building_Pub,                        // PleasureSystem
        UpgradeSystem.Type.Building_Pub_2,                      // PleasureSystem
        UpgradeSystem.Type.Building_MatingTent,                 // PleasureSystem
        UpgradeSystem.Type.Building_Hatchery_2,                 // PleasureSystem
        UpgradeSystem.Type.Building_Drum,                       // PleasureSystem
        UpgradeSystem.Type.Building_UpgradedIndoctrination,     // PleasureSystem
        UpgradeSystem.Type.Building_Daycare,                    // PleasureSystem
        UpgradeSystem.Type.Building_LeaderTent,                 // System_PlayerTent, off in Survival
    };

    // What a cult needs to run, kept in tiers 1-2 so all are buyable within the first four unlocks.
    // Temple and Refinery are central nodes and never move. The Cooking Fire needs no tech at all.
    private static readonly HashSet<UpgradeSystem.Type> Essentials = new()
    {
        UpgradeSystem.Type.Building_Temple,
        UpgradeSystem.Type.Building_Beds,
        UpgradeSystem.Type.Building_BodyPit,
        UpgradeSystem.Type.Building_Farms,
        UpgradeSystem.Type.Building_FollowerFarming,
        UpgradeSystem.Type.Economy_Lumberyard,
        UpgradeSystem.Type.Economy_Mine,
        UpgradeSystem.Type.Economy_Refinery,
    };

    private const int EssentialTiers = 2;

    // A later family member never sits in an earlier tier. Pinned members don't move, so the
    // Drinkhouse and Hatchery chains (sin slots, already in order) are no-ops.
    private static readonly UpgradeSystem.Type[][] Chains =
    {
        new[] { UpgradeSystem.Type.Building_Crypt_1, UpgradeSystem.Type.Building_Crypt_2, UpgradeSystem.Type.Building_Crypt_3 },
        new[] { UpgradeSystem.Type.Building_Morgue_1, UpgradeSystem.Type.Building_Morgue_2 },
        new[] { UpgradeSystem.Type.Building_Outhouse, UpgradeSystem.Type.Building_Outhouse2 },
        new[] { UpgradeSystem.Type.Building_JanitorStation, UpgradeSystem.Type.Building_JanitorStation_2 },
        new[] { UpgradeSystem.Type.Building_DemonSummoner, UpgradeSystem.Type.Building_DemonSummoner_2, UpgradeSystem.Type.Building_DemonSummoner_3 },
        new[] { UpgradeSystem.Type.Building_HealingBay, UpgradeSystem.Type.Building_HealingBay2 },
        new[] { UpgradeSystem.Type.Building_FollowerFarming, UpgradeSystem.Type.Building_FarmStationII },
        new[] { UpgradeSystem.Type.Building_AdvancedFarming, UpgradeSystem.Type.Building_Scarecrow2 },
        new[] { UpgradeSystem.Type.Building_HarvestTotem, UpgradeSystem.Type.Building_HarvestTotem2 },
        new[] { UpgradeSystem.Type.Economy_Lumberyard, UpgradeSystem.Type.Economy_LumberyardII },
        new[] { UpgradeSystem.Type.Economy_Mine, UpgradeSystem.Type.Economy_MineII },
        new[] { UpgradeSystem.Type.Building_Missionary, UpgradeSystem.Type.Building_MissionaryII, UpgradeSystem.Type.Building_MissionaryIII },
        new[] { UpgradeSystem.Type.Shrine_PassiveShrines, UpgradeSystem.Type.Shrine_PassiveShrinesII, UpgradeSystem.Type.Shrine_PassiveShrinesIII },
        new[] { UpgradeSystem.Type.Building_Pub, UpgradeSystem.Type.Building_Pub_2 },
        new[] { UpgradeSystem.Type.Building_MatingTent, UpgradeSystem.Type.Building_Hatchery_2 },
        new[] { UpgradeSystem.Type.Shrine_Flame, UpgradeSystem.Type.Shrine_FlameII, UpgradeSystem.Type.Shrine_FlameIII },
        new[] { UpgradeSystem.Type.Building_Beds, UpgradeSystem.Type.Building_BetterBeds, UpgradeSystem.Type.Building_Beds3 },
    };

    // Original upgrade -> the one that takes its place. Null when not shuffling.
    private static Dictionary<UpgradeSystem.Type, UpgradeSystem.Type> mapping;

    // Rewrites always go from the authored value, so reopening the menu can't permute twice.
    private static readonly Dictionary<UpgradeTreeNode, UpgradeSystem.Type> originalNodeUpgrades = new();

    private static List<List<UpgradeSystem.Type>> originalTiers;

    // Node components are rewritten later, as each menu configures itself.
    internal static void Apply(int shuffleMode, int seed)
    {
        if (shuffleMode == ModeDefault)
        {
            return;
        }

        var tree = DivineInspirationPatch.Tree;
        if (tree == null)
        {
            Log.LogWarning("[AP] No Divine Inspiration tree yet - shuffle skipped.");
            return;
        }

        var tiers = tree.TierConfigurations;
        CaptureOriginalTiers(tiers);

        var pinned = new HashSet<UpgradeSystem.Type>(tiers.Select(t => t.CentralNode));
        pinned.UnionWith(GatedSlots);
        if (shuffleMode == ModeRandomExceptFirst && originalTiers.Count > 0)
        {
            pinned.UnionWith(originalTiers[0]);
        }

        List<List<UpgradeSystem.Type>> rebuilt;
        try
        {
            rebuilt = TreeShuffle.Build(originalTiers, pinned, Essentials, Chains, EssentialTiers, seed);
        }
        catch (Exception e)
        {
            // Only possible if a game update shrinks tiers 1 and 2.
            Log.LogWarning($"[AP] Divine Inspiration shuffle skipped, so the tree is as the game "
                + $"has it: {e.Message}");
            return;
        }

        mapping = new Dictionary<UpgradeSystem.Type, UpgradeSystem.Type>();
        var moved = 0;

        for (var i = 0; i < tiers.Count; i++)
        {
            for (var j = 0; j < originalTiers[i].Count; j++)
            {
                mapping[originalTiers[i][j]] = rebuilt[i][j];
                if (!pinned.Contains(originalTiers[i][j]))
                {
                    moved++;
                }
            }

            // The getter hands back the live list, so this edits the asset in place.
            tiers[i].AllUpgradesInTier.Clear();
            tiers[i].AllUpgradesInTier.AddRange(rebuilt[i]);
        }

        Log.LogInfo($"[AP] Divine Inspiration tree shuffled ({moved} upgrades moved, "
            + $"{pinned.Count} pinned, essentials kept in tiers 1-{EssentialTiers}, seed {seed}).");
    }

    // ScriptableObject edits last for the whole process, so a disconnect must put the layout back.
    internal static void Restore()
    {
        var tree = DivineInspirationPatch.Tree;

        if (tree != null && originalTiers != null)
        {
            var tiers = tree.TierConfigurations;
            for (var i = 0; i < tiers.Count && i < originalTiers.Count; i++)
            {
                tiers[i].AllUpgradesInTier.Clear();
                tiers[i].AllUpgradesInTier.AddRange(originalTiers[i]);
            }
        }

        foreach (var pair in originalNodeUpgrades)
        {
            if (pair.Key == null)
            {
                continue;
            }

            UpgradeField(pair.Key) = pair.Value;
            NodeRewrite.RefreshAuthoredVisuals(pair.Key);
        }

        mapping = null;
        originalTiers = null;
        originalNodeUpgrades.Clear();
    }

    private static void CaptureOriginalTiers(
        IReadOnlyList<UpgradeTreeConfiguration.TreeTierConfig> tiers)
    {
        // Only the first time, so a reconnect shuffles from the authored layout.
        originalTiers ??= tiers
            .Select(t => new List<UpgradeSystem.Type>(t.AllUpgradesInTier))
            .ToList();
    }

    private static readonly AccessTools.FieldRef<UpgradeTreeNode, UpgradeSystem.Type> UpgradeField =
        AccessTools.FieldRefAccess<UpgradeTreeNode, UpgradeSystem.Type>("_upgrade");

    // Configure() runs from Awake and again on every reopen, so this always maps from the node's
    // authored value, never its current one.
    [HarmonyPatch(typeof(TreeMenu), nameof(TreeMenu.Configure))]
    internal static class NodeRewrite
    {
        [HarmonyPrefix]
        private static void Prefix(TreeMenu __instance)
        {
            if (mapping == null)
            {
                return;
            }

            var configuration = ConfigurationField(__instance);
            if (configuration == null || configuration != DivineInspirationPatch.Tree)
            {
                return;
            }

            foreach (var node in NodesField(__instance))
            {
                if (node == null)
                {
                    continue;
                }

                if (!originalNodeUpgrades.TryGetValue(node, out var authored))
                {
                    authored = UpgradeField(node);
                    originalNodeUpgrades[node] = authored;
                }

                if (mapping.TryGetValue(authored, out var replacement))
                {
                    UpgradeField(node) = replacement;
                    RefreshVisuals(node);
                }
            }
        }

        internal static void RefreshAuthoredVisuals(UpgradeTreeNode node)
        {
            RefreshVisuals(node);
        }

        // Writing _upgrade moves the name but not the icon or category pip, which are baked onto
        // the prefab. OnValidate() does exactly this refresh with pure field assignment, but Unity
        // only calls it in the editor.
        private static void RefreshVisuals(UpgradeTreeNode node)
        {
            if (OnValidate == null)
            {
                return;
            }

            try
            {
                OnValidate.Invoke(node, null);
            }
            catch (Exception e)
            {
                // A stale icon is much better than a throw inside menu setup.
                Log.LogWarning($"[AP] Couldn't refresh a tree node's art: {e.Message}");
            }
        }

        private static readonly System.Reflection.MethodInfo OnValidate =
            AccessTools.Method(typeof(UpgradeTreeNode), "OnValidate");

        private static readonly AccessTools.FieldRef<TreeMenu, UpgradeTreeConfiguration>
            ConfigurationField =
                AccessTools.FieldRefAccess<TreeMenu, UpgradeTreeConfiguration>(
                    "_configuration");

        private static readonly AccessTools.FieldRef<TreeMenu, List<UpgradeTreeNode>>
            NodesField =
                AccessTools.FieldRefAccess<TreeMenu, List<UpgradeTreeNode>>(
                    "_treeNodes");
    }
}
