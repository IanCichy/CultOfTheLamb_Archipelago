using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb;

// Plays the unlock-reveal for upgrades Archipelago granted, exactly once each. The reveal is also
// where the game applies the effect, such as an extra heart, and the game's own routine replays its
// whole pending list each time it starts, so granting several at once applied the early ones twice.
// Persisted per save because a lost reveal is a lost effect: UnlockAbility has already recorded the
// upgrade by the time we claim it, and PLAYER_HEARTS_LEVEL can't be re-derived, the Hearts of the
// Faithful ritual increments the same field (RitualHeartsOfTheFaithful.cs:131).
internal static class UpgradeReveal
{
    private const string Collection = "reveals";

    private static readonly List<UpgradeSystem.Type> Claimed = new();

    // Which save Claimed belongs to, so loading another one can't replay its reveals
    private static int loadedForSlot = -1;

    // Takes over the reveal for an upgrade we just granted. Removing it from the game's pending
    // list stops that routine replaying it the next time something else starts it.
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

        // The same lookup the Heart tiers make unguarded (UpgradeSystem.cs:918), so it has to be
        // this and not PlayerFarming.Instance, which survives the player object being deactivated.
        if (manager == null || UnityEngine.Object.FindObjectOfType<HealthPlayer>() == null)
        {
            return;
        }

        var upgrade = Claimed[0];
        Claimed.RemoveAt(0);

        // Dropped before the coroutine starts, so a reveal that throws is lost rather than retried
        // on every load from here on.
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

    // Reloads on a save change, so a quit mid-drain resumes and the leftovers stay off other saves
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
