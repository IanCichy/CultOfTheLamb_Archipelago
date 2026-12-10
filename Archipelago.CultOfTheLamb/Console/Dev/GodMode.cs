using HarmonyLib;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Console;

// Developer god mode: no damage taken, 5x damage dealt.
// Uses the game's own Health.GodMode field, which never reaches the save.
internal static class GodMode
{
    private const float DamageMultiplier = 5f;

    private static bool active;

    internal static void Toggle()
    {
        active = !active;
        Apply();

        Log.LogInfo($"[AP] Debug: god mode {(active ? "ON" : "OFF")}. No damage taken, "
            + $"{DamageMultiplier}x damage dealt.");

        ApNotification.Show(
            active
                ? $"Archipelago: god mode ON ({DamageMultiplier}x damage)"
                : "Archipelago: god mode OFF",
            active ? NotificationBase.Flair.Positive : NotificationBase.Flair.None);
    }

    // Every frame from ArchipelagoPlugin.Update.
    // The player's Health is rebuilt on entering a crusade and returning to base.
    internal static void Tick()
    {
        if (active)
        {
            Apply();
        }
    }

    private static void Apply()
    {
        var player = PlayerFarming.Instance;
        if (player == null || player.health == null)
        {
            return;
        }

        player.health.GodMode = active ? Health.CheatMode.God : Health.CheatMode.None;
    }

    [HarmonyPatch(typeof(Health), nameof(Health.DealDamage))]
    internal static class OutgoingDamage
    {
        [HarmonyPrefix]
        private static void Prefix(Health __instance, ref float Damage, GameObject Attacker)
        {
            if (!active || Damage <= 0f || Attacker == null || __instance.isPlayer)
            {
                return;
            }

            if (DealtByPlayer(Attacker))
            {
                Damage *= DamageMultiplier;
            }
        }

        // Spells and projectiles name themselves as the attacker.
        // Resolves the owner the way Health.DealDamage does (:619-626).
        private static bool DealtByPlayer(GameObject attacker)
        {
            if (attacker.GetComponent<PlayerFarming>() != null)
            {
                return true;
            }

            var owner = Health.GetSpellOwner(attacker);
            return owner != null && owner.GetComponent<PlayerFarming>() != null;
        }
    }
}
