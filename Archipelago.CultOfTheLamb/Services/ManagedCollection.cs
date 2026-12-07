using System;
using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb.Services;

// Three operations is all the state machine needs, so different storage shapes plug in as small
// adapters: a List of enums, a List of ints, a system with its own methods.
internal interface IManagedBacking<T> where T : struct, Enum
{
    // Writing into an unloaded save lands debt on the wrong file, so callers retry next tick
    bool IsAvailable { get; }

    bool Add(T value);

    bool Remove(T value);
}

// Holds part of a game collection outside the save so Archipelago can hand it out instead, for
// fleeces, follower forms, doctrines, structures and outfits. The game only offers you something
// you don't already own, so unlocking a grant for real would close that door and strand the check
// behind it, which is why grants live in `granted` and are only lent out. Emptying the collection
// changes real save data, so everything taken out is put back on disconnect. If a system has one
// reward method to intercept, like sermons, patch that instead.
internal class ManagedCollection<T> where T : struct, Enum
{
    private readonly string collectionKey;
    private readonly IManagedBacking<T> backing;
    private readonly string legacyKey;
    private readonly string noun;

    // Every entry this seed owns, whether or not its check lives on the entry
    private readonly HashSet<T> managed;

    // What we took off the player, so it can be handed back. Only entries already unlocked
    private readonly HashSet<T> revoked = new();

    private readonly HashSet<T> granted = new();

    // Entries owed to one save must never be written into another, and saves can switch mid-session
    private int saveSlot;

    // Batched, because the connect-time item replay grants dozens in a row
    private bool debtDirty;

    // legacyKey is explained on ManagedCollectionStore.Owed
    internal ManagedCollection(
        string collectionKey,
        IManagedBacking<T> backing,
        IEnumerable<T> managed,
        string noun,
        string legacyKey = null)
    {
        this.collectionKey = collectionKey;
        this.backing = backing;
        this.legacyKey = legacyKey;
        this.noun = noun;
        this.managed = new HashSet<T>(managed);
    }

    internal IReadOnlyCollection<T> Granted => granted;

    internal bool IsManaged(T value) => managed.Contains(value);

    // Co-op cards and DLC entries in a non-DLC seed are left exactly as the player had them
    internal void Begin()
    {
        saveSlot = SaveSlot.Current;

        // Folded in before revoking, so a session that ended in a crash costs the player nothing
        revoked.UnionWith(ManagedCollectionStore.Owed<T>(collectionKey, saveSlot, legacyKey));

        RevokeManaged();
    }

    // The caller queues this onto the main thread: teardown arrives on the websocket thread and
    // the game's collections are plain Lists the main thread iterates
    internal void End()
    {
        Restore();
    }

    internal void Grant(T value)
    {
        if (granted.Add(value))
        {
            debtDirty = true;
        }
    }

    // Keeps the invariant true: no managed entry is ever in the game's collection.
    // GameManager.Awake re-seeds fifteen default tarot cards whenever the collection is empty
    // (GameManager.cs:175), the exact state a fresh save is in. A sweep, not a fragile hook
    internal void Tick()
    {
        if (!backing.IsAvailable)
        {
            return;
        }

        if (SaveSlot.Current != saveSlot)
        {
            SwitchToLoadedSave();
            return;
        }

        List<T> reappeared = null;

        foreach (var value in managed)
        {
            if (!backing.Remove(value))
            {
                continue;
            }

            // Owed either way: the game handed back something we took, or something we granted
            if (revoked.Contains(value) || granted.Contains(value))
            {
                continue;
            }

            (reappeared ??= new List<T>()).Add(value);
        }

        if (reappeared != null)
        {
            revoked.UnionWith(reappeared);
            debtDirty = true;
            Log.LogInfo($"[AP] The game put {reappeared.Count} managed {noun}(s) back into the "
                + "collection - taken out again so their checks stay reachable.");
        }

        if (debtDirty)
        {
            PersistDebt();
        }
    }

    private void RevokeManaged()
    {
        if (!backing.IsAvailable)
        {
            Log.LogWarning($"[AP] No save loaded - {noun}s can't be revoked yet.");
            return;
        }

        var taken = 0;
        foreach (var value in managed)
        {
            if (!backing.Remove(value))
            {
                continue;
            }

            revoked.Add(value);
            taken++;
        }

        // Recorded now, not at disconnect. The game autosaves, so only the store still knows
        PersistDebt();

        Log.LogInfo($"[AP] Revoked {taken} {noun}(s) - they come from the multiworld now. "
            + "They're returned if you disconnect.");
    }

    // Grants are persisted too: they only live in memory, and quitting to desktop skips teardown
    private void PersistDebt()
    {
        var owed = new HashSet<T>(revoked);
        owed.UnionWith(granted);

        ManagedCollectionStore.Owe(collectionKey, saveSlot, owed);
        debtDirty = false;
    }

    // The old save is no longer in memory, so its debt goes to the store
    private void SwitchToLoadedSave()
    {
        Log.LogInfo($"[AP] Save slot changed ({saveSlot} -> {SaveSlot.Current}). "
            + $"{revoked.Count} {noun}(s) stay owed to the old save.");

        // Only what we took off the old save. Archipelago's grants were never in it.
        ManagedCollectionStore.Owe(collectionKey, saveSlot, revoked);
        revoked.Clear();

        // `granted` survives: it's connection state, and only a connect rebuilds it. That's also
        // why the seed's starting entries aren't re-granted here.
        saveSlot = SaveSlot.Current;
        revoked.UnionWith(ManagedCollectionStore.Owed<T>(collectionKey, saveSlot, legacyKey));
        RevokeManaged();
    }

    private void Restore()
    {
        var owed = new HashSet<T>(revoked);
        owed.UnionWith(granted);

        revoked.Clear();
        granted.Clear();

        if (owed.Count == 0)
        {
            ManagedCollectionStore.Settle(collectionKey, saveSlot, legacyKey);
            return;
        }

        // Writing into the wrong save is worse than waiting. The store keeps the debt.
        if (!backing.IsAvailable || SaveSlot.Current != saveSlot)
        {
            ManagedCollectionStore.Owe(collectionKey, saveSlot, owed);
            Log.LogWarning($"[AP] Save {saveSlot} isn't loaded, so its {owed.Count} {noun}(s) "
                + "couldn't be returned yet. They're recorded, and come back the next time you "
                + "connect on that save.");
            return;
        }

        foreach (var value in owed)
        {
            backing.Add(value);
        }

        // Only once they're back in the collection.
        ManagedCollectionStore.Settle(collectionKey, saveSlot, legacyKey);

        Log.LogInfo($"[AP] Returned {owed.Count} {noun}(s) to the save.");
    }

    // For the player who crashes and then uninstalls. Static because no session exists then
    internal static void SettleIfOwed(
        string collectionKey,
        IManagedBacking<T> backing,
        string noun,
        string legacyKey = null)
    {
        if (!backing.IsAvailable)
        {
            return;
        }

        var saveSlot = SaveSlot.Current;
        var owed = ManagedCollectionStore.Owed<T>(collectionKey, saveSlot, legacyKey);
        if (owed.Count == 0)
        {
            return;
        }

        foreach (var value in owed)
        {
            backing.Add(value);
        }

        ManagedCollectionStore.Settle(collectionKey, saveSlot, legacyKey);
        Log.LogInfo($"[AP] Returned {owed.Count} {noun}(s) an interrupted session still owed "
            + "this save.");
    }
}
