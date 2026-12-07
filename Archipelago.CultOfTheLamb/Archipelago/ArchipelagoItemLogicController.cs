using Archipelago.CultOfTheLamb.Services;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.Models;
using System.Collections.Concurrent;

namespace Archipelago.CultOfTheLamb;

// Game API calls must happen on the main thread, so ArchipelagoPlugin.Update() polls the
// library's item queue via ProcessQueue() rather than reacting to its socket-thread event.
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
        // The server replays the slot's full item history on login. It is drained here only to
        // log the count; ProcessQueue applies the same queue in arrival order.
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

    // Reads the sender now, while it's still on the packet. Our own world's items get a null
    // sender so the popup doesn't say "from yourself". Traps are kept as server flags, not names,
    // so new trap items need no list here.
    private PendingItem Capture(ItemInfo item)
    {
        var fromSomeoneElse = item.Player != null
            && item.Player.Slot != session.ConnectionInfo.Slot;

        return new PendingItem(
            item.ItemId, fromSomeoneElse ? item.Player.Alias : null, item.Flags);
    }

    private readonly struct PendingItem
    {
        internal readonly long ItemId;

        internal readonly string SenderName;

        internal readonly ItemFlags Flags;

        internal PendingItem(long itemId, string senderName, ItemFlags flags)
        {
            ItemId = itemId;
            SenderName = senderName;
            Flags = flags;
        }
    }

    // Polled rather than subscribed. ItemReceived fires on the socket thread and could queue a
    // live item ahead of an older backlog item, and replays are told apart purely by position.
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

    private string storeKey;

    private int appliedCount;

    // Queued items that replay ones this save already got. Granting them again would stack
    // non-idempotent grants like Inventory.AddItem on every reconnect.
    private int replaysRemaining;

    // Replays are not skipped wholesale: the services that reset on Register (regions, sermons,
    // equipment) rebuild from them idempotently. Only stacking grants like filler are suppressed.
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

            // The game shows its own banner only for some items, so every new item is
            // announced here. Replays stay silent since the player already saw them.
            var from = senderName == null
                ? string.Empty
                : $" from {ApColors.Tint(senderName, ApColors.InfoHex)}";

            var glow = ApColors.ForItem(flags);
            var rainbow = !isTrap && flags.HasFlag(ItemFlags.Advancement);
            var flair = isTrap ? NotificationBase.Flair.Negative : NotificationBase.Flair.Positive;

            // Empty for an id the datapackage doesn't carry
            var shown = string.IsNullOrEmpty(itemName)
                ? "an item"
                : ApColors.Tint(itemName, ApColors.HexForItem(flags));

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

        // Matched by name because the slot-data upgrade mapping is keyed by name, which keeps the
        // two sides from drifting when upgrades are added or reordered.
        if (sermonService != null && sermonService.TryApplyItem(itemName))
        {
            return;
        }

        // TarotService empties the collection on connect, so the replay is what rebuilds it.
        if (tarotService != null && tarotService.TryApplyItem(itemName))
        {
            return;
        }

        // The granted set lives only in memory, so the replay is what rebuilds it.
        if (weaponPoolService != null && weaponPoolService.TryApplyItem(itemName))
        {
            return;
        }

        if (cursePoolService != null && cursePoolService.TryApplyItem(itemName))
        {
            return;
        }

        // Handles its own replay rule: a tech grant must replay, an ability point (a counter)
        // must not.
        if (divineInspirationService != null
            && divineInspirationService.TryApplyItem(itemName, isReplay))
        {
            return;
        }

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

        // Warns because an unhandled item is one the player earned and never got.
        Log.LogWarning($"[AP] No handler for item '{itemName}' (id {itemId}) - nothing granted.");
    }
}
