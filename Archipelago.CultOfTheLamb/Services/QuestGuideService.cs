using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Archipelago.MultiClient.Net;
using HarmonyLib;
using I2.Loc;
using Newtonsoft.Json.Linq;

namespace Archipelago.CultOfTheLamb.Services;

// Matches ObjectiveGuidePinning in options.py.
internal enum GuideHudMode
{
    Off = 0,
    GoalOnly = 1,
    Everything = 2,
}

// The ObjectiveManager and I2 work lives on the service, so a new line only needs a probe and a
// sentence.
internal sealed class QuestGuideEntry
{
    // Cast from an int well past the enum's 148 real members. Stable forever, because it is the
    // identity written into the player's save and the tail of the I2 term key.
    internal Objectives.CustomQuestTypes QuestType { get; }

    // Must match what the game computes, $"Objectives/Custom/{CustomQuestType}", where an unnamed
    // enum value ToString()s to its number, or the line renders blank.
    internal string TermKey => "Objectives/Custom/" + (int)QuestType;

    internal string GroupId { get; }

    internal string DebugName { get; }

    // Current may exceed Target, and the service clamps
    internal Func<(int Current, int Target)> Progress { get; }

    // Must contain no braces
    internal Func<int, int, string> BuildText { get; }

    internal QuestGuideEntry(
        int questTypeId,
        string groupId,
        string debugName,
        Func<(int Current, int Target)> progress,
        Func<int, int, string> buildText)
    {
        QuestType = (Objectives.CustomQuestTypes)questTypeId;
        GroupId = groupId;
        DebugName = debugName;
        Progress = progress;
        BuildText = buildText;
    }
}

// Puts an Archipelago checklist into the game's quest log, since the normal log never mentions the
// win condition or which check blocks are on. Lines are Objectives_Custom with an out-of-range
// quest type (DcplIdx 5a): a new objective class wouldn't save, and the int saves fine and marks
// the line as ours.
internal class QuestGuideService : IService
{
    // Teardown sweeps by prefix, so a group renamed in a future version still gets cleaned out of
    // old saves.
    internal const string GroupPrefix = "Archipelago/Objectives/";

    internal const string GoalGroupId = GroupPrefix + "GroupTitles/Goal";
    internal const string ChecklistGroupId = GroupPrefix + "GroupTitles/Checklist";

    private const string GoalGroupTitle = "Archipelago - Goal";
    private const string ChecklistGroupTitle = "Archipelago - Checklist";

    // Append only: an id is the save-persisted identity of a line, so reusing one would relabel a
    // line in an existing save.
    private const int IdGoal = 9001;
    private const int IdRegions = 9002;
    private const int IdFollowers = 9003;
    private const int IdSermons = 9004;
    private const int IdDivineInspiration = 9005;
    private const int IdBuildings = 9006;
    private const int IdBroom = 9007;
    private const int IdSnailShrines = 9008;
    private const int IdTarotCards = 9009;
    private const int IdTarotShop = 9010;

    private readonly ArchipelagoSession session;
    private readonly GuideHudMode hudMode;
    private readonly List<QuestGuideEntry> entries;

    private void ForgetSave()
    {
        added = false;
        completed.Clear();
        lastProgress.Clear();
        registeredOnce.Clear();
    }

    private readonly HashSet<int> completed = new();

    private int lastSaveSlot = -1;
    private bool added;
    private bool refreshFallbackLogged;

    internal QuestGuideService(
        ArchipelagoSession session,
        GuideHudMode hudMode,
        int goal,
        int requiredCount,
        IReadOnlyList<string> regionOrder,
        IReadOnlyDictionary<string, object> slotData)
    {
        this.session = session;
        this.hudMode = hudMode;
        entries = BuildEntries(goal, requiredCount, regionOrder, slotData);
    }

    public void Register()
    {
        Log.LogInfo($"[AP] Objective guide active: {entries.Count} line(s), HUD mode {hudMode}.");
        // Everything else is idempotent and lives in Tick, so connecting from the main menu heals
        // itself once a save loads.
        Tick();
    }

