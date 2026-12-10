using System;
using System.Collections.Generic;
using src;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.SceneManagement;

namespace Archipelago.CultOfTheLamb.UI;

// The relic and tarot lectern, copied from a game room and placed in the base.
// Keeps one inactive template and spawns clones of it.
// Kept whole, unlike the crusade podium.
// The relic book never reads the room, destroys itself or writes the save.
internal static class CollectionBook
{
    // Room prefab with a lectern in it. Verified in play
    private const string SourceRoomKey = "Assets/_Rooms/Marketplace Relics.prefab";

    private static GameObject template;

    private static bool roomTried;

    private const int ScanEveryTicks = 5;

    private static int sinceLastScan;

    private static readonly List<GameObject> spawned = new();

    // Inactive parent. Clones made under it don't wake until they're activated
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

        // Moved out of the DontDestroyOnLoad scene. Unloads with the base.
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

    // Copies any loaded lectern, including inactive objects and loaded prefabs.
    // FindObjectOfType would only see active objects, and the base has no lectern.
    internal static bool TryAdoptFromScene()
    {
        if (template != null)
        {
            return true;
        }

        // Every 5th tick. It walks every loaded object.
        // Never stops for good. A failed room harvest leaves nothing else.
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

    // Loads the room prefab and copies only its lectern. The room is never built.
    // Detaching loses any scale or rotation its parents applied.
    // The handle is never released. That would unload the bundle the clone's sprites live in.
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
