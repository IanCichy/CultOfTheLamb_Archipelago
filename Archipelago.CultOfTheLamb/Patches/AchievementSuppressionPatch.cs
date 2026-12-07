using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Holds back Steam achievements for players who don't want them handed out by the multiworld.
// The game has no setting to turn them off.
internal static class AchievementSuppression
{
    internal static bool BlockAchievements { get; private set; }

    // Set while a session's own setting applies. Without one, a save Archipelago has played is
    // held back anyway: the game re-checks every achievement on each scene load
    // (GameManager.cs:262, :280), so loading in before connecting would unlock them.
    private static bool sessionDecided;

    // The game re-asks for every earned achievement on each scene load, so this climbs steadily
    // and only the first block is logged. The F9 dump shows the count.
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
        // No parameters on purpose: naming the game's Achievement type would tie this to the
        // assembly we compile against and break if the game changes it.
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
