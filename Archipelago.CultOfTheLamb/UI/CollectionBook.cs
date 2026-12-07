using System;
using System.Collections.Generic;
using src;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.SceneManagement;

namespace Archipelago.CultOfTheLamb.UI;

// The relic and tarot lectern, copied out of the game and stood in the base. The game never spawns
// one: each lectern is placed by hand in a room prefab, and Interaction has dozens of fields, so
// copying a real one beats building one. Unlike the crusade podium the prefab is kept whole, since
// the relic book never reads the current room, never destroys itself, and never writes to the save.
internal static class CollectionBook
{
    // Verified in play, and the only key here. An unverified key reads as researched when it isn't,
    // which is how "WeaponPodium" ended up throwing on every launch
    private const string SourceRoomKey = "Assets/_Rooms/Marketplace Relics.prefab";

    private static GameObject template;

    private static bool roomTried;

    private const int ScanEveryTicks = 5;

    private static int sinceLastScan;

    private static readonly List<GameObject> spawned = new();

    // Instantiate wakes a clone immediately unless it lands inactive, and parenting into an
    // inactive object is what makes it land that way
    private static GameObject staging;

    internal static int Count => spawned.Count;

    internal static GameObject Spawn(Vector3 position)
    {
        if (!EnsureTemplate())
        {
            return null;
        }

        var book = UnityEngine.Object.Instantiate(template, staging.transform);

        book.name = "AP Collection Book";
        book.transform.SetParent(null, worldPositionStays: false);

        // Unparenting from a DontDestroyOnLoad object leaves the clone in that scene, where it
        // outlives the base as a live Interaction. The active scene's unload takes it instead.
        SceneManager.MoveGameObjectToScene(book, SceneManager.GetActiveScene());

        book.transform.position = position;
        book.SetActive(true);

        spawned.Add(book);
        return book;
    }

    internal static void Clear()
    {
        foreach (var book in spawned)
        {
            if (book != null)
            {
                UnityEngine.Object.Destroy(book);
            }
        }

        spawned.Clear();
    }

    // FindObjectsOfTypeAll, not FindObjectOfType: the latter sees only active objects in loaded
    // scenes and the base has no lectern. This one also sees inactive objects and loaded prefabs.
    internal static bool TryAdoptFromScene()
    {
        if (template != null)
        {
            return true;
        }

        // Throttled, because the caller ticks at 1 Hz and this walks every loaded object. It can't
        // stop altogether, since a failed room harvest leaves nothing else to fall back on.
        if (++sinceLastScan < ScanEveryTicks)
        {
            return false;
        }

        sinceLastScan = 0;

        foreach (var live in Resources.FindObjectsOfTypeAll<Interaction_RelicBook>())
        {
            if (live != null)
            {
                return Adopt(live.gameObject, "one already in memory");
            }
        }

        return false;
    }

    private static bool EnsureTemplate()
    {
        if (TryAdoptFromScene())
        {
            return true;
        }

        if (roomTried)
        {
            return false;
        }

        roomTried = true;
        return HarvestFromSourceRoom();
    }

    // Searches the loaded asset, never an instance: Addressables hands back the prefab's own
    // hierarchy, so Instantiate clones just the lectern's subtree and the room is never built.
    // Detaching loses any scale or rotation its parents applied. The handle is never released,
    // because that drops the refcount to zero and unloads the bundle the clone's sprites live in.
    private static bool HarvestFromSourceRoom()
    {
        try
        {
            var asset = Addressables.LoadAssetAsync<GameObject>(SourceRoomKey).WaitForCompletion();
            var book = asset == null
                ? null
                : asset.GetComponentInChildren<Interaction_RelicBook>(includeInactive: true);

            if (book != null)
            {
                return Adopt(book.gameObject, SourceRoomKey);
            }
        }
        catch (Exception e)
        {
            Log.LogInfo($"[AP] Couldn't read a lectern from '{SourceRoomKey}': {e.GetType().Name}");
        }

        Log.LogWarning("[AP] No collection book yet - none in memory, and none in "
            + $"'{SourceRoomKey}'. Visiting a hub or tarot vendor will provide one.");
        return false;
    }

    private static bool Adopt(GameObject book, string source)
    {
        if (staging == null)
        {
            staging = new GameObject("AP Collection Book Staging");
            staging.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(staging);
        }

        template = UnityEngine.Object.Instantiate(book, staging.transform);
        template.name = "AP Collection Book Template";
        template.SetActive(false);

        Log.LogInfo($"[AP] Adopted a collection book from {source}.");
        return true;
    }
}
