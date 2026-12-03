using HarmonyLib;
using Lamb.UI;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Patches;

// Gets a save out of the ways the opening can stall and never recover. The tutorial assumes one fixed order which AP breaks
internal static class OnboardingCompatibilityPatches
{
    private const string BonesAndRitualGroup = "Objectives/GroupTitles/BonesAndRitual";
    private const string DiscipleGroup = "Objectives/GroupTitles/Disciple";
    private const string TempleGroup = "Objectives/GroupTitles/Temple";
    private const int Fragments = 3;
    private static bool fragmentsPlaced;
    private static readonly HashSet<string> failedRepairs = new HashSet<string>();

    // Same line as the plugin's tick: a save that never used Archipelago keeps the game's own
    // handling.
    internal static bool IsArchipelagoSave =>
        ArchipelagoPlugin.Instance?.Client?.IsConnected == true
        || AppliedItemStore.HasHistoryFor(SaveSlot.Current);

    internal static void Tick()
    {
        var data = DataManager.Instance;
        if (!SaveSlot.IsLoaded || data == null || data.Objectives == null)
        {
            return;
        }

        // The furnace goes first so the teleporter repairs below see it as buildable
        Run(nameof(GiveFurnaceForWoolhaven), () => GiveFurnaceForWoolhaven(data));
        Run(nameof(EnableCursesIfOwed), () => EnableCursesIfOwed(data));
        Run(nameof(ReenableTeleporterIfStranded), () => ReenableTeleporterIfStranded(data));
        Run(nameof(CreditDevotionStepIfFilled), () => CreditDevotionStepIfFilled(data));
        Run(nameof(CreditTempleStepIfBuilt), () => CreditTempleStepIfBuilt(data));
        Run(nameof(CloseOutTutorialIfSkipped), () => CloseOutTutorialIfSkipped(data));
    }

    // Each repair on its own, so one that throws can't stop the rest. Logged once per repair.
    private static void Run(string name, Action repair)
    {
        try
        {
            repair();
        }
        catch (Exception e)
        {
            if (failedRepairs.Add(name))
            {
                Log.LogWarning($"[AP] Onboarding repair {name} failed: {e.Message}");
            }
        }
    }

    // Woolhaven can't be played without a furnace, the way the base game can't without a Temple,
    // so it never waits on a point the seed may withhold.
    internal static void GiveFurnaceForWoolhaven(DataManager data)
    {
        if (!TutorialState.PlaysWoolhaven(data) || TutorialState.CanBuildFurnace)
        {
            return;
        }

        UpgradeSystem.UnlockAbility(UpgradeSystem.Type.Building_Furnace);
        Log.LogInfo("[AP] Woolhaven needs the Rotburn Furnace, so it is unlocked for free.");
    }

    // Turns casting on when the room that teaches it is out of reach
    private static void EnableCursesIfOwed(DataManager data)
    {
        if (data.RatauToGiveCurseNextRun)
        {
            TurnCastingOn(data, "curses were owed from a Darkwood room this seed has not opened");
        }
    }

    // Turns the base teleporter back on when the tutorial ended without it.
    private static void ReenableTeleporterIfStranded(DataManager data)
    {
        if (!data.ShowLoyaltyBars || !data.HasPerformedRitual)
        {
            return;
        }

        if (!TurnTeleporterOn(data, "the tutorial is over and it was still off"))
        {
            return;
        }

        // Woolhaven door unlock for furnace cases
        if (data.WinterModeActive && !TutorialState.SaveOwnsAnyFurnace(data)
            && data.BaseGoopDoorLocked)
        {
            BaseGoopDoor.UnblockGoopDoor();
        }
    }

    // Restarts day and night on a save whose tutorial ended with the clock still frozen.
    internal static void StartTheClockIfFrozen()
    {
        if (!TimeManager.PauseGameTime)
        {
            return;
        }

        TimeManager.PauseGameTime = false;
        Log.LogInfo($"[AP] The game clock was frozen, day and night are running again.");
    }

