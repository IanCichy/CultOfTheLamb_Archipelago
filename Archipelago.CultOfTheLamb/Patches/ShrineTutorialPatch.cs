using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Shows the Shrine 0 points until the tutorial's first Devotion fill.
// The Shrine opens the tree instead of paying Devotion while a point is held (BuildingShrine :444).
// Swaps the getter calls, not the getter: AbilityPoints++ reads the getter.
[HarmonyPatch]
internal static class ShrineTutorialPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(BuildingShrine), nameof(BuildingShrine.GetLabel));
        yield return AccessTools.Method(typeof(BuildingShrine), nameof(BuildingShrine.GetSecondaryLabel));
        yield return AccessTools.Method(typeof(BuildingShrine), nameof(BuildingShrine.OnInteract));
    }

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        return instructions.MethodReplacer(
            AccessTools.PropertyGetter(typeof(UpgradeSystem), nameof(UpgradeSystem.AbilityPoints)),
            AccessTools.Method(typeof(ShrineTutorialPatch), nameof(PointsTheShrineSees)));
    }

    // Level counts Devotion fills. The first completes the tutorial step (PlayerFarming :2018).
    // The points stay in the save.
    private static int PointsTheShrineSees() =>
        TutorialState.InTutorial && DataManager.Instance.Level == 0
            ? 0
            : UpgradeSystem.AbilityPoints;
}
