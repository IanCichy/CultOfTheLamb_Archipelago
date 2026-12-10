#if AP_DEBUG_KEYS
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Debug only. Opens the crusade and ritual doors without their Follower requirement.
// Off until Ctrl+F2 turns it on, then on until restart.
internal static class FollowerGateBypassPatch
{
    internal static bool Enabled;
}

[HarmonyPatch(typeof(Interaction_BaseDungeonDoor), nameof(Interaction_BaseDungeonDoor.GetFollowerCount))]
internal static class DungeonDoorFollowerGatePatch
{
    private static void Postfix(ref bool __result)
    {
        if (FollowerGateBypassPatch.Enabled)
        {
            __result = true;
        }
    }
}

// Same for the ritual before Narinder, Interaction_DeathCatRitual.
// GetLabel recomputes EnoughFollowers from TargetFollowerCount. OnInteract only reads the flag.
[HarmonyPatch(typeof(Interaction_DeathCatRitual))]
internal static class DeathCatRitualFollowerGatePatch
{
    // Priority.Last runs these after NarinderRitualPatch's prefixes. 0 wins while the key is on.
    [HarmonyPatch("GetLabel")]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    private static void BeforeLabel(ref int ___TargetFollowerCount)
    {
        if (FollowerGateBypassPatch.Enabled)
        {
            ___TargetFollowerCount = 0;
        }
    }

    [HarmonyPatch("OnInteract")]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    private static void BeforeInteract(ref int ___TargetFollowerCount, ref bool ___EnoughFollowers)
    {
        if (FollowerGateBypassPatch.Enabled)
        {
            ___TargetFollowerCount = 0;
            ___EnoughFollowers = true;
        }
    }
}
#endif
