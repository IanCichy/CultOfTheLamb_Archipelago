using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb.Services;

// Sends a check for each of the first N Followers recruited, counted from the save.
// Listens to FollowerManager.OnFollowerAdded, a public static event.
// Not FollowerRecruit.OnRecruitFinalised: it fires before the Follower is in the list.
internal class FollowerMilestoneService : IService
{
    private readonly ArchipelagoSession session;
    private readonly long locationBaseId;
    private readonly int locationCount;

    internal FollowerMilestoneService(ArchipelagoSession session, long locationBaseId, int locationCount)
    {
        this.session = session;
        this.locationBaseId = locationBaseId;
        this.locationCount = locationCount;
    }

    public void Register()
    {
        FollowerManager.OnFollowerAdded += HandleFollowerAdded;
        SendChecksUpTo(CountEverRecruited());
        Log.LogInfo($"[AP] Follower milestones active: {locationCount} location(s) "
            + $"from id {locationBaseId}.");
    }

    public void Unregister()
    {
        FollowerManager.OnFollowerAdded -= HandleFollowerAdded;
        highestSent = 0;
    }

    private void HandleFollowerAdded(int followerId)
    {
        SendChecksUpTo(CountEverRecruited());
    }

    // Catches paths that write Followers directly and never fire OnFollowerAdded, like CheatConsole.
    internal void Tick()
    {
        var recruited = CountEverRecruited();
        if (recruited > highestSent)
        {
            SendChecksUpTo(recruited);
        }
    }

    // Living Followers plus the dead. A plague can't take a milestone back.
    // Followers_Recruit is left out. It's the queue of Followers not yet indoctrinated.
    private static int CountEverRecruited()
    {
        var dataManager = DataManager.Instance;
        if (dataManager == null)
        {
            return 0;
        }

        var living = dataManager.Followers?.Count ?? 0;
        var dead = dataManager.Followers_Dead?.Count ?? 0;
        return living + dead;
    }

    private int highestSent;

    private void SendChecksUpTo(int recruited)
    {
        if (recruited <= 0)
        {
            return;
        }

        var highest = recruited < locationCount ? recruited : locationCount;
        if (highest <= highestSent)
        {
            return;
        }

        var checkIds = new long[highest];
        for (var i = 0; i < highest; i++)
        {
            checkIds[i] = locationBaseId + i;
        }

        highestSent = highest;
        Log.LogInfo($"[AP] {recruited} Follower(s) ever recruited "
            + $"(living {DataManager.Instance?.Followers?.Count ?? 0}, "
            + $"dead {DataManager.Instance?.Followers_Dead?.Count ?? 0}) "
            + $"- sending milestone checks 1-{highest}.");

        // The full 1..N range every time. CheckSender drops whatever the server already has.
        CheckSender.Send(session, checkIds);
    }
}
