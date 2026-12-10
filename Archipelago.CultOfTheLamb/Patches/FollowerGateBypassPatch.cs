#if AP_DEBUG_KEYS
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Debug only. Opens the crusade and ritual doors without their Follower requirement, so Narinder
// can be reached without a full playthrough. The real fix is a planned remove_follower_gates
// option. Off until Ctrl+F2 turns it on, and then on until restart.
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

// The Narinder ritual pool is a different class with its own 20-Follower requirement. Zeroes
// TargetFollowerCount as well as setting EnoughFollowers, because GetLabel recomputes the flag
// from the field and would otherwise still render "1 / 20" in red. Both are private.
[HarmonyPatch(typeof(Interaction_DeathCatRitual))]
internal static class DeathCatRitualFollowerGatePatch
{
    // Priority.Last runs these after NarinderRitualPatch's prefixes, so 0 wins while the key is on.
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
