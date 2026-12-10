using HarmonyLib;
using Lamb.UI;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Patches;

// Repairs a save stuck in the opening tutorial.
// The tutorial assumes one fixed order, which AP breaks.
internal static class OnboardingCompatibilityPatches
{
    private const string BonesAndRitualGroup = "Objectives/GroupTitles/BonesAndRitual";
    private const string DiscipleGroup = "Objectives/GroupTitles/Disciple";
    private const string TempleGroup = "Objectives/GroupTitles/Temple";
    private const int Fragments = 3;
    private static bool fragmentsPlaced;
    private static readonly HashSet<string> failedRepairs = new HashSet<string>();

    // Connected, or a save Archipelago has played. Other saves keep the game's own handling.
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

        // The furnace goes first. The teleporter repairs below need it buildable
        Run(nameof(GiveFurnaceForWoolhaven), () => GiveFurnaceForWoolhaven(data));
        Run(nameof(EnableCursesIfOwed), () => EnableCursesIfOwed(data));
        Run(nameof(ReenableTeleporterIfStranded), () => ReenableTeleporterIfStranded(data));
        Run(nameof(CreditDevotionStepIfFilled), () => CreditDevotionStepIfFilled(data));
        Run(nameof(CreditTempleStepIfBuilt), () => CreditTempleStepIfBuilt(data));
        Run(nameof(CloseOutTutorialIfSkipped), () => CloseOutTutorialIfSkipped(data));
    }

    // Runs one repair and logs its first failure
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

    // Unlocks the Rotburn Furnace for free when the save plays Woolhaven.
    // Woolhaven can't be played without one, like the base game without a Temple.
    internal static void GiveFurnaceForWoolhaven(DataManager data)
    {
        if (!TutorialState.PlaysWoolhaven(data) || TutorialState.CanBuildFurnace)
        {
            return;
        }

        UpgradeSystem.UnlockAbility(UpgradeSystem.Type.Building_Furnace);
        Log.LogInfo("[AP] Woolhaven needs the Rotburn Furnace, so it is unlocked for free.");
    }

    private static void EnableCursesIfOwed(DataManager data)
    {
        if (data.RatauToGiveCurseNextRun)
        {
            TurnCastingOn(data, "curses were owed from a Darkwood room this seed has not opened");
        }
    }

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

    internal static void StartTheClockIfFrozen()
    {
        if (!TimeManager.PauseGameTime)
        {
            return;
        }

        TimeManager.PauseGameTime = false;
        Log.LogInfo($"[AP] The game clock was frozen, day and night are running again.");
    }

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

    // The Devotion step only completes on the first meter fill (PlayerFarming :2018).
    // A fill before the step existed, from a Fervour weapon for example, leaves it stuck.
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

    // Turns on the teleporter and casting, which vanilla has on after a crusade and a Temple.
    internal static void RepairPastFirstCrusade(DataManager data)
    {
        TurnTeleporterOn(data, "it was still off from the tutorial");
        TurnCastingOn(data, "it was still off from the tutorial");
    }

    // The one place the teleporter is turned back on. Always respects the furnace wait.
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

        // Mirrors what the boss chest does for its own fragment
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

// Restarts the clock for a save with a Temple that never finished the tutorial.
// Also turns the teleporter and casting back on once the save has crusaded.
// The game does this after the first ritual (Onboarding :168, :353), which AP can delay.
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

// Unlocks a tree node the game forces to Available. The step then closes itself.
// The Woolhaven snow steps (the furnace, Furnace II and III, the Ranch) lock the menu
// until that node reads Unlocked.
// The game pays with a free point at 0 points, which withheld points swallow.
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
