using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// Miniboss and Witness kill key to AP location id, filled from slot data at connect. The key is
// what DataManager.KilledBosses stores, MiniBossController.name, which is also the boss's
// follower skin name (DcplIdx 3a) and not a name players see.
internal static class BossKeyMapping
{
    // Suffix the game appends when re-killing a boss in post-game (Layer2) mode
    internal const string PostGameSuffix = "_P2";

    internal static Dictionary<string, long> BossKeyToCheckId { get; private set; } = new();

    internal static void Populate(IReadOnlyDictionary<string, object> slotData)
    {
        BossKeyToCheckId = SlotData.ParseIdMap(slotData, "bossKeyLocations");
        Log.LogInfo($"[AP] Boss checks: {BossKeyToCheckId.Count} miniboss/Witness location(s) mapped.");
    }

    internal static void Clear()
    {
        BossKeyToCheckId = new Dictionary<string, long>();
    }

    // The four Witness (Beholder) kill keys in Darkwood/Anura/Anchordeep/Silk Cradle order,
    // confirmed by DataManager.cs:740-743, where BeatenWitnessDungeon1..4 check these names
    internal static readonly string[] WitnessKeys =
    {
        "Boss Beholder 1",
        "Boss Beholder 2",
        "Boss Beholder 3",
        "Boss Beholder 4",
    };

    internal static bool IsPostGameVariant(string bossKey) =>
        bossKey != null && bossKey.EndsWith(PostGameSuffix);
}