    public void Unregister()
    {
        ForgetSave();
        lastSaveSlot = -1;
        lastSweptSlot = -1;

        // Teardown runs on the websocket thread, and this writes lists the main thread iterates.
        MainThreadQueue.Enqueue(SweepAll);
    }

    internal void Tick()
    {
        var dataManager = DataManager.Instance;
        if (dataManager == null || GameManager.GetInstance() == null)
        {
            added = false;
            return;
        }

        if (SaveSlot.Current != lastSaveSlot)
        {
            lastSaveSlot = SaveSlot.Current;
            ForgetSave();
        }

        // I2 comes up after the plugin does, so retry next tick.
        if (!I2Terms.Ready)
        {
            return;
        }

        RefreshCheckedSnapshot();

        // Register loops every language slot, so the const titles aren't rewritten every second.
        RegisterOnce(GoalGroupId, GoalGroupTitle);
        RegisterOnce(ChecklistGroupId, ChecklistGroupTitle);

        var textChanged = false;
        List<QuestGuideEntry> satisfied = null;

        foreach (var entry in entries)
        {
            var (current, target) = Probe(entry);
            if (target > 0 && current >= target)
            {
                (satisfied ??= new List<QuestGuideEntry>()).Add(entry);
            }

            // Compare numbers first, so a steady tick costs int comparisons, not string builds.
            if (lastProgress.TryGetValue(entry.TermKey, out var seen)
                && seen.Current == current && seen.Target == target)
            {
                continue;
            }
            lastProgress[entry.TermKey] = (current, target);

            if (!I2Terms.Register(entry.TermKey, entry.BuildText(current, target)))
            {
                continue;
            }

            textChanged = true;
        }

        if (!added)
        {
            EnsureObjectivesAdded(dataManager);
        }

        // Nothing of ours is tracked when pinning is off, and the pause-menu log rebuilds itself.
        if (textChanged && hudMode != GuideHudMode.Off)
        {
            RefreshTrackedText(dataManager);
        }

        if (satisfied != null)
        {
            CompleteSatisfiedEntries(satisfied);
        }
    }

    // AllLocationsChecked is scanned linearly and the checklist asks about ~200 ids, so hash once a
    // tick.
    private readonly HashSet<long> checkedSnapshot = new();

    private readonly Dictionary<string, (int Current, int Target)> lastProgress = new();

    private readonly HashSet<string> registeredOnce = new();

    private void RegisterOnce(string key, string text)
    {
        if (registeredOnce.Contains(key))
        {
            return;
        }

        if (I2Terms.Register(key, text))
        {
            registeredOnce.Add(key);
        }
    }

    private void RefreshCheckedSnapshot()
    {
        checkedSnapshot.Clear();

        var alreadyChecked = session?.Locations?.AllLocationsChecked;
        if (alreadyChecked != null)
        {
            checkedSnapshot.UnionWith(alreadyChecked);
        }
    }

    private (int Current, int Target) Probe(QuestGuideEntry entry)
    {
        try
        {
            var (current, target) = entry.Progress();
            return (Math.Max(0, Math.Min(current, target)), target);
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Objective guide could not read progress for {entry.DebugName}: {e.Message}");
            return (0, 0);
        }
    }

    // ------------------------------------------------------------------ adding

