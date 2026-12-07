using System;
using System.Collections.Generic;
using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb.Services;

// The item to UpgradeSystem.Type mapping arrives in slot data, so reordering upgrades on the Python
// side can't desync the two halves. Each entry is an ordered list: one element is a standalone
// upgrade, several make a progressive chain whose Nth copy grants the Nth tier.
internal class SermonService : IService
{
    private readonly ArchipelagoSession session;
    private readonly Dictionary<string, List<string>> itemToUpgrades;
    private readonly long locationBaseId;
    private readonly int locationCount;

    private readonly ProgressiveGrant progressive = new();

    internal SermonService(
        ArchipelagoSession session,
        Dictionary<string, List<string>> itemToUpgrades,
        long locationBaseId,
        int locationCount)
    {
        this.session = session;
        this.itemToUpgrades = itemToUpgrades ?? new Dictionary<string, List<string>>();
        this.locationBaseId = locationBaseId;
        this.locationCount = locationCount;
    }

    public void Register()
    {
        SermonUpgradePatch.OnSermonUpgradeEarned += HandleSermonUpgradeEarned;
        SermonUpgradePatch.Active = true;
        SermonUpgradePatch.CheckCount = locationCount;
        Log.LogInfo($"[AP] Sermon randomization active: {itemToUpgrades.Count} item(s), "
            + $"{locationCount} location(s) from id {locationBaseId}.");

        SendChecksUpTo(EarnedCount());
    }

    // Only goes up, and keeps counting while disconnected because the game counts them itself.
    private static int EarnedCount() => DataManager.Instance?.Doctrine_PlayerUpgrade_Level ?? 0;

    // A sermon taken offline also hands out a real vanilla upgrade, since the choice screen isn't
    // suppressed after Unregister, and catch-up pays the check on top. The player keeps it free.
    private void SendChecksUpTo(int level)
    {
        if (level < 1)
        {
            return;
        }

        var highest = System.Math.Min(level, locationCount);
        var pending = new List<long>();
        for (var i = 1; i <= highest; i++)
        {
            pending.Add(locationBaseId + (i - 1));
        }

        Log.LogInfo($"[AP] Save records {level} sermon upgrade(s) taken - sending any of the "
            + $"first {highest} check(s) that haven't landed yet.");
        CheckSender.Send(session, pending);
    }

    public void Unregister()
    {
        SermonUpgradePatch.OnSermonUpgradeEarned -= HandleSermonUpgradeEarned;
        SermonUpgradePatch.Active = false;
        SermonUpgradePatch.CheckCount = 0;
        progressive.Clear();
    }

    private void HandleSermonUpgradeEarned(int level)
    {
        if (level < 1 || level > locationCount)
        {
            Log.LogInfo($"[AP] Sermon upgrade #{level} is beyond this seed's "
                + $"{locationCount} sermon location(s) - nothing to send.");
            return;
        }

        var checkId = locationBaseId + (level - 1);
        Log.LogInfo($"[AP] Sermon upgrade #{level}, sending check {checkId}");
        CheckSender.Send(session, checkId);
    }

    internal bool TryApplyItem(string itemName)
    {
        if (itemName == null || !itemToUpgrades.TryGetValue(itemName, out var upgrades))
        {
            return false;
        }

        if (!progressive.TryTake(itemName, upgrades.Count, out var tierIndex))
        {
            return true;
        }

        if (!SlotData.TryParseEnum<UpgradeSystem.Type>(
                upgrades[tierIndex], itemName, out var upgrade))
        {
            return true;
        }

        // Not instant: that starts the game's reveal routine, which replays every pending reveal
        // and would apply each heart upgrade once per item in a batch. UpgradeReveal plays each
        // one once.
        var granted = UpgradeSystem.UnlockAbility(upgrade);
        if (granted)
        {
            UpgradeReveal.Claim(upgrade);
        }

        Log.LogInfo($"[AP] Sermon item '{itemName}' -> {upgrade} "
            + $"(tier {tierIndex + 1}/{upgrades.Count}), UnlockAbility returned {granted}");

        return true;
    }
}
