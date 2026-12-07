using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Every reachable permanent unlock ends at TarotCards.UnlockTrinket or DataManager.UnlockTrinket,
// so this covers all 85 unlock conditions. UnlockRandomTrinket (no callers yet) and
// GameManager.Awake (:175-194, handled in TarotService.Tick) write PlayerFoundTrinkets directly.
[HarmonyPatch]
internal static class TarotUnlockPatch
{
    // Null while disconnected, which leaves the game entirely alone.
    internal static Func<TarotCards.Card, UnlockDecision> Decide;

    internal enum UnlockDecision
    {
        Allow,
        SendCheck,

        // Already accounted for, so swallowed without sending anything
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
            // Up a card and down a check beats withholding a card nobody is going to send.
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
