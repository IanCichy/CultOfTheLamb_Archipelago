using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Reports each finished building. BuildingService sends its check if it has one
// Simple and multi-stage buildings use separate classes, both patched
// Also caps build time to the seed's setting
internal static class StructureBuildPatch
{
    internal static Action<StructureBrain.TYPES> Built;

    [HarmonyPatch(typeof(Structures_BuildSite), nameof(Structures_BuildSite.Build))]
    internal static class BuildSite
    {
        [HarmonyPostfix]
        private static void Postfix(Structures_BuildSite __instance)
        {
            Report(__instance?.Data);
        }
    }

    [HarmonyPatch(typeof(Structures_BuildSiteProject), "Build")]
    internal static class BuildSiteProject
    {
        [HarmonyPostfix]
        private static void Postfix(Structures_BuildSiteProject __instance)
        {
            Report(__instance?.Data);
        }
    }

    private static void Report(StructuresData data)
    {
        if (data == null)
        {
            return;
        }

        try
        {
            Built?.Invoke(data.ToBuildType);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] A building finished but reporting it failed: {e}");
        }
    }

    // 0 leaves it alone
    internal static int BuildTimeCap;

    // BuildDurationGameMinutes is a progress total, not a duration: a hammer swing adds a flat 5.
    // Only 4 of the apworld's buildings have an explicit value and the other 21 take the 300
    // default. A cap of 30 (six swings) flattens most building checks.
    [HarmonyPatch(typeof(StructuresData), nameof(StructuresData.BuildDurationGameMinutes))]
    internal static class BuildDuration
    {
        [HarmonyPostfix]
        private static void Postfix(ref int __result)
        {
            if (BuildTimeCap > 0)
            {
                __result = UnityEngine.Mathf.Min(__result, BuildTimeCap);
            }
        }
    }
}
