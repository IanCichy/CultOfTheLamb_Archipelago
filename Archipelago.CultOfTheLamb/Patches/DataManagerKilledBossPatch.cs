using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Reports each new boss kill AddKilledBoss records
// Covers minibosses, Witnesses and "_P2" variants (DcplIdx 3a)
// Bishops are in BossesCompleted instead (InteractionMonsterHeartPatch)
[HarmonyPatch(typeof(DataManager))]
internal static class DataManagerKilledBossPatch
{
    // Fires with the internal boss key (e.g. "Boss Beholder 1_P2"), only for a new kill
    internal static event Action<string> OnBossKillRecorded;

    // AddKilledBoss runs on every re-kill. The prefix records whether this one is new
    [HarmonyPatch(nameof(DataManager.AddKilledBoss))]
    [HarmonyPrefix]
    private static void AddKilledBoss_Prefix(DataManager __instance, string BossSkin, out bool __state)
    {
        __state = false;
        try
        {
            __state = __instance?.KilledBosses != null && !__instance.KilledBosses.Contains(BossSkin);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't tell whether \"{BossSkin}\" was a first kill, so no "
                + $"check will be sent for it: {e}");
        }
    }

    [HarmonyPatch(nameof(DataManager.AddKilledBoss))]
    [HarmonyPostfix]
    private static void AddKilledBoss_Postfix(string BossSkin, bool __state)
    {
        if (!__state)
        {
            return;
        }

        Log.LogInfo($"[AP] Boss kill recorded: \"{BossSkin}\"");

        try
        {
            OnBossKillRecorded?.Invoke(BossSkin);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't report the kill of \"{BossSkin}\": {e}");
        }
    }
}
