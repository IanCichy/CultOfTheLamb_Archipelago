using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// A Bishop's heart being taken is the real "boss defeated" signal (DcplIdx 3). OnHeartTaken fires
// right after DataManager.BossesCompleted.Add. Subscribing per instance beats patching the
// coroutine that raises it, which has no clean boundary to postfix.
[HarmonyPatch(typeof(Interaction_MonsterHeart))]
internal static class InteractionMonsterHeartPatch
{
    internal static event Action<FollowerLocation> OnBossDefeated;

    [HarmonyPatch("Start")]
    [HarmonyPostfix]
    private static void Start_Postfix(Interaction_MonsterHeart __instance)
    {
        // Caught separately so a failed subscribe costs this heart its check, not the scene.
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
        // Runs in the heart's coroutine after the reward is handed over, so a throw would only
        // stop the heart destroying itself.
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
