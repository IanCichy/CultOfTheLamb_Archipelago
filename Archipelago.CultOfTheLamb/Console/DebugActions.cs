using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using I2.Loc;
using Lamb.UI;
using Lamb.UI.Assets;
using UnityEngine;

namespace Archipelago.CultOfTheLamb.Console;

// The F9 state dump, the one debug key in every build.
// The dev-only keys are in Dev/DebugActions.Dev.cs, built only with AP_DEBUG_KEYS.
internal static partial class DebugActions
{
    // Logs the Temple and Shrine structure tiers next to the unlocked tier upgrades.
    // A mismatch means an upgrade routine died before swapping the buildings.
    // Never call BiomeBaseManager.UpgradeBase from a key: it can hard-lock a save.
    internal static void DumpBaseStructureTiers()
    {
        foreach (var brain in StructureManager.GetAllStructuresOfType<Structures_Temple>())
        {
            Log.LogInfo($"[AP] Debug: Temple structure is {brain?.Data?.Type.ToString() ?? "null"}");
        }

        foreach (var shrine in BuildingShrine.Shrines)
        {
            Log.LogInfo($"[AP] Debug: Shrine structure is "
                + $"{shrine?.StructureBrain?.Data?.Type.ToString() ?? "null"}");
        }

        foreach (var tier in new[] { UpgradeSystem.Type.Building_Temple2,
                                     UpgradeSystem.Type.Temple_III,
                                     UpgradeSystem.Type.Temple_IV })
        {
            Log.LogInfo($"[AP] Debug: UnlockedUpgrades has {tier}: {UpgradeSystem.GetUnlocked(tier)}");
        }
    }

    // Generic version of Safe. Returns default if the lookup throws.
    private static T Safe2<T>(System.Func<T> get)
    {
        try
        {
            return get();
        }
        catch (System.Exception e)
        {
            Log.LogWarning($"[AP] Debug: tree lookup failed: {e.GetType().Name}");
            return default;
        }
    }

    // Text lookup for the dump. I2 returns null for missing terms.
    // Some lookups throw before localization is ready.
    private static string Safe(System.Func<string> get)
    {
        try
        {
            var value = get();
            return string.IsNullOrEmpty(value) ? "(no translation)" : value.Replace("\n", " ").Replace("\t", " ");
        }
        catch (System.Exception e)
        {
            return $"(error: {e.GetType().Name})";
        }
    }

    // Which ShrineNumber sits in which hub is a prefab field the decompile can't show.
    // locations.py puts all five shrines in "Cult". F9 in each hub records the real mapping.
    private static void DumpSnailShrines()
    {
        var dataManager = DataManager.Instance;
        if (dataManager != null)
        {
            Log.LogInfo("[AP] Snail shrines lit: "
                + $"0={dataManager.ShellsGifted_0} 1={dataManager.ShellsGifted_1} "
                + $"2={dataManager.ShellsGifted_2} 3={dataManager.ShellsGifted_3} "
                + $"4={dataManager.ShellsGifted_4}");
        }

        var shrines = Resources.FindObjectsOfTypeAll<Snail_Interaction>();
        Log.LogInfo($"[AP] Snail_Interaction in scene ({shrines?.Length ?? 0}) - "
            + $"current scene: {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}");

        if (shrines == null)
        {
            return;
        }

        foreach (var shrine in shrines)
        {
            if (shrine == null)
            {
                continue;
            }

            Log.LogInfo($"[AP]   ShrineNumber={shrine.ShrineNumber}  (object: {shrine.name})");
        }
    }

    private static void DumpEquipmentPools(ArchipelagoClient ap)
    {
        foreach (var service in new[] { ap?.WeaponPoolService, ap?.CursePoolService })
        {
            if (service != null)
            {
                Log.LogInfo($"[AP] {service.DescribeState()}");
            }
        }

        if (ap?.WeaponPoolService != null || ap?.CursePoolService != null)
        {
            return;
        }

        var dataManager = DataManager.Instance;
        if (dataManager == null)
        {
            return;
        }

        Log.LogInfo($"[AP] Equipment randomization off. WeaponPool "
            + $"({dataManager.WeaponPool.Count}): {string.Join(", ", dataManager.WeaponPool)}");
        Log.LogInfo($"[AP] CursePool ({dataManager.CursePool.Count}): "
            + string.Join(", ", dataManager.CursePool));
    }

