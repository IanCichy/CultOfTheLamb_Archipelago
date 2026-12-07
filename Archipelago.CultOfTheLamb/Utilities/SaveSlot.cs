namespace Archipelago.CultOfTheLamb;

// Which save is loaded, as a stable id. Every managed collection keys its debt by it.
internal static class SaveSlot
{
    // The loaded save, with the Woolhaven variant folded onto its base slot. SAVE_SLOT isn't
    // stable within a session. The game keeps a DLC save at slot+10 and moves SAVE_SLOT between
    // the two while writing (SaveAndLoad.cs:307, :183), which reads as a different save.
    internal static int Current =>
        SaveAndLoad.SAVE_SLOT >= 10 ? SaveAndLoad.SAVE_SLOT - 10 : SaveAndLoad.SAVE_SLOT;

    // Whether there is a real save to write into. DataManager.Instance's getter builds a blank one
    // on demand so is never null, and nothing ever sets SaveAndLoad.Loaded back to false.
    internal static bool IsLoaded => SaveAndLoad.Loaded && PlayerFarming.Instance != null;
}
