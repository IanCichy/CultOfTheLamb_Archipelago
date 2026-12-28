using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;
using Newtonsoft.Json.Linq;

namespace Archipelago.CultOfTheLamb.Services;

// Grants tarot card items and sends a check when the game unlocks a managed card.
// Each connect rebuilds the collection: unmanaged cards, the starting hand, then the item replay.
// TarotOfferGatePatch keeps a sent card on offer where the game only offers unowned cards.
// Cards are matched by AP item name. Display names differ ("The Burning Dead" is Skull).
internal class TarotService : IService
{
    private readonly ArchipelagoSession session;

    private readonly Dictionary<string, TarotCards.Card> itemNameToCard;

    // Card -> its "Tarot Card - X" location id, from slot data (Hearts2 -> 3051099).
    // A card with no check isn't in here.
    private readonly Dictionary<TarotCards.Card, long> locationIdByCard;

    // The dealt hand on a random-hand seed. Empty on a vanilla one
    private readonly HashSet<TarotCards.Card> startingCards;

    private readonly HashSet<TarotCards.Card> managed;

    // Cards the multiworld sent. Rebuilt by the item replay on every connect
    private readonly HashSet<TarotCards.Card> received = new();

    private readonly bool randomizedHand;

    // Set until the collection has been rebuilt into a loaded save
    private bool dealPending;

    // Managed cards the deal found that weren't dealt or sent yet: sent by the multiworld in an
    // earlier session, or earned while disconnected. Sorted out once the item history is in.
    private readonly HashSet<TarotCards.Card> unexplained = new();

    // The item history comes in the same server message as Connected, but can land after Register.
    // Seconds after connect before unexplained cards are judged.
    private const float OfflineCheckDelay = 3f;
    private float offlineCheckAt;

    // True once the item replay has caught up with what this save applied before
    internal Func<bool> ItemReplayDone;

    internal TarotService(
        ArchipelagoSession session,
        Dictionary<string, TarotCards.Card> itemNameToCard,
        Dictionary<TarotCards.Card, long> locationIdByCard,
        HashSet<TarotCards.Card> startingCards,
        bool randomizedHand)
    {
        this.session = session;
        this.itemNameToCard = itemNameToCard ?? new Dictionary<string, TarotCards.Card>();
        this.locationIdByCard = locationIdByCard ?? new Dictionary<TarotCards.Card, long>();
        this.startingCards = startingCards ?? new HashSet<TarotCards.Card>();
        managed = new HashSet<TarotCards.Card>(this.itemNameToCard.Values);
        this.randomizedHand = randomizedHand;
    }

    public void Register()
    {
        TarotUnlockPatch.Decide = Decide;
        TarotOfferGatePatch.CheckState = CardCheckState;
        ShopSlotDisplayPatch.CardCheckIsOpen = CardCheckState;
        CrusadeTarotStandPatch.Active = true;
        // A vanilla seed starts with the game's 15. Its tutorial reveal is left alone.
        TarotHandRevealPatch.Hand = randomizedHand ? startingCards : null;
        dealPending = true;
        offlineCheckAt = UnityEngine.Time.realtimeSinceStartup + OfflineCheckDelay;
        TryDealHand();
        Log.LogInfo($"[AP] Tarot cards active: {managed.Count} managed, {startingCards.Count} starting card(s){(randomizedHand ? " dealt as a random hand" : " on top of the 15 free cards")}. Cards stay in the save.");
    }

    public void Unregister()
    {
        // Reference writes are safe from any thread, and the save owes nothing back.
        TarotUnlockPatch.Decide = null;
        TarotOfferGatePatch.CheckState = null;
        ShopSlotDisplayPatch.CardCheckIsOpen = null;
        CrusadeTarotStandPatch.Active = false;
        TarotHandRevealPatch.Hand = null;
    }

