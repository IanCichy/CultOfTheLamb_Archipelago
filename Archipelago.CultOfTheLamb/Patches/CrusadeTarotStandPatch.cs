using System;
using System.Linq;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Keeps the tarot stand in three crusade rooms, whatever Bishops are beaten.
// The game deletes each stand on load until one set Bishop is beaten (a DeleteOnVariable on the
// stand's GameObject): the Heart room needs Heket, Chemach's room and the rat room need Kallamar.
// Regions open out of order here. The stand stays whenever the room spawns.
// What the stand sells is still up to ShopSlotDisplayPatch.
[HarmonyPatch(typeof(DeleteOnVariable), "Play")]
internal static class CrusadeTarotStandPatch
{
    // Matching the card leaves every other DeleteOnVariable alone
    private static readonly TarotCards.Card[] KeptCards =
    {
        TarotCards.Card.Hearts3,       // The Hearts III, Heart room
        TarotCards.Card.MoreRelics,    // The Collector, Chemach's room
        TarotCards.Card.ImmuneToTraps, // The Intangible, rat room
    };

    internal static bool Active;

    [HarmonyPrefix]
    private static bool Prefix(DeleteOnVariable __instance)
    {
        if (!Active || __instance == null)
        {
            return true;
        }

        try
        {
            var shop = __instance.GetComponent<shopKeeperManager>();
            if (shop == null || !shop.TarotCardShop || shop.ItemsForSale == null)
            {
                return true;
            }

            var keepCard = shop.ItemsForSale.FirstOrDefault(x => x != null &&
                                                           x.TarotCard &&
                                                           KeptCards.Contains(x.Card));

            if (keepCard == null)
            {
                return true;
            }

            Log.LogInfo($"[AP] Kept the tarot stand selling {keepCard.Card} in '{__instance.gameObject.name}'");
            return false;
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't check a DeleteOnVariable for a tarot stand, so the game decides: {e.Message}");
            return true;
        }
    }
}
