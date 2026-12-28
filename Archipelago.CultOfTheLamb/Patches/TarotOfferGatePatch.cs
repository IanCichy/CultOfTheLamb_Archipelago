using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Makes sources that only offer an unowned card answer from check state instead.
// Check open: the card looks unowned for one call. It's offered even if the multiworld sent it.
// Check sent: the card looks owned. It isn't offered again before its item arrives.
// Only sources whose card can hold a check. Shops use ShopSlotDisplayPatch.
internal static class TarotOfferGatePatch
{
    // Null for a card with no check, else whether its check is still open
    internal static Func<TarotCards.Card, bool?> CheckState;

    // Added for the call, taken out again by Restore
    private const int Added = -2;

    // Returns where the card was taken from, Added, or -1 if the list was left alone.
    // A failure costs one offer, not the game's routine
    private static int Hide(TarotCards.Card card)
    {
        try
        {
            var found = DataManager.Instance?.PlayerFoundTrinkets;
            var open = CheckState?.Invoke(card);
            if (found == null || !open.HasValue)
            {
                return -1;
            }

            var index = found.IndexOf(card);
            if (open.Value && index >= 0)
            {
                found.RemoveAt(index);
                return index;
            }

            if (!open.Value && index < 0)
            {
                found.Add(card);
                return Added;
            }

            return -1;
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't check whether tarot card {card} is still a check, so the game decides whether to offer it: {e.Message}");
            return -1;
        }
    }

    // An error, not a warning: a card left out here is one the player no longer has
    private static void Restore(TarotCards.Card card, int index)
    {
        if (index == Added)
        {
            DataManager.Instance?.PlayerFoundTrinkets?.Remove(card);
            return;
        }

        if (index < 0)
        {
            return;
        }

        try
        {
            var found = DataManager.Instance?.PlayerFoundTrinkets;
            if (found == null || found.Contains(card))
            {
                return;
            }

            found.Insert(Math.Min(index, found.Count), card);
        }
        catch (Exception e)
        {
            Log.LogError($"[AP] Couldn't put tarot card {card} back after an offer check, so it is missing until you reconnect: {e}");
        }
    }

    // Consecrated Oil of Renewal, from a dungeon challenge once relics are onboarded
    // (Interaction_DungeonChallenge (:107)). Wraps each step of GiveRewardIE.
    // The finalizer puts the card back if a step throws.
    [HarmonyPatch(typeof(Interaction_DungeonChallenge), "GiveRewardIE", MethodType.Enumerator)]
    private static class DungeonChallenge
    {
        private const TarotCards.Card Card = TarotCards.Card.DecreaseRelicCharge;

        [HarmonyPrefix]
        private static void Prefix(out int __state) => __state = Hide(Card);

        [HarmonyFinalizer]
        private static void Finalizer(int __state) => Restore(Card, __state);
    }

    // The Lovers II, from showing mercy in the fight pit (RitualFightpit (:299)).
    [HarmonyPatch(typeof(RitualFightpit), "ShowMercy", MethodType.Enumerator)]
    private static class Fightpit
    {
        private const TarotCards.Card Card = TarotCards.Card.Lovers2;

        [HarmonyPrefix]
        private static void Prefix(out int __state) => __state = Hide(Card);

        [HarmonyFinalizer]
        private static void Finalizer(int __state) => Restore(Card, __state);
    }

    // The Lovers II again, from a wedding (RitualWedding (:258)).
    [HarmonyPatch(typeof(RitualWedding), "ContinueRitual", MethodType.Enumerator)]
    private static class Wedding
    {
        private const TarotCards.Card Card = TarotCards.Card.Lovers2;

        [HarmonyPrefix]
        private static void Prefix(out int __state) => __state = Hide(Card);

        [HarmonyFinalizer]
        private static void Finalizer(int __state) => Restore(Card, __state);
    }

    // The Joker, from the Rot flower (Interaction_DepositFollowerPlant (:60)). Woolhaven only.
    // A check with include_woolhaven, an all-Bishops goal and tarot_starting_hand vanilla.
    [HarmonyPatch(typeof(Interaction_DepositFollowerPlant), "OpenIE", MethodType.Enumerator)]
    private static class RotFlower
    {
        private const TarotCards.Card Card = TarotCards.Card.Joker;

        [HarmonyPrefix]
        private static void Prefix(out int __state) => __state = Hide(Card);

        [HarmonyFinalizer]
        private static void Finalizer(int __state) => Restore(Card, __state);
    }

    // Fervour's Host, from Helob once you've bought followers from him four times
    // (spiderShop (:173)). A plain method: one call is the whole window.
    [HarmonyPatch(typeof(spiderShop), nameof(spiderShop.CheckCount))]
    private static class Helob
    {
        private const TarotCards.Card Card = TarotCards.Card.Arrows;

        [HarmonyPrefix]
        private static void Prefix(out int __state) => __state = Hide(Card);

        [HarmonyFinalizer]
        private static void Finalizer(int __state) => Restore(Card, __state);
    }
}
