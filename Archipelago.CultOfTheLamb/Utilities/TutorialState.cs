namespace Archipelago.CultOfTheLamb;

// Not just OnboardingFinished, because Woolhaven clears that flag for its furnace quest
// (Onboarding.cs:973). ShowLoyaltyBars is the latch: both tutorial exits set it (Onboarding.cs:356,
// :699), Quick Start sets it at creation (DataManager.cs:402), and nothing clears it.
internal static class TutorialState
{
    internal static bool InTutorial
    {
        get
        {
            var data = DataManager.Instance;

            // At the main menu the instance is a blank one that would read as mid-tutorial
            if (data == null || !SaveAndLoad.Loaded)
            {
                return false;
            }

            return !data.OnboardingFinished && !data.ShowLoyaltyBars;
        }
    }

    // A new building joins the save's list the moment it is placed (StructureManager.cs:186)
    internal static bool SaveOwnsAnyTemple(DataManager data) =>
        SaveHasStructure(data,
            StructureBrain.TYPES.TEMPLE,
            StructureBrain.TYPES.TEMPLE_II,
            StructureBrain.TYPES.TEMPLE_III,
            StructureBrain.TYPES.TEMPLE_IV);

    // Set once any furnace stands (Interaction_DLCFurnace.cs:167) and never cleared
    internal static bool SaveOwnsAnyFurnace(DataManager data) => data.BuiltFurnace;

    internal static bool CanBuildFurnace =>
        UpgradeSystem.GetUnlocked(UpgradeSystem.Type.Building_Furnace);

    internal static bool PlaysWoolhaven(DataManager data) =>
        data.WinterModeActive || UpgradeSystem.GetUnlocked(UpgradeSystem.Type.WinterSystem);

    // A winter start seals the base until a furnace is built (Onboarding.cs:973-975), which is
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
