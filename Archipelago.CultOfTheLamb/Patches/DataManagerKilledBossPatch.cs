using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// AddKilledBoss is the only writer to KilledBosses, so this covers every miniboss, Witness and
// "_P2" variant (DcplIdx 3a). Bishops live in BossesCompleted instead (InteractionMonsterHeartPatch),
// and every caller already skips Endless mode.
[HarmonyPatch(typeof(DataManager))]
internal static class DataManagerKilledBossPatch
{
    // Fires with the internal boss key (e.g. "Boss Beholder 1_P2"), only for a new kill
    internal static event Action<string> OnBossKillRecorded;

    // AddKilledBoss is called on every re-kill but dedups internally, so the prefix records
    // whether this kill is new.
    [HarmonyPatch(nameof(DataManager.AddKilledBoss))]
    [HarmonyPrefix]
    private static void AddKilledBoss_Prefix(DataManager __instance, string BossSkin, out bool __state)
    {
        // Never throws, since that would stop the game recording the kill at all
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

        // This runs inside the boss death, so a failed send must not leave the fight unresolved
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