    // Completes a Build Temple step that is asking for a Temple you already have.
    private static void CreditTempleStepIfBuilt(DataManager data)
    {
        if (data.OnboardingFinished || !TutorialState.SaveOwnsAnyTemple(data))
        {
            return;
        }

        var credited = 0;
        foreach (var objective in data.Objectives)
        {
            if (objective is Objectives_BuildStructure build
                && build.GroupId == TempleGroup
                && build.Count < build.Target)
            {
                build.Count = build.Target;
                credited++;
            }
        }

        if (credited == 0)
        {
            return;
        }

        ObjectiveManager.CheckObjectives(Objectives.TYPES.BUILD_STRUCTURE);
        BaseGoopDoor.UnblockGoopDoor();

        Log.LogInfo("[AP] Completed the onboarding Build Temple step, which asked for a Temple "
            + "that is already built, and reopened the base exit.");
    }

    // The Devotion step only completes on the first meter fill (PlayerFarming.cs:2018). A fill that
    // came before the step existed, from a Fervour weapon for example, would leave it stuck.
    private static void CreditDevotionStepIfFilled(DataManager data)
    {
        if (data.Level == 0
            || !ObjectiveManager.HasCustomObjectiveOfType(Objectives.CustomQuestTypes.UnlockSacredKnowledge))
        {
            return;
        }

        ObjectiveManager.CompleteCustomObjective(Objectives.CustomQuestTypes.UnlockSacredKnowledge);
        Log.LogInfo("[AP] Completed the tutorial's Devotion step, since the meter has already been filled.");
    }

    // Runs the tutorials closing step
    private static void CloseOutTutorialIfSkipped(DataManager data)
    {
        if (data.ShowLoyaltyBars
            || !data.HasPerformedRitual
            || GroupIsActive(data, BonesAndRitualGroup))
        {
            return;
        }

        TurnTeleporterOn(data, "the tutorial is closed out");
        data.OnboardingFinished = true;
        data.ShowLoyaltyBars = true;
        data.GivenLoyaltyQuestDay = TimeManager.CurrentDay;

        // Restart the clock
        StartTheClockIfFrozen();

        Log.LogInfo("[AP] Closed out the tutorial");

        try
        {
            if (PlayerFarming.Location == FollowerLocation.Base)
            {
                data.DiscoverLocation(FollowerLocation.Hub1_RatauOutside);
            }

            if (!GroupIsActive(data, DiscipleGroup))
            {
                AddDiscipleQuest(Objectives.CustomQuestTypes.BlessAFollower);
                AddDiscipleQuest(Objectives.CustomQuestTypes.GiveGift);
                AddDiscipleQuest(Objectives.CustomQuestTypes.Disciple);
                AddDiscipleQuest(Objectives.CustomQuestTypes.LoyaltyCollectReward);
            }

            BaseGoopDoor.UnblockGoopDoor();
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] The tutorial is closed out, but its follow-up quests could not be handed over: {e.Message}");
        }
    }

    private static void AddDiscipleQuest(Objectives.CustomQuestTypes type) =>
        ObjectiveManager.Add(new Objectives_Custom(DiscipleGroup, type, -1, -1f), true, false);

    private static bool GroupIsActive(DataManager data, string groupId)
    {
        foreach (var objective in data.Objectives)
        {
            if (objective != null && objective.GroupId == groupId)
            {
                return true;
            }
        }

        return false;
    }

    // Teleporter and casting, which a player who has crusaded and built a Temple has in vanilla.
    internal static void RepairPastFirstCrusade(DataManager data)
    {
        TurnTeleporterOn(data, "it was still off from the tutorial");
        TurnCastingOn(data, "it was still off from the tutorial");
    }

    // The one place the teleporter is turned back on, so the furnace wait is always respected.
    // True when it was off and is now on.
    private static bool TurnTeleporterOn(DataManager data, string why)
    {
        if (data.UnlockBaseTeleporter || TutorialState.WaitingOnFurnace(data))
        {
            return false;
        }

        data.UnlockBaseTeleporter = true;
        Log.LogInfo($"[AP] Turned the base teleporter back on: {why}.");
        return true;
    }

    private static void TurnCastingOn(DataManager data, string why)
    {
        if (data.EnabledSpells)
        {
            return;
        }

        data.EnabledSpells = true;
        Log.LogInfo($"[AP] Turned casting back on: {why}.");
    }

    // Puts the first Commandment Stone fragments in a boss chest when the Darkwood room that
    // normally gives them is out of reach.
    internal static class BossChestFragments
    {
        internal static void Apply(Harmony harmony)
        {
            try
            {
                var target = AccessTools.Method(typeof(Interaction_Chest), "GiveBossReward");
                if (target == null)
                {
                    Log.LogWarning("[AP] Interaction_Chest.GiveBossReward not found, so a save "
                        + "that cannot reach Darkwood will not be given its first Commandment "
                        + "Stones.");
                    return;
                }

                harmony.Patch(target, prefix: new HarmonyMethod(
                    AccessTools.Method(typeof(BossChestFragments), nameof(Prefix))));
            }
            catch (Exception e)
            {
                Log.LogWarning("[AP] Could not patch the boss chest for Commandment Stones: "
                    + $"{e.Message}");
            }
        }

        private static void Prefix(Interaction_Chest __instance)
        {
            try
            {
                if (!NeedsFragments())
                {
                    return;
                }

                fragmentsPlaced = true;

                for (var i = 0; i < Fragments; i++)
                {
                    SpawnFragment(__instance.transform.position);
                }

                Log.LogInfo("[AP] Still in the tutorial with no Commandment Stone fragments, so "
                    + $"the Darkwood room that normally gives them has not been reached. Put "
                    + $"{Fragments} in this boss chest instead.");
            }
            catch (Exception e)
            {
                Log.LogWarning("[AP] Could not hand over the Commandment Stone fragments: "
                    + $"{e.Message}");
            }
        }

        private static bool NeedsFragments()
        {
            var data = DataManager.Instance;

            return !fragmentsPlaced
                && data != null
                && TutorialState.InTutorial
                && data.ShowHaroDoctrineStoneRoom
                && !data.FirstDoctrineStone
                && data.DoctrineCurrentCount == 0
                && data.CompletedDoctrineStones == 0;
        }

        // What the boss chest does for its own fragment
        private static void SpawnFragment(Vector3 position)
        {
            var pickUp = InventoryItem.Spawn(
                InventoryItem.ITEM_TYPE.DOCTRINE_STONE, 1, position, 4f, null);

            if (pickUp == null)
            {
                return;
            }

            pickUp.SetInitialSpeedAndDiraction(5f, UnityEngine.Random.Range(200f, 300f));
            pickUp.GetComponent<Interaction_DoctrineStone>()?.MagnetToPlayer(null);
        }
    }
}

