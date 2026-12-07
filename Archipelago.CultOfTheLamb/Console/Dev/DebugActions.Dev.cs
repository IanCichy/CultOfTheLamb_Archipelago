using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using I2.Loc;
using Lamb.UI;
using Lamb.UI.Assets;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Console;

// The dev-only debug keys, built only with AP_DEBUG_KEYS (see the .csproj). Each tests one feature
// against the real game API (DcplIdx 4b) before it moves into a Service driven by AP items.
internal static partial class DebugActions
{
    // Chosen for visibility, since an extra heart container is immediately obvious in the HUD.
    private const UpgradeSystem.Type SampleUpgrade = UpgradeSystem.Type.Combat_ExtraHeart1;

    private const TarotCards.Card SampleTarotCard = TarotCards.Card.Sun;

    private const PlayerFleeceManager.FleeceType SampleFleece = PlayerFleeceManager.FleeceType.Gold;

    // F6. Grants resource filler items
    internal static void GiveResources()
    {
        // forceNormalInventory, or Inventory.AddItem puts it in the crusade inventory whenever
        // BiomeGenerator.Instance exists (Inventory.cs:251)
        GiveItem(InventoryItem.ITEM_TYPE.LOG, 10);
        GiveItem(InventoryItem.ITEM_TYPE.STONE, 10);
        GiveItem(InventoryItem.ITEM_TYPE.BERRY, 5);
        GiveItem(InventoryItem.ITEM_TYPE.GOLD_NUGGET, 3);

        // The four Woolhaven statue offerings (Interaction_DLCShrine.cs:1127), so the statue can
        // be reached on a test save without opening every region
        GiveItem(InventoryItem.ITEM_TYPE.MUSHROOM_SMALL, 5);
        GiveItem(InventoryItem.ITEM_TYPE.CRYSTAL, 5);
        GiveItem(InventoryItem.ITEM_TYPE.SPIDER_WEB, 5);
        GiveItem(InventoryItem.ITEM_TYPE.PLEASURE_POINT, 1);

        ApNotification.Show("Archipelago: received resources", NotificationBase.Flair.Positive);
    }

    private static void GiveItem(InventoryItem.ITEM_TYPE type, int quantity)
    {
        Inventory.AddItem(type, quantity, forceNormalInventory: true);
        Log.LogInfo($"[AP] Debug: gave {quantity}x {type}");
    }

    // F2. Lists the sermon upgrades you own to the log. Doesn't open the real sermon tree, whose
    // only exit hands out an upgrade the multiworld never sent. SermonTreeViewer is the in-game view.
    internal static void ListOwnedSermonUpgrades()
    {
        // Filter against the game's own sermon tree, not by name prefix. "Relic_Pack_Default"
        // starts with "Relic" but isn't a sermon upgrade
        var tree = GameManager.GetInstance()?.UpgradePlayerConfiguration?.AllUpgrades;
        if (tree == null)
        {
            Log.LogWarning("[AP] Debug: sermon tree unavailable - can't list upgrades.");
            return;
        }

        var owned = new List<string>();
        var missing = new List<string>();
        foreach (var upgrade in tree)
        {
            var line = $"{Safe(() => UpgradeSystem.GetLocalizedName(upgrade))}  [{upgrade}]";
            if (UpgradeSystem.GetUnlocked(upgrade))
            {
                owned.Add(line);
            }
            else
            {
                missing.Add(line);
            }
        }

        Log.LogInfo($"[AP] Sermon upgrades: {owned.Count} owned of {tree.Count}.");
        foreach (var line in owned)
        {
            Log.LogInfo($"[AP]   have  {line}");
        }

        foreach (var line in missing)
        {
            Log.LogInfo($"[AP]   want  {line}");
        }

        ApNotification.Show($"Archipelago: {owned.Count}/{tree.Count} sermon upgrades - see the log",
            NotificationBase.Flair.None);
    }

