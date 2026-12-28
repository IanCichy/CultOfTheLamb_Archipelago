using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Lamb.UI;

namespace Archipelago.CultOfTheLamb.Patches;

// Shows the starting hand in the tutorial's deck reveal instead of the game's 15 free cards.
// Interaction_Tarot.GiveIntroTarotsDeck (:141) is the only caller that passes every free card.
[HarmonyPatch(typeof(UITarotCardsMenuController), nameof(UITarotCardsMenuController.Show),
    new[] { typeof(TarotCards.Card[]), typeof(bool) })]
internal static class TarotHandRevealPatch
{
    // The seed's starting hand, null on vanilla
    internal static IReadOnlyCollection<TarotCards.Card> Hand;

    [HarmonyPrefix]
    private static void Prefix(ref TarotCards.Card[] cards)
    {
        try
        {
            var hand = Hand;
            if (hand == null ||
                hand.Count == 0 ||
                cards == null ||
                !TarotCards.DefaultCards.All(cards.Contains))
            {
                return;
            }

            cards = hand.Concat(cards.Where(TarotCards.CoopCards.Contains)).Distinct().ToArray();
            Log.LogInfo($"[AP] The tutorial deck reveal shows your starting hand of {hand.Count} card(s).");
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't swap the starting hand into the tutorial reveal: {e}");
        }
    }
}
