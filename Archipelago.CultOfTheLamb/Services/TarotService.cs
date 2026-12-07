using System;
using System.Collections.Generic;
using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;
using Newtonsoft.Json.Linq;

namespace Archipelago.CultOfTheLamb.Services;

// Cards are matched through slot data keyed by AP item name, since display names don't match the
// game's ("The Burning Dead" is Skull). A card earned while disconnected sends no check; the
// connect sweep revokes it and Restore hands it back on disconnect.
// Sending that check would mean telling an offline card apart from a granted one, which needs a
// new saved record, and Register can't hold it because it runs before any items are applied.
internal class TarotService : IService
{
    private readonly ArchipelagoSession session;

    private readonly Dictionary<string, TarotCards.Card> itemNameToCard;

    // Cards sold in shops are absent, since their check lives on the shop slot.
    private readonly Dictionary<TarotCards.Card, long> cardToCheckId;

    private readonly HashSet<TarotCards.Card> startingCards;

    private readonly ManagedCollection<TarotCards.Card> collection;

    internal TarotService(
        ArchipelagoSession session,
        Dictionary<string, TarotCards.Card> itemNameToCard,
        Dictionary<TarotCards.Card, long> cardToCheckId,
        HashSet<TarotCards.Card> startingCards)
    {
        this.session = session;
        this.itemNameToCard = itemNameToCard ?? new Dictionary<string, TarotCards.Card>();
        this.cardToCheckId = cardToCheckId ?? new Dictionary<TarotCards.Card, long>();
        this.startingCards = startingCards ?? new HashSet<TarotCards.Card>();

        collection = new ManagedCollection<TarotCards.Card>(
            TarotCollectionBacking.Key,
            new TarotCollectionBacking(),
            this.itemNameToCard.Values,
            TarotCollectionBacking.Noun,
            TarotCollectionBacking.LegacyKey);
    }

    public void Register()
    {
        collection.Begin();
        GrantStartingCards();

        TarotUnlockPatch.Decide = Decide;
        TarotVisibility.GrantedCards = () => collection.Granted;
        Log.LogInfo($"[AP] Tarot cards active: {itemNameToCard.Count} managed, "
            + $"{startingCards.Count} granted at start.");
    }

    public void Unregister()
    {
        // Reference writes are safe from any thread.
        TarotUnlockPatch.Decide = null;
        TarotVisibility.GrantedCards = null;

        // This runs on the websocket thread, and PlayerFoundTrinkets is a plain List the main
        // thread iterates. If a reconnect beats the drain, the new session's sweep takes back out
        // whatever this puts in.
        MainThreadQueue.Enqueue(collection.End);
    }

    internal void Tick()
    {
        collection.Tick();
    }

    private TarotUnlockPatch.UnlockDecision Decide(TarotCards.Card card)
    {
        // Co-op cards, or Woolhaven ones without the DLC option. Nothing here would grant them back.
        if (!collection.IsManaged(card))
        {
            return TarotUnlockPatch.UnlockDecision.Allow;
        }

        if (ShopSlotDisplayPatch.ConsumeSuppressedUnlock(card))
        {
            return TarotUnlockPatch.UnlockDecision.Swallow;
        }

        // Sent even when the card is already granted, so finding a card the multiworld already
        // gave you still pays its check.
        if (cardToCheckId.TryGetValue(card, out var checkId))
        {
            CheckSender.Send(session, checkId);
            return TarotUnlockPatch.UnlockDecision.SendCheck;
        }

        // Its check lives on a shop slot, but the card still comes from the pool.
        return TarotUnlockPatch.UnlockDecision.Swallow;
    }

    // Granting is a set Add, so this replays safely, which it must: the collection is rebuilt
    // from the item history on every connect.
    internal bool TryApplyItem(string itemName)
    {
        if (itemName == null || !itemNameToCard.TryGetValue(itemName, out var card))
        {
            return false;
        }

        // No game alert: it would badge a card the game's own collection doesn't contain.
        collection.Grant(card);

        Log.LogInfo($"[AP] Tarot card '{itemName}' ({card}) unlocked.");
        return true;
    }

    private void GrantStartingCards()
    {
        foreach (var card in startingCards)
        {
            collection.Grant(card);
        }
    }

    internal static Dictionary<string, TarotCards.Card> ParseCards(
        IReadOnlyDictionary<string, object> slotData)
    {
        var result = new Dictionary<string, TarotCards.Card>();

        if (!slotData.TryGetValue("tarotCards", out var raw) || raw is not JObject mapping)
        {
            return result;
        }

        foreach (var entry in mapping)
        {
            if (TryParseCard(entry.Value?.ToString(), entry.Key, out var card))
            {
                result[entry.Key] = card;
            }
        }

        return result;
    }

    internal static Dictionary<TarotCards.Card, long> ParseCardLocations(
        IReadOnlyDictionary<string, object> slotData)
    {
        var result = new Dictionary<TarotCards.Card, long>();

        if (!slotData.TryGetValue("tarotCardLocations", out var raw) || raw is not JObject mapping)
        {
            return result;
        }

        foreach (var entry in mapping)
        {
            if (TryParseCard(entry.Key, entry.Key, out var card)
                && TryParseLocationId(entry.Value, entry.Key, out var locationId))
            {
                result[card] = locationId;
            }
        }

        return result;
    }

    internal static HashSet<TarotCards.Card> ParseStartingCards(
        IReadOnlyDictionary<string, object> slotData)
    {
        var result = new HashSet<TarotCards.Card>();

        if (!slotData.TryGetValue("startingTarotCards", out var raw) || raw is not JArray names)
        {
            return result;
        }

        foreach (var name in names)
        {
            if (TryParseCard(name?.ToString(), name?.ToString(), out var card))
            {
                result.Add(card);
            }
        }

        return result;
    }

    private static bool TryParseCard(string internalName, string context, out TarotCards.Card card)
    {
        return SlotData.TryParseEnum(internalName, context, out card);
    }

    // This runs during connect, where a throw would cost the whole session.
    private static bool TryParseLocationId(JToken value, string context, out long locationId)
    {
        locationId = 0;

        try
        {
            locationId = value.ToObject<long>();
            return true;
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Slot data has a non-numeric location id for '{context}': "
                + $"{e.Message} - skipping it.");
            return false;
        }
    }
}
