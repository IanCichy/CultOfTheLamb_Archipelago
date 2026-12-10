using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Reports a Bishop kill when its heart is taken (DcplIdx 3).
// OnHeartTaken fires right after DataManager.BossesCompleted.Add (Interaction_MonsterHeart :195).
// Subscribes per instance. The coroutine that raises it has no clean point to postfix.
[HarmonyPatch(typeof(Interaction_MonsterHeart))]
internal static class InteractionMonsterHeartPatch
{
    internal static event Action<FollowerLocation> OnBossDefeated;

    [HarmonyPatch("Start")]
    [HarmonyPostfix]
    private static void Start_Postfix(Interaction_MonsterHeart __instance)
    {
        try
        {
            __instance.OnHeartTaken += ReportDefeat;
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't hook a boss heart, so that kill won't send its "
                + $"check: {e}");
        }
    }

    private static void ReportDefeat()
    {
        try
        {
            OnBossDefeated?.Invoke(PlayerFarming.Location);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] A boss was defeated but reporting it failed: {e}");
        }
    }
}