// Restarts the clock, and turns the teleporter and casting back on, for a save that has a
// Temple but never finished the tutorial. The game only does this after the first ritual
// (Onboarding.cs:168, :353), and an AP save can skip it when rituals arrive late.
[HarmonyPatch(typeof(Onboarding), "Start")]
internal static class OnboardingClockPatch
{
    [HarmonyPostfix]
    private static void Postfix()
    {
        try
        {
            var data = DataManager.Instance;
            if (data == null
                || !OnboardingCompatibilityPatches.IsArchipelagoSave
                || !TutorialState.SaveOwnsAnyTemple(data))
            {
                return;
            }

            OnboardingCompatibilityPatches.StartTheClockIfFrozen();

            if (TutorialState.HasCrusaded(data))
            {
                OnboardingCompatibilityPatches.RepairPastFirstCrusade(data);
            }
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't check the save for a stalled tutorial: {e.Message}");
        }
    }
}

// The Woolhaven tree's snow steps (the furnace, Furnace II, Furnace III and the Ranch) force one
// node to Available and wait, menu locked, until it reads Unlocked. The game pays with a free point
// at 0 points, but withheld points swallow it, so the node is given here and the step closes itself.
[HarmonyPatch(typeof(UpgradeTreeNode), nameof(UpgradeTreeNode.ForceState))]
internal static class WoolhavenForcedNodePatch
{
    [HarmonyPrefix]
    private static void Prefix(UpgradeTreeNode __instance, ref UpgradeTreeNode.NodeState state)
    {
        try
        {
            if (state != UpgradeTreeNode.NodeState.Available
                || !OnboardingCompatibilityPatches.IsArchipelagoSave)
            {
                return;
            }

            if (UpgradeSystem.UnlockAbility(__instance.Upgrade))
            {
                Log.LogInfo($"[AP] The Woolhaven tree requires {__instance.Upgrade}, so it is unlocked for free.");
            }

            state = UpgradeTreeNode.NodeState.Unlocked;
        }
        catch (Exception e)
        {
            Log.LogWarning($"[AP] Couldn't check a Woolhaven tree node: {e.Message}");
        }
    }
}
