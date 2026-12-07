using System.Collections.Generic;
using Archipelago.CultOfTheLamb.UI;
using BepInEx.Configuration;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Services;

// A row of podiums per equipment pool showing which families Archipelago has granted, plus the
// collection book. The only randomized system with no native screen anywhere in the game: the
// weapon and curse wheels are in-run only and read the transient pool, and there is no
// PlayerFoundWeapons to mirror how PlayerFoundTrinkets backs the tarot collection. Nothing is
// written to save data, so a save that stops using this mod is unchanged.
internal class EquipmentDisplayService : IService
{
    private readonly EquipmentPoolService weapons;
    private readonly EquipmentPoolService curses;

    private readonly ConfigEntry<bool> enabled;
    private readonly ConfigEntry<bool> bookEnabled;
    private readonly ConfigEntry<float> spacing;

    // Three independent anchors, not one origin the rest are measured from. Chained, the curse row
    // and the book moved whenever the weapon row changed length, differing per seed
    private readonly ConfigEntry<float> weaponX;
    private readonly ConfigEntry<float> weaponY;
    private readonly ConfigEntry<float> curseX;
    private readonly ConfigEntry<float> curseY;
    private readonly ConfigEntry<float> bookX;
    private readonly ConfigEntry<float> bookY;

    // The Teleport curses arrive with the Woolhaven-only Curses_Teleport sermon upgrade rather than
    // through the curse pool, so leaving them off the row would hide a family they can earn
    private readonly bool showTeleport;

    private bool teleportShown;

    private readonly Dictionary<EquipmentType, bool> shown = new();

    private bool placed;

    // What the config said when we placed, so a mid-session toggle is noticed
    private bool pedestalsPlaced;
    private bool bookPlaced;

    internal EquipmentDisplayService(
        EquipmentPoolService weapons,
        EquipmentPoolService curses,
        ConfigEntry<bool> enabled,
        ConfigEntry<bool> bookEnabled,
        ConfigEntry<float> spacing,
        ConfigEntry<float> weaponX,
        ConfigEntry<float> weaponY,
        ConfigEntry<float> curseX,
        ConfigEntry<float> curseY,
        ConfigEntry<float> bookX,
        ConfigEntry<float> bookY,
        bool showTeleport)
    {
        this.weapons = weapons;
        this.curses = curses;
        this.enabled = enabled;
        this.bookEnabled = bookEnabled;
        this.spacing = spacing;
        this.weaponX = weaponX;
        this.weaponY = weaponY;
        this.curseX = curseX;
        this.curseY = curseY;
        this.bookX = bookX;
        this.bookY = bookY;
        this.showTeleport = showTeleport;
    }

    private static bool TeleportReceived() =>
        UpgradeSystem.GetUnlocked(UpgradeSystem.Type.Curses_Teleport);

    public void Register()
    {
    }

    public void Unregister()
    {
        EquipmentPedestal.Clear();
        CollectionBook.Clear();
        shown.Clear();
        placed = false;
    }

    // Polled rather than driven by a scene-load event, so it re-places itself without needing to
    // know which path rebuilt the base
    internal void Tick()
    {
        // Either display alone is reason to run. The book is useful with no equipment randomized.
        if (!enabled.Value && !bookEnabled.Value)
        {
            if (placed)
            {
                Unregister();
            }

            return;
        }

        if (!InBase())
        {
            // The podiums go with the base scene. Drop references rather than re-tint dead ones.
            if (placed)
            {
                Unregister();
            }

            // Out here is the only place a lectern exists to copy. One stands beside every tarot
            // shop and vendor, and the base has none.
            if (bookEnabled.Value)
            {
                CollectionBook.TryAdoptFromScene();
            }

            return;
        }

        // A toggle flipped since we placed. The early-out above only fires when both are off, so
        // without this, unticking the podiums while the book is on left them standing.
        if (placed && (pedestalsPlaced != enabled.Value || bookPlaced != bookEnabled.Value))
        {
            Unregister();
            return;
        }

        if (!placed)
        {
            Place();
            return;
        }

        Refresh();
    }

    private static bool InBase()
    {
        if (PlayerFarming.Instance == null || DataManager.Instance == null)
        {
            return false;
        }

        var location = PlayerFarming.Location;
        return location == FollowerLocation.Base || location == FollowerLocation.Church;
    }

    // Only a pool the seed randomizes is placed, an empty one would be locked podiums for nothing
    private void Place()
    {
        var curseOrigin = new Vector3(curseX.Value, curseY.Value, 0f);

        if (enabled.Value)
        {
            PlaceGroup(weapons, new Vector3(weaponX.Value, weaponY.Value, 0f));
        }

        var curseCount = enabled.Value ? PlaceGroup(curses, curseOrigin) : 0;

        // The pool check keeps a seed that randomizes no equipment from getting a lone Teleport
        // podium. This service always registers, since the book needs it even with no pools.
        if (enabled.Value && showTeleport && (weapons != null || curses != null))
        {
            teleportShown = TeleportReceived();
            EquipmentPedestal.Spawn(
                EquipmentType.Teleport,
                curseOrigin + new Vector3(curseCount * spacing.Value, 0f, 0f),
                teleportShown);
        }

        PlaceBook();

        placed = true;
        pedestalsPlaced = enabled.Value;
        bookPlaced = bookEnabled.Value;
        Log.LogInfo($"[AP] Equipment displays placed - {EquipmentPedestal.Count} podium(s), "
            + $"{CollectionBook.Count} book(s).");
    }

    private void PlaceBook()
    {
        if (!bookEnabled.Value)
        {
            return;
        }

        var position = new Vector3(bookX.Value, bookY.Value, 0f);

        if (CollectionBook.Spawn(position) != null)
        {
            Log.LogInfo($"[AP] Collection book placed at ({position.x:0.##}, {position.y:0.##}).");
        }
    }

    private int PlaceGroup(EquipmentPoolService pool, Vector3 origin)
    {
        if (pool == null)
        {
            return 0;
        }

        var families = pool.Managed;
        if (families == null || families.Count == 0)
        {
            return 0;
        }

        var index = 0;
        foreach (var family in families)
        {
            var received = pool.IsGranted(family);
            EquipmentPedestal.Spawn(
                family, origin + new Vector3(index * spacing.Value, 0f, 0f), received);

            shown[family] = received;
            index++;
        }

        return index;
    }

    private void Refresh()
    {
        RefreshPool(weapons);
        RefreshPool(curses);

        if (showTeleport)
        {
            var received = TeleportReceived();
            if (received != teleportShown)
            {
                teleportShown = received;
                EquipmentPedestal.SetReceived(EquipmentType.Teleport, received);
            }
        }
    }

    private void RefreshPool(EquipmentPoolService pool)
    {
        if (pool == null)
        {
            return;
        }

        foreach (var family in pool.Managed)
        {
            var received = pool.IsGranted(family);
            if (shown.TryGetValue(family, out var was) && was == received)
            {
                continue;
            }

            shown[family] = received;
            EquipmentPedestal.SetReceived(family, received);
        }
    }
}