    private void EnsureObjectivesAdded(DataManager dataManager)
    {
        var present = new HashSet<Objectives.CustomQuestTypes>();
        foreach (var objective in AllOurObjectives(dataManager))
        {
            if (objective is Objectives_Custom custom)
            {
                present.Add(custom.CustomQuestType);
            }
        }

        // Goal group first, since ObjectiveManager.Add auto-tracks the first group when nothing
        // else is tracked (:399-402). OrderByDescending is stable, so order within a group holds.
        foreach (var entry in entries.OrderByDescending(e => e.GroupId == GoalGroupId))
        {
            if (present.Contains(entry.QuestType))
            {
                continue;
            }

            Add(entry);
        }

        added = true;

        // Add's auto-track isn't what we want past the first group, so state it explicitly, once.
        // If the player later evicts ours, they can re-pin from the quest log.
        if (hudMode != GuideHudMode.Everything)
        {
            Untrack(dataManager, ChecklistGroupId);
        }

        if (hudMode == GuideHudMode.Off)
        {
            Untrack(dataManager, GoalGroupId);
        }

        Log.LogInfo($"[AP] Objective guide added to save slot {lastSaveSlot} "
            + $"({entries.Count - present.Count} new line(s), {present.Count} already present).");
    }

    private void Add(QuestGuideEntry entry)
    {
        var objective = new Objectives_Custom(
            entry.GroupId, entry.QuestType, targetFollowerID: -1, questExpireDuration: -1f);

        // Index, Follower and TargetFollowerID all stay at -1, and all three matter (DcplIdx 5a).
        // Index: TailorMenu_Assign.cs:152 compares Index == 53 against every live objective.
        // Follower: ObjectivesData.Complete() spawns a follower turn-in when it isn't -1.
        // TargetFollowerID: Objectives_Custom.Text string.Formats the text, so a brace would throw.
        objective.FailLocked = true;
        objective.AutoRemoveQuestOnceComplete = false;

        ObjectiveManager.Add(objective, autoTrack: hudMode != GuideHudMode.Off && entry.GroupId == GoalGroupId);
    }

    private static void Untrack(DataManager dataManager, string groupId)
    {
        var uniqueId = UniqueGroupIdFor(dataManager, groupId);
        if (uniqueId != null)
        {
            ObjectiveManager.UntrackGroup(uniqueId);
        }
    }

    // ObjectiveManager.Add picks the UniqueGroupID, reusing one an existing objective with the same
    // GroupId has, so it is read back rather than chosen.
    private static string UniqueGroupIdFor(DataManager dataManager, string groupId) =>
        AllOurObjectives(dataManager)
            .FirstOrDefault(o => o.GroupId == groupId && !string.IsNullOrEmpty(o.UniqueGroupID))
            ?.UniqueGroupID;

    // ------------------------------------------------------------------ refreshing

    // UIObjective subscribes to this event and re-reads ObjectivesData.Text, which is exactly the
    // refresh a changed counter needs.
    private static readonly FieldInfo ObjectiveUpdatedEvent =
        AccessTools.Field(typeof(ObjectiveManager), "OnObjectiveUpdated");

    // Not ObjectiveManager.UpdateObjective: that runs TryComplete(), and
    // Objectives_Custom.CheckComplete() passes while ResultFollowerID == TargetFollowerID == -1, so
    // every line would tick itself off the moment its text changed.
    private void RefreshTrackedText(DataManager dataManager)
    {
        // LocalizeAll is language-change-sized work, so only use it if a game update renamed this.
        if (ObjectiveUpdatedEvent == null)
        {
            if (!refreshFallbackLogged)
            {
                refreshFallbackLogged = true;
                Log.LogWarning("[AP] Could not reach ObjectiveManager.OnObjectiveUpdated - "
                    + "falling back to a full re-localize for objective guide refreshes.");
            }

            LocalizationManager.LocalizeAll(true);
            return;
        }

        // A null handler means no UIObjective is enabled, so nothing is on screen. The I2 term is
        // already current and Objectives_Custom.Text reads it live.
        var handler = ObjectiveUpdatedEvent.GetValue(null) as ObjectiveManager.ObjectiveUpdated;
        if (handler == null)
        {
            return;
        }

        foreach (var objective in AllOurObjectives(dataManager))
        {
            handler(objective);
        }
    }

    // ------------------------------------------------------------------ completing

