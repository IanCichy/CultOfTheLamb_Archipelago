using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// Which regions Archipelago currently allows, static so Harmony patches can consult it, written
// only by RegionUnlockService. Unlocking alone isn't enough to gate regions:
// Interaction_BaseDungeonDoor.OnInteract() opens a door purely on the follower-count requirement
// (HaveFollowers), never consulting UnlockedDungeonDoor, so an AP-locked door needs a real block.
internal static class RegionLockState
{
    private static readonly HashSet<FollowerLocation> unlocked = new();

    // Locking is enforced only while this is true, or a disconnected session locks every door
    internal static bool Active { get; set; }

    internal static void Reset()
    {
        unlocked.Clear();
        Active = false;
    }

    internal static void MarkUnlocked(FollowerLocation location)
    {
        unlocked.Add(location);
    }

    // True for the 4 base-game Bishop regions, the only ones AP gates. Asks the region table and
    // not the check-id map, because which dungeons exist is game knowledge, true before a connect
    internal static bool IsManaged(FollowerLocation location) =>
        RegionMapping.RegionToDungeonLocation.ContainsValue(location);

    internal static bool IsUnlocked(FollowerLocation location) => unlocked.Contains(location);

    internal static bool IsLockedByArchipelago(FollowerLocation location) =>
        Active && IsManaged(location) && !IsUnlocked(location);
}
