using System;
using System.Collections.Generic;

namespace Archipelago.CultOfTheLamb.Services;

// Adapter over a game collection's storage: a List of enums, a List of ints, or a system with its own methods.
internal interface IManagedBacking<T> where T : struct, Enum
{
    // Meant to be false while no save is loaded. Callers retry next tick.
    // Tarot's check never is: DataManager.Instance makes a blank DataManager (:3485).
    bool IsAvailable { get; }

    bool Add(T value);

    bool Remove(T value);
}

// Holds part of a game collection outside the save. Archipelago hands those entries out instead.
// Takes managed entries out on connect, keeps grants in `granted`, and puts both back on disconnect.
// The game only offers what you don't own. A real unlock would strand that entry's check.
// Used by TarotService. A system with one reward method to intercept, like sermons, patches that.
internal class ManagedCollection<T> where T : struct, Enum
{
    private readonly string collectionKey;
    private readonly IManagedBacking<T> backing;
    private readonly string legacyKey;
    private readonly string noun;

    // Every entry this seed owns, whether or not its check lives on the entry
    private readonly HashSet<T> managed;

    // What we took off the player, to hand back. Only entries already unlocked
    private readonly HashSet<T> revoked = new();

    private readonly HashSet<T> granted = new();

    // The save the debt belongs to. Saves can switch mid-session.
    private int saveSlot;

    // Debt is written once per Tick. The connect-time item replay grants dozens in a row.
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

    // Only managed entries are revoked. Unmanaged ones like co-op cards stay as the player had them.
    internal void Begin()
    {
        saveSlot = SaveSlot.Current;

        // Folded in before revoking. Keeps a crashed session's debt
        revoked.UnionWith(ManagedCollectionStore.Owed<T>(collectionKey, saveSlot, legacyKey));

        RevokeManaged();
    }

    // The caller queues this onto the main thread.
    // The game's collections are plain Lists the main thread iterates.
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

    // Takes out any managed entry the game puts back in its collection.
    // GameManager.Awake re-seeds fifteen default tarot cards when the collection is empty, GameManager (:175).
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

        // Recorded now, not at disconnect. The game autosaves, and only the store still knows.
        PersistDebt();

        Log.LogInfo($"[AP] Revoked {taken} {noun}(s) - they come from the multiworld now. "
            + "They're returned if you disconnect.");
    }

    // Grants are persisted too. Quitting to desktop skips teardown.
    private void PersistDebt()
    {
        var owed = new HashSet<T>(revoked);
        owed.UnionWith(granted);

        ManagedCollectionStore.Owe(collectionKey, saveSlot, owed);
        debtDirty = false;
    }

    // The old save is no longer in memory. Its debt goes to the store
    private void SwitchToLoadedSave()
    {
        Log.LogInfo($"[AP] Save slot changed ({saveSlot} -> {SaveSlot.Current}). "
            + $"{revoked.Count} {noun}(s) stay owed to the old save.");

        // Only what we took off the old save. Archipelago's grants were never in it.
        ManagedCollectionStore.Owe(collectionKey, saveSlot, revoked);
        revoked.Clear();

        // `granted` survives. It's connection state, and only a connect rebuilds it.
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

        // Settled only once they're back in the collection.
        ManagedCollectionStore.Settle(collectionKey, saveSlot, legacyKey);

        Log.LogInfo($"[AP] Returned {owed.Count} {noun}(s) to the save.");
    }

    // For a player who crashes and then uninstalls. Static: no session exists then.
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
