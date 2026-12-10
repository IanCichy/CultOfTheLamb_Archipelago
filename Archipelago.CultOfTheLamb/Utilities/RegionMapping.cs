using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// Region names to the game's FollowerLocation values, and Bishop kills to check ids.
// Names match the world's REGION_NAMES and the slot data "regionOrder" strings.
// Each FollowerLocation is that region's base door and its BossesCompleted entry (DcplIdx 3).
internal static class RegionMapping
{
    // Region name to its dungeon. Game knowledge, not slot data
    internal static readonly Dictionary<string, FollowerLocation> RegionToDungeonLocation = new()
    {
        { "Darkwood", FollowerLocation.Dungeon1_1 },
        { "Anura", FollowerLocation.Dungeon1_2 },
        { "Anchordeep", FollowerLocation.Dungeon1_3 },
        { "Silk Cradle", FollowerLocation.Dungeon1_4 },
    };

    // From slot data at connect. Reordering locations.py can't repoint these checks.
    internal static Dictionary<FollowerLocation, long> BishopLocationToCheckId { get; private set; }
        = new();

    internal static void Populate(IReadOnlyDictionary<string, object> slotData)
    {
        var result = new Dictionary<FollowerLocation, long>();

        // Keyed by FollowerLocation name ("Dungeon1_1"), which is what the kill event hands us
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
