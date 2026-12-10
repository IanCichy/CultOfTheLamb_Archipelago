using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Sets how many Followers the ritual before Narinder needs.
// Interaction_DeathCatRitual (:284) has a private TargetFollowerCount (:354).
// Awake, GetLabel and OnInteract need prefix patches.
[HarmonyPatch(typeof(Interaction_DeathCatRitual))]
internal static class NarinderRitualPatch
{
    // From slot data while connected else the game's default 20
    internal static int RequiredFollowers { get; set; } = 20;

    [HarmonyPatch("Awake")]
    [HarmonyPrefix]
    private static void BeforeAwake(ref int ___TargetFollowerCount) =>
        ___TargetFollowerCount = RequiredFollowers;

    [HarmonyPatch("GetLabel")]
    [HarmonyPrefix]
    private static void BeforeLabel(ref int ___TargetFollowerCount) =>
        ___TargetFollowerCount = RequiredFollowers;

    [HarmonyPatch("OnInteract")]
    [HarmonyPrefix]
    private static void BeforeInteract(ref int ___TargetFollowerCount, ref bool ___EnoughFollowers)
    {
        ___TargetFollowerCount = RequiredFollowers;
        ___EnoughFollowers = DataManager.Instance != null && DataManager.Instance.Followers.Count >= RequiredFollowers;
    }
}