    // Logs health and the run's tarot cards.
    // Effect values live in prefab data the decompile doesn't carry.
    // RunTrinkets is the set TrinketManager.HasTrinket (:132) reads.
    private static void DumpPlayerHealthAndRunTrinkets()
    {
        try
        {
            var player = PlayerFarming.Instance;
            if (player == null)
            {
                Log.LogInfo("[AP] Health: no player right now (menu or loading).");
                return;
            }

            var health = player.health;
            if (health != null)
            {
                // Special hearts hang off Health, not DataManager
                Log.LogInfo($"[AP] Health: HP {health.HP}/{health.totalHP}"
                    + $" | black {health.BlackHearts}"
                    + $" | spirit {health.TotalSpiritHearts}"
                    + $" | blue {health.BlueHearts}"
                    + $" | fire {health.FireHearts}"
                    + $" | ice {health.IceHearts}");
            }

            // The DataManager inputs to max HP (HealthPlayer :150, :163)
            var data = DataManager.Instance;
            if (data != null)
            {
                Log.LogInfo($"[AP] Max HP inputs: health modified {data.PLAYER_HEALTH_MODIFIED}"
                    + $" | hearts level {data.PLAYER_HEARTS_LEVEL}"
                    + $" | removed {data.PLAYER_REMOVED_HEARTS}"
                    + $" | fleece {data.PlayerFleece}");
            }

            var run = player.RunTrinkets;
            Log.LogInfo($"[AP] Run trinkets ({run?.Count ?? 0}) - these are the ones actually "
                + "applying effects this run:");
            if (run != null)
            {
                foreach (var trinket in run)
                {
                    Log.LogInfo($"[AP]   {trinket.CardType} (upgrade {trinket.UpgradeIndex})");
                }
            }

            var found = data?.PlayerFoundTrinkets;
            Log.LogInfo($"[AP] Collection holds {found?.Count ?? 0} card(s), which only widens "
                + "the offer pool.");
        }
        catch (System.Exception e)
        {
            Log.LogWarning($"[AP] Could not read health or run trinkets: {e.Message}");
        }
    }

    // The flags that decide whether the opening can finish.
    // A save started without Quick Start has most of them false.
    private static void DumpTutorialState()
    {
        var d = DataManager.Instance;
        if (d == null)
        {
            Log.LogInfo("[AP] Tutorial state: no DataManager.");
            return;
        }

        Log.LogInfo($"[AP] Tutorial: inTutorial={TutorialState.InTutorial}"
            + $" | onboardingFinished={d.OnboardingFinished}"
            + $" | showLoyaltyBars={d.ShowLoyaltyBars}"
            + $" | hasPerformedRitual={d.HasPerformedRitual}"
            + $" | teleporter={d.UnlockBaseTeleporter}"
            + $" | enabledSpells={d.EnabledSpells}"
            + $" | ratauOwesCurses={d.RatauToGiveCurseNextRun}"
            + $" | goopDoorLocked={d.BaseGoopDoorLocked} '{d.BaseGoopDoorLoc}'"
            + $" | clockPaused={TimeManager.PauseGameTime} | day={TimeManager.CurrentDay}");

        Log.LogInfo($"[AP] Doctrine: firstStone={d.FirstDoctrineStone}"
            + $" | initialStone={d.InitialDoctrineStone}"
            + $" | forceStones={d.ForceDoctrineStones}"
            + $" | haroRoom={d.ShowHaroDoctrineStoneRoom}"
            + $" | completed={d.CompletedDoctrineStones}"
            + $" | carried={d.DoctrineCurrentCount}"
            + $" | dungeonRun={d.dungeonRun}"
            + $" | sermonsAvailable={Safe(() => DoctrineUpgradeSystem.TrySermonsStillAvailable().ToString())}"
            + $" | stoneAvailable={Safe(() => DoctrineUpgradeSystem.TryGetStillDoctrineStone().ToString())}");

        if (d.Objectives == null)
        {
            return;
        }

        var groups = new List<string>();
        foreach (var objective in d.Objectives)
        {
            if (objective != null && !groups.Contains(objective.GroupId))
            {
                groups.Add(objective.GroupId);
            }
        }

        Log.LogInfo($"[AP] Active objective groups ({groups.Count}): {string.Join(", ", groups)}");
    }