    // Only finishes a rebuild that connect couldn't do before a save was loaded.
    internal void Tick()
    {
        if (dealPending)
        {
            TryDealHand();
        }

        // A card sent in an earlier session looks unexplained until the replay reaches it
        if (unexplained.Count > 0 && UnityEngine.Time.realtimeSinceStartup >= offlineCheckAt
            && ItemReplayDone?.Invoke() == true)
        {
            SendOfflineChecks();
        }

        SendChecksTheSaveRecords();
    }

    // Card sources the game records in the save. Owning a card proves nothing (dealt cards are
    // owned from the start), but these flags only flip when the player earns the card.
    private static readonly (TarotCards.Card Card, Func<DataManager, bool> Earned)[] EarnedBySaveFlag =
    {
        // First knucklebones win against each player (Interaction_Knucklebones :227)
        (TarotCards.Card.Hearts2, d => d.Knucklebones_Opponent_Ratau_Won),
        (TarotCards.Card.PoisonImmune, d => d.Knucklebones_Opponent_0_Won),          // Flinky
        (TarotCards.Card.BlackSoulOnDamage, d => d.Knucklebones_Opponent_1_Won),     // Klunko and Bop
        (TarotCards.Card.BlackSoulAutoRecharge, d => d.Knucklebones_Opponent_2_Won), // Shrumy
        // The fisherman goes 1 -> 2 when he hands over the card (Interaction_FishermanRatoo :183)
        (TarotCards.Card.NeptunesCurse, d => d.RatooFishingProgress >= 2),
    };

    // Checks from EarnedBySaveFlag sent this session. Tick sends each one once
    private readonly HashSet<TarotCards.Card> sentFromSave = new();

    // Catches checks earned while disconnected, or on another seed with the same save
    private void SendChecksTheSaveRecords()
    {
        var data = SaveSlot.IsLoaded ? DataManager.Instance : null;
        if (data == null || sentFromSave.Count == EarnedBySaveFlag.Length)
        {
            return;
        }

        foreach (var (card, earned) in EarnedBySaveFlag)
        {
            if (sentFromSave.Contains(card) || !earned(data))
            {
                continue;
            }

            sentFromSave.Add(card);
            if (CardCheckState(card) == true)
            {
                Log.LogInfo($"[AP] The save shows tarot card {card} was earned - sending its check.");
                CheckSender.Send(session, locationIdByCard[card]);
            }
        }
    }

    // A managed card in the save that the multiworld never sent was earned while disconnected.
    // Its check goes out now. The card stays out: it comes from the multiworld like any other.
    private void SendOfflineChecks()
    {
        var sent = new HashSet<TarotCards.Card>(received);
        foreach (var item in session.Items.AllItemsReceived)
        {
            if (item?.ItemName != null && itemNameToCard.TryGetValue(item.ItemName, out var card))
            {
                sent.Add(card);
            }
        }

        var sentNow = 0;
        foreach (var card in unexplained)
        {
            if (!sent.Contains(card) && CheckIsOpen(card))
            {
                CheckSender.Send(session, locationIdByCard[card]);
                sentNow++;
            }
        }

        unexplained.Clear();
        if (sentNow > 0)
        {
            Log.LogInfo($"[AP] Sent {sentNow} tarot check(s) for cards earned while disconnected.");
        }
    }

