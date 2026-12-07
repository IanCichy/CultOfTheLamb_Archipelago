using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.CultOfTheLamb.Patches;
using Archipelago.MultiClient.Net;
using Newtonsoft.Json.Linq;

namespace Archipelago.CultOfTheLamb.Services;

// Your Nth upgrade in the tree is the Nth check, since a check per upgrade would fire for whatever
// the multiworld handed out. Counted from the tree, so it survives reconnects and catches unlocks
// made while disconnected.
internal class DivineInspirationService : IService
{
    internal const int ModeOff = 0;
    internal const int ModeChecksOnly = 1;
    internal const int ModeChecksAndPoints = 2;
    internal const int ModeChecksAndTechs = 3;
    internal const int ModeCurated = 4;

    private readonly ArchipelagoSession session;
    private readonly int mode;
    private readonly long locationBaseId;
    private readonly int locationCount;

    // In checks_and_techs each list holds one upgrade; in curated_checks it carries bundles too.
    private readonly Dictionary<string, List<UpgradeSystem.Type>> itemNameToUpgrades;

    // curated_checks only. The Nth copy received grants the Nth entry.
    private readonly Dictionary<string, List<UpgradeSystem.Type>> progressiveUpgrades;

    private readonly List<UpgradeSystem.Type> freeUpgrades;

    private readonly string pointItemName;

    private readonly int shuffleMode;
    private readonly int shuffleSeed;

    // For reporting only. EconomyService owns the value, so this reads it back off the patch.
    private static int DevotionCap => DivineInspirationPatch.DevotionCap;

    internal DivineInspirationService(
        ArchipelagoSession session,
        int mode,
        long locationBaseId,
        int locationCount,
        Dictionary<string, List<UpgradeSystem.Type>> itemNameToUpgrades,
        string pointItemName,
        int shuffleMode = 0,
        int shuffleSeed = 0,
        Dictionary<string, List<UpgradeSystem.Type>> progressiveUpgrades = null,
        List<UpgradeSystem.Type> freeUpgrades = null)
    {
        this.session = session;
        this.mode = mode;
        this.locationBaseId = locationBaseId;
        this.locationCount = locationCount;
        this.itemNameToUpgrades =
            itemNameToUpgrades ?? new Dictionary<string, List<UpgradeSystem.Type>>();
        this.pointItemName = pointItemName;
        this.shuffleMode = shuffleMode;
        this.shuffleSeed = shuffleSeed;
        this.progressiveUpgrades =
            progressiveUpgrades ?? new Dictionary<string, List<UpgradeSystem.Type>>();
        this.freeUpgrades = freeUpgrades ?? new List<UpgradeSystem.Type>();
    }

    private readonly ProgressiveGrant progressive = new();

    private void ApplyProgressive(string itemName, List<UpgradeSystem.Type> tiers)
    {
        if (!progressive.TryTake(itemName, tiers.Count, out var tierIndex))
        {
            return;
        }

        // Already-unlocked is normal on a replay, since UnlockAbility is a set Add and only the
        // count matters.
        var tier = tiers[tierIndex];
        if (UpgradeSystem.UnlockAbility(tier))
        {
            UpgradeReveal.Claim(tier);
        }

        Log.LogInfo($"[AP] Divine Inspiration '{itemName}' unlocked {tier} "
            + $"(tier {tierIndex + 1} of {tiers.Count}).");
    }

    public void Register()
    {
        DivineInspirationPatch.PointEarned = OnPointEarned;
        DivineInspirationPatch.CheckCount = locationCount;
        DivineInspirationPatch.ResetWithholdLog();

        // In checks_and_points the point comes back as an item; in the tech modes Archipelago
        // grants the upgrade instead.
        DivineInspirationPatch.WithholdPoints =
            mode == ModeChecksAndPoints || mode == ModeChecksAndTechs || mode == ModeCurated;

        DivineInspirationShuffle.Apply(shuffleMode, shuffleSeed);

        DivineInspirationTierReveal.Apply(mode);

        GrantFreeUpgrades();

        SendChecksUpTo(EarnedCount());

        Log.LogInfo($"[AP] Divine Inspiration active: mode {ModeName}, {locationCount} "
            + $"location(s) from id {locationBaseId}, {EarnedCount()} point(s) earned so far."
            + (DivineInspirationPatch.WithholdPoints ? " Ability points withheld." : string.Empty)
            + (DevotionCap > 0 ? $" Devotion capped at {DevotionCap}." : string.Empty));
    }

    public void Unregister()
    {
        DivineInspirationPatch.PointEarned = null;
        DivineInspirationPatch.CheckCount = 0;
        DivineInspirationPatch.WithholdPoints = false;
        progressive.Clear();

        // The shuffle edits a ScriptableObject that lives for the whole process. Queued because
        // teardown arrives on the websocket thread, as with TarotService's restore.
        MainThreadQueue.Enqueue(DivineInspirationShuffle.Restore);

        DivineInspirationTierReveal.Restore();
    }

