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
    [HarmonyPatch("GetLabel")]
    [HarmonyPrefix]
    private static void BeforeLabel(Interaction_DeathCatRitual __instance) => Zero(__instance);

    [HarmonyPatch("OnInteract")]
    [HarmonyPrefix]
    private static void BeforeInteract(Interaction_DeathCatRitual __instance) => Zero(__instance);

    private static void Zero(Interaction_DeathCatRitual instance)
    {
        if (!FollowerGateBypassPatch.Enabled || instance == null)
        {
            return;
        }

        Traverse.Create(instance).Field("TargetFollowerCount").SetValue(0);
        Traverse.Create(instance).Field("EnoughFollowers").SetValue(true);
    }
}
#endif
