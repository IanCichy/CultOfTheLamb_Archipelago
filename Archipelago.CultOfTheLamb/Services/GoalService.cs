using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Packets;

namespace Archipelago.CultOfTheLamb.Services;

// Watches for the seed's win condition and reports it to the server. The counting lives in
// GoalProgress, which reads the save, so it's right after a reconnect.
internal class GoalService : IService
{
    // Matches worlds/cult_of_the_lamb/options.py Goal.
    internal const int GoalBishops = 0;
    internal const int GoalWitnesses = 1;
    internal const int GoalNarinder = 2;
    internal const int GoalEarlyNarinder = 3;

    // Whether this goal is won by killing Narinder rather than by a count
    internal static bool EndsOnNarinder(int goal) =>
        goal == GoalNarinder || goal == GoalEarlyNarinder;

    private readonly ArchipelagoSession session;
    private readonly int goal;
    private readonly int requiredCount;
    private bool goalSent;

    internal GoalService(ArchipelagoSession session, int goal, int requiredCount)
    {
        this.session = session;
        this.goal = goal;
        this.requiredCount = requiredCount;
    }

    public void Register()
    {
        InteractionMonsterHeartPatch.OnBossDefeated += HandleBossDefeated;
        DataManagerKilledBossPatch.OnBossKillRecorded += HandleBossKillRecorded;
        EnemyDeathCatBossPatch.OnNarinderDefeated += HandleNarinderDefeated;
        // At 4 the vanilla door already waits for exactly that many, so only lower counts patch it.
        if (goal == GoalEarlyNarinder && requiredCount < RegionMapping.RegionToDungeonLocation.Count)
        {
            GatewayGoalPatch.RequiredBishops = requiredCount;
        }
        // Re-check immediately. The player may already satisfy the goal from a previous
        // session before this connect.
        CheckGoal();
    }

    public void Unregister()
    {
        InteractionMonsterHeartPatch.OnBossDefeated -= HandleBossDefeated;
        DataManagerKilledBossPatch.OnBossKillRecorded -= HandleBossKillRecorded;
        EnemyDeathCatBossPatch.OnNarinderDefeated -= HandleNarinderDefeated;
        GatewayGoalPatch.RequiredBishops = 0;
    }

    private void HandleBossDefeated(FollowerLocation location)
    {
        CheckGoal();
    }

    private void HandleBossKillRecorded(string bossKey)
    {
        CheckGoal();
    }

    // Sends on the event itself rather than reading DeathCatBeaten. That flag is set before our
    // postfix runs, yet in testing it still read false here, and the cause isn't known.
    private void HandleNarinderDefeated()
    {
        if (EndsOnNarinder(goal))
        {
            Log.LogInfo("[AP] Goal progress: Narinder defeated.");
            SendGoalCompleted();
            return;
        }

        CheckGoal();
    }

    // Once a second from ArchipelagoPlugin. A backstop for any goal whose event was missed, and
    // quiet, since the progress line would otherwise fill the log.
    // Not guarded on which save is loaded: SaveAndLoad.Loaded is never set back to false, so a
    // guard latches onto a stale slot and silently disables the backstop.
    internal void Tick()
    {
        CheckGoal(log: false);
    }

    // For debug keys that write save state directly, which raises none of the events above
    internal void Recheck()
    {
        CheckGoal();
    }

    // This seed's goal, so a debug key can refuse to run on the wrong one
    internal int Goal => goal;

    private void CheckGoal(bool log = true)
    {
        if (goalSent)
        {
            return;
        }

        var defeated = GoalProgress.CountForGoal(goal);

        // Narinder is a single encounter, so he has his own target and the seed's Required
        // Count doesn't apply.
        var fixedTarget = GoalProgress.FixedTargetForGoal(goal);
        var target = fixedTarget > 0 ? fixedTarget : requiredCount;

        if (log)
        {
            Log.LogInfo(ProgressLine(defeated, target));
        }

        if (defeated >= target)
        {
            SendGoalCompleted();
        }
    }

    // Where the goal stands, for the log. Narinder goals report him by state, since he is one
    // encounter, and Early Narinder also says how close the Gateway is
    private string ProgressLine(int defeated, int target)
    {
        if (EndsOnNarinder(goal))
        {
            var narinder = defeated > 0 ? "defeated" : "not yet defeated";
            if (goal == GoalEarlyNarinder)
            {
                return $"[AP] Goal progress: Narinder {narinder}, "
                    + $"{GoalProgress.CountDefeatedBishops()}/{requiredCount} Bishops for the Gateway.";
            }

            return $"[AP] Goal progress: Narinder {narinder}.";
        }

        var bosses = goal == GoalWitnesses ? "Witnesses" : "Bishops";
        return $"[AP] Goal progress: {defeated}/{target} {bosses} defeated.";
    }

    private void SendGoalCompleted()
    {
        if (goalSent)
        {
            return;
        }

        goalSent = true;
        session.Socket.SendPacketAsync(new StatusUpdatePacket
        {
            Status = ArchipelagoClientState.ClientGoal,
        });
        Log.LogInfo("[AP] Goal complete - victory reported to the Archipelago server!");
    }
}
