using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;
using I2.Loc;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Services;

// A shop can load before or after connecting, so both paths queue it and Tick decorates it over
// the next few frames, since the card art doesn't exist yet when the shop starts. Item names come
// from one scout on connect, because the prompt is rebuilt every frame.
internal class ShopIconService : IService
{
    private readonly ArchipelagoSession session;
    private readonly Dictionary<string, long> cardToCheckId;

    // Shared with CheckNotifier rather than scouted twice.
    private readonly ScoutCache scouts;

    // Undone on disconnect, so AP logos don't stay in a now-vanilla shop.
    private readonly List<SlotEdit> edits = new();

    private readonly List<PendingShop> pending = new();

    // About half a second at 60fps, long enough for a shop's visuals to finish spawning.
    private const int MaxDecorateAttempts = 30;

    // The item is already spelled out on the panel above the slot, so the prompt stays short.
    private const string CardName = "AP Tarot";

    // Shown until the scout lands. It doubles as the loading state, so it reads like flavor
    // rather than an error.
    private const string PendingTitle = "The Multiworld's Binding";
    private const string PendingLore = "Weakness begs exploitation.";

    internal ShopIconService(
        ArchipelagoSession session, Dictionary<string, long> cardToCheckId, ScoutCache scouts)
    {
        this.session = session;
        this.cardToCheckId = cardToCheckId ?? new Dictionary<string, long>();
        this.scouts = scouts;
    }

    public void Register()
    {
        ShopSlotDisplayPatch.OnShopInitialized += HandleShopInitialized;
        ShopSlotDisplayPatch.OnLabelBuilt += HandleLabelBuilt;
        ShopSlotDisplayPatch.OnTarotDisplayBuilt += HandleTarotDisplayBuilt;
        ShopSlotDisplayPatch.SlotIsSpent = SlotIsSpent;

        foreach (var manager in UnityEngine.Object.FindObjectsOfType<shopKeeperManager>())
        {
            Enqueue(manager);
        }

        Log.LogInfo($"[AP] Shop slot icons active: {cardToCheckId.Count} slot(s) mapped.");
    }

    public void Unregister()
    {
        ShopSlotDisplayPatch.OnShopInitialized -= HandleShopInitialized;
        ShopSlotDisplayPatch.OnLabelBuilt -= HandleLabelBuilt;
        ShopSlotDisplayPatch.OnTarotDisplayBuilt -= HandleTarotDisplayBuilt;
        ShopSlotDisplayPatch.SlotIsSpent = null;

        pending.Clear();
        RestoreSwappedSprites();
    }

    internal void Tick()
    {
        if (pending.Count == 0)
        {
            return;
        }

        for (var i = pending.Count - 1; i >= 0; i--)
        {
            var entry = pending[i];
            entry.Attempts++;

            if (entry.Manager == null || Decorate(entry.Manager))
            {
                pending.RemoveAt(i);
                continue;
            }

            if (entry.Attempts < MaxDecorateAttempts)
            {
                continue;
            }

            Log.LogWarning($"[AP] Gave up marking shop '{entry.Manager.name}' after "
                + $"{entry.Attempts} frames. Please attach this log to a bug report.");
            pending.RemoveAt(i);
        }
    }

    private void Enqueue(shopKeeperManager manager)
    {
        if (manager == null || manager.itemSlots == null)
        {
            return;
        }

        if (pending.Any(p => p.Manager == manager))
        {
            return;
        }

        pending.Add(new PendingShop { Manager = manager });
    }

    private void HandleShopInitialized(shopKeeperManager manager)
    {
        Enqueue(manager);
    }

    // Returns true once there's nothing left to do, which takes the shop off the retry queue.
    private bool Decorate(shopKeeperManager manager)
    {
        if (manager == null || manager.itemSlots == null)
        {
            return true;
        }

        var considered = 0;
        var skipped = 0;
        var outstanding = 0;

        foreach (var slot in manager.itemSlots)
        {
            // InitTarotShop hides owned cards' slots rather than removing them.
            if (slot == null || !slot.activeInHierarchy)
            {
                continue;
            }

            var buyItem = slot.GetComponent<Interaction_BuyItem>();
            if (buyItem == null)
            {
                continue;
            }

            considered++;

            if (!TryGetCheckId(buyItem, out var checkId))
            {
                skipped++;
                continue;
            }

            // The slot can still stand after its location is checked, since an AP-granted card
            // unlocks without the shop noticing.
            if (session.Locations.AllLocationsChecked.Contains(checkId))
            {
                skipped++;
                continue;
            }

            if (!ApplyIcon(slot))
            {
                outstanding++;
            }
        }

        if (outstanding > 0)
        {
            return false;
        }

        if (considered > 0)
        {
            Log.LogInfo($"[AP] Shop '{manager.name}' ({manager.Location}): {considered} live "
                + $"slot(s), {skipped} not an open AP check.");
        }

        return true;
    }

    // Returns false if there's nothing to mark yet, and the caller retries for a few frames.
    private bool ApplyIcon(GameObject slot)
    {
        var renderer = FindArtRenderer(slot);
        if (renderer == null)
        {
            return false;
        }

        if (edits.Any(e => e.Renderer == renderer))
        {
            return true;
        }

        var original = renderer.sprite;

        var card = ApAssets.TarotCardSprite(original.bounds);
        if (card == null)
        {
            return true;
        }

        renderer.sprite = card;
        edits.Add(new SlotEdit { Renderer = renderer, Original = original });

        var hiddenFaces = HideSpineArt(slot);

        Log.LogInfo($"[AP] Marked shop slot '{slot.name}': replaced '{original.name}' on "
            + $"'{renderer.gameObject.name}', hid {hiddenFaces} skeleton renderer(s).");
        return true;
    }

