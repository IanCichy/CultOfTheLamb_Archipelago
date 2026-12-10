namespace Archipelago.CultOfTheLamb;

// Decides whether connecting the loaded save to a seed deserves a warning first.
internal static class SaveOwnership
{
    // Past this many crusades, a save with no Archipelago history was likely played without it.
    // dungeonRun starts at -1 (DataManager :4508), counts up each run (:686), and Quick Start sets 1 (:448).
    private const int PlayedDungeonRuns = 2;

    // Null when the save is fine to connect. key is this session's AppliedItemStore key.
    internal static string Warning(string key)
    {
        var history = AppliedItemStore.KeysFor(SaveSlot.Current);

        if (history.Count > 0)
        {
            return history.Contains(key)
                ? null
                : "This save was played on a different Archipelago seed or slot. Connecting to it "
                    + "risks breaking this seed's run. Make sure you want to do this.";
        }

        var data = DataManager.Instance;
        var bishops = data.BossesCompleted?.Count ?? 0;

        if (bishops == 0 && data.dungeonRun <= PlayedDungeonRuns)
        {
            return null;
        }

        return "This save has never used Archipelago and has already been played "
            + $"({data.dungeonRun} crusades, {bishops} Bishop(s) beaten). Archipelago is meant "
            + "for a new save, and connecting adds every item from this seed to it.";
    }
}
