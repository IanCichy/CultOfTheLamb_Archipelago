namespace Archipelago.CultOfTheLamb;

// How far along the win condition is, counted from the save. GoalService and the quest log both
// read it, so they can't disagree about what "defeated" means, and it stays right after a reconnect
// (DcplIdx 3, 3a).
internal static class GoalProgress
{
    // How many of the four base-game Bishops have been killed
    internal static int CountDefeatedBishops()
    {
        var dataManager = DataManager.Instance;
        if (dataManager == null || dataManager.BossesCompleted == null)
        {
            return 0;
        }

        // The region table rather than the check-id map. Counting kills doesn't depend on any id,
        // and this stays correct even before a connection has filled the seed's mappings in.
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

    // Base game Witnesses only, ignoring the "_P2" post game re-fights, so a Purged run kill
    // can't count toward a goal not met in the base run. Reads KilledBosses directly rather
    // than DataManager's BeatenWitnessDungeon1..4, which refresh only at specific points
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

    // DeathCatBeaten is per save and written only by EnemyDeathCatBoss.OnDie, except on New
    // Game+ entry, which force-sets it without a fight (BiomeGenerator.cs:234). Accepted, since
    // NG+ on an Archipelago save is already outside the save policy and this is the only
    // save-backed signal there is
    internal static bool NarinderDefeated() => DataManager.Instance?.DeathCatBeaten ?? false;

    // How many of this goal's encounters are done. Narinder is 0 or 1 of 1
    internal static int CountForGoal(int goal) => goal switch
    {
        Services.GoalService.GoalWitnesses => CountDefeatedWitnesses(),
        Services.GoalService.GoalNarinder => NarinderDefeated() ? 1 : 0,
        Services.GoalService.GoalEarlyNarinder => NarinderDefeated() ? 1 : 0,
        _ => CountDefeatedBishops(),
    };

    // How many this goal needs, or 0 to use the seed's Required Count
    internal static int FixedTargetForGoal(int goal) =>
        Services.GoalService.EndsOnNarinder(goal) ? 1 : 0;
}
