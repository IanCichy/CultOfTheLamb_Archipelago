using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// Ties region names to the game's own FollowerLocation values. The names match
// worlds/cult_of_the_lamb's REGION_NAMES and the slot data "regionOrder" strings, and each
// FollowerLocation is that region's home-base door and Bishop-kill completion slot. See
// DcplIdx 3: each Enemy*Boss class has its own BossesCompleted.Contains(Dungeon1_N) check.
internal static class RegionMapping
{
    // Region name -> its dungeon. Game knowledge, so it isn't sent in slot data
    internal static readonly Dictionary<string, FollowerLocation> RegionToDungeonLocation = new()
    {
        { "Darkwood", FollowerLocation.Dungeon1_1 },
        { "Anura", FollowerLocation.Dungeon1_2 },
        { "Anchordeep", FollowerLocation.Dungeon1_3 },
        { "Silk Cradle", FollowerLocation.Dungeon1_4 },
    };

    // Filled from slot data at connect, so reordering locations.py can't repoint these checks
    internal static Dictionary<FollowerLocation, long> BishopLocationToCheckId { get; private set; }
        = new();

    internal static void Populate(IReadOnlyDictionary<string, object> slotData)
    {
        var result = new Dictionary<FollowerLocation, long>();

        // Keyed by FollowerLocation member name ("Dungeon1_1") rather than region name, because
        // that's what the kill event hands us and it can't be reordered the way a list can.
        foreach (var entry in SlotData.ParseIdMap(slotData, "bishopLocations"))
        {
            if (SlotData.TryParseEnum<FollowerLocation>(entry.Key, "bishopLocations", out var loc))
            {
                result[loc] = entry.Value;
            }
        }

        BishopLocationToCheckId = result;
        Log.LogInfo($"[AP] Bishop checks: {result.Count} location(s) mapped.");
    }

    internal static void Clear()
    {
        BishopLocationToCheckId = new Dictionary<FollowerLocation, long>();
    }
}
