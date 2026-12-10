namespace Archipelago.CultOfTheLamb;

// Counts goal progress from the save (DcplIdx 3, 3a).
// Shared by GoalService, the quest log and the Gateway patch.
internal static class GoalProgress
{
    internal static int CountDefeatedBishops()
    {
        var dataManager = DataManager.Instance;
        if (dataManager == null || dataManager.BossesCompleted == null)
        {
            return 0;
        }

        // Uses the region table, not the check-id map. It works before a connect.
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

    // Base-game Witnesses only, not the "_P2" post-game re-fights.
    // Reads KilledBosses. BeatenWitnessDungeon1..4 only refresh at set points (DataManager :740).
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

    // Set by EnemyDeathCatBoss.OnDie (:1140), and also by New Game+ entry (BiomeGenerator :236).
    // NG+ is outside the save policy.
    internal static bool NarinderDefeated() => DataManager.Instance?.DeathCatBeaten ?? false;

    internal static int CountForGoal(int goal) => goal switch
    {
        Services.GoalService.GoalWitnesses => CountDefeatedWitnesses(),
        Services.GoalService.GoalNarinder => NarinderDefeated() ? 1 : 0,
        Services.GoalService.GoalEarlyNarinder => NarinderDefeated() ? 1 : 0,
        _ => CountDefeatedBishops(),
    };

    // 0 when the goal uses the seed's Required Count
    internal static int FixedTargetForGoal(int goal) =>
        Services.GoalService.EndsOnNarinder(goal) ? 1 : 0;
}
