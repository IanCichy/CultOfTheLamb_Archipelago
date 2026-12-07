using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb;

// Services that derive checks from save state re-derive on every connect, which catches up progress
// made while disconnected but also re-sends checks from sessions ago, popping a notification for
// each. Filtering here leaves each service free to re-derive bluntly. This is not the same as a
// service's own "already sent" flags, which only cover repeat polls within one session.
internal static class CheckSender
{
    internal static void Send(ArchipelagoSession session, IReadOnlyList<long> checkIds)
    {
        if (session == null || checkIds == null || checkIds.Count == 0)
        {
            return;
        }

        // Populated from the Connected packet's checked_locations, so it's already accurate by
        // the time services register.
        var alreadyChecked = session.Locations.AllLocationsChecked;
        var pending = checkIds.Where(id => !alreadyChecked.Contains(id)).ToArray();

        if (pending.Length == 0)
        {
            Log.LogInfo($"[AP] {checkIds.Count} check(s) already recorded by the server - "
                + "not resending.");
            return;
        }

        // Async because the synchronous overload parks the caller on a Task.Wait until the socket
        // sender dequeues, and most calls here are on the Unity main thread. Dropping the Task
        // instead of attaching the faulted continuation would turn a send failure into an
        // unobserved exception, so a check could silently never land.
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
