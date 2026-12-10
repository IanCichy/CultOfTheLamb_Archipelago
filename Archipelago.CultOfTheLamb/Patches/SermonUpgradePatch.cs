using System;
using System.Collections;
using HarmonyLib;
using Lamb.UI.Assets;

namespace Archipelago.CultOfTheLamb.Patches;

// Turns each sermon upgrade into a check instead of the choice screen.
// Replaces PlayerUpgrade, the whole reward step.
// Every caller resets xp around the call (SermonController :97, :175, :370). Skipping it can't hang the sermon.
[HarmonyPatch(typeof(SermonController))]
internal static class SermonUpgradePatch
{
    // XP cap per sermon upgrade, in tenths like the game's bar. 0 leaves the curve alone.
    internal static int XpCapTenths;

    // PlayerUpgradeTargetXP climbs 0.3, 0.4, 1.1 up to 10.0 over 14 entries, then clamps.
    // Uncapped, the last 24 of 38 upgrades sit at 10: about 298 XP.
    // That's roughly 150 daily sermons at 20 Followers.
    // Only PlayerUpgrade. The other sermon categories share this method.
    [HarmonyPatch(typeof(DoctrineUpgradeSystem),
        nameof(DoctrineUpgradeSystem.GetXPTargetBySermon))]
    internal static class SermonXpTarget
    {
        [HarmonyPostfix]
        private static void Postfix(SermonCategory sermonCategory, ref float __result)
        {
            if (XpCapTenths <= 0 || sermonCategory != SermonCategory.PlayerUpgrade)
            {
                return;
            }

            __result = UnityEngine.Mathf.Min(__result, XpCapTenths / 10f);
        }
    }

    internal static bool Active { get; set; }

    internal static int CheckCount { get; set; }

    internal static event Action<int> OnSermonUpgradeEarned;

    [HarmonyPatch(nameof(SermonController.PlayerUpgrade))]
    [HarmonyPrefix]
    private static bool PlayerUpgrade_Prefix(ref IEnumerator __result)
    {
        try
        {
            if (!Active)
            {
                return true;
            }

            __result = SkipUpgradeChoice();
            return false;
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't suppress the sermon upgrade choice, so the vanilla "
                + $"screen runs: {e}");
            return true;
        }
    }

    private static IEnumerator SkipUpgradeChoice()
    {
        try
        {
            RecordUpgrade();
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Sermon upgrade earned but recording it failed, so no check "
                + $"was sent: {e}");
        }

        yield break;
    }

    private static void RecordUpgrade()
    {
        var dataManager = DataManager.Instance;
        if (dataManager == null)
        {
            Log.LogWarning("[AP] Sermon upgrade earned but DataManager is null - check not sent.");
            return;
        }

        // Same as SermonController (:449).
        // XP targets are indexed by this level, and it's the saved location index.
        dataManager.Doctrine_PlayerUpgrade_Level++;
        var level = dataManager.Doctrine_PlayerUpgrade_Level;

        Log.LogInfo($"[AP] Sermon upgrade #{level} earned (choice screen suppressed).");
        OnSermonUpgradeEarned?.Invoke(level);
    }
}

// Keeps the sermon tree reading as open while sermon checks remain.
// The game stops paying sermon XP once the tree has nothing left (SermonController :56).
[HarmonyPatch(typeof(UpgradeTreeConfiguration), nameof(UpgradeTreeConfiguration.HasUnlockAvailable))]
internal static class KeepSermonsPaying
{
    [HarmonyPostfix]
    private static void Postfix(UpgradeTreeConfiguration __instance, bool sermon, ref bool __result)
    {
        try
        {
            if (__result || !sermon || !SermonUpgradePatch.Active)
            {
                return;
            }

            if (!ReferenceEquals(__instance, GameManager.GetInstance()?.UpgradePlayerConfiguration))
            {
                return;
            }

            var taken = DataManager.Instance?.Doctrine_PlayerUpgrade_Level ?? int.MaxValue;
            if (taken < SermonUpgradePatch.CheckCount)
            {
                __result = true;
            }
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't check whether sermon checks remain: {e.Message}");
        }
    }
}
