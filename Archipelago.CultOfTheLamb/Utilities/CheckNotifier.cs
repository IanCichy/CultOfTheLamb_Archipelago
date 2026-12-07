using System.Collections.Generic;
using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb;

// Popups lead with the item and who gets it, since the player already knows what they just did.
// Batched because milestone catch-up can send a dozen checks at once on every reconnect.
internal static class CheckNotifier
{
    private const string Game = "Cult of the Lamb";

    // Null until the scout lands, and the popups then name the location instead
    internal static ScoutCache Scouts;

    internal static void Announce(ArchipelagoSession session, IReadOnlyList<long> checkIds)
    {
        if (session == null || checkIds == null || checkIds.Count == 0)
        {
            return;
        }

        if (checkIds.Count == 1)
        {
            // Green means a send, and no item type is green, so it never reads as a receive
            ApNotification.Show(
                Describe(session, checkIds[0]), NotificationBase.Flair.Positive, ApColors.Sent);
            return;
        }

        // A burst of checks is almost always a reconnect catching up, so it uses the info color
        ApNotification.Show($"Sent {checkIds.Count} checks",
            NotificationBase.Flair.Positive, ApColors.Info);
    }

    private static string Describe(ArchipelagoSession session, long checkId)
    {
        var location = LocationName(session, checkId);

        if (Scouts == null || !Scouts.TryGet(checkId, out var scouted))
        {
            return $"Checked {location}";
        }

        var item = string.IsNullOrEmpty(scouted.ItemName)
            ? "an item"
            : ApColors.Tint(scouted.ItemName, ApColors.HexForItem(scouted.Flags));

        var headline = scouted.ForLocalPlayer
            ? $"Sent yourself {item}"
            : $"Sent {item} to " + ApColors.Tint(scouted.PlayerName, ApColors.InfoHex);

        return $"{headline}\n{ApColors.Sanitize(location)}";
    }

    // The lookup needs the datapackage, so it can fail and falls back to the id
    private static string LocationName(ArchipelagoSession session, long checkId)
    {
        if (Scouts != null)
        {
            return Scouts.LocationName(checkId);
        }

        try
        {
            var name = session.Locations.GetLocationNameFromId(checkId, Game);
            return string.IsNullOrEmpty(name) ? $"location {checkId}" : name;
        }
        catch
        {
            return $"location {checkId}";
        }
    }
}