    private string ModeName => mode switch
    {
        ModeChecksOnly => "checks_only",
        ModeChecksAndPoints => "checks_and_points",
        ModeChecksAndTechs => "checks_and_techs",
        ModeCurated => "curated_checks",
        _ => "off",
    };

    private bool freeUpgradesGranted;

    private bool loggedWaitingForTutorial;

    // Tick retries every second, so the no-save line would otherwise spam
    private bool loggedWaitingForSave;

    internal void Tick()
    {
        if (!freeUpgradesGranted)
        {
            GrantFreeUpgrades();
        }

        DropPointsWithNothingToBuy();
    }

    // A held point with nothing to buy makes the Shrine pay gold instead of Devotion, stopping the
    // meter and every check left. The trees are asked directly, since
    // GameManager.HasUnlockAvailable is patched to keep the meter filling.
    private void DropPointsWithNothingToBuy()
    {
        if (!SaveSlot.IsLoaded
            || !DivineInspirationPatch.ChecksRemain
            || UpgradeSystem.AbilityPoints <= 0
            || DataManager.Instance.DeathCatBeaten)
        {
            return;
        }

        var game = GameManager.GetInstance();
        if (game == null || SomethingToBuy(game))
        {
            return;
        }

        var dropped = UpgradeSystem.AbilityPoints;
        UpgradeSystem.AbilityPoints = 0;
        Log.LogInfo($"[AP] Dropped {dropped} Divine Inspiration point(s) with nothing to buy, so Devotion keeps filling the meter for the remaining checks.");
    }

    // The game's own test (GameManager.cs:1787). It skips slots hidden behind sin, the Tailor or
    // the Disciples, and Woolhaven tiers still snowed in.
    internal static bool SomethingToBuy(GameManager game) =>
        game.UpgradeTreeConfiguration.HasUnlockAvailable(false)
        || (UpgradeSystem.GetUnlocked(UpgradeSystem.Type.WinterSystem)
            && game.DLCUpgradeTreeConfiguration.HasUnlockAvailable(false));


    // Without these a fresh save can't unlock a bed, a farm plot or the Temple.
    private void GrantFreeUpgrades()
    {
        if (freeUpgrades.Count == 0)
        {
            freeUpgradesGranted = true;
            return;
        }

        // Returning without latching freeUpgradesGranted leaves Tick to retry once a save loads.
        if (!SaveSlot.IsLoaded)
        {
            if (!loggedWaitingForSave)
            {
                loggedWaitingForSave = true;
                Log.LogWarning($"[AP] No save loaded, so the {freeUpgrades.Count} free Divine "
                    + "Inspiration upgrade(s) are waiting. They arrive when you load one.");
            }

            return;
        }

        // The tutorial adds its Build Temple objective only after its Divine Inspiration step,
        // so handing the Temple over early leaves that objective stuck.
        if (TutorialState.InTutorial)
        {
            if (!loggedWaitingForTutorial)
            {
                loggedWaitingForTutorial = true;
                Log.LogInfo($"[AP] Holding {freeUpgrades.Count} free Divine Inspiration "
                    + "upgrade(s): this save is still in the tutorial. They arrive when it ends.");

                ApNotification.Show(
                    "Archipelago: your free Divine Inspiration upgrades arrive once the "
                    + "tutorial is over.",
                    NotificationBase.Flair.Positive,
                    ApColors.Info);
            }

            return;
        }

        freeUpgradesGranted = true;
        var granted = 0;
        foreach (var upgrade in freeUpgrades)
        {
            if (UpgradeSystem.UnlockAbility(upgrade))
            {
                UpgradeReveal.Claim(upgrade);
                granted++;
            }
        }

        Log.LogInfo($"[AP] Divine Inspiration: {granted} free upgrade(s) unlocked "
            + $"({freeUpgrades.Count - granted} already held).");
    }

    // DataManager.Level rises once per meter fill (PlayerFarming.GetXP) and never falls, so a
    // reconnect catches up on its own. Multiworld points skip Level, which is right.
    private static int EarnedCount() => DataManager.Instance?.Level ?? 0;

    private void OnPointEarned()
    {
        SendChecksUpTo(EarnedCount());
    }

    // Every check up to count, so missed events and offline fills self-correct.
    private void SendChecksUpTo(int count)
    {
        if (count <= 0)
        {
            return;
        }

        var capped = Math.Min(count, locationCount);
        var ids = new long[capped];
        for (var i = 0; i < capped; i++)
        {
            ids[i] = locationBaseId + i;
        }

        CheckSender.Send(session, ids);
    }

