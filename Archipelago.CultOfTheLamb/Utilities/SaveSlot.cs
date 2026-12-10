namespace Archipelago.CultOfTheLamb;

// Which save is loaded, as a stable id. The mod's per-save stores key on it.
internal static class SaveSlot
{
    // The loaded save, with the Woolhaven slot+10 folded onto its base slot.
    // The game moves SAVE_SLOT between the two while writing (SaveAndLoad :183, :307).
    internal static int Current =>
        SaveAndLoad.SAVE_SLOT >= 10 ? SaveAndLoad.SAVE_SLOT - 10 : SaveAndLoad.SAVE_SLOT;

    // Whether a real save is loaded. DataManager.Instance builds a blank one on demand,
    // and nothing sets SaveAndLoad.Loaded back to false.
    internal static bool IsLoaded => SaveAndLoad.Loaded && PlayerFarming.Instance != null;
}
