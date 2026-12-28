using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using I2.Loc;
using Lamb.UI;
using Lamb.UI.Assets;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Console;

// The dev-only debug keys, built only with AP_DEBUG_KEYS.
// Each tests one feature against the real game API (DcplIdx 4b).
internal static partial class DebugActions
{
    private const UpgradeSystem.Type SampleUpgrade = UpgradeSystem.Type.Combat_ExtraHeart1;

    private const TarotCards.Card SampleTarotCard = TarotCards.Card.Sun;

    private const PlayerFleeceManager.FleeceType SampleFleece = PlayerFleeceManager.FleeceType.Gold;

    internal static void GiveResources()
    {
        // GiveItem forces the normal inventory. Otherwise Inventory (:251) also counts it as
        // crusade loot whenever BiomeGenerator.Instance exists.
        GiveItem(InventoryItem.ITEM_TYPE.LOG, 10);
        GiveItem(InventoryItem.ITEM_TYPE.STONE, 10);
        GiveItem(InventoryItem.ITEM_TYPE.BERRY, 5);
        GiveItem(InventoryItem.ITEM_TYPE.GOLD_NUGGET, 3);

        // The four Woolhaven statue offerings, Interaction_DLCShrine (:1127)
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

    // Logs owned and missing sermon upgrades.
    // Doesn't open the real tree: its only exit grants an upgrade the multiworld never sent.
    internal static void ListOwnedSermonUpgrades()
    {
        // Not by name prefix: "Relic_Pack_Default" starts with "Relic" but isn't a sermon upgrade.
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

    // Sets sermon XP to its target. SermonController (:82) pays out on the next sermon.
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

    internal static void UnlockSampleSermon()
    {
        // Uses any locked upgrade if the save already has the sample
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

        // instant: true plays the game's own unlock-reveal sequence.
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

    internal static void UnlockSampleTarot()
    {
        // Same already-unlocked fallback as F7.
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

        var granted = TarotCards.UnlockTrinket(target);
        Log.LogInfo($"[AP] Debug: UnlockTrinket({target}) returned {granted}; "
            + $"PlayerFoundTrinkets now has {DataManager.Instance?.PlayerFoundTrinkets?.Count ?? 0} card(s)");

        ApNotification.Show(
            granted ? $"Archipelago: unlocked tarot card {target}" : $"Archipelago: {target} was already found",
            granted ? NotificationBase.Flair.Positive : NotificationBase.Flair.None);
    }

    // By hand, not TarotCards.GetUnfoundTrinkets, which filters more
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

    // No UnlockFleece API. The save holds a List<int> of fleece ids.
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

    // Writes the save only. DoorRoomChainDoor (:20) opens the door at 5 chains on the next load.
    // Sends no Bishop checks. Those fire when a heart is taken.
    internal static void CompleteBishopsAndOpenGateway(ArchipelagoClient ap)
    {
        // On a Bishops seed this would win instantly. Recheck() counts BossesCompleted.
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

        // A direct write raises none of the events a real kill does.
        ap?.GoalService?.Recheck();
    }

    // early_narinder tests the early Gateway with real kills. The Bishops are left alone.
    private static void LiftFollowerGatesOnly()
    {
        Patches.FollowerGateBypassPatch.Enabled = true;
        Log.LogInfo("[AP] Debug: early_narinder seed, so no Bishops were faked. Follower door requirements bypassed for this session. The Gateway opens once the seed's required_count of real Bishop kills are in the save and the base reloads.");
    }

    // Logs the objective guide's state, then sweeps and rebuilds it.
    // After a disconnect the save list counts should all be zero.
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

        // The bare sweep is how you check that a disconnected or never-connected save is clean.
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

    // The hub areas, for testing their tarot shops and NPC card sources.
    // Skips each hub's reveal room and whatever it sets up. Throwaway saves only.
    private static readonly (FollowerLocation Location, string Name)[] Hubs =
    {
        (FollowerLocation.HubShore, "Pilgrim's Passage"),
        (FollowerLocation.Hub1_Sozo, "Spore Grotto"),
        (FollowerLocation.Dungeon_Decoration_Shop1, "Smuggler's Sanctuary"),
        (FollowerLocation.Dungeon_Location_3, "Midas's Cave"),
        (FollowerLocation.Hub1_RatauOutside, "Ratau's home"),
        (FollowerLocation.Dungeon_Location_4, "Midas's Cave (map node)"),
    };

    // Puts every hub on the world map so it can be traveled to.
    // Adds to DiscoveredLocations directly. DiscoverLocation would also fire FIND_ALL_LOCATIONS.
    internal static void DiscoverHubs()
    {
        var d = DataManager.Instance;
        if (d == null)
        {
            Log.LogWarning("[AP] No save loaded - load a save before using this key.");
            return;
        }

        var added = new List<string>();
        foreach (var (location, name) in Hubs)
        {
            if (!d.DiscoveredLocations.Contains(location))
            {
                d.DiscoveredLocations.Add(location);
                added.Add(name);
            }
        }

        Log.LogInfo(added.Count == 0
            ? "[AP] Every hub was already on the world map."
            : $"[AP] Added to the world map: {string.Join(", ", added)}.");
        ApNotification.Show(added.Count == 0 ? "All hubs already on the map" : $"Opened {added.Count} hub(s) on the map",
            NotificationBase.Flair.Positive, ApColors.Info);
    }

    // Most of the flags DataManager.SetTutorialVariables (:391) sets from QuickStartActive.
    // Set one by one: that method also resets health, game time, HasBuiltShrine1 and the save id.
    internal static void FinishTutorial()
    {
        var d = DataManager.Instance;
        if (d == null)
        {
            Log.LogWarning("[AP] No save loaded - load a save before using this key.");
            return;
        }

        d.QuickStartActive = true;

        // First: both tutorial exit paths are guarded on !ShowLoyaltyBars.
        // Forcing that without this re-locks the door on every load.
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

        // BaseGoopDoor.Start already ran in the base. Setting the field alone won't lower the door.
        BaseGoopDoor.UnblockGoopDoor();

        Log.LogInfo("[AP] Debug: tutorial flags set to their Quick Start values. Building, faith "
            + "and the base door should all be live. Health, game time and the save id were left "
            + "alone. Re-enter the base if the door is still up.");
    }

    // Logs every form and decoration pool. Debug builds only: it runs to hundreds of lines.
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
                    // Every tag that applies. One form can be both blacklisted and hidden.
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
