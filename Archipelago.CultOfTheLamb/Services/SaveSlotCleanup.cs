using System;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Services;

// Clears our per-slot records when a slot is deleted or a new game starts in it.
// Else a new save there inherits the old one's Archipelago badge and applied-item count.
internal static class SaveSlotCleanup
{
    private static bool subscribed;

    internal static void Register()
    {
        if (subscribed)
        {
            return;
        }

        SaveAndLoad.OnSaveSlotDeleted += OnDeleted;
        subscribed = true;
    }

    private static void OnDeleted(int saveSlot)
    {
        try
        {
            // Only once the whole row is empty. Our keys fold slot+10 into the base slot.
            // Saving from the Woolhaven snapshot in slot+10 migrates it down and deletes the +10 slot,
            // SaveAndLoad (:183-196).
            var slot = saveSlot >= 10 ? saveSlot - 10 : saveSlot;
            if (SaveAndLoad.SaveExist(slot) || SaveAndLoad.SaveExist(slot + 10))
            {
                return;
            }

            Forget(slot);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Could not clear save slot {saveSlot}'s records: {e.Message}");
        }
    }

    internal static void Forget(int slot)
    {
        AppliedItemStore.ForgetSlot(slot);
        ManagedCollectionStore.Settle(
            TarotCollectionBacking.Key, slot, TarotCollectionBacking.LegacyKey);
        UpgradeReveal.ForgetSlot(slot);
    }

    // A new game also starts its slot clean.
    // A delete can happen in another r2modman profile, which shares the saves but not our records.
    [HarmonyPatch(typeof(SaveAndLoad), nameof(SaveAndLoad.ResetSave))]
    private static class NewGamePatch
    {
        [HarmonyPrefix]
        private static void Prefix(int saveSlot, bool newGame)
        {
            if (!newGame)
            {
                return;
            }

            try
            {
                Forget(saveSlot >= 10 ? saveSlot - 10 : saveSlot);
            }
            catch (Exception e)
            {
                Log.LogWarning($"[AP] Could not clear save slot {saveSlot}'s records for the new game: {e.Message}");
            }
        }
    }
}