    // Replaces the collection in one assignment. GameManager.Awake (:175) refills the 15 free
    // cards into an empty list. Runs on every connect from slot data and the item history alone.
    private void TryDealHand()
    {
        if (!SaveSlot.IsLoaded || DataManager.Instance?.PlayerFoundTrinkets == null)
        {
            return;
        }

        dealPending = false;

        var found = DataManager.Instance.PlayerFoundTrinkets;
        var notYetSent = found.Where(card => managed.Contains(card) && !startingCards.Contains(card)
            && !received.Contains(card) && !KeptWithoutCheck(card)).ToList();
        unexplained.UnionWith(notYetSent);

        // Unmanaged cards stay: co-op, post-game, shop cards without shop checks, and on a vanilla
        // seed the 15 free cards. So do Woolhaven cards the game gave out with no check to send.
        var hand = found.Where(card => !managed.Contains(card) || KeptWithoutCheck(card))
            .Concat(startingCards)
            .Concat(received)
            .Distinct()
            .ToList();

        // Only possible with broken slot data. Leaving the save alone beats letting the game
        // refill it with the 15.
        if (hand.Count == 0)
        {
            Log.LogWarning("[AP] This seed's starting tarot cards are empty, so the collection was left as it is.");
            return;
        }

        DataManager.Instance.PlayerFoundTrinkets = hand;

        Log.LogInfo($"[AP] Dealt the tarot cards: {startingCards.Count} starting card(s), {notYetSent.Count} other managed card(s) cleared until the item replay adds back what the multiworld has sent. {hand.Count} card(s) in the collection now.");
    }

    // A Woolhaven card with no location this seed. The game gives it out, and nothing is owed back
    private bool KeptWithoutCheck(TarotCards.Card card) =>
        managed.Contains(card) && !locationIdByCard.ContainsKey(card)
        && TarotCards.MajorDLCCards.Contains(card);

    // Whether earning this card would still send a check. False for cards with no location of
    // their own (free, Woolhaven and shop cards) and for checks already sent.
    private bool CheckIsOpen(TarotCards.Card card)
    {
        return locationIdByCard.TryGetValue(card, out var checkId)
            && !session.Locations.AllLocationsChecked.Contains(checkId);
    }

    // Null for a card with no check of its own, else whether that check is still open
    private bool? CardCheckState(TarotCards.Card card)
    {
        if (!locationIdByCard.TryGetValue(card, out var checkId))
        {
            return null;
        }

        return !session.Locations.AllLocationsChecked.Contains(checkId);
    }

    private TarotUnlockPatch.UnlockDecision Decide(TarotCards.Card card)
    {
        // Co-op cards, or Woolhaven ones without the DLC option. Nothing here would grant them back.
        if (!managed.Contains(card))
        {
            return TarotUnlockPatch.UnlockDecision.Allow;
        }

        if (ShopSlotDisplayPatch.ConsumeSuppressedUnlock(card))
        {
            return TarotUnlockPatch.UnlockDecision.Swallow;
        }

        // Sent even when the card is already held.
        // Finding a card the multiworld already gave you still pays its check.
        if (locationIdByCard.TryGetValue(card, out var checkId))
        {
            CheckSender.Send(session, checkId);
            return TarotUnlockPatch.UnlockDecision.SendCheck;
        }

        // Already held, like the tutorial deck reveal unlocking your dealt hand. Nothing to log
        if (DataManager.Instance?.PlayerFoundTrinkets?.Contains(card) == true)
        {
            return TarotUnlockPatch.UnlockDecision.Swallow;
        }

        // No check of its own (a Woolhaven card on a starting-hand seed). The game gives it, and the
        // multiworld's copy is a duplicate when it arrives
        Log.LogInfo($"[AP] Tarot unlock {card}: no check of its own, so the game gives it.");
        return TarotUnlockPatch.UnlockDecision.Allow;
    }

    // A set Add. Safe to replay: the item history replays on every connect.
    // No game alert. The item popup already announces it.
    internal bool TryApplyItem(string itemName)
    {
        if (itemName == null || !itemNameToCard.TryGetValue(itemName, out var card))
        {
            return false;
        }

        received.Add(card);
        var found = SaveSlot.IsLoaded ? DataManager.Instance?.PlayerFoundTrinkets : null;
        if (found == null)
        {
            // Mid-load. The next Tick re-deals once the save is back, and that picks this up.
            dealPending = true;
        }
        else if (!found.Contains(card))
        {
            found.Add(card);
        }

        Log.LogInfo($"[AP] Tarot card '{itemName}' ({card}) unlocked.");
        return true;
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
