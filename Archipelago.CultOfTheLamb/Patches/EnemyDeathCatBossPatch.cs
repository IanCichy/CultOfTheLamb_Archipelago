using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Reports Narinder's defeat.
// OnDie sets DeathCatBeaten (EnemyDeathCatBoss :1140).
// Fires on every defeat. The kill-or-spare choice comes later (DeathCatController :1026).
// The fake Narinders are DeathCatClone, a separate class, so we don't need to filter them out.
[HarmonyPatch(typeof(EnemyDeathCatBoss), nameof(EnemyDeathCatBoss.OnDie))]
internal static class EnemyDeathCatBossPatch
{
    internal static event Action OnNarinderDefeated;

    private static void Postfix()
    {
        try
        {
            OnNarinderDefeated?.Invoke();
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Narinder was defeated but reporting it failed: {e}");
        }
    }
}