    internal static void DumpState(ArchipelagoClient ap)
    {
        Log.LogInfo("[AP] ---- Archipelago debug state dump ----");
        // What was connected with, not the config
        Log.LogInfo($"[AP] Connected: {ap?.IsConnected ?? false}"
            + $" | slot: '{ap?.LastSlotName}'"
            + $" | server: {ap?.LastServerUrl}");
        Log.LogInfo($"[AP] Region locking active: {RegionLockState.Active}");
        Log.LogInfo($"[AP] Achievements held back this session: {Patches.AchievementSuppression.HeldBack} (blocking {(Patches.AchievementSuppression.ShouldHold() ? "on" : "off")})");

        DumpTutorialState();

        DumpPlayerHealthAndRunTrinkets();

        foreach (var pair in RegionMapping.RegionToDungeonLocation)
        {
            Log.LogInfo($"[AP]   {pair.Key} ({pair.Value}): "
                + $"unlocked={RegionLockState.IsUnlocked(pair.Value)}");
        }

        DumpGameBossState();
        DumpBaseStructureTiers();
        DumpTarotState();
        DumpEquipmentPools(ap);
        DumpEquippedAndWeaponData();

        if (ap?.DivineInspirationService != null)
        {
            Log.LogInfo($"[AP] {ap.DivineInspirationService.DescribeState()}");
        }

        if (ap?.BuildingService != null)
        {
            Log.LogInfo($"[AP] {ap.BuildingService.DescribeState()}");
        }

        if (ap?.BroomService != null)
        {
            Log.LogInfo($"[AP] {ap.BroomService.DescribeState()}");
        }

        if (ap?.QuestGuideService != null)
        {
            Log.LogInfo($"[AP] {ap.QuestGuideService.DescribeState()}");
        }

        if (ap?.QuestTrimService != null)
        {
            Log.LogInfo($"[AP] {ap.QuestTrimService.DescribeState()}");
        }

        DumpMiniBossesInScene();
        DumpSnailShrines();
#if AP_DEBUG_KEYS
        DumpCosmeticPools();
        WorldSurvey.DumpWoolhaven();
#endif
        Log.LogInfo("[AP] ---- end dump ----");

        ApNotification.Show("Archipelago: diagnostics saved to the log for your bug report",
            NotificationBase.Flair.Positive, ApColors.Info);
    }

    // Checks that no granted card sits in the game's collection while connected.
    // One that does is a real unlock, and its check can't fire.
    private static void DumpTarotState()
    {
        var found = DataManager.Instance?.PlayerFoundTrinkets;
        if (found == null)
        {
            Log.LogInfo("[AP] PlayerFoundTrinkets unavailable (no save loaded).");
            return;
        }

        var granted = new List<TarotCards.Card>();
        var lent = Patches.TarotVisibility.GrantedCards?.Invoke();
        if (lent != null)
        {
            granted.AddRange(lent);
        }

        Log.LogInfo($"[AP] PlayerFoundTrinkets ({found.Count}) - the game's own collection:");
        foreach (var card in found)
        {
            Log.LogInfo($"[AP]   {card}");
        }

        Log.LogInfo($"[AP] Archipelago has granted {granted.Count} card(s):");
        foreach (var card in granted)
        {
            Log.LogInfo($"[AP]   {card}");
        }

        var leaked = new List<TarotCards.Card>();
        foreach (var card in found)
        {
            if (granted.Contains(card))
            {
                leaked.Add(card);
            }
        }

        // Disconnected, an overlap is expected, not a leak.
        Log.LogInfo(leaked.Count == 0
            ? "[AP] Invariant OK: no Archipelago-granted card is in the game's collection."
            : $"[AP] INVARIANT BROKEN: {leaked.Count} granted card(s) are also real unlocks - "
                + "the sweep is not running. Their checks can no longer fire.");
    }

