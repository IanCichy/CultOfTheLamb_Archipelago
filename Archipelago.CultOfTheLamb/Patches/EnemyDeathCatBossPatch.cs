using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// OnDie sets DeathCatBeaten unconditionally (EnemyDeathCatBoss.cs:1140), and the kill-or-spare
// choice comes later (DeathCatController.cs:1026-1034), so every defeat fires this. DeathCatClone
// is a sibling class, not a subclass, so the fakes never reach it.
[HarmonyPatch(typeof(EnemyDeathCatBoss), nameof(EnemyDeathCatBoss.OnDie))]
internal static class EnemyDeathCatBossPatch
{
    internal static event Action OnNarinderDefeated;

    private static void Postfix()
    {
        // OnDie has already started the death sequence, so a throw would strand the fight.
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
