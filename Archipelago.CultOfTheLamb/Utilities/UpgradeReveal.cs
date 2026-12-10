using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// Plays the unlock reveal once for each upgrade Archipelago grants.
// The reveal is where the game applies the effect, such as an extra heart.
// Owed reveals are saved per save slot. A lost reveal is a lost effect.
internal static class UpgradeReveal
{
    private const string Collection = "reveals";

    private static readonly List<UpgradeSystem.Type> Claimed = new();

    // The save slot Claimed was loaded for
    private static int loadedForSlot = -1;

    // Takes over the reveal for an upgrade we just granted.
    // Removed from the game's pending list, or the game's routine replays it next time it starts.
    internal static void Claim(UpgradeSystem.Type upgrade)
    {
        SyncToLoadedSave();
        UpgradeSystem.UnlocksToReveal?.Remove(upgrade);

        if (Claimed.Contains(upgrade))
        {
            return;
        }

        Claimed.Add(upgrade);
        Persist();
    }

    // Reveals one claimed upgrade per call. ProcessQueue calls it every frame.
    internal static void FlushClaimed()
    {
        SyncToLoadedSave();

        if (Claimed.Count == 0)
        {
            return;
        }

        var manager = GameManager.GetInstance();

        // The same lookup the Heart tiers make unguarded (UpgradeSystem :918).
        // Not PlayerFarming.Instance, which survives the player object being deactivated.
        if (manager == null || UnityEngine.Object.FindObjectOfType<HealthPlayer>() == null)
        {
            return;
        }

        var upgrade = Claimed[0];
        Claimed.RemoveAt(0);

        // Dropped before the coroutine starts. A reveal that throws isn't retried every load.
        Persist();
        manager.StartCoroutine(UpgradeSystem.OnUnlockAbility(upgrade));
    }

    internal static void ForgetSlot(int slot)
    {
        ManagedCollectionStore.Settle(Collection, slot);

        if (slot == loadedForSlot)
        {
            Claimed.Clear();
        }
    }

    // Reloads Claimed when the loaded save changes. A quit mid-drain resumes on the next load.
    private static void SyncToLoadedSave()
    {
        var slot = SaveSlot.Current;
        if (slot == loadedForSlot)
        {
            return;
        }

        loadedForSlot = slot;
        Claimed.Clear();
        Claimed.AddRange(ManagedCollectionStore.Owed<UpgradeSystem.Type>(Collection, slot));

        if (Claimed.Count > 0)
        {
            Log.LogInfo($"[AP] Save {slot} has {Claimed.Count} upgrade reveal(s) owed from an "
                + "earlier session. Applying them now.");
        }
    }

    // UnlockAbility already recorded the upgrade, and PLAYER_HEARTS_LEVEL can't be re-derived.
    // Hearts of the Faithful raises the same field (RitualHeartsOfTheFaithful :131).
    private static void Persist()
    {
        if (Claimed.Count == 0)
        {
            ManagedCollectionStore.Settle(Collection, loadedForSlot);
            return;
        }

        ManagedCollectionStore.Owe(Collection, loadedForSlot, Claimed);
    }
}
