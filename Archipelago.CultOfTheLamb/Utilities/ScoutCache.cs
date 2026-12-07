using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;

namespace Archipelago.CultOfTheLamb;

// One scout for everything on connect, since scouting per check would make the popup async. No
// hints are created, so the player's hint points aren't spent on labels. Callers must handle a miss
// from a check done before the scout returns.
internal class ScoutCache
{
    private readonly ArchipelagoSession session;
    private readonly string game;

    // Written from a background thread and read from the main thread, so it's swapped wholesale:
    // a reference assignment is atomic, an Add is not.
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

    // Already-checked locations are skipped, since nothing reads their items.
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

            // Built off the current map so a later partial scout doesn't drop earlier results.
            var merged = new Dictionary<long, ScoutedCheck>(scouted);

            foreach (var entry in task.Result)
            {
                var item = entry.Value;
                merged[entry.Key] = new ScoutedCheck
                {
                    ItemName = item.ItemName,
                    Flags = item.Flags,
                    // Alias falls back to the slot name, so this is never empty.
                    PlayerName = item.Player.Alias,
                    Game = item.ItemGame,
                    ForLocalPlayer = item.Player.Slot == session.ConnectionInfo.Slot,
                };
            }

            scouted = merged;
            Log.LogInfo($"[AP] Scouted {merged.Count} location(s) for item names.");
        });
    }

    // The lookup needs the datapackage, and a missing name is no reason to lose a notification.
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
