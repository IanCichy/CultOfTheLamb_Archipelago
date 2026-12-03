using Archipelago.CultOfTheLamb.Services;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.Models;
using System.Collections.Concurrent;

namespace Archipelago.CultOfTheLamb;

/// <summary>
/// Receives items from the AP server and applies them on the main thread.
/// Unity/game API calls (granting a follower, unlocking a doctrine, etc.) must happen
/// on the main thread, so ArchipelagoPlugin.Update() polls the library's queue via
/// ProcessQueue() rather than reacting to its socket-thread event.
/// </summary>
public partial class ArchipelagoItemLogicController : IService
{
    private readonly ArchipelagoSession session;
    private readonly RegionUnlockService regionUnlockService;
    private readonly SermonService sermonService;
    private readonly TarotService tarotService;
    private readonly EquipmentPoolService weaponPoolService;
    private readonly EquipmentPoolService cursePoolService;
    private readonly DivineInspirationService divineInspirationService;
    private readonly CosmeticCheckService cosmeticCheckService;
    private readonly ConcurrentQueue<PendingItem> pendingItemIds = new();

    internal ArchipelagoItemLogicController(
        ArchipelagoSession session,
        RegionUnlockService regionUnlockService,
        SermonService sermonService,
        TarotService tarotService,
        EquipmentPoolService weaponPoolService,
        EquipmentPoolService cursePoolService,
        DivineInspirationService divineInspirationService,
        CosmeticCheckService cosmeticCheckService)
    {
        this.cosmeticCheckService = cosmeticCheckService;
        this.divineInspirationService = divineInspirationService;
        this.session = session;
        this.regionUnlockService = regionUnlockService;
        this.sermonService = sermonService;
        this.tarotService = tarotService;
        this.weaponPoolService = weaponPoolService;
        this.cursePoolService = cursePoolService;
    }

    public void Register()
    {
        // The server replays every item the slot has ever received as part of login. It is
        // drained here only to log the count. ProcessQueue reads the same queue afterwards, all
        // on the main thread, so the order items arrive in is the order they are applied.
        storeKey = AppliedItemStore.BuildKey(session.RoomState?.Seed, session.ConnectionInfo.Slot);
        appliedCount = AppliedItemStore.Get(storeKey);
        replaysRemaining = appliedCount;

        var backlog = 0;
        while (session.Items.Any())
        {
            pendingItemIds.Enqueue(Capture(session.Items.DequeueItem()));
            backlog++;
        }

        if (backlog > 0)
        {
            var toGrant = backlog - appliedCount;
            Log.LogInfo($"[AP] {backlog} item(s) received on this slot; {appliedCount} already "
                + $"applied to this save, so {(toGrant > 0 ? toGrant : 0)} will be granted. "
                + $"[{storeKey}]");
        }
    }

    public void Unregister()
    {
    }

    // Copies what we need off the library's item object, so nothing later depends on its shape
    //
    // Reads the sender now, while it's still on the packet. By the time the main thread gets to
    // the item there's nothing left to ask.
    //
    // Null when the item came from our own world, so the popup says "Received X" instead of
    // "Received X from yourself". Your own items land on your own locations all the time
    private PendingItem Capture(ItemInfo item)
    {
        var fromSomeoneElse = item.Player != null
            && item.Player.Slot != session.ConnectionInfo.Slot;

        // Kept as the server's flags rather than matched by name. "Dissent Trap" is the only trap
        // today, but more are planned and a hardcoded list would quietly stop being true.
        return new PendingItem(
            item.ItemId, fromSomeoneElse ? item.Player.Alias : null, item.Flags);
    }

    private readonly struct PendingItem
    {
        internal readonly long ItemId;

        // Who found it, or null when it was our own world
        internal readonly string SenderName;

        // Progression, useful, filler or trap
        internal readonly ItemFlags Flags;

        internal PendingItem(long itemId, string senderName, ItemFlags flags)
        {
            ItemId = itemId;
            SenderName = senderName;
            Flags = flags;
        }
    }

    // Call once per frame from the main thread (see ArchipelagoPlugin.Update)
    //
    // Polled rather than subscribed. The ItemReceived event fires on the socket thread, and a live
    // item dequeued there while Register drained the backlog could be queued ahead of an older
    // one. Replays are told apart purely by position, so that swap granted an old item twice and
    // treated the new one as already received.
    public void ProcessQueue()
    {
        while (session.Items.Any())
        {
            pendingItemIds.Enqueue(Capture(session.Items.DequeueItem()));
        }

        while (pendingItemIds.TryDequeue(out var item))
        {
            ApplyItem(item.ItemId, item.SenderName, item.Flags);
        }

        UpgradeReveal.FlushClaimed();
    }

    // Identifies this save+seed+slot in AppliedItemStore
    private string storeKey;

