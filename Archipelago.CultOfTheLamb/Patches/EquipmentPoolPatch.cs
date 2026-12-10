using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Swaps each weapon and curse the game offers for one the seed allows, and reports equips.
// WeaponPool is left alone. On a run's first floor GetRandomWeaponInPool (DataManager :2763)
// hands back the next missing weapon in a fixed order, some gated on Bishops beaten.
// Interaction_Chest, BiomeGenerator and the Force Weapon setting also count the pool.
internal static class EquipmentPoolPatch
{
    // Given the weapon the game chose, returns the one it's allowed to hand over
    internal static Func<EquipmentType, EquipmentType> SubstituteWeapon;

    internal static Func<EquipmentType, EquipmentType> SubstituteCurse;

    // How many different weapons the seed can offer. Read by PodiumTypeBalancePatch
    internal static Func<int> WeaponOfferCount;

    internal static Func<int> CurseOfferCount;

    // Called when a weapon is equipped. Equipping sends its check.
    internal static Action<EquipmentType> WeaponEquipped;

    internal static Action<EquipmentType> CurseEquipped;

    // Every weapon podium, chest and choice room in the game.
    // A postfix: the original handles legendary gating, the Fervour lockout,
    // ForcedStartingWeapon, the Cowboy fleece and the Force Weapon setting.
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

    // The one site that indexes WeaponPool directly (FoundItemPickUp :118).
    // Reassigns the sprite too. GetWeapon sets it before returning.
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

    // The curse version (FoundItemPickUp :148).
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

    // Every equip route ends here, including FoundItemPickUp.
    // The code that adds to WeaponPool skips DataManager.AddWeapon. OnWeaponUnlocked doesn't fire.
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