    // F3. Fills the sermon bar so the next sermon pays out straight away, instead of grinding one
    // sermon per in-game day. SermonController pays out if the stored XP already meets the target
    // (SermonController.cs:82), so the reward still goes through the game's own code
    internal static void FillSermonBar()
    {
        if (DataManager.Instance == null)
        {
            Log.LogWarning("[AP] Debug: DataManager not ready - can't fill the sermon bar.");
            return;
        }

        var target = DoctrineUpgradeSystem.GetXPTargetBySermon(SermonCategory.PlayerUpgrade);
        DoctrineUpgradeSystem.SetXPBySermon(SermonCategory.PlayerUpgrade, target);

        var level = DataManager.Instance.Doctrine_PlayerUpgrade_Level;
        Log.LogInfo($"[AP] Debug: sermon XP set to target ({target}); currently at level {level}. "
            + "Give a sermon at the Temple to trigger the payout.");
        ApNotification.Show("Archipelago: sermon bar filled - give a sermon",
            NotificationBase.Flair.Positive);
    }

    // F7. Grants a sermon or ability upgrade
    internal static void UnlockSampleSermon()
    {
        // Prefer the visible sample, but a real save probably has it already, and "already
        // unlocked" doesn't test the grant path. So fall back to anything still locked
        var target = SampleUpgrade;
        if (UpgradeSystem.GetUnlocked(target))
        {
            Log.LogInfo($"[AP] Debug: {target} already unlocked; looking for a locked upgrade instead.");
            if (!TryFindLockedUpgrade(out target))
            {
                Log.LogInfo("[AP] Debug: every UpgradeSystem.Type is already unlocked on this save.");
                ApNotification.Show("Archipelago: every upgrade is already unlocked");
                return;
            }
        }

        Log.LogInfo($"[AP] Debug: unlocking upgrade {target}");

        // instant is true so the game's own unlock-reveal sequence plays, which is what an AP
        // item grant should feel like. Returns false if it was already unlocked.
        var granted = UpgradeSystem.UnlockAbility(target, instant: true);
        Log.LogInfo($"[AP] Debug: UnlockAbility({target}) returned {granted}; "
            + $"GetUnlocked now {UpgradeSystem.GetUnlocked(target)}");

        ApNotification.Show(
            granted ? $"Archipelago: unlocked {target}" : $"Archipelago: {target} was already unlocked",
            granted ? NotificationBase.Flair.Positive : NotificationBase.Flair.None);
    }

    private static bool TryFindLockedUpgrade(out UpgradeSystem.Type locked)
    {
        foreach (UpgradeSystem.Type candidate in System.Enum.GetValues(typeof(UpgradeSystem.Type)))
        {
            if (UpgradeSystem.GetUnlocked(candidate))
            {
                continue;
            }

            locked = candidate;
            return true;
        }

        locked = default;
        return false;
    }

    // F8 unlocks a tarot card
    internal static void UnlockSampleTarot()
    {
        // Same already-unlocked problem as F7. Fall back to a card the save doesn't have, so
        // the grant path is what gets exercised.
        var target = SampleTarotCard;
        var found = DataManager.Instance?.PlayerFoundTrinkets;
        if (found != null && found.Contains(target))
        {
            Log.LogInfo($"[AP] Debug: tarot card {target} already found; looking for an unfound one.");
            if (!TryFindUnfoundTarot(out target))
            {
                Log.LogInfo("[AP] Debug: every tarot card is already found on this save.");
                ApNotification.Show("Archipelago: every tarot card is already found");
                return;
            }
        }

        Log.LogInfo($"[AP] Debug: unlocking tarot card {target}");

        // UnlockTrinket queues the game's own card-unlocked alert as a side effect, so this
        // should produce visible feedback without us adding any.
        var granted = TarotCards.UnlockTrinket(target);
        Log.LogInfo($"[AP] Debug: UnlockTrinket({target}) returned {granted}; "
            + $"PlayerFoundTrinkets now has {DataManager.Instance?.PlayerFoundTrinkets?.Count ?? 0} card(s)");

        ApNotification.Show(
            granted ? $"Archipelago: unlocked tarot card {target}" : $"Archipelago: {target} was already found",
            granted ? NotificationBase.Flair.Positive : NotificationBase.Flair.None);
    }

