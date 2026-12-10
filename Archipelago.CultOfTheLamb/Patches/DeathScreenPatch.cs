using System;
using HarmonyLib;
using Lamb.UI.DeathScreen;
using Map;

namespace Archipelago.CultOfTheLamb.Patches;

// Reports a real player death from the death screen.
// HealthPlayer.OnPlayerDied also fires on co-op knockdowns and on The Deal, Pyre and Monolith revives.
// Patches the three-argument Show. The other overload calls it.
[HarmonyPatch(typeof(UIDeathScreenOverlayController), nameof(UIDeathScreenOverlayController.Show),
    typeof(UIDeathScreenOverlayController.Results), typeof(int), typeof(bool))]
internal static class DeathScreenPatch
{
    internal static Action OnPlayerKilled;

    [HarmonyPrefix]
    private static void Prefix(UIDeathScreenOverlayController.Results result, ref int levels)
    {
        SkipLevelNodesOutsideACrusade(ref levels);

        if (result != UIDeathScreenOverlayController.Results.Killed)
        {
            return;
        }

        try
        {
            OnPlayerKilled?.Invoke();
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Death notification failed: {e.Message}");
        }
    }

    // Zeroes the room icon row when there's no crusade loaded and the player got past the first room.
    // The death screen crashes drawing it there.
    // Every other death keeps the normal path, which also runs the lost-item penalty.
    private static void SkipLevelNodesOutsideACrusade(ref int levels)
    {
        if (levels <= 0 || MapManager.Instance != null)
        {
            return;
        }

        var visited = DataManager.Instance?.dungeonVisitedRooms?.Count ?? 0;
        if (visited >= 2)
        {
            levels = 0;
        }
    }
}
