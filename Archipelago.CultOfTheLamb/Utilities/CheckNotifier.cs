using System.Collections.Generic;
using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb;

// Popups for sent checks: the item and who gets it, else the location.
// Several checks at once show as one count popup.
internal static class CheckNotifier
{
    private const string Game = "Cult of the Lamb";

    // Null while disconnected. Popups name the location until a check is scouted.
    internal static ScoutCache Scouts;

    internal static void Announce(ArchipelagoSession session, IReadOnlyList<long> checkIds)
    {
        if (session == null || checkIds == null || checkIds.Count == 0)
        {
            return;
        }

        if (checkIds.Count == 1)
        {
            // The sent color. No item type uses it.
            ApNotification.Show(
                Describe(session, checkIds[0]), NotificationBase.Flair.Positive, ApColors.Sent);
            return;
        }

        // A burst is almost always a reconnect catching up. Info color.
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

    // Falls back to the id when the datapackage lookup fails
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