    // How many items have been granted to this save
    private int appliedCount;

    // How many queued items are a replay of ones this save already got.
    //
    // The server resends the full history on connect, and it has to be drained. Granting again
    // would stack anything that isn't idempotent, Inventory.AddItem above all, so reconnecting over
    // and over would hand out free resources
    private int replaysRemaining;

    // Turns a received AP item into an actual game effect.
    //
    // Replayed items are not skipped wholesale. The services that reset on Register (regions,
    // sermons, equipment) need the replay to rebuild their state, and all of them are idempotent.
    // Only the stacking grants are suppressed, meaning filler and Follower Level Up
    private void ApplyItem(long itemId, string senderName, ItemFlags flags)
    {
        var isTrap = flags.HasFlag(ItemFlags.Trap);
        var itemName = session.Items.GetItemName(itemId);

        var isReplay = replaysRemaining > 0;
        if (isReplay)
        {
            replaysRemaining--;
        }

        if (!isReplay)
        {
            Log.LogInfo($"[AP] Received item: {itemName} (id {itemId})"
                + (senderName == null ? string.Empty : $" from {senderName}"));
            appliedCount++;
            AppliedItemStore.Set(storeKey, appliedCount);

            // Sends were announced but receives weren't, so an incoming item was only
            // visible in the AP terminal unless the game happened to show its own banner
            // (resources do, an unlocked upgrade doesn't). Announce every new
            // item. Replays are silent, since the player already saw them.
            //
            // Named sender when there is one, so this reads as the mirror of the sent popup.
            var from = senderName == null
                ? string.Empty
                : $" from {ApColors.Tint(senderName, ApColors.InfoHex)}";

            // The glow and the name both say what kind of item it is. Progression, the most
            // important kind, gets a glow that cycles through every colour.
            var glow = ApColors.ForItem(flags);
            var rainbow = !isTrap && flags.HasFlag(ItemFlags.Advancement);
            var flair = isTrap ? NotificationBase.Flair.Negative : NotificationBase.Flair.Positive;

            // Null or empty for an id the datapackage doesn't carry, which would otherwise
            // show as a bare "Received"
            var shown = string.IsNullOrEmpty(itemName)
                ? "an item"
                : ApColors.Tint(itemName, ApColors.HexForItem(flags));

            // A bundle says what's in it, since its name alone doesn't
            var contents = FillerService.Describe(itemName);
            var detail = contents == null ? string.Empty : "\n" + ApColors.Sanitize(contents);

            ApNotification.Show($"Received {shown}{from}{detail}", flair, glow, rainbow);
        }

        // --- idempotent, always applied (including on replay) ---

        if (regionUnlockService != null && regionUnlockService.TryUnlockByItem(itemName))
        {
            return;
        }

        if (itemId == CultOfTheLambIds.ProgressiveRegionAccessItemId)
        {
            regionUnlockService?.UnlockNextRegion();
            return;
        }

        // Matched by name, not id. The item -> upgrade mapping comes from slot data, which is
        // keyed by name, and that indirection is what keeps the two sides from drifting when
        // upgrades get added or reordered.
        if (sermonService != null && sermonService.TryApplyItem(itemName))
        {
            return;
        }

        // Idempotent too, since granting a card is a set Add, and it has to replay, because
        // TarotService empties the collection on connect and the item history is what rebuilds
        // it.
        if (tarotService != null && tarotService.TryApplyItem(itemName))
        {
            return;
        }

        // Idempotent for the same reason, and it has to replay. The granted set lives only in
        // memory, so the item history is the only thing that rebuilds it on connect.
        if (weaponPoolService != null && weaponPoolService.TryApplyItem(itemName))
        {
            return;
        }

        if (cursePoolService != null && cursePoolService.TryApplyItem(itemName))
        {
            return;
        }

        // Handles its own replay rule rather than sitting on either side of the line. Granting a
        // tech is a set Add and must replay, but granting an ability point is a counter and
        // must not.
        if (divineInspirationService != null
            && divineInspirationService.TryApplyItem(itemName, isReplay))
        {
            return;
        }

        // A set Add like the cards, so it replays. Rebuilding a fresh save needs that.
        if (cosmeticCheckService != null && cosmeticCheckService.TryApplyItem(itemName))
        {
            return;
        }

        // --- non-idempotent, suppressed on replay ---

        if (isReplay)
        {
            Log.LogInfo($"[AP] Already granted to this save, not re-granting: {itemName}");
            return;
        }

        if (FillerService.TryApplyItem(itemName))
        {
            return;
        }

        // Loud rather than silent. An unhandled item is one the player earned and didn't get,
        // and filler is about half of a seed, so a quiet drop here is the most likely way this
        // mod feels broken while looking fine.
        Log.LogWarning($"[AP] No handler for item '{itemName}' (id {itemId}) - nothing granted.");
    }
}