    // A tech is a set Add and replays safely; a point is a counter and must not, so this reports
    // whether it consumed a replay.
    internal bool TryApplyItem(string itemName, bool isReplay)
    {
        if (itemName == null)
        {
            return false;
        }

        var grantsTechs = mode == ModeChecksAndTechs || mode == ModeCurated;

        if (grantsTechs && itemNameToUpgrades.TryGetValue(itemName, out var upgrades))
        {
            // UnlockAbility doesn't enforce prerequisites, so out-of-order grants are safe and a
            // bundle can unlock a building and all its tiers at once.
            var unlocked = new List<UpgradeSystem.Type>();
            foreach (var upgrade in upgrades)
            {
                if (UpgradeSystem.UnlockAbility(upgrade))
                {
                    UpgradeReveal.Claim(upgrade);
                    unlocked.Add(upgrade);
                }
            }

            if (unlocked.Count > 0)
            {
                Log.LogInfo($"[AP] Divine Inspiration '{itemName}' unlocked "
                    + $"{string.Join(", ", unlocked)}.");
            }
            return true;
        }

        if (grantsTechs && progressiveUpgrades.TryGetValue(itemName, out var tiers))
        {
            ApplyProgressive(itemName, tiers);
            return true;
        }

        if (mode == ModeChecksAndPoints && itemName == pointItemName)
        {
            // Replays are dropped, since the original grant's points are already in the save.
            if (!isReplay)
            {
                DivineInspirationPatch.GrantPoints(1);
                Log.LogInfo("[AP] Divine Inspiration point granted.");
            }
            return true;
        }

        return false;
    }

    // A single-upgrade item is a bundle of one.
    internal static Dictionary<string, List<UpgradeSystem.Type>> ParseUpgrades(
        IReadOnlyDictionary<string, object> slotData)
    {
        var result = new Dictionary<string, List<UpgradeSystem.Type>>();

        if (slotData.TryGetValue("divineInspirationUpgrades", out var raw)
            && raw is JObject singles)
        {
            foreach (var entry in singles)
            {
                if (SlotData.TryParseEnum<UpgradeSystem.Type>(
                        entry.Value?.ToString(), entry.Key, out var upgrade))
                {
                    result[entry.Key] = new List<UpgradeSystem.Type> { upgrade };
                }
            }
        }

        foreach (var entry in ParseUpgradeLists(slotData, "divineInspirationBundles"))
        {
            result[entry.Key] = entry.Value;
        }

        return result;
    }

    // Empty outside curated_checks.
    internal static Dictionary<string, List<UpgradeSystem.Type>> ParseProgressive(
        IReadOnlyDictionary<string, object> slotData) =>
        ParseUpgradeLists(slotData, "divineInspirationProgressive");

    internal static List<UpgradeSystem.Type> ParseFreeUpgrades(
        IReadOnlyDictionary<string, object> slotData)
    {
        return ParseUpgradeList(slotData, "divineInspirationFreeUpgrades", "free starting set");
    }

    // Shared so anything else granting upgrades reads them the same way, skipping names this
    // build of the game doesn't have.
    internal static List<UpgradeSystem.Type> ParseUpgradeList(
        IReadOnlyDictionary<string, object> slotData, string key, string label)
    {
        var result = new List<UpgradeSystem.Type>();

        if (!slotData.TryGetValue(key, out var raw) || raw is not JArray names)
        {
            return result;
        }

        foreach (var name in names)
        {
            if (SlotData.TryParseEnum<UpgradeSystem.Type>(name?.ToString(), label, out var upgrade))
            {
                result.Add(upgrade);
            }
        }

        return result;
    }

    private static Dictionary<string, List<UpgradeSystem.Type>> ParseUpgradeLists(
        IReadOnlyDictionary<string, object> slotData, string key)
    {
        var result = new Dictionary<string, List<UpgradeSystem.Type>>();

        foreach (var entry in SlotData.ParseNameLists(slotData, key))
        {
            var upgrades = new List<UpgradeSystem.Type>();
            foreach (var name in entry.Value)
            {
                if (SlotData.TryParseEnum<UpgradeSystem.Type>(name, entry.Key, out var upgrade))
                {
                    upgrades.Add(upgrade);
                }
            }

            if (upgrades.Count > 0)
            {
                result[entry.Key] = upgrades;
            }
        }

        return result;
    }

    internal string DescribeState()
    {
        var tree = DivineInspirationPatch.Tree;
        if (tree == null)
        {
            return $"Divine Inspiration: mode {ModeName}, tree unavailable.";
        }

        var unlocked = tree.AllUpgrades.Where(UpgradeSystem.GetUnlocked).ToList();
        var nextCost = DataManager.GetTargetXP(
            Math.Min(EarnedCount(), DataManager.TargetXP.Count - 1));

        return $"Divine Inspiration: mode {ModeName}, {EarnedCount()} point(s) earned "
            + $"(= checks owed), {unlocked.Count}/{tree.AllUpgrades.Count} unlocked, "
            + $"{UpgradeSystem.AbilityPoints} held"
            + $"{(DivineInspirationPatch.WithholdPoints ? " (awards withheld)" : string.Empty)}."
            + $"\n  Next point costs {nextCost} Devotion"
            + $"{(DevotionCap > 0 ? $" (capped at {DevotionCap})" : " (uncapped)")}, "
            + $"currently {DataManager.Instance?.XP ?? 0}."
            + $"\n  Unlocked: {string.Join(", ", unlocked)}";
    }
}
