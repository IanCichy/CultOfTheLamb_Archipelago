using System;
using System.Collections.Generic;
using HarmonyLib;
using Lamb.UI;

namespace Archipelago.CultOfTheLamb.Patches;

// Adds the granted Archipelago cards to PlayerFoundTrinkets for one call, then takes them back.
// Only the draw pool and the collection screen see them. The game's own filtering still applies.
// Other readers are left alone on purpose. The all-tarots achievement writes a permanent unlock.
internal static class TarotVisibility
{
    // Set by TarotService while connected, null otherwise
    internal static Func<IEnumerable<TarotCards.Card>> GrantedCards;

    // Returns the cards it added. Take removes only those.
    // A partial failure still returns what was added. A card left in the list is a permanent unlock.
    private static List<TarotCards.Card> Lend()
    {
        List<TarotCards.Card> lent = null;

        try
        {
            var granted = GrantedCards?.Invoke();
            if (granted == null)
            {
                return null;
            }

            var found = DataManager.Instance?.PlayerFoundTrinkets;
            if (found == null)
            {
                return null;
            }

            foreach (var card in granted)
            {
                if (found.Contains(card))
                {
                    continue;
                }

                (lent ??= new List<TarotCards.Card>()).Add(card);
                found.Add(card);
            }
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't lend the Archipelago cards to the game's list, so "
                + $"some may not show up: {e}");
        }

        return lent;
    }

    private static void Take(List<TarotCards.Card> lent)
    {
        if (lent == null)
        {
            return;
        }

        try
        {
            var found = DataManager.Instance?.PlayerFoundTrinkets;
            if (found == null)
            {
                return;
            }

            foreach (var card in lent)
            {
                found.Remove(card);
            }
        }
        catch (Exception e)
        {
            Log.LogError($"[AP] Couldn't take back {lent.Count} lent card(s), so they may now "
                + $"count as permanently found: {e}");
        }
    }

    // The in-run draw pool that pedestals and shrines offer from mid-crusade
    [HarmonyPatch(typeof(TarotCards), nameof(TarotCards.GetUnusedFoundTrinkets))]
    internal static class DrawPool
    {
        [HarmonyPrefix]
        private static void Prefix(out List<TarotCards.Card> __state)
        {
            __state = Lend();
        }

        // A finalizer. Still runs if the original throws
        [HarmonyFinalizer]
        private static void Finalizer(List<TarotCards.Card> __state)
        {
            Take(__state);
        }
    }

    // The collection screen reads PlayerFoundTrinkets directly and through TarotCards.IsUnlocked
    [HarmonyPatch(typeof(UITarotCardsMenuController), "OnShowStarted")]
    internal static class CollectionScreen
    {
        [HarmonyPrefix]
        private static void Prefix(out List<TarotCards.Card> __state)
        {
            __state = Lend();
        }

        [HarmonyFinalizer]
        private static void Finalizer(List<TarotCards.Card> __state)
        {
            Take(__state);
        }
    }
}