    private void CompleteSatisfiedEntries(IEnumerable<QuestGuideEntry> satisfied)
    {
        foreach (var entry in satisfied)
        {
            if (!completed.Add((int)entry.QuestType))
            {
                continue;
            }

            // Sets ResultFollowerID to -1, which equals our TargetFollowerID, so CheckComplete
            // passes and the game plays its own tick-box animation.
            ObjectiveManager.CompleteCustomObjective(entry.QuestType);
            Log.LogInfo($"[AP] Objective guide line complete: {entry.DebugName}.");
        }
    }

    // ------------------------------------------------------------------ teardown

    private static int lastSweptSlot = -1;

    // SweepAll is several full list scans, one over the unbounded CompletedObjectivesHistory, so a
    // player who never connects would pay that every second. Once per loaded save still cleans up
    // after a crash.
    internal static void SweepLoadedSaveOnce()
    {
        if (DataManager.Instance == null || GameManager.GetInstance() == null)
        {
            lastSweptSlot = -1;
            return;
        }

        if (SaveSlot.Current == lastSweptSlot)
        {
            return;
        }

        lastSweptSlot = SaveSlot.Current;
        SweepAll();
    }

    // DataManager.Objectives and friends are save-persisted, so without this a disconnect or crash
    // leaves Archipelago lines in a vanilla quest log forever. Static so the plugin can also run it
    // while disconnected.
    internal static void SweepAll()
    {
        var dataManager = DataManager.Instance;
        if (dataManager == null)
        {
            return;
        }

        var uniqueIds = AllOurObjectives(dataManager)
            .Select(o => o.UniqueGroupID)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct()
            .ToList();

        // Untrack first. UIObjectivesController.OnObjectiveRemoved has an empty body
        // (:315-317), so UntrackGroup is the only thing that takes the group off screen.
        foreach (var uniqueId in uniqueIds)
        {
            ObjectiveManager.UntrackGroup(uniqueId, ignoreQueue: true);
        }

        var removed = 0;
        removed += RemoveOurs(dataManager.Objectives);
        removed += RemoveOurs(dataManager.CompletedObjectives);
        removed += RemoveOurs(dataManager.FailedObjectives);
        removed += RemoveOurs(dataManager.DungeonObjectives);
        removed += RemoveOursFinalized(dataManager.CompletedObjectivesHistory);
        removed += RemoveOursFinalized(dataManager.FailedObjectivesHistory);

        // ObjectivesData.Complete() writes into CompletedObjectivesHistory, and the tracked-id list
        // keeps a UniqueGroupID whose objectives are now gone.
        dataManager.TrackedObjectiveGroupIDs?.RemoveAll(uniqueIds.Contains);

        if (removed > 0)
        {
            Log.LogInfo($"[AP] Swept {removed} Archipelago objective(s) out of the save.");
        }
    }

    private static bool IsOurs(string groupId) =>
        groupId != null && groupId.StartsWith(GroupPrefix, StringComparison.Ordinal);

    private static int RemoveOurs(List<ObjectivesData> list) =>
        list?.RemoveAll(o => o != null && IsOurs(o.GroupId)) ?? 0;

    private static int RemoveOursFinalized(List<ObjectivesDataFinalized> list) =>
        list?.RemoveAll(o => o != null && IsOurs(o.GroupId)) ?? 0;

    // Live and completed guide objectives. History lists hold a different type
    private static IEnumerable<ObjectivesData> AllOurObjectives(DataManager dataManager) =>
        (dataManager.Objectives ?? Enumerable.Empty<ObjectivesData>())
        .Concat(dataManager.CompletedObjectives ?? Enumerable.Empty<ObjectivesData>())
        .Concat(dataManager.FailedObjectives ?? Enumerable.Empty<ObjectivesData>())
        .Where(o => o != null && IsOurs(o.GroupId));

    // ------------------------------------------------------------------ the lines

