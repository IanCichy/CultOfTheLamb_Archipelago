using Archipelago.MultiClient.Net;

namespace Archipelago.CultOfTheLamb.Services;

// Sends a check for each of the first N Followers recruited. FollowerManager.OnFollowerAdded is
// the single funnel and a public static event, so no Harmony patch is needed.
// FollowerRecruit.OnRecruitFinalised is the wrong hook: it fires mid animation, before the
// Follower is in the list, so the count sticks one behind. The count comes from save state, so it
// survives reconnects and catches up recruits made while disconnected.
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

    // Backstop for the paths that write Followers directly instead of going through AddFollower,
    // so OnFollowerAdded never fires. CheatConsole does this.
    internal void Tick()
    {
        var recruited = CountEverRecruited();
        if (recruited > highestSent)
        {
            SendChecksUpTo(recruited);
        }
    }

    // Living flock plus the dead. Followers_Recruit is excluded because it is the queue of
    // Followers not yet indoctrinated, and the dead count so a plague can't strand a milestone.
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

        // The full 1..N range every time. CheckSender drops whatever the server already has, so
        // this can stay a blunt re-derivation without re-announcing old milestones on connect.
        CheckSender.Send(session, checkIds);
    }
}