    // A card the save hasn't found yet, from AllTrinkets minus PlayerFoundTrinkets. Done by hand
    // rather than with GetUnfoundTrinkets, so its extra filtering can't hide anything
    private static bool TryFindUnfoundTarot(out TarotCards.Card card)
    {
        var found = DataManager.Instance?.PlayerFoundTrinkets;
        if (DataManager.AllTrinkets != null && found != null)
        {
            foreach (var candidate in DataManager.AllTrinkets)
            {
                if (found.Contains(candidate))
                {
                    continue;
                }

                card = candidate;
                return true;
            }
        }

        card = default;
        return false;
    }

    // F10. Unlocks a fleece. There's no UnlockFleece API, the save just holds a List<int> of ids
    internal static void UnlockSampleFleece()
    {
        var dataManager = DataManager.Instance;
        if (dataManager?.UnlockedFleeces == null)
        {
            Log.LogWarning("[AP] Debug: DataManager/UnlockedFleeces not ready.");
            return;
        }

        var fleeceId = (int)SampleFleece;
        if (dataManager.UnlockedFleeces.Contains(fleeceId))
        {
            Log.LogInfo($"[AP] Debug: fleece {SampleFleece} ({fleeceId}) already unlocked.");
            ApNotification.Show($"Archipelago: fleece {SampleFleece} was already unlocked");
            return;
        }

        dataManager.UnlockedFleeces.Add(fleeceId);
        Log.LogInfo($"[AP] Debug: unlocked fleece {SampleFleece} ({fleeceId}); "
            + $"{dataManager.UnlockedFleeces.Count} fleece(s) now unlocked. "
            + "Verify in the fleece selection menu at the temple.");
        ApNotification.Show($"Archipelago: unlocked fleece {SampleFleece}", NotificationBase.Flair.Positive);
    }

    // Ctrl+F11. Applies a Death Link as if another player had died.
    internal static void SimulateDeathLink(ArchipelagoClient ap)
    {
        if (ap?.DeathLinkService == null)
        {
            Log.LogWarning("[AP] Death Link is off on this seed, so there is nothing to simulate.");
            ApNotification.Show("Archipelago: Death Link is off on this seed");
            return;
        }

        Log.LogInfo("[AP] Debug: applying a simulated Death Link.");

        ap.DeathLinkService.SimulateReceivedDeath();
    }

    // Ctrl+F2. Marks all four Bishops beaten and breaks every Gateway chain, writing the save only.
    // DoorRoomChainDoor.Start opens the door at 5 chains, so it's open on the next Door Room load.
    // The Bishop checks aren't sent, since those fire when a heart is taken.
    internal static void CompleteBishopsAndOpenGateway(ArchipelagoClient ap)
    {
        // Only on a confirmed Narinder goal. On a Bishops or Witnesses seed this would win
        // instantly, since Recheck() counts BossesCompleted, and a disconnected session has no goal.
        if (ap?.GoalService?.Goal == Services.GoalService.GoalEarlyNarinder)
        {
            LiftFollowerGatesOnly();
            return;
        }

        if (ap?.GoalService == null || ap.GoalService.Goal != Services.GoalService.GoalNarinder)
        {
            Log.LogWarning("[AP] This key only works while connected to a narinder seed - on any "
                + "other goal it would report a false victory. Ignoring.");
            return;
        }

        var dataManager = DataManager.Instance;
        if (dataManager?.BossesCompleted == null)
        {
            Log.LogWarning("[AP] No save loaded - load a save before using this key.");
            return;
        }

        var added = 0;
        foreach (var bishop in RegionMapping.RegionToDungeonLocation.Values)
        {
            if (dataManager.BossesCompleted.Contains(bishop))
            {
                continue;
            }

            dataManager.BossesCompleted.Add(bishop);
            added++;
        }

        dataManager.DoorRoomChainProgress = 5;

        // The Narinder doors also want Followers
        Patches.FollowerGateBypassPatch.Enabled = true;

        Log.LogInfo($"[AP] Debug: {added} Bishop(s) recorded as beaten "
            + $"({dataManager.BossesCompleted.Count} total), Gateway chains all broken, "
            + "Follower door requirements bypassed for this session. "
            + "Return to the Door Room and the final door will be open.");

        // The real kills raise events the services listen to, and a direct write doesn't, so
        // nudge the goal by hand.
        ap?.GoalService?.Recheck();
    }

