using System.Collections.Generic;
using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb;

/// <summary>
/// Shows an in-game popup when checks are sent.
/// </summary>
/// <remarks>
/// The game gives no feedback of its own for an outgoing check. Receiving items at least
/// produces the game's own pickup banners, but sending was entirely silent.
///
/// The popup leads with the item and who gets it, not the location: the location is what the
/// player just did and already knows. The location still gets a second line.
///
/// Batched, because milestone catch-up can send a dozen checks in one call, and does on every
/// reconnect.
/// </remarks>
internal static class CheckNotifier
{
    private const string Game = "Cult of the Lamb";

    // What the multiworld put at each location. Null before it lands, and the popups then name
    // the location instead
    internal static ScoutCache Scouts;

    internal static void Announce(ArchipelagoSession session, IReadOnlyList<long> checkIds)
    {
        if (session == null || checkIds == null || checkIds.Count == 0)
        {
            return;
        }

        if (checkIds.Count == 1)
        {
            // Green means a send, and no item type is green, so it never reads as a receive. The
            // item name inside still carries its own type colour.
            ApNotification.Show(
                Describe(session, checkIds[0]), NotificationBase.Flair.Positive, ApColors.Sent);
            return;
        }

        // The info colour for a batch, matching the catch-up and warning slot. A burst of
        // checks is almost always a reconnect catching up rather than something you just did.
        ApNotification.Show($"Sent {checkIds.Count} checks",
            NotificationBase.Flair.Positive, ApColors.Info);
    }

    // One check, as two lines: what went where, then which check it was. Falls back to the
    // location alone whenever the scout hasn't answered yet
    private static string Describe(ArchipelagoSession session, long checkId)
    {
        var location = LocationName(session, checkId);

        if (Scouts == null || !Scouts.TryGet(checkId, out var scouted))
        {
            return $"Checked {location}";
        }

        // Tinted by what the item is, so even a send says whether it mattered
        var item = string.IsNullOrEmpty(scouted.ItemName)
            ? "an item"
            : ApColors.Tint(scouted.ItemName, ApColors.HexForItem(scouted.Flags));

        var headline = scouted.ForLocalPlayer
            ? $"Sent yourself {item}"
            : $"Sent {item} to " + ApColors.Tint(scouted.PlayerName, ApColors.InfoHex);

        return $"{headline}\n{ApColors.Sanitize(location)}";
    }

    // The lookup needs the datapackage, so it can fail. Falls back to the id, which is still
    // worth something in a bug report, rather than throwing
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
