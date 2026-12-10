using System.Collections.Generic;
using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb.Services;

// Sends boss checks. The game tracks the two boss kinds separately (DcplIdx 3 and 3a).
// Bishops: InteractionMonsterHeartPatch.OnBossDefeated, by FollowerLocation.
// Minibosses and Witnesses: DataManagerKilledBossPatch.OnBossKillRecorded, by boss-name string.
// Register also sends kills already in the save, for bosses killed while disconnected.
internal class LocationCheckService : IService
{
    private readonly ArchipelagoSession session;

    internal LocationCheckService(ArchipelagoSession session)
    {
        this.session = session;
    }

    public void Register()
    {
        InteractionMonsterHeartPatch.OnBossDefeated += HandleBossDefeated;
        DataManagerKilledBossPatch.OnBossKillRecorded += HandleBossKillRecorded;

        SendChecksForRecordedKills();
    }

    // GoalProgress reads the same two save fields for the goal.
    // Without this the server can record a met goal for checks that were never sent.
    private void SendChecksForRecordedKills()
    {
        var data = DataManager.Instance;
        if (data == null)
        {
            return;
        }

        var pending = new List<long>();

        if (data.BossesCompleted != null)
        {
            foreach (var location in data.BossesCompleted)
            {
                if (RegionMapping.BishopLocationToCheckId.TryGetValue(location, out var checkId))
                {
                    pending.Add(checkId);
                }
            }
        }

        if (data.KilledBosses != null)
        {
            foreach (var bossKey in data.KilledBosses)
            {
                if (bossKey == null || BossKeyMapping.IsPostGameVariant(bossKey))
                {
                    continue;
                }

                if (BossKeyMapping.BossKeyToCheckId.TryGetValue(bossKey, out var checkId))
                {
                    pending.Add(checkId);
                }
            }
        }

        if (pending.Count == 0)
        {
            return;
        }

        Log.LogInfo($"[AP] {pending.Count} boss kill(s) already recorded in the save - "
            + "sending any whose check hasn't landed yet.");
        CheckSender.Send(session, pending);
    }

    public void Unregister()
    {
        InteractionMonsterHeartPatch.OnBossDefeated -= HandleBossDefeated;
        DataManagerKilledBossPatch.OnBossKillRecorded -= HandleBossKillRecorded;
    }

    private void HandleBossDefeated(FollowerLocation location)
    {
        if (!RegionMapping.BishopLocationToCheckId.TryGetValue(location, out var checkId))
        {
            // Not one of the 4 base Bishops: Woolhaven's Wolf, Yngya, or anything without a check
            return;
        }

        Log.LogInfo($"[AP] Bishop defeated at {location}, sending check {checkId}");
        CheckSender.Send(session, checkId);
    }

    private void HandleBossKillRecorded(string bossKey)
    {
        if (BossKeyMapping.IsPostGameVariant(bossKey))
        {
            // Post-game Purged fights re-record the boss with a _P2 suffix, unknown to locations.py
            Log.LogInfo($"[AP] Post-game variant \"{bossKey}\" has no AP location yet - skipping.");
            return;
        }

        if (!BossKeyMapping.BossKeyToCheckId.TryGetValue(bossKey, out var checkId))
        {
            // Woolhaven minibosses in Dungeon5 and Dungeon6, Beholder 5 and 6, and the Warrior Trio
            // go through AddKilledBoss too, but have no location.
            Log.LogInfo($"[AP] No AP location mapped for boss \"{bossKey}\" - skipping.");
            return;
        }

        Log.LogInfo($"[AP] Boss \"{bossKey}\" defeated, sending check {checkId}");
        CheckSender.Send(session, checkId);
    }
}