    // Ctrl+F2 on an early_narinder seed. The point there is testing the early Gateway with
    // real kills, so the Bishops are left alone and only the Follower door requirements go.
    private static void LiftFollowerGatesOnly()
    {
        Patches.FollowerGateBypassPatch.Enabled = true;
        Log.LogInfo("[AP] Debug: early_narinder seed, so no Bishops were faked. Follower door requirements bypassed for this session. The Gateway opens once the seed's required_count of real Bishop kills are in the save and the base reloads.");
    }

    // Ctrl+F9. Everything about the objective guide, then a sweep and rebuild. Each line is read
    // back from I2, since a missing term and a broken UI both show blank. After a disconnect the
    // save list counts must all be zero, or a vanilla quest log keeps Archipelago lines.
    internal static void DumpQuestGuide(ArchipelagoClient ap)
    {
        Log.LogInfo("[AP] ---- objective guide ----");

        var guide = ap?.QuestGuideService;

        if (guide == null)
        {
            Log.LogInfo("[AP] No objective guide this session (not connected, or the "
                + "Archipelago Objective Guide option is off).");
        }
        else
        {
            Log.LogInfo($"[AP] {guide.DescribeState()}");
        }

        if (ap?.QuestTrimService != null)
        {
            Log.LogInfo($"[AP] {ap.QuestTrimService.DescribeState()}");
        }

        // ForceRebuild sweeps first, so this is one path either way. The bare sweep matters
        // too, because it is how you check that a disconnected or never-connected save is clean.
        if (guide != null)
        {
            guide.ForceRebuild();
        }
        else
        {
            Services.QuestGuideService.SweepAll();
        }

        Log.LogInfo("[AP] ---- end objective guide ----");
    }

    // Ctrl+F4. Most of the flags SetTutorialVariables (DataManager.cs:391) sets from
    // QuickStartActive, set one by one because that method also resets health, game time,
    // HasBuiltShrine1 and the save id.
    internal static void FinishTutorial()
    {
        var d = DataManager.Instance;
        if (d == null)
        {
            Log.LogWarning("[AP] No save loaded - load a save before using this key.");
            return;
        }

        d.QuickStartActive = true;

        // First, and not optional: both tutorial exit paths are guarded on !ShowLoyaltyBars, so
        // forcing that without this strands the save with the door re-locking on every load.
        d.OnboardingFinished = true;

        d.AllowSaving = true;
        d.EnabledHealing = true;
        d.EnabledSpells = true;
        d.BuildShrineEnabled = true;
        d.CookedFirstFood = true;
        d.XPEnabled = true;
        d.InTutorial = true;
        d.Tutorial_Second_Enter_Base = true;
        d.AllowBuilding = true;
        d.ShowLoyaltyBars = true;
        d.ShowCultFaith = true;
        d.ShowCultHunger = true;
        d.ShowCultIllness = true;
        d.UnlockBaseTeleporter = true;
        d.BonesEnabled = true;
        d.PauseGameTime = false;
        d.ShownDodgeTutorial = true;
        d.ShownInventoryTutorial = true;
        d.HasEncounteredTarot = true;
        d.OnboardedHomeless = true;
        d.ForceDoctrineStones = true;
        d.HadInitialDeathCatConversation = true;
        d.PlayerHasBeenGivenHearts = true;
        d.BaseGoopDoorLocked = false;
        d.CanBuildShrine = true;
        d.FirstDoctrineStone = true;

        // BaseGoopDoor.Start has already run if we're in the base, so the field alone won't
        // lower a wall that is already up.
        BaseGoopDoor.UnblockGoopDoor();

        Log.LogInfo("[AP] Debug: tutorial flags set to their Quick Start values. Building, faith "
            + "and the base door should all be live. Health, game time and the save id were left "
            + "alone. Re-enter the base if the door is still up.");
    }

