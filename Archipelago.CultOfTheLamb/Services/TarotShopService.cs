using System.Collections.Generic;
using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb.Services;

// Sends a check when a tarot card is bought from a hub shop. Each hub always sells the same
// cards, so each purchase is a fixed location, 16 across the four hubs, keyed by enum name. A card
// bought while disconnected is lost: tarot purchases skip the shop's save, so nothing marks it.
internal class TarotShopService : IService
{
    private readonly ArchipelagoSession session;
    private readonly Dictionary<string, long> cardToCheckId;

    internal TarotShopService(ArchipelagoSession session, Dictionary<string, long> cardToCheckId)
    {
        this.session = session;
        this.cardToCheckId = cardToCheckId ?? new Dictionary<string, long>();
    }

    public void Register()
    {
        ShopPurchasePatch.OnItemPurchased += HandleItemPurchased;
        Log.LogInfo($"[AP] Tarot shop checks active: {cardToCheckId.Count} card(s) mapped.");
    }

    public void Unregister()
    {
        ShopPurchasePatch.OnItemPurchased -= HandleItemPurchased;
    }

    private void HandleItemPurchased(BuyEntry entry)
    {
        // Decorations and plain items flow through the same patch. Only cards are locations.
        if (entry == null || !entry.TarotCard)
        {
            return;
        }

        var cardName = entry.Card.ToString();
        if (!cardToCheckId.TryGetValue(cardName, out var checkId))
        {
            // A card sold somewhere we haven't catalogued. Worth surfacing rather than
            // dropping, because it is a location we could be offering and aren't.
            Log.LogInfo($"[AP] Bought tarot card '{cardName}' with no mapped AP location - skipping.");
            return;
        }

        // Before the check, because the purchase cutscene is already running. The card unlock
        // lands a couple of seconds from now, and this has to be armed before it does.
        ShopSlotDisplayPatch.SuppressNextUnlock(entry.Card);

        Log.LogInfo($"[AP] Bought tarot card '{cardName}', sending check {checkId}");
        CheckSender.Send(session, checkId);
    }
}