    // A Spine skeleton paints the card's face over the sprite, so swapping the sprite alone
    // leaves the vanilla face covering the logo. Buying destroys the slot outright
    // (Interaction_BuyItem.Activate), so nothing turns these back on mid-session.
    private int HideSpineArt(GameObject slot)
    {
        var hidden = 0;

        foreach (var renderer in slot.GetComponentsInChildren<Renderer>(includeInactive: true))
        {
            if (renderer is SpriteRenderer || !renderer.enabled)
            {
                continue;
            }

            renderer.enabled = false;
            edits.Add(new SlotEdit { Hidden = renderer });
            hidden++;
        }

        return hidden;
    }

    // The SpriteRenderer InventoryItemDisplay.SetImage writes to is disabled on tarot slots. Of
    // the enabled ones, the biggest sprite is the item, since shadows, highlights and price pips
    // are smaller. F1 in a shop dumps it.
    private static SpriteRenderer FindArtRenderer(GameObject slot)
    {
        SpriteRenderer best = null;
        var bestArea = 0f;

        foreach (var candidate in slot.GetComponentsInChildren<SpriteRenderer>(includeInactive: false))
        {
            if (!candidate.enabled || candidate.sprite == null)
            {
                continue;
            }

            var size = candidate.sprite.bounds.size;

            // World units, so a scaled-down child with a bigger source sprite isn't picked.
            var scale = candidate.transform.lossyScale;
            var area = Mathf.Abs(size.x * scale.x) * Mathf.Abs(size.y * scale.y);

            if (area <= bestArea)
            {
                continue;
            }

            bestArea = area;
            best = candidate;
        }

        return best;
    }

    private void RestoreSwappedSprites()
    {
        foreach (var entry in edits)
        {
            if (entry.Renderer != null)
            {
                entry.Renderer.sprite = entry.Original;
            }

            if (entry.Hidden != null)
            {
                entry.Hidden.enabled = true;
            }
        }

        edits.Clear();
    }

    // Rebuilt through the game's own format string and cost formatter so it stays localized.
    // The game polls the Label getter, so this stays cheap.
    private void HandleLabelBuilt(Interaction_BuyItem buyItem)
    {
        if (buyItem == null)
        {
            return;
        }

        if (!TryGetCheckId(buyItem, out var checkId))
        {
            return;
        }

        var entry = buyItem.itemForSale;
        var cost = CostFormatter.FormatCost(entry.costType, buyItem.GetCost(), true, false);

        ShopSlotDisplayPatch.ReplaceLabel(
            buyItem, string.Format(ScriptLocalization.UI_ItemSelector_Context.Buy, CardName, cost));
    }

    // The panel normally describes the tarot card. The item takes the name spot, who it's for
    // goes in the flavor line, and the location goes in the body.
    private void HandleTarotDisplayBuilt(UITarotDisplay display, TarotCards.Card card)
    {
        if (!cardToCheckId.TryGetValue(card.ToString(), out var checkId))
        {
            return;
        }

        if (scouts == null || !scouts.TryGet(checkId, out var scouted))
        {
            ShopSlotDisplayPatch.SetTarotDisplayText(
                display, PendingTitle, PendingLore, "Asking the server what this holds...");
            return;
        }

        // These come from other worlds as arbitrary text, so a '<' would be read as a tag.
        var recipient = scouted.ForLocalPlayer
            ? "~ for you ~"
            : $"~ for {ApColors.Tint(scouted.PlayerName, ApColors.InfoHex)} "
                + $"({ApColors.Sanitize(scouted.Game)}) ~";

        ShopSlotDisplayPatch.SetTarotDisplayText(
            display,
            ApColors.Sanitize(scouted.ItemName),
            recipient,
            $"<i>{ApColors.Sanitize(scouts.LocationName(checkId))}</i>");
    }

    // For the TrinketUnlocked override. Null for cards this seed doesn't map, which are left
    // entirely to the game.
    private bool? SlotIsSpent(TarotCards.Card card)
    {
        if (!cardToCheckId.TryGetValue(card.ToString(), out var checkId))
        {
            return null;
        }

        return session.Locations.AllLocationsChecked.Contains(checkId);
    }

    private bool TryGetCheckId(Interaction_BuyItem buyItem, out long checkId)
    {
        checkId = 0;

        // Activate() bails on customItemForSale slots, so they can never send a check. Matches
        // ShopPurchasePatch.
        if (buyItem.customItemForSale)
        {
            return false;
        }

        var entry = buyItem.itemForSale;
        if (entry == null || !entry.TarotCard)
        {
            return false;
        }

        return cardToCheckId.TryGetValue(entry.Card.ToString(), out checkId);
    }

    // Either a sprite we replaced or a renderer we switched off.
    private class SlotEdit
    {
        internal SpriteRenderer Renderer;
        internal Sprite Original;
        internal Renderer Hidden;
    }

    private class PendingShop
    {
        internal shopKeeperManager Manager;
        internal int Attempts;
    }

}
