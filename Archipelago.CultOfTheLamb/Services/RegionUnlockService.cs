using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb.Services;

// Writes DataManager.Instance.UnlockedDungeonDoor (DcplIdx 3). Region 0 is free; the rest open in
// order as Progressive Bishop's Domain copies arrive, or each on its own named item.
internal class RegionUnlockService : IService
{
    private readonly List<string> regionOrder;
    private readonly bool gated;
    private readonly Dictionary<string, string> regionItems;
    private int unlockedCount;

    // Static because the door patch has no client to ask. Cleared with the session.
    private static readonly Dictionary<FollowerLocation, string> keyItems =
        new Dictionary<FollowerLocation, string>();

    internal const string ProgressiveItemName = "Progressive Bishop's Domain";

    internal RegionUnlockService(List<string> regionOrder, bool gated,
        Dictionary<string, string> regionItems)
    {
        this.regionOrder = regionOrder;
        this.gated = gated;
        this.regionItems = regionItems ?? new Dictionary<string, string>();
    }

    internal static string KeyItemFor(FollowerLocation location) =>
        keyItems.TryGetValue(location, out var item) ? item : ProgressiveItemName;

    public void Register()
    {
        unlockedCount = 0;
        RegionLockState.Reset();
        keyItems.Clear();
        foreach (var pair in regionItems)
        {
            if (RegionMapping.RegionToDungeonLocation.TryGetValue(pair.Value, out var location))
            {
                keyItems[location] = pair.Key;
            }
        }
        if (regionOrder == null || regionOrder.Count == 0)
        {
            Log.LogWarning("[AP] RegionUnlockService: no regionOrder in slot data, nothing to unlock.");
            return;
        }
        // Without the region order the door patches would hold every managed region shut.
        RegionLockState.Active = true;

        // all_unlocked has no Bishop's Domain items, so every region opens now.
        if (!gated)
        {
            Log.LogInfo("[AP] All regions unlocked this seed.");
            foreach (var region in regionOrder)
            {
                UnlockRegion(region);
            }
            unlockedCount = regionOrder.Count;
            return;
        }

        Log.LogInfo(regionItems.Count > 0
            ? $"[AP] Free region this seed: {regionOrder[0]}. The rest open as their own Bishop's Domain items arrive."
            : $"[AP] Region order this seed: {string.Join(" -> ", regionOrder.ToArray())} (first is free, the rest open in that order).");
        UnlockRegion(regionOrder[0]);
        unlockedCount = 1;
    }

    public void Unregister()
    {
        // Stop enforcing on disconnect so the save plays as vanilla.
        RegionLockState.Reset();
        keyItems.Clear();
    }

    // Opening is a set add, so arrival order and replays don't matter.
    internal bool TryUnlockByItem(string itemName)
    {
        if (itemName == null || !regionItems.TryGetValue(itemName, out var region))
        {
            return false;
        }

        UnlockRegion(region);
        return true;
    }

    internal void UnlockNextRegion()
    {
        if (regionOrder == null || unlockedCount >= regionOrder.Count)
        {
            Log.LogWarning("[AP] RegionUnlockService: received a region-access item but all regions are already unlocked.");
            return;
        }
        UnlockRegion(regionOrder[unlockedCount]);
        unlockedCount++;
    }

    private void UnlockRegion(string regionName)
    {
        if (!RegionMapping.RegionToDungeonLocation.TryGetValue(regionName, out var location))
        {
            Log.LogWarning($"[AP] RegionUnlockService: unknown region name '{regionName}'.");
            return;
        }

        // No retry here, so this reports the problem rather than fixing it.
        if (!SaveSlot.IsLoaded)
        {
            Log.LogWarning($"[AP] RegionUnlockService: no save loaded, can't unlock {regionName}. "
                + "Connect at a loaded save.");
            return;
        }

        // First, since marking it unlocked is what stops the door patches stripping it back out.
        RegionLockState.MarkUnlocked(location);

        if (!DataManager.Instance.UnlockedDungeonDoor.Contains(location))
        {
            DataManager.Instance.UnlockedDungeonDoor.Add(location);
            Log.LogInfo($"[AP] Unlocked region: {regionName} ({location})");
        }
        else
        {
            Log.LogInfo($"[AP] Region {regionName} ({location}) was already open in the save "
                + "- now also unlocked by Archipelago.");
        }
    }
}
