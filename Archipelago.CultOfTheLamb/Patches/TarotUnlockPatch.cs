using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Turns tarot card unlocks into checks.
// Every reachable permanent unlock ends at TarotCards.UnlockTrinket or DataManager.UnlockTrinket.
// UnlockRandomTrinket (no callers) and GameManager.Awake (:175) write PlayerFoundTrinkets directly.
// Awake only refills an empty list, and TarotService never leaves it empty.
[HarmonyPatch]
internal static class TarotUnlockPatch
{
    // Null while disconnected, which leaves the game entirely alone.
    internal static Func<TarotCards.Card, UnlockDecision> Decide;

    internal enum UnlockDecision
    {
        Allow,
        SendCheck,

        // Already accounted for. Blocked without sending anything.
        Swallow,
    }

    [HarmonyPatch(typeof(TarotCards), nameof(TarotCards.UnlockTrinket))]
    [HarmonyPrefix]
    private static bool TarotCards_UnlockTrinket_Prefix(TarotCards.Card card, ref bool __result)
        => Intercept(card, ref __result);

    [HarmonyPatch(typeof(DataManager), nameof(DataManager.UnlockTrinket))]
    [HarmonyPrefix]
    private static bool DataManager_UnlockTrinket_Prefix(TarotCards.Card card, ref bool __result)
        => Intercept(card, ref __result);

    private static bool Intercept(TarotCards.Card card, ref bool __result)
    {
        if (Decide == null)
        {
            return true;
        }

        UnlockDecision decision;
        try
        {
            decision = Decide(card);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't decide what to do about tarot card {card}, so the "
                + $"game keeps it and no check is sent: {e}");
            return true;
        }

        switch (decision)
        {
            case UnlockDecision.SendCheck:
                Log.LogInfo($"[AP] Earned tarot card {card} - sending its check. The card itself "
                    + "comes from the multiworld.");
                __result = false;
                return false;

            case UnlockDecision.Swallow:
                __result = false;
                return false;

            default:
                return true;
        }
    }
}