    // Narinder counts as one more after the Required Count, so beating him fills the bar.
    private static (int Current, int Target) EarlyNarinderProgress(int requiredCount)
    {
        var target = requiredCount + 1;
        if (GoalProgress.NarinderDefeated())
        {
            return (target, target);
        }

        return (Math.Min(GoalProgress.CountDefeatedBishops(), requiredCount), target);
    }

    private static string EarlyNarinderText(int current, int target, int requiredCount)
    {
        if (current >= target)
        {
            return "Defeat Narinder, The One Who Waits. Done.";
        }

        if (current >= requiredCount)
        {
            return "The Gateway is open. Defeat Narinder, The One Who Waits.";
        }

        return $"Defeat any {requiredCount} of the four Bishops, then Narinder - "
            + $"{current} of {requiredCount}";
    }

    // Every entry is gated on the same slot-data key that decides whether its service registers, so
    // the guide can never advertise a block that isn't running.
    private List<QuestGuideEntry> BuildEntries(
        int goal,
        int requiredCount,
        IReadOnlyList<string> regionOrder,
        IReadOnlyDictionary<string, object> slotData)
    {
        var result = new List<QuestGuideEntry>();

        if (goal == GoalService.GoalNarinder)
        {
            // One encounter, so Required Count doesn't apply and "1 of 1 down" reads badly.
            result.Add(new QuestGuideEntry(
                IdGoal, GoalGroupId, "goal",
                () => (GoalProgress.CountForGoal(goal), 1),
                (current, _) => current > 0
                    ? "Defeat Narinder, The One Who Waits. Done."
                    : "Defeat Narinder, The One Who Waits."));
        }
        else if (goal == GoalService.GoalEarlyNarinder)
        {
            // The text only changes when the pair does, which is why the Bishop count lives in it.
            result.Add(new QuestGuideEntry(
                IdGoal, GoalGroupId, "goal",
                () => EarlyNarinderProgress(requiredCount),
                (current, target) => EarlyNarinderText(current, target, requiredCount)));
        }
        else
        {
            var goalNoun = goal == GoalService.GoalWitnesses ? "Witnesses" : "Bishops";
            result.Add(new QuestGuideEntry(
                IdGoal, GoalGroupId, "goal",
                () => (GoalProgress.CountForGoal(goal), requiredCount),
                (current, target) => target >= 4
                    ? $"Defeat all four {goalNoun} - {current} of {target}"
                    : $"Defeat any {target} of the four {goalNoun} - {current} of {target}"));
        }

        if (SlotData.GetBool(slotData, "randomizeRegionAccess"))
        {
            // A named seed opens regions in whatever order items arrive, so there is no "next".
            var named = SlotData.ParseNameMap(slotData, "regionItems").Count > 0;
            var order = named ? null : regionOrder;
            result.Add(new QuestGuideEntry(
                IdRegions, GoalGroupId, "regions",
                () => (CountUnlockedRegions(), RegionMapping.RegionToDungeonLocation.Count),
                (current, target) => DescribeRegions(order, current, target)));
        }

        AddCheckBlock(result, slotData, IdFollowers, "followers",
            "followerMilestoneChecks", "followerLocationBaseId", "followerLocationCount",
            (current, target) => $"Recruit followers to the cult - {current} of {target}");

        AddCheckBlock(result, slotData, IdSermons, "sermons",
            "randomizeSermonUpgrades", "sermonLocationBaseId", "sermonLocationCount",
            (current, target) => $"Earn sermon upgrades at the Temple - {current} of {target}");

        if ((int)SlotData.GetLong(slotData, "divineInspirationMode") != DivineInspirationService.ModeOff)
        {
            AddSequentialBlock(result, slotData, IdDivineInspiration, "divine inspiration",
                "divineInspirationLocationBaseId", "divineInspirationLocationCount",
                (current, target) => $"Fill the Devotion meter for Divine Inspiration - {current} of {target}");
        }

        if (SlotData.GetBool(slotData, "buildingChecks"))
        {
            // Check derived: the save has no record of a non-decoration building, and asking the
            // scene costs ~25 GetAllStructuresOfType queries, too much at 1 Hz.
            var buildingIds = SlotData.ParseIdValues(slotData, "buildingLocations");
            AddIdList(result, IdBuildings, "buildings", buildingIds,
                (current, target) => $"Construct the buildings this seed tracks - {current} of {target}");
        }

        AddCheckBlock(result, slotData, IdBroom, "broom",
            "broomChecks", "broomLocationBaseId", "broomLocationCount",
            (current, target) => $"Upgrade the broom by sweeping - {current} of {target}");

        AddCheckBlock(result, slotData, IdSnailShrines, "snail shrines",
            "snailShrineChecks", "snailLocationBaseId", "snailLocationCount",
            (current, target) => $"Offer Shells at the Snail Shrines - {current} of {target}");

        if (SlotData.GetBool(slotData, "randomizeTarotCards"))
        {
            // TarotService empties PlayerFoundTrinkets of every managed card, so the save can't
            // answer this.
            AddIdList(result, IdTarotCards, "tarot cards",
                SlotData.ParseIdValues(slotData, "tarotCardLocations"),
                (current, target) => $"Find tarot cards on crusade - {current} of {target}");
        }

        if (SlotData.GetBool(slotData, "tarotShopChecks"))
        {
            // The record is BuyEntry.Bought on the shop prefab, unreachable outside that hub.
            AddIdList(result, IdTarotShop, "tarot shop",
                SlotData.ParseIdValues(slotData, "tarotShopLocations"),
                (current, target) => $"Buy tarot cards from the shopkeepers - {current} of {target}");
        }

        // Weapons and curses are absent: their check fires on whatever the player picked up.

        AssertTextIsSafe(result);
        return result;
    }

