using System.Collections.Generic;
using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb.Services;

// Sends a check for each tarot card bought in a hub shop, keyed by card enum name.
// Each hub always sells the same cards.
// A card bought while disconnected is lost: tarot purchases skip the shop's save.
internal class TarotShopService : IService
{
    private readonly ArchipelagoSession session;
    // Card name -> its hub shop slot location id, from slot data tarotShopLocations. 16 entries.
    private readonly Dictionary<string, long> slotLocationIdByCard;

    internal TarotShopService(ArchipelagoSession session, Dictionary<string, long> slotLocationIdByCard)
    {
        this.session = session;
        this.slotLocationIdByCard = slotLocationIdByCard ?? new Dictionary<string, long>();
    }

    public void Register()
    {
        ShopPurchasePatch.OnItemPurchased += HandleItemPurchased;
        Log.LogInfo($"[AP] Tarot shop checks active: {slotLocationIdByCard.Count} card(s) mapped.");
    }

    public void Unregister()
    {
        ShopPurchasePatch.OnItemPurchased -= HandleItemPurchased;
    }

    private void HandleItemPurchased(BuyEntry entry)
    {
        if (entry == null || !entry.TarotCard)
        {
            return;
        }

        var cardName = entry.Card.ToString();
        if (!slotLocationIdByCard.TryGetValue(cardName, out var checkId))
        {
            Log.LogInfo($"[AP] Bought tarot card '{cardName}': not a hub shop slot check.");
            return;
        }

        // Armed before the check. The purchase cutscene is already running and the unlock lands within seconds.
        ShopSlotDisplayPatch.SuppressNextUnlock(entry.Card);

        Log.LogInfo($"[AP] Bought tarot card '{cardName}', sending check {checkId}");
        CheckSender.Send(session, checkId);
    }
}
