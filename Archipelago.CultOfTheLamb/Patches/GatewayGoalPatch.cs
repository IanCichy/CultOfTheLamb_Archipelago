using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Opens the Gateway early on an early_narinder seed. The door opens at DoorRoomChainProgress
// 5 and steps from 4 to 5 by itself (BaseChainDoor.cs:117, :151, :178), so raising it to 4 plays
// the vanilla final chain break without recording the skipped Bishops as beaten.
[HarmonyPatch(typeof(BaseChainDoor), "OnEnable")]
internal static class GatewayGoalPatch
{
    // How many real Bishop kills open the Gateway, or 0 when this seed's goal doesn't use it.
    // GoalService owns the writes, so a disconnected session leaves the door vanilla.
    internal static int RequiredBishops { get; set; }

    // The progress value from which the door finishes the last break by itself.
    private const int FinalChainStep = 4;

    private static void Prefix()
    {
        // A throw here would escape the door's OnEnable and leave it without its player watcher.
        try
        {
            RaiseChainProgress();
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't open the Gateway for the Bishops goal, so the door keeps its vanilla four-Bishop requirement: {e}");
        }
    }

    private static void RaiseChainProgress()
    {
        var dataManager = DataManager.Instance;
        if (RequiredBishops <= 0 || dataManager?.BossesCompleted == null)
        {
            return;
        }

        if (dataManager.DoorRoomChainProgress >= FinalChainStep)
        {
            return;
        }

        var killed = GoalProgress.CountDefeatedBishops();
        if (killed < RequiredBishops)
        {
            return;
        }

        Log.LogInfo($"[AP] {killed}/{RequiredBishops} Bishops defeated - opening the Gateway (chain progress {dataManager.DoorRoomChainProgress} -> {FinalChainStep}).");
        dataManager.DoorRoomChainProgress = FinalChainStep;
    }
}