    // Braces would reach string.Format inside a UI paint and newlines break the tracker's per-line
    // strikethrough, so they're caught loudly at construction.
    private static void AssertTextIsSafe(IEnumerable<QuestGuideEntry> built)
    {
        foreach (var entry in built)
        {
            // Both ends, because some lines word their finished state differently.
            foreach (var pair in new[] { new[] { 0, 1 }, new[] { 1, 1 } })
            {
                string sample;
                try
                {
                    sample = entry.BuildText(pair[0], pair[1]);
                }
                catch (Exception e)
                {
                    Log.LogError($"[AP] Objective guide line '{entry.DebugName}' threw while "
                        + $"building its text: {e.Message}");
                    continue;
                }

                if (sample == null)
                {
                    continue;
                }

                if (sample.IndexOf('{') >= 0 || sample.IndexOf('}') >= 0
                    || sample.IndexOf('\n') >= 0)
                {
                    Log.LogError($"[AP] Objective guide line '{entry.DebugName}' contains a "
                        + $"brace or newline and will not render correctly: \"{sample}\"");
                }
            }
        }
    }

    private void AddCheckBlock(
        List<QuestGuideEntry> target,
        IReadOnlyDictionary<string, object> slotData,
        int id,
        string debugName,
        string toggleKey,
        string baseIdKey,
        string countKey,
        Func<int, int, string> buildText)
    {
        if (!SlotData.GetBool(slotData, toggleKey))
        {
            return;
        }

        AddSequentialBlock(target, slotData, id, debugName, baseIdKey, countKey, buildText);
    }

    private void AddSequentialBlock(
        List<QuestGuideEntry> target,
        IReadOnlyDictionary<string, object> slotData,
        int id,
        string debugName,
        string baseIdKey,
        string countKey,
        Func<int, int, string> buildText)
    {
        var baseId = SlotData.GetLong(slotData, baseIdKey);
        var count = (int)SlotData.GetLong(slotData, countKey);
        if (count <= 0)
        {
            return;
        }

        var ids = Enumerable.Range(0, count).Select(i => baseId + i).ToList();
        AddIdList(target, id, debugName, ids, buildText);
    }

