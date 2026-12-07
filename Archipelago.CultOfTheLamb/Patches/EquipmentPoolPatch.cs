using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// The save data is never touched, unlike TarotService. Emptying WeaponPool withholds nothing:
// GetRandomWeaponInPool opens with a ladder that hands over the first weapon you don't own on the
// first floor of every run, so a revoked weapon is force-fed straight back. Leaving the pool alone
// also keeps three count-sensitive checks honest (Interaction_Chest's second podium,
// BiomeGenerator's weapon room, AccessibilitySettings' Force Weapon control).
internal static class EquipmentPoolPatch
{
    // Given the weapon the game chose, the one it's allowed to hand over
    internal static Func<EquipmentType, EquipmentType> SubstituteWeapon;

    internal static Func<EquipmentType, EquipmentType> SubstituteCurse;

    // How many different weapons the seed can offer. Read by PodiumTypeBalancePatch
    internal static Func<int> WeaponOfferCount;

    internal static Func<int> CurseOfferCount;

    // Called when a weapon is equipped, which is what sends its check
    internal static Action<EquipmentType> WeaponEquipped;

    internal static Action<EquipmentType> CurseEquipped;

    // Every weapon podium, chest and choice room in the game. A postfix, because the original
    // carries legendary gating, the Fervour lockout, ForcedStartingWeapon, the Cowboy fleece
    // branch, and the Force Weapon setting.
    [HarmonyPatch(typeof(DataManager), nameof(DataManager.GetRandomWeaponInPool))]
    internal static class WeaponSelection
    {
        [HarmonyPostfix]
        private static void Postfix(ref EquipmentType __result)
        {
            var substitute = SubstituteWeapon;
            if (substitute == null)
            {
                return;
            }

            __result = substitute(__result);
        }
    }

    [HarmonyPatch(typeof(DataManager), nameof(DataManager.GetRandomCurseInPool))]
    internal static class CurseSelection
    {
        [HarmonyPostfix]
        private static void Postfix(ref EquipmentType __result)
        {
            var substitute = SubstituteCurse;
            if (substitute == null)
            {
                return;
            }

            __result = substitute(__result);
        }
    }

    // The one site that indexes WeaponPool directly rather than going through
    // GetRandomWeaponInPool (FoundItemPickUp.cs:118). The sprite has to be reassigned too, since
    // GetWeapon sets it from TypeOfWeapon before returning.
    [HarmonyPatch(typeof(FoundItemPickUp), "GetWeapon")]
    internal static class FoundWeapon
    {
        [HarmonyPostfix]
        private static void Postfix(FoundItemPickUp __instance)
        {
            var substitute = SubstituteWeapon;
            if (substitute == null)
            {
                return;
            }

            var chosen = substitute(__instance.TypeOfWeapon);
            if (chosen == __instance.TypeOfWeapon)
            {
                return;
            }

            __instance.TypeOfWeapon = chosen;
            RefreshSprite(__instance, chosen);
        }
    }

    // The curse-side counterpart (FoundItemPickUp.cs:148).
    [HarmonyPatch(typeof(FoundItemPickUp), "GetCurse")]
    internal static class FoundCurse
    {
        [HarmonyPostfix]
        private static void Postfix(FoundItemPickUp __instance)
        {
            var substitute = SubstituteCurse;
            if (substitute == null)
            {
                return;
            }

            var chosen = substitute(__instance.TypeOfCurse);
            if (chosen == __instance.TypeOfCurse)
            {
                return;
            }

            __instance.TypeOfCurse = chosen;
            RefreshSprite(__instance, chosen);
        }
    }

    // Swallows a missing sprite, since a wrong icon beats an exception inside a pickup's setup
    private static void RefreshSprite(FoundItemPickUp pickup, EquipmentType type)
    {
        try
        {
            var sprite = EquipmentManager.GetEquipmentData(type)?.WorldSprite;
            if (sprite != null && pickup.itemSprite != null)
            {
                pickup.itemSprite.sprite = sprite;
            }
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't set the pickup sprite for {type}: {e.Message}");
        }
    }

    // The funnel every equip route ends at, including FoundItemPickUp. This sends the check, not
    // the four sites that add to WeaponPool: those bypass DataManager.AddWeapon so
    // OnWeaponUnlocked never fires, and on an established save the pool already holds everything.
    [HarmonyPatch(typeof(PlayerWeapon), nameof(PlayerWeapon.SetWeapon))]
    internal static class WeaponEquip
    {
        [HarmonyPostfix]
        private static void Postfix(EquipmentType weaponType)
        {
            WeaponEquipped?.Invoke(weaponType);
        }
    }

    [HarmonyPatch(typeof(PlayerSpells), nameof(PlayerSpells.SetSpell))]
    internal static class CurseEquip
    {
        [HarmonyPostfix]
        private static void Postfix(EquipmentType Spell)
        {
            CurseEquipped?.Invoke(Spell);
        }
    }
}
