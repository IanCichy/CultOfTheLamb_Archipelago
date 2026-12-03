using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb.Services;

// Applies filler and trap items. Every filler name in items.py needs an entry here, matched by
// name.
internal static class FillerService
{
    // Quantities are arbitrary, but they should be enough to make the item feel like a reward.
    // 9999 stack cap for items (Inventory.cs:266)
    private static readonly Dictionary<string, (InventoryItem.ITEM_TYPE Type, int Quantity)[]> Bundles = new()
    {
        ["Darkwood Bundle"] = new[]
        {
            (InventoryItem.ITEM_TYPE.FLOWER_RED, 15),
            (InventoryItem.ITEM_TYPE.GRASS, 25),
        },
        ["Anura Bundle"] = new[]
        {
            (InventoryItem.ITEM_TYPE.MUSHROOM_SMALL, 15),
            (InventoryItem.ITEM_TYPE.PUMPKIN, 20),
        },
        ["Anchordeep Bundle"] = new[]
        {
            (InventoryItem.ITEM_TYPE.CRYSTAL, 10),
            (InventoryItem.ITEM_TYPE.FISH, 12),
        },
        ["Silk Cradle Bundle"] = new[]
        {
            (InventoryItem.ITEM_TYPE.SPIDER_WEB, 15),
            (InventoryItem.ITEM_TYPE.BEETROOT, 15),
        },
        ["Construction Bundle"] = new[]
        {
            (InventoryItem.ITEM_TYPE.LOG, 25),
            (InventoryItem.ITEM_TYPE.STONE, 25),
        },
        ["Larder Bundle"] = new[]
        {
            (InventoryItem.ITEM_TYPE.BERRY, 12),
            (InventoryItem.ITEM_TYPE.BEETROOT, 12),
            (InventoryItem.ITEM_TYPE.CAULIFLOWER, 12),
            (InventoryItem.ITEM_TYPE.PUMPKIN, 12),
        },
        ["Ritual Bundle"] = new[]
        {
            (InventoryItem.ITEM_TYPE.BONE, 50),
            (InventoryItem.ITEM_TYPE.GOLD_NUGGET, 28),
        },
        ["Artisan Bundle"] = new[]
        {
            (InventoryItem.ITEM_TYPE.LOG_REFINED, 25),
            (InventoryItem.ITEM_TYPE.STONE_REFINED, 25),
        },
        ["Treasury Bundle"] = new[]
        {
            (InventoryItem.ITEM_TYPE.BLACK_GOLD, 100),
            (InventoryItem.ITEM_TYPE.GOLD_REFINED, 5),
        }
    };

    // Faith removed by a Dissent Trap
    private const float DissentTrapFaith = -5f;

    // Levels granted per Follower Level Up item
    private const int FollowerLevelsPerItem = 3;

    // A Follower's sermon points are Mathf.Clamp(XPLevel, 1, 10), so levels past 10 do nothing
    private const int MaxUsefulFollowerLevel = 10;

    // What a bundle hands out, in the game's own resource names, e.g. "+25 Logs, +25 Stone".
    // Null for anything that isn't a fixed bundle. Read from the same table TryApplyItem grants
    // from, so the popup can't promise something different.
    internal static string Describe(string itemName)
    {
        if (itemName == null || !Bundles.TryGetValue(itemName, out var bundle))
        {
            return null;
        }

        var parts = new List<string>();
        foreach (var (type, quantity) in bundle)
        {
            var name = InventoryItem.LocalizedName(type);
            parts.Add($"+{quantity} {(string.IsNullOrEmpty(name) ? type.ToString() : name)}");
        }

        return string.Join(", ", parts);
    }

    // Returns false if the name isn't a filler or trap item, so the caller can keep looking
    internal static bool TryApplyItem(string itemName)
    {
        if (itemName == null)
        {
            return false;
        }

        if (Bundles.TryGetValue(itemName, out var bundle))
        {
            var granted = new List<string>();
            foreach (var (type, quantity) in bundle)
            {
                // Mid-crusade, AddItem would put these in the run's inventory (Inventory.cs:251),
                // and they would be lost when the run ends.
                Inventory.AddItem(type, quantity, forceNormalInventory: true);
                granted.Add($"+{quantity} {type}");
            }

            Log.LogInfo($"[AP] Filler '{itemName}': {string.Join(", ", granted)}");
            return true;
        }

        switch (itemName)
        {
            case "Follower Level Up":
                ApplyFollowerLevelUp();
                return true;

            case "Dissent Trap":
                ApplyDissentTrap();
                return true;

            default:
                return false;
        }
    }

    // Levels the highest Follower still under the cap, re-picking after each level so it spreads
    // across the flock once the best one tops out. Higher levels mean faster sermons
    // (FollowerInfo.cs:653)
    private static void ApplyFollowerLevelUp()
    {
        var followers = DataManager.Instance?.Followers;
        if (followers == null || followers.Count == 0)
        {
            Log.LogInfo("[AP] Filler 'Follower Level Up': no Followers yet - nothing to level.");
            return;
        }

        var levelled = new List<string>();
        FollowerInfo last = null;

        for (var i = 0; i < FollowerLevelsPerItem; i++)
        {
            FollowerInfo best = null;
            foreach (var follower in followers)
            {
                if (follower == null || follower.XPLevel >= MaxUsefulFollowerLevel)
                {
                    continue;
                }

                if (best == null || follower.XPLevel > best.XPLevel)
                {
                    best = follower;
                }
            }

            if (best == null)
            {
                break;
            }

            best.XPLevel++;
            levelled.Add($"{best.Name} -> {best.XPLevel}");
            last = best;
        }

        if (levelled.Count == 0)
        {
            Log.LogInfo("[AP] Filler 'Follower Level Up': every Follower is already at the "
                + $"level cap ({MaxUsefulFollowerLevel}).");
            return;
        }

        Log.LogInfo($"[AP] Filler 'Follower Level Up': {string.Join(", ", levelled)}.");

        // Names a Follower, since "Aya reached level 5" reads better than a count.
        ApNotification.Show(
            levelled.Count == 1
                ? $"{last.Name} reached level {last.XPLevel}"
                : $"{levelled.Count} follower levels granted. {last.Name} is now level {last.XPLevel}",
            NotificationBase.Flair.Positive);
    }

    // Drains cult faith. GetFaith is where every faith change goes, and it clamps and notifies
    // itself (CultFaithManager.cs:224)
    private static void ApplyDissentTrap()
    {
        // Before a save loads, DataManager is a throwaway the load replaces, so the faith would go
        // nowhere. A warning, because the trap is dropped for good: filler doesn't replay.
        if (!SaveAndLoad.Loaded)
        {
            Log.LogWarning("[AP] Trap 'Dissent Trap': no save loaded, so it was dropped.");
            return;
        }

        CultFaithManager.GetFaith(DissentTrapFaith, DissentTrapFaith, true,
            NotificationBase.Flair.Negative);
        Log.LogInfo($"[AP] Trap 'Dissent Trap': {DissentTrapFaith} faith.");
    }
}
