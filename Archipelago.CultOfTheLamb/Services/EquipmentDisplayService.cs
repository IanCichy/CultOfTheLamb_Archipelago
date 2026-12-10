using System.Collections.Generic;
using Archipelago.CultOfTheLamb.UI;
using BepInEx.Configuration;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Services;

// Places a row of podiums per equipment pool in the base, showing which families Archipelago has granted.
// Also places the collection book.
// Nothing is written to save data.
internal class EquipmentDisplayService : IService
{
    private readonly EquipmentPoolService weapons;
    private readonly EquipmentPoolService curses;

    private readonly ConfigEntry<bool> enabled;
    private readonly ConfigEntry<bool> bookEnabled;
    private readonly ConfigEntry<float> spacing;

    // Three separate anchors. One row's length doesn't move the others
    private readonly ConfigEntry<float> weaponX;
    private readonly ConfigEntry<float> weaponY;
    private readonly ConfigEntry<float> curseX;
    private readonly ConfigEntry<float> curseY;
    private readonly ConfigEntry<float> bookX;
    private readonly ConfigEntry<float> bookY;

    // Shows a Teleport podium. Those curses come from the Woolhaven-only Curses_Teleport sermon
    // upgrade, not the curse pool.
    private readonly bool showTeleport;

    private bool teleportShown;

    private readonly Dictionary<EquipmentType, bool> shown = new();

    private bool placed;

    // The config at placement, to notice a mid-session toggle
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

    // Polled. Re-places itself however the base was rebuilt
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

            // Only out here is there a lectern to copy.
            // One stands beside every tarot shop and vendor, and the base has none.
            if (bookEnabled.Value)
            {
                CollectionBook.TryAdoptFromScene();
            }

            return;
        }

        // A toggle flipped since placing. The early-out above only covers both being off.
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

    // Only pools the seed randomizes get podiums
    private void Place()
    {
        var curseOrigin = new Vector3(curseX.Value, curseY.Value, 0f);

        if (enabled.Value)
        {
            PlaceGroup(weapons, new Vector3(weaponX.Value, weaponY.Value, 0f));
        }

        var curseCount = enabled.Value ? PlaceGroup(curses, curseOrigin) : 0;

        // No lone Teleport podium when no equipment is randomized.
        // This service always registers, for the book.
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
