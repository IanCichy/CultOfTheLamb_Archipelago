using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb;

// Sends checks to the server and announces them.
// Drops checks the server already has. Services re-derive every check from the save on connect.
internal static class CheckSender
{
    internal static void Send(ArchipelagoSession session, IReadOnlyList<long> checkIds)
    {
        if (session == null || checkIds == null || checkIds.Count == 0)
        {
            return;
        }

        // Filled from the Connected packet's checked_locations before services register.
        var alreadyChecked = session.Locations.AllLocationsChecked;
        var pending = checkIds.Where(id => !alreadyChecked.Contains(id)).ToArray();

        if (pending.Length == 0)
        {
            Log.LogInfo($"[AP] {checkIds.Count} check(s) already recorded by the server - "
                + "not resending.");
            return;
        }

        // Async: the sync overload blocks the main thread until the socket sends.
        // The fault continuation logs a failed send instead of losing it silently.
        session.Locations.CompleteLocationChecksAsync(pending).ContinueWith(
            task => Log.LogError($"[AP] Failed to send {pending.Length} check(s): "
                + $"{task.Exception?.GetBaseException().Message}"),
            TaskContinuationOptions.OnlyOnFaulted);

        CheckNotifier.Announce(session, pending);
    }

    internal static void Send(ArchipelagoSession session, long checkId)
    {
        Send(session, new[] { checkId });
    }
}
