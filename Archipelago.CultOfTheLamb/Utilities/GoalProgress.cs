namespace Archipelago.CultOfTheLamb;

// Counted from the save, so GoalService and the quest log can't disagree about what "defeated"
// means, and it stays right after a reconnect (DcplIdx 3, 3a).
internal static class GoalProgress
{
    internal static int CountDefeatedBishops()
    {
        var dataManager = DataManager.Instance;
        if (dataManager == null || dataManager.BossesCompleted == null)
        {
            return 0;
        }

        // The region table rather than the check-id map, so this is right even before a
        // connection has filled in the seed's mappings.
        var count = 0;
        foreach (var bishopLocation in RegionMapping.RegionToDungeonLocation.Values)
        {
            if (dataManager.BossesCompleted.Contains(bishopLocation))
            {
                count++;
            }
        }
        return count;
    }

    // Base-game Witnesses only, ignoring the "_P2" post-game re-fights. Reads KilledBosses because
    // DataManager's BeatenWitnessDungeon1..4 refresh only at specific points.
    internal static int CountDefeatedWitnesses()
    {
        var dataManager = DataManager.Instance;
        if (dataManager == null || dataManager.KilledBosses == null)
        {
            return 0;
        }

        var count = 0;
        foreach (var witnessKey in BossKeyMapping.WitnessKeys)
        {
            if (dataManager.KilledBosses.Contains(witnessKey))
            {
                count++;
            }
        }
        return count;
    }

    // DeathCatBeaten is written only by EnemyDeathCatBoss.OnDie, except New Game+ entry
    // force-sets it (BiomeGenerator.cs:234). Accepted, since NG+ is outside the save policy.
    internal static bool NarinderDefeated() => DataManager.Instance?.DeathCatBeaten ?? false;

    internal static int CountForGoal(int goal) => goal switch
    {
        Services.GoalService.GoalWitnesses => CountDefeatedWitnesses(),
        Services.GoalService.GoalNarinder => NarinderDefeated() ? 1 : 0,
        Services.GoalService.GoalEarlyNarinder => NarinderDefeated() ? 1 : 0,
        _ => CountDefeatedBishops(),
    };

    // Returns 0 when the goal uses the seed's Required Count.
    internal static int FixedTargetForGoal(int goal) =>
        Services.GoalService.EndsOnNarinder(goal) ? 1 : 0;
}
