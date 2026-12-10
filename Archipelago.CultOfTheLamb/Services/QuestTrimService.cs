using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace Archipelago.CultOfTheLamb.Services;

// Trims the follower quest pool with modes rather than a switch, since quests are the main source
// of loyalty XP (FollowerBrain.AddAdoration(AdorationActions.Quest)). The lever is
// Quests.RemovedQuests, the first filter in Quests.GetQuest's eligibility loop (DcplIdx 5a).
internal class QuestTrimService : IService
{
    // Matches worlds/cult_of_the_lamb/options.py VanillaFollowerQuests.
    internal const int Unchanged = 0;
    internal const int ThinTrickle = 1;
    internal const int StoryOnly = 2;
    internal const int None = 3;

    private readonly int mode;

    // Non-null means we have edited RemovedQuests and owe a restore.
    private List<int> originalRemoved;

    private int keptCount;

    internal QuestTrimService(int mode)
    {
        this.mode = mode;
    }

    public void Register()
    {
        var questsAll = Traverse.Create(typeof(Quests)).Field("QuestsAll").GetValue<List<ObjectivesData>>();
        var removed = Traverse.Create(typeof(Quests)).Field("RemovedQuests").GetValue<List<int>>();
        var storyQuests = Traverse.Create(typeof(Quests)).Field("StoryQuests").GetValue<List<int>>();

        if (questsAll == null || removed == null)
        {
            // A renamed field lands here. A quieter quest log isn't worth a broken one.
            Log.LogWarning("[AP] Could not reach Quests.QuestsAll / Quests.RemovedQuests - "
                + "vanilla follower quests are unchanged this session.");
            return;
        }

        originalRemoved = new List<int>(removed);

        var keep = BuildKeepSet(questsAll, storyQuests);
        keptCount = keep.Count;

        // Mutated in place. Cached references to the list still see the change.
        for (var i = 0; i < questsAll.Count; i++)
        {
            if (!keep.Contains(i) && !removed.Contains(i))
            {
                removed.Add(i);
            }
        }

        Log.LogInfo($"[AP] Vanilla follower quests trimmed ({ModeName(mode)}): "
            + $"{keptCount} of {questsAll.Count} kept, RemovedQuests now holds {removed.Count} "
            + $"(was {originalRemoved.Count}).");
    }

    public void Unregister()
    {
        if (originalRemoved == null)
        {
            return;
        }

        // Quests is static for the whole process. Without this the trim outlives the session.
        var removed = Traverse.Create(typeof(Quests)).Field("RemovedQuests").GetValue<List<int>>();
        if (removed != null)
        {
            removed.Clear();
            removed.AddRange(originalRemoved);
            Log.LogInfo($"[AP] Vanilla follower quests restored ({removed.Count} removed "
                + "by the game's own defaults).");
        }

        originalRemoved = null;
    }

    // The quest indices to keep for the seed's mode
    // storyQuests are the story chains, kept in every mode but none
    private HashSet<int> BuildKeepSet(List<ObjectivesData> questsAll, List<int> storyQuests)
    {
        var keep = new HashSet<int>();
        if (mode == None)
        {
            return keep;
        }

        // Kept explicitly: GetNewStory -> GetQuest needs the quest in the list, and RemovedQuests nulls it
        if (storyQuests != null)
        {
            keep.UnionWith(storyQuests);
        }

        if (mode == StoryOnly)
        {
            return keep;
        }

        // ThinTrickle adds rituals and item collections, matched by type (indices shift with game updates)
        // Objectives_CollectItem pays out an item on turn-in (interaction_FollowerInteraction (:618))
        for (var i = 0; i < questsAll.Count; i++)
        {
            if (questsAll[i] is Objectives_PerformRitual or Objectives_CollectItem)
            {
                keep.Add(i);
            }
        }

        return keep;
    }

    private static string ModeName(int value) => value switch
    {
        Unchanged => "unchanged",
        ThinTrickle => "thin trickle",
        StoryOnly => "story only",
        None => "none",
        _ => $"unknown ({value})",
    };

    internal string DescribeState()
    {
        if (originalRemoved == null)
        {
            return $"Quest trim: mode {ModeName(mode)}, but the game's quest table could not be "
                + "reached - vanilla quests are unchanged.";
        }

        var removed = Traverse.Create(typeof(Quests)).Field("RemovedQuests").GetValue<List<int>>();
        var questsAll = Traverse.Create(typeof(Quests)).Field("QuestsAll").GetValue<List<ObjectivesData>>();

        var breakdown = questsAll == null
            ? "quest table unreadable"
            : string.Join(", ", questsAll
                .Where(q => q != null)
                .GroupBy(q => q.GetType().Name)
                .OrderByDescending(g => g.Count())
                .Select(g => $"{g.Count()} {g.Key}"));

        return $"Quest trim: mode {ModeName(mode)}. QuestsAll={questsAll?.Count ?? -1}, "
            + $"kept={keptCount}, "
            + $"RemovedQuests={removed?.Count ?? -1} (was {originalRemoved.Count}). "
            + $"Table: {breakdown}.";
    }
}
