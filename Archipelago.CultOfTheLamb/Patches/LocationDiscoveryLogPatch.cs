#if AP_DEBUG_KEYS
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Debug only. Logs each newly discovered location, to find what unlocks each hub.
// The reveals are wired in scene data, with no C# call site in the decompile.
[HarmonyPatch(typeof(DataManager), nameof(DataManager.DiscoverLocation))]
internal static class LocationDiscoveryLogPatch
{
    private static void Postfix(FollowerLocation location, bool __result)
    {
        // False when it was already known
        if (!__result)
        {
            return;
        }

        Log.LogInfo($"[AP] Debug: DISCOVERED {location} while the player was in "
            + $"{PlayerFarming.Location}, day {TimeManager.CurrentDay}.");
    }
}

// Debug only. Logs which one-off NPC rooms are armed for the run about to start.
// These rooms reveal the hubs.
[HarmonyPatch(typeof(DataManager), nameof(DataManager.SetNewRun))]
internal static class SpecialRoomArmedLogPatch
{
    private static void Postfix(FollowerLocation location)
    {
        var d = DataManager.Instance;
        if (d == null)
        {
            return;
        }

        var armed = "";
        if (d.ShowSpecialSozoRoom) armed += " Sozo";
        if (d.ShowSpecialPlimboRoom) armed += " Plimbo";
        if (d.ShowSpecialLighthouseKeeperRoom) armed += " LighthouseKeeper";
        if (d.ShowSpecialFishermanRoom) armed += " Fisherman";
        if (d.ShowSpecialMidasRoom) armed += " Midas";

        Log.LogInfo(armed.Length == 0
            ? $"[AP] Debug: no special NPC room armed for the {location} run."
            : $"[AP] Debug: special NPC room(s) armed for the {location} run:{armed}.");
    }
}
#endif