    private void AddIdList(
        List<QuestGuideEntry> target,
        int id,
        string debugName,
        IReadOnlyList<long> ids,
        Func<int, int, string> buildText)
    {
        if (ids == null || ids.Count == 0)
        {
            return;
        }

        target.Add(new QuestGuideEntry(id, ChecklistGroupId, debugName, () => CountChecked(ids), buildText));
    }

    // Counting the server's record rather than the save means two saves on one slot see the slot's
    // progress.
    private (int Current, int Target) CountChecked(IReadOnlyList<long> ids)
    {
        // Not ids.Count(predicate): the predicate closes over a field, so it allocates per tick.
        var found = 0;
        for (var i = 0; i < ids.Count; i++)
        {
            if (checkedSnapshot.Contains(ids[i]))
            {
                found++;
            }
        }

        return (found, ids.Count);
    }

    private static int CountUnlockedRegions() =>
        RegionMapping.RegionToDungeonLocation.Values.Count(RegionLockState.IsUnlocked);

    private static string DescribeRegions(IReadOnlyList<string> regionOrder, int current, int target)
    {
        var line = $"Open the Bishops' domains - {current} of {target}";

        var next = regionOrder?.FirstOrDefault(name =>
            RegionMapping.RegionToDungeonLocation.TryGetValue(name, out var location)
            && !RegionLockState.IsUnlocked(location));

        return next == null ? line : $"{line} - next: {next}";
    }

    // The I2 read-back is the point: a term that never registered and a UI fault both show blank.
    internal string DescribeState()
    {
        var dataManager = DataManager.Instance;
        RefreshCheckedSnapshot();

        var lines = new List<string>
        {
            $"Objective guide: {entries.Count} line(s), HUD mode {hudMode}, added={added}, "
            + $"save slot {lastSaveSlot}.",
        };

        foreach (var entry in entries)
        {
            var (current, target) = Probe(entry);
            var intended = entry.BuildText(current, target);
            var readBack = I2Terms.Read(entry.TermKey);
            var matches = string.Equals(readBack, intended, StringComparison.Ordinal);

            lines.Add($"  {(int)entry.QuestType} [{ShortGroup(entry.GroupId)}] {current}/{target} "
                + $"\"{intended}\" - I2 read-back "
                + (matches ? "OK" : $"MISMATCH: \"{readBack}\""));
        }

        if (dataManager == null)
        {
            lines.Add("  No DataManager loaded - nothing in a save to report.");
            return string.Join("\n", lines);
        }

        lines.Add($"  In save: {CountOurs(dataManager.Objectives)} active, "
            + $"{CountOurs(dataManager.CompletedObjectives)} completed, "
            + $"{CountOurs(dataManager.FailedObjectives)} failed, "
            + $"{CountOursFinalized(dataManager.CompletedObjectivesHistory)} completed-history, "
            + $"{CountOursFinalized(dataManager.FailedObjectivesHistory)} failed-history.");

        var tracked = dataManager.TrackedObjectiveGroupIDs ?? new List<string>();
        var ourTracked = AllOurObjectives(dataManager)
            .Select(o => o.UniqueGroupID)
            .Distinct()
            .Where(tracked.Contains)
            .ToList();
        lines.Add($"  Tracked group id(s) of ours: "
            + (ourTracked.Count == 0 ? "none" : string.Join(", ", ourTracked)));

        return string.Join("\n", lines);
    }

    // So one session can test add, sweep and re-add without reconnecting
    internal void ForceRebuild()
    {
        SweepAll();
        ForgetSave();
        Tick();
    }

    private static string ShortGroup(string groupId) =>
        groupId == GoalGroupId ? "Goal" : "Checklist";

    private static int CountOurs(List<ObjectivesData> list) =>
        list?.Count(o => o != null && IsOurs(o.GroupId)) ?? 0;

    private static int CountOursFinalized(List<ObjectivesDataFinalized> list) =>
        list?.Count(o => o != null && IsOurs(o.GroupId)) ?? 0;
}
