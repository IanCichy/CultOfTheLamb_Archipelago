using System;
using HarmonyLib;
using Lamb.UI.Assets;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Patches;

// Turns earned Divine Inspiration points into checks, and withholds them when points come from the multiworld.
// Patches the AbilityPoints setter, which every earning path goes through.
// Also caps the Devotion cost and keeps the meter filling while checks remain.
internal static class DivineInspirationPatch
{
    // Fires each time the meter fills, whether or not the point is kept.
    internal static Action PointEarned;

    internal static bool WithholdPoints;

    // True while granting a multiworld point. Those don't pay out a check.
    private static bool granting;

    private static bool loggedTemplePoint;

    internal static int CheckCount;

    private static bool loggedFirstWithhold;

    internal static void ResetWithholdLog()
    {
        loggedFirstWithhold = false;
    }

    // Max Devotion per point from slot data, 0 for the game's own curve.
    internal static int DevotionCap;

    // One point gets through for the Temple. The game can't be played without one.
    // Not gated on the tutorial, Quick Start skips it.
    private static bool TempleNeedsAPoint =>
        UpgradeSystem.AbilityPoints < 1
        && !UpgradeSystem.GetUnlocked(UpgradeSystem.Type.Building_Temple);

    internal static void GrantPoints(int count)
    {
        if (count <= 0)
        {
            return;
        }

        granting = true;
        try
        {
            UpgradeSystem.AbilityPoints += count;
        }
        finally
        {
            granting = false;
        }
    }

    // Decreases always pass, or the player couldn't spend granted points.
    [HarmonyPatch(typeof(UpgradeSystem), nameof(UpgradeSystem.AbilityPoints),
        MethodType.Setter)]
    internal static class AbilityPointSetter
    {
        [HarmonyPrefix]
        private static bool Prefix(int value)
        {
            if (granting)
            {
                return true;
            }

            var current = UpgradeSystem.AbilityPoints;
            if (value <= current)
            {
                return true;
            }

            PointEarned?.Invoke();

            if (!WithholdPoints)
            {
                return true;
            }

            if (TempleNeedsAPoint)
            {
                if (!loggedTemplePoint)
                {
                    loggedTemplePoint = true;
                    Log.LogInfo("[AP] Letting one Divine Inspiration point through to buy the Temple. Withholding resumes after that.");
                }

                return true;
            }

            if (!loggedFirstWithhold)
            {
                loggedFirstWithhold = true;
                Log.LogInfo($"[AP] Withheld a Divine Inspiration ability point ({current} -> "
                    + $"{value} suppressed). Points come from the multiworld this seed; this is "
                    + "logged once per session.");
            }

            return false;
        }
    }

    // Caps the Devotion each point costs.
    // Vanilla climbs to 465, roughly 24,000 Devotion for the whole tree. The early curve is untouched.
    [HarmonyPatch(typeof(DataManager), nameof(DataManager.GetTargetXP))]
    internal static class DevotionCost
    {
        [HarmonyPostfix]
        private static void Postfix(ref int __result)
        {
            if (DevotionCap > 0)
            {
                __result = Mathf.Min(__result, DevotionCap);
            }
        }
    }


    internal static bool ChecksRemain
    {
        get
        {
            var data = DataManager.Instance;
            return CheckCount > 0 && data != null && data.Level < CheckCount;
        }
    }

    // Keeps the meter fillable while checks remain. The multiworld can finish the tree first.
    // Not while a point is held, or the Shrine opens the tree instead of paying out (BuildingShrine :444).
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.HasUnlockAvailable))]
    internal static class KeepMeterFilling
    {
        [HarmonyPostfix]
        private static void Postfix(ref bool __result)
        {
            if (__result || !ChecksRemain || UpgradeSystem.AbilityPoints > 0)
            {
                return;
            }

            __result = true;
        }
    }

    internal static UpgradeTreeConfiguration Tree =>
        GameManager.GetInstance()?.UpgradeTreeConfiguration;
}
