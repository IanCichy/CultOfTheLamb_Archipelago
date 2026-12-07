using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Archipelago.CultOfTheLamb.UI;

// Weapons and curses have no screen in the game, so this display is built from the crusade
// podium, loaded through Addressables since it isn't in Resources. Nothing is written to the save.
internal static class EquipmentPedestal
{
    // Short key first, since a path key is more likely to be renamed by a game update.
    private static readonly string[] PodiumKeys =
    {
        "WeaponPodium",
        "Assets/Prefabs/Weapon Selection Podium.prefab",
    };

    // The game's own "you don't have this" treatment (Interaction_SelectWeapon).
    private static readonly Color NotReceivedTint = new(0f, 0f, 0f, 0.75f);

    // The handle is never released: one static prefab beats reloading per base entry.
    private static GameObject prefab;

    private static bool prefabUnavailable;

    private static readonly List<GameObject> spawned = new();

    private static readonly Dictionary<EquipmentType, GameObject> byFamily = new();

    // Inactive so clones' Awake never runs. Interaction_WeaponSelectionPodium reads
    // BiomeGenerator.Instance.CurrentRoom and destroys itself off the floor number, so it has to be
    // stripped first.
    private static GameObject staging;

    internal static int Count => spawned.Count;

    // Blocking, because the debug key and the scene-load poll can't hand back a yield.
    private static bool EnsurePrefab()
    {
        if (prefab != null)
        {
            return true;
        }

        // Failure is cached too, or a renamed key would mean a dozen blocking loads per base entry.
        if (prefabUnavailable)
        {
            return false;
        }

        foreach (var key in PodiumKeys)
        {
            try
            {
                var handle = Addressables.LoadAssetAsync<GameObject>(key);
                var loaded = handle.WaitForCompletion();

                if (loaded != null)
                {
                    prefab = loaded;
                    Log.LogInfo($"[AP] Loaded podium art from '{key}'.");
                    return true;
                }
            }
            catch (System.Exception e)
            {
                Log.LogWarning($"[AP] Addressables key '{key}' failed: {e.GetType().Name}");
            }
        }

        prefabUnavailable = true;
        Log.LogWarning("[AP] No podium art available - tried " + string.Join(", ", PodiumKeys));
        return false;
    }

    internal static GameObject Spawn(EquipmentType family, Vector3 position, bool received)
    {
        if (!EnsurePrefab())
        {
            return null;
        }

        if (staging == null)
        {
            staging = new GameObject("AP Pedestal Staging");
            staging.SetActive(false);
            Object.DontDestroyOnLoad(staging);
        }

        // Into the inactive staging parent first, so nothing on the prefab wakes before it's safe.
        var plinth = Object.Instantiate(prefab, staging.transform);
        ApplyLitState(plinth, received);
        Strip(plinth);

        plinth.name = $"AP Pedestal - {family}";
        plinth.transform.SetParent(null, worldPositionStays: false);
        plinth.transform.position = position;
        plinth.SetActive(true);

        spawned.Add(plinth);
        byFamily[family] = plinth;

        ConfigureIcon(plinth, family, received);

        return plinth;
    }

    internal static void SetReceived(EquipmentType family, bool received)
    {
        if (!byFamily.TryGetValue(family, out var plinth) || plinth == null)
        {
            return;
        }

        ApplyLitState(plinth, received);
        ConfigureIcon(plinth, family, received);
    }

    // Must run before Strip, since these references live on the component Strip removes.
    private static void ApplyLitState(GameObject plinth, bool received)
    {
        // By child name, because Strip destroys Interaction_WeaponSelectionPodium and this still
        // runs for a family arriving mid-session.
        foreach (var child in plinth.GetComponentsInChildren<Transform>(includeInactive: true))
        {
            switch (child.name)
            {
                case "PodiumOn":
                    child.gameObject.SetActive(received);
                    break;

                case "PodiumOff":
                    child.gameObject.SetActive(!received);
                    break;

                // Sized for a dark dungeon; in the daylit base a row of them merges into one blob.
                case "Lighting":
                    child.gameObject.SetActive(false);
                    break;
            }
        }
    }

    // The clone must not offer a weapon, react to the player, or delete itself.
    private static void Strip(GameObject plinth)
    {
        foreach (var interaction in plinth.GetComponentsInChildren<Interaction>(includeInactive: true))
        {
            if (interaction != null)
            {
                Object.Destroy(interaction);
            }
        }

        foreach (var collider in plinth.GetComponentsInChildren<Collider2D>(includeInactive: true))
        {
            if (collider != null)
            {
                Object.Destroy(collider);
            }
        }
    }

    // Drives the prefab's own InventoryItemIcon, since an extra renderer would sit hidden behind it.
    private static void ConfigureIcon(GameObject plinth, EquipmentType family, bool received)
    {
        Sprite sprite = null;
        try
        {
            var data = EquipmentManager.GetEquipmentData(family);

            // WorldSprite is what Interaction_WeaponSelectionPodium.GetIcon() returns at runtime.
            // The prefab's Icon_Weapon_Sword placeholder wouldn't match the weapon shop.
            sprite = data?.WorldSprite ?? data?.UISprite;
        }
        catch (System.Exception e)
        {
            Log.LogWarning($"[AP] No icon for '{family}': {e.GetType().Name}");
        }

        foreach (var renderer in plinth.GetComponentsInChildren<SpriteRenderer>(includeInactive: true))
        {
            switch (renderer.gameObject.name)
            {
                case "InventoryItemIcon":
                    if (sprite != null)
                    {
                        renderer.sprite = sprite;
                    }

                    renderer.color = received ? Color.white : NotReceivedTint;
                    break;

                case "Lock Icon":
                    renderer.gameObject.SetActive(!received);
                    break;

                // The shop's better/worse arrow has nothing to compare against here.
                case "WeaponCompare":
                    renderer.gameObject.SetActive(false);
                    break;
            }
        }
    }

    internal static void Clear()
    {
        foreach (var plinth in spawned)
        {
            if (plinth != null)
            {
                Object.Destroy(plinth);
            }
        }

        spawned.Clear();
        byFamily.Clear();
    }
}
