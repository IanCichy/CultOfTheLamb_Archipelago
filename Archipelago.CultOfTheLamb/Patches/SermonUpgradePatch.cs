using System;
using System.Collections;
using HarmonyLib;
using Lamb.UI.Assets;

namespace Archipelago.CultOfTheLamb.Patches;

// PlayerUpgrade() is the whole reward step, so replacing it decouples earning an upgrade from
// receiving one. It can't hang the sermon: every caller clears xp around the call
// (SermonController.cs:97-99, :175-176, :370-373) rather than looping until an unlock is spent.
[HarmonyPatch(typeof(SermonController))]
internal static class SermonUpgradePatch
{
    // In tenths, the unit the game's own bar counts in. 0 leaves the curve alone.
    internal static int XpCapTenths;

    // PlayerUpgradeTargetXP climbs 0.3, 0.4, 1.1 up to 10.0 over 14 entries, then clamps, so
    // uncapped the last 24 of 38 upgrades sit at the ceiling: about 298 XP, or roughly 150
    // once-a-day sermons at a 20-strong flock. The other eight sermon categories share this method but are
    // not randomized, so it filters to PlayerUpgrade.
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
            // An upgrade the multiworld didn't send beats replacing the reward with nothing.
            Log.LogWarning($"[AP] Couldn't suppress the sermon upgrade choice, so the vanilla "
                + $"screen runs: {e}");
            return true;
        }
    }

    private static IEnumerator SkipUpgradeChoice()
    {
        // A throw in the game's coroutine would abandon the sermon partway. Swallowing it costs
        // one check.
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

        // Mirrors SermonController.cs:449. XP targets are indexed by this level, which also
        // serves as the persisted location index.
        dataManager.Doctrine_PlayerUpgrade_Level++;
        var level = dataManager.Doctrine_PlayerUpgrade_Level;

        Log.LogInfo($"[AP] Sermon upgrade #{level} earned (choice screen suppressed).");
        OnSermonUpgradeEarned?.Invoke(level);
    }
}

// The game stops paying sermon XP once the Temple tree has nothing left (SermonController.cs:56),
// and an early last item would strand every sermon check after it. So the tree reads as open
// while checks remain.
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
