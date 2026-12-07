using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Patches;

// Onboarding tops the player up to the Bonfire's bone cost, then locks the base door with
// "Perform any Ritual" (Onboarding.cs:102-130). Here the bones can arrive before the Bonfire, while
// the player still has to leave the base to find the first Commandment Stone.
[HarmonyPatch(typeof(BaseGoopDoor), nameof(BaseGoopDoor.BlockGoopDoor))]
internal static class RitualDoorLockPatch
{
    private const string RitualLockLabel = "Objectives/Custom/PerformAnyRitual";

    private static bool logged;

    // SermonsAndRituals.CheckUnlocked can't answer this: its enum has no fire-pit or
    // brainwashing member.
    private static bool CanPerformARitual =>
        CanAfford(UpgradeSystem.Type.Ritual_FirePit)
        || CanAfford(UpgradeSystem.Type.Ritual_Brainwashing);

    // Affordable too, because the lock is saved and nothing in the base refills spent bones.
    private static bool CanAfford(UpgradeSystem.Type ritual) =>
        UpgradeSystem.GetUnlocked(ritual) && UpgradeSystem.UserCanAffordUpgrade(ritual);

    // Locking as vanilla would on a throw beats breaking every BlockGoopDoor caller, load included.
    [HarmonyPrefix]
    private static bool Prefix(string loc)
    {
        try
        {
            return Decide(loc);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't tell whether the base door lock is the tutorial's, "
                + $"so the game's own locking stands: {e}");
            return true;
        }
    }

    private static bool Decide(string loc)
    {
        var data = DataManager.Instance;
        if (data == null || CanPerformARitual)
        {
            return true;
        }

        // Onboarding.Start asks for the lock by name. BaseGoopDoor.Start re-applies a saved one
        // with an empty label.
        var requested = loc == RitualLockLabel;
        var restored = string.IsNullOrEmpty(loc)
            && data.BaseGoopDoorLocked
            && data.BaseGoopDoorLoc == RitualLockLabel;

        if (!requested && !restored)
        {
            return true;
        }

        if (!logged)
        {
            logged = true;
            Log.LogInfo("[AP] Kept the base door open: the tutorial asked for a ritual before any "
                + "ritual is unlocked. This is logged once per session.");
        }

        // A save that already stuck needs the saved lock cleared.
        if (data.BaseGoopDoorLocked)
        {
            data.BaseGoopDoorLoc = "";
            BaseGoopDoor.UnblockGoopDoor();
        }

        return false;
    }
}
