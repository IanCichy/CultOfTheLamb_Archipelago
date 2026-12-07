using System.Collections.Generic;
using Archipelago.CultOfTheLamb.Services;
using HarmonyLib;
using Lamb.UI;
using Lamb.UI.Assets;

namespace Archipelago.CultOfTheLamb.Patches;

// In curated_checks there are no points to spend on opening a row, so every tier opens. The data
// is a getter over a private field, so the reader is patched. Both patches filter by tree, since
// GameManager holds three of these configs and the player and Woolhaven trees must stay gated.
[HarmonyPatch(typeof(UpgradeTreeConfiguration),
    nameof(UpgradeTreeConfiguration.NumRequiredNodesForTier))]
internal static class DivineInspirationTierReveal
{
    private static bool active;

    private static readonly HashSet<int> reported = new();

    internal static void Apply(int mode)
    {
        active = mode == DivineInspirationService.ModeCurated;
        if (!active)
        {
            return;
        }

        Log.LogInfo("[AP] Divine Inspiration tier gates suppressed - the whole tree is visible, "
            + "since there are no points to spend on opening it.");
    }

    internal static void Restore()
    {
        active = false;
        reported.Clear();
    }

    private static void Postfix(UpgradeTreeConfiguration __instance, ref int __result)
    {
        if (!active || __result == 0)
        {
            return;
        }

        if (!ReferenceEquals(__instance, DivineInspirationPatch.Tree))
        {
            return;
        }

        // Keyed on instance id, not name. Reading .name marshals a string on every UI paint.
        if (reported.Add(__instance.GetInstanceID()))
        {
            Log.LogInfo($"[AP] Tier reveal: clearing tier gates on '{__instance.name}'.");
        }

        __result = 0;
    }

    // For an open tier, Configure hides only the lock and fills the divider in, leaving a rule
    // across a boundary that no longer exists.
    [HarmonyPatch(typeof(TierLockIcon), nameof(TierLockIcon.Configure))]
    internal static class HideDivider
    {
        // FieldRef rather than a ____config parameter: Harmony strips three underscores, so
        // _config needs four, and getting that wrong throws at patch time.
        private static readonly AccessTools.FieldRef<TierLockIcon, UpgradeTreeConfiguration> Config =
            AccessTools.FieldRefAccess<TierLockIcon, UpgradeTreeConfiguration>("_config");

        // A field rename would throw on every icon painted. A visible divider is harmless.
        private static void Postfix(TierLockIcon __instance)
        {
            try
            {
                if (!active || !ReferenceEquals(Config(__instance), DivineInspirationPatch.Tree))
                {
                    return;
                }

                __instance.gameObject.SetActive(false);
            }
            catch (System.Exception e)
            {
                Log.LogWarning($"[AP] Couldn't hide a tier divider on the Divine Inspiration "
                    + $"tree: {e}");
            }
        }
    }
}
