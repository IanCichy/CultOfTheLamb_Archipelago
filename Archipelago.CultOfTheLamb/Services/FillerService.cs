using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb.Services;

// Every filler name in items.py needs an entry here, matched by name.
internal static class FillerService
{
    // Big enough to feel like a reward, under the 9999 stack cap (Inventory.cs:266).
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

    private const float DissentTrapFaith = -5f;

    private const int FollowerLevelsPerItem = 3;

    // A Follower's sermon points are Mathf.Clamp(XPLevel, 1, 10), so levels past 10 do nothing
    private const int MaxUsefulFollowerLevel = 10;

    // Read from the same table TryApplyItem grants from, so the popup can't promise something
    // different. Null for anything that isn't a fixed bundle.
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

    // Re-picks the highest Follower under the cap after each level, so it spreads across the
    // flock once the best one tops out. Higher levels mean faster sermons (FollowerInfo.cs:653).
    private static void ApplyFollowerLevelUp()
    {
        var followers = DataManager.Instance?.Followers;
        if (followers == null || followers.Count == 0)
        {
            Log.LogInfo("[AP] Filler 'Follower Level Up': no Followers yet - nothing to level.");
            return;
        }

        var leveled = new List<string>();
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
            leveled.Add($"{best.Name} -> {best.XPLevel}");
            last = best;
        }

        if (leveled.Count == 0)
        {
            Log.LogInfo("[AP] Filler 'Follower Level Up': every Follower is already at the "
                + $"level cap ({MaxUsefulFollowerLevel}).");
            return;
        }

        Log.LogInfo($"[AP] Filler 'Follower Level Up': {string.Join(", ", leveled)}.");

        ApNotification.Show(
            leveled.Count == 1
                ? $"{last.Name} reached level {last.XPLevel}"
                : $"{leveled.Count} follower levels granted. {last.Name} is now level {last.XPLevel}",
            NotificationBase.Flair.Positive);
    }

    // GetFaith clamps and notifies by itself (CultFaithManager.cs:224).
    private static void ApplyDissentTrap()
    {
        // Before a save loads, DataManager is a throwaway the load replaces. A warning, because
        // filler doesn't replay, so the trap is dropped for good.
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
