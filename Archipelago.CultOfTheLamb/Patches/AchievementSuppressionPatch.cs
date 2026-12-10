using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Holds back Steam achievements unless the seed's allow_achievements is on.
internal static class AchievementSuppression
{
    internal static bool BlockAchievements { get; private set; }

    // True once the connected seed's setting applies, else any save Archipelago has played holds them.
    // GameManager (:262, :280) re-checks every achievement on scene load, even before connecting.
    private static bool sessionDecided;

    // Achievements held back this session, shown in the F9 dump.
    // Only the first is logged. The game re-asks for every earned one on each scene load.
    internal static int HeldBack { get; private set; }

    internal static void Apply(bool allowAchievements)
    {
        BlockAchievements = !allowAchievements;
        sessionDecided = true;
        HeldBack = 0;

        Log.LogInfo(BlockAchievements
            ? "[AP] Achievements are held back for this seed. Set allow_achievements in your "
                + "YAML if you want them."
            : "[AP] Achievements are enabled for this seed.");
    }

    internal static void Reset()
    {
        BlockAchievements = false;
        sessionDecided = false;
    }

    internal static bool ShouldHold() =>
        sessionDecided ? BlockAchievements : AppliedItemStore.HasHistoryFor(SaveSlot.Current);

    [HarmonyPatch(typeof(AchievementsWrapper), nameof(AchievementsWrapper.UnlockAchievement))]
    internal static class AchievementsWrapperUnlockPatch
    {
        // No parameters on purpose: naming the game's Achievement type breaks if the game changes it.
        [HarmonyPrefix]
        private static bool Prefix()
        {
            try
            {
                if (!ShouldHold())
                {
                    return true;
                }

                if (HeldBack++ == 0)
                {
                    Log.LogInfo("[AP] Held back an achievement. Later ones this session are held quietly, F9 shows the count.");
                }

                return false;
            }
            catch (Exception e)
            {
                Log.LogWarning($"[AP] Couldn't tell whether to hold back an achievement, so the "
                    + $"game's own behavior stands: {e.Message}");
                return true;
            }
        }
    }
}
