using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;

namespace Archipelago.CultOfTheLamb;

// Item names for this seed's locations, from one scout on connect.
// Scouting creates no hints and spends no hint points.
// A check done before the scout returns is a miss.
internal class ScoutCache
{
    private readonly ArchipelagoSession session;
    private readonly string game;

    // Written off the main thread and read on it. Swapped whole, never added to.
    private Dictionary<long, ScoutedCheck> scouted = new();

    internal ScoutCache(ArchipelagoSession session, string game)
    {
        this.session = session;
        this.game = game;
    }

    internal class ScoutedCheck
    {
        internal string ItemName;
        internal ItemFlags Flags;
        internal string PlayerName;
        internal string Game;
        internal bool ForLocalPlayer;
    }

    internal bool TryGet(long locationId, out ScoutedCheck check) =>
        scouted.TryGetValue(locationId, out check);

    // Scouts every unchecked location.
    internal void ScoutAll()
    {
        long[] ids;
        try
        {
            ids = session.Locations.AllMissingLocations?.ToArray() ?? Array.Empty<long>();
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't list locations to scout: {e.Message}");
            return;
        }

        Scout(ids);
    }

    internal void Scout(IReadOnlyCollection<long> locationIds)
    {
        if (locationIds == null || locationIds.Count == 0)
        {
            return;
        }

        var ids = locationIds.Distinct().ToArray();

        session.Locations.ScoutLocationsAsync(ids).ContinueWith(task =>
        {
            if (task.IsFaulted || task.Result == null)
            {
                Log.LogWarning("[AP] Could not scout locations - notifications and shop panels "
                    + "will name the check instead of the item: "
                    + task.Exception?.GetBaseException().Message);
                return;
            }

            // A copy of the current map. A later partial scout keeps earlier results.
            var merged = new Dictionary<long, ScoutedCheck>(scouted);

            foreach (var entry in task.Result)
            {
                var item = entry.Value;
                merged[entry.Key] = new ScoutedCheck
                {
                    ItemName = item.ItemName,
                    Flags = item.Flags,
                    // Alias falls back to the slot name.
                    PlayerName = item.Player.Alias,
                    Game = item.ItemGame,
                    ForLocalPlayer = item.Player.Slot == session.ConnectionInfo.Slot,
                };
            }

            scouted = merged;
            Log.LogInfo($"[AP] Scouted {merged.Count} location(s) for item names.");
        });
    }

    // Falls back to the id when the datapackage lookup fails
    internal string LocationName(long locationId)
    {
        try
        {
            var name = session.Locations.GetLocationNameFromId(locationId, game);
            return string.IsNullOrEmpty(name) ? $"check {locationId}" : name;
        }
        catch
        {
            return $"check {locationId}";
        }
    }
}