    private static void DumpGameBossState()
    {
        var dataManager = DataManager.Instance;
        if (dataManager == null)
        {
            Log.LogInfo("[AP] DataManager not available (main menu?).");
            return;
        }

        var bossesCompleted = dataManager.BossesCompleted;
        Log.LogInfo($"[AP] BossesCompleted ({bossesCompleted?.Count ?? 0}) - Bishops/DLC bosses:");
        if (bossesCompleted != null)
        {
            foreach (var location in bossesCompleted)
            {
                Log.LogInfo($"[AP]   {location}");
            }
        }

        var killedBosses = dataManager.KilledBosses;
        Log.LogInfo($"[AP] KilledBosses ({killedBosses?.Count ?? 0}) - minibosses/Witnesses:");
        if (killedBosses != null)
        {
            foreach (var bossKey in killedBosses)
            {
                var mapped = BossKeyMapping.BossKeyToCheckId.TryGetValue(bossKey, out var checkId)
                    ? checkId.ToString()
                    : "(no AP location)";
                Log.LogInfo($"[AP]   \"{bossKey}\" -> {mapped}");
            }
        }
    }

    // Logs internal boss names and display names.
    // FindObjectsOfTypeAll: MiniBossManager (:129) turns off every encounter but the chosen one.
    private static void DumpMiniBossesInScene()
    {
        var miniBosses = Resources.FindObjectsOfTypeAll<MiniBossController>();
        Log.LogInfo($"[AP] MiniBossControllers in scene ({miniBosses?.Length ?? 0}) - "
            + "internal name -> display name:");

        if (miniBosses == null)
        {
            return;
        }

        foreach (var miniBoss in miniBosses)
        {
            if (miniBoss == null)
            {
                continue;
            }

            var displayTerm = miniBoss.DisplayName;
            var translated = string.IsNullOrEmpty(displayTerm)
                ? "(no DisplayName term)"
                : LocalizationManager.GetTranslation(displayTerm) ?? "(term not translated)";

            var mapped = BossKeyMapping.BossKeyToCheckId.TryGetValue(miniBoss.name, out var checkId)
                ? checkId.ToString()
                : "(no AP location)";

            Log.LogInfo($"[AP]   \"{miniBoss.name}\" -> \"{translated}\" "
                + $"[term: {displayTerm}] -> {mapped}");
        }
    }

    internal static void DumpEquippedAndWeaponData()
    {
        var dataManager = DataManager.Instance;
        if (dataManager == null)
        {
            Log.LogInfo("[AP] No save loaded, so no equipment state to dump.");
            return;
        }

        Log.LogInfo($"[AP] Fleece {dataManager.PlayerFleece}"
            + $" | swaps weapon for curse: {Safe(() => PlayerFleeceManager.FleeceSwapsWeaponForCurse().ToString())}");

        var player = PlayerFarming.Instance;
        if (player != null)
        {
            Log.LogInfo($"[AP] Equipped weapon {player.currentWeapon} lvl {player.currentWeaponLevel}"
                + $" | curse {player.currentCurse} lvl {player.currentCurseLevel}");
        }

        Log.LogInfo($"[AP] StartingEquipmentLevel {DataManager.StartingEquipmentLevel}"
            + $" | CurrentRunWeaponLevel {dataManager.CurrentRunWeaponLevel}"
            + $" | CurrentRunCurseLevel {dataManager.CurrentRunCurseLevel}");
    }
}