    // Sizes of the per-region form and decoration pools. Debug builds only: it runs to
    // hundreds of lines, too many for a player's bug report.
    private static void DumpCosmeticPools()
    {
        try
        {
            var characters = WorshipperData.Instance?.Characters;
            if (characters == null)
            {
                Log.LogInfo("[AP] Cosmetic pools: no worshipper data loaded.");
                return;
            }

            foreach (WorshipperData.DropLocation drop in
                     System.Enum.GetValues(typeof(WorshipperData.DropLocation)))
            {
                var total = 0;
                var eligible = 0;
                var lines = new List<string>();

                foreach (var character in characters)
                {
                    if (character?.Skin == null
                        || character.Skin.Count == 0
                        || character.DropLocation != drop)
                    {
                        continue;
                    }

                    total++;
                    var skin = character.Skin[0].Skin;
                    // Every tag that applies, since one form can be both blacklisted and hidden
                    var tags = new List<string>();
                    if (string.IsNullOrEmpty(skin))
                    {
                        tags.Add("no skin");
                    }
                    else
                    {
                        if (skin.Contains("Boss"))
                        {
                            tags.Add("boss");
                        }

                        if (DataManager.OnBlackList(skin))
                        {
                            tags.Add("blacklist");
                        }
                    }

                    if (character.Invariant)
                    {
                        tags.Add("invariant");
                    }

                    if (character.Hidden)
                    {
                        tags.Add("hidden");
                    }

                    var reason = string.Join(", ", tags.ToArray());

                    if (reason.Length == 0)
                    {
                        eligible++;
                    }

                    // Whether the player actually owns it
                    var held = Safe(() => DataManager.GetFollowerSkinUnlocked(skin).ToString());

                    lines.Add($"{(held == "True" ? "[x]" : "[ ]")} {character.Title}|{skin}"
                        + (reason.Length == 0 ? string.Empty : $" [{reason}]"));
                }

                Log.LogInfo($"[AP] Form pool {drop}: {total} total, {eligible} eligible.");
                foreach (var line in lines)
                {
                    Log.LogInfo($"[AP]   form {drop}: {line}");
                }
            }

            foreach (DataManager.DecorationType group in
                     System.Enum.GetValues(typeof(DataManager.DecorationType)))
            {
                var types = DataManager.DecorationsForType(group);
                if (types == null)
                {
                    continue;
                }

                var eligible = 0;
                var lines = new List<string>();
                foreach (var type in types)
                {
                    var aesthetic =
                        StructuresData.GetCategory(type) == StructureBrain.Categories.AESTHETIC;
                    var blacklisted = DataManager.OnDecorationBlacklist(type);
                    if (aesthetic && !blacklisted)
                    {
                        eligible++;
                    }

                    lines.Add($"{type}"
                        + (aesthetic ? string.Empty : " [not aesthetic]")
                        + (blacklisted ? " [blacklist]" : string.Empty));
                }

                Log.LogInfo($"[AP] Decoration group {group}: {types.Count} total, {eligible} eligible.");
                foreach (var line in lines)
                {
                    Log.LogInfo($"[AP]   decor {group}: {line}");
                }
            }
        }
        catch (System.Exception e)
        {
            Log.LogWarning($"[AP] Couldn't size the cosmetic pools: {e.Message}");
        }
    }

}
