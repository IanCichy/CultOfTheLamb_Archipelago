namespace Archipelago.CultOfTheLamb;

/// <summary>
/// Whether this save is still working through the game's opening tutorial.
/// </summary>
/// <remarks>
/// Not just OnboardingFinished, because Woolhaven clears that flag for its furnace quest
/// (Onboarding.cs:973), long after the tutorial ended. ShowLoyaltyBars is the latch: both exits
/// set it (Onboarding.cs:356, :699), Quick Start sets it at creation (DataManager.cs:402), and
/// nothing clears it.
/// </remarks>
internal static class TutorialState
{
    internal static bool InTutorial
    {
        get
        {
            var data = DataManager.Instance;

            // At the main menu the instance is a blank one the getter built on demand, which
            // would read as mid-tutorial
            if (data == null || !SaveAndLoad.Loaded)
            {
                return false;
            }

            return !data.OnboardingFinished && !data.ShowLoyaltyBars;
        }
    }

    // Any tier. A new building joins the save's list the moment it is placed
    // (StructureManager.cs:186), so this is right on load and during play alike.
    internal static bool SaveOwnsAnyTemple(DataManager data) =>
        SaveHasStructure(data,
            StructureBrain.TYPES.TEMPLE,
            StructureBrain.TYPES.TEMPLE_II,
            StructureBrain.TYPES.TEMPLE_III,
            StructureBrain.TYPES.TEMPLE_IV);

    // Built, not just unlocked. The game sets this once any furnace stands
    // (Interaction_DLCFurnace.cs:167) and never clears it.
    internal static bool SaveOwnsAnyFurnace(DataManager data) => data.BuiltFurnace;

    internal static bool CanBuildFurnace =>
        UpgradeSystem.GetUnlocked(UpgradeSystem.Type.Building_Furnace);

    // Woolhaven is in this save once its tree has opened or the save started in winter
    internal static bool PlaysWoolhaven(DataManager data) =>
        data.WinterModeActive || UpgradeSystem.GetUnlocked(UpgradeSystem.Type.WinterSystem);

    // A winter start seals the base until a furnace is built (Onboarding.cs:973-975). That wait is
    // only fair while the furnace can actually be built.
    internal static bool WaitingOnFurnace(DataManager data) =>
        data.WinterModeActive && !SaveOwnsAnyFurnace(data) && CanBuildFurnace;

    internal static bool HasCrusaded(DataManager data) =>
        data.KilledBosses != null && data.KilledBosses.Count > 0;

    private static bool SaveHasStructure(DataManager data, params StructureBrain.TYPES[] types)
    {
        if (data?.BaseStructures == null)
        {
            return false;
        }

        foreach (var structure in data.BaseStructures)
        {
            if (structure != null && System.Array.IndexOf(types, structure.Type) >= 0)
            {
                return true;
            }
        }

        return false;
    }
}
