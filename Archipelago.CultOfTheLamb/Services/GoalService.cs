using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Packets;

namespace Archipelago.CultOfTheLamb.Services;

// Checks the seed's goal and reports the win to the server
// GoalProgress counts from the save.
internal class GoalService : IService
{
    // Matches worlds/cult_of_the_lamb/options.py Goal.
    internal const int GoalBishops = 0;
    internal const int GoalWitnesses = 1;
    internal const int GoalNarinder = 2;
    internal const int GoalEarlyNarinder = 3;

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

        // Only patched below 4. The vanilla door already waits for 4.
        if (goal == GoalEarlyNarinder && requiredCount < RegionMapping.RegionToDungeonLocation.Count)
        {
            GatewayGoalPatch.RequiredBishops = requiredCount;
        }

        // The goal may already be met from a previous session.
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

    // Sends on the event rather than reading DeathCatBeaten, which is set before our postfix runs
    // yet reads false here for an unknown reason.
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

    // A backstop for any goal whose event was missed. Not guarded on which save is loaded:
    // SaveAndLoad.Loaded never resets to false. A guard on it would latch onto a stale slot.
    internal void Tick()
    {
        CheckGoal(log: false);
    }

    internal void Recheck()
    {
        CheckGoal();
    }

    internal int Goal => goal;

    private void CheckGoal(bool log = true)
    {
        if (goalSent)
        {
            return;
        }

        var defeated = GoalProgress.CountForGoal(goal);

        // Narinder is one fight. Required Count doesn't apply.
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
