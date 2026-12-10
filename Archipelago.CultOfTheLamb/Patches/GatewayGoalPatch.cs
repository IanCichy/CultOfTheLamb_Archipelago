using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Opens the Gateway early on an early_narinder seed.
// The door opens at DoorRoomChainProgress 5 and steps from 4 to 5 itself (BaseChainDoor :117, :151, :178).
// Raising it to 4 plays the final chain break without marking the skipped Bishops beaten.
[HarmonyPatch(typeof(BaseChainDoor), "OnEnable")]
internal static class GatewayGoalPatch
{
    // Bishops needed, from GoalService. 0 when the goal doesn't use it or when disconnected.
    internal static int RequiredBishops { get; set; }

    private const int FinalChainStep = 4;

    private static void Prefix()
    {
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
