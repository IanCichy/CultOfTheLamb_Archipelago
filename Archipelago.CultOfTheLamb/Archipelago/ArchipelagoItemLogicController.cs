using Archipelago.CultOfTheLamb.Services;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.Models;
using System.Collections.Concurrent;

namespace Archipelago.CultOfTheLamb;

// Applies received items to the save in arrival order.
// ArchipelagoPlugin.Update calls ProcessQueue on the main thread.
public partial class ArchipelagoItemLogicController : IService
{
    private readonly ArchipelagoSession session;
    private readonly RegionUnlockService regionUnlockService;
    private readonly SermonService sermonService;
    private readonly TarotService tarotService;
    private readonly HubDiscoveryService hubDiscoveryService;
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
        HubDiscoveryService hubDiscoveryService,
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
        this.hubDiscoveryService = hubDiscoveryService;
        this.weaponPoolService = weaponPoolService;
        this.cursePoolService = cursePoolService;
    }

    public void Register()
    {
        // The server sends the slot's full item history on login.
        // Drained here to log the count. ProcessQueue applies it.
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

    // Reads the sender now, while it's still on the packet.
    // Our own items get a null sender: the popup never says "from yourself".
    // Traps are kept as server flags, not names.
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

    // Polled, not subscribed. ItemReceived fires on the socket thread and could jump the backlog.
    // Replays are told apart only by position.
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

    // This seed and slot's key in AppliedItemStore
    private string storeKey;

    // Items this save has already applied
    private int appliedCount;

    // Queued items that replay ones this save already got.
    // Granting them again would stack grants like Inventory.AddItem on every reconnect.
    private int replaysRemaining;

    // Every item this save applied before has come back from the server
    internal bool ReplayDone => replaysRemaining == 0;

    // Replays still reach the services that rebuild from them (regions, sermons, equipment).
    // Only stacking grants like filler are skipped.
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

            // Every new item gets a notification. The game's own banner covers only some.
            // Replays stay silent.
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

        // Matched by name, the same key as the slot-data upgrade mapping
        if (sermonService != null && sermonService.TryApplyItem(itemName))
        {
            return;
        }

        // TarotService deals the starting hand on connect. The replay adds back what was sent.
        if (tarotService != null && tarotService.TryApplyItem(itemName))
        {
            return;
        }

        // The granted set lives only in memory. The replay rebuilds it.
        if (weaponPoolService != null && weaponPoolService.TryApplyItem(itemName))
        {
            return;
        }

        if (cursePoolService != null && cursePoolService.TryApplyItem(itemName))
        {
            return;
        }

        // Handles its own replay rule: a tech grant replays, an ability point (a counter) doesn't.
        if (divineInspirationService != null
            && divineInspirationService.TryApplyItem(itemName, isReplay))
        {
            return;
        }

        if (cosmeticCheckService != null && cosmeticCheckService.TryApplyItem(itemName))
        {
            return;
        }

        if (hubDiscoveryService != null && hubDiscoveryService.TryApplyItem(itemName))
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

        Log.LogWarning($"[AP] No handler for item '{itemName}' (id {itemId}) - nothing granted.");
    }
}
