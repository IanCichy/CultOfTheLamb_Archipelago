using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// Which regions Archipelago currently allows. Written by RegionUnlockService, read by patches.
// Interaction_BaseDungeonDoor.OnInteract (:323) opens on follower count alone (HaveFollowers).
// It never checks UnlockedDungeonDoor. A locked door needs a real block.
internal static class RegionLockState
{
    private static readonly HashSet<FollowerLocation> unlocked = new();

    // Locks apply only while this is true, else a disconnected session locks every door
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

    // True for the 4 base-game Bishop regions, the only ones AP gates.
    // Uses the region table, not the check-id map. It works before a connect.
    internal static bool IsManaged(FollowerLocation location) =>
        RegionMapping.RegionToDungeonLocation.ContainsValue(location);

    internal static bool IsUnlocked(FollowerLocation location) => unlocked.Contains(location);

    internal static bool IsLockedByArchipelago(FollowerLocation location) =>
        Active && IsManaged(location) && !IsUnlocked(location);
}
